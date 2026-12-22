using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// One surface for both the node and its hit target. Its outline sits on the
// coordinates used by the wires, even when selection adds the outer halo.
internal static class ProjectGraphCards
{
    private static void Surface(Button button, UIElement body, bool selected = false, bool hub = false)
    {
        var layer = new Grid { IsHitTestVisible = false };
        int radius = hub ? 17 : 13;
        layer.Children.Add(new Border
        {
            Background = Brush(selected ? "#C8EFE0" : "#0A2B4355"),
            CornerRadius = new CornerRadius(radius + (selected ? 5 : 0)),
            Margin = selected ? new Thickness(-5) : new Thickness(0, 3, 0, -3)
        });
        layer.Children.Add(new Border
        {
            Child = body, CornerRadius = new CornerRadius(radius),
            Background = Brush(selected ? "#EFF9F5" : "#FFFFFF"),
            BorderThickness = new Thickness(selected ? 2.2 : hub ? 1.8 : 1.25),
            BorderBrush = Brush(selected ? "Focus" : hub ? "Highlight" : "#CBD8DE")
        });
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.VerticalContentAlignment = VerticalAlignment.Stretch;
        button.Content = layer;
    }

    private static void Describe(Button button, string label, string details)
    {
        button.ToolTip = details;
        ToolTipService.SetInitialShowDelay(button, 380);
        ToolTipService.SetShowDuration(button, 18000);
        AutomationProperties.SetName(button, label);
        AutomationProperties.SetHelpText(button, details);
    }

    internal static void Round(Button button, OverviewScope scope, bool current, bool selected, bool compact)
    {
        string state = scope.State switch
        {
            "执行中" or "进行中" when !scope.Jobs.Any(j => j.IsLive) => "在办 0",
            "本机试玩已交付" => "本机交付",
            _ => scope.State
        };
        var tone = StatusTone(state);
        string symbol = tone switch
        {
            "green" => "check", "red" => "x", "blue" => "play",
            "orange" => state.Contains("暂停") ? "pause" : "clock", _ => "iterations"
        };
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        double inset = compact ? 10 : 14;
        box.Margin = new Thickness(inset, 0, inset, 0);
        var head = Columns(0, -1);
        var tile = Tile(symbol, tone, compact ? 25 : 31);
        tile.CornerRadius = new CornerRadius(compact ? 8 : 10);
        Put(head, Spaced(tile, 0, 0, compact ? 7 : 9));
        string title = scope.Headline.Length > 0 ? scope.Headline : scope.Title;
        Put(head, Label(title, compact ? 13.5 : 15, Ink, true), 1);
        box.Children.Add(head);
        var line = Columns(-1, 0);
        string version = scope.Milestone ? $"{scope.Jobs.Length} 项任务" : scope.Version;
        Put(line, Label(version, 12.5, Secondary));
        var tag = Put(line, Spaced(Label(state, 12, Tone(tone).Fore, true), 4), 1);
        tag.MaxWidth = Math.Ceiling(Ui.Size(12) * (compact ? 4.1 : 5.2));
        box.Children.Add(Spaced(line, 1, compact ? 5 : 10, 0));
        Surface(button, box, selected);

        string name = Join(scope.Name, state, current ? "当前" : "");
        string date = scope.Date == default ? "" : scope.Date.ToString("yyyy-MM-dd");
        var phase = state != scope.State ? "登记状态  ·  " + scope.State : "";
        Describe(button, name, name + "\n" + Join(date, phase, scope.Progress));
        AutomationProperties.SetItemStatus(button, Join(current ? "当前" : "", selected ? "已选中" : ""));
    }

