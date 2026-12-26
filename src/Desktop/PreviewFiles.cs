using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using TeamProgress.Core;

namespace TeamProgress;

internal sealed record PreviewData(int Code, string Mime, byte[] Bytes, string Extra = "")
{
    internal static readonly PreviewData Deny = new(403, "text/plain", []);
    internal string Reason => Code switch { 200 => "OK", 206 => "Partial Content", 416 => "Range Not Satisfiable", _ => "Forbidden" };
}

internal sealed class PreviewFiles(AssetLibrary library)
{
    private readonly SemaphoreSlim thumbnails = new(2);
    private readonly SemaphoreSlim full = new(2);
    private readonly Dictionary<string, PreviewData> cache = [];
    private readonly Queue<string> order = [];
    private readonly CancellationTokenSource stop = new();
    private long allocated;
    internal void Stop() => stop.Cancel();
    internal LocalAsset? Lookup(string token) => !stop.IsCancellationRequested ? library.Find(token) : null;
    internal async Task<PreviewData> Read(string token, bool thumbnail, string? range)
    {
        var file = Lookup(token);
        if (file == null || thumbnail && file.Preview != "image") return PreviewData.Deny;
        var queue = thumbnail ? thumbnails : full;
        var ct = stop.Token;
        try
        {
            await queue.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (thumbnail) lock (cache) if (cache.TryGetValue(token, out var existing)) return existing;
                var data = await Task.Run(() => Load(file, thumbnail, range, ct), ct).ConfigureAwait(false);
                if (thumbnail && data.Code == 200 && data.Bytes.Length < 1024 * 1024) lock (cache)
                {
                    if (cache.TryAdd(token, data))
                    {
                        allocated += data.Bytes.Length;
                        order.Enqueue(token);
                        while (order.Count > 100 || allocated > 10 * 1024 * 1024)
                        {
                            if (cache.Remove(order.Dequeue(), out var oldest)) allocated -= oldest.Bytes.Length;
                        }
                    }
                }
                return data;
            }
            finally { queue.Release(); }
        }
        catch (Exception) { return PreviewData.Deny; }
    }

    private static PreviewData Load(LocalAsset file, bool thumb, string? range, CancellationToken token)
    {
        using var stream = file.Open(token);
        if (thumb && file.Format is "PNG" or "JPG" or "JPEG" or "BMP" or "GIF")
        {
            using var source = Image.FromStream(stream, false, false);
            if ((long)source.Width * source.Height > 64000000) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            var scale = Math.Min(1d, Math.Min(560d / source.Width, 448d / source.Height));
            using var bitmap = new Bitmap(Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)), PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.FromArgb(244, 245, 247));
                graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                graphics.CompositingQuality = CompositingQuality.HighSpeed;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(source, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
            }
            using var memory = new MemoryStream();
            bitmap.Save(memory, ImageFormat.Jpeg);
            return new(200, "image/jpeg", memory.ToArray());
        }
        long size = file.Bytes;
        bool media = file.Preview is "video" or "audio";
        string headers = media ? "Accept-Ranges: bytes\r\n" : "";
        int code = 200;
        if (media && !string.IsNullOrEmpty(range))
        {
            if (!Slice(range, size, out var start, out var end))
                return new(416, file.ContentType, [], headers + $"Content-Range: bytes */{size}\r\n");
            stream.Position = start;
            code = 206;
            headers += $"Content-Range: bytes {start}-{end}/{size}\r\n";
            size = end - start + 1;
        }
        if (file.Preview == "text") size = Math.Min(256 * 1024, size);
        if (size > 96L << 20 || thumb && size > 12L << 20) throw new InvalidDataException();
        var bytes = new byte[(int)size];
        stream.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        return new(code, file.ContentType, bytes, headers);
    }

    internal static bool Slice(string range, long size, out long start, out long end)
    {
        start = 0; end = size - 1;
        if (size <= 0 || !range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = range[6..].Split('-');
        if (parts.Length != 2) return false;
        static bool Number(string s, out long v) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v);
        if (parts[0] == "")
        {
            if (!Number(parts[1], out var count) || count <= 0) return false;
            start = Math.Max(0, size - count);
        }
        else
        {
            if (!Number(parts[0], out start) || start >= size) return false;
            if (parts[1] != "")
            {
                if (!Number(parts[1], out var last) || last < start) return false;
                end = Math.Min(last, end);
            }
        }
        end = Math.Min(end, start + 4 * 1024 * 1024 - 1);
        return true;
    }
}
