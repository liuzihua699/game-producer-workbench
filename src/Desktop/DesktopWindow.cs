using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using TeamProgress.Core;

namespace TeamProgress;

internal sealed class DesktopWindow : Form
{
    private readonly string storage;
    private readonly Preferences preferences;
    private readonly ProjectMonitor monitor;
    private readonly AssetSession assets;
    private readonly Label status = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "正在打开团队进度…",
        ForeColor = Color.FromArgb(71, 85, 105)
    };
    internal readonly WebView2 Browser = new()
    {
        Dock = DockStyle.Fill,
        DefaultBackgroundColor = Color.White,
        AllowExternalDrop = false
    };
    private bool subscribed, closing;
    private string? requestedId;
    internal string? Error { get; private set; }
    internal long Reads => monitor.Reads;
    internal long Notifications => monitor.Notifications;
    internal event Action? Posted;

    internal DesktopWindow(ProjectSource source, string directory)
    {
        storage = directory;
        preferences = new(directory);
        monitor = new ProjectMonitor(source);
        assets = new AssetSession(monitor, json =>
        {
            if (closing) return;
            try { Browser.CoreWebView2?.PostWebMessageAsJson(json); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        }, Queue);
        Text = "团队进度";
        BackColor = Color.White;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        var scale = DeviceDpi / 96d;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size((int)(820 * scale), (int)(540 * scale));
        Size = new Size(Math.Min((int)(1440 * scale), screen.Width - 40), Math.Min((int)(940 * scale), screen.Height - 36));
        Controls.Add(Browser);
        Controls.Add(status);
        status.BringToFront();
        monitor.Message += Send;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            var prefs = Task.Run(preferences.Load);
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(storage, "Browser"));
            if (closing) return;
            await Browser.EnsureCoreWebView2Async(environment);
            if (closing) return;
            var web = Browser.CoreWebView2;
            var settings = web.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            settings.IsWebMessageEnabled = true;
            _ = new EmbeddedSite(web, assets);
            web.WebMessageReceived += Receive;
            web.NavigationCompleted += (_, result) =>
            {
                if (!result.IsSuccess && result.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    Fail("界面加载失败，请关闭后重新打开。");
            };
            web.ProcessFailed += (_, result) =>
            {
                if (closing) return;
                if (result.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    web.Reload();
                else if (result.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                    Fail("窗口运行环境已退出，请关闭后重新打开。");
            };
            requestedId = await prefs;
            if (!closing) web.Navigate(EmbeddedSite.Home);
        }
        catch (Exception ex)
        {
            if (!closing) Fail("无法加载桌面界面。请检查 WebView2 运行时和本地数据目录。", ex);
        }
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (closing || e.Source != EmbeddedSite.Home) return;
        try
        {
            var message = e.WebMessageAsJson;
            if (message.Length > 2048) return;
            using var doc = JsonDocument.Parse(message);
            var input = doc.RootElement;
            if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String) return;
            switch (type.GetString())
            {
                case "ready":
                    assets.Clear();
                    status.Visible = false;
                    if (!subscribed)
                    {
                        subscribed = true;
                        monitor.Select(requestedId ?? "");
                    }
                    else monitor.Refresh();
                    break;
                case "select" when subscribed && input.TryGetProperty("id", out var value)
                    && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 128 } id:
                    assets.Clear();
                    requestedId = id;
                    monitor.Select(id);
                    break;
                case "assets" when subscribed && requestedId != null && input.TryGetProperty("id", out var ask)
                    && ask.ValueKind == JsonValueKind.String && ask.GetString() == requestedId:
                    if (input.TryGetProperty("scope", out var scope) && scope.ValueKind == JsonValueKind.String
                        && scope.GetString() is { Length: > 0 and <= 128 } target) assets.Request(requestedId, target);
                    break;
                case "releaseAssets" when subscribed && input.TryGetProperty("id", out var release)
                    && release.ValueKind == JsonValueKind.String && release.GetString() == assets.Project:
                    assets.Clear();
                    break;
                case "reveal" when subscribed && requestedId != null && input.TryGetProperty("id", out var owner)
                    && owner.ValueKind == JsonValueKind.String && owner.GetString() == requestedId
                    && input.TryGetProperty("token", out var token) && token.ValueKind == JsonValueKind.String
                    && token.GetString() is { Length: 32 } key:
                    assets.Reveal(requestedId, key);
                    break;
                case "refresh" when subscribed:
                    monitor.Refresh();
                    break;
            }
        }
        catch (JsonException) { }
    }

    // Called by the background reader. Only the message dispatch belongs on the UI thread.
    private void Send(string json)
    {
        using var packet = JsonDocument.Parse(json);
        var root = packet.RootElement;
        var success = root.TryGetProperty("data", out var data);
        var id = (success ? data : root).GetProperty("id").GetString() ?? "";
        if (success) preferences.Save(id);
        Queue(() =>
        {
            if (!string.IsNullOrEmpty(requestedId) && id != requestedId) return;
            if (success) requestedId = id;
            else assets.Clear();
            try
            {
                Browser.CoreWebView2?.PostWebMessageAsJson(json);
                Posted?.Invoke();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                Fail("无法显示最新记录，请重新打开窗口。", ex);
            }
        });
    }

    private void Fail(string message, Exception? error = null)
    {
        Error = error?.ToString() ?? message;
        status.Text = message;
        status.Visible = true;
        status.BringToFront();
    }

    private void Queue(Action action)
    {
        if (!IsHandleCreated || closing) return;
        try { BeginInvoke((Action)(() => { if (!closing) action(); })); }
        catch (InvalidOperationException) { }
    }

    internal void RequestActivation() => Queue(() =>
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
    });

    protected override void Dispose(bool disposing)
    {
        closing = true;
        if (disposing)
        {
            assets.Clear();
            monitor.Message -= Send;
            monitor.Dispose();
        }
        base.Dispose(disposing);
    }
}
