using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using static GameProducerWorkbench.Ui;
using static GameProducerWorkbench.ShellView;

namespace GameProducerWorkbench;

public sealed partial class DeskShell
{
    private TextBlock _sync = null!, _currentName = null!, _projectCue = null!, _memoryCount = null!;
    private StackPanel _brand = null!;
    private Border _syncDot = null!, _shortcut = null!, _foldGlyph = null!;
    private Button _fold = null!, _wide = null!, _syncButton = null!, _back = null!;
    private Button _search = null!, _help = null!, _moreButton = null!, _memoryTab = null!;
    private readonly Border _drawerShade = new() { Visibility = Visibility.Collapsed };
    private readonly Border _moreLayer = new() { Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
    private bool _pinnedOpen = true, _drawerOpen, _compact, _fullReader, _icons;

    private static T Interactive<T>(T control) where T : FrameworkElement
    {
        WindowChrome.SetIsHitTestVisibleInChrome(control, true);
        return control;
    }

    private void BuildChrome()
    {
        _frame.Background = Brush(Ground);
        _title.Background = Brush(Ui.TitleBar);
        _title.BorderBrush = Brush(Line);
        _title.BorderThickness = new Thickness(0, 0, 0, 1);
        _title.Child = TitleBar();
        _sidebar.Background = Brush(Ui.Sidebar);
        _sidebar.BorderBrush = Brush("#DFEAE5");
        _sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        _drawerShade.Background = Brush("#271A5246");
        BuildProjects();
        _sectionTabs.BorderBrush = Brush(Line);
        _sectionTabs.BorderThickness = new Thickness(0, 0, 0, 1);
        KeyboardNavigation.SetTabNavigation(_moreLayer, KeyboardNavigationMode.Cycle);
        MaximizeFace();
        ArrangeChrome(true);
    }

    private Grid TitleBar()
    {
        var strip = Columns(0, 0, -1, 0, 0, 0, 0, 0, 0, 0, 0);
        var logo = new Image { Source = Icon, Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center };
        _brand = LineOf(logo, Spaced(Label(Program.Title, 13.5, Ink, true), 10));
        Put(strip, Spaced(_brand, 18, 0, 12));
        _back = Interactive(Glyph("back", "返回（Alt+←）", Back));
        AutomationProperties.SetAutomationId(_back, "desk.back");
        Put(strip, Spaced(_back, 0, 0, 4), 1);
        _currentName = Label("游戏项目", 13, Emerald, true);
        AutomationProperties.SetAutomationId(_currentName, "studio.current");
        var project = Columns(0, 0, -1);
        _foldGlyph = Put(project, new Border());
        _projectCue = Put(project, Spaced(Label("项目", 12, Secondary), 6), 1);
        Put(project, Spaced(_currentName, 9), 2);
        _fold = Interactive(Click(project, "切换项目", ToggleProjects));
        _fold.Padding = new Thickness(9, 7, 9, 7);
        _fold.VerticalAlignment = VerticalAlignment.Center;
        _fold.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetAutomationId(_fold, "desk.fold");
        Put(strip, _fold, 2);
        _sync = Label("读取中", 12, Muted);
        _syncDot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
            Background = Brush("#96AAA7"), VerticalAlignment = VerticalAlignment.Center };
        _syncButton = Interactive(Click(LineOf(_syncDot, Spaced(_sync, 7)), "立即核对本机资料",
            () => _session.Refresh(), "立即核对本机资料（F5）"));
        _syncButton.Padding = new Thickness(9, 7, 9, 7);
        _syncButton.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(_syncButton, "desk.sync");
        Put(strip, Spaced(_syncButton, 4, 0, 9), 3);

        _shortcut = new Border { Background = Brush("#F4F8F7"), BorderBrush = Brush(Line),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1),
            Child = Label("Ctrl K", 11.5, Muted), Margin = new Thickness(10, 0, 0, 0) };
        _search = Interactive(Click(LineOf(Ui.Icon("search", 16, Secondary),
            Spaced(Label("搜索", 13, Secondary), 7), _shortcut), "全局搜索", OpenSearch, "搜索本项目的任务、成员和记录（Ctrl+K）"));
        _search.Padding = new Thickness(9, 6, 9, 6);
        _search.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(_search, "desk.search");
        Put(strip, _search, 4);
        _help = Interactive(Click(LineOf(Ui.Icon("help", 16, Secondary), Spaced(Label("F1", 12, Secondary), 6)),
            "使用手册（F1）", () => Navigate("guide"), "使用手册（F1）"));
        _help.Padding = new Thickness(9, 7, 9, 7);
        _help.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(_help, "desk.guide");
        Put(strip, Spaced(_help, 4, 0, 4), 5);
        var settings = Interactive(Click(LineOf(Ui.Icon("settings", 16, Secondary), Spaced(Label("设置", 13, Ink), 7)),
            "设置", () => Ui.ShowSettings(this, RefreshAppearance), "设置阅读外观"));
        settings.Padding = new Thickness(9, 7, 9, 7);
        settings.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(settings, "desk.settings");
        Put(strip, settings, 6);
        Put(strip, Spaced(Rule(true), 9, 16, 9, 16), 7);

