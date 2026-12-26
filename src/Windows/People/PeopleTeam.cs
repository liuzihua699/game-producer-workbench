using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameProducerWorkbench;

internal sealed partial class PeopleView
{
    private static string Symbol(string id) => id[(id.LastIndexOf('_') + 1)..] switch
    {
        "producer" => "user", "design" => "target", "story" => "book", "art" => "decision",
        "visual" => "image", "fx" => "play", "audio" => "settings", "engine" => "grid",
        "pipeline" => "changes", "qa" => "tasks", "release" => "external", _ => "team"
    };

    private static Border Mark(JsonObject role, double size = 36)
    {
        var (fg, bg) = Field(role, "group") switch
        {
            "视觉" or "声音" => ("#6D50BD", "#F1ECFF"), "工程" or "设计" => ("#345FC6", "#EAF0FF"),
            "验收" or "发行" => ("#985615", "#FFF2DF"), _ => (Green, Selected)
        };
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 3.5),
            Background = Ui.Brush(bg), VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Icon(Symbol(Field(role, "id")), size * .51, fg)
        };
    }

    private static WrapPanel Meta(params FrameworkElement[] elements)
    {
        var line = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in elements) line.Children.Add(Gap(e, r: 9, b: 3));
        return line;
    }

    private static TextBlock Code(string code)
    {
        var text = Label(code, 12, Body);
        text.ToolTip = "临时分工代号 · " + code;
        return text;
    }

    private static TextBlock DateLabel(DateTimeOffset at, bool compact)
    {
        var label = Label(Stamp(at, compact), 12, Muted);
        label.ToolTip = Stamp(at);
        return label;
    }

    private static Border Status(JsonObject task)
    {
        var (label, tone) = TaskState(task);
        return Ui.Badge(label, tone);
    }

    private static WrapPanel ReportLine(Work? job, JsonObject report, bool compact = false)
    {
        bool latest = job?.Latest.Contains(report) == true;
        var phase = Phase(report);
        var code = Field(report, "agent");
        var line = Meta();
        if (latest && job!.Stale(report))
        {
            line.Children.Add(Gap(Ui.Badge("等待新回报", "orange"), r: 9, b: 3));
            line.Children.Add(Gap(Label("此前" + phase, 12, Muted), r: 9, b: 3));
        }
        else if (!latest || !job!.Live)
            line.Children.Add(Gap(Label("当时" + phase, 12, Muted), r: 9, b: 3));
        else
        {
            var tone = Field(report, "phase") switch { "working" => "green", "review" => "blue",
                "done" => "gray", _ => "orange" };
            line.Children.Add(Gap(Ui.Badge(phase, tone), r: 9, b: 3));
        }
        if (code != "") line.Children.Add(Gap(Code(code), r: 9, b: 3));
        line.Children.Add(Gap(DateLabel(Time(report), compact), b: 3));
        return line;
    }

    private FrameworkElement Team()
    {
        var people = _roles.Select(role => new Profile(_ctx.Data, role))
            .OrderByDescending(p => p.Active).ThenByDescending(p => p.Id == "producer")
            .ThenByDescending(p => p.Jobs.Length > 0).ToArray();
        var content = new StackPanel();
        var scroll = Scroll(content, "team-scroll");
        var count = Prose("", 12, Muted);
        Action? redraw = null;
        var status = Choice("status", "分工状态", 170,
            [("all", "全部成员"), ("live", "有任务在办"), ("stale", "等待新回报"),
             ("inactive", "暂无在办任务"), ("closed", "任务均已结束"), ("none", "尚无分工")],
            Get("tab"), id => { Save("tab", id); redraw?.Invoke(); });
        var search = Search("搜索成员", "查找岗位、任务、回报或代号", 360, () => redraw?.Invoke(), out var field);
        var tools = Columns(0, -1);
        tools.ColumnDefinitions[1].MaxWidth = 360;
        Put(tools, Gap(status, r: 12));
        Put(tools, search, 1);
        var head = new StackPanel();
        head.Children.Add(tools);
        head.Children.Add(Gap(count, 4, Ui.Space(10, 16), 4, Ui.Space(10, 16)));
        head.Children.Add(Rule());
        redraw = Draw;
        Draw();
        return Below(head, scroll);

        void Draw()
        {
            content.Children.Clear();
            var terms = Terms(Get("query"));
            string statusKey = Get("tab");
            var visible = people.Where(p => statusKey switch
            {
                "live" => p.Active, "stale" => p.Waiting, "inactive" => !p.Active,
                "closed" => p.Finished, "none" => p.Jobs.Length == 0, _ => true
            }).Where(p => Match(terms, p.SearchText)).ToArray();
            int active = visible.Count(p => p.Active);
            count.Text = OverviewData.Join($"{visible.Length} 个岗位",
                visible.Length == 0 ? "" : active == 0 ? "暂无在办任务" : $"{active} 个岗位在办",
                visible.Any(p => p.Waiting) ? "超过 15 分钟未更新标为等待" : "");
            var buttons = visible.Select(item => TeamRow(item, statusKey, terms)).ToArray();
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].PreviewKeyDown += (_, e) =>
                {
                    if (e.Key is not Key.Up and not Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
                    buttons[Math.Clamp(index + (e.Key == Key.Up ? -1 : 1), 0, buttons.Length - 1)].Focus();
                    e.Handled = true;
                };
                content.Children.Add(buttons[i]);
                content.Children.Add(Rule());
            }
            if (content.Children.Count == 0)
                content.Children.Add(people.Length == 0 ? Empty("暂无成员资料", "登记岗位后可在这里查看分工和进展。")
                    : Empty("没有符合条件的成员", "可以切换分工状态，或换一个岗位或任务编号。", () =>
                    {
                        status.SelectedIndex = 0;
                        field.Clear();
                        field.Focus();
                    }));
            scroll.ScrollToTop();
        }
    }

    private Button TeamRow(Profile person, string tab, string[] terms)
    {
        var row = Columns(Ui.Size(13) * 9.3 + Ui.Space(0, 12), Ui.Size(12) * 6.2 + Ui.Space(0, 10), -1, 18);
        var identity = Columns(0, -1);
        identity.VerticalAlignment = VerticalAlignment.Top;
        Put(identity, Gap(Mark(person.Role, 32), r: 11));
        var name = new StackPanel();
        name.Children.Add(Prose(person.Title, 14, Ink, 2, true));
        if (!Flag(person.Role, "configured")) name.Children.Add(Gap(Ui.Badge("未配置", "orange"), t: 3));
        Put(identity, name, 1);
        Put(row, identity);
        string activity = person.Finished ? "历史分工" : person.WorkLabel;
        var load = Label(activity, 12, person.Active ? Green : Muted, person.Active);
        load.VerticalAlignment = VerticalAlignment.Top;
        Put(row, Gap(load, t: 5), 1);
        var list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        // 即使成员还有在办任务，也要显示匹配的历史分工。
        var last = person.LastReported;
        var open = person.Jobs.Where(w => Field(w.Task, "status") is not ("done" or "cancelled"));
        var show = tab == "stale" ? person.Jobs.Where(w => w.Waiting) :
            person.Active ? person.Jobs.Where(w => w.Live) :
            !person.Finished ? open : last != null ? new[] { last } : person.Jobs.Take(1);
        if (terms.Length > 0 && tab is not ("live" or "stale") && !Match(terms, person.Id + " " + person.Title))
        {
            var matches = person.Jobs.Where(w => Match(terms, string.Join(' ', person.Id, person.Title, w.SearchText)));
            if (matches.Any()) show = matches;
        }
        var shown = show.ToArray();
        foreach (var job in shown)
        {
            var line = Columns(-1, 0, 0, 0);
            var (state, tone) = TaskState(job.Task);
            if (job.Waiting) (state, tone) = ("等待新回报", "orange");
            Put(line, Gap(Prose(Field(job.Task, "title"), 13.5, job.Live ? Ink : Body), r: 14));
            Put(line, ShellView.ListField(state, 5.8, job.Live || tone == "orange" ? Ui.Tone(tone).Fore : Muted), 1);
            var code = ShellView.ListField(job.Id, 5.8);
            var date = ShellView.ListTime(job.Recent);
            Put(line, code, 2);
            Put(line, date, 3);
            line.SizeChanged += (_, e) =>
            {
                code.Visibility = e.NewSize.Width >= Ui.Size(13) * 32 ? Visibility.Visible : Visibility.Collapsed;
                date.Visibility = e.NewSize.Width >= Ui.Size(13) * 39 ? Visibility.Visible : Visibility.Collapsed;
            };
            list.Children.Add(Gap(line, t: list.Children.Count == 0 ? 0 : Ui.Space(7, 14)));
            foreach (var report in job.Latest)
            {
                string text = Field(report, "text");
                if (text.Length == 0) continue;
                string phase = job.Live && !job.Stale(report) ? Phase(report) : "";
                string note = OverviewData.Join(Field(report, "agent"), phase, text);
                list.Children.Add(Gap(Prose(note, 12.5, Muted), t: Ui.Space(1, 4)));
            }
            if (job.Latest.Length == 0)
            {
                foreach (var entry in job.Assignments)
                {
                    string note = Field(entry, "report");
                    if (note.Length != 0)
                        list.Children.Add(Gap(Prose(OverviewData.Join(Field(entry, "agent"), note), 12.5, Muted), t: 4));
                }
            }
        }
        if (shown.Length == 0) list.Children.Add(Label("查看岗位说明与交接", 12, Muted));
        Put(row, Gap(list, r: 12), 2);
        Put(row, Ui.Icon("next", 14, Muted), 3);
        var link = Click(row, "role-" + person.Id, "查看" + person.Title + "的分工与进展",
            () => _ctx.Go("role/" + person.Id));
        link.Padding = new Thickness(10, Ui.Space(10, 18), 12, Ui.Space(10, 18));
        link.ToolTip = OverviewData.Join(person.Title, person.Id, person.WorkLabel) +
            string.Concat(shown.Select(job => "\n" + OverviewData.Join(job.Id, Field(job.Task, "title"),
                string.Join("、", job.Assignments.Select(p => Field(p, "part")).Distinct()),
                TaskState(job.Task).Label, job.Latest.Length == 0 ? "暂无岗位回报" : Stamp(Time(job.Latest[0])))));
        AutomationProperties.SetItemStatus(link, person.WorkLabel);
        if (shown.Length != 0)
            AutomationProperties.SetHelpText(link, string.Join("\n", shown.Select(job =>
                OverviewData.Join(job.Id, Field(job.Task, "title"), TaskState(job.Task).Label,
                    string.Join("、", job.Latest.Select(r => Field(r, "text")))))));
        return link;
    }
}
