using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameProducerWorkbench;

public static class PeoplePage
{
    public static FrameworkElement Build(DeskContext ctx) => new PeopleView(ctx).Build();
}

internal sealed partial class PeopleView
{
    private const string Ink = "#19232E", Body = "#495D6C", Muted = "#5B707C", Green = "#087D68",
        Line = "#E0EAE6", Selected = "#E2F4EE";
    private readonly DeskContext _ctx;
    private readonly JsonObject[] _roles;
    private readonly Dictionary<string, string> _names;
    private readonly string _prefix;
    private readonly bool _maintenance;

    internal PeopleView(DeskContext ctx)
    {
        _ctx = ctx;
        // The same role can be reached through a game entry or an archived maintenance task.
        // Keep its filters and open handoff separate so one view never replaces the other.
        _maintenance = ctx.Page == "role" && Rows(ctx.Data, "tasks").Any(t => Flag(t, "maintenance"))
            && !Rows(ctx.Data, "tasks").Any(t => !Flag(t, "maintenance"));
        _prefix = (_maintenance ? "people.maintenance." : "people.") + ctx.Route + ".";
        _roles = Rows(ctx.Data, "roles").ToArray();
        _names = _roles.ToDictionary(r => Field(r, "id"), r => Field(r, "name"));
        _names["project"] = "项目公共";
    }

    private string Get(string key, string fallback = "") => _ctx.Memory.GetValueOrDefault(_prefix + key, fallback);
    private void Save(string key, string value) => _ctx.Memory[_prefix + key] = value;
    private string Name(string id) => _names.GetValueOrDefault(id, id);

