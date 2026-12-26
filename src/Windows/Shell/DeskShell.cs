using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using static GameProducerWorkbench.Ui;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.ShellIndex;

namespace GameProducerWorkbench;

public sealed partial class DeskShell : Window
{
    private DeskSession _session;
    private DeskViews? _views;
    private ShellIndex? _index => _views?.All;
    private string? _revision;
    private readonly Grid _frame = RowsOf(52, 0, -1);
    private readonly Grid _body = Columns(260, -1);
    private readonly Grid _workspace = RowsOf(0, -1);
    private readonly Border _title = new();
    private readonly CaptionArea _sidebar = new(), _sectionTabs = new();
    private readonly Border _banner = new() { Visibility = Visibility.Collapsed };
    private readonly Border _page = new() { Focusable = true };
    private readonly Border _toast = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _toastTime = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _expiry = new();
    private readonly DeskHistory _history = new();
    private Dictionary<string, string> _memory = new();
    private readonly Dictionary<string, ShellPosition> _positions = new();
    private string _route => _history.Current;
    private bool _started;
    private DateTime _labelDate = DateTime.Today;
    private ShellFinder? _finder;
    private IInputElement? _beforeSearch;
    private ShellPosition? _underSearch;

    public DeskShell(DeskSession session)
    {
        _session = session;
        Ui.Configure(this);
        Title = Program.Title;
        Icon = Mark();
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var screen = SystemParameters.WorkArea;
        MinWidth = Math.Min(820, screen.Width);
        MinHeight = Math.Min(540, screen.Height);
        Width = Math.Min(1440, Math.Max(MinWidth, screen.Width - 72));
        Height = Math.Min(920, Math.Max(MinHeight, screen.Height - 64));
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 45, ResizeBorderThickness = new Thickness(5), GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
        });

        Content = _frame;
        Put(_frame, _title);
        Put(_frame, _banner, row: 1);
        Put(_frame, _body, row: 2);
        Put(_body, _workspace, 1);
        Put(_workspace, _sectionTabs);
        Put(_workspace, _page, row: 1);
        Put(_workspace, _readerLayer, row: 1);
        Put(_workspace, _moreLayer, row: 1);
        Put(_body, _drawerShade, 1);
        Put(_body, _sidebar);
        _drawerShade.MouseLeftButtonDown += (_, e) => { FoldDrawer(); e.Handled = true; };
        _moreLayer.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == _moreLayer) { CloseMore(); e.Handled = true; }
        };
        BuildChrome();
        Put(_frame, _toast, row: 2);
        _toastTime.Tick += (_, _) => { _toastTime.Stop(); _toast.Visibility = Visibility.Collapsed; };
        _expiry.Tick += (_, _) =>
        {
            _expiry.Stop();
            if (_labelDate != DateTime.Today || PageName is "home" or "map" or "tasks" or "team" or "maintenance-tasks"
                || _readerRoute != null) RefreshContent();
            ScheduleExpiry();
        };
        _page.Child = Empty("正在读取项目资料", "核对任务、工作回报与项目记录…", "refresh");
        AttachSession();
        Loaded += (_, _) =>
        {
            if (_started) return;
            _started = true;
            ArrangeChrome();
            if (_session.StartRoute == "guide") OpenReader("guide");
            _session.Start();
        };
        Closed += (_, _) =>
        {
            DetachSession();
            _expiry.Stop();
            _toastTime.Stop();
        };
        SizeChanged += (_, _) => ArrangeChrome();
        StateChanged += (_, _) =>
        {
            // 窗口最大化时，WindowChrome 会延伸到不可见的缩放边框内。
            _frame.Margin = WindowState == WindowState.Maximized
                ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left +
                    SystemParameters.WindowNonClientFrameThickness.Left) : new Thickness(0);
            MaximizeFace();
        };
        PreviewKeyDown += Shortcuts;
        // 证据预览和已展开的下拉框优先处理 Esc 键。
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || _finder != null || _projectSearch.IsKeyboardFocusWithin) return;
            // 即使焦点已移到窗口标题栏或边框，弹出层仍属于当前页面。
            // 先让弹出层处理一次 Esc 键，再考虑按历史记录返回。
            if ((_readerRoute != null ? _reader.Child : _page.Child) is FrameworkElement view &&
                view.Resources["desk.try-escape"] is Func<bool> dismiss && dismiss())
            {
                e.Handled = true;
                return;
            }
            if (_readerRoute == null && !_history.CanGoBack) return;
            Back();
            e.Handled = true;
        };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.XButton1) return;
            e.Handled = true;
            if (_finder != null) CloseSearch();
            else Back();
        };
    }

    private string PageName => DeskRoutes.Split(_route).Page;

    // 只有直接按下这些背景区域时，才能启动系统原生的窗口拖动。
    private sealed class CaptionArea : Border
    {
        internal CaptionArea() => Background = Brushes.Transparent;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // HwndSource 先调用最后注册的钩子，因此该钩子会在 WindowChrome 之前执行。
        if (PresentationSource.FromVisual(this) is HwndSource source) source.AddHook(CaptionHitTest);
    }

    private IntPtr CaptionHitTest(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084, HTCAPTION = 2, HTRIGHT = 11, HTTOP = 12, HTTOPRIGHT = 14;
        if (message != WM_NCHITTEST || !IsVisible || !IsEnabled || Mouse.Captured != null)
            return IntPtr.Zero;

        // 屏幕坐标使用带符号的像素值，主屏左侧或上方的显示器可能出现负坐标。
        long xy = lParam.ToInt64();
        var point = PointFromScreen(new Point((short)xy, (short)(xy >> 16)));
        var edge = WindowChrome.GetWindowChrome(this).ResizeBorderThickness;
        if (point.X < edge.Left || point.Y >= ActualHeight - edge.Bottom) return IntPtr.Zero;
        bool top = point.Y < edge.Top, right = point.X >= ActualWidth - edge.Right;
        var hit = InputHitTest(point);
        if (top || right)
        {
            // 标题栏按钮和缩放边框重叠时，WindowChrome 优先响应可交互的按钮。
            if (WindowState != WindowState.Normal || ResizeMode is not (ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
                || hit == null || !WindowChrome.GetIsHitTestVisibleInChrome(hit)) return IntPtr.Zero;
            handled = true;
            return new IntPtr(top ? right ? HTTOPRIGHT : HTTOP : HTRIGHT);
        }
        if (_finder != null || hit is not CaptionArea) return IntPtr.Zero;

        handled = true;
        return new IntPtr(HTCAPTION);
    }

    private void Reload()
    {
        if (_session.State.Count > 0 && _catalog != _session.Studio)
        {
            _catalog = _session.Studio;
            RefreshProjects();
        }
        if (!_session.Studio.CanRead)
        {
            if (_views != null) ClearScope();
            UpdateNavigation();
            ShowProjectNotice();
            if (_readerRoute == "guide") RenderReader(ShellPosition.Read(_reader));
        }
        else if (_session.State.Count > 0)
        {
            var revision = Field(_session.State, "revision");
            if (_index == null || revision == "" || revision != _revision)
            {
                bool initial = _views == null;
                _views = new DeskViews(_session.State);
                _revision = revision;
                if (initial)
                {
                    // 首次成功读取项目后，保持本地打开的指南可见。
                    bool guideOpen = _readerRoute == "guide";
                    if (guideOpen) HideReader();
                    var start = string.IsNullOrWhiteSpace(_session.StartRoute) ? "home" : _session.StartRoute;
                    bool detail = DeskRoutes.InReader(start);
                    _history.Start(detail ? _views.ParentOf(start) : start);
                    UpdateNavigation();
                    RenderPage(null);
                    if (guideOpen) OpenReader("guide");
                    else if (detail && start != "guide") OpenReader(start);
                }
                else
                {
                    RefreshContent();
                }
                ScheduleExpiry();
                _finder?.Refresh(_views.All);
            }
        }
        Checked();
        Banner();
    }

    private void ScheduleExpiry()
    {
        _expiry.Stop();
        if (_index == null) return;
        var now = DateTimeOffset.Now;
        _labelDate = now.Date;
        var midnight = new DateTimeOffset(_labelDate.AddDays(1));
        var next = _index.Jobs.Where(t => t.IsLive).SelectMany(t => t.Latest)
            .Select(ReportExpiry).OfType<DateTimeOffset>()
            .Where(at => at >= now).Append(midnight).Min();
        _expiry.Interval = TimeSpan.FromMilliseconds(Math.Clamp((next - now).TotalMilliseconds + 40, 80, int.MaxValue));
        _expiry.Start();
    }

    private void Checked()
    {
        var ok = _session.Error == "";
        string time = _session.LastSync?.ToLocalTime().ToString("HH:mm:ss") ?? "";
        _sync.Text = ok ? time == "" ? "读取中" : "已核对 " + time : "读取中断";
        _sync.Foreground = Brush(ok ? Muted : "#A9580C");
        _syncDot.Background = Brush(!ok ? "#CA7629" : time == "" ? "#96AAA7" : "#2EA985");
        _syncButton.ToolTip = (ok ? "核对本机资料" : _session.Error) +
            (_session.LastSync is { } at ? "\n最后核对 " + Full(at.ToLocalTime()) : "") +
            "\n此时间仅表示资料读取时间。点击立即核对（F5）。";
    }

    private void Banner()
    {
        bool offline = _session.Error != "";
        string message = offline ? _session.Error : _index?.Warning ?? "";
        if (message == "" || _index == null)
        {
            _banner.Visibility = Visibility.Collapsed;
            return;
        }
        var row = Columns(26, -1, 0);
        Put(row, Ui.Icon("alert", 16, "#A9580C"));
        var text = offline ? "资料读取中断，保留上次内容" +
            (_session.LastSync is { } at ? "（" + Full(at.ToLocalTime()) + "）" : "") + " · " : "资料提醒 · ";
        Put(row, Label(text + message.Replace('\n', ' '), 12, "#814911"), 1).ToolTip = message;
        Put(row, Click(Label("重新核对", 12, "#814911", true), "重新核对", _session.Refresh), 2).Padding = new Thickness(10, 6, 10, 6);
        _banner.Child = row;
        _banner.Background = Brush("#FFF5E4");
        _banner.Padding = new Thickness(14, 3, 10, 3);
        _banner.Visibility = Visibility.Visible;
    }

    private void Navigate(string route)
    {
        FoldDrawer();
        CloseMore();
        if (string.IsNullOrWhiteSpace(route) || (_views == null && route != "guide")) return;
        if (_finder != null) CloseSearch();
        if (DeskRoutes.InReader(route)) { OpenReader(route); return; }
        if (_route == route)
        {
            if (_readerRoute != null) CloseReader();
            return;
        }

        SaveList();
        _history.Go(route);
        // 即使之前搜索过，点击状态链接也应显示该状态下的完整列表。
        if (route.StartsWith("tasks/", StringComparison.Ordinal) && route != "tasks/waiting")
        {
            foreach (var key in _memory.Keys.Where(k => k.StartsWith("shell.tasks.", StringComparison.Ordinal)).ToArray())
                _memory.Remove(key);
            _positions.Remove(route);
        }
        UpdateNavigation();
        RenderPage(_positions.GetValueOrDefault(route));
    }

    private void SaveList()
    {
        _positions[_route] = _underReader ?? ShellPosition.Read(_page);
        if (_readerRoute != null) HideReader();
    }

    private void Back()
    {
        if (_finder != null) { CloseSearch(); return; }
        if (_drawerOpen) { FoldDrawer(); return; }
        if (_moreLayer.IsVisible) { CloseMore(); return; }
        if (_readerRoute != null) { CloseReader(); return; }
        if (!_history.CanGoBack) return;
        SaveList();
        _history.Back();
        UpdateNavigation();
        RenderPage(_positions.GetValueOrDefault(_route));
    }

    private DeskContext Context(string route, ShellIndex? index)
    {
        var memory = _memory;
        var session = _session;
        // 已脱离窗口的视图仍可能收到异步完成回调或 Unloaded 事件。
        // 这些视图只使用自己的旧字典，不能影响当前窗口。
        bool Current() => ReferenceEquals(memory, _memory) && ReferenceEquals(session, _session);
        void Follow(string target)
        {
            if (!Current()) return;
            // 总览中的链接自带筛选范围。目标列表从首个匹配项开始显示，
            // 保留原来的总览图和浏览位置。
            if (target == "tasks/waiting" || (route is "home" or "map" &&
                target is "tasks" or "discussions" or "results" or "activity" or "iterations" or "team"))
                _positions.Remove(target);
            if (route is "home" or "tasks/waiting" && DeskRoutes.InReader(target))
                _positions.Remove(target);
            Navigate(target);
        }
        return new(session, route, Follow, () => { if (Current()) Back(); },
            value => { if (Current()) Copy(value); }, message => { if (Current()) Notify(message); },
            memory, index?.Data ?? new System.Text.Json.Nodes.JsonObject());
    }

    private void RenderPage(ShellPosition? position)
    {
        if (_views == null) return;
        var scope = DeskRoutes.InMaintenance(_route) ? _views.Maintenance :
            PageName == "archive" ? _views.All : _views.Project;
        var context = Context(_route, scope);
        _page.Child = PageName switch
        {
            "home" => new ProjectHome(scope, context),
            "map" => new ShellOverview(scope, context, _views.Maintenance.Jobs.Where(j => j.IsLive).ToArray()),
            "results" => new StudioResults(scope, context),
            "tasks" or "activity" or "maintenance-tasks" or "maintenance-activity" =>
                new ShellList(scope, context, _page.ActualWidth),
            "team" or "memory" => PeoplePage.Build(context),
            "iterations" or "discussions" or "changes" or "archive" => LibraryPage.Build(context),
            _ => Empty("找不到该页面", "请从顶部导航选择项目资料。", "help")
        };
        RestoreLater(_page, position);
    }

    private void RestoreLater(Border host, ShellPosition? position)
    {
        if (position == null) return;
        var shown = host.Child;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (host.Child == shown) position.Restore(host, _finder == null && host.IsVisible && IsActive);
        }));
    }

    private void RefreshContent()
    {
        if (_readerRoute == null) RenderPage(ShellPosition.Read(_page));
        else
        {
            // 被遮挡的列表不响应操作，等阅读器关闭时再刷新一次。
            _listChanged = true;
            RenderReader(ShellPosition.Read(_reader));
        }
    }

    private void RefreshAppearance()
    {
        BuildChrome();
        if (_views != null) RefreshContent();
        else if (_session.Error != "" || _session.State.Count > 0) Reload();
        else
        {
            _page.Child = Empty("正在读取项目资料", "核对任务、工作回报与项目记录…", "refresh");
            if (_readerRoute == "guide") RenderReader(ShellPosition.Read(_reader));
        }
        Checked();
        Banner();
        if (_finder == null) return;
        var state = _finder.Snapshot();
        _frame.Children.Remove(_finder);
        _finder = null;
        ShowFinder(state);
    }

    private void Copy(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) { Notify("没有可复制的内容"); return; }
        try { Clipboard.SetText(value); Notify("已复制到剪贴板"); }
        catch (System.Runtime.InteropServices.ExternalException) { Notify("暂时无法访问剪贴板，请稍后重试"); }
    }

    private void Notify(string message)
    {
        _toast.Child = Prose(message, 13, "#135848", 4);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(20, 20, 20, 26);
        _toast.Background = Brush("#EEFBF6");
        _toast.BorderBrush = Brush("#A3D9C7");
        _toast.BorderThickness = new Thickness(1);
        _toast.Padding = new Thickness(18, 9, 18, 9);
        _toast.CornerRadius = new CornerRadius(9);
        _toast.MaxWidth = 520;
        _toast.IsHitTestVisible = false;
        _toast.Visibility = Visibility.Visible;
        _toastTime.Stop();
        _toastTime.Start();
    }

    private void Shortcuts(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape && _drawerOpen) { FoldDrawer(); e.Handled = true; }
        else if (key == Key.Escape && _moreLayer.IsVisible) { CloseMore(); e.Handled = true; }
        else if (key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenSearch();
            e.Handled = true;
        }
        else if (key == Key.F5) { _session.Refresh(); e.Handled = true; }
        else if (_readerRoute == null && _finder == null && Keyboard.Modifiers == ModifierKeys.Control &&
            key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus or Key.D0 or Key.NumPad0)
        {
            var delta = key switch { Key.Add or Key.OemPlus => 1, Key.Subtract or Key.OemMinus => -1, _ => 0 };
            Notify(Ui.AdjustText(this, delta, RefreshAppearance));
            e.Handled = true;
        }
        else if (_finder == null && _views != null && Keyboard.Modifiers == ModifierKeys.Control
            && key >= Key.D1 && key - Key.D1 < DeskRoutes.Primary.Length)
        {
            Navigate(DeskRoutes.Primary[key - Key.D1].Route);
            e.Handled = true;
        }
        else if (_finder != null && key == Key.Escape) { CloseSearch(); e.Handled = true; }
        else if (key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt || key == Key.BrowserBack)
        {
            if (_finder != null) CloseSearch(); else Back();
            e.Handled = true;
        }
        else if (_finder == null && key == Key.F1) { Navigate("guide"); e.Handled = true; }
    }

    private void OpenSearch()
    {
        if (_index == null) return;
        FoldDrawer();
        CloseMore();
        if (_finder == null)
        {
            _beforeSearch = Keyboard.FocusedElement;
            _underSearch = ShellPosition.Read(_readerRoute == null ? _page : _reader);
            ShowFinder();
        }
        else _finder.ActivateQuery();
    }

    private void ShowFinder(ShellFinder.SearchState? state = null)
    {
        if (_index == null) return;
        var memory = _memory;
        _finder = new ShellFinder(_index, route => { if (memory == _memory) Navigate(route); },
            () => { if (memory == _memory) CloseSearch(); }, state);
        _body.IsEnabled = false;
        _banner.IsEnabled = false;
        Put(_frame, _finder, row: 1);
        Grid.SetRowSpan(_finder, 2);
        _finder.ActivateQuery();
    }

    private void CloseSearch()
    {
        if (_finder == null) return;
        _frame.Children.Remove(_finder);
        _finder = null;
        _body.IsEnabled = true;
        _banner.IsEnabled = true;
        if (_beforeSearch is UIElement { IsVisible: true } element) element.Focus();
        else _underSearch?.Restore(_readerRoute == null ? _page : _reader, IsActive);
        _beforeSearch = null;
        _underSearch = null;
    }
}

