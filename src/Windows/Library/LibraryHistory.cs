using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class LibraryView
{
    private static readonly (string Key, string Name)[] HistoryFields =
    [
        ("title", "标题"), ("body", "正文"), ("area", "专业"), ("role", "责任或归属"), ("state", "业务状态"),
        ("date", "业务日期"), ("version", "版本"), ("iteration", "所属版本"), ("tasks", "关联任务"),
        ("links", "引用记录"), ("before", "变更前"), ("after", "变更后"), ("reason", "原因"),
        ("outcome", "结论与后续"), ("source", "来源"), ("author", "登记人"), ("pinned", "置顶"), ("archived", "归档"), ("maintenance", "维护")
    ];

    private string Printed(JsonObject row, string key) => key switch
    {
        "role" => Join(Owner(Field(row, key)), Field(row, key)),
        "tasks" or "links" => Or(string.Join("、", Strings(row, key)), "无"),
        "pinned" or "archived" or "maintenance" => Yes(row, key) ? "是" : "否",
        _ => Or(Field(row, key))
    };

    private StackPanel History(JsonObject row)
    {
        var versions = Rows(row, "history").ToArray();
        if (versions.Length == 0) return Empty("暂无修订快照", "这里只显示已保存的历史版本。");
        var list = new StackPanel();
        for (int i = versions.Length - 1; i >= 0; i--)
        {
            var current = versions[i];
            var previous = i == 0 ? null : versions[i - 1];
            var changed = HistoryFields.Where(p => previous != null && !JsonNode.DeepEquals(current[p.Key], previous[p.Key])).ToArray();
            string rev = Field(current, "rev"), key = Id(row) + ".revision." + rev;
            bool expanded = Read(key, i == versions.Length - 1 ? "open" : "closed") == "open";
            var preview = new Border();
            var summary = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, Ui.Space(9, 16), 10, Ui.Space(9, 16)) };
            AutomationProperties.SetAutomationId(summary, "library." + key);

            FrameworkElement Snapshot()
            {
                var content = new StackPanel();
                if (previous != null)
                {
                    foreach (var (field, label) in changed)
                    {
                        content.Children.Add(Margin(Paragraph(label, 13.5, Dark, true), b: 8));
                        content.Children.Add(Margin(Compare("修订前", Printed(previous, field),
                            "修订后", Printed(current, field)), b: 15));
                    }
                    content.Children.Add(Margin(Separator(), b: 16));
                }
                content.Children.Add(Label($"第 {rev} 版完整内容", 14, Dark, true));
                content.Children.Add(Fact("记录编号", Paragraph(Join(Id(current), NameOf(Kind(current))))));
                foreach (var (field, label) in HistoryFields)
                {
                    if (Field(current, field) == "") continue;
                    var value = Printed(current, field);
                    if (field is "tasks" or "links" or "iteration" && value != "无")
                    {
                        var references = new WrapPanel();
                        var ids = field == "iteration" ? new[] { value } : Strings(current, field);
                        foreach (string id in ids)
                        {
                            bool job = field == "tasks";
                            if ((job ? tasks : records).TryGetValue(id, out var target))
                                references.Children.Add(Link(id, () => ctx.Go((job ? "task/" : "record/") + id),
                                    job ? "tasks" : "file", "查看当前记录 · " + Title(target)));
                            else references.Children.Add(Missing(id));
                        }
                        content.Children.Add(Fact(label, references));
                    }
                    else content.Children.Add(Fact(label, Paragraph(value)));
                }
                content.Children.Add(Fact("首次登记", Paragraph(Stamp(current, "createdAt"))));
                content.Children.Add(Fact("本次修订", Paragraph(Stamp(current))));
                return Margin(content, 10, 13, 10, 19);
            }

            void Refresh()
            {
                var desc = Join($"第 {rev} 版", previous == null ? "首次登记" : $"{changed.Length} 项修订",
                    Yes(current, "archived") ? "已归档" : "");
                string stamp = Join(Stamp(current), Field(current, "author"));
                var heading = Stack(Paragraph(desc, 13.5, expanded ? Green : Dark, true), Margin(Paragraph(stamp, 12, Quiet), t: Ui.Space(2, 7)));
                summary.Content = Between(heading, right: Icon(expanded ? "down" : "next", 15, expanded ? Green : Quiet));
                summary.Background = Brush(expanded ? "#EEF8F4" : Paper);
                summary.ToolTip = (expanded ? "收起" : "展开") + $"第 {rev} 版";
                AutomationProperties.SetName(summary, (expanded ? "收起" : "展开") + desc);
                preview.Child = expanded ? Snapshot() : null;
            }

            summary.Click += (_, _) =>
            {
                expanded = !expanded;
                Save(key, expanded ? "open" : "closed");
                Refresh();
            };
            Refresh();
            list.Children.Add(Margin(Stack(summary, preview), b: 9));
        }
        return list;
    }
}
