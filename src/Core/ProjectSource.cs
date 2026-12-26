using System.Text.Json;
using System.Text.RegularExpressions;
using static TeamProgress.Core.Json;

namespace TeamProgress.Core;

public sealed class ProjectSource(string registry)
{
    public string Registry { get; } = Path.GetFullPath(registry);
    // The installer also supports an isolated process with LOCALAPPDATA set
    // to a temporary profile. Keep both reads and WebView writes in that profile.
    public static string LocalData => Environment.GetEnvironmentVariable("LOCALAPPDATA") is { } local &&
        Path.IsPathFullyQualified(local) ? Path.GetFullPath(local) :
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string DefaultRegistry => RegistryFor(AppContext.BaseDirectory, LocalData,
        Environment.GetEnvironmentVariable("PRODUCER_DESK_REGISTRY"));

    // An installed desktop stays paired with its own command-line tools, even
    // if a second edition is present or the first project is not registered yet.
    public static string RegistryFor(string baseDirectory, string localData, string? configured = null)
    {
        if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured))
            return Path.GetFullPath(configured);
        const string product = "GameProducerWorkbench", legacy = "ProducerWorkbench";
        var app = new DirectoryInfo(baseDirectory);
        if (app.Name.Equals("App", StringComparison.OrdinalIgnoreCase) && app.Parent is { } home &&
            (home.Name.Equals(product, StringComparison.OrdinalIgnoreCase) ||
             home.Name.Equals(legacy, StringComparison.OrdinalIgnoreCase)))
            return Path.Combine(home.FullName, "projects.json");
        var current = Path.Combine(localData, product, "projects.json");
        var previous = Path.Combine(localData, legacy, "projects.json");
        return !File.Exists(current) && File.Exists(previous) ? previous : current;
    }

    private static ProjectRef[] Catalog(Files files, string registry)
    {
        var data = files.Read(registry);
        Require(data.Prop("schema").ValueKind == JsonValueKind.Number && data.Prop("schema").GetInt32() == 1 &&
            data.Prop("projects").ValueKind == JsonValueKind.Array, "项目清单格式不匹配。");
        var items = new List<ProjectRef>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in data.Rows("projects"))
        {
            if (row.Flag("archived")) continue;
            string id = row.Text("id"), key = row.Text("key"), name = row.Text("name"), root = row.Text("root");
            Require(id.Length is > 0 and <= 128 && ids.Add(id) && !string.IsNullOrWhiteSpace(name)
                && Regex.IsMatch(key, @"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,79}\z")
                && Path.IsPathFullyQualified(root), "登记信息不完整或项目重复。");
            items.Add(new(id, key, name, Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))));
        }
        return [.. items];
    }

    public ProjectRef[] Catalog() => Catalog(new Files(), Registry);
    public Snapshot Read(string id) => Load(id).Data;
    // Immutable input for previews. These records stay local and are never part
    // of the dashboard message. Opening a sheet does not reopen task ledgers.
    internal sealed record Input(WorkItem Task, JsonElement Row, JsonElement Flow);
    internal sealed record Result(ProjectRef[] Projects, ProjectRef Current, Snapshot Data, bool HasStages, Input[] Inputs)
    {
        internal bool SameEvidence(Result? other)
        {
            static bool Equal(JsonElement a, JsonElement b) => a.ValueKind == b.ValueKind &&
                (a.ValueKind == JsonValueKind.Undefined || JsonElement.DeepEquals(a, b));
            if (other == null || Current != other.Current || Inputs.Length != other.Inputs.Length) return false;
            for (int i = 0; i < Inputs.Length; i++)
            {
                var a = Inputs[i]; var b = other.Inputs[i];
                if (a.Task.Id != b.Task.Id || !Equal(a.Row.Prop("evidence"), b.Row.Prop("evidence")) ||
                    !Equal(a.Row.Prop("sha256"), b.Row.Prop("sha256")) || !Equal(a.Row.Prop("history"), b.Row.Prop("history")) ||
                    !Equal(a.Flow.Prop("events"), b.Flow.Prop("events"))) return false;
            }
            return true;
        }
    }

    private static void CheckIdentity(Files files, ProjectRef project)
    {
        files.Check(project.Root);
        var identity = files.Read(Path.Combine(project.Root, "Production", "Desk", "catalog", "project.json"));
        Require(identity.Text("id") == project.Id && identity.Text("key") == project.Key && identity.Text("name") == project.Name,
            "项目身份与登记信息不一致，已停止读取。");
    }
    internal void Verify(ProjectRef project)
    {
        var files = new Files();
        Require(Catalog(files, Registry).Contains(project), "项目登记已变更。");
        CheckIdentity(files, project);
    }

    internal Result Load(string id)
    {
        var files = new Files();
        var choices = Catalog(files, Registry);
        var project = choices.FirstOrDefault(p => p.Id == id)
            ?? throw new InvalidDataException("此项目已归档或已从本机移除。请选择其他项目。");
        CheckIdentity(files, project);
        string prod = Path.Combine(project.Root, "Production");
        string catalog = Path.Combine(prod, "Desk", "catalog");
        string tasks = Path.Combine(prod, "Tasks");
        string records = Path.Combine(prod, "Records");
        string Meta(string name) => Path.Combine(catalog, name + ".json");
        var excluded = files.Read(Meta("maintenance"));
        Require(excluded.Prop("tasks").ValueKind == JsonValueKind.Array && excluded.Prop("records").ValueKind == JsonValueKind.Array,
            "无法区分维护任务和项目任务，已暂停统计。");
        var maintenance = excluded.Rows("tasks").Select(t => t.GetString()).ToHashSet();
        var upkeep = excluded.Rows("records").Select(t => t.GetString()).ToHashSet();
        var roles = files.Read(Meta("roles"));
        Require(roles.ValueKind == JsonValueKind.Array);
        var names = new Dictionary<string, string>();
        var profiles = new List<RoleProfile>();
        var aliases = new HashSet<string>();
        foreach (var role in roles.Items())
        {
            string name = role.Text("name");
            Require(name.Length > 0 && role.Text("id").Length > 0, "岗位登记不完整。");
            names[role.Text("id")] = name;
            aliases.Add(role.Text("id"));
            aliases.Add(name);
            profiles.Add(new(role.Text("id"), name, role.Text("group"), role.Text("mission"),
                role.Text("deliverables"), role.Text("review"), role.Rows("aliases").Select(a => a.GetString()!).ToArray()));
            foreach (var alias in role.Rows("aliases"))
            {
                aliases.Add(alias.GetString()!);
                names[alias.GetString()!] = name;
            }
        }
        string Role(string key) => names.GetValueOrDefault(key, key);
        var members = files.Read(Meta("participation"), true);
        Require(members.ValueKind is JsonValueKind.Undefined or JsonValueKind.Array);
        var assigned = members.Items().ToLookup(row => row.Text("task"), row =>
            new Assignment(Role(row.Text("role")), row.Text("agent"), row.Text("part"), row.Text("report")));

        var desk = files.Read(Path.Combine(records, "desk.json"));
        Require(desk.Prop("activity").ValueKind == JsonValueKind.Array && desk.Prop("records").ValueKind == JsonValueKind.Object);
        var reports = desk.Rows("activity").ToLookup(row => row.Text("task"), row =>
            new Activity(Role(row.Text("role")), row.Text("agent"), row.Text("phase"), row.When(), row.Text("text")));
        var art = files.Read(Path.Combine(records, "art.json"), true);
        Require(art.ValueKind == JsonValueKind.Undefined ||
            (art.Prop("schema").ValueKind == JsonValueKind.Number && art.Prop("schema").GetInt32() == 1
                && art.Text("projectId") == project.Id && art.Prop("flows").ValueKind == JsonValueKind.Object),
            "工序表与当前项目不匹配。");
        var list = new List<WorkItem>();
        var inputs = new List<Input>();
        var warnings = new List<string>();
        if (Directory.Exists(tasks))
        {
            files.Check(tasks);
            foreach (var path in Directory.EnumerateFiles(tasks, "*.json", SearchOption.TopDirectoryOnly))
            {
                string taskId = Path.GetFileNameWithoutExtension(path);
                if (!taskId.StartsWith(project.Key + "-", StringComparison.OrdinalIgnoreCase)
                    || !Regex.IsMatch(taskId[(project.Key.Length + 1)..], @"\A[0-9]+\z")) continue;
                var row = files.Read(path);
                Require(row.Text("id") == taskId && !string.IsNullOrWhiteSpace(row.Text("title")),
                    "任务文件与编号不符，已停止更新。");
                if (row.Flag("maintenance")) maintenance.Add(taskId);
                if (maintenance.Contains(taskId)) continue;
                var state = row.Text("status");
                Require(state is "queued" or "active" or "review" or "done" or "blocked" or "cancelled",
                    $"任务 {taskId} 有未知状态。");
                var history = row.Rows("history").Select(h =>
                    new Change(h.Text("action"), h.When(), h.First("reason", "verdict", "changes", "note"))).ToArray();
                Require(history.Length > 0 && history.All(h => h.At > 0), $"任务 {taskId} 缺少有效的时间记录。");
                var flow = art.Prop("flows").Prop(taskId);
                Stage[] stages = [];
                var events = new List<StageChange>();
                if (flow.ValueKind != JsonValueKind.Undefined)
                {
                    if (flow.Text("taskCreatedAt") == row.Rows("history").FirstOrDefault().Text("at")
                        && flow.When("taskCreatedAt") > 0)
                        stages = ReadStages(flow, Role, events);
                    else warnings.Add($"{taskId} 工序和任务创建时间不一致，未计入工序统计。");
                }
                var since = history.FirstOrDefault()?.At ?? 0;
                var updates = reports[taskId].Where(r => r.At >= since).Reverse().OrderByDescending(r => r.At).ToArray();
                var owner = Role(row.Text("owner"));
                var reviewer = Role(row.Text("reviewer"));
                var contributors = assigned[taskId].ToList();
                // Owner and reviewer can be free-form captions. Only registered aliases establish roles.
                foreach (var (caption, part) in new[] { (row.Text("owner"), "主责"), (row.Text("reviewer"), "复核") })
                    if (aliases.Contains(caption) && !contributors.Any(a => a.Role == Role(caption) && a.Part == part))
                        contributors.Add(new(Role(caption), "", part, ""));
                foreach (var person in stages.Select(s => s.Role).Distinct())
                    if (person.Length > 0 && !contributors.Any(a => a.Role == person))
                        contributors.Add(new(person, "", "参与", ""));
                // A rework can leave a queued stage unchanged. Its event still updates the task.
                var at = history.Select(h => h.At).Concat(events.Select(e => e.At))
                    .Concat(updates.Select(r => r.At)).DefaultIfEmpty().Max();
                list.Add(new(taskId, row.Text("title"), state, owner, reviewer,
                    row.Text("goal"), row.Text("changes"), row.Text("risk"), row.Text("reason"), row.Text("verdict"),
                    row.Text("milestone"), at, history, updates, [.. contributors], stages, [.. events],
                    row.Rows("accept").Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!).ToArray(),
                    new(row.Rows("evidence").Count(), history.LastOrDefault(h => h.Action is "review" or "submit")?.At ?? 0)));
                inputs.Add(new(list[^1], row, stages.Length > 0 ? flow : default));
            }
        }
        var iterations = Rounds(desk, list, maintenance, upkeep, out var notes);
        var current = iterations.FirstOrDefault(r => !r.Archived);
        if (!Files.Unchanged(files.Seen)) throw new IOException("正在保存进度。");
        return new(choices, project, new(project.Id, current?.Version ?? "", current?.Title ?? "", current?.State ?? "",
            list.OrderByDescending(j => j.Updated).ThenBy(j => j.Id, StringComparer.Ordinal).ToArray(), [.. warnings], [.. profiles], iterations, TaskLinks(inputs), notes),
            art.ValueKind != JsonValueKind.Undefined, [.. inputs]);
    }

    private static IEnumerable<string> Ids(JsonElement row, string field)
    {
        var value = row.Prop(field);
        if (value.ValueKind == JsonValueKind.String) yield return value.GetString()!;
        else foreach (var entry in value.Items())
            if (entry.ValueKind == JsonValueKind.String) yield return entry.GetString()!;
    }
    // Only typed task links with two known endpoints can imply ordering.
    // Free text and shared files are separate, non-blocking relationships.
    private static TaskLink[] TaskLinks(List<Input> inputs)
    {
        var known = inputs.Select(i => i.Task.Id).ToHashSet();
        var links = new HashSet<TaskLink>();
        foreach (var input in inputs)
        {
            var id = input.Task.Id;
            void Add(string field, string kind, bool reverse)
            {
                foreach (var target in Ids(input.Row, field))
                    if (id != target && known.Contains(target))
                        links.Add(reverse ? new(target, id, kind) : new(id, target, kind));
            }
            foreach (var field in new[] { "dependsOn", "depends_on", "dependencies", "blockedBy", "blocked_by", "predecessors" }) Add(field, "requires", true);
            foreach (var field in new[] { "blocks", "successors" }) Add(field, "requires", false);
            foreach (var field in new[] { "parentTask", "parent_task", "parent" }) Add(field, "parent", true);
            foreach (var field in new[] { "subtasks", "children" }) Add(field, "parent", false);
        }
        return [.. links];
    }

    // Iterations can link to tasks from either side. Do not infer a version from a filename or a timestamp.
    private static Iteration[] Rounds(JsonElement desk, List<WorkItem> tasks, HashSet<string?> maintenance, HashSet<string?> excluded, out ProjectNote[] notes)
    {
        var records = desk.Prop("records").Pairs().Where(p => !excluded.Contains(p.Name))
            .Select(p => (Id: p.Name, Row: p.Value.Items().LastOrDefault())).Where(p => !p.Row.Flag("maintenance"))
            .Where(p => !p.Row.Rows("tasks").Any() || p.Row.Rows("tasks").Any(t => !maintenance.Contains(t.GetString()))).ToArray();
        var known = tasks.Select(t => t.Id).ToHashSet();
        var noteIds = records.Select(p => p.Id).ToHashSet();
        notes = records.Where(p => p.Row.Text("kind") is "decision" or "discussion" or "proposal" or "memory" or "change")
            .Select(p => new ProjectNote(p.Id, p.Row.Text("kind"), p.Row.Text("title"), p.Row.Text("state"), p.Row.First("outcome", "body", "after", "reason"),
                p.Row.Text("iteration"), p.Row.Flag("archived"), Math.Max(p.Row.When("updatedAt"), p.Row.When("createdAt")),
                Ids(p.Row, "tasks").Where(known.Contains).Distinct().ToArray(),
                Ids(p.Row, "links").Where(id => id != p.Id && noteIds.Contains(id)).Distinct().ToArray(),
                p.Row.Text("area"), p.Row.Text("source"), p.Row.Text("body"), p.Row.Text("reason"),
                p.Row.Text("before"), p.Row.Text("after"))).ToArray();
        var result = new List<Iteration>();
        foreach (var (key, row) in records.Where(p => p.Row.Text("kind") == "iteration"))
        {
            var references = records.Where(p => p.Id == key || p.Row.Text("iteration") == key && !p.Row.Flag("archived"))
                .SelectMany(p => p.Row.Rows("tasks")).Select(t => t.GetString()).ToHashSet();
            var ids = tasks.Where(t => t.Milestone == key || references.Contains(t.Id)).Select(t => t.Id).ToArray();
            var state = row.Text("state");
            result.Add(new(key, row.Text("version"), row.Text("title"), state, row.Text("body"), row.First("outcome", "after"),
                row.When("createdAt"), ids, row.Flag("archived") || state.Contains("取消") || state.Contains("撤回")));
        }
        foreach (var group in tasks.Where(t => t.Milestone != "" && !excluded.Contains(t.Milestone)
            && result.All(r => r.Id != t.Milestone && !r.Tasks.Contains(t.Id))).GroupBy(t => t.Milestone).ToArray())
            result.Add(new(group.Key, "", group.Key, "里程碑", "", "", group.Max(t => t.Updated), group.Select(t => t.Id).ToArray(), false));
        return result.OrderBy(r => r.Archived).ThenBy(r => r.State == "里程碑")
            .ThenByDescending(r => r.State is "进行中" or "执行中").ThenByDescending(r => r.At).ToArray();
    }

    // The sequence in the ledger is authoritative. Reopening one stage invalidates completed work downstream.
    private static Stage[] ReadStages(JsonElement flow, Func<string, string> role, List<StageChange> changes)
    {
        Require(flow.Prop("stages").ValueKind == JsonValueKind.Array && flow.Prop("events").ValueKind == JsonValueKind.Array);
        var stages = flow.Rows("stages").Select(s => new Stage(s.Text("id"), s.Text("title"), role(s.Text("role"))) { Optional = s.Flag("optional") }).ToArray();
        Require(stages.All(s => s.Id.Length != 0 && s.Title.Length != 0)
            && stages.Select(s => s.Id).Distinct().Count() == stages.Length, "工序定义缺失或编号重复。");
        var index = stages.Select((stage, i) => (stage.Id, i)).ToDictionary(v => v.Id, v => v.i);
        foreach (var entry in flow.Rows("events"))
        {
            var action = entry.Text("action");
            if (action is "authorize" or "revoke") continue;
            var key = action is "reserve" or "settle" ? "tripo" : entry.Text("stage");
            Require(index.TryGetValue(key, out int pos), "工序记录引用了未知步骤。");
            var item = stages[pos];
            // A charge with unknown outcome suspends the step until explicitly resumed.
            // No service calls, credit amounts or external identifiers are needed here.
            if (action == "settle" && entry.Text("result") == "unknown") action = "block";
            if (action == "assign") item.Role = role(entry.Text("role"));
            changes.Add(new(item.Id, item.Title, action, item.Role, entry.When(), entry.Text("note")));
            if (action == "rework")
            {
                foreach (var next in stages.Skip(pos))
                {
                    if (next.State == "queued") continue;
                    next.State = "queued";
                    next.Note = entry.Text("note");
                    next.At = entry.When();
                }
                continue;
            }
            item.State = action switch
            {
                "start" or "resume" => "active",
                "done" => "done",
                "skip" => "skipped",
                "block" => "blocked",
                "assign" or "reserve" or "settle" => item.State,
                _ => throw new InvalidDataException("存在尚未支持的工序状态，请检查记录。")
            };
            item.Note = entry.Text("note");
            item.At = entry.When();
        }
        return stages;
    }
}
