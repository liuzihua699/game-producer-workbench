using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace GameProducerWorkbench;

internal sealed partial class PeopleView
{
    private FrameworkElement Role()
    {
        var role = _roles.FirstOrDefault(r => Field(r, "id") == _ctx.Id);
        if (role == null) return Missing("找不到这个岗位");
        var person = new Profile(_ctx.Data, role);
        var jobs = person.Jobs.ToDictionary(j => j.Id);
        var records = Records().Where(r => Field(r, "kind") != "memory" &&
            (Field(r, "role") == person.Id || Values(r, "tasks").Any(jobs.ContainsKey))).ToArray();
        var content = new StackPanel();
        var scroll = Scroll(content, "role-scroll");
        Action? redraw = null;
        var tabs = new Tabs(Get("tab"), id => { Save("tab", id); redraw?.Invoke(); },
            ("work", "分工", jobs.Count), ("activity", "回报", person.Activity.Length),
            ("related", "关联记录", records.Length), ("profile", "岗位说明", -1));
        var parts = Choice("part", "分工类型", 148,
            [("", "全部分工"), ("主责", $"主责 · {person.Count("主责")}"),
             ("复核", $"复核 · {person.Count("复核")}"), ("参与", $"参与 · {person.Count("参与")}")],
            Get("part"), part => { Save("part", part); redraw?.Invoke(); });
        var bar = Gap(Toolbar(tabs, parts, Ui.Size(13) * 39), t: 8);
        redraw = Draw;
        Draw();
        return WithBrief(_maintenance ? null : person.Id, show =>
        {
            var header = Columns(0, -1, 0);
            Put(header, Gap(Mark(role, 43), r: 13));
            var title = new StackPanel();
            var heading = new WrapPanel();
            heading.Children.Add(Gap(Prose(person.Title, 18, Ink, bold: true), r: 12));
            heading.Children.Add(Ui.Badge(person.WorkLabel, person.Active ? "blue" : "gray"));
            title.Children.Add(heading);
            title.Children.Add(Prose(OverviewData.Join(_maintenance ? "维护任务" : "本项目 · 全部轮次",
                Field(role, "group"), person.Id), 12, Muted));
            Put(header, title, 1);
            Put(header, show, 2);
            return Below(header, Below(bar, scroll));
        });

        void Draw()
        {
            parts.Visibility = tabs.Value == "work" ? Visibility.Visible : Visibility.Collapsed;
            content.Children.Clear();
            void Add(FrameworkElement row)
            {
                if (content.Children.Count > 0) content.Children.Add(Gap(Rule(), 21, r: 21));
                content.Children.Add(Gap(row, 11, 4, 11, 4));
            }
            if (tabs.Value == "profile") content.Children.Add(Description(role));
            else if (tabs.Value == "activity")
            {
                foreach (var report in person.Activity)
                {
                    var id = Field(report, "task");
                    var job = jobs.GetValueOrDefault(id);
                    var item = new StackPanel();
                    var head = Columns(-1, 0);
                    Put(head, ReportLine(job, report));
                    if (job != null) Put(head, Status(job.Task), 1);
                    item.Children.Add(head);
                    item.Children.Add(Gap(Prose(Field(report, "text"), 13.5, Ink), t: Ui.Space(4, 10), b: Ui.Space(6, 12)));
                    item.Children.Add(Prose(id + "   " + (job == null ? "当前任务不可用" : Field(job.Task, "title")),
                        12.5, job == null ? Muted : Green));
                    if (job == null) Add(Gap(item, 10, 11, 10, 11));
                    else Add(TaskLink(job, item, "report-" + Field(report, "at") + "-" + Field(report, "agent")));
                }
                if (person.Activity.Length == 0)
                    Add(Empty("还没有进展回报", "可在分工中核对已登记的任务。"));
            }
            else if (tabs.Value == "related")
            {
                foreach (var record in records) Add(RecordRow(record, person.Id));
                if (records.Length == 0)
                    Add(Empty("暂无关联记录", "这里显示本岗位负责或经任务关联的记录。"));
            }
            else
            {
                var part = Get("part");
                foreach (var job in person.Jobs.Where(j => part == "" || j.Assignments.Any(a => Field(a, "part") == part)))
                    Add(AssignmentRow(job));
                if (content.Children.Count == 0)
                    Add(part == "" ? Empty("尚无任务分工", "登记分工或回报后，可在这里查看任务履历。") :
                        Empty("没有" + part + "记录", "可以切换到其他分工类型。", () => parts.SelectedIndex = 0));
            }
            scroll.ScrollToTop();
        }
    }

