using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

public static class LibraryPage
{
    public static FrameworkElement Build(DeskContext ctx) => new LibraryView(ctx).Build();
}

// A view owns one read-only snapshot. Only scalar UI state goes into the visit history.
internal sealed partial class LibraryView
{
    private const string Dark = "#19232E", Body = "#495D6C", Quiet = "#5B707C",
        Green = "#087D68", Mint = "#E2F4EE", Rule = "#DFE9E5", Paper = "#F7FAF9";
    private readonly DeskContext ctx;
    private readonly Dictionary<string, JsonObject> records, tasks, roles;
    private readonly string prefix;

    internal LibraryView(DeskContext context)
    {
        ctx = context;
        prefix = "library." + ctx.Page + ".";
        records = Rows(ctx.Data, "records").ToDictionary(Id);
        tasks = Rows(ctx.Data, "tasks").ToDictionary(Id);
        roles = Rows(ctx.Data, "roles").ToDictionary(Id);
    }

    internal FrameworkElement Build() => ctx.Page switch
    {
        "guide" => Guide(),
        "record" => records.TryGetValue(ctx.Id, out var item) ? Reader(item)
            : Empty("找不到这条记录", "请核对编号，按 Esc 回到列表。"),
        _ => Browse()
    };

    private static IEnumerable<JsonObject> Rows(JsonObject row, string key) =>
        (row[key] as JsonArray)?.OfType<JsonObject>() ?? [];
    private static IEnumerable<string> Strings(JsonObject row, string key) =>
        (row[key] as JsonArray)?.Select(v => v?.ToString() ?? "") ?? [];
    private static string Field(JsonObject row, string key) => row[key]?.ToString() ?? "";
    private static bool Yes(JsonObject row, string key) => row[key]?.GetValue<bool>() == true;
    private static string Id(JsonObject row) => Field(row, "id");
    private static string Kind(JsonObject row) => Field(row, "kind");
    private static string Title(JsonObject row) => Field(row, "title");
    private static bool Archived(JsonObject row) => Yes(row, "archived") || Yes(row, "maintenance");
    private static string State(JsonObject row) => MemoryStatus.For(row)?.Label ?? Field(row, "state");
    private static string Stamp(JsonObject row, string key = "updatedAt") =>
        DateTimeOffset.TryParse(Field(row, key), out var time) ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "未登记";
    private static string Or(string value, string alt = "未登记") => string.IsNullOrWhiteSpace(value) ? alt : value;
    private static string Join(params string[] bits) => string.Join("  ·  ", bits.Where(s => !string.IsNullOrWhiteSpace(s)));
    private string Owner(string role) => role == "project" ? "项目公共" :
        roles.TryGetValue(role, out var row) ? Field(row, "name") : role;
    private string Read(string key, string fallback = "") => ctx.Memory.GetValueOrDefault(prefix + key, fallback);
    private void Save(string key, string value) => ctx.Memory[prefix + key] = value;

    private static string NameOf(string kind) => kind switch
    {
        "iteration" => "版本", "discussion" => "讨论", "decision" => "决定",
        "change" => "改动", "memory" => "记忆", _ => "记录"
    };

    private static string ToneOf(string state) => state switch
    {
        "已确认" or "已批准" or "已采用" or "已采纳" or "已交付" or "已复核" or "已定方向"
            or "有效" or "已生效" or "已完成" or "长期有效" or "已澄清" => "green",
        "已撤回" or "已取消" => "red",
        "执行中" or "进行中" => "blue",
        "未采纳" or "未采用" or "候选" or "候选试样" or "已暂停" => "orange",
        _ when state.StartsWith('待') || state.StartsWith('需') || state.StartsWith("等待", StringComparison.Ordinal) => "orange",
        _ => "gray"
    };

    private static Border Tile(string kind)
    {
        var (glyph, fore, back) = kind switch
        {
            "discussion" => ("discussion", "#7051C8", "#F0EBFF"),
            "decision" => ("decision", Green, Mint),
            "change" => ("changes", "#3969D3", "#EAF0FF"),
            "iteration" => ("iterations", "#3B63CE", "#EAF0FF"),
            "memory" => ("memory", "#986023", "#FFF2DD"),
            _ => (kind, Green, Mint)
        };
        return new Border { Width = 33, Height = 33, Background = Brush(back),
            CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center,
            Child = Icon(glyph, 17, fore) };
    }

