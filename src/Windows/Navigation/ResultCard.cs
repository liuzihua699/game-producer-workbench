using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed class ResultCard : Border
{
    internal readonly OverviewResult Item;
    internal readonly string Key;
    internal readonly StudioProof? FirstFile;
    private readonly Button _toggle;
    private readonly TextBlock _caption = Label("详情", 12.5, Secondary);
    private readonly FrameworkElement _chevron = Ui.Icon("down", 14, Secondary);

    internal ResultCard(DeskContext ctx, OverviewResult item, Action<ResultCard> toggle,
        ResultThumbnails thumbnails)
    {
        Item = item;
        var job = item.Job;
        Key = job?.Id ?? Id(item.Changes[0]);
        string title = job?.Title ?? Title(item.Changes[0]);
        // 文件名作为封面标题，两处链接应指向同一份原件。
        // 清单顺序和预览索引都保持不变。
        FirstFile = item.Files.FirstOrDefault(file => file.Ready && file.Image)
            ?? item.Files.FirstOrDefault(file => file.Model && file.Status is "ok" or "info")
            ?? item.Files.FirstOrDefault(file => file.Ready)
            ?? item.Files.FirstOrDefault();

        CornerRadius = new CornerRadius(12);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(Ui.Space(12, 18));
        Background = Brush("#FFFFFF");
        var row = Columns(0, -1);
        Child = row;
        var poster = FirstFile?.Render ?? FirstFile;
        var art = Cover(poster, thumbnails);
        if (poster is { Ready: true } cover)
        {
            var preview = Click(art, Join("预览原件", cover.Name, title), () => cover.Open(ctx),
                "预览原件 · " + cover.Path);
            AutomationProperties.SetAutomationId(preview, "results.cover." + Key);
            Put(row, preview);
        }
        else Put(row, art);

        var content = RowsOf(0, -1, 0);
        Put(row, Spaced(content, Ui.Space(14, 20)), 1);
        var info = Columns(0, -1, 0);
        var (status, tone) = Status(item);
        var badge = Badge(status == "本机交付，未发布" ? "本机交付" : status, tone);
        badge.MaxWidth = Ui.Size(12) * 7;
        badge.ToolTip = Join(status, job?.ListLabel == status ? "" : job?.ListLabel ?? "");
        Put(info, badge);
        Put(info, Spaced(Label(Key, 12, Muted), 8, 0, 4), 1).ToolTip = Join(Key, job?.Owner ?? "", Full(item.At));
        if (item.Files.Length > 0)
        {
            int count = item.Files.Count(file => file.Ready || file.Model && file.Status is "info" or "ok");
            int models = item.Files.Count(file => file.Model && file.Status is "info" or "ok");
            string total = models > 0 ? $"{models} 份模型" :
                count == item.Files.Length ? $"{count} 份原件" : $"{count}/{item.Files.Length} 可预览";
            Put(info, Label(total, 12, count == 0 ? Tone("orange").Fore : Muted), 2)
                .ToolTip = $"{item.Files.Count(f => f.Ready)} 份可预览，{item.Files.Count(f => f.Model)} 份模型";
        }
        Put(content, info);
        var headline = Prose(title, 14.5, Ink, 2);
        headline.FontWeight = FontWeights.Bold;
        headline.LineHeight = Math.Ceiling(headline.FontSize * 1.33 + Ui.Space(0, 4));
        headline.MaxHeight = headline.LineHeight * 2;
        var read = Click(headline, Join(title, job?.ListLabel ?? status, Key),
            () =>
            {
                if (job != null) ctx.Go("task/" + job.Id);
                else ReadRecord(ctx, item.Changes[0]);
            }, Join(Key, title, status, job?.Owner ?? "", Full(item.At)));
        read.Padding = new Thickness(0, Ui.Space(5, 11), 0, Ui.Space(5, 11));
        AutomationProperties.SetAutomationId(read, (job != null ? "results.job." : "change.") + Key);
        Put(content, read, row: 1);

        var actions = Columns(-1, 0);
        if (FirstFile is { } first)
        {
            var file = OverviewRows.Proof(ctx, first);
            var link = Columns(21, -1);
            string color = file.IsEnabled ? Emerald : Tone("orange").Fore;
            Put(link, Ui.Icon(first.Model ? "cube" : first.Ready ? first.Image ? "image" : "file" : "alert", 16, color));
            Put(link, Label(first.Ready || first.Model ? first.Name : first.Label, 12.5, color), 1);
            file.Content = link;
            file.Background = Brushes.Transparent;
            file.Padding = new Thickness(0, 5, 4, 5);
            file.HorizontalAlignment = HorizontalAlignment.Left;
            Put(actions, file);
        }
        else if (job != null && item.Changes.Length > 0)
        {
            var change = item.Changes[0];
            var link = Click(LineOf(Ui.Icon("changes", 16, Emerald), Spaced(Label("改动记录", 12.5, Emerald), 5)),
                Join("改动记录", Id(change), Title(change)), () => ReadRecord(ctx, change), Join(Id(change), Title(change)));
            AutomationProperties.SetAutomationId(link, "results.record." + Key);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            Put(actions, link);
        }
        else Put(actions, Label(Short(item.At), 12, Muted));
        _toggle = Click(LineOf(_caption, Spaced(_chevron, 5)), "", () => toggle(this));
        _toggle.Padding = new Thickness(10, 5, 6, 5);
        AutomationProperties.SetAutomationId(_toggle, "results.details." + Key);
        Put(actions, _toggle, 1);
        Put(content, actions, row: 2);
        SetExpanded(false);
    }

    internal void SetExpanded(bool open)
    {
        BorderBrush = Brush(open ? Emerald : Line);
        _caption.Text = open ? "收起" : "详情";
        _chevron.RenderTransformOrigin = new Point(.5, .5);
        _chevron.RenderTransform = open ? new RotateTransform(180) : Transform.Identity;
        _toggle.Background = Brush(open ? Selected : "#F7FAF9");
        _toggle.ToolTip = open ? "收起详情" : "展开详情、改动与原件清单";
        AutomationProperties.SetName(_toggle, Join(open ? "收起详情" : "展开详情", Key));
    }

    private static (string Label, string Tone) Status(OverviewResult item)
    {
        if (item.Job is not { } job) return (State(item.Changes[0]), StatusTone(State(item.Changes[0])));
        if (job.State == "cancelled") return (job.Label, "red");
        if (item.Files.FirstOrDefault(f => f.Selected) is { } selected)
        {
            bool mixed = item.Files.Any(f => f.Visual && !f.Selected);
            return (mixed && selected.Source == "已定稿" ? "含定稿" : selected.Source, "green");
        }
        if (job.State == "done")
        {
            // 一项已完成的任务可能包含多种相互冲突的结果。
            // 不能用其中一次交付或驳回代表整批送审的状态。
            var states = item.Changes.Select(State).Distinct().Take(2).ToArray();
            if (states is [var state] && (Rejected(state) || state.StartsWith("本机交付", StringComparison.Ordinal)
                || state.StartsWith("已交付", StringComparison.Ordinal))) return (state, StatusTone(state));
        }
        return (job.ListLabel.Split(" · 任务", StringSplitOptions.None)[0], job.ListTone);
    }

    private static Border Cover(StudioProof? file, ResultThumbnails thumbnails)
    {
        var (glyph, tone) = file switch
        {
            null => ("changes", "violet"),
            { Model: true } => ("cube", "blue"),
            { Ready: false } => ("lock", "gray"),
            { Image: true } => ("image", "green"),
            _ when file.Name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) => ("book", "green"),
            _ when file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) => ("branch", "blue"),
            _ when file.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) => ("history", "orange"),
            _ => ("file", "blue")
        };
        var colors = Tone(tone);
        var art = new Border
        {
            Width = 162, Height = 116, CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Center, Background = Brush(colors.Back),
            Child = Ui.Icon(glyph, 46, colors.Fore)
        };
        if (file is { Ready: true, Image: true }) thumbnails.Add(art, file);
        else if (file != null) art.ToolTip = Join(file.Label, file.Name);
        return art;
    }
}
