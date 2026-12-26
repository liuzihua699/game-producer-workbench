using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.OverviewRows;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// 首页只使用本项目索引。各条捷径给出明确的筛选范围，返回时保留首页阅读位置。
internal sealed partial class ProjectHome : Grid
{
    private readonly ShellIndex _data;
    private readonly DeskContext _ctx;
    private readonly OverviewData _overview;
    private const int PendingLimit = 3, WorkLimit = 4;

    internal ProjectHome(ShellIndex data, DeskContext context)
    {
        _data = data;
        _ctx = context;
        _overview = new(data);
        Render();
    }

    private void Render()
    {
        Children.Clear();
        if (_ctx.Memory.GetValueOrDefault("home.layout") != "overview")
        {
            Children.Add(Scroll(FocusPage(), "home.scroll"));
            return;
        }
        var data = _data;
        var page = new StackPanel { MaxWidth = 1240 };
        page.Children.Add(Header());
        page.Children.Add(Spaced(Counters(), 0, 14, 0, 16));

        var content = Columns(-1.5, -1);
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var main = Put(content, new StackPanel());
        // 同一原因暂停一批任务时合并提示，原始任务、计数和逐项入口仍在待处理列表中。
        var grouped = data.Pending.Where(p => p.Category == "已暂停" && data.ById.ContainsKey(p.Ref))
            .GroupBy(p => data.ById[p.Ref].Summary).Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() > 1).ToArray();
        var folded = grouped.SelectMany(g => g).Select(p => p.Route).ToHashSet();
        var separate = data.Pending.Where(p => !folded.Contains(p.Route)).ToArray();
        var featured = separate.Take(PendingLimit).Select(p => p.Route).ToHashSet();
        featured.UnionWith(folded);
        var live = data.Jobs.Where(j => j.IsLive && !featured.Contains("task/" + j.Id)).ToArray();
        var aside = Put(content, new StackPanel(), 1);
        bool pausedOnly = live.Length != 0 && data.Pending.All(p => p.Category == "已暂停");
        if (separate.Length > 0 && !pausedOnly) main.Children.Add(Spaced(Attention(separate), bottom: 16));
        if (live.Length != 0) main.Children.Add(Work(live));
        else if (data.Pending.Length == 0) main.Children.Add(Quiet());
        foreach (var job in live.Take(WorkLimit)) featured.Add("task/" + job.Id);
        if (data.Pending.Length == 0 && live.Length <= 2 && LatestResult(featured) is { } result)
            main.Children.Add(Spaced(result, top: 16));
        if (grouped.Length > 0 || pausedOnly && separate.Length > 0)
        {
            var holds = new StackPanel();
            holds.Children.Add(Section("已暂停", "clock", More("查看全部", "home.paused",
                () => _ctx.Go("tasks/blocked"))));
            foreach (var batch in grouped.Take(3))
            {
                holds.Children.Add(Rule());
                string note = batch.Key;
                string names = string.Join("、", batch.Select(p => p.Title));
                var entry = Summary("home.group." + batch.First().Ref, $"{batch.Count()} 项因同一原因暂停",
                    note, "", "gray", () => _ctx.Go("tasks/blocked"), names, lines: 3);
                holds.Children.Add(entry);
                int charges = batch.Count(p => p.Label is "扣款待核对" or "超预算");
                if (charges > 0)
                    holds.Children.Add(More($"{charges} 项积分待核对", "home.charges." + batch.First().Ref,
                        () => OpenList(_ctx, "tasks/waiting")));
            }
            if (pausedOnly)
            {
                foreach (var p in separate.Take(2))
                {
                    holds.Children.Add(Rule());
                    holds.Children.Add(Summary("home.issue." + p.Ref, p.Title, p.Summary, p.Label, p.Tone, () => p.Open(_ctx), p.Ref));
                }
            }
            (main.Children.Count == 0 ? main : aside).Children.Add(Spaced(Card(holds), bottom: Space(14, 24)));
        }
        aside.Children.Add(Recent(featured));
        var recent = aside;
        recent.VerticalAlignment = VerticalAlignment.Top;
        page.Children.Add(content);
        Children.Add(Scroll(page, "home.scroll"));