    private static T Margin<T>(T element, double l = 0, double t = 0, double r = 0, double b = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(l, t, r, b);
        return element;
    }

    private static TextBlock Label(string text, double size = 13, string color = Dark, bool bold = false)
    {
        var label = Text(text, size, color, bold);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private static TextBlock Paragraph(string text, double size = 13, string color = Body, bool bold = false)
    {
        var result = Label(text, size, color, bold);
        result.TextWrapping = TextWrapping.Wrap;
        result.TextTrimming = TextTrimming.None;
        result.LineHeight = Math.Ceiling(result.FontSize * 1.62);
        result.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        return result;
    }

    private static StackPanel Stack(params UIElement[] children)
    {
        var stack = new StackPanel();
        foreach (var child in children) stack.Children.Add(child);
        return stack;
    }

    private static StackPanel Horizontal(params UIElement[] children)
    {
        var stack = Stack(children);
        stack.Orientation = Orientation.Horizontal;
        stack.VerticalAlignment = VerticalAlignment.Center;
        return stack;
    }

    private static Border Separator() => new() { Height = 1, Background = Brush(Rule) };

    // Dock the fixed controls first. The center can wrap at the remaining width.
    private static DockPanel Between(UIElement center, UIElement? left = null, UIElement? right = null)
    {
        var row = new DockPanel();
        if (left != null) row.Children.Add(left);
        if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
        row.Children.Add(center);
        return row;
    }

    private static DockPanel Below(UIElement heading, UIElement content)
    {
        var frame = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        frame.Children.Add(heading);
        frame.Children.Add(content);
        return frame;
    }

    private static Button ActionButton(UIElement body, string name, Action click, string? tip = null)
    {
        var button = new Button { Content = body, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0), ToolTip = tip ?? name };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Link(string label, Action action, string glyph, string? tip = null)
    {
        var link = ActionButton(Horizontal(Icon(glyph, 15, Green), Margin(Label(label, 13, Green, true), 7)),
            label, action, tip);
        link.Padding = new Thickness(6, 7, 6, 7);
        link.HorizontalAlignment = HorizontalAlignment.Left;
        return link;
    }

    private static Button Tab(string label, bool on, Action action)
    {
        var line = new Border { Child = Label(label, 13, on ? Green : Body, on), MinHeight = 40,
            Padding = new Thickness(2, 0, 2, 0), BorderBrush = Brush(on ? Green : "Transparent"),
            BorderThickness = new Thickness(0, 0, 0, 2) };
        var tab = ActionButton(line, label, action);
        return tab;
    }

    private ScrollViewer Scroll(UIElement child, string key)
    {
        var viewer = new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false,
            PanningMode = PanningMode.VerticalOnly, Focusable = false };
        var saved = "scroll." + key;
        AutomationProperties.SetAutomationId(viewer, prefix + saved);
        viewer.Loaded += (_, _) =>
        {
            if (double.TryParse(Read(saved), CultureInfo.InvariantCulture, out var offset))
                viewer.ScrollToVerticalOffset(offset);
        };
        viewer.ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource == viewer && viewer.IsLoaded && e.VerticalChange != 0)
                Save(saved, viewer.VerticalOffset.ToString(CultureInfo.InvariantCulture));
        };
        return viewer;
    }

    private static StackPanel Empty(string title, string message, string? button = null, Action? action = null)
    {
        var heading = Paragraph(title, 15, Dark, true);
        var text = Paragraph(message, 13, Quiet);
        heading.TextAlignment = text.TextAlignment = TextAlignment.Center;
        var panel = Margin(Stack(Icon("archive", 25, Quiet), Margin(heading, t: 12), Margin(text, t: 5)), 14, 36, 14, 24);
        if (action != null && button != null)
        {
            var link = Margin(Ui.Button(button, action), t: 14);
            link.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(link);
        }
        return panel;
    }

    private static Border Frame(UIElement body, bool reading = false)
    {
        var frame = new Border { Child = body, MaxWidth = reading ? 1100 : 1240 };
        frame.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 900 || e.NewSize.Height < 510;
            double x = compact ? 18 : 34, y = compact ? 16 : 24;
            frame.Padding = new Thickness(x, y, x, reading ? y : 0);
        };
        return frame;
    }
}
