using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using static GameProducerWorkbench.ShellView;

namespace GameProducerWorkbench;

internal sealed class AppearanceWindow : Window
{
    private readonly RadioButton[] themes = new RadioButton[DeskAppearance.Themes.Length];
    private readonly ComboBox fonts = new(), sizes = new();
    private readonly Border sample = new();
    private readonly TextBlock sampleHeading = new(), sampleText = new();
    private readonly TextBlock note = Ui.Text("仅保存在这台电脑上", 12, Ui.Muted);
    private readonly Button apply;
    private bool sessionOnly;
    internal DeskAppearance Choice { get; private set; }

    internal AppearanceWindow(Window owner, DeskAppearance current)
    {
        Owner = owner;
        Choice = current;
        Title = "外观设置";
        Icon = owner.Icon;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Width = Math.Min(590, Math.Min(owner.ActualWidth, SystemParameters.WorkArea.Width) - 24);
        MaxHeight = Math.Min(owner.ActualHeight, SystemParameters.WorkArea.Height) - 24;
        SizeToContent = SizeToContent.Height;
        Ui.Configure(this);
        AutomationProperties.SetAutomationId(this, "appearance-dialog");

        var frame = RowsOf(0, -1, 0);
        Content = new Border
        {
            Child = frame, Background = Ui.Brush("#FFFFFF"), BorderBrush = Ui.Brush("FieldBorder"),
            BorderThickness = new Thickness(1)
        };
        var heading = Columns(0, -1, 0);
        Put(heading, Ui.Icon("settings", 21, Ui.Emerald));
        Put(heading, Spaced(Label(Title, 17, Ui.Ink, true), 10), 1);
        Put(heading, note, 2).VerticalAlignment = VerticalAlignment.Center;
        var title = Put(frame, new Border
        {
            Background = Ui.Brush(Ui.TitleBar), Padding = new Thickness(23, 14, 23, 14),
            Child = heading, BorderBrush = Ui.Brush(Ui.Line), BorderThickness = new Thickness(0, 0, 0, 1)
        });
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        var body = new StackPanel { Margin = new Thickness(23, 16, 23, 17) };
        Put(frame, Scroll(body, "appearance-body"), row: 1);
        body.Children.Add(Label("主题", 13, Ui.Ink, true));
        var options = new UniformGrid { Rows = 1, Margin = new Thickness(-5, 8, -5, 17) };
        KeyboardNavigation.SetTabNavigation(options, KeyboardNavigationMode.Once);
        options.PreviewKeyDown += ChangeTheme;
        body.Children.Add(options);
        for (int i = 0; i < themes.Length; i++)
        {
            var (key, name) = DeskAppearance.Themes[i];
            var content = new StackPanel();
            content.Children.Add(Miniature(new DeskColors(key)));
            content.Children.Add(Spaced(Label(name, 13, Ui.Ink, true), 2, 8, 24, 2));
            var option = themes[i] = new RadioButton
            {
                Style = (Style)FindResource("AppearanceOption"), GroupName = "desk-theme",
                Content = content, Margin = new Thickness(5, 0, 5, 0)
            };
            AutomationProperties.SetName(option, name);
            AutomationProperties.SetAutomationId(option, "appearance-" + key);
            option.Checked += (_, _) => Preview();
            options.Children.Add(option);
        }

        var controls = Columns(-1.65, 14, -1);
        body.Children.Add(controls);
        Put(controls, Field("中文字体", "font", fonts, DeskAppearance.Typefaces.Select(x => x.Name).ToArray()));
        Put(controls, Field("正文字号", "size", sizes, DeskAppearance.Sizes.Select(x => x.Name).ToArray()), 2);
        sampleHeading.Text = "阅读预览  ·  制作人工作台";
        sampleHeading.FontWeight = FontWeights.Bold;
        sampleText.Text = "在任务清单中查看进展、岗位回报和送审证据。";
        sampleText.TextWrapping = TextWrapping.Wrap;
        var page = new StackPanel();
        page.Children.Add(sampleHeading);
        page.Children.Add(Spaced(sampleText, top: 5));
        sample.Child = page;
        sample.Padding = new Thickness(15, 12, 15, 13);
        sample.BorderThickness = new Thickness(1);
        sample.CornerRadius = new CornerRadius(9);
        AutomationProperties.SetAutomationId(sample, "appearance-preview");
        body.Children.Add(Spaced(sample, top: 17));

        var actions = Columns(0, -1, 0, 0);
        var reset = Put(actions, Ui.Button("恢复默认", () => Select(DeskAppearance.Default), "refresh"));
        var close = Put(actions, Ui.Button("关闭", () => DialogResult = false), 2);
        apply = Put(actions, Spaced(Ui.Button("应用", Apply, primary: true), 10), 3);
        AutomationProperties.SetAutomationId(reset, "appearance-reset");
        AutomationProperties.SetAutomationId(close, "appearance-close");
        AutomationProperties.SetAutomationId(apply, "appearance-apply");
        close.IsCancel = true;
        apply.IsDefault = true;
        apply.MinWidth = 86;
        Put(frame, new Border
        {
            Child = actions, Padding = new Thickness(23, 13, 23, 15),
            BorderBrush = Ui.Brush(Ui.Line), BorderThickness = new Thickness(0, 1, 0, 0)
        }, row: 2);

        Select(current);
        Loaded += (_, _) => themes.First(item => item.IsChecked == true).Focus();
    }