/// <summary>只保存临时视图状态，历史栈中不得保留已卸载的视图。</summary>
internal sealed class ShellPosition
{
    private readonly Dictionary<string, (double X, double Y)> _scroll = new();
    private (string Key, int Start, int Length)? _focus;

    private static IEnumerable<FrameworkElement> Controls(DependencyObject element)
    {
        if (element is TextBox or ComboBox or PasswordBox)
        {
            yield return (FrameworkElement)element;
            yield break;
        }
        if (element is FrameworkElement item && (item.Focusable || item is ScrollViewer))
            yield return item;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            foreach (var nested in Controls(VisualTreeHelper.GetChild(element, i)))
                yield return nested;
    }

    private static IEnumerable<(string Key, FrameworkElement Element)> Elements(FrameworkElement root)
    {
        var counters = new Dictionary<string, int>();
        foreach (var item in Controls(root))
        {
            var id = AutomationProperties.GetAutomationId(item);
            if (id == "") id = item.Name;
            if (id == "") id = AutomationProperties.GetName(item);
            var key = item.GetType().Name + "/" + id;
            int next = counters.GetValueOrDefault(key);
            counters[key] = next + 1;
            yield return (key + "/" + next, item);
        }
    }

    internal static ShellPosition Read(FrameworkElement root)
    {
        var state = new ShellPosition();
        foreach (var (key, item) in Elements(root))
        {
            if (item is ScrollViewer scroll)
                state._scroll[key] = (scroll.HorizontalOffset, scroll.VerticalOffset);
            if (item.IsKeyboardFocused)
                state._focus = item is TextBox text ? (key, text.SelectionStart, text.SelectionLength) : (key, 0, 0);
        }
        return state;
    }

    internal void Restore(FrameworkElement root, bool restoreFocus)
    {
        foreach (var (key, item) in Elements(root))
        {
            if (item is ScrollViewer scroll && _scroll.TryGetValue(key, out var point))
            {
                scroll.ScrollToHorizontalOffset(point.X);
                scroll.ScrollToVerticalOffset(point.Y);
            }
            if (!restoreFocus || _focus?.Key != key || !item.IsVisible) continue;
            item.Focus();
            if (item is TextBox text)
                text.Select(Math.Min(text.Text.Length, _focus.Value.Start), _focus.Value.Length);
        }
    }
}
