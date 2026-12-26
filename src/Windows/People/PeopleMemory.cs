using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameProducerWorkbench;

internal sealed partial class PeopleView
{
    private FrameworkElement Memory()
    {
        if (_ctx.Id != "" && !_names.ContainsKey(_ctx.Id)) return Missing("找不到这个记忆范围");
        var all = Records().Where(r => Field(r, "kind") == "memory" && !Flag(r, "maintenance")).ToArray();
        static bool InScope(JsonObject record, string id)
        {
            var role = Field(record, "role");
            return id == "" || (id == "roles" ? role is not ("project" or "producer") : role == id);
        }
        var scopes = new List<(string Id, string Caption)>
        {
            ("", "全部记忆"), ("project", "项目公共"), ("producer", "制作人"), ("roles", "专业岗位")
        };
        scopes.AddRange(_roles.Select(r => Field(r, "id")).Where(id => id != "producer")
            .Select(id => (id, Name(id))));
        var host = new Border();
        void Choose(string id)
        {
            var route = "memory";
            if (id is "" or "roles") _ctx.Memory["people.memory.specialists"] = id;
            else route += "/" + id;
            _ctx.Memory["people." + route + ".brief"] = "no";
            _ctx.Memory["people." + route + ".target"] = id is "" or "roles" ? "project" : id;
            if (_ctx.Route != route) _ctx.Go(route);
            else if (_ctx.Id == "") Show(id);
        }

        void Show(string scope)
        {
            var selector = Choice("memory-scope", "记忆归属", 156, scopes, scope, Choose);
            var entries = all.Where(r => InScope(r, scope)).ToArray();
            host.Child = WithBrief(scope is "" or "roles" ? "project" : scope,
                show => MemoryList(entries, scope, selector, show));
        }
        Show(_ctx.Id != "" ? _ctx.Id : Get("specialists") == "roles" ? "roles" : "");
        return host;
    }

    private FrameworkElement MemoryList(JsonObject[] records, string scope, ComboBox selector, Button brief)
    {
        bool specific = scope is not ("" or "roles" or "project");
        var entries = records.Select(row => (Row: row, Status: MemoryStatus.Read(row))).ToArray();
        var states = new List<(string Id, string Caption)>
        {
            ("current", "未归档"), ("active", "生效中"), ("pending", "待确认"),
            ("archived", "已归档"), ("all", "全部含归档")
        };
        if (entries.Any(entry => entry.Status.Other)) states.Add(("other", "其他未生效"));
        var content = new StackPanel();
        var scroll = Scroll(content, "memory-scroll");
        var count = Named(Label("", 12, Muted), "memory-count", "记忆数量");
        Action? redraw = null;
        var state = Choice("memory-state", "记忆状态", 144, states, Get("state"),
            value => { Save("state", value); redraw?.Invoke(); });
        var search = Search("搜索记忆", "查找记忆或编号", 360, () => redraw?.Invoke(), out var field);
        Button clear = null!;
        clear = Named(Ui.Button("清除筛选", Reset), "clear-filters", "清除筛选");

        // 搜索框移到第二行时复用原控件，保留输入法中尚未提交的文字。
        var bar = Columns(0, -1, 0);
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var query = Columns(-1, 0);
        query.ColumnDefinitions[0].MaxWidth = 360;
        Put(query, search);
        Put(query, Gap(clear, 10), 1);
        Put(bar, Horizontal(selector, Gap(state, 10)));
        Put(bar, query, 1);
        Put(bar, Gap(brief, 10), 2);
        bar.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 560 + Ui.Size(13) * 18;
            Grid.SetRow(query, narrow ? 1 : 0);
            Grid.SetColumn(query, narrow ? 0 : 1);
            Grid.SetColumnSpan(query, narrow ? 3 : 1);
            query.Margin = new Thickness(narrow ? 0 : 10, narrow ? 10 : 0, 0, 0);
        };

        void Reset()
        {
            redraw = null;
            state.SelectedIndex = 0;
            field.Clear();
            redraw = Draw;
            Draw();
            field.Focus();
        }

        var head = new StackPanel();
        head.Children.Add(bar);
        head.Children.Add(Gap(count, 4, Ui.Space(10, 16), 4, Ui.Space(10, 16)));
        head.Children.Add(Rule());
        redraw = Draw;
        Draw();
        return Below(head, scroll);

