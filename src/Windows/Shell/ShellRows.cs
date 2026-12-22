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
    private Button TaskLine(ShellJob job)
    {
        string owner = OwnerOf(job);
        if (owner.Length == 0) owner = "未登记";
        string warning = !job.IsLive ? "" : job.Latest.Length == 0 ? "暂无回报" :
            job.Latest.Any(report => Step(job, report) == "等待新回报") ? "等待新回报" : "";
        var status = ListField(job.ListLabel, 4.4, Tone(job.ListTone).Fore);
        status.FontWeight = FontWeights.Bold;
        var details = LineOf();
        if (warning != "") details.Children.Add(Spaced(Label(warning, 12, Tone("orange").Fore), right: 14));
        details.Children.Add(ListField(owner, 6.8, Secondary));
        details.Children.Add(ListField(job.Id, 5.8));
        details.Children.Add(ListTime(job.At));
        string title = FlowPage.HasArt(job.Row) ? "美术 · " + job.Title : job.Title;
        var row = ListRow(title, status, details, job.IsLive);
        string tip = $"{job.Id}  {title}\n" + OverviewData.Join(job.ListLabel, "主责 " + owner, job.Stage, Full(job.At));
        var button = Click(row, job.Id + " " + title + " " + job.ListLabel + " " + owner,
            () => _context.Go("task/" + job.Id), tip);
        button.Padding = new Thickness(10, _compact == true ? 9 : 12, 15, _compact == true ? 9 : 12);
        AutomationProperties.SetHelpText(button, OverviewData.Join(Full(job.At), warning, job.Summary));
        AutomationProperties.SetItemStatus(button, job.ListLabel);
        AutomationProperties.SetAutomationId(button, "task-row-" + job.Id);
        return button;
    }

    private void DrawPending(string[] terms)
    {
        var pending = _data.Pending.Where(entry => (_group == "all" || _group == entry.Category) &&
            Matches(string.Join(" ", entry.Ref, entry.Title, entry.Owner, entry.Label, entry.Summary), terms)).ToArray();
        _count.Text = pending.Length + " 项待处理   ·   讨论和确认请在主会话中进行。";
        foreach (var item in pending)
        {
            var row = ListRow(item.Title, ListField(item.Label, 4.4, Tone(item.Tone).Fore),
                LineOf(ListField(item.Owner, 6.8, Secondary), ListField(item.Ref, 5.8), ListTime(item.At)));
            var button = Click(row, item.Ref + " " + item.Title, () => _context.Go(item.Route),
                OverviewData.Join(item.Ref, item.Title, item.Label, item.Owner));
            button.Padding = new Thickness(10, 10, 15, 10);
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
