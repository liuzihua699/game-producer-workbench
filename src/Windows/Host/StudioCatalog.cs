using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GameProducerWorkbench;

// The project list is deliberately a summary DTO. Never index game records from
// another project, even when the task or record numbers happen to match.
internal sealed record StudioProject(string Id, string Key, string Name, bool Archived, bool Available,
    string Error, string Version, string Stage, string UpdatedAt, int Active, int Review,
    int Blocked, int Queued, int Done, int Cancelled)
{
    internal long Total => (long)Done + Active + Review + Blocked + Queued + Cancelled;
    internal bool CanRead => Available && !Archived && string.IsNullOrEmpty(Error);
}

internal sealed record StudioCatalog(string ActiveId, string Error, StudioProject[] Projects)
{
    internal static readonly StudioCatalog Empty = new("", "", []);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    internal StudioProject? Active => Projects.FirstOrDefault(p => p.Id == ActiveId);
    internal bool CanRead => Error == "" && Active?.CanRead == true;

    internal static StudioCatalog Parse(JsonObject state, string requested, bool isId)
    {
        var studio = state["studio"]?.Deserialize<StudioCatalog>(Options);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (studio is not { ActiveId: not null, Projects: not null, Error: not null } ||
            studio.Projects.Any(p => p == null || string.IsNullOrWhiteSpace(p.Id) || !ids.Add(p.Id) ||
                string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Key) ||
                p.Active < 0 || p.Review < 0 || p.Blocked < 0 || p.Queued < 0 || p.Done < 0 || p.Cancelled < 0))
            throw new InvalidOperationException("项目清单格式异常，请核对本机登记资料。");

        // Resolve a launch key once. A stable id must never be reinterpreted as a
        // key of a different project after a rename, an archive or a worker restart.
        if (requested != "" && requested != studio.ActiveId &&
            (isId || !string.Equals(studio.Active?.Key, requested, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("未能匹配指定项目，请核对项目代号和登记状态。");
        if (studio.CanRead && studio.Active!.Name != state["project"]?.GetValue<string>())
            throw new InvalidOperationException("项目名称与清单不符，请重新核对资料。");
        return studio;
    }
}
