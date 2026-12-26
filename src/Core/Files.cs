using System.Text.Json;

namespace TeamProgress.Core;

internal readonly record struct FileStamp(long Length, long Written, long Created);

// The dashboard uses only the registry and production ledgers. The separate on-demand
// reader also applies these local path checks to typed asset metadata and previews.
internal sealed class Files
{
    internal readonly Dictionary<string, FileStamp> Seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checked = new(StringComparer.OrdinalIgnoreCase);
    private long _read;

    internal void Check(string path)
    {
        if (_checked.Contains(path)) return;
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
            OperatingSystem.IsWindows() && (path.Length < 3 || path[1] != ':'))
            throw new InvalidDataException("登记目录必须位于本地磁盘。");
        var parent = Path.GetDirectoryName(path);
        if (parent != null) Check(parent);
        else if (OperatingSystem.IsWindows() && new DriveInfo(path).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidDataException("登记目录必须位于本地磁盘。");
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("登记目录或记录经过了链接，已停止读取。");
        _checked.Add(path);
    }

    internal static FileStamp Stamp(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return new(-1, 0, 0);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("记录文件经过了链接，已停止读取。");
        return new(info.Length, info.LastWriteTimeUtc.Ticks, info.CreationTimeUtc.Ticks);
    }

    internal JsonElement Read(string path, bool optional = false)
    {
        FileStamp stamp = Stamp(path);
        Seen[path] = stamp;
        if (stamp.Length < 0 && optional) return default;
        Check(path);
        if (stamp.Length is <= 0 or > 32 * 1024 * 1024 || (_read += stamp.Length) > 96 * 1024 * 1024)
            throw new InvalidDataException("记录大小异常。");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 32768, FileOptions.SequentialScan);
        if (stream.Length != stamp.Length) throw new IOException();
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.Clone();
    }

    internal static bool Unchanged(Dictionary<string, FileStamp> seen)
    {
        foreach (var (path, before) in seen)
            if (Stamp(path) != before) return false;
        return true;
    }
}

internal static class Json
{
    public static JsonElement Prop(this JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) ? value : default;
    public static string Text(this JsonElement node, string key) =>
        node.Prop(key) is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? "" : "";
    public static string First(this JsonElement node, params string[] keys) =>
        keys.Select(key => node.Text(key)).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
    public static bool Flag(this JsonElement node, string key) => node.Prop(key).ValueKind == JsonValueKind.True;
    public static IEnumerable<JsonElement> Items(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray() : [];
    public static IEnumerable<JsonProperty> Pairs(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Object ? node.EnumerateObject() : [];
    public static IEnumerable<JsonElement> Rows(this JsonElement node, string key) => node.Prop(key).Items();
    public static long When(this JsonElement node, string field = "at") =>
        DateTimeOffset.TryParse(node.Text(field), out var time) ? time.ToUnixTimeMilliseconds() : 0;
    public static void Require(bool valid, string message = "项目记录格式异常，请核对后刷新。")
    {
        if (!valid) throw new InvalidDataException(message);
    }
}