        Button Caption(string icon, string name, Action action)
        {
            var b = Interactive(Click(Ui.Icon(icon, 15, Secondary), name, action, name));
            b.Width = 43;
            return b;
        }
        Put(strip, Caption("minimize", "最小化", () => SystemCommands.MinimizeWindow(this)), 8);
        _wide = Caption("maximize", "最大化", () =>
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        });
        Put(strip, _wide, 9);
        var close = Caption("x", "关闭", Close);
        close.MouseEnter += (_, _) => close.Background = Brush("#FCEBE7");
        close.MouseLeave += (_, _) => close.Background = Brushes.Transparent;
        Put(strip, close, 10);
        return strip;
    }

    private void MaximizeFace()
    {
        bool max = WindowState == WindowState.Maximized;
        _wide.Content = Ui.Icon(max ? "restore" : "maximize", 15, Secondary);
        _wide.ToolTip = max ? "还原" : "最大化";
        AutomationProperties.SetName(_wide, _wide.ToolTip.ToString());
    }

    private void ToggleProjects()
    {
        CloseSearch();
        CloseMore();
        if (_compact) _drawerOpen = !_drawerOpen;
        else _pinnedOpen = !_pinnedOpen;
        ArrangeChrome(true);
        if (_drawerOpen || !_compact && _pinnedOpen)
        {
            DrawProjects(revealSelection: true);
            if (_projectSearchFrame.Visibility == Visibility.Visible) _projectSearch.Focus();
            else _projectRows.Children.OfType<Button>().FirstOrDefault(b => b.IsEnabled)?.Focus();
        }
    }

    private void FoldDrawer()
    {
        if (!_drawerOpen) return;
        _drawerOpen = false;
        ArrangeChrome(true);
    }

    private void ArrangeChrome(bool force = false)
    {
        if (_fold == null || WindowState == WindowState.Minimized) return;
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight > 0 ? ActualHeight : Height;
        _brand.Visibility = width < 960 ? Visibility.Collapsed : Visibility.Visible;
        _back.Margin = new Thickness(width < 960 ? 9 : 0, 0, 4, 0);
        _fold.Margin = new Thickness(width < 960 ? 8 : 0, 0, 0, 0);
        _shortcut.Visibility = width < 1130 ? Visibility.Collapsed : Visibility.Visible;
        _sync.Visibility = width < 1080 ? Visibility.Collapsed : Visibility.Visible;
        _fold.MaxWidth = Math.Clamp(width - 680, 295, 390);

        // A compact project drawer overlays the workspace. Never shrink the
        // task reader just to show the list of games on a small display.
        bool compact = width < 1060;
        if (!compact) _drawerOpen = false;
        double rail = 236 + (Ui.Size(13) - 15) * 7;
        double reserved = !compact && _pinnedOpen ? rail : 0;
        double available = width - reserved;
        bool full = height < 660 || available < 900;
        bool icons = available >= 940;
        if (!force && compact == _compact && full == _fullReader && icons == _icons)
            return;
        _compact = compact;
        _fullReader = full;
        _icons = icons;
        _body.ColumnDefinitions[0].Width = new GridLength(reserved);
        Grid.SetColumnSpan(_sidebar, compact ? 2 : 1);
        _sidebar.HorizontalAlignment = HorizontalAlignment.Left;
        _sidebar.Width = rail;
        _sidebar.Visibility = _drawerOpen || reserved > 0 ? Visibility.Visible : Visibility.Collapsed;
        _drawerShade.Visibility = _drawerOpen ? Visibility.Visible : Visibility.Collapsed;
        _workspace.IsEnabled = !_drawerOpen;
        KeyboardNavigation.SetTabNavigation(_sidebar, _drawerOpen ? KeyboardNavigationMode.Cycle : KeyboardNavigationMode.Continue);
        _readerLayer.Margin = new Thickness(full ? 0 : 10);
        UpdateNavigation();
    }

    private void UpdateBack()
    {
        RefreshProjectTitle();
        _back.Visibility = _readerRoute == null && _history.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
        _sectionTabs.Visibility = _views == null || _fullReader && _readerRoute?.StartsWith("task/", StringComparison.Ordinal) == true
            ? Visibility.Collapsed : Visibility.Visible;
        _search.IsEnabled = _views != null;
    }

    private void UpdateNavigation()
    {
        CloseMore();
        UpdateBack();
        var bar = Columns(0, -1, 0);
        var tabs = LineOf();
        foreach (var (route, name, icon) in DeskRoutes.Primary)
            tabs.Children.Add(TabButton(route, name, _icons ? icon : "", PageName == route));
        RefreshMemoryCount();
        Put(bar, tabs);
        var extra = DeskRoutes.Secondary.FirstOrDefault(t => t.Route == PageName);
        bool selected = extra.Name != null;
        var color = selected ? Emerald : Secondary;
        _moreButton = Click(LineOf(Label(selected ? "更多  ·  " + extra.Name : "更多", 13, color, selected),
            Spaced(Ui.Icon("down", 14, color), 6)), "更多项目资料", ToggleMore,
            "打开版本、动态、游戏改动、归档与维护资料");
        _moreButton.Padding = new Thickness(10, 8, 10, 8);
        _moreButton.VerticalAlignment = VerticalAlignment.Center;
        if (selected) _moreButton.Background = Brush(Selected);
        AutomationProperties.SetAutomationId(_moreButton, "desk.more");
        Put(bar, _moreButton, 2);
        _sectionTabs.Child = Spaced(bar, _icons ? 21 : 12, 0, _icons ? 22 : 14);
    }

    private Border TabButton(string route, string name, string icon, bool selected)
    {
        string color = selected ? Emerald : Secondary;
        var line = LineOf();
        if (icon != "") line.Children.Add(Spaced(Ui.Icon(icon, 16, color), right: 8));
        line.Children.Add(Label(name, 14, color, selected));
        var tab = Click(line, name, () => Navigate(route));
        if (route == "memory")
        {
            _memoryTab = tab;
            _memoryCount = Label("", 11.5, selected ? Emerald : Muted, true);
            AutomationProperties.SetAutomationId(_memoryCount, "memory-active-count");
            line.Children.Add(Spaced(new Border
            {
                Child = _memoryCount, Padding = new Thickness(6, 1, 6, 1),
                CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
                Background = Brush(selected ? Selected : "#F1F5F4")
            }, 7));
        }
        tab.Padding = new Thickness(_icons ? 13 : 10, 8, _icons ? 13 : 10, 8);
        tab.MinHeight = _compact ? 42 : 47;
        AutomationProperties.SetAutomationId(tab, "tab-" + route);
        AutomationProperties.SetItemStatus(tab, selected ? "已选" : "");
        var marker = new Border { Child = tab, BorderThickness = new Thickness(0, 0, 0, 2),
            BorderBrush = selected ? Brush(Emerald) : Brushes.Transparent };
        return Spaced(marker, 0, 0, _icons ? 7 : 4);
    }

    private void RefreshMemoryCount()
    {
        // The count always describes the active game, independently of list filters
        // and the reader. Refresh in place so a revision does not steal tab focus.
        int active = _views?.Project.Records.Count(row => MemoryStatus.For(row) == MemoryStatus.Active) ?? 0;
        _memoryCount.Text = active.ToString();
        string hint = $"{active} 条生效中，查看项目和岗位记忆、修订历史与交接摘要";
        _memoryTab.ToolTip = hint;
        AutomationProperties.SetHelpText(_memoryTab, hint);
    }

    private void ToggleMore()
    {
        if (_moreLayer.Visibility == Visibility.Visible) { CloseMore(); return; }
        var list = new StackPanel();
        foreach (var (route, name, icon) in DeskRoutes.Secondary)
        {
            if (route == "maintenance-tasks") list.Children.Add(Spaced(Rule(), 5, 6, 5, 6));
            var item = ToolLink(route, name, icon);
            item.Padding = new Thickness(12, 9, 12, 9);
            if (route == PageName) item.Background = Brush(Selected);
            list.Children.Add(item);
        }
        var menu = Ui.Panel(Scroll(list, "studio.more-items"), 6);
        menu.HorizontalAlignment = HorizontalAlignment.Right;
        menu.VerticalAlignment = VerticalAlignment.Top;
        menu.Width = 215;
        menu.BorderBrush = Brush("FieldBorder");
        _moreLayer.Child = Spaced(menu, 0, 3, 15, 12);
        _moreLayer.Visibility = Visibility.Visible;
        _page.IsEnabled = _readerLayer.IsEnabled = false;
        list.Children.OfType<Button>().First().Focus();
    }

    private void CloseMore()
    {
        if (_moreLayer.Visibility == Visibility.Collapsed) return;
        if (_moreLayer.IsKeyboardFocusWithin) _moreButton.Focus();
        _moreLayer.Visibility = Visibility.Collapsed;
        _moreLayer.Child = null;
        _page.IsEnabled = _readerLayer.IsEnabled = true;
    }

    private Button ToolLink(string route, string name, string icon)
    {
        var link = Click(LineOf(Ui.Icon(icon, 15, Secondary), Spaced(Label(name, 13, Secondary), 7)),
            name, () => Navigate(route));
        link.Padding = new Thickness(8, 7, 8, 7);
        link.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(link, "desk." + route);
        return link;
    }
}
