using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.OverviewData;

namespace GameProducerWorkbench;

// 按台账中的历史记录绘图。不同轮次的迭代可以共用版本号，包括已放弃的尝试。
// 只有记录 ID 能唯一标识一个轮次。
internal sealed record OverviewScope(string Id, string Title, string Version, string State,
    DateTime Date, ShellJob[] Jobs, JsonObject[] Records, bool Milestone = false)
{
    internal string Name => Id == "" ? "本项目" : Milestone ? Title : OverviewData.Join(Id, Version, Title);
    internal string Headline => Title.Split('·', 2, StringSplitOptions.TrimEntries)[0];
    internal string Detail => Title.Contains('·') ? Title[(Title.IndexOf('·') + 1)..].Trim() : "";

    internal string Progress
    {
        get
        {
            if (Jobs.Length == 0) return "暂无关联任务";
            var status = new List<string>();
            if (!Jobs.Any(j => j.IsLive)) status.Add("暂无进行中任务");
            foreach (string state in new[] { "active", "review", "queued", "blocked", "done", "cancelled" })
            {
                var group = Jobs.Where(j => j.State == state).ToArray();
                if (group.Length > 0)
                    status.Add((state == "queued" ? "待安排" : group[0].Label) + " " + group.Length);
            }
            return OverviewData.Join(status.ToArray());
        }
    }
}

