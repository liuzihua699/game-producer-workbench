using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameProducerWorkbench;

internal sealed class ShellJob
{
    internal readonly JsonObject Row;
    internal readonly JsonObject[] People, Reports, Latest;
    internal readonly DateTimeOffset At;
    internal readonly string Id, Title, State, Owner, Stage, Label, Tone, Glyph, SearchText;
    internal readonly string ListLabel, ListTone;
    internal readonly bool IsLive, ForDiscussion;
    private readonly ShellIndex _index;
    private StudioProof[]? _proofs;
    internal StudioProof[] Proofs => _proofs ??= StudioProof.For(this, _index.LiveRecords);

    internal ShellJob(JsonObject row, ShellIndex index)
    {
        Row = row;
        _index = index;
        Id = ShellIndex.Field(row, "id");
        Title = ShellIndex.Field(row, "title");
        State = ShellIndex.Field(row, "status");
        Owner = ShellIndex.Field(row, "owner");
        Stage = ShellIndex.Field(row, "milestone");
        IsLive = State is "active" or "review";
        ForDiscussion = State == "queued" && (Stage.Contains("讨论") || index.LiveRecords.Any(record =>
            ShellIndex.Field(record, "kind") == "discussion" && ShellIndex.Field(record, "state") == "待讨论"
            && record["tasks"] is JsonArray ids && ids.Any(id => id?.ToString() == Id)));
        (Label, Tone, Glyph) = State switch
        {
            "active" => ("进行中", "blue", "play"),
            "review" => ("待复核", "violet", "tasks"),
            "queued" => (ForDiscussion ? "待讨论" : "待派单", "orange", ForDiscussion ? "discussion" : "clock"),
            "blocked" => ("已暂停", "red", "pause"),
            "done" => ("已完成", "green", "check"),
            "cancelled" => ("已取消", "gray", "x"),
            _ => ("未标注", "gray", "help")
        };
        // 任务是否完成和变更是否保留分别判断。只有当前关联的游戏变更结论一致，
        // 才能为整项任务标注统一结果。
        string outcome = "";
        if (State == "done" && !ShellIndex.IsMaintenance(row))
        {
            var states = index.LiveRecords.Where(r => ShellIndex.Field(r, "kind") == "change" &&
                    !ShellIndex.IsMaintenance(r) && r["tasks"] is JsonArray ids && ids.Any(id => id?.ToString() == Id))
                .Select(r => ShellIndex.Field(r, "state")).Distinct().Take(2).ToArray();
            outcome = states switch
            {
                ["已撤回"] => "改动已撤回",
                ["未采纳"] => "未采纳",
                _ => ""
            };
        }
        ListLabel = outcome == "" ? Label : outcome + " · 任务" + Label;
        ListTone = outcome == "" ? Tone : "orange";
        People = index.Participants[Id].ToArray();
        Reports = index.Reports[Id].ToArray();
        // 时间戳相同时，以台账中靠后的记录为准。并行分工仍分别处理。
        Latest = Reports.Reverse().DistinctBy(r => (ShellIndex.Field(r, "role"), ShellIndex.Field(r, "agent")))
            .OrderByDescending(r => ShellIndex.Time(r)).ToArray();
        At = ShellIndex.Rows(row, "history").Concat(Latest).Select(r => ShellIndex.Time(r))
            .DefaultIfEmpty().Max();
        var parties = People.Concat(Reports).ToArray();
        SearchText = string.Join(" ", ListLabel, ShellIndex.Flatten(row), string.Join(" ", parties.Select(p =>
            index.NameOf(p) + " " + ShellIndex.Phase(p) + " " + ShellIndex.Flatten(p))));
    }

    internal (string Person, string Part, string Agent) Assignment(ShellIndex index, JsonObject? report)
    {
        var agent = report == null ? "" : ShellIndex.Field(report, "agent");
        var candidates = report == null ? People.Where(p => ShellIndex.Field(p, "part") == "主责").ToArray() :
            People.Where(p => ShellIndex.Field(p, "role") == ShellIndex.Field(report, "role")).ToArray();
        var assignment = candidates.FirstOrDefault(p => ShellIndex.Field(p, "agent") == agent)
            ?? (candidates.Length == 1 && (agent == "" || ShellIndex.Field(candidates[0], "agent") == "") ? candidates[0] : null);
        var person = report ?? assignment;
        if (assignment != null && agent == "") agent = ShellIndex.Field(assignment, "agent");
        string name = person != null ? index.NameOf(person) : Owner;
        var part = assignment != null ? ShellIndex.Field(assignment, "part") : report == null ? "主责" : "回报";
        return (name, part, agent);
    }