    private void ChangeTheme(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        int index = Array.FindIndex(themes, item => item.IsKeyboardFocused);
        if (index < 0) return;
        int next = e.Key switch
        {
            Key.Left or Key.Up => (index + themes.Length - 1) % themes.Length,
            Key.Right or Key.Down => (index + 1) % themes.Length,
            Key.Home => 0, Key.End => themes.Length - 1, _ => -1
        };
        if (next < 0) return;
        e.Handled = true;
        themes[next].IsChecked = true;
        themes[next].Focus();
    }

    private StackPanel Field(string caption, string key, ComboBox box, string[] options)
    {
        var field = new StackPanel();
        field.Children.Add(Label(caption, 13, Ui.Ink, true));
        box.ItemsSource = options;
        box.MinHeight = 37;
        box.SelectionChanged += (_, _) => Preview();
        AutomationProperties.SetName(box, caption);
        AutomationProperties.SetAutomationId(box, "appearance-" + key);
        field.Children.Add(Spaced(box, top: 7));
        return field;
    }

    private static Border Miniature(DeskColors colors)
    {
        // Draw a small window from the actual palette, independent of the active theme.
        var window = RowsOf(10, -1);
        window.Height = 51;
        Put(window, new Border { Background = colors.Sample(Ui.TitleBar) });
        var layout = Put(window, Columns(-1, -3), row: 1);
        layout.Background = colors.Sample(Ui.Ground);
        var rail = Put(layout, new Border { Background = colors.Sample(Ui.Sidebar) });
        rail.Child = Spaced(new Border
        {
            Background = colors.Sample(Ui.Emerald), CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Top, Height = 4
        }, 5, 8, 6);
        var lines = new StackPanel { Margin = new Thickness(8, 5, 8, 4) };
        lines.Children.Add(Spaced(new Border { Height = 4, Width = 30, HorizontalAlignment = HorizontalAlignment.Left,
            Background = colors.Sample(Ui.Ink), CornerRadius = new CornerRadius(2) }, bottom: 5));
        lines.Children.Add(new Border { Height = 3, Background = colors.Sample(Ui.Muted), CornerRadius = new CornerRadius(2) });
        Put(layout, Spaced(new Border { Child = lines, Background = colors.Sample("#FFFFFF"),
            CornerRadius = new CornerRadius(3) }, 6, 6, 6, 6), 1);
        return new Border { Child = window, BorderBrush = colors.Sample(Ui.Line), BorderThickness = new Thickness(1) };
    }

    private void Select(DeskAppearance choice)
    {
        themes[Array.FindIndex(DeskAppearance.Themes, item => item.Key == choice.Theme)].IsChecked = true;
        fonts.SelectedIndex = Array.FindIndex(DeskAppearance.Typefaces, item => item.Key == choice.Font);
        sizes.SelectedIndex = Array.FindIndex(DeskAppearance.Sizes, item => item.Size == choice.Size);
        Preview();
    }

    private void Preview()
    {
        if (fonts.SelectedIndex < 0 || sizes.SelectedIndex < 0) return;
        var theme = Array.FindIndex(themes, item => item.IsChecked == true);
        if (theme < 0) return;
        Choice = new DeskAppearance(DeskAppearance.Themes[theme].Key,
            DeskAppearance.Typefaces[fonts.SelectedIndex].Key, DeskAppearance.Sizes[sizes.SelectedIndex].Size);
        var colors = new DeskColors(Choice.Theme);
        sample.Background = colors.Sample("#FFFFFF");
        sample.BorderBrush = colors.Sample(Ui.Line);
        sampleText.FontFamily = sampleHeading.FontFamily = Choice.Family;
        sampleHeading.FontSize = Choice.Size + 1;
        sampleHeading.Foreground = colors.Sample(Ui.Emerald);
        sampleText.FontSize = Choice.Size;
        sampleText.Foreground = colors.Sample(Ui.Ink);
    }

    private void Apply()
    {
        if (sessionOnly || Choice.Save())
        {
            DialogResult = true;
            return;
        }
        // Keep the window usable even when the local profile is read-only.
        sessionOnly = true;
        note.Text = "未能保存到本机，可仅在本次使用";
        note.Foreground = Ui.Brush("#A54538");
        apply.Content = Ui.Text("仅本次应用", 13, "OnPrimary", true);
        AutomationProperties.SetName(apply, "仅本次应用");
        apply.Focus();
    }
}
