using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameProducerWorkbench;

internal sealed partial class PeopleView
{
    private static string Field(JsonObject row, string key) => row[key]?.ToString() ?? "";
    private static bool Flag(JsonObject row, string key) => row[key]?.GetValue<bool>() == true;
    private static IEnumerable<JsonObject> Rows(JsonObject row, string key) =>
        row[key] is JsonArray a ? a.OfType<JsonObject>() : [];
    private static IEnumerable<string> Values(JsonObject row, string key) =>
        row[key] is JsonArray a ? a.OfType<JsonValue>().Select(i => i.ToString()) : [];

    private static DateTimeOffset Time(JsonObject row, string key = "at") =>
        DateTimeOffset.TryParse(Field(row, key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            ? at.ToLocalTime() : default;
    private static string Stamp(DateTimeOffset at, bool compact = false) => at == default ? "时间未记录" :
        at.ToString(compact && at.Date == DateTime.Today ? "HH:mm:ss" : "yyyy-MM-dd HH:mm:ss");

    private static string[] Terms(string query) => query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    private static bool Match(string[] words, string body) =>
        words.All(word => body.Contains(word, StringComparison.OrdinalIgnoreCase));
    private static string Corpus(JsonObject row, MemoryStatus? memory = null) => string.Join(' ', row.Where(pair => pair.Key != "history")
        .Select(p => p.Key == "state" && memory is { } status ? status.Label :
            p.Value is JsonArray ? string.Join(' ', Values(row, p.Key)) : p.Value?.ToString()));

    private static (string Label, string Tone) TaskState(JsonObject task) => Field(task, "status") switch
    {
        "active" => ("进行中", "blue"), "review" => ("待复核", "violet"),
        "queued" => (Field(task, "milestone").Contains("讨论") ? "待讨论" : "待派单", "orange"),
        "done" => ("已完成", "green"), "blocked" => ("已暂停", "red"), "cancelled" => ("已取消", "gray"),
        _ => ("状态未记录", "gray")
    };

    private static string Phase(JsonObject report) => Field(report, "phase") switch
    {
        "working" => "处理中", "review" => "复核中", "done" => "已交回", "waiting" => "等待中",
        "paused" => "已暂停", _ => "状态未记录"
    };

    private static string Kind(JsonObject row) => Field(row, "kind") switch
    {
        "discussion" => "讨论", "decision" => "决定", "iteration" => "版本", "change" => "改动",
        "memory" => "记忆", _ => "记录"
    };

    private IEnumerable<JsonObject> Records() => Rows(_ctx.Data, "records")
        .OrderByDescending(r => Field(r, "kind") == "memory" && !Flag(r, "archived") && !Flag(r, "maintenance") && Flag(r, "pinned"))
        .ThenByDescending(r => Field(r, "kind") == "memory" ? Field(r, "date") : "", StringComparer.Ordinal)
        .ThenByDescending(r => Time(r, "updatedAt")).ThenByDescending(r => Field(r, "id"), StringComparer.Ordinal);

    // Assignments come exclusively from participation. An activity without one is still visible, never a new owner.
    private sealed class Work(JsonObject task, JsonObject[] assignments, JsonObject[] reports)
    {
        internal readonly JsonObject Task = task;
        internal readonly string Id = Field(task, "id");
        internal readonly JsonObject[] Assignments = assignments;
        internal readonly JsonObject[] Latest = reports.DistinctBy(r => Field(r, "agent")).ToArray();
        internal readonly string SearchText = string.Join(" ", Field(task, "id"), Field(task, "title"),
            Field(task, "milestone"), TaskState(task).Label, string.Join(" ", assignments.Concat(reports)
                .Select(row => string.Join(" ", Field(row, "agent"), Field(row, "part"), Field(row, "text")))));
        internal readonly bool Live = Field(task, "status") is "active" or "review";
        internal readonly DateTimeOffset Updated = Rows(task, "history").Select(h => Time(h)).DefaultIfEmpty().Max();
        internal DateTimeOffset Recent => Latest.Length > 0 && Time(Latest[0]) > Updated ? Time(Latest[0]) : Updated;
        internal bool Stale(JsonObject report) => Live && Field(report, "phase") is "working" or "review" or "waiting"
            && Time(report) != default && Time(report) <= DateTimeOffset.Now.AddMinutes(-15);
        internal bool Waiting => Latest.Any(Stale);
    }

    private sealed class Profile
    {
        internal readonly JsonObject Role;
        internal readonly string Id, Title, SearchText;
        internal readonly JsonObject[] Assignments, Activity;
        internal readonly Work[] Jobs;
        internal bool Active => Jobs.Any(w => w.Live);
        internal bool Waiting => Jobs.Any(w => w.Waiting);
        internal bool Finished => Jobs.Length > 0 && Jobs.All(w => Field(w.Task, "status") is "done" or "cancelled");
        internal string WorkLabel => Jobs.Length == 0 ? "尚无分工" :
            Active ? $"在办 {Jobs.Count(w => w.Live)} 项" : "暂无在办";
        internal Work? LastReported => Activity.Length == 0 ? null :
            Jobs.FirstOrDefault(job => job.Id == Field(Activity[0], "task"));
        internal int Count(string part) => Assignments.Count(p => Field(p, "part") == part);

        internal Profile(JsonObject data, JsonObject role)
        {
            Role = role;
            Id = Field(role, "id");
            Title = Field(role, "name");
            Assignments = Rows(data, "participation").Where(p => Field(p, "role") == Id).ToArray();
            // Ledger order breaks ties at equal times. Keep concurrently reported agents independent.
            Activity = Rows(data, "activity").Where(r => Field(r, "role") == Id)
                .Reverse().OrderByDescending(r => Time(r)).ToArray();
            var parts = Assignments.ToLookup(p => Field(p, "task"));
            var reports = Activity.ToLookup(r => Field(r, "task"));
            Jobs = Rows(data, "tasks").Where(t => parts.Contains(Field(t, "id")) || reports.Contains(Field(t, "id")))
                .Select(t => new Work(t, parts[Field(t, "id")].ToArray(), reports[Field(t, "id")].ToArray()))
                .OrderByDescending(w => w.Live).ThenByDescending(w => w.Latest.FirstOrDefault() is { } last ? Time(last) : default)
                .ThenByDescending(w => w.Recent)
                .ThenByDescending(w => w.Id, StringComparer.Ordinal).ToArray();
            SearchText = string.Join(' ', Corpus(role), WorkLabel, string.Join(" ", Jobs.Select(w => w.SearchText)));
        }
    }
}
