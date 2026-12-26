using System;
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

internal sealed partial class ProjectHome
{
    private Button SwitchView(bool expand)
    {
        string caption = expand ? "展开总览" : "收起总览";
        var button = Click(LineOf(Label(caption, 12.5, Secondary),
            Spaced(Ui.Icon(expand ? "down" : "collapse", 15, Secondary), 8)), caption, () =>
        {
            _ctx.Memory["home.layout"] = expand ? "overview" : "focus";
            Render();
        }, expand ? "查看统计、全部待办入口和更多动态" : "回到首页重点");
        button.Padding = new Thickness(8);
        AutomationProperties.SetAutomationId(button, "home.toggle");
        return button;
    }

    private FrameworkElement FocusPage()
    {
        var page = new StackPanel { MaxWidth = 934 };
        double gutter = Space(20, 40);
        page.Margin = new Thickness(gutter, Space(18, 34), gutter, Space(28, 52));
        var header = Columns(-1, 0);
        var project = Label("当前重点", 15, Secondary);
        project.ToolTip = project.Text;
        Put(header, project);
        Put(header, SwitchView(true), 1);
        page.Children.Add(Spaced(header, 0, 0, 0, Space(12, 20)));

        // 只把一件事项放到首屏中央。已暂停的批次与费用提醒保留独立入口。
        var live = _data.Jobs.Where(j => j.IsLive).ToArray();
        var choice = _data.Pending.FirstOrDefault(p => p.Label == "待选画风")
            ?? _data.Pending.FirstOrDefault(p => p.Label is "原件待核对" or "超预算")
            ?? _data.Pending.FirstOrDefault(p => p.Category == "待讨论与确认");
        var current = live.FirstOrDefault(j => j.State == "active" &&
            (j.Latest.Length == 0 || Field(j.Latest[0], "phase") is "working" or "review")) ?? live.FirstOrDefault();
        if (choice == null && current == null) choice = _data.Pending.FirstOrDefault();
        string? focus = choice?.Ref ?? current?.Id;
        if (choice != null || current != null)
            page.Children.Add(Spotlight(choice, current));
        else page.Children.Add(LatestResult(new()) ?? Quiet());

        var rest = live.Where(j => j.Id != focus).ToArray();
        var pending = _data.Pending.Where(p => p.Ref != focus).ToArray();
        if (rest.Length == 0 && pending.Length == 0) return page;
        var section = Columns(-1, 0);
        Put(section, Label(rest.Length > 0 ? "其他进展" : "待处理", 13, Secondary));
        if (rest.Length > 0) Put(section, More("全部任务", "home.tasks", () => OpenList(_ctx, "tasks")), 1);
        page.Children.Add(Spaced(section, 2, Space(18, 32), 0, Space(6, 12)));
        var list = new StackPanel();
        foreach (var job in rest.Take(pending.Length > 0 ? 2 : 3))
        {
            if (list.Children.Count > 0) list.Children.Add(Rule());
            list.Children.Add(OneLine(job.Label, job.Title, job.Tone, "home.live." + job.Id,
                () => _ctx.Go("task/" + job.Id), Join(job.Id, job.Owner, job.Summary)));
        }
        if (pending.Length > 0)
        {
            if (list.Children.Count > 0) list.Children.Add(Rule());
            int fees = pending.Count(p => p.Label is "扣款待核对" or "超预算");
            bool paused = pending.All(p => p.Category == "已暂停");
            string title = paused ? $"{pending.Length} 项工作已暂停" : $"还有 {pending.Length} 项待处理";
            list.Children.Add(OneLine(fees > 0 ? $"{fees} 项待核账" : "查看", title, "orange", "home.pending",
                () => OpenList(_ctx, "tasks/waiting"), "查看待处理事项和各项原因"));
        }
        var holder = Ui.Panel(list, 0);
        holder.Padding = new Thickness(Space(10, 22), 0, Space(10, 22), 0);
        page.Children.Add(holder);
        return page;
    }

    private Border Spotlight(ShellPending? issue, ShellJob? job)
    {
        bool choose = issue?.Label == "待选画风";
        string title = issue?.Title ?? job!.Title;
        string label = issue?.Label ?? job!.Label;
        string button = choose ? "查看试稿" : issue?.ArtStage == "tripo" ? "核对积分" :
            issue?.Route.StartsWith("record/", StringComparison.Ordinal) == true ? "查看讨论" :
            issue != null ? "查看详情" : job!.State == "review" ? "查看送审材料" : "查看进展";
        string note = issue?.Summary ?? (job!.Latest.FirstOrDefault() is { } report ? Field(report, "text") : job.Summary);
        if (choose) note = "试稿和独立评审意见已齐，可以并排看图选方向。";
        var panel = new StackPanel();
        panel.Children.Add(Ui.Badge(label, issue?.Tone ?? job!.Tone));
        var heading = Prose(title, 24, Ink, 2);
        heading.FontWeight = FontWeights.SemiBold;
        heading.LineHeight = Math.Ceiling(heading.FontSize * 1.4);
        heading.MaxHeight = 2 * heading.LineHeight;
        heading.ToolTip = title;
        panel.Children.Add(Spaced(heading, top: Space(9, 15)));
        if (!string.IsNullOrWhiteSpace(note))
        {
            var text = Prose(note.ReplaceLineEndings(" "), 13, Secondary, 2);
            text.ToolTip = note;
            panel.Children.Add(Spaced(text, top: Space(6, 10)));
        }
        var go = Ui.Button(button, () =>
        {
            if (issue != null) issue.Open(_ctx);
            else _ctx.Go("task/" + job!.Id);
        }, "arrow", true);
        go.Padding = new Thickness(18, 10, 18, 10);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(go, Join(button, title));
        AutomationProperties.SetAutomationId(go, issue != null ? "home.issue." + issue.Ref : "home.live." + job!.Id);
        panel.Children.Add(Spaced(go, top: Space(15, 24)));
        return Ui.Panel(panel, Space(20, 34));
    }

    private static Button OneLine(string status, string name, string tone, string id, Action open, string hint)
    {
        var line = Columns(-1, 0, 24);
        Put(line, Spaced(Label(name.ReplaceLineEndings(" "), 13), right: 16));
        Put(line, Label(status, 12, Tone(tone).Fore), 1);
        Put(line, Spaced(Ui.Icon("next", 13, Muted), 11), 2);
        var button = Click(line, Join(status, name), open, hint);
        button.Padding = new Thickness(6, Space(11, 19), 6, Space(11, 19));
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }
}