        void Draw()
        {
            clear.Visibility = state.SelectedIndex > 0 || field.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
            string filter = states[state.SelectedIndex].Id;
            bool Include(MemoryStatus status) => filter switch
            {
                "active" => status == MemoryStatus.Active,
                "pending" => status == MemoryStatus.Pending,
                "archived" => status == MemoryStatus.Archived,
                "all" => true,
                "other" => status.Other,
                _ => status != MemoryStatus.Archived
            };
            var words = Terms(field.Text);
            content.Children.Clear();
            int active = 0, pending = 0, archived = 0, other = 0;
            var buttons = new List<Button>();
            foreach (var (record, status) in entries)
            {
                if (!Include(status)) continue;
                if (words.Length > 0 && !Match(words, Name(Field(record, "role")) + " " + Corpus(record, status))) continue;
                var button = MemoryLine(record, status);
                int index = buttons.Count;
                button.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key is not Key.Up and not Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
                    buttons[Math.Clamp(index + (e.Key == Key.Up ? -1 : 1), 0, buttons.Count - 1)].Focus();
                    e.Handled = true;
                };
                buttons.Add(button);
                content.Children.Add(button);
                content.Children.Add(Rule());
                if (status == MemoryStatus.Active) active++;
                else if (status == MemoryStatus.Pending) pending++;
                else if (status == MemoryStatus.Archived) archived++;
                else other++;
            }
            int total = active + pending + archived + other;
            var counts = new List<string>();
            if (active > 0) counts.Add($"{active} 条生效中");
            if (pending > 0) counts.Add($"{pending} 条待确认");
            if (archived > 0) counts.Add($"{archived} 条已归档");
            if (other > 0) counts.Add($"{other} 条其他未生效");
            count.Text = counts.Count == 1 ? counts[0] : string.Join("  ·  ", counts.Prepend($"共 {total} 条"));
            AutomationProperties.SetName(count, count.Text);
            if (total == 0)
            {
                if (clear.Visibility == Visibility.Visible)
                    content.Children.Add(Empty("没有符合条件的记忆", "可以切换记忆状态，或换一个关键词。", Reset));
                else if (specific)
                    content.Children.Add(Empty(Name(scope) + "暂无专属记忆", "点上方「查看交接摘要」可读公共约定和任务交接。"));
                else content.Children.Add(Empty("这个范围还没有未归档的记忆", "可切换归属，或选择「已归档」查看以前的记忆。"));
            }
            scroll.ScrollToTop();
        }
    }

    private Button MemoryLine(JsonObject record, MemoryStatus status)
    {
        string id = Field(record, "id"), title = Field(record, "title");
        string owner = Name(Field(record, "role")), area = Field(record, "area");
        bool pinned = Flag(record, "pinned") && status != MemoryStatus.Archived;
        var marker = new Border { Width = 16, Child = pinned ? Ui.Icon("pin", 15, Green) : null };
        var facts = Horizontal();
        if (status.RowLabel != "") facts.Children.Add(Gap(Ui.Badge(status.RowLabel, status.Tone), r: 14));
        var person = ShellView.ListField(owner, 7, Body);
        var scope = ShellView.ListField(area, 5.4);
        person.MaxWidth = scope.MaxWidth = Ui.Size(12) * 8;
        facts.Children.Add(Gap(person, r: Ui.Space(4, 12)));
        facts.Children.Add(Gap(scope, r: Ui.Space(4, 12)));
        facts.Children.Add(ShellView.ListField(id, 6.2));
        facts.Children.Add(Ui.Icon("next", 14, Muted));
        var row = ShellView.ListRow(title, marker, facts, pinned);
        var button = Click(row, "record-" + id, $"查看 {id} {title} 的详情和修订", () => _ctx.Go("record/" + id));
        button.Padding = new Thickness(10, Ui.Space(9, 17), 12, Ui.Space(9, 17));
        button.ToolTip = title + "\n" + OverviewData.Join(owner, area, id, status.Label, pinned ? "置顶" : "");
        AutomationProperties.SetItemStatus(button, status.Label);
        AutomationProperties.SetHelpText(button, OverviewData.Join(owner, area, pinned ? "置顶" : ""));
        return button;
    }

    private FrameworkElement RecordRow(JsonObject record, string fromRole)
    {
        string id = Field(record, "id"), title = Field(record, "title"), scope = Field(record, "role");
        bool archive = Flag(record, "archived") || Flag(record, "maintenance");
        var content = new StackPanel();
        var headline = Columns(0, -1, 0);
        if (Flag(record, "pinned") && !archive) Put(headline, Gap(Ui.Icon("pin", 14, Green), r: 8));
        Put(headline, Gap(Prose(title, 15, Ink, bold: true), r: 9), 1);
        string state = Field(record, "state");
        var tone = state switch
        {
            "已采用" or "已采纳" or "已确认" => "green",
            "候选" or "未采纳" or "待确认" => "orange",
            "已撤回" => "red",
            _ => "gray"
        };
        if (state != "") Put(headline, Ui.Badge(state, tone), 2);
        content.Children.Add(headline);
        var kind = Kind(record) + (fromRole == scope ? " · 本岗位负责" : " · 经任务关联");
        var note = (Flag(record, "maintenance") ? "维护  ·  " : "") + id + "  ·  " + kind;
        if (archive) note += "  ·  已归档";
        if (Field(record, "area") != "") note += "  ·  " + Field(record, "area");
        content.Children.Add(Gap(Prose(note, 12, Muted), t: Ui.Space(4, 9)));
        var button = Click(content, "record-" + id, $"查看 {id} {title} 的详情和修订", () => _ctx.Go("record/" + id));
        button.Padding = new Thickness(10, Ui.Space(12, 19), 12, Ui.Space(12, 19));
        return button;
    }
}
