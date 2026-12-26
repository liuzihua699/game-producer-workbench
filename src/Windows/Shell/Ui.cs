using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GameProducerWorkbench;

/// <summary>本地界面基础组件。禁止将项目内容解析为标记语言。</summary>
public static class Ui
{
    internal const string Ink = "#19232E", Secondary = "#495D6C", Muted = "#5B707C",
        Emerald = "#087D68", Selected = "#E2F4EE", Line = "#E0EAE6", Ground = "#FCFEFD";
    internal const string TitleBar = "TitleBar", Sidebar = "#F3F9F6";
    private static DeskAppearance appearance = DeskAppearance.Load();
    private static DeskColors palette = new(appearance.Theme);
    private static readonly Dictionary<string, SolidColorBrush> Colors = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<double, FontStep> Steps = new();
    private static readonly Dictionary<string, Geometry> Paths = new();

    public static SolidColorBrush Brush(string hex)
    {
        if (!Colors.TryGetValue(hex, out var brush))
        {
            // 窗口标题栏、边框和已打开的浮层共用这些画刷实例。
            brush = palette.Sample(hex);
            Colors.Add(hex, brush);
        }
        return brush;
    }

    public static double Size(double baseline) => appearance.Scale(baseline);
    internal static double Space(double compact, double relaxed) => appearance.Space(compact, relaxed);

    private sealed class FontStep : DependencyObject
    {
        internal static readonly DependencyProperty Value = DependencyProperty.Register(
            "Value", typeof(double), typeof(FontStep));
    }

    // 每种字号共用一个绑定源，让已有标签同步更新，无需保留页面或窗口引用。
    public static void BindSize(FrameworkElement element, double baseline)
    {
        if (!Steps.TryGetValue(baseline, out var step))
        {
            step = new FontStep();
            step.SetValue(FontStep.Value, Size(baseline));
            Steps.Add(baseline, step);
        }
        element.SetBinding(TextElement.FontSizeProperty, new Binding
        {
            Source = step, Path = new PropertyPath(FontStep.Value), Mode = BindingMode.OneWay
        });
    }

