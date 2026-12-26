using System.Text.Json;
using System.Security.Cryptography;
using static TeamProgress.Core.Json;
using static TeamProgress.Core.MediaPaths;

namespace TeamProgress.Core;

internal sealed partial class AssetReader(CancellationToken cancel)
{
    private sealed class Entry(string path)
    {
        internal readonly string Path = path;
        internal readonly string Type = TypeOf(path);
        internal readonly HashSet<string> Tasks = [];
        internal readonly HashSet<AssetOrigin> Origins = [];
        internal string Title = "", Medium = "", Kind = "", Label = "", Edition = "", Poster = "", Digest = "", Note = "";
        internal int Rank = int.MaxValue;
        internal long At;
        internal bool Current, Checked;
        internal LocalAsset? File;
    }
    private const int Limit = 12000;
    private readonly Dictionary<string, Entry> rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, Entry>> versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> notices = [];
    private readonly Files io = new();
    private readonly HashSet<string> excluded = new(StringComparer.OrdinalIgnoreCase);
    private string root = "", projectId = "";
    private readonly Dictionary<string, LocalAsset> files = new();
    private readonly HashSet<Entry> support = [];
    private int missing, rejected, walked;
    private bool capped;
    private Entry? Candidate(string path, bool evidence = true)
    {
        var name = Normalize(path);
        var type = TypeOf(name);
        if (type.Length == 0 || excluded.Contains(name)) return null;
        if (rows.TryGetValue(name, out var entry)) return entry;
        if (!evidence && type == "text") return null;
        if (rows.Count >= Limit) { capped = true; return null; }
        return rows[name] = new Entry(name);
    }
    private Entry? Link(string path, string digest, string task, string stage, string label, long at, bool historical, string source, string step = "")
    {
        var item = Candidate(path);
        if (item == null) return null;
        if (digest.Length > 0 && (digest.Length != 64 || !digest.All(Uri.IsHexDigit)))
        {
            rejected++;
            excluded.Add(item.Path);
            rows.Remove(item.Path);
            return null;
        }
        if (digest != "" && item.Digest != "" && !digest.Equals(item.Digest, StringComparison.OrdinalIgnoreCase))
        {
            if (!versions.TryGetValue(item.Path, out var choices))
                versions[item.Path] = choices = new(StringComparer.OrdinalIgnoreCase) { { item.Digest, item } };
            if (!choices.TryGetValue(digest, out var other)) choices[digest] = other = new(item.Path);
            item = other;
        }
        if (!historical) item.Current = true;
        if (at >= item.At || item.Digest == "")
        {
            if (digest.Length > 0) item.Digest = digest;
            if (label.Length > 0) item.Label = label;
        }
        item.At = Math.Max(item.At, at);
        item.Tasks.Add(task);
        item.Origins.Add(new(task, source, step, stage, at));
        return item;
    }

