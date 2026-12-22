using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private readonly List<(JsonObject Report, Grid Badge)> currentReports = [];
    private string PanelPosition => "y." + section + (section switch
    {
        Section.Detail => step.ToString(CultureInfo.InvariantCulture),
        Section.Proofs => batch.ToString(CultureInfo.InvariantCulture),
        Section.Art => "." + S(stages[artIndex], "id"),
        _ => ""
    });
    private bool restoring;

    private void BuildPanel()
    {
        var title = new DockPanel();
        var close = IconButton("x", "收起详情，返回流程图  Esc", CloseDetails);
        close.Margin = new Thickness(12, 0, 0, 0);
        AutomationProperties.SetAutomationId(close, "flow-close-detail");
        Dock(title, close, System.Windows.Controls.Dock.Right);
        if (ArtGraph)
        {
            var stage = nodes[artIndex];
            var number = StepNumber(artIndex);
            number.Margin = new Thickness(0, 0, 9, 0);
            Dock(title, number, System.Windows.Controls.Dock.Left);
            Dock(title, Ui.Badge(stage.Tag, stage.Tone), System.Windows.Controls.Dock.Right);
            var label = Label(stage.Title, 16, Ink, true);
            label.ToolTip = stage.Title;
            title.Children.Add(label);
            AutomationProperties.SetAutomationId(panelScroll, "art-detail-" + S(stages[artIndex], "id"));
        }
        else if (section == Section.Detail && step >= 0)
        {
            var number = StepNumber(step);
            number.Margin = new Thickness(0, 0, 11, 0);
            Dock(title, number, System.Windows.Controls.Dock.Left);
            if (S(steps[step], "action") == "review" && steps.Count(s => S(s, "action") == "review") > 1)
            {
                Dock(title, Ui.Badge(BatchLabel(step), "violet"), System.Windows.Controls.Dock.Right);
            }
            title.Children.Add(Label(ActionTitle(steps[step]), 18, Ink, true));
        }
        else if (section != Section.Detail)
        {
            var node = nodes.First(n => IsPicked(n));
            var tile = Tile(node.Icon, node.Tone, 34);
            tile.Margin = new Thickness(0, 0, 11, 0);
            Dock(title, tile, System.Windows.Controls.Dock.Left);
            string scope = section == Section.Proofs ? BatchLabel(batch) : "整项任务";
            Dock(title, Label(Join(scope, node.Tag), 12, Muted), System.Windows.Controls.Dock.Right);
            title.Children.Add(Label(node.Title, 18, Ink, true));
        }
        else title.Children.Add(Label("任务流程", 18, Ink, true));
        Replace(panelHeader, TitleStrip(title));

        var body = new StackPanel { Margin = new Thickness(23, 20, 23, 25) };
        // Let the page stretch, but keep paragraphs readable on maximized windows.
        var page = new Grid();
        ColumnsOf(page, Star);
        page.ColumnDefinitions[0].MaxWidth = 836;
        Place(page, body);
        currentReports.Clear();
        switch (section)
        {
            case Section.Detail: Details(body); break;
            case Section.Team: Team(body); break;
            case Section.Reports: Reports(body); break;
            case Section.Proofs: Proofs(body, batch < 0 ? task : steps[batch]); break;
            case Section.Records: Records(body); break;
            case Section.Art: ArtDetails(body, stages[artIndex]); break;
        }
        restoring = true;
        panelScroll.Content = page;
        double.TryParse(Get(PanelPosition), CultureInfo.InvariantCulture, out double at);
        panelScroll.Dispatcher.InvokeAsync(() =>
        {
            if (panelScroll.Content != page) return;
            panelScroll.ScrollToVerticalOffset(at);
            restoring = false;
        }, DispatcherPriority.Loaded);
    }

    private static void Add(StackPanel body, FrameworkElement child, int gap = 10)
    {
        child.Margin = new Thickness(0, 0, 0, gap);
        body.Children.Add(child);
    }

    private static void Heading(StackPanel body, string text, string icon, int? count = null)
    {
        var title = Label(text, 14, Ink, true);
        title.Margin = new Thickness(7, 0, 7, 0);
        var row = Row(Glyph(icon, 16, Accent), title);
        if (count != null)
            row.Children.Add(Box(Label(count.Value.ToString(CultureInfo.InvariantCulture), 12, Sub), "#EFF4F4", 5, new Thickness(6, 1, 6, 1)));
        Add(body, row, 8);
    }

    private static void Block(StackPanel body, string title, string value, string icon)
    {
        if (value.Length == 0) return;
        Heading(body, title, icon);
        Add(body, Body(value, 14), 21);
    }

    private static void DecisionText(StackPanel body, string title, JsonObject item, string field)
    {
        string text = S(item, field);
        if (text.Length == 0) return;
        var (icon, tone) = Stage(S(item, "action"));
        var heading = Label(title, 15, Ink, true);
        heading.Margin = new Thickness(9, 0, 0, 0);
        var card = new StackPanel();
        Add(card, Row(Tile(icon, tone, 28), heading), 10);
        card.Children.Add(Body(text, 15, Ink));
        var block = Box(card, Pale, 10, new Thickness(16));
        block.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(block);
    }

    private static void Rule(StackPanel body) => Add(body, new Border { Height = 1, Background = Ui.Brush(Line) }, 17);

    private static void Blank(StackPanel body, string title, string note, string icon)
    {
        var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 50, 8, 0) };
        var image = Tile(icon, "green", 42);
        image.HorizontalAlignment = HorizontalAlignment.Center;
        Add(empty, image, 15);
        var caption = Body(title, 14, Ink, true);
        caption.TextAlignment = TextAlignment.Center;
        Add(empty, caption, 6);
        var tip = Body(note, 13, Muted);
        tip.TextAlignment = TextAlignment.Center;
        Add(empty, tip);
        body.Children.Add(empty);
    }

    private static Button More(string title, string icon, Action action)
    {
        var line = new DockPanel();
        var pic = Glyph(icon, 16, Accent);
        pic.Margin = new Thickness(0, 0, 7, 0);
        Dock(line, pic, System.Windows.Controls.Dock.Left);
        Dock(line, Glyph("next", 15, Accent), System.Windows.Controls.Dock.Right);
        line.Children.Add(Label(title, 13, Accent, true));
        var b = Link(line, title, action, new Thickness(10, 9, 10, 9));
        b.Background = Ui.Brush("#F0F8F5");
        return b;
    }

    private Expander Fold(string key, string title, FrameworkElement child)
    {
        var expander = new Expander { Header = Label(title, 13, Sub, true), Content = child, IsExpanded = Get(key) == "1",
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        expander.Expanded += (_, _) => Set(key, "1");
        expander.Collapsed += (_, _) => Set(key, "");
        return expander;
    }

    private static void Fact(StackPanel body, string name, string value, string icon)
    {
        var line = new DockPanel();
        var key = Label(name, 13, Muted);
        key.Margin = new Thickness(8, 0, 14, 0);
        key.MinWidth = Ui.Size(13) * 4;
        var heading = Row(Glyph(icon, 16, Muted), key);
        heading.VerticalAlignment = VerticalAlignment.Top;
        heading.Margin = new Thickness(0, 2, 0, 0);
        Dock(line, heading, System.Windows.Controls.Dock.Left);
        line.Children.Add(Body(First(value, "未记录"), 14, Ink));
        Add(body, line, 12);
    }

    private void Details(StackPanel body)
    {
        if (step < 0)
        {
            Blank(body, "尚无任务流转记录", "可在整项任务资料中查看分工、回报、证据和关联记录。", "history");
            return;
        }

        // Only creation and start use immutable fields from the task definition.
        // The projected task result can belong to a different review round.
        var item = steps[step];
        string action = S(item, "action");
        string timeLabel = action switch
        {
            "new" => "创建时间", "start" => "开始时间", "review" => "送审时间",
            "approve" => "复核时间", "rework" => "退回时间", "block" => "暂停时间",
            "resume" => "恢复时间", "cancel" => "取消时间", _ => "记录时间"
        };
        Fact(body, timeLabel, Time(item), "clock");
        switch (action)
        {
            case "new":
                Rule(body);
                TaskDefinition(body);
                break;
            case "start":
                Fact(body, "主责", Field("owner"), "user");
                break;
            case "review":
                Rule(body);
                Block(body, "实际改动", S(item, "changes"), "changes");
                Block(body, "遗留风险", S(item, "risk"), "alert");
                Heading(body, "本次送审证据", "proof", Values(item, "evidence").Length);
                Proofs(body, item);
                break;
            case "approve":
            case "rework":
                Fact(body, "复核人", S(item, "reviewer"), "user");
                DecisionText(body, action == "approve" ? "复核结论" : "退回意见", item, "verdict");
                break;
            case "block":
            case "cancel":
                DecisionText(body, action == "block" ? "暂停原因" : "取消原因", item, "reason");
                break;
            // A resume event records only its time. It cannot supply an intervening report.
        }
    }

    private void TaskDefinition(StackPanel body)
    {
        Block(body, "交付目标", Field("goal"), "target");
        var criteria = Values(task, "accept");
        Heading(body, "验收条件", "tasks", criteria.Length);
        for (int i = 0; i < criteria.Length; i++)
        {
            var line = new DockPanel();
            var index = Box(Label((i + 1).ToString(CultureInfo.InvariantCulture), 12, Accent, true),
                Mint, 6, new Thickness(6, 2, 6, 2));
            index.VerticalAlignment = VerticalAlignment.Top;
            index.Margin = new Thickness(0, 0, 9, 0);
            Dock(line, index, System.Windows.Controls.Dock.Left);
            line.Children.Add(Body(criteria[i], 14));
            Add(body, line);
        }
        Rule(body);
        Heading(body, "写入范围", "file");
        foreach (string path in Values(task, "scope"))
            Add(body, Box(Body(path, 13), Pale, 6, new Thickness(9, 5, 9, 5)), 7);
        Block(body, "独占资源", First(string.Join("、", Values(task, "resources")), "无"), "lock");
    }

    private void Team(StackPanel body)
    {
        if (!people.Any(p => S(p, "part") == "主责"))
            Block(body, "主责", Field("owner"), "user");
        foreach (var person in people)
        {
            var title = new DockPanel();
            var badge = Ui.Badge(S(person, "part"), S(person, "part") == "主责" ? "green" : "blue");
            badge.Margin = new Thickness(0, 0, 8, 0);
            Dock(title, badge, System.Windows.Controls.Dock.Left);
            Dock(title, Glyph("next", 16, Muted), System.Windows.Controls.Dock.Right);
            title.Children.Add(Label(Role(person), 14, Ink, true));
            var box = new StackPanel();
            Add(box, title, 6);
            if (S(person, "agent").Length > 0) Add(box, Body(S(person, "agent"), 12, Muted), 4);
            if (S(person, "report").Length > 0) Add(box, Body(S(person, "report")), 0);
            Add(body, Link(box, "查看岗位 · " + Role(person), () => ctx.Go("role/" + S(person, "role")), new Thickness(4, 5, 4, 9)));
            Rule(body);
        }
        Add(body, More("查看团队履历", "team", () => ctx.Go("team")));
    }

    private IEnumerable<JsonObject> Latest() =>
        reports.DistinctBy(r => (S(r, "role"), S(r, "agent")));

    private static string Phase(JsonObject report) => S(report, "phase") switch
    {
        "working" => "处理中", "review" => "复核中", "waiting" => "等待中", "paused" => "已暂停",
        "done" => "已交回", _ => "状态未记录"
    };

    private string CurrentState(JsonObject report)
    {
        if (!Live) return Status;
        string phase = S(report, "phase");
        if (phase is "working" or "review" or "waiting"
            && DateTimeOffset.Now - When(report) > TimeSpan.FromMinutes(15))
            return "等待新回报";
        if (Field("status") == "review" && phase == "working") return Status;
        return Phase(report);
    }

    private void CheckFreshness()
    {
        foreach (var (report, holder) in currentReports)
        {
            string label = CurrentState(report);
            if (holder.Tag as string == label) continue;
            holder.Tag = label;
            Replace(holder, Ui.Badge(label, Tone(label)));
        }
    }

    private void ReportCard(StackPanel body, JsonObject report, bool current)
    {
        var lines = new StackPanel();
        var top = new DockPanel();
        if (current)
        {
            var holder = new Grid();
            currentReports.Add((report, holder));
            CheckFreshness();
            Dock(top, holder, System.Windows.Controls.Dock.Right);
        }
        var link = Link(Label(Role(report), 13, Accent, true), "查看岗位 · " + Role(report),
            () => ctx.Go("role/" + S(report, "role")));
        top.Children.Add(link);
        Add(lines, top, 4);
        Add(lines, Body(Join(Time(report), S(report, "agent")), 12, Muted), 6);
        Add(lines, Body(report["text"]?.ToString() ?? ""), 6);
        Add(lines, Body("回报时 · " + Phase(report), 12, Muted), 0);
        Add(body, Box(lines, Pale, 9, new Thickness(12)), 15);
    }

    private void Reports(StackPanel body)
    {
        if (reports.Length == 0)
        {
            Blank(body, "尚无岗位回报", "任务状态与岗位回报分别登记。可在流程中查看任务的流转时间。", "history");
            return;
        }
        var latest = Latest().ToHashSet();
        foreach (var r in reports) ReportCard(body, r, latest.Contains(r));
    }

    private Button RecordLink(JsonObject record)
    {
        var memory = MemoryStatus.For(record);
        string state = S(record, "state");
        string tone = memory?.Tone ?? (Archived(record) ? "gray" : Tone(state));
        var title = new DockPanel();
        Dock(title, Glyph("next", 15, Sub), System.Windows.Controls.Dock.Right);
        string caption = memory?.RowLabel ?? (Archived(record) ? "已归档" : First(state, "未标状态"));
        if (caption != "")
        {
            var badge = Ui.Badge(caption, tone);
            badge.Margin = new Thickness(0, 0, 7, 0);
            Dock(title, badge, System.Windows.Controls.Dock.Left);
        }
        title.Children.Add(Label(Join(Kind(record), S(record, "id")), 12, Sub));
        var stack = new StackPanel();
        Add(stack, title, 7);
        Add(stack, Body(S(record, "title"), 13, Ink, true), 5);
        Add(stack, Body(Join(Time(record, field: "updatedAt"), memory == null && Archived(record) ? state : ""), 12, Muted), 0);
        var link = Link(stack, "查看记录 · " + S(record, "title"), () => ctx.Go("record/" + S(record, "id")), new Thickness(12));
        if (memory is { } status) AutomationProperties.SetItemStatus(link, status.Label);
        link.Background = Ui.Brush(Pale);
        link.BorderBrush = Ui.Brush(Line);
        link.BorderThickness = new Thickness(1);
        return link;
    }

    private void Records(StackPanel body)
    {
        if (records.Length == 0)
            Blank(body, "尚无关联记录", "登记后可在这里查看讨论、决定、变更、迭代与项目记忆。", "related");
        if (outcomes.Length > 0 && !Discuss)
            Add(body, Body("变更记录说明是否采纳。任务完成和变更采纳均不代表已发布。", 12, Muted), 14);
        foreach (var record in outcomes.Concat(records.Except(outcomes)))
            Add(body, RecordLink(record));
    }
}
