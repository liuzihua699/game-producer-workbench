using System.Threading.Channels;
using System.Text.Json;

namespace TeamProgress.Core;

// All directory access, decoding and message creation run outside the window thread.
// One consumer serializes reads. A burst of save/rename events schedules a single read.
public sealed class ProjectMonitor : IDisposable
{
    private readonly ProjectSource source;
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly Channel<byte> signals = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
    { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
    private readonly CancellationTokenSource shutdown = new();
    private readonly object gate = new();
    private readonly System.Threading.Timer fallback;
    private readonly Task worker;
    private ProjectSource.Result? latest;
    private string? requested;
    private string? watched;
    private int generation;
    private bool forced;
    private bool immediate;
    private bool repair;
    private bool disposed;

    public event Action<string>? Message;
    public long Reads { get; private set; }
    public long Notifications { get; private set; }

    public ProjectMonitor(ProjectSource source)
    {
        this.source = source;
        worker = Task.Run(Run);
        // Covers a dropped filesystem notification or a directory replaced while the device was asleep.
        fallback = new(_ => Signal(reconnect: true), null, TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(45));
    }

    public void Select(string id)
    {
        lock (gate)
        {
            requested = id;
            latest = null;
            generation++;
            Signal(true);
        }
    }
    public void Refresh() => Signal(true);

    public AssetLibrary ReadAssets(string id, string scope, CancellationToken token = default)
    {
        ProjectSource.Result snapshot;
        lock (gate)
        {
            if (disposed || latest == null || latest.Current.Id != id) throw new InvalidDataException("当前项目已切换。");
            snapshot = latest;
        }
        token.ThrowIfCancellationRequested();
        source.Verify(snapshot.Current);
        return new AssetReader(token).Read(snapshot, scope);
    }

    private void Signal(bool now = false, bool reconnect = false)
    {
        lock (gate)
        {
            if (disposed || requested is null) return;
            forced |= now;
            immediate |= now;
            repair |= reconnect;
            signals.Writer.TryWrite(0);
        }
    }

    private void Watch(string root, string filter, params string[] names)
    {
        new Files().Check(root);
        var fs = new FileSystemWatcher(root, filter)
        {
            IncludeSubdirectories = false,
            NotifyFilter = filter == "*" ? NotifyFilters.DirectoryName :
                NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
        };
        bool Relevant(string? name) => names.Length == 0 || names.Contains(name, StringComparer.OrdinalIgnoreCase);
        void Changed(object sender, FileSystemEventArgs e) { if (Relevant(e.Name)) Signal(reconnect: filter == "*"); }
        fs.Changed += Changed;
        fs.Created += Changed;
        fs.Deleted += Changed;
        fs.Renamed += (_, e) => { if (Relevant(e.Name) || Relevant(e.OldName)) Signal(reconnect: filter == "*"); };
        fs.Error += (_, _) => Signal(reconnect: true);
        watchers.Add(fs);
        fs.EnableRaisingEvents = true;
    }

    private void Reset()
    {
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
        watched = null;
    }

    private void Subscribe(ProjectRef? item)
    {
        string key = item is null ? "" : item.Id + "|" + item.Key + "|" + item.Root;
        if (key == watched) return;
        Reset();
        Watch(Path.GetDirectoryName(source.Registry)!, Path.GetFileName(source.Registry));
        if (item != null)
        {
            try
            {
                new Files().Check(item.Root);
                string production = Path.Combine(item.Root, "Production");
                void Optional(string folder, string filter, params string[] names)
                {
                    var path = Path.Combine(production, folder);
                    if (Directory.Exists(path)) Watch(path, filter, names);
                }
                Optional("Tasks", item.Key + "-*.json");
                Optional("Records", "*.json", "desk.json", "art.json");
                Optional(Path.Combine("Desk", "catalog"), "*.json",
                    "project.json", "roles.json", "participation.json", "maintenance.json");
                if (Directory.Exists(production)) Watch(production, "*", "Tasks", "Records", "Desk");
            }
            catch (IOException) { /* The reader still works with manual refresh and the fallback. */ }
            catch (UnauthorizedAccessException) { }
        }
        watched = key;
    }

    private async Task Run()
    {
        var token = shutdown.Token;
        string? last = null;
        var hasStageFile = new HashSet<ProjectRef>();
        try
        {
            while (await signals.Reader.WaitToReadAsync(token))
            {
                bool delay;
                lock (gate) delay = !immediate;
                if (delay) await Task.Delay(250, token);
                int current;
                string id;
                bool force, reconnect;
                lock (gate)
                {
                    signals.Reader.TryRead(out _);
                    current = generation;
                    id = requested ?? "";
                    force = forced;
                    reconnect = repair;
                    immediate = forced = repair = false;
                }

                string? update = null;
                ProjectSource.Result? accepted = null;
                ProjectRef[] catalog = [];
                ProjectRef? selection = null;
                string error = "";
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (attempt > 0) await Task.Delay(130 * attempt, token);
                        lock (gate) if (generation != current) break;
                        if ((force || reconnect) && attempt == 0) Reset();
                        catalog = source.Catalog();
                        selection = id == "" ? catalog.FirstOrDefault() : catalog.FirstOrDefault(p => p.Id == id);
                        Subscribe(selection);
                        if (selection == null)
                        {
                            error = catalog.Length == 0 ? "暂无登记项目。请在 Codex 中用 $producer-projects 登记项目后刷新。" : "该项目已移除或归档，请重新选择。";
                            break;
                        }
                        Reads++;
                        var result = source.Load(selection.Id);
                        if (selection != result.Current) throw new IOException();
                        if (result.HasStages) hasStageFile.Add(selection);
                        else if (hasStageFile.Contains(selection))
                            throw new InvalidDataException("原有工序记录暂时缺失，请检查文件后刷新。");
                        update = Wire.Encode(new { projects = result.Projects, data = result.Data });
                        accepted = result;
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        error = ex switch
                        {
                            InvalidDataException => ex.Message,
                            FileNotFoundException or DirectoryNotFoundException when !File.Exists(source.Registry)
                                => "未找到项目清单。请在 Codex 中用 $producer-projects 查看或登记项目后刷新。",
                            FileNotFoundException or DirectoryNotFoundException => "找不到登记或任务文件，请检查项目目录。",
                            UnauthorizedAccessException => "无法读取项目目录，请检查本机访问权限。",
                            JsonException => "进度记录尚未写完或格式异常。",
                            _ => "暂时无法读取进度，稍后将重试。"
                        };
                        // Preserve the task watcher while a writer holds a malformed/transient file.
                        if (watched == null || selection == null)
                            try { Subscribe(null); } catch (Exception) { Reset(); }
                    }
                }
                update ??= Wire.Encode(new { projects = catalog, error, id = selection?.Id ?? id });
                lock (gate)
                {
                    if (disposed || generation != current) continue;
                    // Do not silently jump to another project when a project becomes unavailable.
                    if (selection != null) requested = selection.Id;
                    var previous = latest;
                    latest = accepted;
                    if (!force && last == update && (accepted == null || accepted.SameEvidence(previous))) continue;
                    last = update;
                    Notifications++;
                }
                Message?.Invoke(update);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { Reset(); }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            latest = null;
        }
        fallback.Dispose();
        shutdown.Cancel();
        signals.Writer.TryComplete();
        _ = worker.ContinueWith(_ => shutdown.Dispose(), TaskScheduler.Default);
    }
}