    // A live path can have multiple evidence digests. Never attach today's image to
    // yesterday's iteration just because an exporter reused the path. Only ambiguous
    // files need a content check while indexing. Keep reads bounded even for archives.
    private void ResolveVersions()
    {
        if (versions.Count == 0) return;
        long remaining = 128L << 20;
        foreach (var (name, variants) in versions)
        {
            cancel.ThrowIfCancellationRequested();
            if (excluded.Contains(name)) continue;
            rows.Remove(name);
            excluded.Add(name);
            try
            {
                var path = Path.GetFullPath(Path.Combine(root, name));
                io.Check(path);
                var stamp = Files.Stamp(path);
                if (stamp.Length <= 0 || stamp.Length > remaining) continue;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length != stamp.Length) continue;
                remaining -= stamp.Length;
                var actual = Convert.ToHexString(SHA256.HashData(stream));
                if (variants.TryGetValue(actual, out var entry)) rows[name] = entry;
            }
            catch (Exception ex) when (Recoverable(ex)) { }
        }
        notices.Add($"{versions.Count} 个路径有过不同版本，只显示与本地原件内容一致的登记。");
    }
    private void Collect(WorkItem task, JsonElement data, JsonElement flow)
    {
        cancel.ThrowIfCancellationRequested();
        bool retired = task.State == "cancelled";
        var order = task.Stages.Select((s, i) => (s.Id, i)).ToDictionary(a => a.Id, a => a.i);
        var reset = new HashSet<string>();
        foreach (var entry in flow.Rows("events").Reverse())
        {
            var step = entry.Text("stage");
            if (entry.Text("action") == "rework" && order.TryGetValue(step, out var index))
            {
                foreach (var s in task.Stages.Skip(index)) reset.Add(s.Id);
            }
            if (entry.Text("action") != "done" || !order.TryGetValue(step, out var pos)) continue;
            var old = retired || reset.Contains(step);
            foreach (var evidence in entry.Rows("evidence"))
                Link(evidence.Text("path"), evidence.Text("sha256"), task.Id, task.Stages[pos].Title,
                    old ? "历史工序" : "工序完成", entry.When(), old, old ? "retired" : "stage", step);
        }
        // The board retains the last submission after a rejection. Only review/done
        // states have a current delivery. Keep superseded submissions for inspection.
        void Submission(JsonElement record, long when, bool old)
        {
            var hashes = record.Rows("sha256").ToArray();
            int i = 0;
            foreach (var evidence in record.Rows("evidence"))
            {
                var path = evidence.ValueKind == JsonValueKind.String ? evidence.GetString()! : evidence.Text("path");
                var digest = i < hashes.Length && hashes[i].ValueKind == JsonValueKind.String ? hashes[i].GetString()! : evidence.Text("sha256");
                Link(path, digest, task.Id, "", old ? "过往送审" : task.State == "done" ? "复核通过" : "待复核", when, old, old ? "previous" : "submission");
                i++;
            }
        }
        var submissions = data.Rows("history").Where(h => h.Text("action") is "review" or "submit").ToArray();
        foreach (var prior in submissions.SkipLast(1)) Submission(prior, prior.When(), true);
        Submission(data, task.Submission.At > 0 ? task.Submission.At : task.Updated, task.State is not ("done" or "review"));
    }
    private void Browse(string sub, int depth = 0)
    {
        if (depth > 14 || capped) return;
        string dir = Path.Combine(root, sub);
        try
        {
            if (!Directory.Exists(dir)) return;
            io.Check(dir);
            foreach (var info in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                cancel.ThrowIfCancellationRequested();
                if (++walked > 35000 || capped) { capped = true; return; }
                if (info.Name.StartsWith('.') || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                if (info is DirectoryInfo)
                {
                    if (info.Name is "node_modules" or "Intermediate" or "Saved" or "DerivedDataCache" or "Binaries" or "Engine" or "Cache") continue;
                    Browse(sub + "/" + info.Name, depth + 1);
                }
                else Candidate(sub + "/" + info.Name, false);
            }
        }
        catch (Exception e) when (Recoverable(e)) { rejected++; }
    }
    private static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException
        or JsonException or ArgumentException or NotSupportedException;
    internal AssetLibrary Read(ProjectSource.Result selection, string scope)
    {
        cancel.ThrowIfCancellationRequested();
        Require(scope == "all" || selection.Data.Tasks.Any(t => t.Id == scope), "未找到指定任务。");
        foreach (var input in selection.Inputs) Collect(input.Task, input.Row, input.Flow);
        root = selection.Current.Root;
        projectId = selection.Current.Id;
        var tasks = selection.Data.Tasks.Where(t => t.State != "cancelled").Select(t => t.Id).ToHashSet();
        try { Media(selection.Current, tasks); }
        catch (Exception ex) when (Recoverable(ex)) { notices.Add("影音索引暂时不可用，已保留任务与工序文件。"); }
        ResolveVersions();
        try { Captions(selection.Current, tasks); }
        catch (Exception ex) when (Recoverable(ex)) { notices.Add("作品说明暂时不可用，已使用项目文件名。"); }
        if (scope == "all") foreach (var dir in BrowseRoots) Browse(dir);
        bool Selected(Entry row) => scope == "all" || row.Tasks.Contains(scope);
        var present = rows.Values.Where(Selected).Where(Attach).OrderBy(row => !row.Current)
            .ThenBy(row => row.Rank).ThenByDescending(row => row.At).ToArray();
        var assets = present.Select(Describe).ToArray();
        // Fetch dependencies for rendering only. They never appear among this task's files.
        var extra = support.Where(row => !Selected(row)).ToArray();
        var preview = extra.Where(row => row.Type == "model").Select(Describe).ToList();
        preview.AddRange(support.Where(row => !Selected(row) && row.Type == "image").Select(Describe));
        if (capped) notices.Add("文件很多，已限制本次扫描范围。任务和工序证据优先。");
        if (missing > 0) notices.Add($"{missing} 个文件暂时无法访问或已经移动。");
        if (rejected > 0) notices.Add($"跳过了 {rejected} 个无法确认来源的文件或目录。");
        return new(new(assets, [.. notices], preview.Count == 0 ? null : [.. preview]), files, root);
    }

    private bool Attach(Entry row)
    {
        cancel.ThrowIfCancellationRequested();
        if (row.Checked) return row.File != null;
        row.Checked = true;
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, row.Path));
            if (!full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            io.Check(full);
            var stamp = Files.Stamp(full);
            if (stamp.Length <= 0) { missing++; return false; }
            row.File = new(row.Path, full, stamp, row.Digest, AssetLibrary.Token(projectId, row.Path, stamp, row.Digest));
            files.Add(row.File.Id, row.File);
            if (row.At == 0) row.At = new DateTimeOffset(stamp.Written, TimeSpan.Zero).ToUnixTimeMilliseconds();
            return true;
        }
        catch (Exception ex) when (Recoverable(ex)) { missing++; return false; }
    }
    private string Dependency(Entry row)
    {
        support.Add(row);
        return row.File!.Id;
    }

    private void Media(ProjectRef project, HashSet<string> tasks)
    {
        string path = Path.Combine(root, "Tools", "Showcase", "media.json");
        var doc = io.Read(path, true);
        if (doc.ValueKind == JsonValueKind.Undefined) return;
        Require(doc.Text("project") == project.Name && (doc.Text("projectId") == "" || doc.Text("projectId") == project.Id));
        foreach (var item in doc.Rows("items"))
        {
            var task = item.Text("task");
            if (!tasks.Contains(task) || item.Text("sha256").Length != 64) continue;
            var row = Link(item.Text("path"), item.Text("sha256"), task, "", item.Text("status"), 0, false, "media");
            if (row == null) continue;
            row.Poster = Normalize(item.Text("poster"));
            row.Title = item.Text("title");
            row.Edition = item.Text("edition");
            row.Note = item.Text("note");
        }
    }

    // Accept only JSON inside the known generated assignment. Never evaluate script, HTML,
    // or links. Captions cannot add files, authorize a path or change version membership.
    private void Captions(ProjectRef project, HashSet<string> tasks)
    {
        var path = Path.Combine(root, "Production", "Reports", "Showcase", "index-data.js");
        var stamp = Files.Stamp(path);
        if (stamp.Length < 0) return;
        io.Check(path);
        Require(stamp.Length is > 0 and < 24 * 1024 * 1024);
        string raw;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        using (var reader = new StreamReader(stream))
        {
            if (stream.Length != stamp.Length) throw new IOException();
            raw = reader.ReadToEnd().Trim();
        }
        if (raw.StartsWith("/*", StringComparison.Ordinal) && raw.IndexOf("*/", StringComparison.Ordinal) is int end && end >= 0)
            raw = raw[(end + 2)..].TrimStart();
        var equal = raw.IndexOf('=');
        Require(equal > 0 && raw[..equal].Trim() == "window." + project.Key + "_SHOWCASE");
        using var json = JsonDocument.Parse(raw[(equal + 1)..].TrimEnd(';').Trim());
        var data = json.RootElement;
        var photos = data.Rows("images").ToArray();
        int n = 0;
        foreach (var item in photos.Concat(data.Rows("media")))
        {
            cancel.ThrowIfCancellationRequested();
            n++;
            if (!rows.TryGetValue(FromUrl(item.Text("url")), out var target)) continue;
            if (!item.Rows("refs").Any(r => tasks.Contains(r.Text("task")) && target.Tasks.Contains(r.Text("task")))) continue;
            target.Rank = n;
            target.Title = item.Text("title");
            target.Medium = item.Text("medium");
            target.Kind = item.Text("kind");
            var label = item.First("label", "status");
            if (label != "") target.Label = label;
            target.Edition = item.First("version", "edition");
            if (item.Text("note") != "") target.Note = item.Text("note");
            if (item.Prop("posterIndex") is { ValueKind: JsonValueKind.Number } p && p.TryGetInt32(out var index) && index >= 0 && index < photos.Length)
                target.Poster = FromUrl(photos[index].Text("url"));
        }
    }
    private static string FromUrl(string url) => url.StartsWith("../../../", StringComparison.Ordinal)
        ? Normalize(Uri.UnescapeDataString(url[9..])) : "";
}
