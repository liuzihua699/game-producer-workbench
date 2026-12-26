using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class ShellList : Grid
{
    private readonly ShellIndex _data;
    private readonly DeskContext _context;
    private readonly StackPanel _table = new();
    private readonly Grid _layout = RowsOf(0, 0, 0, 1, -1);
    private readonly Border _options = new();
    private readonly Grid _filters = Columns(0, 0, 0, -1, 0);
    private readonly TextBlock _count = Label("", 12, Muted);
    private readonly Button _clear;
    private readonly TextBox _query;
    private readonly ComboBox _category;
    private readonly ComboBox? _round, _owner;
    private readonly Button? _more;
    private readonly Button? _artOnly;
    private readonly Dictionary<string, HashSet<string>> _roundJobs = new();
    private readonly ScrollViewer _scroll;
    private readonly string _prefix;
    private readonly string _defaultGroup;
    private readonly bool _waiting, _events;
    private readonly (string Key, string Title)[] _groups;
    private string _group;
    private bool _resetting;
    private bool? _compact;

    private static readonly (string Key, string Title)[] Statuses =
    [
        ("all", "全部任务"), ("active", "进行中"), ("review", "待复核"), ("queued", "待讨论或派单"),
        ("blocked", "已暂停"), ("done", "已完成"), ("cancelled", "已取消")
    ];

    internal ShellList(ShellIndex data, DeskContext context, double width)
    {
        _data = data;
        _context = context;
        _events = context.Page is "activity" or "maintenance-activity";
        _waiting = context.Route == "tasks/waiting";
        _prefix = "shell." + (_waiting ? "waiting" : context.Page) + ".";
        _groups = _waiting ?
            [("all", "全部待处理"), ("美术跟进", "美术跟进"), ("待讨论与确认", "待讨论与确认"), ("待制作人安排", "待制作人安排"), ("已暂停", "已暂停")]
            : _events ? [("progress", "工作进展"), ("all", "全部动态"), ("工作回报", "工作回报"), ("任务流转", "任务流转"), ("项目记录", "项目记录")]
            : Statuses;
        _defaultGroup = context.Page == "activity" ? "progress" : "all";
        _group = Get("group", context.Id);
        if (!_groups.Any(g => g.Key == _group)) _group = _defaultGroup;

        _layout.MaxWidth = 1120;
        Grid.SetIsSharedSizeScope(_table, true);
        Ui.BindSize(_filters, 12.5);
        Ui.BindSize(_options, 12.5);
        Children.Add(_layout);
        _category = Choice(_events ? "动态类型" : _waiting ? "待处理分类" : "任务状态",
            _groups.Select(g => g.Title), _groups.First(g => g.Key == _group).Title, selected =>
            {
                _group = _groups.First(g => g.Title == selected).Key;
                Remember("group", _group);
                Refilter();
            });
        _category.Width = 148;
        Put(_filters, Spaced(_category, right: 10));
        var field = Input(_events ? "搜索动态" : "搜索任务",
            _events ? "查找动态" : _waiting ? "查找待处理事项" : "任务或进展", Get("query"), out _query);
        if (!_events && !_waiting) _query.ToolTip = "查找任务名称、编号、负责人或进展";
        if (!_events && !_waiting)
        {
            _round = RoundFilter();
            Put(_filters, Spaced(_round, right: 10), 1);
            var owners = data.Jobs.Select(OwnerOf).Where(owner => owner != "").ToHashSet();
            var names = data.Roles.Select(r => Field(r, "name")).Where(owners.Contains).Concat(owners.Order()).Distinct().ToArray();
            if (!names.Contains(Get("owner"))) context.Memory.Remove(_prefix + "owner");
            _owner = Choice("按主责岗位筛选", names.Prepend("全部主责"), Get("owner"), selected =>
            {
                Remember("owner", selected);
                Refilter();
            });
            Put(_filters, Spaced(_owner, right: 10), 2);
        }
        Put(_filters, field, 3);
        if (!_events && !_waiting)
        {
            _more = Ui.Button("筛选", () =>
            {
                Remember("open", Get("open") == "yes" ? "no" : "yes");
                DrawOptions();
            }, "filter");
            AutomationProperties.SetAutomationId(_more, "task-filters");
            _more.ToolTip = "按版本、岗位和主责筛选，或调整排序";
            Put(_filters, Spaced(_more, 10), 4);
        }
        _clear = Click(Label("清除筛选", 12.5, Muted), "清除筛选", Reset);
        _clear.Padding = new Thickness(8, 6, 8, 6);
        _clear.MinWidth = 92;
        _filters.HorizontalAlignment = HorizontalAlignment.Left;
        Put(_layout, _filters);
        Put(_layout, _options, row: 1);
        var summary = Columns(-1, 0, 0, 0, 0);
        Put(summary, _count);
        if (context.Page == "tasks" && !_waiting)
        {
            var text = Label(ShowDetails ? "收起明细" : "显示明细", 12.5, Secondary);
            var details = Click(text, "切换任务明细", () =>
            {
                Remember("notes", ShowDetails ? "no" : "yes");
                text.Text = ShowDetails ? "收起明细" : "显示明细";
                DrawRows();
            });
            AutomationProperties.SetAutomationId(details, "task-notes");
            details.Padding = new Thickness(9, 6, 9, 6);
            Put(summary, details, 1);
            if (data.Jobs.Any(j => FlowPage.HasArt(j.Row)))
            {
                _artOnly = Click(LineOf(Ui.Icon("image", 15, Secondary), Spaced(Label("只看美术", 12.5, Secondary), 6)),
                    "只看美术", () =>
                    {
                        Remember("art", Get("art") == "yes" ? "no" : "yes");
                        Refilter();
                    }, "在当前结果中只保留带美术工序的任务，再点一次取消");
                _artOnly.Padding = new Thickness(9, 6, 9, 6);
                AutomationProperties.SetAutomationId(_artOnly, "task-art-only");
                Put(summary, _artOnly, 2);
            }
            var waiting = OverviewRows.More($"待处理  {data.Pending.Length}", "task-waiting",
                () => OverviewData.OpenList(context, "tasks/waiting"));
            Put(summary, Spaced(waiting, 6), 3);
        }
        else if (_waiting)
            Put(summary, OverviewRows.More("任务列表", "waiting-tasks", () => context.Go("tasks")), 2);
        Put(summary, Spaced(_clear, 6), 4);
        Put(_layout, Spaced(summary, 4, 8, 0, 8), row: 2);
        Put(_layout, Rule(), row: 3);
        _scroll = Scroll(_table, "work-list");
        Put(_layout, _scroll, row: 4);
        _query.TextChanged += (_, _) =>
        {
            Remember("query", _query.Text);
            Refilter();
        };
        _query.PreviewKeyDown += (_, e) =>
        {
            if (_events || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Enter or Key.Down)) return;
            var rows = _table.Children.OfType<Button>().Take(2).ToArray();
            if (rows.Length == 0) return;
            e.Handled = true;
            if (e.Key == Key.Enter && rows.Length == 1)
                rows[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            else rows[0].Focus();
        };
        DrawOptions();
        Adapt(width);
        SizeChanged += (_, e) => Adapt(e.NewSize.Width);
    }

    private string Get(string name, string fallback = "") => _context.Memory.GetValueOrDefault(_prefix + name, fallback);
    private bool ShowDetails => Get("notes") != "no";
    private void Remember(string name, string value) => _context.Memory[_prefix + name] = value;

    private string OwnerOf(ShellJob job) => job.Assignment(_data, null).Person;

    private ComboBox RoundFilter()
    {
        // 沿用项目总览图的任务归属关系。同一版本号可能对应不同轮次。
        // 即使项目已有迭代，也保留独立的里程碑。
        var entries = new List<(string Id, string Name)> { ("", "全部版本与里程碑") };
        foreach (var round in new OverviewData(_data).Rounds.Reverse())
        {
            if (round.Milestone) continue;
            _roundJobs[round.Id] = round.Jobs.Select(j => j.Id).ToHashSet();
            entries.Add((round.Id, OverviewData.Join(round.Id, round.Version == "" ? round.Title : round.Version)));
        }
        foreach (var stage in _data.Jobs.GroupBy(t => t.Stage))
        {
            var ids = stage.Select(t => t.Id).ToHashSet();
            var first = stage.Key.Split(' ', '·').FirstOrDefault() ?? "";
            if (_roundJobs.TryGetValue(first, out var members) && members.SetEquals(ids)) continue;
            string key = "stage." + stage.Key;
            _roundJobs[key] = ids;
            entries.Add((key, stage.Key == "" ? "未填里程碑" : "里程碑 · " + stage.Key));
        }
        int position = Math.Max(0, entries.FindIndex(e => e.Id == Get("round")));
        Remember("round", entries[position].Id);
        var choice = new ComboBox
        {
            ItemsSource = entries.Select(e => e.Name).ToArray(), SelectedIndex = position,
            MinHeight = 37, MaxDropDownHeight = 310, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(choice, "按版本或里程碑筛选");
        AutomationProperties.SetAutomationId(choice, "task-round");
        choice.ToolTip = entries[position].Name;
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.SelectedIndex < 0) return;
            var entry = entries[choice.SelectedIndex];
            choice.ToolTip = entry.Name;
            Remember("round", entry.Id);
            Refilter();
        };
        return choice;
    }

    private void Adapt(double width)
    {
        bool compact = width < 900;
        double side = compact ? Ui.Space(16, 23) : Ui.Space(28, 42);
        // 输入文字和显示清除按钮时，保持输入框及相邻控件的位置不变。
        _filters.Width = Math.Min(_events || _waiting ? 570 : 1120, Math.Max(450, width - 2 * side));
        if (_round != null) _round.Width = compact ? 196 : 244;
        if (_owner != null) _owner.Width = compact ? 135 : 156;
        if (_compact == compact) return;
        _compact = compact;
        _layout.Margin = new Thickness(side, compact ? Ui.Space(14, 22) : Ui.Space(19, 32), side, 0);
        DrawRows();
    }

    private void DrawOptions()
    {
        _options.Visibility = Visibility.Collapsed;
        if (_more == null) return;
        bool open = Get("open") == "yes";
        if (_round != null) _round.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (_owner != null) _owner.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _more.Background = Brush(open || ExtraSelected() ? Selected : "#FFFFFF");
        if (!open) return;
        _options.Visibility = Visibility.Visible;
        var fields = Columns(190, 170);
        void Filter(int index, string key, string label, IEnumerable<string> values)
        {
            var input = Choice(label, values, Get(key), item =>
            {
                Remember(key, item);
                Refilter();
            });
            Put(fields, Spaced(input, right: 10), index);
        }
        Filter(0, "role", "按参与岗位筛选", _data.Roles.Select(r => Field(r, "name")).Prepend("所有岗位"));
        Filter(1, "sort", "任务排序", ["进行中优先", "最近更新", "编号升序"]);
        fields.HorizontalAlignment = HorizontalAlignment.Left;
        _options.Child = Spaced(fields, top: 9);
    }

    private bool ExtraSelected() => Get("role", "所有岗位") != "所有岗位" || Get("sort", "进行中优先") != "进行中优先";

    private void Refilter()
    {
        if (_resetting) return;
        Remember("events", "");
        _scroll.ScrollToTop();
        DrawRows();
    }

    private void Reset()
    {
        _resetting = true;
        _group = _defaultGroup;
        _category.SelectedIndex = Array.FindIndex(_groups, item => item.Key == _defaultGroup);
        if (_round != null) _round.SelectedIndex = 0;
        if (_owner != null) _owner.SelectedIndex = 0;
        _query.Clear();
        foreach (string key in new[] { "query", "round", "owner", "role", "sort", "art" }) _context.Memory.Remove(_prefix + key);
        Remember("group", _group);
        _resetting = false;
        DrawOptions();
        Refilter();
    }

    private void DrawRows()
    {
        _table.Children.Clear();
        var words = Terms(_query.Text);
        var owner = Get("owner", "全部主责");
        bool artOnly = _artOnly != null && Get("art") == "yes";
        if (_artOnly != null)
        {
            _artOnly.Background = Brush(artOnly ? Selected : "Transparent");
            AutomationProperties.SetItemStatus(_artOnly, artOnly ? "已选中" : "");
        }
        bool extra = ExtraSelected() || Get("round") != "" || owner != "全部主责" || artOnly;
        _clear.Visibility = _group != _defaultGroup || words.Length > 0 || extra ? Visibility.Visible : Visibility.Collapsed;
        if (_events) { DrawEvents(words); return; }
        if (_waiting) { DrawPending(words); return; }

        string person = Get("role", "所有岗位");
        var scope = _roundJobs.GetValueOrDefault(Get("round"));
        var roles = _data.Roles.Where(r => Field(r, "name") == person).Select(r => Field(r, "id")).ToHashSet();
        if (roles.Count == 0) person = "所有岗位";
        var matching = _data.Jobs.Where(t => (_group == "all" || t.State == _group)
            && (!artOnly || FlowPage.HasArt(t.Row))
            && (owner == "全部主责" || OwnerOf(t) == owner)
            && (person == "所有岗位" || t.Owner == person || t.People.Concat(t.Reports).Any(p => roles.Contains(Field(p, "role"))))
            && (scope == null || scope.Contains(t.Id)) && Matches(t.SearchText, words));
        var rows = Get("sort") switch
        {
            "最近更新" => matching,
            "编号升序" => matching.OrderBy(t => t.Id, StringComparer.Ordinal),
            _ => matching.OrderByDescending(t => t.IsLive)
        };
        var selected = rows.ToArray();
        string order = Get("sort", "进行中优先") switch
        {
            "编号升序" => "编号升序",
            "进行中优先" when selected.Any(t => t.IsLive) && selected.Any(t => !t.IsLive) => "在办优先，按最近更新排列",
            _ => "最近更新在前"
        };
        _count.Text = OverviewData.Join(selected.Length + (artOnly ? " 项美术任务" : " 项任务"),
            person == "所有岗位" ? "" : "参与岗位 " + person,
            owner == "全部主责" ? "" : owner, Get("round") != "" ? _round?.SelectedItem?.ToString() ?? "" : "");
        _count.ToolTip = OverviewData.Join(_count.Text, order);
        if (_more != null) _more.Background = Brush(Get("open") == "yes" || extra ? Selected : "#FFFFFF");
        if (selected.Length == 0) { NothingFound(); return; }
        // 已按单一状态筛选时，保留筛选栏上的状态，给任务标题更多空间。
        _showStatus = _group is "all" or "queued" || selected.Any(t => t.ListLabel != t.Label);
        ColumnTitles();
        var buttons = selected.Select(TaskLine).ToArray();
        for (int i = 0; i < buttons.Length; i++)
        {
            int position = i;
            buttons[i].PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not Key.Up and not Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
                buttons[Math.Clamp(position + (e.Key == Key.Up ? -1 : 1), 0, buttons.Length - 1)].Focus();
                e.Handled = true;
            };
            _table.Children.Add(buttons[i]);
            _table.Children.Add(Rule());
        }
        if (selected.Any(t => t.State == "done"))
            _table.Children.Add(Spaced(Prose("完成表示任务已通过复核。采纳情况和发布情况请查看对应的项目记录。", 12, Muted), 10, 16, 10, 25));
    }

    private void NothingFound()
    {
        bool filtered = _clear.Visibility == Visibility.Visible;
        _table.Children.Add(filtered ? Empty("没有符合条件的事项", "可切换分类或清除筛选。") :
            Empty(_events ? "还没有动态" : _waiting ? "暂无待处理事项" : "暂无任务",
                "制作人登记新进展后会自动显示在这里。", "check"));
    }
}