        void Adapt(double width)
        {
            bool narrow = width < Space(850, 1030);
            double side = width < 965 ? Space(14, 24) : Space(24, 40);
            page.Margin = new Thickness(side, Space(16, 34), side, 32);
            SetColumn(recent, narrow ? 0 : 1);
            SetRow(recent, narrow ? 1 : 0);
            SetColumnSpan(main, narrow ? 2 : 1);
            SetColumnSpan(recent, narrow ? 2 : 1);
            recent.Margin = narrow ? new Thickness(0, Space(16, 26), 0, 0) : new Thickness(Space(16, 26), 0, 0, 0);
        }
        Adapt(0);
        Adapt(ActualWidth);
        content.SizeChanged += (_, _) => Adapt(ActualWidth);
    }

    private Grid Header()
    {
        var row = Columns(-1, 0);
        var identity = Put(row, new StackPanel());
        var title = Label(Field(_data.Data, "project"), 21, Ink, true);
        title.ToolTip = title.Text;
        identity.Children.Add(title);
        if (_overview.Current is { } current)
        {
            var line = Columns(20, -1, 18);
            Put(line, Ui.Icon("iterations", 15, Emerald));
            string text = Join(current.Version, current.Title, current.State);
            Put(line, Spaced(Label(text, 12.5, Emerald), 4), 1);
            Put(line, Ui.Icon("next", 12, Emerald), 2);
            var link = Click(line, current.Name, () =>
            {
                if (current.Milestone) OpenList(_ctx, "tasks", current.Id);
                else ReadRecord(_ctx, _data.LiveRecords.First(r => Id(r) == current.Id));
            }, current.Name);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Padding = new Thickness(0, 4, 4, 4);
            AutomationProperties.SetAutomationId(link, "home.current");
            identity.Children.Add(link);
        }
        var copy = Ui.Button("复制进展", () => _ctx.Copy(ShellOverview.Brief(_data, _overview.All)), "copy");
        copy.ToolTip = "复制整个项目的任务进展、在办回报与待处理事项";
        copy.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(copy, "home.copy");
        Put(row, LineOf(SwitchView(false), Spaced(copy, 16)), 1);
        return row;
    }

    private Border Counters()
    {
        var strip = Columns(-1, 1, -1, 1, -1, 1, -1);
        void Counter(int column, string key, string label, string tone, string hint)
        {
            bool waiting = key == "pending";
            int count = waiting ? _data.Pending.Length : _data.Jobs.Count(j => j.State == key);
            string color = count == 0 ? Muted : Tone(tone).Fore;
            var body = Columns(-1, 0, 22);
            Put(body, Label(label, 12.5, Secondary));
            Put(body, Label(count.ToString(), 18, color, true), 1);
            Put(body, Spaced(Ui.Icon("next", 12, Muted), 9), 2);
            var button = Click(body, $"查看{label} {count} 项", () =>
            {
                if (waiting) OpenList(_ctx, "tasks/waiting");
                else _ctx.Go("tasks/" + key);
            }, hint);
            AutomationProperties.SetAutomationId(button, "home." + key);
            button.Padding = new Thickness(12, 7, 12, 7);
            if (column != 0) Put(strip, Spaced(Rule(true), 0, 9, 0, 9), column - 1);
            Put(strip, button, column);
        }
        Counter(0, "pending", "待处理", "orange", "讨论与确认、待安排、暂停及美术跟进，可能与在办任务重叠");
        Counter(2, "active", "进行中", "blue", "查看进行中的任务");
        Counter(4, "review", "待复核", "violet", "查看已提交复核的任务");
        Counter(6, "done", "已完成", "green", "查看已通过复核的任务，是否采用请核对改动记录");
        return Ui.Panel(strip, 5);
    }

    private static Grid Section(string text, string icon, Button more)
    {
        var line = Columns(25, -1, 0);
        Put(line, Ui.Icon(icon, 17, Emerald));
        Put(line, Label(text, 15.5, Ink, true), 1);
        Put(line, more, 2);
        return Spaced(line, 8, 0, 2, 5);
    }

    private static Border Card(StackPanel panel)
    {
        var border = Ui.Panel(panel, 10);
        border.Padding = new Thickness(Space(10, 18), Space(11, 19), Space(10, 18), Space(8, 14));
        return border;
    }

    private Border Attention(ShellPending[] items)
    {
        var first = items[0];
        var panel = new StackPanel();
        var head = Columns(0, -1);
        Put(head, Ui.Badge(first.Label, first.Tone));
        Put(head, Spaced(Label(Join(first.Ref, first.Owner, Short(first.At)), 12, Muted), 12), 1)
            .ToolTip = Join(first.Ref, first.Owner, Full(first.At));
        panel.Children.Add(head);
        var title = Prose(first.Title, 17, Ink, 2);
        title.FontWeight = FontWeights.SemiBold;
        title.ToolTip = first.Title;
        panel.Children.Add(Spaced(title, top: 7));
        if (!string.IsNullOrWhiteSpace(first.Summary))
        {
            var note = Prose(first.Summary.ReplaceLineEndings(" "), 13.5, Secondary, 2);
            panel.Children.Add(Spaced(note, top: 5));
        }

        string action = first.ArtStage switch
        {
            _ when first.Label == "原件待核对" => "核对原件",
            _ when first.Label == "工序阻塞" => "查看阻塞原因",
            "direction" => "查看画风方案",
            "tripo" => "查看积分记录",
            not "" => "查看工序",
            _ when first.Route.StartsWith("record/", StringComparison.Ordinal) => "阅读原文",
            _ => "查看任务"
        };
        var open = Ui.Button(action, () => first.Open(_ctx), "arrow", true);
        AutomationProperties.SetName(open, Join(action, first.Title));
        AutomationProperties.SetAutomationId(open, "home.issue." + first.Ref);
        var buttons = new WrapPanel();
        buttons.Children.Add(Spaced(open, 0, 12, 10));
        buttons.Children.Add(Spaced(Question(first), 0, 12));
        panel.Children.Add(buttons);
        if (items.Length > 1)
        {
            panel.Children.Add(Spaced(Rule(), 0, 15, 0, 4));
            foreach (var item in items.Take(PendingLimit).Skip(1))
                panel.Children.Add(Summary("home.issue." + item.Ref, item.Title, "", item.Label,
                    item.Tone, () => item.Open(_ctx), item.Ref));
            var all = More($"全部待处理  {_data.Pending.Length}", "home.waiting", () => OpenList(_ctx, "tasks/waiting"));
            all.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(all);
        }
        var card = Ui.Panel(panel, 18);
        card.BorderBrush = Brush("FieldBorder");
        return card;
    }

    private Button Question(ShellPending item)
    {
        // 只引用经过约束的标识。项目标题、任务正文及历史记录不作为指令拼接。
        static string Safe(string value) => value.Length is > 0 and <= 80 &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? value : "";
        string project = Safe(_ctx.Session.Studio.Active?.Key ?? "");
        string scope = project == "" ? "当前游戏" : $"项目 {project}";
        string question = item.ArtStage switch
        {
            _ when item.Label == "原件待核对" => "请列出缺失、已变化或无法核对的工序证据，以及对复核和选稿的影响。",
            _ when item.Label == "工序阻塞" => "请说明工序阻塞原因、现有证据和恢复前需要满足的条件。",
            "direction" => "请对照试稿与独立复核意见，说明各方案的差异、风险和仍需我决定的地方。",
            "tripo" => "请核对现有工序记录，列出积分预算、实扣、预留和待核对项。",
            _ when item.Category == "已暂停" => "请说明暂停原因、现有证据和恢复前需要满足的条件。",
            _ => "请概括待处理的原因，列出可以选择的方案、取舍和需要我确认的部分。"
        };
        string prompt = $"$producer-ask 请先核对{scope}的身份，查看 {Safe(item.Ref)}。{question}只读回答。";
        var ask = Ui.Button("复制提问", () => _ctx.Copy(prompt), "copy");
        ask.ToolTip = "复制后粘贴到目标游戏的 Codex 对话中，由你决定是否发送。\n" + prompt;
        AutomationProperties.SetHelpText(ask, ask.ToolTip.ToString());
        AutomationProperties.SetAutomationId(ask, "home.ask");
        return ask;
    }

    private Border Work(ShellJob[] live)
    {
        var list = new StackPanel();
        string heading = _data.Jobs.Count(j => j.IsLive) == live.Length ? "团队在办" : "其他在办任务";
        list.Children.Add(Section($"{heading}  {live.Length}", "progress",
            More("全部任务", "home.tasks", () => OpenList(_ctx, "tasks"))));
        foreach (var job in live.Take(WorkLimit))
        {
            var report = job.Latest.FirstOrDefault();
            string state = report == null ? "暂无回报" : Step(job, report);
            string who = job.Assignment(_data, report).Person;
            string message = report == null ? job.Summary : Field(report, "text");
            var stamp = report == null ? job.At : Time(report);
            string meta = Join(who, state, Short(stamp));
            list.Children.Add(Rule());
            var row = new StackPanel();
            var line = Columns(-1, 0);
            Put(line, Label(job.Title, 14, Ink, true)).ToolTip = job.Title;
            Put(line, Spaced(Ui.Badge(job.Label, job.Tone), 12), 1);
            row.Children.Add(line);
            row.Children.Add(Spaced(Label(meta, 12, Muted), top: 4));
            if (message.Length > 0)
                row.Children.Add(Spaced(Prose(message.ReplaceLineEndings(" "), 12.5, Secondary, 2), top: 6));
            var item = Click(row, Join(job.Title, job.Label), () => _ctx.Go("task/" + job.Id),
                Join(job.Id, job.Title, meta) + "\n" + message);
            item.Padding = new Thickness(9, Space(11, 18), 9, Space(11, 18));
            AutomationProperties.SetAutomationId(item, "home.live." + job.Id);
            AutomationProperties.SetHelpText(item, meta);
            list.Children.Add(item);
        }
        return Card(list);
    }

    private Border Quiet()
    {
        bool empty = _data.Jobs.Length == 0 && _data.LiveRecords.Length == 0;
        var list = new StackPanel();
        list.Children.Add(LineOf(Tile(empty ? "book" : "check", "green", 32),
            Spaced(Label(empty ? "项目已接入" : "暂无待处理或在办任务", 16, Ink, true), 10)));
        var note = empty ? "在这个游戏的 Codex 对话中提出想法。制作人登记讨论或任务后，首页会自动更新。"
            : "可以回顾已记录的讨论和决定。要开始下一轮，请在这个游戏的 Codex 对话中提出目标。";
        list.Children.Add(Spaced(Prose(note), top: 12));
        var actions = new WrapPanel();
        if (empty)
            actions.Children.Add(Spaced(Ui.Button("查看使用手册", () => _ctx.Go("guide"), "book"), top: 14));
        else if (_data.LiveRecords.Any(r => Field(r, "kind") is "discussion" or "decision"))
            actions.Children.Add(Spaced(Ui.Button("讨论与决定", () => OpenList(_ctx, "discussions"), "discussion"), top: 14));
        else if (_data.Jobs.Length > 0)
            actions.Children.Add(Spaced(Ui.Button("回顾任务", () => OpenList(_ctx, "tasks"), "tasks"), top: 14));
        list.Children.Add(actions);
        return Ui.Panel(list, 18);
    }

    private Border? LatestResult(HashSet<string> featured)
    {
        var latest = Results(_overview.All).FirstOrDefault(r => r.Job?.State == "done" || r.Job == null);
        if (latest == null) return null;
        var panel = new StackPanel();
        panel.Children.Add(Section("最近成果", "image",
            More("全部成果", "home.results", () => StudioResults.Show(_ctx, ""))));
        panel.Children.Add(Rule());
        if (latest.Job is { } job)
        {
            featured.Add("task/" + job.Id);
            panel.Children.Add(Summary("home.result." + job.Id, job.Title, First(job.Row, "changes", "verdict"),
                job.ListLabel, job.ListTone, () => _ctx.Go("task/" + job.Id), job.Id));
        }
        if (latest.Changes.FirstOrDefault() is { } change)
        {
            featured.Add("record/" + Id(change));
            panel.Children.Add(Change(_ctx, change));
        }
        foreach (var file in latest.Files.OrderByDescending(f => f.Ready).Take(2))
            panel.Children.Add(Spaced(Proof(_ctx, file), 4, 4, 4, 2));
        return Card(panel);
    }

    private Border Recent(HashSet<string> featured)
    {
        var entries = new StackPanel();
        entries.Children.Add(Section("最近更新", "history",
            More("全部动态", "home.activity", () => OpenList(_ctx, "activity"))));
        // 优先留出空间给其他事项。同一任务不会同时出现在待办、在办和最近更新。
        var jobs = _data.Jobs.Where(j => !featured.Contains("task/" + j.Id));
        var records = _data.LiveRecords.Where(r => !featured.Contains("record/" + Id(r)));
        var items = jobs.Select(j => (j.At, j.Id, j.Title, j.ListLabel, j.ListTone,
                Body: j.IsLive && j.Latest.Length > 0 ? Field(j.Latest[0], "text") : j.Summary,
                Read: (Action)(() => _ctx.Go("task/" + j.Id))))
            .Concat(records.Select(r => (Time(r, "updatedAt"), Id(r), Title(r), Kind(r),
                "gray", Join(State(r), First(r, "outcome", "after", "body")), (Action)(() => ReadRecord(_ctx, r)))))
            .OrderByDescending(item => item.Item1).Take(5);
        foreach (var (at, id, title, state, tone, note, read) in items)
        {
            entries.Children.Add(Rule());
            var line = Columns(-1, 0);
            Put(line, Label(state, 12, Tone(tone).Fore));
            Put(line, Label(Short(at), 12, Muted), 1);
            var words = new StackPanel();
            words.Children.Add(line);
            words.Children.Add(Spaced(Label(title, 13, Ink), top: 5));
            if (note != "") words.Children.Add(Spaced(Label(note.ReplaceLineEndings(" "), 12, Muted), top: 4));
            var item = Click(words, Join(state, title, Full(at)), read, Join(id, title, Full(at)) + "\n" + note);
            item.Padding = new Thickness(8, 10, 8, 10);
            AutomationProperties.SetAutomationId(item, "home.recent." + id);
            entries.Children.Add(item);
        }
        if (entries.Children.Count == 1)
            entries.Children.Add(Spaced(Prose(featured.Count == 0 ? "还没有任务或项目记录。" :
                "没有其他更新。可在「全部动态」查看历次变动。", 13, Muted), 8, 12, 8, 14));
        return Card(entries);
    }
}
