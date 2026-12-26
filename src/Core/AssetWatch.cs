namespace TeamProgress.Core;

// Watch only while the user is in a library. File names from notifications are signals,
// never authority to read a file. The regular reader validates the complete index again.
internal sealed class AssetWatch : IDisposable
{
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly Timer timer;
    private readonly object gate = new();
    private bool disposed;
    private long first;
    internal AssetWatch(string root, Action change)
    {
        timer = new(_ =>
        {
            lock (gate) { if (disposed) return; first = 0; }
            change();
        }, null, Timeout.Infinite, Timeout.Infinite);
        void Signal()
        {
            lock (gate)
            {
                if (disposed) return;
                var now = Environment.TickCount64;
                if (first == 0) first = now;
                timer.Change((int)Math.Clamp(4000L - (now - first), 30, 850), Timeout.Infinite);
            }
        }
        void Add(string folder, string pattern, bool tree = false)
        {
            try
            {
                var path = Path.Combine(root, folder);
                if (!Directory.Exists(path)) return;
                new Files().Check(path);
                var watch = new FileSystemWatcher(path, pattern)
                {
                    IncludeSubdirectories = tree,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName
                };
                watchers.Add(watch);
                bool Relevant(string? name) => !tree || name != null && (MediaPaths.TypeOf(name) is not ("" or "text") ||
                    Path.GetFileName(name).Equals("Manifest.json", StringComparison.OrdinalIgnoreCase) || !Path.HasExtension(name));
                void OnChanged(object sender, FileSystemEventArgs e) { if (Relevant(e.Name)) Signal(); }
                watch.Changed += OnChanged;
                watch.Created += OnChanged;
                watch.Deleted += OnChanged;
                watch.Renamed += (_, e) => { if (Relevant(e.Name) || Relevant(e.OldName)) Signal(); };
                watch.Error += (_, _) => Signal();
                watch.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { }
        }
        foreach (var directory in MediaPaths.BrowseRoots) Add(directory, "*", true);
        Add("Production/Reports/Showcase", "index-data.js");
        Add("Tools/Showcase", "media.json");
    }
    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; timer.Dispose(); }
        foreach (var watch in watchers) watch.Dispose();
        watchers.Clear();
    }
}
