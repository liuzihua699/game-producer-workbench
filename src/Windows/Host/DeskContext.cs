using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace GameProducerWorkbench;

public sealed record ProofData(string Mime, byte[] Bytes);

public sealed class DeskContext
{
    public DeskSession Session { get; }
    public string Route { get; }
    public Action<string> Go { get; }
    public Action Back { get; }
    public Action<string> Copy { get; }
    public Action<string> Notify { get; }
    public Dictionary<string, string> Memory { get; }
    // Use the current section for browsing and the full snapshot to resolve references.
    private readonly JsonObject? _view;
    public JsonObject Data => _view ?? Session.State;
    public JsonObject AllData => Session.State;
    public string Page { get; }
    public string Id { get; }

    public DeskContext(DeskSession session, string route, Action<string> go, Action back,
        Action<string> copy, Action<string> notify, Dictionary<string, string> memory, JsonObject? view = null)
    {
        Session = session;
        _view = view;
        Route = route;
        Go = go;
        Back = back;
        Copy = copy;
        Notify = notify;
        Memory = memory;
        int slash = route.IndexOf('/');
        Page = slash < 0 ? route : route[..slash];
        Id = slash < 0 ? "" : route[(slash + 1)..];
    }
}
