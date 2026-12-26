using System.Security.Cryptography;
using System.Text;

namespace TeamProgress.Core;

public sealed record ModelHints(bool ZUp, bool FrontX, bool Mask, bool FaceAtlas);
public sealed record AssetOrigin(string Task, string Source, string Step, string Stage, long At);
public sealed record Asset(string Id, string Path, string Title, string Kind, string Medium,
    string Label, string Edition, string Format, string Preview, string[] Tasks, long At, long Bytes,
    string Note, string Poster, string Rig, string[] Textures, bool Historical, AssetOrigin[] Origins,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ModelHints? Hints);
public sealed record AssetSummary(Asset[] Items, string[] Warnings,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] Asset[]? Support = null);

internal static class MediaPaths
{
    internal static readonly string[] BrowseRoots = ["Art", "Proof", "Preview", "Previews", "Releases", "Release",
        "Packages", "Deliverables", "Production/Releases", "Production/Deliverables", "Production/Artifacts"];
    private static readonly string[] EvidenceRoots = [.. BrowseRoots, "QA", "Production/Reports", "Production/Evidence",
        "Reports", "Content", "Assets", "Media", "Dist", "Builds", "Screenshots", "Evidence", "Captures"];
    internal static string Normalize(string path)
    {
        if (path.Length is < 3 or > 768) return "";
        path = path.Replace('\\', '/');
        if (!EvidenceRoots.Any(root => path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))) return "";
        foreach (var part in path.Split('/'))
            if (part.Length == 0 || part[0] == '.' || part[^1] is '.' or ' ' || part.Any(char.IsControl)
                || part.IndexOfAny([':', '*', '?', '"', '<', '>', '|']) >= 0) return "";
        return path;
    }
    internal static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif" or ".avif" => "image",
        ".glb" or ".fbx" => "model",
        ".blend" or ".obj" or ".gltf" or ".usd" or ".usdz" or ".psd" or ".kra" or ".tga" or ".exr" or ".tif" or ".tiff" => "source",
        ".wav" or ".mp3" or ".ogg" or ".m4a" or ".flac" or ".aac" or ".opus" => "audio",
        ".mp4" or ".webm" or ".mov" or ".m4v" => "video",
        ".md" or ".txt" or ".json" or ".csv" => "text",
        ".zip" or ".7z" or ".rar" or ".apk" or ".msix" or ".exe" or ".dmg" => "package",
        _ => ""
    };

    internal static string Mime(string ext) => ext switch
    {
        "PNG" => "image/png",
        "JPEG" or "JPG" => "image/jpeg",
        "GIF" => "image/gif",
        "WEBP" => "image/webp",
        "BMP" => "image/bmp",
        "AVIF" => "image/avif",
        "WAV" => "audio/wav",
        "OGG" or "OPUS" => "audio/ogg",
        "MP3" => "audio/mpeg",
        "M4A" => "audio/mp4",
        "AAC" => "audio/aac",
        "FLAC" => "audio/flac",
        "WEBM" => "video/webm",
        "MOV" => "video/quicktime",
        "MP4" or "M4V" => "video/mp4",
        "GLB" => "model/gltf-binary",
        "FBX" => "application/octet-stream",
        _ => "text/plain; charset=utf-8"
    };
}

public sealed class LocalAsset
{
    internal LocalAsset(string path, string full, FileStamp stamp, string digest, string id)
    {
        Id = id; FullPath = full; Stamp = stamp; Digest = digest;
        Format = Path.GetExtension(path)[1..].ToUpperInvariant();
        Preview = MediaPaths.TypeOf(path);
    }
    private FileStamp Stamp { get; }
    private string FullPath { get; }
    private string Digest { get; }
    public string Id { get; }
    public long Bytes => Stamp.Length;
    public string Format { get; }
    public string Preview { get; }
    public string ContentType => MediaPaths.Mime(Format);
    private readonly object gate = new();
    private bool verified;

    public string Locate()
    {
        // Check every directory again at access time. No path comes from the browser.
        new Files().Check(FullPath);
        if (Files.Stamp(FullPath) != Stamp) throw new IOException("文件有更新，请刷新。");
        return FullPath;
    }

    public FileStream Open(CancellationToken token = default)
    {
        var limit = Preview switch
        {
            "image" => 64L << 20,
            "model" => 96L << 20,
            "text" => 8L << 20,
            "audio" or "video" => 4L << 30,
            _ => 0
        };
        if (Bytes <= 0 || Bytes > limit) throw new InvalidDataException("仅支持文件定位。");
        var file = new FileStream(Locate(), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.SequentialScan);
        try
        {
            if (file.Length != Bytes || Files.Stamp(FullPath) != Stamp) throw new IOException();
            token.ThrowIfCancellationRequested();
            if (Digest.Length > 0) lock (gate)
            {
                if (!verified)
                {
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(65536);
                    try
                    {
                        int n;
                        while ((n = file.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            hash.AppendData(buffer, 0, n);
                        }
                        if (!Digest.Equals(Convert.ToHexString(hash.GetHashAndReset()), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("文件和登记的版本不一致。");
                        file.Position = 0;
                        verified = true;
                    }
                    finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
                }
            }
            return file;
        }
        catch { file.Dispose(); throw; }
    }
}

// Kept only while a task or the task list is open. The page receives relative labels and opaque IDs,
// never a WebView folder mapping or an API accepting file names.
public sealed class AssetLibrary
{
    private readonly Dictionary<string, LocalAsset> files;
    private readonly string root;
    internal AssetLibrary(AssetSummary summary, Dictionary<string, LocalAsset> files, string root)
    {
        Summary = summary; this.files = files; this.root = root;
    }
    public IDisposable Watch(Action notify) => new AssetWatch(root, notify);
    public AssetSummary Summary { get; }
    public LocalAsset? Find(string id) => files.GetValueOrDefault(id);
    public static AssetLibrary Read(ProjectSource source, string projectId, CancellationToken token = default, string scope = "all")
        => new AssetReader(token).Read(source.Load(projectId), scope);

    internal static string Token(string project, string path, FileStamp stamp, string digest) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{project}\n{path}\n{stamp.Length}.{stamp.Written}.{stamp.Created}\n{digest}")))[..32];
}
