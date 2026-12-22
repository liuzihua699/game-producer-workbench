using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.OverviewData;

namespace GameProducerWorkbench;

// The graph follows the ledger's history. A version number can be used on more than one
// iteration, including an abandoned attempt. Only record IDs identify a round.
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

        // The portfolio supplies the same current version as the project switcher.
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
        // Match a complete leading milestone ID, never a substring of a different ID or
        // of a release number. Cross-referenced older decisions cannot import older jobs.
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

    // Both the graph and the results page group by submission, followed by
    // changes whose referenced tasks are outside this scope.
    internal static OverviewResult[] Results(OverviewScope scope) =>
        Entries(scope).OrderByDescending(e => e.At).ToArray();

    private static IEnumerable<OverviewResult> Entries(OverviewScope scope)
    {
        var changes = scope.Records.Where(r => Field(r, "kind") == "change").ToArray();
        var byTask = changes.SelectMany(r => Strings(r, "tasks").Select(id => (id, r)))
            .ToLookup(pair => pair.id, pair => pair.r);
        var shown = new HashSet<JsonObject>();
        foreach (var job in scope.Jobs)
        {
            var files = StudioProof.For(job);
            var linked = byTask[job.Id].ToArray();
            if (linked.Length == 0 && files.Length == 0 && First(job.Row, "changes", "verdict") == "") continue;
            shown.UnionWith(linked);
            yield return new(job, linked, files);
        }
        foreach (var change in changes.Where(r => !shown.Contains(r)))
            yield return new(null, [change], []);
    }

    // These are explicit "all" links. Old search terms and status filters would hide
    // valid entries from the selected round. Keep unrelated views and reader state intact.
    internal static void OpenList(DeskContext ctx, string route, string scope = "")
    {
        string prefix = route switch
        {
            "tasks" => "shell.tasks.",
            "tasks/waiting" => "shell.waiting.",
            "team" => "people.team.",
            _ => "library." + route + "."
        };
        foreach (var key in ctx.Memory.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
            ctx.Memory.Remove(key);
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
    internal DateTimeOffset At => Job?.At ?? Time(Changes[0], "updatedAt");
    internal bool Match(string[] words)
    {
        if (words.Length == 0) return true;
        var changeText = Changes.Select(r => Join(Id(r), State(r), Title(r), Field(r, "after"),
            Field(r, "body"), Field(r, "before"), Field(r, "outcome")));
        return Matches(Join(Job?.Id ?? "", Job?.Title ?? "", Job?.Summary ?? "", Job?.Owner ?? "",
            Job == null ? "" : Field(Job.Row, "verdict"), string.Join(" ", changeText),
            string.Join(" ", Files.Select(f => Join(f.Path, f.Label)))), words);
    }
}

// Do not resolve a local path or request any bytes here. Reuse the task reader's existing
// manifest validation, MIME handling and Esc behaviour when an original is requested.
internal sealed record StudioProof(ShellJob Job, int Index, string Path, string Digest, string Status)
{
    internal string Name => Path[(Path.LastIndexOf('/') + 1)..];
    internal bool Ready => Status == "ok" && Digest.Length > 0 && Path.Length > 0;
    internal bool Image => System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".jpg" or ".png" or ".webp" or ".jpeg";
    internal string Label => Ready ? "预览原件" : Status == "changed" ? "内容已变" : "未能预览";

    internal static StudioProof[] For(ShellJob job)
    {
        var digests = OverviewData.Strings(job.Row, "sha256");
        var states = OverviewData.Strings(job.Row, "evidenceStatus");
        return OverviewData.Strings(job.Row, "evidence").Select((path, i) => new StudioProof(job, i, path,
            digests.ElementAtOrDefault(i) ?? "", states.ElementAtOrDefault(i) ?? "")).ToArray();
    }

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
