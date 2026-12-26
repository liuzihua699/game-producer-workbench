using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class ShellList
{
    private bool _showStatus = true;

    private Grid TaskColumns()
    {
        var row = Columns(0, -1, 0, 0, 0);
        // 各行共同测量，标题获得剩余宽度。表头和内容随同一滚动容器缩放。
        row.ColumnDefinitions[0].SharedSizeGroup = "Status";
        row.ColumnDefinitions[2].SharedSizeGroup = "Owner";
        row.ColumnDefinitions[3].SharedSizeGroup = "Number";
        row.ColumnDefinitions[4].SharedSizeGroup = "Updated";
        return row;
    }

    private void ColumnTitles()
    {
        var row = TaskColumns();
        if (_showStatus) Put(row, Label("状态", 12, Muted));
        Put(row, Label(_waiting ? "待处理事项" : "任务", 12, Muted), 1);
        Put(row, Label(_waiting ? "相关人员" : "主责", 12, Muted), 2);
        Put(row, Label("编号", 12, Muted), 3);
        Put(row, Label("最近更新", 12, Muted), 4).TextAlignment = TextAlignment.Right;
        _table.Children.Add(Spaced(row, 10, 10, 15, 10));
        _table.Children.Add(Rule());
    }

    private Grid TaskInfo(string title, string summary, string label, string tone, string owner,
        string id, DateTimeOffset at)
    {
        var heading = TaskColumns();
        heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (_showStatus) Put(heading, Spaced(ListField(label, 3.5, Tone(tone).Fore), right: 18));
        var name = Label(title.ReplaceLineEndings(" "), 14, Ink);
        Put(heading, Spaced(name, right: 16), 1);
        var person = ListField(owner, 6, Secondary);
        person.MaxWidth = Ui.Size(12) * 8;
        Put(heading, Spaced(person, right: 20), 2);
        Put(heading, Spaced(ListField(id, 5.5), right: 16), 3);
        Put(heading, ListTime(at), 4);
        if (summary != "" && summary != title)
        {
            var note = Label(summary.ReplaceLineEndings(" "), 12.5, Muted);
            Put(heading, Spaced(note, top: Ui.Space(5, 11)), 1, 1);
            Grid.SetColumnSpan(note, 4);
        }
        return heading;
    }

    private Button TaskLine(ShellJob job)
    {
        string owner = OwnerOf(job);
        if (owner.Length == 0) owner = "未登记";
        string warning = !job.IsLive ? "" : job.Latest.Length == 0 ? "暂无回报" :
            Step(job, job.Latest[0]) == "等待新回报" ? "等待新回报" :
            job.Latest.Any(report => Step(job, report) == "等待新回报") ? "部分岗位等待新回报" : "";
        string title = FlowPage.HasArt(job.Row) ? "美术 · " + job.Title : job.Title;
        var row = TaskInfo(title, "", job.ListLabel, job.ListTone, owner, job.Id, job.At);
        var lines = TaskDetails(job).ToArray();
        string preview = string.Join("\n", lines.Select(d => OverviewData.Join(d.Who, d.Text)));
        if (ShowDetails && lines.Length != 0)
        {
            var details = new StackPanel();
            foreach (var (who, text) in lines)
            {
                var line = Columns(Ui.Size(12) * 10.5, -1);
                var caption = Prose(who, 12, Muted);
                caption.VerticalAlignment = VerticalAlignment.Top;
                Put(line, Spaced(caption, right: 12));
                Put(line, Prose(text, 12.5, Secondary), 1);
                details.Children.Add(Spaced(line, top: Ui.Space(4, 8)));
            }
            Put(row, details, 1, 1);
            Grid.SetColumnSpan(details, 4);
        }
        string tip = $"{job.Id}  {title}\n" + OverviewData.Join(job.ListLabel, "主责 " + owner, job.Stage, Full(job.At))
            + "\n" + OverviewData.Join(warning, job.Summary) + (ShowDetails ? "" : "\n" + preview);
        var button = Click(row, job.Id + " " + title + " " + job.ListLabel + " " + owner,
            () => _context.Go("task/" + job.Id), tip);
        button.Padding = new Thickness(10, _compact == true ? Ui.Space(11, 17) : Ui.Space(14, 22), 15, _compact == true ? Ui.Space(11, 17) : Ui.Space(14, 22));
        AutomationProperties.SetHelpText(button, OverviewData.Join(Full(job.At), warning, job.Summary, preview));
        AutomationProperties.SetItemStatus(button, job.ListLabel);
        AutomationProperties.SetAutomationId(button, "task-row-" + job.Id);
        return button;
    }

    // 每张任务单独保留。同一任务中按岗位和代理区分最新进展，过往回报留在任务详情。
    private IEnumerable<(string Who, string Text)> TaskDetails(ShellJob job)
    {
        var goal = Field(job.Row, "goal");
        var notes = new HashSet<(string Who, string Text)>();
        string summary = job.Summary;
        if (job.State is "review" or "done" && summary.Length > 0 && summary != goal)
            yield return ("交付内容", summary);
        else if (job.State is "blocked" or "cancelled" && summary.Length > 0 && summary != goal)
            yield return (job.Label, summary);
        else if (job.IsLive && summary.StartsWith("退回修改", StringComparison.Ordinal))
            yield return ("复核意见", summary);
        else if (goal != "" && goal != job.Title && !job.Latest.Any(r => Field(r, "text") == goal))
            yield return ("任务目标", goal);

        foreach (var report in job.Latest)
        {
            var (person, _, agent) = job.Assignment(_data, report);
            string who = OverviewData.Join(person, agent);
            string text = Field(report, "text");
            if (text.Length == 0) continue;
            if (!notes.Add((who, text))) continue;
            string state = job.IsLive ? Step(job, report) : "";
            yield return (who, OverviewData.Join(state, text));
        }
        foreach (var person in job.People)
        {
            string text = Field(person, "report");
            string who = OverviewData.Join(_data.NameOf(person), Field(person, "agent"));
            if (text.Length > 0 && notes.Add((who, text))) yield return (who, text);
        }
    }

    private void DrawPending(string[] terms)
    {
        var pending = _data.Pending.Where(entry => (_group == "all" || _group == entry.Category) &&
            Matches(string.Join(" ", entry.Ref, entry.Title, entry.Owner, entry.Label, entry.Summary), terms)).ToArray();
        _count.Text = pending.Length + " 项待处理   ·   讨论和确认请在主会话中进行。";
        if (pending.Length > 0) ColumnTitles();
        foreach (var item in pending)
        {
            var row = TaskInfo(item.Title, item.Summary, item.Label, item.Tone, item.Owner, item.Ref, item.At);
            var button = Click(row, item.Ref + " " + item.Title, () => item.Open(_context),
                OverviewData.Join(item.Ref, item.Title, item.Label, item.Owner) + "\n" + item.Summary);
            button.Padding = new Thickness(10, Ui.Space(12, 20), 15, Ui.Space(12, 20));
            AutomationProperties.SetHelpText(button, item.Summary);
            AutomationProperties.SetAutomationId(button, "pending-" + item.Ref);
            _table.Children.Add(button);
            _table.Children.Add(Rule());
        }
        if (pending.Length == 0) NothingFound();
    }

    private void DrawEvents(string[] terms)
    {
        var groups = _data.ActivityGroups(_group, terms).ToArray();
        _count.Text = groups.Length + " 组动态   ·   " + (_group == "progress"
            ? "按任务合并回报和流转，另含改动与决定。其他资料见「全部动态」。"
            : "按任务或记录合并，展开可查看各次更新。");
        if (groups.Length == 0)
        {
            if (_group != "all" && _data.ActivityGroups("all", terms).Any())
            {
                var message = Empty("当前分类没有匹配的动态", "其他分类中有符合条件的更新。");
                var all = Ui.Button("查看全部动态", () => _category.SelectedItem = "全部动态");
                all.HorizontalAlignment = HorizontalAlignment.Center;
                message.Children.Add(Spaced(all, 0, 15));
                _table.Children.Add(message);
            }
            else NothingFound();
            return;
        }

        int visible = int.TryParse(Get("events"), out int total) ? total : 16;
        int drawn = 0;
        void AppendBatch()
        {
            while (drawn < groups.Length && drawn < visible)
            {
                _table.Children.Add(EventGroup(groups[drawn++].ToArray()));
                _table.Children.Add(Rule());
            }
            if (drawn == groups.Length) return;
            var more = Ui.Button($"继续查看 · 还有 {groups.Length - drawn} 组", () =>
            {
                _table.Children.RemoveAt(_table.Children.Count - 1);
                visible += 16;
                Remember("events", visible.ToString());
                AppendBatch();
            }, "down");
            more.HorizontalAlignment = HorizontalAlignment.Center;
            _table.Children.Add(Spaced(more, 0, 18, 0, 18));
        }
        AppendBatch();
    }

    private Grid EventGroup(ShellEvent[] entries)
    {
        var last = entries[0];
        var job = _data.ById.GetValueOrDefault(last.Ref);
        var record = job == null ? _data.Records.FirstOrDefault(r => Field(r, "id") == last.Ref) : null;
        string name = job?.Title ?? (record != null ? Field(record, "title") : last.Ref);
        var memory = record == null ? null : MemoryStatus.For(record);
        string status = job?.ListLabel ?? (record != null ? Archived(record) ? "已归档" : Field(record, "state") : last.Group);
        if (memory is { } current) status = current == MemoryStatus.Active ? "记忆" : current.Label;
        string summary = last.Summary;
        if (summary == name || summary == status || last.Title.EndsWith(summary, StringComparison.Ordinal)) summary = "";
        string color = job != null ? Tone(job.ListTone).Fore : Secondary;
        if (memory is { RowLabel.Length: > 0 } other) color = Tone(other.Tone).Fore;
        var row = ListRow(name, ListField(status, 4.4, color), ListTime(last.At));
        var link = Click(row, last.Ref + " " + name, () => _context.Go(last.Route),
            last.Ref + " · " + Full(last.At) + "\n" + last.Title + "\n" + last.Body);
        link.Padding = new Thickness(10, 15, 14, 5);
        AutomationProperties.SetAutomationId(link, "event-" + last.Ref);
        if (memory is { } state) AutomationProperties.SetItemStatus(link, state.Label);
        var block = RowsOf(0, 0, 0);
        Put(block, link);

        var info = Columns(-1, 0);
        string source = last.Group == "工作回报" ? "回报时登记  ·  " : "";
        string meta = last.Ref + "  ·  " + source + last.Title;
        Put(info, Label(meta, 12, Muted)).ToolTip = Full(last.At) + "\n" + meta;
        if (entries.Length == 1 && summary.Length == 0)
        {
            Put(block, Spaced(info, 10, 0, 10, 15), row: 1);
            return block;
        }
        var log = new Border();
        string key = "expanded." + last.Route;
        Button toggle = null!;
        toggle = Click(new Border(), "查看更新", () =>
        {
            Remember(key, Get(key) == "yes" ? "no" : "yes");
            Expand();
        });
        toggle.Padding = new Thickness(8, 6, 8, 6);
        AutomationProperties.SetAutomationId(toggle, "history-" + last.Ref);
        Put(info, toggle, 1);
        Put(block, Spaced(info, 10, 0, 10, 9), row: 1);
        Put(block, log, row: 2);
        void Expand()
        {
            bool open = Get(key) == "yes";
            string label = open ? "收起" : entries.Length == 1 ? "展开全文" : $"展开 {entries.Length} 条";
            toggle.Content = LineOf(Label(label, 12, Emerald, true),
                Spaced(Ui.Icon(open ? "down" : "next", 12, Emerald), 7));
            AutomationProperties.SetName(toggle, label + " " + last.Ref);
            log.Child = open ? EventHistory(entries) : null;
        }
        Expand();
        return block;
    }

    private Border EventHistory(ShellEvent[] entries)
    {
        var list = new StackPanel();
        string key = "history-count." + entries[0].Route;
        int count = int.TryParse(Get(key), out var saved) ? saved : 20;
        int shown = 0;
        void More()
        {
            while (shown < entries.Length && shown < count)
            {
                var item = entries[shown++];
                if (list.Children.Count > 0) list.Children.Add(Spaced(Rule(), 0, 13, 0, 13));
                var stamp = Prose(Full(item.At) + "  ·  " + item.Group + "  ·  " + item.Title, 12, Muted);
                list.Children.Add(stamp);
                if (item.Body.Length > 0) list.Children.Add(Spaced(Prose(item.Body, 13, Ink), 0, 5));
            }
            if (shown == entries.Length) return;
            var next = Ui.Button($"再看更早的更新 · 还有 {entries.Length - shown} 条", () =>
            {
                list.Children.RemoveAt(list.Children.Count - 1);
                count += 20;
                Remember(key, count.ToString());
                More();
            }, "down");
            next.HorizontalAlignment = HorizontalAlignment.Left;
            list.Children.Add(Spaced(next, 0, 14));
        }
        More();
        return Spaced(Ui.Panel(list, 16), 10, 0, 15, 15);
    }
}