    internal static void Hub(Button button, OverviewScope scope, bool hasRounds, bool compact)
    {
        bool all = scope.Id == "";
        int total = scope.Jobs.Length;
        int done = scope.Jobs.Count(j => j.State == "done");
        int cancelled = scope.Jobs.Count(j => j.State == "cancelled");
        int live = scope.Jobs.Count(j => j.IsLive);
        int blocked = scope.Jobs.Count(j => j.State == "blocked");
        string title = all ? (hasRounds ? "全部轮次" : "项目进度") :
            scope.Detail.Length is > 0 and <= 12 ? scope.Detail : scope.Headline;
        string detail = cancelled > 0 ? $"已取消 {cancelled}" : live > 0 ? $"在办 {live}" :
            blocked > 0 ? $"已暂停 {blocked}" : "";
        var progress = total > 0 ? Join($"已完成 {done} / {total}", detail) : all ? "暂无任务" : "暂无关联任务";
        var body = Columns(0, -1, 0);
        double pad = compact ? 14 : 22;
        body.Margin = new Thickness(pad, 0, pad, 0);
        Put(body, Spaced(Gauge(done, total, compact ? 53 : 69, Rejected(scope.State)), 0, 0, compact ? 13 : 20));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var label = Label(title, compact ? 15 : 17, Ink, true);
        AutomationProperties.SetAutomationId(label, "overview.range");
        AutomationProperties.SetName(label, Join(scope.Name, scope.Progress));
        words.Children.Add(label);
        words.Children.Add(Spaced(Label(progress, 13, Secondary), 0, compact ? 3 : 8));
        Put(body, words, 1);
        Put(body, Spaced(Ui.Icon("next", 16, Emerald), 10), 2);
        Surface(button, body, hub: true);
        string target = !hasRounds || scope.Milestone ? "查看任务" : all ? "查看版本列表" : "版本详情";
        var name = Join(scope.Name, target);
        Describe(button, name, name + "\n" + Join(scope.State, scope.Progress) + (total > 0 ? "\n进度环显示已完成任务数与总任务数，总数含已取消任务。" : ""));
    }

    private static FrameworkElement Gauge(int done, int total, double size, bool rejected)
    {
        // The only filled arc is completed work. Cancelled items never fill it.
        var gauge = new Grid { Width = size, Height = size };
        double stroke = size > 60 ? 6 : 5;
        gauge.Children.Add(new Ellipse { Stroke = Brush(Ui.Line), StrokeThickness = stroke });
        if (done > 0 && done == total)
            gauge.Children.Add(new Ellipse { Stroke = Brush("#089B7C"), StrokeThickness = stroke });
        else if (done > 0)
        {
            double ratio = (double)done / total;
            double angle = 2 * Math.PI * ratio;
            double c = size / 2, r = c - stroke / 2;
            var arc = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
            arc.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle)),
                new Size(r, r), 0, ratio > .5, SweepDirection.Clockwise, true));
            gauge.Children.Add(new Path
            {
                Data = new PathGeometry([arc]), Stroke = Brush("#089B7C"), StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });
        }
        var center = rejected ? "x" : total == 0 ? "iterations" : done == total ? "check" : "tasks";
        gauge.Children.Add(Ui.Icon(center, size * .42, rejected ? Tone("red").Fore : done == 0 ? Muted : Emerald));
        return gauge;
    }

    internal static void Branch(Button button, OverviewScope scope, string title, string icon,
        string tone, int count, string unit, bool compact, bool selected)
    {
        bool stacked = button.Width < 138, narrow = button.Width < 166;
        bool expanded = icon == "discussion" && button.Width >= 220;
        var tile = Tile(icon, tone, stacked ? 24 : narrow ? 28 : compact ? 30 : 42);
        tile.CornerRadius = new CornerRadius(stacked ? 7 : compact ? 9 : 13);
        var label = Label(expanded ? "讨论与决定" : title, stacked ? 12.5 : compact ? 13.5 : 15, Ink, true);
        var value = new Viewbox
        {
            Child = Label(count.ToString(), stacked ? 14 : compact ? 15 : 18, Ink, true),
            StretchDirection = StretchDirection.DownOnly,
            MaxWidth = stacked ? 34 : Ui.Size(compact ? 15 : 18) * (compact ? 1.85 : 2.6),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (stacked)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(tile);
            var line = LineOf(label, Spaced(value, 6));
            line.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(Spaced(line, 0, 2));
            Surface(button, stack, selected);
        }
        else
        {
            var body = Columns(0, -1, 0, 0);
            double pad = narrow ? 8 : compact ? 10 : 16;
            body.Margin = new Thickness(pad, 0, pad, 0);
            Put(body, Spaced(tile, 0, 0, compact ? 8 : 12));
            Put(body, new Viewbox { Child = label, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left }, 1);
            Put(body, Spaced(value, 4), 2);
            if (!narrow) Put(body, Spaced(Ui.Icon("next", 13, Muted), compact ? 4 : 10), 3);
            Surface(button, body, selected);
        }
        AutomationProperties.SetItemStatus(button, selected ? "已展开" : "");
        var name = Join(scope.Name, $"{title} {count} {unit}");
        Describe(button, name, name);
    }
}
