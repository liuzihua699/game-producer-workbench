using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GameProducerWorkbench;

public sealed class DeskSession : IDisposable
{
    private readonly string _runtimeRoot;
    private string _target;
    private bool _stable;
    private readonly DeskReader _reader;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;
    private bool _checking;
    private bool _pending;
    private volatile bool _disposed;

    internal StudioCatalog Studio { get; private set; } = StudioCatalog.Empty;
    internal string Target => _target;
    public JsonObject State { get; private set; } = new();
    public string StartRoute { get; }
    public string Error { get; private set; } = "";
    public DateTimeOffset? LastSync { get; private set; }
    public event Action? Changed;
    public event Action? Checked;

    public DeskSession(string root, string startRoute = "home", string projectKey = "")
    {
        _runtimeRoot = root;
        _target = projectKey;
        _reader = new DeskReader(root);
        StartRoute = startRoute;
        _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _timer.Tick += Tick;
    }

    // A fresh session discards worker caches and all outstanding requests. The
    // runtime stays fixed even when a project lives in a different directory.
    internal DeskSession ForProject(string id) => new(_runtimeRoot, "home", id) { _stable = true };

    public void Start()
    {
        if (_disposed || _timer.IsEnabled) return;
        _timer.Start();
        Refresh();
    }

    private void Tick(object? sender, EventArgs args)
    {
        if (!_checking) Refresh();
    }

    public void Refresh()
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.InvokeAsync(Refresh);
            return;
        }
        if (_checking)
        {
            _pending = true;
            return;
        }
        _checking = true;
        _ = CheckAsync(State["revision"]?.GetValue<string>() ?? "");
    }

    private async Task CheckAsync(string revision)
    {
        JsonObject? next = null;
        StudioCatalog? studio = null;
        string error = "";
        try
        {
            bool hadHistory = State["records"] is JsonArray { Count: > 0 } ||
                State["activity"] is JsonArray { Count: > 0 };
            var reply = await _reader.ReadAsync(new { op = "state", projectId = _target, revision, hadHistory }).ConfigureAwait(false);
            next = reply.Fields["state"]?.AsObject();
            if (next != null) studio = StudioCatalog.Parse(next, _target, _stable);
            if (next is null && revision == "")
                error = "未能取得项目资料，正在重试。";
        }
        catch (Exception failure)
        {
            next = null;
            error = failure.Message;
        }

        if (_disposed || _dispatcher.HasShutdownStarted) return;
        await _dispatcher.InvokeAsync(() =>
        {
            if (_disposed) return;
            bool changed = next != null || Error != error;
            Error = error;
            if (next != null && studio != null)
            {
                Studio = studio;
                if (studio.ActiveId != "")
                {
                    _stable = true;
                    _target = studio.ActiveId;
                }
                State = next;
            }
            if (error == "") LastSync = DateTimeOffset.Now;
            try
            {
                if (changed) Changed?.Invoke();
                Checked?.Invoke();
            }
            finally
            {
                _checking = false;
                if (_pending)
                {
                    _pending = false;
                    Refresh();
                }
            }
        }, DispatcherPriority.Background);
    }

    public async Task<string> BriefAsync(string role, bool full)
    {
        var projectId = ReadableId();
        var reply = await _reader.ReadAsync(new { op = "brief", projectId, role, full }).ConfigureAwait(false);
        CheckReply(reply, projectId);
        return reply.Fields["text"]!.GetValue<string>();
    }

    public async Task<ProofData> ProofAsync(string task, int index)
    {
        var projectId = ReadableId();
        var reply = await _reader.ReadAsync(new { op = "proof", projectId, task, index }).ConfigureAwait(false);
        CheckReply(reply, projectId);
        return new ProofData(reply.Fields["mime"]!.GetValue<string>(), reply.Bytes);
    }

    private string ReadableId() => !_disposed && Studio.CanRead ? Studio.ActiveId
        : throw new InvalidOperationException("当前项目不可用，请重新核对。");

    private void CheckReply(DeskReader.Reply reply, string id)
    {
        if (ReadableId() != id || reply.Fields["projectId"]?.GetValue<string>() != id)
            throw new InvalidOperationException("项目已切换，请重新打开当前资料。");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= Tick;
        _reader.Dispose();
    }
}