    private static FrameworkElement Description(JsonObject role)
    {
        var body = Gap(new StackPanel(), 12, 16, 14, 16);
        void Section(string title, string text)
        {
            body.Children.Add(Gap(Label(title, 14, Ink, true), b: Ui.Space(6, 12)));
            body.Children.Add(Gap(Prose(text == "" ? "暂无说明" : text), b: Ui.Space(16, 28)));
        }
        if (!Flag(role, "configured")) body.Children.Add(Gap(Ui.Badge("未配置", "orange"), b: 12));
        Section("岗位职责", Field(role, "mission"));
        Section("交付内容", Field(role, "deliverables"));
        Section("复核边界", Field(role, "review"));
        if (Values(role, "reads").Any()) Section("交接资料", string.Join("\n", Values(role, "reads")));
        return body;
    }

    private Button TaskLink(Work job, FrameworkElement item, string key)
    {
        var link = Click(item, key, "查看任务 " + job.Id + " " + Field(job.Task, "title"), () => _ctx.Go("task/" + job.Id));
        link.Padding = new Thickness(10, Ui.Space(10, 18), 10, Ui.Space(10, 18));
        return link;
    }

    private FrameworkElement AssignmentRow(Work job)
    {
        var task = job.Task;
        var content = new StackPanel();
        var headline = Columns(-1, 0);
        Put(headline, Gap(Prose(Field(task, "title"), 15, Ink, bold: true), r: 10));
        Put(headline, Status(task), 1);
        content.Children.Add(headline);
        var parts = job.Assignments.Select(entry => string.Join(" ",
            new[] { Field(entry, "part"), Field(entry, "agent") }.Where(s => s != "")));
        var detail = job.Assignments.Length > 0 ? string.Join("、", parts) : "仅有回报，未登记分工";
        string evidence = Values(task, "evidence").Any() ? EvidenceSummary.For(task) : "";
        content.Children.Add(Gap(Prose(OverviewData.Join(job.Id, detail, Field(task, "milestone"), evidence), 12.5, Muted), t: 4));
        foreach (var report in job.Latest.Take(job.Live ? job.Latest.Length : 1))
        {
            content.Children.Add(Gap(ReportLine(job, report), t: Ui.Space(7, 15)));
            content.Children.Add(Gap(Prose(Field(report, "text"), lines: job.Live ? 0 : 2), t: Ui.Space(2, 6)));
        }
        if (job.Latest.Length == 0)
            content.Children.Add(Gap(Prose("暂无岗位回报 · 任务更新 " + Stamp(job.Updated), 12.5, Muted), t: 6));
        var item = new StackPanel();
        item.Children.Add(TaskLink(job, content, "task-" + job.Id));
        var notes = new StackPanel();
        foreach (var entry in job.Assignments)
        {
            var part = Field(entry, "part");
            string note = Field(entry, "report");
            if (note == "" && part == "复核") note = Field(task, "verdict");
            if (note != "") notes.Children.Add(Gap(Prose(part + "　" + note), t: 6));
        }
        if (Field(task, "reason") != "") notes.Children.Add(Gap(Prose("任务说明　" + Field(task, "reason")), t: 6));
        if (notes.Children.Count == 0) return item;
        string key = "notes-" + job.Id;
        var toggle = Click(new Border(), key, "分工说明", () => Save(key, Get(key) == "open" ? "" : "open"));
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.Padding = new Thickness(10, 5, 10, 8);
        void Reveal()
        {
            bool open = Get(key) == "open";
            notes.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggle.Content = Horizontal(Ui.Icon(open ? "down" : "next", 14, Green), Gap(Label("分工说明", 13, Green), 7));
        }
        toggle.Click += (_, _) => Reveal();
        Reveal();
        item.Children.Add(toggle);
        item.Children.Add(Gap(notes, 10, b: 10, r: 10));
        return item;
    }
}