    internal string Summary => State switch
    {
        "done" or "review" => ShellIndex.First(Row, "changes", "verdict", "goal"),
        "blocked" or "cancelled" => ShellIndex.First(Row, "reason", "goal"),
        "active" when ShellIndex.Field(Row, "verdict") != "" => "退回修改 · " + ShellIndex.Field(Row, "verdict"),
        _ => ShellIndex.Field(Row, "goal")
    };
}

internal sealed record ShellPending(string Category, string Label, string Tone, string Ref, string Title,
    string Owner, string Summary, string Route, DateTimeOffset At, string ArtStage = "")
{
    internal void Open(DeskContext context)
    {
        if (ArtStage != "")
        {
            // 从待办直达需要查看的工序，即使上一次停在任务图或其他工序。
            string key = $"flow.{Ref}.";
            FlowPage.ClearPreview(context.Memory, Ref);
            context.Memory[key + "diagram"] = "art";
            context.Memory[key + "art.stage"] = ArtStage;
            context.Memory[key + "art.compact"] = "panel";
            context.Memory.Remove(key + "y.Art." + ArtStage);
        }
        else if (Route.StartsWith("record/", StringComparison.Ordinal))
            context.Memory["library.record." + Ref + ".tab"] = "body";
        context.Go(Route);
    }
}

internal sealed record ShellEvent(string Group, string Title, string Ref, string Body, string Route,
    DateTimeOffset At, string SearchText, string Summary, bool Progress = true);

internal sealed record ShellEntry(string Group, string Icon, string Label, string Id, string Title,
    string Route, string Preview, string Text, IEnumerable<(string Source, string Value)> Excerpts,
    bool Maintenance = false, bool Archived = false, MemoryStatus? Memory = null);

/// <summary>每个已加载的修订版本只有一份只读索引，宿主轮询时不重建。</summary>
internal sealed class ShellIndex
{
    internal readonly JsonObject Data;
    internal readonly JsonObject[] Records, Roles, LiveRecords;
    internal readonly ShellJob[] Jobs;
    internal readonly ShellPending[] Pending;
    internal readonly ILookup<string, JsonObject> Participants, Reports;
    internal readonly Dictionary<string, ShellJob> ById;
    internal readonly Dictionary<string, string> RoleNames;
    internal readonly string Warning;
    private readonly JsonObject[] _activity;
    private ShellEvent[]? _events;
    private ShellEntry[]? _entries;
    internal ShellEvent[] Events => _events ??= ReadEvents().Reverse().OrderByDescending(e => e.At).ToArray();
    internal ShellEntry[] Entries => _entries ??= ReadEntries().ToArray();

    internal ShellIndex(JsonObject data)
    {
        Data = data;
        Records = Rows(data, "records").ToArray();
        Roles = Rows(data, "roles").ToArray();
        RoleNames = Roles.ToDictionary(r => Field(r, "id"), r => Field(r, "name"));
        RoleNames["project"] = "项目公共";
        LiveRecords = Records.Where(r => !Archived(r)).OrderByDescending(r => Time(r, "updatedAt")).ToArray();
        _activity = Rows(data, "activity").ToArray();
        Participants = Rows(data, "participation").ToLookup(r => Field(r, "task"));
        Reports = _activity.ToLookup(r => Field(r, "task"));
        Jobs = Rows(data, "tasks").Select(row => new ShellJob(row, this))
            .OrderByDescending(job => job.At).ThenByDescending(job => job.Id, StringComparer.Ordinal).ToArray();
        ById = Jobs.ToDictionary(job => job.Id);
        Pending = Waiting().OrderBy(p => p.Category switch
        {
            "美术跟进" => 0, "待讨论与确认" => 1, "已暂停" => 2, _ => 3
        }).ThenByDescending(p => p.At).ToArray();
        Warning = data["warnings"] is JsonArray warnings ? string.Join("\n", warnings.Select(w => w?.ToString())) : "";
    }

