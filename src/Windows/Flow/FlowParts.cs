using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private static readonly GridLength Star = new(1, GridUnitType.Star);
    private static void RowsOf(Grid grid, params GridLength[] rows)
    {
        foreach (var height in rows) grid.RowDefinitions.Add(new RowDefinition { Height = height });
    }

    private static void ColumnsOf(Grid grid, params GridLength[] columns)
    {
        foreach (var width in columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
    }

    private static void Place(Grid grid, UIElement child, int row = 0, int column = 0)
    {
        Grid.SetRow(child, row);
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    private static void Replace(Grid grid, UIElement child)
    {
        grid.Children.Clear();
        grid.Children.Add(child);
    }

    private static void Dock(DockPanel panel, UIElement child, Dock side)
    {
        DockPanel.SetDock(child, side);
        panel.Children.Add(child);
    }

    private static StackPanel Row(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    private static TextBlock Label(string text, double size = 13, string color = Ink, bool bold = false)
    {
        var t = Ui.Text(text, size, color, bold);
        t.VerticalAlignment = VerticalAlignment.Center;
        return t;
    }

    private static TextBlock Body(string text, double size = 13, string color = Sub, bool bold = false)
    {
        var t = Ui.Text(text, size, color, bold);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        t.LineHeight = t.FontSize * 1.65;
        return t;
    }

    private static Border Box(UIElement child, string color, double radius, Thickness padding) => new()
    {
        Child = child, Background = Ui.Brush(color), CornerRadius = new CornerRadius(radius),
        Padding = padding, VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Strip(UIElement child, Thickness padding) => new()
    {
        Child = child, Padding = padding, Background = Ui.Brush("#FFFFFF"),
        BorderBrush = Ui.Brush(Line), BorderThickness = new Thickness(0, 0, 0, 1)
    };

    private static ScrollViewer Scroller(string title)
    {
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = true };
        AutomationProperties.SetName(scroller, title);
        return scroller;
    }

    private static Button Link(UIElement child, string hint, Action click, Thickness pad = default)
    {
        var b = new Button { Content = child, ToolTip = hint, Padding = pad,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(b, hint);
        b.Click += (_, _) => click();
        return b;
    }

    private static Button SmallButton(string text, string icon, Action click)
    {
        var label = Label(text, 12, Sub);
        label.Margin = new Thickness(6, 0, 0, 0);
        return Link(Row(Glyph(icon, 15, Sub), label), text, click, new Thickness(8, 6, 8, 6));
    }

    private static Button IconButton(string icon, string hint, Action click)
    {
        var b = Link(Glyph(icon, 16, Sub), hint, click);
        b.Width = b.Height = 30;
        return b;
    }

    private static FrameworkElement Glyph(string name, double size, string color)
    {
        var path = name switch
        {
            "fit" => "M9 4H4V9 M15 4H20V9 M4 15V20H9 M15 20H20V15",
            "plus" => "M4 12H20 M12 4V20",
            "minus" => "M4 12H20",
            "up" => "M12 20V4 M5 11L12 4 19 11",
            "locate" => "M19.5 12A7.5 7.5 0 1 1 4.5 12A7.5 7.5 0 1 1 19.5 12 M12 2V6 M12 18V22 M2 12H6 M18 12H22 M11 12H13",
            "submit" => "M13.5 3H6A2 2 0 0 0 4 5V19Q4 21 6 21H13 M9 8H13 M9 12H12 M9 16H10 M13 16L21 8 18 5 10 13 9 17Z",
            "flowLine" => "M2 12H21 M16 7L21 12 16 17",
            "linkLine" => "M2 12H5 M10 12H14 M19 12H22",
            "cube" => "M12 2L21 7V17L12 22 3 17V7Z M3 7L12 12 21 7 M12 12V22",
            "mesh" => "M3 5L17 2 22 15 8 22 2 14Z M3 5L10 10 17 2 M2 14L10 10 22 15 M10 10L8 22",
            "screen" => "M3 4H21V17H3Z M12 17V21 M7 21H17 M7 12L10 9 13 12 17 8",
            "motion" => "M5 3H19Q21 3 21 5V19Q21 21 19 21H5Q3 21 3 19V5Q3 3 5 3 M10 8L16 12 10 16Z",
            "approve" => "M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12 M7.8 12.1L11 15.2 16.8 9",
            "proof" => "M9.5 8.5L15.2 2.8C19.8 -1.3 25.2 5 20.7 9.5L10 20.2C5.8 24.2 -0.7 18 3.7 13.5L13.6 3.6 M16.8 7.8L9.1 15.5C7 17.5 4.8 15.2 6.7 13.2L14.3 5.6",
            "related" => "M9 8L12.4 4.6C18 -1 25 6 19.4 11.6L16 15 M8 9L4.6 12.4C-1 18 6 25 11.6 19.4L15 16 M8.5 15.5L15.5 8.5",
            _ => ""
        };
        if (path == "") return Ui.Icon(name, size, color);
        return new Viewbox { Width = size, Height = size, UseLayoutRounding = false, VerticalAlignment = VerticalAlignment.Center,
            Child = new Path { Data = Geometry.Parse(path), Width = 24, Height = 24, Stroke = Ui.Brush(color),
                StrokeThickness = 1.75, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, SnapsToDevicePixels = false } };
    }

    private static (string Ink, string Tint) Colors(string tone) => tone switch
    {
        "blue" => ("#385FD4", "#EBF0FF"),
        "orange" => ("#AF601B", "#FFF2DF"),
        "red" => ("#BF4A42", "#FDEEEB"),
        "violet" => ("#7157C1", "#F0EDFF"),
        "green" => (Accent, Mint),
        _ => (Sub, "#EDF2F2")
    };

    private static Border Tile(string icon, string tone, int size = 34)
    {
        var (ink, tint) = Colors(tone);
        var box = Box(Glyph(icon, size * .55, ink), tint, 9, new Thickness());
        box.Height = box.Width = size;
        return box;
    }
}
