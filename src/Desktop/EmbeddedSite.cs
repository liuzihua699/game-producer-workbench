using Microsoft.Web.WebView2.Core;

namespace TeamProgress;

// The reserved .invalid origin exists only inside this WebView. It has no server, listener, or file grants.
internal sealed class EmbeddedSite
{
    internal const string Origin = "https://team-progress.invalid";
    internal const string Home = Origin + "/index.html";
    private const string Headers = "Content-Security-Policy: default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; " +
        "style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self' blob: data:; " +
        "media-src 'self' blob:; base-uri 'none'; " +
        "object-src 'none'; form-action 'none'; frame-ancestors 'none'\r\n" +
        "X-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nCache-Control: no-store\r\n";
    private static readonly Dictionary<string, string> MimeTypes = new()
    {
        [".html"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8"
    };
    private readonly Dictionary<string, string> pages = new(StringComparer.Ordinal);
    private readonly CoreWebView2Environment env;

    private readonly AssetSession assets;
    internal EmbeddedSite(CoreWebView2 web, AssetSession assets)
    {
        this.assets = assets;
        env = web.Environment;
        foreach (var name in typeof(EmbeddedSite).Assembly.GetManifestResourceNames())
        {
            if (name.StartsWith("site/", StringComparison.Ordinal) && MimeTypes.ContainsKey(Path.GetExtension(name)))
                pages.Add(Origin + name[4..].Replace('\\', '/'), name);
        }
        if (!pages.ContainsKey(Home)) throw new InvalidDataException("Missing embedded index");
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        web.WebResourceRequested += Respond;
        web.NavigationStarting += (_, e) => e.Cancel = e.Uri != Home;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, e) => e.Cancel = true;
        web.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
    }

    private async void Respond(object? sender, CoreWebView2WebResourceRequestedEventArgs request)
    {
        var item = request.Request;
        if (item.Method == "GET" && pages.TryGetValue(item.Uri, out var name))
        {
            var stream = typeof(EmbeddedSite).Assembly.GetManifestResourceStream(name);
            request.Response = env.CreateWebResourceResponse(stream, 200, "OK", Headers + "Content-Type: " + MimeTypes[Path.GetExtension(name)] + "\r\n");
            return;
        }
        var thumb = item.Uri.StartsWith(Origin + "/thumb/", StringComparison.Ordinal);
        if (item.Method == "GET" && (thumb || item.Uri.StartsWith(Origin + "/asset/", StringComparison.Ordinal))
            && item.Uri.Length == Origin.Length + 7 + 32 && assets.Active is { } session)
        {
            var key = item.Uri[^32..];
            var range = item.Headers.Contains("Range") ? item.Headers.GetHeader("Range") : null;
            using var deferral = request.GetDeferral();
            try
            {
                var result = await session.Read(key, thumb, range);
                if (assets.Active != session && result.Code == 403 && assets.Active is { } next && next.Lookup(key) != null)
                    result = await next.Read(key, thumb, range);
                if (assets.Active?.Lookup(key) == null) result = PreviewData.Deny;
                request.Response = env.CreateWebResourceResponse(new MemoryStream(result.Bytes, false), result.Code, result.Reason,
                    Headers + "Content-Type: " + result.Mime + "\r\nContent-Length: " + result.Bytes.Length + "\r\n" + result.Extra);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            return;
        }
        request.Response = env.CreateWebResourceResponse(Stream.Null, 403, "Forbidden", Headers);
    }
}
