using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class LibraryView
{
    private sealed record Lesson(string Label, string Icon, string Heading, string First, string Second,
        string Path, string Route, string Prompt);

    private static readonly Lesson[] Lessons =
    [
        new("使用工作台", "home", "选中游戏，打开看板",
            "在左侧选游戏。小窗口里点标题栏的项目名即可展开项目栏。点看板上的轮次，沿连线查看分支。",
            "按 Esc 逐层返回，保留列表筛选和阅读位置。工作台只读，登记和反馈请发到目标游戏的对话。",
            "打开看板", "home",
            "请汇总这个游戏最近讨论了什么、交付了什么、谁还有任务在办。先核对现状，不派单。"),
        new("接入游戏", "grid", "在目标游戏的对话里接入项目",
            "在目标游戏目录打开 Codex 对话，发送 $game-producer。接入新游戏时写明名称和唯一代号。已有制作记录时请说明要接入原项目。也可从工作台复制接入指令。",
            "登记后按 F5，从项目栏选中游戏核对。切换游戏只改变窗口中的阅读范围，登记目标由对话所在目录和项目身份确定。用 $producer-projects 查看登记状态、改名、归档、恢复或迁移。",
            "打开看板", "home",
            "$game-producer 请核对当前目录能否接入工作台，列出还要提供的信息。先检查，不登记或改动文件。"),
        new("看板与轮次", "iterations", "从轮次看任务和分工",
            "点轮次，沿连线找到任务、讨论、成果或分工。点分支在右侧展开内容，点「查看全部」打开完整列表。拖动画布空白处平移，用滚轮缩放。",
            "在「更多」里打开「版本」，用轮次编号区分同一版本号的不同记录。任务完成、改动采用、本机交付和公开发布分别核对。",
            "查看版本", "iterations",
            "请按轮次分别说明目标、实际交付、取消或未采纳的试验，还有未验证的范围。"),
        new("任务与步骤", "tasks", "选一步，读这一步发生的事",
            "在「任务」按状态、版本或主责岗位查找。带「美术」标记的任务先展示美术工序。点节点看负责人、证据和历史，切到「任务流程」看整项任务的流转与资料。",
            "点步骤或资料查看所选项。宽窗口在图的右侧显示详情，小窗口按 Esc 回到图上。从任务中预览原件，按 Esc 先回到打开原件的节点。",
            "打开任务列表", "tasks",
            "请核对这项任务上一次送审、退回原因和再次送审后的结果，列出仍需复核的地方。"),
        new("讨论与决定", "discussion", "从一个想法查到最终决定",
            "在「讨论」切换「仅讨论」或「仅决定」，按轮次、编号或正文关键词查找。点标题读原文，再到「关联与证据」或「修订历史」追溯依据。",
            "讨论和提案可以先比较方案。批准小样或正式开发时，请在对话中另行写清对象和范围。引用历史指令、询问用法或打开记录都不会启动开发。",
            "查看讨论与决定", "discussions",
            "请把本轮讨论中的建议、已确认决定和仍需取舍的问题分别列出。只讨论，暂不派单。"),
        new("成果与原件", "image", "从成果核对实际交付",
            "在「成果」按任务名、改动或原件名查找。点封面或文件名都能预览同一份原件。展开「详情」看其余文件，点标题读任务。",
            "从「看板」或「成果」直接预览，按一次 Esc 就回到原位。无法预览时，可从任务的「送审证据」查登记信息。在「更多」的「游戏改动」可核对采纳情况。",
            "查看成果", "results",
            "请按交付内容列出对应原件、独立复核结论、尚未验证的情况和最后采用的版本。"),
        new("团队与回报", "team", "看哪些任务在办，谁回报了什么",
            "在「团队」查岗位、任务或回报。点岗位可查各轮分工、回报原文和交接摘要。已结束任务的回报保留当时的处理情况。",
            "「更多」里的「动态」可以展开同一事项的多次更新。在办回报标注等待时，可核对最后一次登记时间。右上角核对时间只表示工作台何时读取了本机资料。",
            "查看团队", "team",
            "请按岗位列出最近的实际回报，分开说明在办、等待、已暂停和已结束的工作。"),
        new("记忆与归档", "memory", "查看项目记忆和岗位交接",
            "点顶部「项目记忆」，旁边的数字是本项目生效中的记忆条数。按归属和状态筛选，点标题查原文与修订。点「查看交接摘要」可切换岗位和交接范围。",
            "选「已归档」查旧交接。「更多」里的「归档」另存维护记录，维护任务与维护动态也有独立入口。维护资料不进入游戏记忆和岗位交接。",
            "查看项目记忆", "memory",
            "请检查项目公共记忆和相关岗位交接，列出可能过时的内容及依据，先等我确认是否修订。"),
        new("新会话接班", "book", "让新会话接上同一项目",
            "在目标游戏的目录打开新会话，请制作人核对项目身份、当前交接、任务清单和工作区，再复述已经批准的范围。",
            "在「项目记忆」选择制作人，点「查看交接摘要」核对公共约定和岗位记忆。需要时可复制原文给新会话。接班本身不授权开工。",
            "查看制作人记忆", "memory/producer",
            "请在当前项目接任制作人，先核对项目约定、当前交接、任务和工作区。概括版本、已批准范围、未决事项和风险，暂不派单或修改游戏。"),
        new("快捷键与同步", "refresh", "搜索、返回和重新核对",
            "按 Ctrl+K 搜索本项目的任务、岗位和记录。用上下键选择，按 Enter 打开。Esc 关闭当前预览、搜索或详情，Alt+← 可返回列表或上一页。F1 打开本手册。",
            "工作台自动核对本机资料，按 F5 可立即重试。拖住标题栏或导航栏的空白处移动窗口。在右上角「设置」调整主题、字体和字号，外观只保存在本机。",
            "查看动态", "activity",
            "请核对任务清单、登记簿和最近回报是否一致，先说明差异和未能读取的资料，不修改记录。")
    ];

    private static readonly (string Id, string Name, string Hint)[] ProducerCommands =
    [
        ("game-producer", "游戏制作人 · 入口", "在游戏目录的对话中从这里开始。可以接入游戏、接手已有项目、查看进度，或告诉制作人你想做什么。"),
        ("producer-projects", "制作人 · 管理项目", "接入游戏、查看登记状态，或办理改名、归档、恢复与迁移。接入新游戏时可指定当前游戏目录，并提供代号和名称。"),
        ("producer-doctor", "制作人 · 环境检查", "可单独检查工作台、Blender 或 Tripo。只查本机，不登录。"),
        ("producer-help", "制作人 · 帮助", "查看进度、下一步建议和指令用法。也可问「还缺什么工具？」"),
        ("producer-discuss", "制作人 · 我们讨论一下", "说说想改善的体验，先听制作人的判断和理由，比较方案，暂不开工。"),
        ("producer-proposal", "制作人 · 整理成版本提案", "指出要整理的讨论，先看目标、取舍和验收条件，再决定是否批准。"),
        ("producer-prototype", "制作人 · 批准小样", "写明这次只试什么、试到哪一步。保留原版，用同场景对照判断效果。"),
        ("producer-develop", "制作人 · 批准正式开发", "写明本轮批准改动的对象和范围，由制作人安排分工、独立复核和验收。"),
        ("producer-handoff", "制作人 · 准备版本交接", "准备换会话或收尾时，核对本轮成果、证据、未测内容和风险。交接不会发版。")
    ];

    private FrameworkElement CommandGuide()
    {
        var article = Stack(Paragraph("制作人指令", 19, Dark, true),
            Margin(Paragraph("在目标游戏目录的 Codex 对话中发送 $game-producer，或输入 / 搜索「制作人」。前三项是全局指令，其余指令在项目接入后使用。", 13.5), t: 12),
            Margin(Paragraph("复制不会执行操作。批准小样或正式开发时，请明确写出对象和范围。", 13), t: 5, b: 13));
        void AddCommand(string id, string name, string hint = "")
        {
            string skill = "$" + id;
            var copy = Link("复制", () => ctx.Copy(skill), "copy", "只复制 " + skill);
            AutomationProperties.SetAutomationId(copy, "command.copy." + id);
            AutomationProperties.SetName(copy, "复制 " + name);
            var title = new WrapPanel();
            title.Children.Add(Margin(Paragraph(name, 14, Dark, true), r: 12));
            title.Children.Add(Paragraph(skill, 13, Green));
            bool help = id == "game-producer";
            copy.VerticalAlignment = VerticalAlignment.Center;
            var words = Stack(title);
            if (hint.Length > 0) words.Children.Add(Margin(Paragraph(hint), t: 2));
            var row = Between(words, right: Margin(copy, l: 10));
            double pad = hint.Length > 0 ? 10 : 5;
            article.Children.Add(new Border { Padding = new Thickness(14, pad, 9, pad), Child = row,
                CornerRadius = new CornerRadius(help ? 8 : 0), Background = Brush(help ? "#F1F9F6" : "Transparent"),
                BorderBrush = Brush(Rule), BorderThickness = new Thickness(0, 0, 0, help ? 0 : 1) });
        }
        foreach (var (id, name, hint) in ProducerCommands) AddCommand(id, name, hint);
        article.Children.Add(Margin(Paragraph("制作人用 $producer-workbench 登记讨论、决定和改动，可按编号追溯。", 12.5, Quiet), t: 13));
        article.Children.Add(Margin(Paragraph("美术指令", 16, Dark, true), t: 23, b: 5));
        article.Children.Add(Paragraph("在游戏主目录用 $art-pipeline 开始。旧项目先核实是否已接入。"));
        article.Children.Add(Margin(Paragraph("默认离线，用到 Tripo 时再授权。安装不登录，复制不执行。", 13, Quiet), t: 3, b: 8));
        AddCommand("art-pipeline", "美术制作流程");
        AddCommand("art-concept", "原画与分件");
        AddCommand("art-tripo", "按需使用 Tripo");
        AddCommand("art-blender", "本机 Blender");
        AddCommand("art-review", "独立复核");
        return article;
    }

    private FrameworkElement Guide()
    {
        var nav = Margin(new StackPanel(), 10, 14, 10, 14);
        var reader = new Border();
        var links = new Dictionary<string, (string Label, string Icon, Button Button, Lesson? Part)>();

        void Display(string key)
        {
            Save("lesson", key);
            foreach (var (id, link) in links)
            {
                bool on = id == key;
                var color = on ? Green : Body;
                link.Button.Background = Brush(on ? Mint : "Transparent");
                link.Button.Content = Between(Label(link.Label, 13.5, color, on),
                    Margin(Icon(link.Icon, 16, color), r: 11));
            }
            if (links[key].Part is not { } part)
            {
                reader.Child = Scroll(Margin(CommandGuide(), 25, 20, 25, 20), "lesson." + key);
                return;
            }
            var route = ctx.Session.Studio.CanRead
                ? Link(part.Path, () => ctx.Go(part.Route), "arrow")
                : Link("返回项目选择", ctx.Back, "back");
            var copy = Link("复制示例", () => ctx.Copy(part.Prompt), "copy", "复制后，请在项目主会话粘贴并发送");
            var quote = new Border { Background = Brush("#F1F9F6"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 8, 13, 14),
                Child = Stack(Between(Paragraph("可以这样告诉制作人", 13, Dark, true), right: copy),
                    Margin(Paragraph(part.Prompt, 13, Body), t: 3)) };
            var article = Stack(Paragraph(part.Heading, 19, Dark, true),
                Margin(Paragraph(part.First, 13.5), t: 13));
            if (key == "0")
            {
                var map = Stack(Fact("看板", Paragraph("点轮次，按连线看任务和分工。")),
                    Fact("任务", Paragraph("点步骤或资料，只读所选项。")),
                    Fact("讨论", Paragraph("读讨论内容，核对已做的决定。")),
                    Fact("成果", Paragraph("看交付内容，预览原件。")),
                    Fact("团队", Paragraph("按岗位查分工与实际回报。")),
                    Fact("项目记忆", Paragraph("查项目约定、岗位记忆和交接摘要。")),
                    Fact("更多", Paragraph("版本、动态、游戏改动、归档与维护资料。")));
                article.Children.Add(Margin(map, t: 8, b: 5));
            }
            article.Children.Add(Margin(Paragraph(part.Second, 13.5), t: 9));
            article.Children.Add(Margin(route, t: 10, b: 13));
            article.Children.Add(quote);
            reader.Child = Scroll(Margin(article, 25, 20, 25, 20), "lesson." + key);
        }

        void AddLink(string key, string label, string icon, string heading, Lesson? part = null)
        {
            var b = ActionButton(new Border(), label, () => Display(key), heading);
            AutomationProperties.SetAutomationId(b, "library.guide." + key);
            b.Padding = new Thickness(13, 0, 8, 0);
            b.MinHeight = 41;
            links.Add(key, (label, icon, b, part));
            nav.Children.Add(Margin(b, b: 2));
        }
        for (int i = 0; i < Lessons.Length; ++i)
        {
            if (i == 1) AddLink("commands", "制作人指令", "help", "在 Codex 里选择或复制制作人指令");
            if (i is 2 or 7) nav.Children.Add(Margin(Separator(), 9, 9, 9, 9));
            var part = Lessons[i];
            AddLink(i.ToString(), part.Label, part.Icon, part.Heading, part);
        }
        string saved = Read("lesson");
        Display(links.ContainsKey(saved) ? saved : ctx.Session.Studio.CanRead ? "0" : "1");
        var chapters = new Border
        {
            Child = Scroll(nav, "toc"), Width = 224, Background = Brush(Paper), BorderBrush = Brush(Rule),
            BorderThickness = new Thickness(0, 0, 1, 0), CornerRadius = new CornerRadius(11, 0, 0, 11)
        };
        return Frame(Ui.Panel(Between(reader, chapters), 0), reading: true);
    }
}