internal sealed class OverviewData
{
    private readonly JsonObject[] _roles;
    internal readonly OverviewScope All;
    internal readonly OverviewScope[] Rounds;
    internal readonly OverviewScope? Current;
    internal static string Join(params string[] parts) =>
        string.Join("  ·  ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    internal static string[] Strings(JsonObject row, string key) =>
        row[key] is JsonArray list ? list.Select(x => x?.ToString() ?? "").ToArray() : [];
    internal static string Id(JsonObject row) => Field(row, "id");
    internal static string State(JsonObject row) => Field(row, "state");
    internal static string Title(JsonObject row) => Field(row, "title");
    internal static bool Pending(string state) => state.StartsWith('待') || state.StartsWith("等待", StringComparison.Ordinal);
    internal static bool Rejected(string state) => state.Contains("撤回") || state.Contains("取消")
        || state.Contains("未采用") || state.Contains("未采纳") || state.Contains("作废");
    internal static string StatusTone(string state) => state switch
    {
        _ when Rejected(state) => "red",
        _ when Pending(state) || state.Contains("暂停") => "orange",
        "执行中" or "进行中" => "blue",
        "已完成" or "已确认" or "已采用" or "已采纳" or "已合入" or "已批准" => "green",
        _ when state.Contains("已交付") || state.Contains("本机交付") => "green",
        _ => "gray"
    };

    internal OverviewData(ShellIndex data)
    {
        _roles = data.Roles;
        All = new("", "本项目", "", "", default, data.Jobs, data.LiveRecords);
        static DateTime Date(JsonObject row) =>
            DateTime.TryParseExact(Field(row, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : Time(row, "createdAt").Date;
        Rounds = All.Records.Where(row => Field(row, "kind") == "iteration")
            .OrderBy(Date).ThenBy(r => Time(r, "createdAt")).ThenBy(Id, StringComparer.Ordinal)
            .Select(r => Round(r, Date(r))).ToArray();
        if (Rounds.Length == 0)
        {
            Rounds = All.Jobs.Where(j => !string.IsNullOrWhiteSpace(j.Stage))
                .GroupBy(j => j.Stage).Select(Milestone).OrderBy(r => r.Date).ToArray();
            Current = Rounds.LastOrDefault(r => r.Jobs.Any(j => j.IsLive)) ?? Rounds.LastOrDefault();
            return;
        }

        // 当前版本取自项目汇总数据，与项目切换栏保持一致。
        var studio = data.Data["studio"] as JsonObject;
        var summary = studio == null ? null :
            Rows(studio, "projects").FirstOrDefault(p => Id(p) == Field(studio, "activeId"));
        var valid = Rounds.Where(r => !Rejected(r.State) && !Pending(r.State)).ToArray();
        Current = (summary == null ? null : valid.LastOrDefault(r => r.Version == Field(summary, "version")
            && r.State == Field(summary, "stage"))) ?? valid.LastOrDefault();
    }

    internal OverviewScope Find(string key) => Rounds.FirstOrDefault(r => r.Id == key) ?? All;

    private OverviewScope Round(JsonObject row, DateTime date)
    {
        var key = Id(row);
        var linked = Strings(row, "links").ToHashSet();
        var children = All.Records.Where(r => Field(r, "iteration") == key).ToArray();
        var ids = Strings(row, "tasks").Concat(children.SelectMany(r => Strings(r, "tasks"))).ToHashSet();
        // 只匹配开头完整的里程碑 ID，避免误匹配其他 ID 或版本号中的片段。
        // 交叉引用旧决定时，不把旧任务带入当前轮次。
        var jobs = All.Jobs.Where(j => ids.Contains(j.Id) || j.Stage.Split(' ', '·').FirstOrDefault() == key).ToArray();
        ids.UnionWith(jobs.Select(j => j.Id));
        var records = All.Records.Where(r => Field(r, "iteration") == key || linked.Contains(Id(r))
            || Strings(r, "links").Contains(key)
            || Field(r, "iteration") == "" && Field(r, "kind") != "iteration"
                && Strings(r, "tasks").Any(ids.Contains)).ToArray();
        return new(key, Title(row), Field(row, "version"), State(row), date, jobs, records);
    }

    private OverviewScope Milestone(IGrouping<string, ShellJob> group)
    {
        var jobs = group.ToArray();
        var ids = jobs.Select(j => j.Id).ToHashSet();
        var date = jobs.SelectMany(j => Rows(j.Row, "history")).Select(r => Time(r))
            .Where(t => t != default).DefaultIfEmpty().Min();
        var records = All.Records.Where(r => Strings(r, "tasks").Any(ids.Contains)).ToArray();
        return new("stage." + group.Key, group.Key, "", "里程碑", date == default ? default : date.LocalDateTime, jobs, records, true);
    }

    internal static bool Participates(ShellJob job, string key) =>
        job.People.Any(p => Field(p, "role") == key) || job.Reports.Any(r => Field(r, "role") == key);

    internal JsonObject[] Members(OverviewScope scope) => scope == All ? _roles :
        _roles.Where(role => scope.Jobs.Any(job => Participates(job, Id(role)))).ToArray();

    // 总览图和成果页都先按提交成果的任务分组，
    // 再单独收集关联任务不在当前范围内的变更。
    internal static OverviewResult[] Results(OverviewScope scope)
    {
        var entries = Entries(scope).ToArray();
        // 多个任务复用同一画风时，只合并单独展示这张基准的卡片。独立送审和变更记录仍各自保留。
        var sources = entries.Where(e => e.Job != null && e.Changes.Length == 0 &&
            e.Files is [{ Ready: true, Image: true, Source: "画风基准" }] &&
            First(e.Job.Row, "changes", "verdict") == "" && Strings(e.Job.Row, "evidence").Length == 0).ToArray();
        if (sources.Length == 0) return entries.OrderByDescending(e => e.At).ToArray();
        var primary = entries.Except(sources).ToList();
        foreach (var group in sources.GroupBy(e => e.Files[0].Digest))
        {
            int index = primary.FindIndex(e => e.Files.Any(f => f.Selected && f.Image && f.Digest == group.Key));
            if (index < 0)
            {
                index = primary.Count;
                primary.Add(group.OrderByDescending(e => e.Files[0].Path.StartsWith("Art/", StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(e => e.At).First());
            }
            var owner = primary[index];
            primary[index] = owner with { AlsoUsedBy = owner.AlsoUsedBy.Concat(
                group.Where(e => e.Job != owner.Job).Select(e => e.Job!)).ToArray() };
        }
        return primary.OrderByDescending(e => e.At).ToArray();
    }

    private static IEnumerable<OverviewResult> Entries(OverviewScope scope)
    {
        var changes = scope.Records.Where(r => Field(r, "kind") == "change").ToArray();
        var byTask = changes.SelectMany(r => Strings(r, "tasks").Select(id => (id, r)))
            .ToLookup(pair => pair.id, pair => pair.r);
        var shown = new HashSet<JsonObject>();
        foreach (var job in scope.Jobs)
        {
            var files = job.Proofs.Where(file => file.Result)
                .DistinctBy(f => f.Selected ? f.ContentKey : f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
            var linked = byTask[job.Id].ToArray();
            if (linked.Length == 0 && files.Length == 0 && First(job.Row, "changes", "verdict") == "") continue;
            shown.UnionWith(linked);
            yield return new(job, linked, files);
        }
        foreach (var change in changes.Where(r => !shown.Contains(r)))
            yield return new(null, [change], []);
    }

    // “全部”链接要显示所选轮次的所有条目，需清除旧搜索词和状态筛选。
    // 其他视图和阅读器的状态保持不变。
    internal static void OpenList(DeskContext ctx, string route, string scope = "")
    {
        string prefix = route switch
        {
            "tasks" => "shell.tasks.",
            "tasks/waiting" => "shell.waiting.",
            "activity" => "shell.activity.",
            "team" => "people.team.",
            _ => "library." + route + "."
        };
        foreach (var key in ctx.Memory.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
            ctx.Memory.Remove(key);
        if (route == "activity") ctx.Memory[prefix + "group"] = "all";
        if (scope.Length > 0)
            ctx.Memory[prefix + (route == "tasks" ? "round" : "iteration")] = scope;
        ctx.Go(route);
    }

    internal static void ReadRecord(DeskContext ctx, JsonObject record)
    {
        var id = Id(record);
        ctx.Memory["library.record." + id + ".tab"] = "body";
        ctx.Go("record/" + id);
    }
}

internal sealed record OverviewResult(ShellJob? Job, JsonObject[] Changes, StudioProof[] Files)
{
    internal ShellJob[] AlsoUsedBy { get; init; } = [];
    internal DateTimeOffset At => Files.Select(f => f.At).Append(Job?.At ?? Time(Changes[0], "updatedAt")).Max();
    internal bool Match(string[] words)
    {
        if (words.Length == 0) return true;
        var changeText = Changes.Select(r => Join(Id(r), State(r), Title(r), Field(r, "after"),
            Field(r, "body"), Field(r, "before"), Field(r, "outcome")));
        return Matches(Join(Job?.Id ?? "", Job?.Title ?? "", Job?.Summary ?? "", Job?.Owner ?? "",
            Job == null ? "" : Field(Job.Row, "verdict"), string.Join(" ", changeText),
            string.Join(" ", AlsoUsedBy.Select(job => Join(job.Id, job.Title))),
            string.Join(" ", Files.Select(f => Join(f.Path, f.Label, f.Source, f.Model ? "模型" : "")))), words);
    }
}

// 此处不解析本地路径，也不请求文件内容。查看原件时，
// 复用任务阅读器的清单校验、MIME 处理和 Esc 按键逻辑。
internal sealed partial record StudioProof(ShellJob Job, int Index, string Path, string Digest, string Status,
    string Source, bool Result, DateTimeOffset At)
{
    internal string Name => Path[(Path.LastIndexOf('/') + 1)..];
    internal bool Ready => Index >= 0 && Status == "ok" && Digest.Length > 0 && Path.Length > 0 && !Model;
    internal bool Image => IsImage(Path);
    internal string Label => Ready ? "预览原件" : Status == "changed" ? "内容已变" :
        Model && Status is "ok" or "info" ? "模型文件" : "未能预览";

    internal void Open(DeskContext ctx)
    {
        if (!Ready) return;
        string prefix = "flow." + Job.Id + ".";
        ctx.Memory[prefix + "proofDirect"] = "1";
        ctx.Memory.Remove(prefix + "proofOrigin");
        ctx.Memory[prefix + "proofIndex"] = Index.ToString(CultureInfo.InvariantCulture);
        ctx.Memory[prefix + "proofFile"] = Path;
        ctx.Memory[prefix + "proofDigest"] = Digest;
        ctx.Go("task/" + Job.Id);
    }
}
