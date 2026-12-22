using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

public sealed partial class DeskShell
{
    private StudioCatalog _catalog = StudioCatalog.Empty;
    private TextBox _projectSearch = null!;
    private Grid _projectSearchFrame = null!;
    private TextBlock _projectCount = null!;
    private StackPanel _projectRows = null!;
    private ScrollViewer _projectScroll = null!;
    private bool _showArchived;

    private void BuildProjects()
    {
        string query = _projectSearch?.Text ?? "";
        double offset = _projectScroll?.VerticalOffset ?? 0;
        var rail = RowsOf(0, 0, -1, 0);
        var heading = Columns(-1, 0);
        _projectCount = Put(heading, Label("游戏项目", 14, Ink, true));
        var readOnly = LineOf(Ui.Icon("lock", 13, Muted), Spaced(Label("只读", 12, Muted), 5));
        readOnly.ToolTip = "任务、讨论和项目接入都在与制作人的对话中办理。";
        Put(heading, readOnly, 1);
        Put(rail, Spaced(heading, 18, 16, 17, 14));
        _projectRows = new StackPanel { Margin = new Thickness(11, 1, 11, 8) };
        _projectScroll = Put(rail, Scroll(_projectRows, "studio.projects"), row: 2);
        var search = Input("查找项目", "查找项目名称或代号", query, out _projectSearch);
        AutomationProperties.SetAutomationId(_projectSearch, "studio.find");
        _projectSearch.TextChanged += (_, _) =>
        {
            DrawProjects();
            _projectScroll.ScrollToTop();
        };
        _projectSearch.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var matches = _catalog.Projects.Where(p => !p.Archived && ProjectMatch(p)).Take(2).ToArray();
            if (matches.Length == 1) { e.Handled = true; SelectProject(matches[0].Id); }
        };
        _projectSearchFrame = Put(rail, Spaced(search, 14, 0, 14, 10), row: 1);
        var footer = new StackPanel();
        footer.Children.Add(Rule());
        var copy = ConnectButton();
        copy.HorizontalContentAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetHelpText(copy, copy.ToolTip.ToString());
        footer.Children.Add(Spaced(copy, 0, 12));
        Put(rail, Spaced(footer, 14, 3, 14, 15), row: 3);
        _sidebar.Child = rail;
        RefreshProjects();
        _projectScroll.ScrollToVerticalOffset(offset);
    }

    private bool ProjectMatch(StudioProject project) => ShellIndex.Matches(
        project.Name + " " + project.Key, ShellIndex.Terms(_projectSearch.Text));

    private void RefreshProjectTitle()
    {
        var selected = _catalog.Projects.FirstOrDefault(p => p.Id == _session.Target);
        string title = selected?.Name ?? (_session.Target == "" ? "游戏项目" : "指定项目");
        bool expanded = _sidebar.Visibility == Visibility.Visible;
        bool onBoard = PageName == "home" && _readerRoute == null && selected?.CanRead == true;
        _currentName.Text = onBoard && expanded ? "项目栏" : onBoard && _compact ? selected!.Key : title;
        AutomationProperties.SetName(_currentName, title);
        _projectCue.Visibility = expanded || selected == null ? Visibility.Collapsed : Visibility.Visible;
        string action = expanded ? "收起项目栏" : "展开项目栏，切换游戏";
        _foldGlyph.Child = Ui.Icon(expanded ? "collapse" : "expand", 17, Secondary);
        _fold.ToolTip = selected == null ? action : selected.Name + "  ·  " + selected.Key + "\n" + action;
        AutomationProperties.SetName(_fold, action + "  " + title);
    }

    private void RefreshProjects(bool revealSelection = false)
    {
        RefreshProjectTitle();
        bool searchable = _catalog.Projects.Length > 1;
        _projectSearchFrame.Visibility = searchable ? Visibility.Visible : Visibility.Collapsed;
        if (!searchable && _projectSearch.Text != "") _projectSearch.Clear();
        int count = _catalog.Projects.Count(p => !p.Archived);
        _projectCount.Text = "游戏项目   " + count;
        DrawProjects(revealSelection);
    }

    private void DrawProjects(bool revealSelection = false)
    {
        string? focused = Keyboard.FocusedElement is Button b && _projectRows.IsKeyboardFocusWithin
            ? AutomationProperties.GetAutomationId(b) : null;
        _projectRows.Children.Clear();
        var filtered = _catalog.Projects.Where(ProjectMatch).ToArray();
        bool added = false;
        foreach (var project in filtered.Where(p => !p.Archived))
        {
            bool selected = project.Id == _session.Target;
            Add(ProjectCard(project, selected), selected && revealSelection);
            added = true;
        }
        if (!added)
        {
            var message = !string.IsNullOrWhiteSpace(_projectSearch.Text) ? "没有匹配的在用项目" :
                _session.State.Count == 0 ? _session.Error == "" ? "正在读取项目清单…" : "未能读取项目清单" :
                "尚无在用项目";
            _projectRows.Children.Add(Spaced(Prose(message, 12, Muted), 8, 14, 8, 16));
        }
        var archived = filtered.Where(p => p.Archived).ToArray();
        if (archived.Length == 0) return;
        var folded = Click(LineOf(Ui.Icon(_showArchived ? "down" : "next", 15, Muted),
            Spaced(Label($"已归档   {archived.Length}", 12.5, Secondary, true), 7)), "查看已归档项目", () =>
        {
            _showArchived = !_showArchived;
            DrawProjects();
        }, "已归档的项目需先在对话中恢复才能打开。");
        folded.Padding = new Thickness(8, 10, 8, 10);
        AutomationProperties.SetAutomationId(folded, "studio.archived");
        Add(folded, false);
        if (_showArchived)
            foreach (var project in archived) Add(ProjectCard(project, project.Id == _session.Target), false);

        void Add(Button item, bool reveal)
        {
            _projectRows.Children.Add(Spaced(item, 0, 0, 0, 8));
            bool restore = focused != null && AutomationProperties.GetAutomationId(item) == focused;
            if (!restore && !reveal) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!item.IsVisible || item.Parent != _projectRows) return;
                if (restore && IsActive && _finder == null) item.Focus();
                if (reveal) item.BringIntoView();
            }));
        }
    }

    private Button ProjectCard(StudioProject project, bool selected)
    {
        var card = new StackPanel();
        var title = Prose(project.Name, 13, selected ? Emerald : Ink, 2);
        title.FontWeight = FontWeights.Bold;
        card.Children.Add(title);

        string caption = string.IsNullOrWhiteSpace(project.Version) ? "版本未标注" : project.Version;
        if (!string.IsNullOrWhiteSpace(project.Stage)) caption += "  ·  " + project.Stage;
        string help = project.Name + "  ·  " + project.Key;
        if (project.Archived || !project.CanRead)
        {
            string problem = project.Archived ? "已归档，需在对话中恢复" :
                string.IsNullOrWhiteSpace(project.Error) ? "项目暂不可用" : project.Error;
            card.Children.Add(Spaced(Prose(problem, 12, project.Archived ? Muted : "#A9580C", 3), 0, 5));
            help += "\n" + problem;
        }
        else
        {
            var version = Columns(-1, 0);
            Put(version, Label(caption, 12, Secondary));
            if (selected) Put(version, Spaced(Ui.Icon("check", 15, Emerald), 4), 1);
            card.Children.Add(Spaced(version, 0, 2));
            long total = project.Total;
            string progress = total == 0 ? "暂无任务" : $"共 {total} 项任务";
            help += "\n" + caption + "\n" + progress + "（含已取消，不含工作台维护）";
            if (total == 0)
                card.Children.Add(Spaced(Label(progress, 12, Muted), 0, 8));
            else
            {
                var track = new Grid { Height = 5 };
                card.Children.Add(Spaced(track, 0, 10));
                (string Label, int Count, string Color)[] values =
                [
                    ("已完成", project.Done, "Primary"), ("进行中", project.Active, "#335FCE"),
                    ("待复核", project.Review, "#6C4DBB"), ("已暂停", project.Blocked, "#A9580C"),
                    ("待安排", project.Queued, "#A54538"), ("已取消", project.Cancelled, "CancelledTask")
                ];
                foreach (var (label, n, color) in values.Where(s => s.Count > 0))
                {
                    int i = track.ColumnDefinitions.Count;
                    // Keep even a single paused task visible among hundreds of closed ones.
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(n, GridUnitType.Star), MinWidth = 5 });
                    Put(track, Spaced(new Border { Background = Brush(color), CornerRadius = new CornerRadius(2) },
                        i == 0 ? 0 : 2), i);
                    help += $"\n{label} {n}";
                }
                var status = new WrapPanel();
                long live = (long)project.Active + project.Review;
                string primary = live > 0 ? $"在办 {live}" : $"完成 {project.Done}/{total}";
                status.Children.Add(Spaced(Label(primary, 12, live > 0 ? "#335FCE" : Muted, live > 0), 0, 7, 14));
                status.Children.Add(Spaced(Label($"暂停 {project.Blocked}", 12,
                    project.Blocked > 0 ? "#A9580C" : Muted, project.Blocked > 0), 0, 7));
                if (project.Queued > 0) status.Children.Add(Spaced(Label($"待排 {project.Queued}", 12, Secondary), 14, 7));
                card.Children.Add(status);
            }
        }
        var item = Click(card, (selected ? "当前项目 " : "") + project.Name + " " + project.Key,
            () => SelectProject(project.Id), help);
        item.Padding = new Thickness(11, 10, 11, 10);
        item.BorderThickness = new Thickness(1);
        item.Background = Brush(selected ? Selected : "#FFFFFF");
        item.BorderBrush = Brush(selected ? Emerald : Line);
        item.IsEnabled = !project.Archived;
        ToolTipService.SetShowOnDisabled(item, true);
        AutomationProperties.SetHelpText(item, help);
        AutomationProperties.SetAutomationId(item, "studio.project." + project.Id);
        return item;
    }
}
