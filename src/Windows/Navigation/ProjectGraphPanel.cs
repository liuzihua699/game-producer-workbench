using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// 图旁只展开当前选中的分支。链接复用主窗口的阅读器，
// 关闭任务或记录后可回到原来的选中项。
internal sealed class ProjectGraphPanel : Grid
{
    private readonly DeskContext _context;
    private readonly OverviewScope _scope;
    private readonly StackPanel _list = new();
    private readonly Button _close;
    private Button? _first;

    internal ProjectGraphPanel(DeskContext context, OverviewData project, OverviewScope scope,
        string key, Action dismiss)
    {
        _context = context;
        _scope = scope;
        var body = RowsOf(0, 0, 0, -1, 0);
        Children.Add(Spaced(body, 16, 14, 12, 12));
        var (title, icon, tone, moreText) = key switch
        {
            "tasks" => Tasks(),
            "discussions" => Discussions(),
            "results" => Submissions(),
            _ => Team(project)
        };
        var header = Columns(0, -1, 0);
        Put(header, Tile(icon, tone, 34));
        Put(header, Spaced(Label(title, 15.5, Ink, true), 10), 1);
        _close = Glyph("x", "收起面板  Esc", dismiss);
        AutomationProperties.SetAutomationId(_close, "overview." + key + ".close");
        Put(header, _close, 2);
        Put(body, header);
        var name = scope == project.All ? "全部轮次" : Join(scope.Headline, scope.Version, scope.State);
        var range = Label(name, 12.5, Muted);
        range.ToolTip = Join(scope.Name, scope.State);
        Put(body, Spaced(range, 3, 8, 0, 13), row: 1);
        Put(body, Rule(), row: 2);
        if (_list.Children.Count == 0) _list.Children.Add(Empty("暂无关联内容", "", icon));
        Put(body, Scroll(_list, "overview." + key + ".list"), row: 3);
        void OpenAll()
        {
            if (key == "results") StudioResults.Show(context, scope.Id);
            else OpenList(context, key, key == "team" ? "" : scope.Id);
        }
        var more = OverviewRows.More(moreText, "overview." + key + ".all", OpenAll);
        more.HorizontalAlignment = HorizontalAlignment.Right;
        Put(body, Spaced(more, 0, 10), row: 4);
    }

    internal void FocusFirst() => (_first ?? _close).Focus();

    private void Add(string key, string title, string tip, Action read, FrameworkElement icon,
        string count = "", StudioProof? proof = null)
    {
        if (_list.Children.Count > 0) _list.Children.Add(Spaced(Rule(), 5, 0, 7));
        var row = Columns(0, -1, 0, 0);
        Put(row, icon);
        Put(row, Spaced(Label(title, 13.5, Ink, true), 10), 1);
        if (count != "") Put(row, Spaced(Label(count, 12, Muted), 8), 2);
        Put(row, Spaced(Ui.Icon("next", 13, Muted), 7), 3);
        var link = Click(row, tip, read, tip);
        link.Padding = new Thickness(6, 13, 9, proof == null ? 13 : 8);
        AutomationProperties.SetAutomationId(link, "overview." + key);
        _first ??= link;
        _list.Children.Add(link);
        if (proof != null)
            _list.Children.Add(Spaced(OverviewRows.Proof(_context, proof), 6, 0, 9, 11));
    }

    private (string, string, string, string) Tasks()
    {
        var jobs = _scope.Jobs;
        // 优先列出未完成的任务，避免被大量近期交付的任务挤出列表。
        foreach (var job in jobs.OrderByDescending(j => j.IsLive)
            .ThenByDescending(j => j.State is "queued" or "blocked").Take(8))
        {
            string title = FlowPage.HasArt(job.Row) ? "美术 · " + job.Title : job.Title;
            Add("job." + job.Id, title, Join(job.Id, title, job.ListLabel, job.Owner),
                () => _context.Go("task/" + job.Id), Badge(job.Label, job.Tone));
        }
        return ($"任务  ·  {jobs.Length}", "tasks", "blue", $"查看全部 {jobs.Length} 项任务");
    }

    private (string, string, string, string) Discussions()
    {
        var records = _scope.Records.Where(r => Field(r, "kind") is "discussion" or "decision").ToArray();
        var ordered = records.OrderByDescending(r => Pending(State(r))).ToArray();
        var first = ordered.DistinctBy(r => Field(r, "kind"));
        foreach (var item in first.Concat(ordered).Distinct().Take(8))
        {
            string kind = Kind(item);
            Add("talk." + Id(item), Title(item), Join(Id(item), kind, Title(item), State(item)),
                () => ReadRecord(_context, item), Badge(kind, kind == "决定" ? "green" : "violet"));
        }
        return ($"讨论与决定  ·  {records.Length}", "discussion", "violet", "查看全部讨论与决定");
    }

    private (string, string, string, string) Submissions()
    {
        var entries = Results(_scope);
        // 优先选取最近几组中可预览的图片。文件缺失或已变更时禁止打开，
        // 列表本身也不读取原件。
        foreach (var entry in entries.Take(6).OrderByDescending(e => e.Files.Any(f => f.Ready && f.Image))
            .ThenByDescending(e => e.Files.Any(f => f.Ready)))
        {
            var job = entry.Job;
            string id = job?.Id ?? Id(entry.Changes[0]);
            string title = job?.Title ?? Title(entry.Changes[0]);
            var proof = entry.Files.FirstOrDefault(f => f.Ready && f.Image) ??
                entry.Files.FirstOrDefault(f => f.Model && f.Status is "ok" or "info") ??
                entry.Files.FirstOrDefault(f => f.Ready);
            void Read()
            {
                if (job != null) _context.Go("task/" + job.Id);
                else ReadRecord(_context, entry.Changes[0]);
            }
            Add("result." + id, title, Join(id, title, Full(entry.At)), Read,
                Ui.Icon(proof?.Image == true ? "image" : proof?.Model == true ? "cube" : "file", 17, Emerald), proof: proof);
        }
        return ($"成果  ·  {entries.Length} 组", "image", "green", "查看全部成果");
    }

    private (string, string, string, string) Team(OverviewData project)
    {
        // 完整目录涵盖所有轮次。这里要能查看全部参与者，
        // 包括提交过回报但未正式分配任务的岗位。
        var members = project.Members(_scope);
        foreach (var member in members)
        {
            string key = Id(member), name = Field(member, "name");
            int jobs = _scope.Jobs.Count(j => Participates(j, key));
            Add("role." + key, name, Join(name, $"{jobs} 项任务", "查看岗位分工与回报"),
                () => _context.Go("role/" + key), Ui.Icon("user", 17, Emerald), $"{jobs} 项任务");
        }
        return ($"团队  ·  {members.Length} 个岗位", "team", "orange", "查看项目全部岗位");
    }
}
