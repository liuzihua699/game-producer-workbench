using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class OverviewMap : Grid
{
    private readonly OverviewData _data;
    private readonly Dictionary<string, string> _memory;
    private readonly Action<OverviewScope> _choose;
    private readonly Grid _window = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Canvas _scene = new() { HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top, UseLayoutRounding = false };
    private readonly ProjectGraphWires _wires = new();
    private readonly Canvas _rounds = new();
    private readonly Dictionary<int, Button> _visible = new();
    private readonly Button _hub;
    private static readonly string[] BranchKeys = ["tasks", "discussions", "art", "results", "team"];
    private readonly Button[] _branches;
    private string _branch = "";
    private readonly Border _marker;
    private readonly Button _earlier, _later;
    private readonly TextBlock _page = Label("", 12.5, Secondary);
    private readonly Border _pager;
    private OverviewScope _selected;
    private int _resultCount, _artCount;
    private int _start, _capacity;
    private int Target => Math.Max(0, Array.IndexOf(_data.Rounds, _selected == _data.All
        ? _data.Current ?? _data.Rounds.LastOrDefault() : _selected));

    internal OverviewMap(OverviewData data, OverviewScope selected, Action<OverviewScope> choose,
        Action<string> open, Dictionary<string, string> memory)
    {
        _data = data;
        _memory = memory;
        _selected = selected;
        _resultCount = Results(selected).Length;
        _artCount = StudioProof.Unique(StudioProof.Gallery(selected)).Length;
        _choose = choose;
        Background = Brush("#F7FAF9");
        AutomationProperties.SetAutomationId(this, "overview.map");
        AutomationProperties.SetName(this, "项目看板");
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var dots = new Border { Background = Dots(), IsHitTestVisible = false };
        SetRowSpan(dots, 2);
        Put(this, dots);
        Put(this, _window);
        _window.Children.Add(_scene);
        _scene.Children.Add(_rounds);
        _marker = new Border
        {
            Child = Label("当前", 11.5, "OnPrimary", true), Background = Brush("Primary"),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 2, 9, 2),
            IsHitTestVisible = false
        };
        _scene.Children.Add(_marker);

        _hub = Node("iteration", () => open("iteration"));
        _scene.Children.Add(_hub);
        _branches = BranchKeys.Select(key => Node(key, () => open(key))).ToArray();
        foreach (var node in _branches) _scene.Children.Add(node);
        _scene.Children.Add(_wires);
        _earlier = Glyph("back", "查看更早的轮次", () => Move(-1), 32);
        _later = Glyph("arrow", "查看后面的轮次", () => Move(1), 32);
        AutomationProperties.SetAutomationId(_earlier, "overview.earlier");
        AutomationProperties.SetAutomationId(_later, "overview.later");
        _pager = Ui.Panel(LineOf(_earlier, Spaced(_page, 6, 0, 6), _later), 2);
        _pager.Visibility = Visibility.Collapsed;
        Put(this, Controls(), row: 1);
        AttachGestures();
        _window.SizeChanged += (_, e) => ArrangeMap(e.NewSize);
    }

    private Button Node(string key, Action action)
    {
        var button = Click(new Grid(), "", action);
        AutomationProperties.SetAutomationId(button, "overview." + key);
        button.GotKeyboardFocus += (_, _) => Reveal(button);
        return button;
    }

    internal event Action? BlankClicked;

    internal void FocusBranch(string key) => _branches[Array.IndexOf(BranchKeys, key)].Focus();

    internal void ShowBranch(string key)
    {
        if (_branch == key) return;
        _branch = key;
        if (!double.IsNaN(_branches[0].Width)) DrawBranches();
    }

    private static DrawingBrush Dots()
    {
        var tile = new Rect(0, 0, 21, 21);
        return new DrawingBrush(new GeometryDrawing(Brush(Muted), null,
            new EllipseGeometry(new Point(10, 10), .92, .92)))
        {
            TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute,
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = tile, Viewport = tile, Opacity = .22
        };
    }

    private static void Place(FrameworkElement card, double cx, double top, double w, double h)
    {
        card.Width = w;
        card.Height = h;
        Canvas.SetLeft(card, cx - w / 2);
        Canvas.SetTop(card, top);
    }

    private void ArrangeMap(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0) return;
        double w = _scene.Width = Math.Max(514, size.Width);
        double h = _scene.Height = Math.Max(345, size.Height);
        _fit = Math.Min(size.Width / w, size.Height / h);
        double available = Math.Min(1650, w - Math.Clamp(w * .065, 42, 126));
        double gap = Math.Clamp(w * .044, 34, 78);
        double minWidth = 13 + Ui.Size(13) * 8.7;
        int capacity = Math.Clamp((int)((available + gap) / (minWidth + gap)), 1, 8);
        int focused = _visible.FirstOrDefault(p => p.Value.IsKeyboardFocused).Key;
        bool keepFocus = _rounds.IsKeyboardFocusWithin && _visible.ContainsKey(focused);
        _capacity = Math.Min(_data.Rounds.Length, capacity);
        int target = keepFocus && _selected == _data.All ? focused : Target;
        // 手动翻页后，按页首轮次定位，避免记录变化造成偏移。
        // 视口变窄时，仍要让选中的轮次保持可见。
        int saved = _memory.TryGetValue("overview.first", out var first)
            ? Array.FindIndex(_data.Rounds, r => r.Id == first) : -1;
        _start = Math.Min(saved, _data.Rounds.Length - _capacity);
        if (_start < 0 || (keepFocus || _selected != _data.All) && (target < _start || target >= _start + _capacity))
            _start = CenterPage(target);
        Draw();
        Fit();
        if (keepFocus && !_rounds.IsKeyboardFocusWithin)
            (_visible.GetValueOrDefault(focused) ?? _visible.GetValueOrDefault(target))?.Focus();
    }

    private int CenterPage(int target) => Math.Clamp(target - _capacity / 2, 0, _data.Rounds.Length - _capacity);

    private void Draw()
    {
        double w = _scene.Width, h = _scene.Height;
        bool compact = h < 495;
        double available = Math.Min(1650, w - Math.Clamp(w * .065, 42, 126));
        double gap = Math.Clamp(w * .044, 34, 78);
        double width = Math.Min(248, (available + gap) / Math.Max(1, _capacity) - gap);
        double branchGap = Math.Clamp(w * .025, 10, 50);
        double branchWidth = Math.Min(260, (available + branchGap) / _branches.Length - branchGap);
        double roundHeight = _capacity == 0 ? 0 : compact ? 74 : Math.Clamp(h * .15, 90, 111);
        double hubHeight = compact ? 84 : Math.Clamp(h * .185, 106, 134);
        double branchHeight = compact ? 66 : Math.Clamp(h * .14, 82, 108);
        double free = h - roundHeight - hubHeight - branchHeight;
        double space = Math.Clamp((free - 32) / (_capacity == 0 ? 2.1 : 2.9), 36, 185);
        double top = (free - space * (_capacity == 0 ? 1 : 2)) / 2 + (_capacity == 0 ? 0 : compact ? 16 : 12);
        double middle = top + roundHeight + (_capacity == 0 ? 0 : space);
        double bottom = middle + hubHeight + space;
        double mid = w / 2;

        _wires.Children.Clear();
        // 相邻卡片发生变化时，保持焦点和点击区域稳定。
        foreach (int i in _visible.Keys.Where(i => i < _start || i >= _start + _capacity).ToArray())
        {
            _rounds.Children.Remove(_visible[i]);
            _visible.Remove(i);
        }
        _marker.Visibility = Visibility.Collapsed;
        var origins = new List<double>();
        for (int slot = 0; slot < _capacity; slot++)
        {
            int index = _start + slot;
            var round = _data.Rounds[index];
            bool current = round == _data.Current, selected = round == _selected;
            if (!_visible.TryGetValue(index, out var button))
            {
                button = Node("node." + round.Id, () => _choose(round));
                button.PreviewKeyDown += (_, e) => RoundKey(index, e);
                _rounds.Children.Insert(slot, button);
                _visible.Add(index, button);
            }
            ProjectGraphCards.Round(button, round, current, selected, compact || width < 183);
            double x = mid + (slot - (_capacity - 1) / 2d) * (width + gap);
            Place(button, x, top, width, roundHeight);
            if (slot > 0)
                _wires.Arrow(x - width / 2 - gap, x - width / 2, top + roundHeight / 2);
            if (selected || _selected == _data.All) origins.Add(x);
            if (current)
            {
                _marker.Visibility = Visibility.Visible;
                _marker.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(_marker, x - _marker.DesiredSize.Width / 2);
                Canvas.SetTop(_marker, top - _marker.DesiredSize.Height - 9);
            }
        }
        _wires.Fork(new Point(mid, middle), origins, top + roundHeight);
        Place(_hub, mid, middle, Math.Clamp(w * .36, compact ? 380 : 420, 490), hubHeight);
        ProjectGraphCards.Hub(_hub, _selected, _capacity > 0, compact);
        var ends = new List<double>();
        for (int i = 0; i < _branches.Length; i++)
        {
            double x = mid + (i - (_branches.Length - 1) / 2d) * (branchWidth + branchGap);
            Place(_branches[i], x, bottom, branchWidth, branchHeight);
            ends.Add(x);
        }
        _wires.Fork(new Point(mid, middle + hubHeight), ends, bottom);
        DrawBranches();
        _pager.Visibility = _capacity < _data.Rounds.Length ? Visibility.Visible : Visibility.Collapsed;
        _earlier.IsEnabled = _start > 0;
        _later.IsEnabled = _start + _capacity < _data.Rounds.Length;
        _page.Text = $"{_start + 1}–{_start + _capacity} / {_data.Rounds.Length}";
    }

    private void DrawBranches()
    {
        bool small = _scene.Height < 495 || _branches[0].Width < 205;
        int talks = _selected.Records.Count(r => ShellIndex.Field(r, "kind") is "discussion" or "decision");
        ProjectGraphCards.Branch(_branches[0], _selected, "任务", "tasks", "blue", _selected.Jobs.Length, "项", small, _branch == "tasks");
        ProjectGraphCards.Branch(_branches[1], _selected, "讨论", "discussion", "violet", talks, "条（含决定）", small, _branch == "discussions");
        ProjectGraphCards.Branch(_branches[2], _selected, "美术", "image", "green", _artCount, "份原画、过程稿与模型", small, false);
        ProjectGraphCards.Branch(_branches[3], _selected, "成果", "check", "green", _resultCount, "组", small, _branch == "results");
        ProjectGraphCards.Branch(_branches[4], _selected, "团队", "team", "orange", _data.Members(_selected).Length, "个岗位", small, _branch == "team");
    }

    internal void Select(OverviewScope scope)
    {
        if (scope != _selected)
        {
            _resultCount = Results(scope).Length;
            _artCount = StudioProof.Unique(StudioProof.Gallery(scope)).Length;
        }
        _selected = scope;
        if (_window.ActualWidth <= 0 || _window.ActualHeight <= 0) return;
        if (Target < _start || Target >= _start + _capacity || scope == _data.All)
            _start = CenterPage(Target);
        if (scope == _data.All) _memory.Remove("overview.first");
        else if (_capacity > 0) _memory["overview.first"] = _data.Rounds[_start].Id;
        Draw();
        Fit();
    }

    private void Move(int direction)
    {
        if (_capacity == 0) return;
        int index = direction < 0 ? _start - 1 : _start + _capacity;
        if (index < 0 || index >= _data.Rounds.Length) return;
        _start = Math.Clamp(_start + direction * (_capacity - 1), 0, _data.Rounds.Length - _capacity);
        if (_selected != _data.All) _choose(_data.Rounds[index]);
        else
        {
            _memory["overview.first"] = _data.Rounds[_start].Id;
            Draw();
            Fit();
        }
        _visible[index].Focus();
    }

    private void RoundKey(int index, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        int next = e.Key switch
        {
            Key.Left => index - 1, Key.Right => index + 1, Key.Home => 0,
            Key.End => _data.Rounds.Length - 1, _ => -1
        };
        if (next < 0 || next >= _data.Rounds.Length) return;
        e.Handled = true;
        _choose(_data.Rounds[next]);
        _visible[next].Focus();
    }
}