    internal static string Field(JsonObject row, string field) => row[field]?.ToString() ?? "";
    internal static string First(JsonObject row, params string[] fields) =>
        fields.Select(key => Field(row, key)).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
    internal static IEnumerable<JsonObject> Rows(JsonObject row, string key) =>
        row[key] is JsonArray rows ? rows.OfType<JsonObject>() : [];
    internal string NameOf(JsonObject row) => RoleNames.GetValueOrDefault(Field(row, "role"), Field(row, "role"));
    internal static bool Archived(JsonObject row) => row["archived"]?.GetValue<bool>() == true;
    internal static bool IsMaintenance(JsonObject row) => row["maintenance"]?.GetValue<bool>() == true;
    internal static DateTimeOffset Time(JsonObject row, string key = "at") =>
        DateTimeOffset.TryParse(Field(row, key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            ? at.ToLocalTime() : default;
    internal static string Full(DateTimeOffset at) => at == default ? "时间未记录" : at.ToString("yyyy-MM-dd HH:mm:ss");
    internal static string Short(DateTimeOffset at) =>
        at == default ? "—" : at.Date == DateTime.Today ? at.ToString("HH:mm:ss")
        : at.Year == DateTime.Today.Year ? at.ToString("MM-dd HH:mm") : at.ToString("yyyy-MM-dd");
    internal static string Kind(JsonObject row) => Field(row, "kind") switch
    {
        "discussion" => "讨论", "decision" => "决定", "change" => "变更", "memory" => "记忆",
        "iteration" => "迭代", _ => "记录"
    };
    internal static string Phase(JsonObject report) => Field(report, "phase") switch
    {
        "working" => "处理中", "review" => "复核中", "waiting" => "等待中", "paused" => "已暂停",
        "done" => "已交回", _ => ""
    };
    // 回报的状态显示和刷新时间都要与 service/state.py::_report_label 保持一致。
    internal static DateTimeOffset? ReportExpiry(JsonObject report) =>
        Field(report, "phase") is "working" or "review" or "waiting" ? Time(report).AddMinutes(15) : null;

    internal static string Step(ShellJob job, JsonObject report)
    {
        if (!job.IsLive) return job.Label;
        if (ReportExpiry(report) is { } deadline && deadline < DateTimeOffset.Now)
            return "等待新回报";
        return job.State == "review" && Field(report, "phase") == "working" ? job.Label : Phase(report);
    }

    internal static string Flatten(JsonNode? node) => node switch
    {
        JsonObject obj => string.Join(" ", obj.Select(p => Flatten(p.Value))),
        JsonArray arr => string.Join(" ", arr.Select(Flatten)),
        _ => node?.ToString() ?? ""
    };

    internal static string[] Terms(string query) => query.Split((char[]?)null,
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    internal static bool Matches(string text, string[] terms) =>
        terms.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    internal IEnumerable<IGrouping<string, ShellEvent>> ActivityGroups(string group, string[] terms) =>
        Events.Where(e => (group == "all" || group == e.Group || group == "progress" && e.Progress)
                && Matches(e.SearchText + " " + e.Group, terms))
            .GroupBy(e => e.Route);

    // 即使游戏文档提到已归档的维护任务，也优先返回 ID 完全匹配的条目。
    internal static ShellEntry[] Find(ShellEntry[] entries, string group, string[] terms)
    {
        int Score(ShellEntry entry) => terms.Sum(term =>
            entry.Title.Equals(term, StringComparison.OrdinalIgnoreCase) ? 24 :
            entry.Id.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? 15 :
            entry.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ? 8 : 0);
        return entries.Where(entry => (group == "全部" || entry.Group == group) &&
                Matches(entry.Id + " " + entry.Label + " " + (entry.Maintenance ? "工作台维护 " : "") + entry.Text, terms))
            .OrderByDescending(entry => terms.Contains(entry.Id, StringComparer.OrdinalIgnoreCase))
            .ThenBy(entry => entry.Maintenance)
            .ThenBy(entry => entry.Archived)
            .ThenByDescending(Score).ToArray();
    }

    private IEnumerable<ShellPending> Waiting()
    {
        // 工序与整项任务的状态独立。已结束的任务不再催办，费用异常仍需核对。
        var art = Jobs.Where(j => FlowPage.HasArt(j.Row)).Select(ArtIssue).OfType<ShellPending>()
            .ToDictionary(p => p.Ref);
        foreach (var item in art.Values) yield return item;
        // 待讨论记录及其关联的待安排任务合并为一项待办。
        var queued = Jobs.Where(t => t.State == "queued").ToArray();
        foreach (var row in LiveRecords.Where(r => Field(r, "kind") is "discussion" or "decision"))
        {
            var state = Field(row, "state");
            if (!state.StartsWith('待') && !state.StartsWith("等待", StringComparison.Ordinal)) continue;
            if (row["tasks"] is JsonArray { Count: > 0 } ids)
            {
                // 历史记录中保留原讨论。只有确认全部关联任务都已完成或取消，
                // 才能将这项讨论从待办中移除。
                var linked = ids.Select(id => ById.GetValueOrDefault(id?.ToString() ?? "")).ToArray();
                if (linked.All(job => job?.State is "done" or "cancelled")) continue;
                if (linked.Any(job => job is { State: "queued", ForDiscussion: true })) continue;
            }
            var id = Field(row, "id");
            yield return new("待讨论与确认", state, "orange", id, Field(row, "title"), Field(row, "author"),
                Field(row, "body"), "record/" + id, Time(row, "updatedAt"));
        }
        foreach (var job in queued.OrderByDescending(t => t.ForDiscussion).Concat(Jobs.Where(t => t.State == "blocked")))
        {
            if (art.ContainsKey(job.Id)) continue;
            yield return new(job.ForDiscussion ? "待讨论与确认" : job.State == "queued" ? "待制作人安排" : "已暂停",
                job.Label, job.Tone, job.Id, job.Title, job.Owner, job.Summary, "task/" + job.Id, job.At);
        }
    }

    private static ShellPending? ArtIssue(ShellJob job)
    {
        var flow = job.Row["artFlow"]!.AsObject();
        var stages = Rows(flow, "stages").ToArray();
        bool Flag(string key) => flow[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
        ShellPending Issue(JsonObject step, string label, string summary, string tone = "orange")
        {
            var stamp = Time(step);
            return new(job.State == "blocked" ? "已暂停" : "美术跟进", label, tone, job.Id, job.Title,
                job.Owner, summary, "task/" + job.Id, stamp == default ? job.At : stamp, Field(step, "id"));
        }
        if (stages.FirstOrDefault(s => Field(s, "id") == "tripo") is { } tripo)
        {
            if (Flag("pending")) return Issue(tripo, "扣款待核对", "Tripo 扣款待核对，请先查看积分记录。");
            if (Flag("overBudget")) return Issue(tripo, "超预算", "Tripo 积分已超预算，请查看实扣与预算记录。", "red");
        }
        if (job.State is "done" or "cancelled") return null;
        if (stages.FirstOrDefault(s => Field(s, "status") == "blocked") is { } blocked)
            return Issue(blocked, "工序阻塞", OverviewData.Join(Field(blocked, "title"), Field(blocked, "note")), "red");
        if (!Flag("directionGate")) return null;
        foreach (var stage in stages.Where(s => Field(s, "status") == "done"))
        {
            var files = Rows(stage, "evidence").ToArray();
            bool missing = files.Length == 0 && Field(stage, "id") is "studies" or "critique" or "direction";
            if (missing || files.Any(file => Field(file, "status") != "ok"))
                return Issue(stage, "原件待核对", $"「{Field(stage, "title")}」的原件缺失、已变化或无法核对，请先查看工序证据。", "red");
        }
        if (job.State != "blocked" &&
            stages.Any(s => Field(s, "id") == "studies" && Field(s, "status") == "done") &&
            stages.Any(s => Field(s, "id") == "critique" && Field(s, "status") == "done") &&
            stages.FirstOrDefault(s => Field(s, "id") == "direction" && Field(s, "status") is "queued" or "active") is { } choice)
            return Issue(choice, "待选画风", "独立审美复核已完成。查看试稿和复核意见，在项目对话中确认画风。", "violet");
        return null;
    }

    private static string ActionLabel(JsonObject row) => Field(row, "action") switch
    {
        "new" => "创建任务", "start" => "开工", "review" => "提交复核", "approve" => "复核通过",
        "rework" => "退回修改", "block" => "暂停任务", "resume" => "恢复任务", "cancel" => "取消任务",
        _ => "更新任务"
    };

    private IEnumerable<ShellEvent> ReadEvents()
    {
        foreach (var entry in _activity)
        {
            var agent = Field(entry, "agent");
            var id = Field(entry, "task");
            var title = NameOf(entry) + (agent == "" ? "" : " · " + agent) + " · " + Phase(entry);
            yield return new("工作回报", title, id, Field(entry, "text"), "task/" + id, Time(entry),
                string.Join(" ", title, ById.GetValueOrDefault(id)?.Title, Flatten(entry)), Field(entry, "text"));
        }
        foreach (var job in Jobs)
        foreach (var entry in Rows(job.Row, "history"))
        {
            var actor = First(entry, "reviewer", "owner");
            var title = (actor == "" ? job.Owner : actor) + " · " + ActionLabel(entry);
            var detail = First(entry, "reason", "verdict", "changes");
            if (detail == "" && Field(entry, "action") == "new") detail = Field(job.Row, "goal");
            yield return new("任务流转", title, job.Id, job.Title + (detail == "" ? "" : " · " + detail),
                "task/" + job.Id, Time(entry), string.Join(" ", job.Id, title, job.Title, detail, Flatten(entry)), detail);
        }
        foreach (var row in Records)
        foreach (var entry in Rows(row, "history"))
        {
            var id = Field(row, "id");
            var rev = Field(entry, "rev");
            var title = Field(entry, "author") + " · " + (rev == "1" ? "登记" : "修订") + Kind(row) + " · 第 " + rev + " 版";
            var summary = First(entry, "body", "outcome", "reason");
            var body = Field(entry, "title") + " · " + (Archived(entry) ? "已归档" : Field(entry, "state"))
                + (summary == "" ? "" : "\n" + summary);
            yield return new("项目记录", title, id, body, "record/" + id, Time(entry, "updatedAt"),
                string.Join(" ", id, title, body, Flatten(entry)), summary,
                !Archived(row) && Field(row, "kind") is "change" or "decision");
        }
    }

    // 全文搜索覆盖整个台账，预览每次只显示一个便于阅读的字段。
    private static IEnumerable<(string Source, string Value)> Fields(JsonObject row, string source, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (row[key] is JsonArray list)
            {
                foreach (var item in list.OfType<JsonValue>())
                    if (item.TryGetValue<string>(out var value)) yield return (source, value);
            }
            else if (row[key] is JsonValue item && item.TryGetValue<string>(out var value))
                yield return (source, value);
        }
    }

    private IEnumerable<(string Source, string Value)> TaskExcerpts(ShellJob job)
    {
        foreach (var detail in Fields(job.Row, "任务", "goal", "changes", "reason", "verdict", "reviewer", "risk", "accept"))
            yield return detail;
        foreach (var report in job.Reports.Reverse())
        {
            string actor = Field(report, "agent");
            if (actor == "") actor = NameOf(report);
            yield return ("工作回报", actor + " · " + Field(report, "text"));
        }
        foreach (var person in job.People)
        {
            string agent = Field(person, "agent");
            yield return ("任务分工", NameOf(person) + (agent == "" ? "" : " · " + agent) + " · " + Field(person, "part"));
            yield return ("分工说明", Field(person, "report"));
        }
        foreach (var entry in Rows(job.Row, "history").Reverse())
            foreach (var detail in Fields(entry, ActionLabel(entry), "reason", "changes", "verdict", "reviewer", "risk"))
                yield return detail;
    }

    private IEnumerable<(string Source, string Value)> RecordExcerpts(JsonObject row)
    {
        var history = Rows(row, "history").Reverse().Where(r => Field(r, "rev") != Field(row, "rev"));
        foreach (var entry in history.Prepend(row))
        {
            string revision = entry == row ? "" : "第 " + Field(entry, "rev") + " 版";
            foreach (var task in Fields(entry, revision == "" ? "关联任务" : revision + "关联任务", "tasks"))
            {
                var title = ById.GetValueOrDefault(task.Value)?.Title;
                yield return (task.Source, task.Value + (title == null ? "" : " · " + title));
            }
            foreach (var link in Fields(entry, revision == "" ? "关联记录" : revision + "关联记录", "links", "iteration"))
                yield return link;
            foreach (var detail in Fields(entry, revision == "" ? "记录" : revision,
                "title", "body", "before", "after", "outcome", "reason", "state", "author", "area", "version"))
                yield return detail;
        }
    }

    private IEnumerable<ShellEntry> ReadEntries()
    {
        foreach (var job in Jobs)
            yield return new("任务", "tasks", job.ListLabel, job.Id, job.Title, "task/" + job.Id, job.Owner + " · " + job.Stage,
                job.SearchText, TaskExcerpts(job), IsMaintenance(job.Row));
        foreach (var role in Roles)
        {
            var id = Field(role, "id");
            yield return new("岗位", "user", Field(role, "group"), id, Field(role, "name"), "role/" + id,
                Field(role, "mission"), Flatten(role), Fields(role, "岗位", "description", "deliverables", "review", "aliases"));
        }
        foreach (var row in Records.OrderByDescending(r => Time(r, "updatedAt")))
        {
            var id = Field(row, "id");
            var memory = MemoryStatus.For(row);
            string status = memory?.RowLabel ?? (Archived(row) ? "已归档" : "");
            yield return new(memory != null ? "记忆" : "记录", memory != null ? "memory" : "file",
                Kind(row) + (status == "" ? "" : " · " + status), id, Field(row, "title"), "record/" + id,
                Field(row, "body"), string.Join(" ", Kind(row), NameOf(row), memory?.Label, Flatten(row)), RecordExcerpts(row),
                IsMaintenance(row), Archived(row), memory);
        }
    }
}
