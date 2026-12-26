using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private sealed record CompareFile(int Index, string Path, string Digest)
    {
        public bool IsImage => Digest.Length > 0 &&
            System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp";
    }

    private CompareFile[]? taskImages;
    private CompareFile[] TaskImages => taskImages ??= StudioProof.Images(task)
        .DistinctBy(f => f.Digest, StringComparer.OrdinalIgnoreCase)
        .Select(f => new CompareFile(f.Index, f.Path, f.Digest)).ToArray();

    private void TaskGallery(DockPanel head, string id)
    {
        if (TaskImages.Length == 0) return;
        var compare = CompareButton(TaskImages, id);
        compare.ToolTip = "查看这项任务下的全部图片，含尚未送审的过程稿";
        compare.Margin = new Thickness(0, 0, 6, 0);
        Dock(head, compare, System.Windows.Controls.Dock.Right);
    }

    private CompareFile[] ArtImages(JsonObject step)
    {
        // 老流程也能对照。单步优先使用本步原件，选稿和审美复核可直接看同轮试稿。
        JsonObject[] scope = DirectionGate &&
            S(step, "id") is "critique" or "direction" ? [stages[1]] : [step];
        return scope.SelectMany(s => Rows(s, "evidence"))
            .Select(p => new CompareFile(ArtPreviewIndex(p) ?? -1, S(p, "path"), S(p, "sha256")))
            .Where(f => f.Index >= 0 && f.IsImage).DistinctBy(f => f.Digest).ToArray();
    }

    private Button CompareButton(CompareFile[] files, string id, string? caption = null)
    {
        var button = SmallButton(caption ?? (files.Length == 1 ? "查看图片" : $"对照看图 · {files.Length}"), "image", () =>
        {
            if (files.Length == 1)
                OpenPreview(files[0].Index, files[0].Path, files[0].Digest, gallery: true);
            else Compare(files);
        });
        button.Background = Ui.Brush(Mint);
        button.ToolTip = "并排查看已校验的图片，点击任意图片放大";
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }

    private void Compare(CompareFile[] files, int selected = 0, bool zoomed = false)
    {
        if (preview != null || files.Length < 2) return;
        invoker = Keyboard.FocusedElement;
        workspace.IsEnabled = headings.IsEnabled = false;
        var layer = preview = new Grid { Background = Ui.Brush(Pale) };
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        RowsOf(layer, GridLength.Auto, Star, GridLength.Auto);
        Grid.SetRowSpan(layer, 2);
        root.Children.Add(layer);
        var bar = new DockPanel();
        var close = Ui.Button("关闭", ClosePreview, "x");
        AutomationProperties.SetAutomationId(close, "compare-close");
        Dock(bar, close, System.Windows.Controls.Dock.Right);
        var title = Label(Join(ctx.Id, "图片对照"), 15, Ink, true);
        bar.Children.Add(title);
        Place(layer, Strip(bar, new Thickness(16, 9, 16, 9)));
        var area = new Grid { Margin = new Thickness(9) };
        Place(layer, area, 1);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(9) };
        Place(layer, actions, 2);
        string? pick = DirectionGate
            ? Rows(stages[3], "evidence").FirstOrDefault()?["sha256"]?.ToString() : null;
        const int count = 3;
        int start = selected / count * count, zoom = zoomed ? selected : -1;
        var snapshot = ctx.Session.State;
        void Move(int direction)
        {
            if (zoom >= 0)
            {
                if (zoom + direction < 0 || zoom + direction >= files.Length) return;
                zoom += direction;
                start = zoom / count * count;
            }
            else
            {
                if (start + direction * count < 0 || start + direction * count >= files.Length) return;
                start += direction * count;
            }
            Show();
        }
        ImageKeys(layer, Move);
        bool Current(Grid grid) => preview == layer && area.Children.Contains(grid)
            && ReferenceEquals(snapshot, ctx.Session.State);
        async Task Read(Grid grid, Border frame, CompareFile file, bool single)
        {
            try
            {
                var data = await ctx.Session.ProofAsync(ctx.Id, file.Index);
                if (!Current(grid)) return;
                var bitmap = await Task.Run(() => ResultThumbnails.Decode(data, file.Digest,
                    single ? 3200 : 1280, single ? 3200 : 1600));
                if (!Current(grid)) return;
                if (bitmap == null) throw new InvalidOperationException();
                var image = new Image { Source = bitmap, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                AutomationProperties.SetName(image, StudioProof.Caption(file.Path));
                frame.Child = image;
            }
            catch (Exception)
            {
                if (Current(grid)) frame.Child = Body("原件已变或无法预览，请返回核对。", 13, Colors("red").Ink);
            }
        }
        void Show()
        {
            var grid = new Grid();
            Replace(area, grid);
            actions.Children.Clear();
            bool single = zoom >= 0;
            int first = single ? zoom : start, end = Math.Min(files.Length, first + (single ? 1 : count));
            if (ReferenceEquals(files, TaskImages))
            {
                Set("comparePath", files[first].Path);
                Set("compareDigest", files[first].Digest);
                Set("compareZoom", single ? "1" : "0");
            }
            title.Text = Join(ctx.Id, single ? "放大查看" : "图片对照",
                single ? $"{first + 1} / {files.Length}" : $"{first + 1}–{end} / {files.Length}");
            for (int i = first; i < end; i++)
            {
                int n = i;
                var file = files[i];
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
                var card = new Grid();
                RowsOf(card, GridLength.Auto, Star);
                string name = $"{i + 1:00}   " + (file.Digest == pick ? "已选 · " : "") + StudioProof.Caption(file.Path);
                var caption = Label(name, 14, file.Digest == pick ? Accent : Ink, true);
                caption.Margin = new Thickness(6, 6, 6, 10);
                Place(card, caption);
                var frame = new Border { Background = Ui.Brush(Pale), CornerRadius = new CornerRadius(8),
                    Child = Label("正在核对原件…", 13, Muted) };
                Place(card, frame, 1);
                var button = Link(card, (single ? "返回对照 · " : "放大 · ") + file.Path,
                    () => { zoom = single ? -1 : n; Show(); }, new Thickness(8));
                button.Margin = new Thickness(5);
                button.Background = Ui.Brush(file.Digest == pick ? Mint : "#FFFFFF");
                AutomationProperties.SetAutomationId(button, $"compare-file-{n}");
                Place(grid, button, 0, i - first);
                _ = Read(grid, frame, file, single);
            }
            var prev = Ui.Button(single ? "上一张" : "上一组", () => Move(-1));
            var next = Ui.Button(single ? "下一张" : "下一组", () => Move(1));
            prev.IsEnabled = first > 0;
            next.IsEnabled = end < files.Length;
            FrameworkElement center = single
                ? Ui.Button("返回对照", () => { zoom = -1; Show(); }, "image")
                : Label("点击放大，按 ← → 翻页", 13, Muted);
            center.Margin = new Thickness(16, 0, 16, 0);
            actions.Children.Add(prev);
            actions.Children.Add(center);
            actions.Children.Add(next);
            close.Focus();
        }
        Show();
    }
}
