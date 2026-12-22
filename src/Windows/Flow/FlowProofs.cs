using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private Grid? preview;
    private IInputElement? invoker;
    private string PreviewKey => Get("proofIndex") + "/" + Get("proofDigest");

    private static string FileLabel(string path) => path[(path.LastIndexOf('/') + 1)..];

    private void Proofs(StackPanel body, JsonObject submission)
    {
        var files = Values(submission, "evidence");
        var hashes = Values(submission, "sha256");
        var currentFiles = Values(task, "evidence");
        var currentHashes = Values(task, "sha256");
        var states = Values(task, "evidenceStatus");
        if (files.Length == 0)
        {
            Blank(body, "尚无送审证据", "已登记的原件可在本机核对和预览。", "proof");
            return;
        }
        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            string digest = hashes.ElementAtOrDefault(i) ?? "";
            // The host previews only the current manifest. Never reuse a historical
            // ordinal for a different file or a newer version at the same path.
            int index = Array.IndexOf(currentFiles, file);
            if (index < 0 || digest.Length == 0 || currentHashes.ElementAtOrDefault(index) != digest)
                index = -1;
            string status = index < 0 ? "仅存档" : states.ElementAtOrDefault(index) switch
            {
                "ok" => "校验通过",
                "missing" => "无法核对", "changed" => "内容已变", _ => "尚未校验"
            };
            bool image = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);
            var head = new DockPanel();
            var tile = Tile(image ? "image" : "file", image ? "violet" : "blue", 29);
            tile.Margin = new Thickness(0, 0, 8, 0);
            Dock(head, tile, System.Windows.Controls.Dock.Left);
            head.Children.Add(Body(FileLabel(file), 13, Ink, true));
            Add(body, head, 5);
            Add(body, Body(file, 12, Muted), 7);
            var row = new DockPanel();
            if (status == "校验通过")
            {
                var b = SmallButton("预览原件", image ? "image" : "book", () => OpenPreview(index, file, digest));
                b.ToolTip = "预览原件 · " + FileLabel(file);
                AutomationProperties.SetName(b, b.ToolTip.ToString()!);
                b.Background = Ui.Brush("#F0F6F5");
                Dock(row, b, System.Windows.Controls.Dock.Right);
            }
            row.Children.Add(Ui.Badge(status, Tone(status)));
            Add(body, row, 6);
            if (index < 0)
                Add(body, Body("当前清单中没有匹配的原件，保留送审时的路径和摘要。", 12, Muted));
            else if (status == "无法核对")
                Add(body, Body("请核对文件路径、可读范围和格式。暂时无法预览。", 12, "#A54538"));
            else if (status != "校验通过")
                Add(body, Body("无法核对原件，已停用预览。", 12, "#A54538"));
            Add(body, Fold($"digest.{PanelPosition}.{i}", "SHA-256", Body(First(digest, "未登记"), 12, Sub)), 13);
            Rule(body);
        }
    }

    private void RestorePreview()
    {
        if (preview != null) return;
        if (int.TryParse(Get("proofIndex"), out int index))
            OpenPreview(index, Get("proofFile"), Get("proofDigest"));
        else if (directPreview) ForgetPreview();
    }

    private bool Valid(int index, string file, string digest)
    {
        if (ArtGraph)
            return Rows(stages[artIndex], "evidence").Any(proof =>
                ArtPreviewIndex(proof) is int previewIndex && previewIndex == index &&
                S(proof, "path") == file && S(proof, "sha256") == digest);
        if (index < 0 || file.Length == 0 || digest.Length == 0 ||
            Values(task, "evidenceStatus").ElementAtOrDefault(index) != "ok" ||
            Values(task, "evidence").ElementAtOrDefault(index) != file ||
            Values(task, "sha256").ElementAtOrDefault(index) != digest) return false;
        if (directPreview || (section == Section.Proofs && batch < 0)) return true;
        int action = section == Section.Proofs ? batch : section == Section.Detail ? step : -1;
        if (action < 0 || S(steps[action], "action") != "review") return false;
        int original = Array.IndexOf(Values(steps[action], "evidence"), file);
        return original >= 0 && Values(steps[action], "sha256").ElementAtOrDefault(original) == digest;
    }

    private void ForgetPreview()
    {
        if (directPreview) ctx.Back();
        FlowPage.ClearPreview(ctx.Memory, ctx.Id);
    }

    private async void OpenPreview(int index, string file, string digest)
    {
        if (preview != null) return;
        if (!Valid(index, file, digest))
        {
            ForgetPreview();
            ctx.Notify(ArtGraph ? "工序证据已变化，请重新核对。" : "证据记录已变化，请重新核对送审清单。");
            return;
        }
        Set("proofIndex", index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Set("proofFile", file);
        Set("proofDigest", digest);
        if (!directPreview) Set("proofOrigin", section == Section.Proofs ? PreviewKey : "");
        invoker = Keyboard.FocusedElement;
        workspace.IsEnabled = headings.IsEnabled = false;
        var layer = preview = new Grid { Background = Ui.Brush("#FFFFFF") };
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        RowsOf(layer, GridLength.Auto, Star);
        Grid.SetRowSpan(layer, 2);
        root.Children.Add(layer);
        var head = new DockPanel();
        var close = Ui.Button("关闭", ClosePreview, "x");
        AutomationProperties.SetAutomationId(close, "flow-close-preview");
        close.ToolTip = "关闭原件预览  Esc";
        Dock(head, close, System.Windows.Controls.Dock.Right);
        var name = Label(Join(ctx.Id, "原件预览", FileLabel(file)), 15, Ink, true);
        name.ToolTip = file;
        name.Margin = new Thickness(0, 0, 10, 0);
        head.Children.Add(name);
        Place(layer, Strip(head, new Thickness(18, 10, 18, 10)));
        var area = new Grid { Background = Ui.Brush(Pale) };
        Place(layer, area, 1);
        var loading = Label("正在核对原件…", 14, Muted);
        loading.HorizontalAlignment = HorizontalAlignment.Center;
        area.Children.Add(loading);
        close.Focus();
        try
        {
            // Only the host resolves paths, checks bytes and redacts sensitive text.
            ProofData data = await ctx.Session.ProofAsync(ctx.Id, index);
            if (preview != layer) return;
            switch (data.Mime.Split(';')[0].Trim().ToLowerInvariant())
            {
                case "text/plain":
                    var text = new TextBox
                    {
                        IsReadOnly = true, IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap,
                        Text = new UTF8Encoding(false, true).GetString(data.Bytes),
                        FontSize = Ui.Size(14), VerticalContentAlignment = VerticalAlignment.Top,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(18),
                        Margin = new Thickness(16)
                    };
                    TextBlock.SetLineHeight(text, Math.Ceiling(text.FontSize * 1.55));
                    AutomationProperties.SetName(text, "送审原件 · " + FileLabel(file));
                    Replace(area, text);
                    break;
                case "image/png":
                case "image/jpeg":
                case "image/webp":
                    var bitmap = await Task.Run(() => Decode(data.Bytes));
                    if (preview == layer) Replace(area, ImagePreview(bitmap, file));
                    break;
                default:
                    throw new InvalidDataException();
            }
        }
        catch (Exception error)
        {
            if (preview != layer) return;
            var reason = error is InvalidOperationException
                ? error.Message : "原件格式无法预览，请核对送审文件和本机图像支持。";
            var message = Body("未能打开证据\n" + reason, 14, "#A54538");
            message.TextAlignment = TextAlignment.Center;
            message.VerticalAlignment = VerticalAlignment.Center;
            message.Margin = new Thickness(22);
            Replace(area, message);
        }
    }

    private static BitmapImage Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static FrameworkElement ImagePreview(BitmapImage source, string file)
    {
        var view = new Grid();
        RowsOf(view, Star, GridLength.Auto);
        var img = new Image { Source = source, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(img, FileLabel(file));
        var scroll = Scroller("图片预览");
        scroll.Content = img;
        scroll.Margin = new Thickness(12);
        Place(view, scroll);
        bool original = false;
        var command = Label("", 13, Accent, true);
        void SizeImage()
        {
            scroll.VerticalScrollBarVisibility = scroll.HorizontalScrollBarVisibility =
                original ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            img.Width = original ? source.PixelWidth : double.NaN;
            img.Height = original ? source.PixelHeight : double.NaN;
            img.StretchDirection = original ? StretchDirection.Both : StretchDirection.DownOnly;
            command.Text = original ? "适应窗口" : "查看原尺寸";
        }
        var change = Link(command, "切换原尺寸和适应窗口", () => { original = !original; SizeImage(); }, new Thickness(10, 7, 10, 7));
        SizeImage();
        var bar = Row(Label($"{source.PixelWidth} × {source.PixelHeight} 像素  ", 12, Muted), change);
        bar.Margin = new Thickness(0, 0, 0, 12);
        bar.HorizontalAlignment = HorizontalAlignment.Center;
        Place(view, bar, 1);
        return view;
    }

    private void ClosePreview()
    {
        if (preview == null) return;
        root.Children.Remove(preview);
        preview = null;
        ForgetPreview();
        workspace.IsEnabled = headings.IsEnabled = true;
        if (directPreview)
        {
            invoker = null;
            return;
        }
        if (invoker is FrameworkElement { IsVisible: true } target) target.Focus();
        else panelScroll.Focus();
        invoker = null;
    }
}
