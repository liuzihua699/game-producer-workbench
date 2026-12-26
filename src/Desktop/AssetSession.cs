using System.Diagnostics;
using TeamProgress.Core;

namespace TeamProgress;

// All session state changes occur on the UI thread. Large index builds, hash checks,
// image decoding, text and media reads run on workers.
internal sealed class AssetSession(ProjectMonitor monitor, Action<string> send, Action<Action> queue)
{
    private CancellationTokenSource? pending;
    private IDisposable? watcher;
    private int generation;
    private string? lastMessage;
    internal PreviewFiles? Active { get; private set; }
    internal string? Project { get; private set; }
    private string? scope;

    internal void Clear()
    {
        generation++;
        watcher?.Dispose();
        watcher = null;
        pending?.Cancel();
        pending = null;
        Active?.Stop();
        Active = null;
        Project = null;
        scope = null;
        lastMessage = null;
    }

    internal async void Request(string id, string target)
    {
        if (Project != id || scope != target) Clear();
        Project = id;
        scope = target;
        pending?.Cancel();
        using var cursor = pending = new CancellationTokenSource();
        var serial = generation;
        void Changed() => queue(() => { if (serial == generation && Project == id && scope == target) Request(id, target); });
        var token = cursor.Token;
        try
        {
            var result = await Task.Run(() =>
            {
                AssetLibrary? library = null;
                for (int tries = 0; library == null; tries++)
                {
                    token.ThrowIfCancellationRequested();
                    try { library = monitor.ReadAssets(id, target, token); }
                    catch (Exception ex) when (tries < 2 && ex is IOException or System.Text.Json.JsonException)
                    { if (token.WaitHandle.WaitOne(180)) token.ThrowIfCancellationRequested(); }
                }
                token.ThrowIfCancellationRequested();
                return (library, json: Wire.Encode(new { kind = "library", id, scope = target, library = library.Summary }));
            }, token);
            // A member report can refresh the board without changing any files.
            // Keep the existing thumbnails and active media stream in that case.
            if (token.IsCancellationRequested || lastMessage == result.json) return;
            var last = Active;
            watcher ??= result.library.Watch(Changed);
            Active = new PreviewFiles(result.library);
            lastMessage = result.json;
            send(result.json);
            last?.Stop();
        }
        catch (Exception)
        {
            if (token.IsCancellationRequested) return;
            watcher?.Dispose();
            watcher = null;
            Active?.Stop(); Active = null;
            lastMessage = null;
            send(Wire.Encode(new { kind = "library", id, scope = target, error = "暂时无法读取任务文件，请刷新后重试。" }));
        }
        finally { if (pending == cursor) pending = null; }
    }

    internal async void Reveal(string id, string token)
    {
        var session = Active;
        if (id != Project || session?.Lookup(token) is not { } item) return;
        try
        {
            var file = await Task.Run(item.Locate);
            if (session != Active || id != Project) return;
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer, "/select,\"" + file + "\"") { UseShellExecute = false });
        }
        catch (Exception)
        {
            if (session == Active) send(Wire.Encode(new { kind = "location", id, token, error = "文件已移动或暂时不能定位，请刷新。" }));
        }
    }
}