    internal FrameworkElement Build()
    {
        var root = new Grid { MaxWidth = _ctx.Page == "role" ? 1100 : 1240 };
        var page = _ctx.Page switch
        {
            "role" => Role(),
            "memory" => Memory(),
            _ => Team()
        };
        root.Children.Add(page);
        root.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 900 || e.NewSize.Height < 510;
            double side = compact ? 18 : 34, top = compact ? 16 : 24;
            page.Margin = new Thickness(side, top, side, _ctx.Page == "role" ? top : 0);
        };
        return root;
    }

    private static T Gap<T>(T element, double l = 0, double t = 0, double r = 0, double b = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(l, t, r, b);
        return element;
    }

    private static T Named<T>(T element, string id, string title) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, "people-" + id);
        AutomationProperties.SetName(element, title);
        return element;
    }

    private static TextBlock Label(string text, double size = 13, string color = Ink, bool bold = false)
    {
        var item = Ui.Text(text, size, color, bold);
        item.VerticalAlignment = VerticalAlignment.Center;
        return item;
    }

    private static TextBlock Prose(string text, double size = 13, string color = Body, int lines = 0, bool bold = false)
    {
        var item = Label(text, size, color, bold);
        item.TextWrapping = TextWrapping.Wrap;
        item.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        item.LineHeight = Math.Ceiling(item.FontSize * 1.62);
        if (lines > 0)
        {
            item.MaxHeight = item.LineHeight * lines;
            item.ToolTip = text;
        }
        return item;
    }

    private static StackPanel Horizontal(params UIElement[] children)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) line.Children.Add(child);
        return line;
    }

    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (var w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? GridLength.Auto :
                w < 0 ? new GridLength(-w, GridUnitType.Star) : new GridLength(w) });
        return grid;
    }

    private static void Put(Grid row, UIElement child, int column = 0)
    {
        Grid.SetColumn(child, column);
        row.Children.Add(child);
    }

    private static DockPanel Below(UIElement top, UIElement content)
    {
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(content);
        return dock;
    }

    private static Border Rule() => new() { Height = 1, Background = Ui.Brush(Line) };

    private static ScrollViewer Scroll(UIElement content, string id) =>
        Named(new ScrollViewer
        {
            Content = content, Focusable = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly
        }, id, id);

    private static Button Click(UIElement content, string id, string label, Action action)
    {
        var b = Named(new Button
        {
            Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0)
        }, id, label);
        b.Click += (_, _) => action();
        return b;
    }

    private static ComboBox Choice(string key, string label, double width, IEnumerable<(string Id, string Label)> options,
        string selected, Action<string> changed)
    {
        var items = options.ToArray();
        var combo = Named(new ComboBox
        {
            Width = width, MinHeight = 37, MaxDropDownHeight = 340, VerticalAlignment = VerticalAlignment.Center, ToolTip = label,
            ItemsSource = items.Select(o => o.Label).ToArray(),
            SelectedIndex = Math.Max(Array.FindIndex(items, e => e.Id == selected), 0)
        }, key, label);
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) changed(items[combo.SelectedIndex].Id); };
        return combo;
    }

    private Grid Search(string title, string hint, double width, Action update, out TextBox input)
    {
        var area = new Grid { MaxWidth = width, Height = 38, VerticalAlignment = VerticalAlignment.Center };
        var field = Named(new TextBox { Text = Get("query"), FontSize = Ui.Size(13),
            MaxLength = 300, Padding = new Thickness(31, 0, 29, 0) }, "query", title);
        input = field;
        var icon = Gap(Ui.Icon("search", 15, Muted), 10);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        var placeholder = Gap(Label(hint, 12.5, Muted), 31, r: 5);
        placeholder.IsHitTestVisible = false;
        var clear = Click(Ui.Icon("x", 14), "clear", "清空搜索", () => { field.Clear(); field.Focus(); });
        clear.ToolTip = "清空搜索";
        clear.Width = 28;
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        area.Children.Add(field);
        area.Children.Add(icon);
        area.Children.Add(placeholder);
        area.Children.Add(clear);
        void Mark()
        {
            placeholder.Visibility = field.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = field.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        field.TextChanged += (_, _) =>
        {
            Save("query", field.Text);
            Mark();
            update();
        };
        Mark();
        return area;
    }

    // The same controls survive filtering and window resizing, keeping keyboard focus and IME composition.
    private sealed class Tabs
    {
        private readonly Dictionary<string, Action<bool>> _mark = new();
        private readonly Action<string> _change;
        internal string Value { get; private set; }
        internal readonly WrapPanel Bar = new() { VerticalAlignment = VerticalAlignment.Center };

        internal Tabs(string initial, Action<string> change, params (string Id, string Title, int Count)[] options)
        {
            _change = change;
            Value = options.Any(o => o.Id == initial) ? initial : options[0].Id;
            foreach (var (id, title, count) in options)
            {
                var caption = Label(title);
                var number = Label(count.ToString(), 11.5);
                var badge = Gap(new Border { Child = number, CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 2, 5, 2) }, 6);
                badge.Visibility = count < 0 ? Visibility.Collapsed : Visibility.Visible;
                var button = Click(Horizontal(caption, badge), "tab-" + id, count < 0 ? title : $"{title} {count}", () => Select(id));
                button.Padding = new Thickness(1, 10, 1, 11);
                var line = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
                var tab = Gap(new Grid(), r: 18);
                tab.Children.Add(button);
                tab.Children.Add(line);
                Bar.Children.Add(tab);
                _mark[id] = active =>
                {
                    caption.Foreground = Ui.Brush(active ? Ink : Body);
                    caption.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                    badge.Background = Ui.Brush(active ? Selected : "#F1F5F4");
                    number.Foreground = Ui.Brush(active ? Green : Muted);
                    line.Background = active ? Ui.Brush(Green) : Brushes.Transparent;
                    AutomationProperties.SetItemStatus(button, active ? "已选" : "");
                };
                _mark[id](Value == id);
            }
        }

        internal void Select(string id)
        {
            if (Value == id) return;
            Value = id;
            foreach (var pair in _mark) pair.Value(pair.Key == id);
            _change(id);
        }
    }

    private static FrameworkElement Toolbar(Tabs tabs, FrameworkElement tools, double threshold)
    {
        var grid = Columns(-1, 0);
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(grid, tabs.Bar);
        Put(grid, tools, 1);
        grid.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < threshold;
            Grid.SetColumn(tools, compact ? 0 : 1);
            Grid.SetColumnSpan(tools, compact ? 2 : 1);
            Grid.SetColumnSpan(tabs.Bar, compact ? 2 : 1);
            Grid.SetRow(tabs.Bar, compact ? 1 : 0);
            tools.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            tools.Margin = new Thickness(0, 0, 0, compact ? 4 : 2);
        };
        return new Border { Child = grid, BorderBrush = Ui.Brush(Line), BorderThickness = new Thickness(0, 0, 0, 1) };
    }

    private static FrameworkElement Empty(string title, string detail, Action? reset = null)
    {
        var block = Gap(new StackPanel(), 20, 36, 20, 28);
        block.Children.Add(Ui.Icon("search", 26, Muted));
        var heading = Gap(Prose(title, 15, Ink, bold: true), t: 11, b: 5);
        heading.TextAlignment = TextAlignment.Center;
        block.Children.Add(heading);
        var text = Prose(detail, 13, Muted);
        text.TextAlignment = TextAlignment.Center;
        block.Children.Add(text);
        if (reset != null)
        {
            var button = Gap(Ui.Button("清除筛选", reset, "refresh"), t: 15);
            button.HorizontalAlignment = HorizontalAlignment.Center;
            block.Children.Add(button);
        }
        return block;
    }

    private static FrameworkElement Missing(string message) =>
        Empty(message, "请核对编号，按 Esc 回到列表。");
}
