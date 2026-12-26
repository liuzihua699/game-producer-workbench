using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TeamProgress.Core;

public record ProjectRef(string Id, string Key, string Name, [property: JsonIgnore] string Root);
public record Activity(string Role, string Agent, string Phase, long At, string Text);
public record Assignment(string Role, string Agent, string Part, string Report);
public record RoleProfile(string Id, string Name, string Group, string Mission, string Deliverables,
    string Review, string[] Aliases);
public record Iteration(string Id, string Version, string Title, string State, string Goal, string Outcome,
    long At, string[] Tasks, bool Archived);
public record Change(string Action, long At, string Note);
public record StageChange(string Id, string Title, string Action, string Role, long At, string Note);
public record Submission(int Files, long At);
public record TaskLink(string From, string To, string Kind);
public record ProjectNote(string Id, string Kind, string Title, string State, string Text, string Iteration,
    bool Archived, long At, string[] Tasks, string[] Links,
    string Area, string Source, string Body, string Reason, string Before, string After);
public sealed class Stage(string id, string title, string role)
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public string Role { get; set; } = role;
    public string State { get; set; } = "queued";
    public bool Optional { get; init; }
    public string Note { get; set; } = "";
    public long At { get; set; }
}
public record WorkItem(string Id, string Title, string State, string Owner, string Reviewer,
    string Goal, string Changes, string Risk, string Reason, string Verdict, string Milestone,
    long Updated, Change[] History, Activity[] Reports, Assignment[] Assigned, Stage[] Stages,
    StageChange[] Events, string[] Accept, Submission Submission);
public record Snapshot(string Id, string Version, string Round, string RoundState,
    WorkItem[] Tasks, string[] Warnings, RoleProfile[] Roles, Iteration[] Iterations, TaskLink[] Links, ProjectNote[] Notes);

public static class Wire
{
    // The JSON is delivered through postMessage, never inserted into HTML.
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    public static string Encode<T>(T data) => JsonSerializer.Serialize(data, Options);
}
