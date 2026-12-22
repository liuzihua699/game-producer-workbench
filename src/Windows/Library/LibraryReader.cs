using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class LibraryView
{
    // Include incoming references and indirect iteration tasks, preserving the distinction from direct links.
    private (Dictionary<string, string> Records, Dictionary<string, string> Tasks) Relations(JsonObject row)
    {
        var edges = new Dictionary<string, string>();
        var jobs = Strings(row, "tasks").ToDictionary(id => id, _ => "直接关联");
        string cycle = Field(row, "iteration");
        if (cycle != "") edges.Add(cycle, "所属版本");
        foreach (var item in records.Values.Where(r => Field(r, "iteration") == Id(row)))
        {
            edges.TryAdd(Id(item), "本轮记录");
            if (Kind(row) == "iteration")
                foreach (string id in Strings(item, "tasks")) jobs.TryAdd(id, "经本轮记录关联");
        }
        foreach (string id in Strings(row, "links")) edges.TryAdd(id, "引用");
        foreach (var item in records.Values.Where(r => Strings(r, "links").Contains(Id(row))))
            edges.TryAdd(Id(item), "引用本条");
        return (edges, jobs);
    }

    private FrameworkElement Reader(JsonObject row)
    {
        var (edges, jobs) = Relations(row);
        string id = Id(row), key = id + ".tab";
        var body = new Border();
        var tabs = new WrapPanel();
        var meta = new WrapPanel();
        void Meta(FrameworkElement element) => meta.Children.Add(Margin(element, r: 10, t: 5));
        var memory = MemoryStatus.For(row);
        if (memory is { } status)
        {
            var badge = Badge(status.Label, status.Tone);
            AutomationProperties.SetAutomationId(badge.Child, "library." + id + ".memory-state");
            AutomationProperties.SetItemStatus(badge.Child, status.Label);
            Meta(badge);
        }
        else if (State(row) != "") Meta(Badge(State(row), ToneOf(State(row))));
        if (Yes(row, "maintenance")) Meta(Badge("维护"));
        if (Archived(row) && memory == null) Meta(Badge("已归档"));
        Meta(Label(Join(NameOf(Kind(row)), id, Field(row, "iteration"), Field(row, "version"), Field(row, "area")), 12.5, Quiet));
        if (!Archived(row) && Yes(row, "pinned")) Meta(Icon("pin", 14, Green));
        var title = Paragraph(Title(row), 20, Dark, true);
        title.MaxHeight = title.LineHeight * 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.ToolTip = Title(row);
        var feedback = Feedback(row);
        feedback.Padding = new Thickness(10, 6, 10, 6);
        feedback.VerticalAlignment = VerticalAlignment.Center;
        var header = Stack(title, meta, Margin(Between(tabs, right: feedback), t: 12), Separator());

        void Display(string tab)
        {
            Save(key, tab);
            tabs.Children.Clear();
            void Add(string choice, string label)
            {
                int position = tabs.Children.Count;
                var button = Tab(label, tab == choice, () =>
                {
                    if (choice == tab) return;
                    bool restore = tabs.IsKeyboardFocusWithin;
                    Display(choice);
                    if (restore) tabs.Children[position].Focus();
                });
                AutomationProperties.SetAutomationId(button, "library." + id + "." + choice);
                tabs.Children.Add(Margin(button, r: 19));
            }
            Add("body", "正文");
            Add("links", $"关联与证据  {edges.Count + jobs.Count}");
            Add("history", $"修订历史  {Rows(row, "history").Count()}");
            var content = tab switch
            {
                "history" => History(row),
                "links" => Connections(edges, jobs),
                _ => Contents(row)
            };
            body.Child = Scroll(Margin(content, 0, 18, 12, 18), id + "." + tab);
        }
        Display(Read(key, "body"));
        return Frame(Below(header, body), reading: true);
    }

    private Button Feedback(JsonObject row)
    {
        var b = Ui.Button("复制反馈模板", () => ctx.Copy(
            $"制作人，请核对 {Id(row)}《{Title(row)}》（第 {Field(row, "rev")} 版）。\n" +
            "建议处理【修订、归档或恢复，请保留一项】\n具体意见【请填写】\n原因或依据【请填写】\n" +
            "本次反馈仅针对项目登记，不授权改动游戏或启动任务。"), "copy");
        b.ToolTip = "仅复制模板。请在主会话补充意见并发送给制作人。";
        return b;
    }

    private static StackPanel Section(string heading, string value) => Margin(
        Stack(Label(heading, 14, Dark, true), Margin(Paragraph(value, 13.5), t: 8)), b: 19);

    private FrameworkElement Contents(JsonObject row)
    {
        var content = new StackPanel();
        var role = Field(row, "role");
        string owner = Owner(role);
        var memory = MemoryStatus.For(row);
        if (memory is { } status)
        {
            string scope = status == MemoryStatus.Active
                ? role == "project" ? "所有岗位共享" : $"仅供{owner}使用"
                : role == "project" ? "项目公共记忆" : $"{owner}专属记忆";
            string impact = status == MemoryStatus.Active
                ? "已列入完整交接。常用摘要只列置顶和近期记忆。"
                : status == MemoryStatus.Pending ? "确认后才会列入交接摘要。" : "仅供回看，不列入交接摘要。";
            string color = Tone(status.Tone).Fore;
            string icon = status == MemoryStatus.Active ? "check" : status == MemoryStatus.Pending ? "clock" : "archive";
            var line = Paragraph(scope + "，" + impact, 13, color, true);
            AutomationProperties.SetAutomationId(line, "library." + Id(row) + ".memory-scope");
            content.Children.Add(Margin(Between(line, Margin(Icon(icon, 16, color), r: 8)), b: 14));
        }
        if (Title(row).Length > 45) content.Children.Add(Section("完整标题", Title(row)));

        if (Kind(row) == "change" || Field(row, "before") != "" || Field(row, "after") != "")
            content.Children.Add(Margin(Compare("改动前", Or(Field(row, "before")), "改动后", Or(Field(row, "after"))), b: 19));
        var heading = Kind(row) switch
        {
            "iteration" => "本轮目标与范围", "discussion" => "讨论内容", "decision" => "决定内容",
            "memory" => "记忆内容", _ => "改动说明"
        };
        content.Children.Add(Section(heading, Field(row, "body")));
        if (Field(row, "reason") != "") content.Children.Add(Section("原因", Field(row, "reason")));
        if (Field(row, "outcome") != "") content.Children.Add(Section("结论与后续", Field(row, "outcome")));

        string key = Id(row) + ".facts";
        var facts = new StackPanel();
        FrameworkElement ownerValue = roles.ContainsKey(role) ?
            Link(owner, () => ctx.Go("role/" + role), "user") : Paragraph(Or(owner));
        facts.Children.Add(Fact(memory != null ? "归属" : "责任人", ownerValue));
        facts.Children.Add(Fact("来源", Paragraph(Or(Field(row, "source")))));
        foreach (var (field, label) in new[] { ("date", "业务日期"), ("author", "登记人") })
            if (Field(row, field) != "") facts.Children.Add(Fact(label, Paragraph(Field(row, field))));
        facts.Children.Add(Fact("首次登记", Paragraph(Stamp(row, "createdAt"))));
        facts.Children.Add(Fact("最近修订", Paragraph(Stamp(row))));
        var toggle = ActionButton(new Border(), "来源与登记信息", () => Save(key, Read(key) == "open" ? "" : "open"));
        toggle.Click += (_, _) => Reveal();
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.Padding = new Thickness(2, 10, 10, 10);
        AutomationProperties.SetAutomationId(toggle, "library." + key);
        void Reveal()
        {
            bool open = Read(key) == "open";
            facts.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggle.Content = Horizontal(Icon(open ? "down" : "next", 14, Green),
                Margin(Label("来源与登记信息", 13, Green, true), 8));
            AutomationProperties.SetItemStatus(toggle, open ? "已展开" : "已收起");
        }
        Reveal();
        content.Children.Add(Separator());
        content.Children.Add(toggle);
        content.Children.Add(facts);
        return content;
    }

    private static DockPanel Fact(string caption, FrameworkElement value) =>
        Margin(Between(value, new Border { Child = Label(caption, 12.5, Quiet), Width = Math.Ceiling(Ui.Size(12.5) * 5.3) }), t: 7);

    private static FrameworkElement Compare(string oldLabel, string before, string newLabel, string after)
    {
        static Border Part(string name, string text, bool latest) => new()
        {
            Background = Brush(latest ? "#EFF9F5" : "#F5F7F9"), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 13),
            Child = Stack(Label(name, 13, latest ? Green : Body, true), Margin(Paragraph(text), t: 6))
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var second = Part(newLabel, after, true);
        grid.Children.Add(Part(oldLabel, before, false));
        grid.Children.Add(second);
        grid.SizeChanged += (_, e) =>
        {
            bool wide = e.NewSize.Width > Ui.Size(13) * 36;
            grid.ColumnDefinitions[1].Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetColumn(second, wide ? 1 : 0);
            Grid.SetRow(second, wide ? 0 : 1);
            second.Margin = wide ? new Thickness(10, 0, 0, 0) : new Thickness(0, 8, 0, 0);
        };
        return grid;
    }

    private StackPanel Connections(Dictionary<string, string> links, Dictionary<string, string> jobs)
    {
        var panel = new StackPanel();
        if (jobs.Count > 0)
        {
            panel.Children.Add(Margin(Label($"任务与证据  {jobs.Count}", 14, Dark, true), b: 5));
            foreach (var (id, relation) in jobs)
            {
                if (!tasks.TryGetValue(id, out var task)) { panel.Children.Add(Missing(id)); continue; }
                string state = Field(task, "status") switch
                {
                    "queued" => Field(task, "milestone").Contains("讨论") ? "待讨论" : "待派单",
                    "active" => "进行中", "review" => "待复核", "done" => "已完成",
                    "blocked" => "已暂停", "cancelled" => "已取消", _ => "状态未登记"
                };
                var evidence = EvidenceSummary.For(task);
                var note = Join(Yes(task, "maintenance") ? "维护" : "", id, state, Field(task, "owner"), relation, evidence);
                panel.Children.Add(Jump("tasks", Title(task), note, "task/" + id));
            }
        }
        if (links.Count > 0)
        {
            panel.Children.Add(Margin(Label($"关联记录  {links.Count}", 14, Dark, true), t: jobs.Count > 0 ? 17 : 0, b: 5));
            foreach (var (id, relation) in links)
                panel.Children.Add(records.TryGetValue(id, out var row) ? Reference(row, relation) : Missing(id));
        }
        if (links.Count + jobs.Count == 0) panel.Children.Add(Empty("尚无关联", "暂未关联任务或其他记录。"));
        return panel;
    }

    private static TextBlock Missing(string id) => Margin(Paragraph(id + "  ·  暂时无法读取", 13, Quiet), t: 7, b: 7);

    private Button Reference(JsonObject item, string relation)
    {
        var memory = MemoryStatus.For(item);
        string note = Join(Yes(item, "maintenance") ? "维护" : "", Id(item), relation,
            memory == null ? State(item) : Owner(Field(item, "role")),
            memory == null && Archived(item) ? "已归档" : "");
        return Jump(Kind(item), Title(item), note, "record/" + Id(item), memory);
    }

    private Button Jump(string glyph, string title, string note, string route, MemoryStatus? memory = null)
    {
        FrameworkElement heading = Paragraph(title, 13.5, Dark, true);
        if (memory is { RowLabel.Length: > 0 } status)
            heading = Between(heading, right: Margin(Badge(status.Label, status.Tone), 8));
        var text = Stack(heading, Margin(Paragraph(note, 12, Quiet), t: 3));
        var button = ActionButton(Between(text, Margin(Tile(glyph), r: 11), Margin(Icon("next", 14, Quiet), 8)),
            Join(note, title), () => ctx.Go(route));
        button.Padding = new Thickness(5, 9, 6, 9);
        AutomationProperties.SetAutomationId(button, "library.go." + route);
        if (memory is { } state) AutomationProperties.SetItemStatus(button, state.Label);
        return button;
    }
}

// The service can also return "missing" for out-of-scope or unsupported files.
// Only "changed" confirms a mismatch against the registered original.
internal static class EvidenceSummary
{
    internal static string For(JsonObject task)
    {
        int count = (task["evidence"] as JsonArray)?.Count ?? 0;
        if (count == 0) return "暂无证据";
        var statuses = (task["evidenceStatus"] as JsonArray)?.Select(value => value?.ToString()).Take(count).ToArray() ?? [];
        int changed = statuses.Count(value => value == "changed");
        int unavailable = count - changed - statuses.Count(value => value == "ok");
        string text = $"{count} 份证据";
        if (changed > 0) text += $"，{changed} 份内容已变";
        if (unavailable > 0) text += $"，{unavailable} 份暂不可预览";
        return text;
    }
}
