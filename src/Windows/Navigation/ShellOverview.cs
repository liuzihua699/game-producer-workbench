using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed class ShellOverview : Grid
{
    private readonly ShellIndex _data;
    private readonly DeskContext _context;
    private readonly OverviewData _project;
    private readonly string _name;
    private OverviewScope _scope;
    private readonly Grid _page = RowsOf(0, -1);
    private readonly Button _all;
    private readonly OverviewMap _map;
    private readonly Grid _work = Columns(-1, 0);
    private readonly Border _shade = new() { Background = Brush("#271A5246"), Visibility = Visibility.Collapsed };
    private readonly Border _sheet = new() { Background = Brush("#FFFFFF"), BorderBrush = Brush(Line),
        BorderThickness = new Thickness(1, 0, 0, 0), Visibility = Visibility.Collapsed };
    private string _branch = "";
    private ArtGallery? _art;

    internal ShellOverview(ShellIndex data, DeskContext context, ShellJob[] maintenance)
    {
        _data = data;
        _context = context;
        _project = new(data);
        _name = Field(data.Data, "project");
        _scope = _project.Find(context.Memory.TryGetValue("overview.scope", out var id) ? id : "");
        _all = Tool("iterations", "全部轮次", "all", () => Choose(_project.All),
            "显示本项目全部记录，包含未关联轮次的任务", out var allText);
        _map = new OverviewMap(_project, _scope, Choose, Open, context.Memory);
        if (_name == "")
        {
            Children.Add(Empty("还没有游戏项目", "登记项目后可查看轮次与任务。", "grid"));
            return;
        }

        Children.Add(_page);
        Put(_page, Header(allText));
        Put(_page, _work, row: 1);
        Put(_work, _map);
        Put(_work, _shade);
        _shade.MouseLeftButtonDown += (_, e) => { e.Handled = true; TryEscape(); };
        Put(_work, _sheet, 1);
        _work.SizeChanged += (_, e) => SizePanel(e.NewSize.Width);
        _map.BlankClicked += () => TryEscape();
        Highlight();
        Resources["desk.try-escape"] = new Func<bool>(TryEscape);
        // 每个项目会话独享一份字典。按当前版本重建所选分支时，
        // 保留主窗口或阅读器中原有的焦点。
        if (context.Memory.TryGetValue("overview.branch", out var branch))
        {
            if (branch == "art") ShowArt();
            else if (branch is "tasks" or "discussions" or "results" or "team") ShowBranch(branch, false);
        }
    }

    private void Choose(OverviewScope scope)
    {
        _scope = scope;
        _context.Memory["overview.scope"] = scope.Id;
        Highlight();
        _map.Select(scope);
        if (_branch != "") ShowBranch(_branch, false);
    }

    private void Highlight()
    {
        bool all = _scope == _project.All;
        _all.Background = all ? Brush(Selected) : Brushes.Transparent;
        AutomationProperties.SetItemStatus(_all, all ? "已选中" : "");
    }

    private static Button Tool(string icon, string label, string key, Action action, string tip,
        out TextBlock caption, string color = Emerald)
    {
        caption = Spaced(Label(label, 13, color, true), 6);
        var button = Click(LineOf(Ui.Icon(icon, 17, color), caption), label, action, tip);
        button.Padding = new Thickness(10, 6, 10, 6);
        AutomationProperties.SetAutomationId(button, "overview." + key);
        return button;
    }

    private Border Header(TextBlock allText)
    {
        var panel = Columns(-1, 0);
        var identity = Columns(-1, 0);
        identity.HorizontalAlignment = HorizontalAlignment.Left;
        var title = Put(identity, Label(_name, 17, Ink, true));
        title.ToolTip = _name;
        int live = _data.Jobs.Count(j => j.IsLive);
        string status = _data.Jobs.Length == 0 ? "暂无任务" : $"在办 {live}";
        var progress = Put(identity, Spaced(Label(status, 13, live > 0 ? Emerald : Muted), 16, 0, 6), 1);
        string progressTip = Join($"共 {_data.Jobs.Length} 项任务", _project.All.Progress);
        progress.ToolTip = progressTip;
        AutomationProperties.SetName(progress, progressTip);
        AutomationProperties.SetAutomationId(progress, "overview.progress");
        Put(panel, identity);
        var tools = Put(panel, LineOf(), 1);
        bool combined = false;
        if (_data.Pending.Length > 0)
        {
            var pending = _data.Pending.OrderByDescending(p => p.Category == "已暂停").ToArray();
            int paused = pending.Count(p => p.Category == "已暂停"), other = pending.Length - paused;
            combined = paused > 0 && other > 0;
            string text = Join(paused > 0 ? $"已暂停 {paused}" : "", other > 0 ? $"待处理 {other}" : "");
            var tip = string.Join("\n", pending.Take(5).Select(p => Join(p.Label, p.Title)));
            if (pending.Length > 5) tip += $"\n另有 {pending.Length - 5} 项";
            var attention = Tool(other > 0 ? "alert" : "pause", text, "pending",
                () => OpenList(_context, "tasks/waiting"), tip, out _, Tone("orange").Fore);
            attention.Background = Brush(Tone("orange").Back);
            tools.Children.Add(Spaced(attention, 4, 0, 6));
        }
        tools.Children.Add(Spaced(Rule(true), 8, 6, 8, 6));
        tools.Children.Add(_all);
        TextBlock? currentText = null;
        if (_project.Current is { } current)
            tools.Children.Add(Tool("target", "回到当前", "current", () => Choose(current),
                Join(current.Name, current.State), out currentText));
        var copy = Tool("copy", "复制进展", "copy", () => _context.Copy(Brief(_data, _scope)),
            "复制所选范围的进展", out var copyText, Secondary);
        tools.Children.Add(Spaced(copy, 5));

        var bar = new Border { Child = panel, Background = Brush("#FFFFFF"),
            BorderBrush = Brush(Line), BorderThickness = new Thickness(0, 0, 0, 1) };
        bar.SizeChanged += (_, e) =>
        {
            double width = e.NewSize.Width;
            double side = width <= 860 ? 10 : 21;
            bar.Padding = new Thickness(side, width <= 860 ? 5 : 10, side, width <= 860 ? 5 : 10);
            double available = width - (combined ? 105 : 0);
            copyText.Visibility = available < 985 ? Visibility.Collapsed : Visibility.Visible;
            if (currentText != null) currentText.Visibility = available < 760 ? Visibility.Collapsed : Visibility.Visible;
            allText.Visibility = available < 660 ? Visibility.Collapsed : Visibility.Visible;
            progress.Visibility = available < 580 ? Visibility.Collapsed : Visibility.Visible;
        };
        return bar;
    }

    private void Open(string key)
    {
        if (key == "art")
        {
            if (_branch != "") TryEscape();
            ShowArt();
        }
        else if (key == "iteration")
        {
            if (_project.Rounds.Length == 0 || _scope.Milestone) OpenList(_context, "tasks", _scope.Id);
            else if (_scope == _project.All) OpenList(_context, "iterations");
            else if (_data.LiveRecords.FirstOrDefault(r => Id(r) == _scope.Id) is { } record)
                ReadRecord(_context, record);
        }
        else if (key == _branch) TryEscape();
        else ShowBranch(key, true);
    }

    private void SizePanel(double width)
    {
        // 详情面板与图表并排显示，图表保持可操作。
        // 仅在窗口极窄时才覆盖图表，点击露出的画布仍可收起面板。
        bool overlay = width < 730 && _branch.Length > 0;
        _shade.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        _map.IsEnabled = !overlay;
        SetColumnSpan(_map, overlay ? 2 : 1);
        _sheet.Width = Math.Min(Math.Max(1, width - 24), Math.Clamp(width * .37, 342, 480));
    }

    private void ShowBranch(string key, bool focus)
    {
        _branch = key;
        _context.Memory["overview.branch"] = key;
        var sheet = new ProjectGraphPanel(_context, _project, _scope, key, () => TryEscape());
        _sheet.Child = sheet;
        _sheet.Visibility = Visibility.Visible;
        SizePanel(_work.ActualWidth);
        AutomationProperties.SetAutomationId(_sheet, "overview.panel." + key);
        _map.ShowBranch(key);
        if (focus) sheet.FocusFirst();
    }

    private void ShowArt()
    {
        _branch = _context.Memory["overview.branch"] = "art";
        _page.Visibility = Visibility.Collapsed;
        _art = new ArtGallery(_context, _scope, () => TryEscape());
        Children.Add(_art);
    }

    private bool TryEscape()
    {
        if (_branch == "") return false;
        string key = _branch;
        _branch = "";
        _context.Memory.Remove("overview.branch");
        if (_art != null)
        {
            Children.Remove(_art);
            _art = null;
            _page.Visibility = Visibility.Visible;
        }
        _sheet.Visibility = Visibility.Collapsed;
        SizePanel(_work.ActualWidth);
        _sheet.Child = null;
        _map.ShowBranch("");
        _map.FocusBranch(key);
        return true;
    }

    internal static string Brief(ShellIndex data, OverviewScope scope)
    {
        var text = new StringBuilder(Join(Field(data.Data, "project"), scope.Name, scope.State)).AppendLine();
        text.AppendLine(scope.Progress);
        var live = scope.Jobs.Where(t => t.IsLive).ToArray();
        foreach (var job in live.Length > 0 ? live : scope.Jobs.Where(t => t.State == "done").Take(5))
        {
            text.AppendLine(Join(job.Id, job.Title, job.ListLabel, job.Owner));
            if (!job.IsLive) { text.AppendLine(job.Summary); continue; }
            if (job.Latest.Length == 0) text.AppendLine("  暂无工作回报");
            foreach (var entry in job.Latest)
            {
                var (person, part, agent) = job.Assignment(data, entry);
                text.AppendLine("  " + Join(person, agent, part, Step(job, entry), Full(Time(entry)), Field(entry, "text")));
            }
        }
        var pending = data.Pending.Where(p => scope.Id == "" || scope.Jobs.Any(j => j.Id == p.Ref)
            || scope.Records.Any(r => Id(r) == p.Ref)).ToArray();
        if (pending.Length > 0) text.AppendLine("待处理");
        foreach (var item in pending) text.AppendLine(Join(item.Ref, item.Title, item.Category, item.Summary));
        return text.ToString().TrimEnd();
    }
}
