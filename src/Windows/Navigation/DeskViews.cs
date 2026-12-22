using System.Linq;
using System.Text.Json.Nodes;
using static GameProducerWorkbench.ShellIndex;

namespace GameProducerWorkbench;

/// <summary>One revision of the ledger. A section never owns or rewrites the source nodes.</summary>
internal sealed class DeskViews
{
    internal ShellIndex All { get; }
    internal ShellIndex Project { get; }
    internal ShellIndex Maintenance { get; }

    internal DeskViews(JsonObject snapshot)
    {
        All = new ShellIndex(snapshot);
        var maintenance = All.Jobs.Where(t => IsMaintenance(t.Row)).Select(t => t.Id).ToHashSet();
        bool Belongs(string key, JsonObject item) => key switch
        {
            "tasks" or "records" => IsMaintenance(item),
            "participation" or "activity" => maintenance.Contains(Field(item, "task")),
            _ => false
        };

        // Split only the four scoped collections. Keep metadata and role definitions in both views.
        var project = new JsonObject();
        var tools = new JsonObject();
        foreach (var (key, value) in snapshot)
        {
            if (key is "tasks" or "records" or "participation" or "activity")
            {
                var main = new JsonArray();
                var other = new JsonArray();
                foreach (var item in Rows(snapshot, key))
                    (Belongs(key, item) ? other : main).Add(item.DeepClone());
                project[key] = main;
                tools[key] = other;
            }
            else
            {
                project[key] = value?.DeepClone();
                tools[key] = value?.DeepClone();
            }
        }
        Project = new ShellIndex(project);
        Maintenance = new ShellIndex(tools);
    }

    internal bool IsToolDetail(string route)
    {
        var (page, id) = DeskRoutes.Split(route);
        return page switch
        {
            "task" => Maintenance.ById.ContainsKey(id),
            "record" => Maintenance.Records.Any(r => Field(r, "id") == id),
            _ => false
        };
    }

    // A detail opened by --view must have a meaningful list to return to.
    internal string ParentOf(string route)
    {
        var (page, id) = DeskRoutes.Split(route);
        if (page == "task") return IsToolDetail(route) ? "maintenance-tasks" : "tasks";
        if (page == "role") return "team";
        if (page != "record") return "home";
        var record = All.Records.FirstOrDefault(r => Field(r, "id") == id);
        if (record == null || Archived(record) || IsMaintenance(record)) return "archive";
        return Field(record, "kind") switch
        {
            "memory" => "memory",
            "iteration" => "iterations",
            "change" => "changes",
            _ => "discussions"
        };
    }
}
