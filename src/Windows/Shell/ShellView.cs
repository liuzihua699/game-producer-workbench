using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal static class ShellView
{
    private static GridLength Length(double size) => size == 0 ? GridLength.Auto :
        size < 0 ? new GridLength(-size, GridUnitType.Star) : new GridLength(size);

    internal static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (var w in widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(w) });
        return grid;
    }

    internal static Grid RowsOf(params double[] heights)
    {
        var grid = new Grid();
        foreach (var h in heights) grid.RowDefinitions.Add(new RowDefinition { Height = Length(h) });
        return grid;
    }

    internal static T Put<T>(Grid grid, T child, int column = 0, int row = 0) where T : UIElement
    {
        if (column > 0) Grid.SetColumn(child, column);
        if (row > 0) Grid.SetRow(child, row);
        grid.Children.Add(child);
        return child;
    }

    internal static StackPanel LineOf(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    internal static T Spaced<T>(T child, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : FrameworkElement
    {
        child.Margin = new Thickness(left, top, right, bottom);
        return child;
    }

    internal static TextBlock Label(string value, double size = 13, string color = Ink, bool bold = false)
    {
        var label = Text(value, size, color, bold);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    internal static TextBlock Prose(string value, double size = 13, string color = Secondary, int lines = 0)
    {
        var text = Label(value, size, color);
        text.TextWrapping = TextWrapping.Wrap;
        text.LineHeight = Math.Ceiling(text.FontSize * 1.62);
        text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        if (lines > 0) text.MaxHeight = text.LineHeight * lines;
        return text;
    }

    internal static Border Rule(bool vertical = false) => new()
    {
        Background = Brush(Line), Width = vertical ? 1 : double.NaN, Height = vertical ? double.NaN : 1
    };

    // Keep status and identifiers readable. Only the subject may give way to
    // ellipsis, and the corresponding button provides its full accessible name.
    internal static Grid ListRow(string title, FrameworkElement leading, FrameworkElement trailing, bool bold = false)
    {
        var row = Columns(0, -1, 0);
        row.MinHeight = 30;
        Put(row, leading);
        Put(row, Spaced(Label(title.Replace('\r', ' ').Replace('\n', ' '), 14, Ink, bold), 12, 0, 16), 1);
        Put(row, trailing, 2);
        return row;
    }

    internal static TextBlock ListField(string value, double ems, string color = Muted)
    {
        var field = Label(value, 12, color);
        field.MinWidth = Math.Ceiling(Ui.Size(12) * ems);
        return field;
    }

    internal static TextBlock ListTime(DateTimeOffset at)
    {
        var stamp = ListField(ShellIndex.Short(at), 6.6);
        stamp.TextAlignment = TextAlignment.Right;
        stamp.ToolTip = ShellIndex.Full(at);
        return stamp;
    }

    internal static Button Click(UIElement body, string name, Action action, string? tip = null)
    {
        var button = new Button { Content = body, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(0), Padding = new Thickness(0), Background = Brushes.Transparent };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        if (tip != null)
        {
            button.ToolTip = tip;
            ToolTipService.SetInitialShowDelay(button, 450);
            ToolTipService.SetShowDuration(button, 18000);
        }
        return button;
    }

    internal static Button Glyph(string name, string tip, Action action, double side = 34, string color = Secondary)
    {
        var button = Click(Icon(name, 16, color), tip, action, tip);
        button.Width = button.Height = side;
        return button;
    }

    internal static Border Tile(string icon, string tone, double size = 35)
    {
        var colors = Tone(tone);
        return new Border { Width = size, Height = size, Background = Brush(colors.Back), CornerRadius = new CornerRadius(10),
            Child = Icon(icon, size / 2, colors.Fore), VerticalAlignment = VerticalAlignment.Center };
    }

    internal static ScrollViewer Scroll(UIElement content, string key)
    {
        var view = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content,
            CanContentScroll = false, Focusable = false, PanningMode = PanningMode.VerticalOnly
        };
        AutomationProperties.SetAutomationId(view, key);
        return view;
    }

    internal static StackPanel Empty(string title, string body, string icon = "search")
    {
        var result = new StackPanel { Margin = new Thickness(20, 44, 20, 28) };
        result.Children.Add(Icon(icon, 27, Muted));
        var heading = Spaced(Label(title, 15, Ink, true), 0, 15, 0, 6);
        heading.TextAlignment = TextAlignment.Center;
        result.Children.Add(heading);
        if (body.Length > 0)
        {
            var line = Prose(body, 13, Muted);
            line.TextAlignment = TextAlignment.Center;
            result.Children.Add(line);
        }
        return result;
    }

    internal static ComboBox Choice(string label, IEnumerable<string> values, string value, Action<string> changed)
    {
        var options = values.ToList();
        var field = new ComboBox { ItemsSource = options, SelectedIndex = Math.Max(0, options.IndexOf(value)),
            ToolTip = label, MinHeight = 37, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(field, label);
        AutomationProperties.SetAutomationId(field, label);
        field.SelectionChanged += (_, _) => { if (field.SelectedItem is string item) changed(item); };
        return field;
    }

    internal static Grid Input(string name, string placeholder, string value, out TextBox field, bool large = false)
    {
        var root = new Grid { Height = large ? 54 : 38 };
        var inset = large ? 48 : 31;
        var box = new TextBox
        {
            Text = value, MaxLength = 180, FontSize = Ui.Size(large ? 15 : 13),
            Padding = new Thickness(inset, 0, large ? 46 : 30, 0), VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(large ? 0 : 1)
        };
        field = box;
        AutomationProperties.SetName(box, name);
        AutomationProperties.SetAutomationId(box, name);
        root.Children.Add(box);
        var glyph = Spaced(Icon("search", large ? 20 : 14, Muted), large ? 16 : 11);
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(glyph);
        var hint = Spaced(Label(placeholder, large ? 15 : 12.5, Muted), inset + 1, 0, 8);
        hint.IsHitTestVisible = false;
        root.Children.Add(hint);
        var clear = Spaced(Glyph("x", "清空搜索", () => { box.Clear(); box.Focus(); }, large ? 32 : 26), 0, 0, large ? 10 : 4);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        root.Children.Add(clear);
        void Update()
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = box.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        box.TextChanged += (_, _) => Update();
        Update();
        return root;
    }
}