    public static TextBlock Text(string text, double size = 13, string color = "#202831", bool bold = false)
    {
        var label = new TextBlock
        {
            Text = text, Foreground = Brush(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        BindSize(label, size);
        return label;
    }

    // 所有图标都使用 24 单位的网格，并保持一致的视觉边界。
    private static string Shape(string name) => name switch
    {
        "home" => "M3 10L12 2.8 21 10V20Q21 21 20 21H15V14H9V21H4Q3 21 3 20Z",
        "tasks" => "M9 4H6Q4 4 4 6V20Q4 21 6 21H18Q20 21 20 20V6Q20 4 18 4H15 M9 2H15V6H9Z M8 13L11 16 16 10.8",
        "team" => "M14 7.6A4 4 0 1 1 6 7.6A4 4 0 1 1 14 7.6 M2.5 20V18Q3 14 10 14Q17 14 17.5 18V20 M17 4Q23 7.5 17 11 M20 14Q22 15.3 22 18V20",
        "memory" => "M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4Z M8 1.8V5.8 M16 1.8V5.8 M8 10H16 M8 14H14",
        "book" => "M2 4Q8 2 12 5Q16 2 22 4V20Q16 18 12 21Q8 18 2 20Z M12 5V21 M5.5 8H8.5 M15.5 8H18.5 M5.5 12H8.5 M15.5 12H18.5",
        "history" => "M3.2 10A9 9 0 1 1 4.5 17 M3 4V10H8 M12 7V12L15 14",
        "search" => "M18.5 10.5A8 8 0 1 1 2.5 10.5A8 8 0 1 1 18.5 10.5 M16.4 16.4L22 22",
        "copy" => "M10 8H19Q21 8 21 10V19Q21 21 19 21H10Q8 21 8 19V10Q8 8 10 8Z M4.5 16Q3 16 3 14V5Q3 3 5 3H14Q16 3 16 4.5",
        "refresh" => "M3.5 10A8.5 8.5 0 0 1 20 8 M20 3V8H15 M20.5 14A8.5 8.5 0 0 1 4 16 M4 21V16H9",
        "back" => "M20 12H4 M10.5 5.5L4 12 10.5 18.5",
        "next" => "M9 5L16 12 9 19",
        "down" => "M5 9L12 16 19 9",
        "more" => "M5 12H5.9 M11.5 12H12.4 M18.2 12H19.1",
        "check" => "M4 12L9.5 17.5 20 6.5",
        "x" => "M5 5L19 19 M19 5L5 19",
        "clock" => "M21.5 12A9.5 9.5 0 1 1 2.5 12A9.5 9.5 0 1 1 21.5 12 M12 6.5V12L16 14.5",
        "alert" => "M10.5 4Q12 1 13.5 4L22 19Q22.8 21 20.5 21H3.5Q1.2 21 2 19Z M12 9V13.5 M12 17V17.4",
        "lock" => "M7 10V7A5 5 0 0 1 17 7V10 M6 10H18Q20 10 20 12V19Q20 21 18 21H6Q4 21 4 19V12Q4 10 6 10Z M12 14V17",
        "grid" => "M3 3H11V13H3Z M15 3H21V9H15Z M3 17H11V21H3Z M15 13H21V21H15Z",
        "filter" => "M2 5H22 M5 12H19 M9 19H15",
        "file" => "M6 2.5H14L20 8.5V19.5Q20 21.5 18 21.5H6Q4 21.5 4 19.5V4.5Q4 2.5 6 2.5Z M14 3V8.5H19 M8 13H16 M8 17H13",
        "cube" => "M12 2L21 7V17L12 22L3 17V7Z M3 7L12 12L21 7 M12 12V22",
        "image" => "M5 3H19Q21 3 21 5V19Q21 21 19 21H5Q3 21 3 19V5Q3 3 5 3Z M3 17L9 11 14 16 17 13 21 17 M17 8A1.6 1.6 0 1 1 13.8 8A1.6 1.6 0 1 1 17 8",
        "pin" => "M8 3H16 M9 3V10L5 14V16H19V14L15 10V3 M12 16V22",
        "discussion" => "M4 3H20Q22 3 22 5V16Q22 18 20 18H8L3 22V5Q3 3 4 3Z M7.5 8.5H17 M7.5 12.5H14",
        "decision" => "M3 12L12 3 21 12 12 21Z M9 12L11.3 14.3 15.5 10",
        "changes" => "M3 7H21L16 2 M21 17H3L8 22",
        "iterations" => "M2 7L12 2 22 7 12 12Z M2 12L12 17 22 12 M2 17L12 22 22 17",
        "archive" => "M3 3H21Q22 3 22 4V8H2V4Q2 3 3 3Z M4 8V19Q4 21 6 21H18Q20 21 20 19V8 M9 12H15",
        "settings" => "M3 6H8 M12 6H21 M3 18H12 M16 18H21 M12 6A2 2 0 1 1 8 6A2 2 0 1 1 12 6 M16 18A2 2 0 1 1 12 18A2 2 0 1 1 16 18",
        "user" => "M16.6 7.5A4.6 4.6 0 1 1 7.4 7.5A4.6 4.6 0 1 1 16.6 7.5 M4 21V19Q4 14.5 12 14.5Q20 14.5 20 19V21",
        "help" => "M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12 M8.8 9A3.3 3.3 0 1 1 13.5 11.3Q12 12 12 14 M12 17.5V17.8",
        "play" => "M6 3L20 12 6 21Z",
        "target" => "M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12 M17 12A5 5 0 1 1 7 12A5 5 0 1 1 17 12 M12 12L21 3",
        "calendar" => "M5 4H19Q21 4 21 6V19Q21 21 19 21H5Q3 21 3 19V6Q3 4 5 4Z M8 2V6 M16 2V6 M3 10H21 M8 14H10 M14 14H16 M8 17H10",
        "arrow" => "M4 12H20 M13 5L20 12 13 19",
        "external" => "M13 3H21V11 M11 13L21 3 M9 4H5Q3 4 3 6V19Q3 21 5 21H18Q20 21 20 19V15",
        "collapse" => "M4 3H20Q21 3 21 4V20Q21 21 20 21H4Q3 21 3 20V4Q3 3 4 3Z M9 3V21 M17 8L13 12 17 16",
        "expand" => "M4 3H20Q21 3 21 4V20Q21 21 20 21H4Q3 21 3 20V4Q3 3 4 3Z M9 3V21 M13 8L17 12 13 16",
        "minimize" => "M5 12H19",
        "maximize" => "M5 4H19Q20 4 20 5V19Q20 20 19 20H5Q4 20 4 19V5Q4 4 5 4Z",
        "restore" => "M4 8H16V20H4Z M8 8V4H20V16H16",
        "chart" => "M3 3V21H21 M8 17V11 M13 17V5 M18 17V8",
        "progress" => "M3 11H6L9 4 14 20 17 11H21",
        "flow" => "M3 3H10V10H3Z M14 14H21V21H14Z M6.5 10V14Q6.5 17.5 10 17.5H14",
        "pause" => "M8 5V19 M16 5V19",
        "branch" => "M10 3H17L21 7V15Q21 16 20 16H10Q9 16 9 15V4Q9 3 10 3Z M17 3V7H21 M5 8H4Q3 8 3 9V20Q3 21 4 21H13Q14 21 14 20V19",
        _ => "M12 2Q13 11 22 12Q13 13 12 22Q11 13 2 12Q11 11 12 2Z"
    };

    public static FrameworkElement Icon(string name, double size = 16, string color = "#53606F")
    {
        if (!Paths.TryGetValue(name, out var drawing))
        {
            drawing = Geometry.Parse(Shape(name));
            drawing.Freeze();
            Paths.Add(name, drawing);
        }
        var path = new Path { Width = 24, Height = 24, Data = drawing, Stroke = Brush(color),
            StrokeThickness = name == "more" ? 3.2 : size < 14 ? 1.85 : 1.65,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        return new Viewbox { Width = size, Height = size, Child = path, VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = false, SnapsToDevicePixels = false, IsHitTestVisible = false };
    }

    internal static DrawingImage Mark()
    {
        var group = new DrawingGroup();
        using (var pen = group.Open())
        {
            pen.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(15, 172, 139),
                Color.FromRgb(4, 111, 94), 55), null, new Rect(0, 0, 48, 48), 12, 12);
            pen.DrawGeometry(Brushes.White, null, Geometry.Parse(
                "M23.5 5Q25.6 19.2 36 21.2Q25.6 23.3 23.5 36.5Q21.4 23.3 10.5 21.2Q21.4 19.2 23.5 5Z"));
            pen.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(211, 255, 240)), 2.3) { StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round }, Geometry.Parse(
                "M14 26Q3 37.5 9 38Q16.4 39 32.5 24Q48 8 34 12L31.8 13"));
            pen.DrawEllipse(Brushes.White, null, new Point(36, 11.6), 2.45, 2.45);
        }
        var mark = new DrawingImage(group);
        mark.Freeze();
        return mark;
    }

    public static Button Button(string label, Action click, string icon = "", bool primary = false)
    {
        var color = primary ? "OnPrimary" : Ink;
        var body = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon.Length > 0) body.Children.Add(Icon(icon, 16, color));
        if (label.Length > 0)
        {
            var text = Text(label, 12.5, color, primary);
            if (icon.Length > 0) text.Margin = new Thickness(7, 0, 0, 0);
            body.Children.Add(text);
        }
        var b = new Button { Content = body, Background = Brush(primary ? "Primary" : "#FFFFFF"),
            BorderBrush = Brush(primary ? "Primary" : "#CADAD4"), BorderThickness = new Thickness(1),
            Padding = new Thickness(label.Length == 0 ? 9 : 14, 8, label.Length == 0 ? 9 : 14, 8) };
        AutomationProperties.SetName(b, label.Length > 0 ? label : icon);
        b.Click += (_, _) => click();
        return b;
    }

    internal static (string Fore, string Back) Tone(string tone) => tone switch
    {
        "green" => ("#087762", "#DFF4EC"),
        "blue" => ("#335FCE", "#EAF0FF"),
        "orange" => ("#A9580C", "#FFF1DC"),
        "red" => ("#BE4037", "#FFEEEA"),
        "violet" => ("#6C4DBB", "#F2EDFF"),
        _ => ("#526674", "#EDF3F2")
    };

    public static Border Badge(string label, string tone = "gray")
    {
        var colors = Tone(tone);
        return new Border { Child = Text(label, 12, colors.Fore), Background = Brush(colors.Back),
            CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    public static Border Panel(UIElement child, double padding = 16) => new()
    {
        Child = child, Background = Brush("#FFFFFF"), CornerRadius = new CornerRadius(12),
        Padding = new Thickness(padding), BorderBrush = Brush(Line), BorderThickness = new Thickness(1)
    };

    public static void Configure(Window window)
    {
        window.Resources.MergedDictionaries.Add(UiStyles.Build());
        ApplyWindow(window);
        window.Foreground = Brush(Ink);
        window.Background = Brush(Ground);
        window.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
    }

    private static void ApplyWindow(Window window)
    {
        window.FontFamily = appearance.Family;
        window.FontSize = appearance.Size;
        UiStyles.Update(window);
    }

    public static void ShowSettings(Window owner, Action refresh)
    {
        var dialog = new AppearanceWindow(owner, appearance);
        if (dialog.ShowDialog() != true) return;
        ApplyAppearance(owner, dialog.Choice, refresh);
    }

    internal static string AdjustText(Window owner, int delta, Action refresh)
    {
        int size = delta == 0 ? DeskAppearance.Default.Size : Math.Clamp(appearance.Size + delta,
            DeskAppearance.Sizes[0].Size, DeskAppearance.Sizes[^1].Size);
        if (size == appearance.Size) return $"当前正文字号 {size}";
        var choice = appearance with { Size = size };
        bool saved = choice.Save();
        ApplyAppearance(owner, choice, refresh);
        return $"正文字号 {size}   ·   " + (saved ? "Ctrl + 0 恢复标准" : "未能保存，仅本次有效");
    }

    private static void ApplyAppearance(Window owner, DeskAppearance choice, Action refresh)
    {
        appearance = choice;
        palette = new DeskColors(appearance.Theme);
        foreach (var (key, brush) in Colors) brush.Color = palette.Resolve(key);
        foreach (var (baseline, step) in Steps) step.SetValue(FontStep.Value, Size(baseline));
        ApplyWindow(owner);
        refresh();
    }
}
