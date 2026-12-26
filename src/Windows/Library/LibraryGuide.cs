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
        new("使用工作台", "home", "选中游戏，从首页查看进展",
            "点标题栏的项目名切换游戏。首页先看当前重点。点「展开总览」查看统计、团队进度和待处理事项。",
            "按 Esc 逐层返回，保留列表筛选和阅读位置。工作台只读，登记和反馈请发到目标游戏的对话。",
            "打开首页", "home",
            "$producer-ask 请汇总这个游戏最近讨论了什么、交付了什么、谁还有任务在办。先核对现状，不派单。"),
        new("接入游戏", "grid", "在目标游戏的对话里接入项目",
            "在目标游戏目录打开 Codex 对话。还没接入也可以用 $producer-ask 咨询。要接入时，发送 $game-producer，写明游戏名称、唯一代号和是否沿用已有记录。",
            "登记后按 F5 选择游戏。切换只影响阅读，实际操作以对话所在目录和项目身份为准。",
            "打开首页", "home",
            "$producer-ask 如何接入已有游戏并保留记录？"),
        new("看板与轮次", "iterations", "从轮次看任务和分工",
            "点顶部「看板」，选择轮次。点「美术」浏览原画、过程稿和模型，支持按任务号或文件名搜索。点图放大，按左右键翻阅同一任务的图片。其他分支在右侧展开。",
            "在「更多」里打开「版本」，用轮次编号区分同一版本号的不同记录。任务完成、改动采用、本机交付和公开发布分别核对。",
            "打开看板", "map",
            "$producer-ask 请按轮次分别说明目标、实际交付、取消或未采纳的试验，还有未验证的范围。"),
        new("任务与步骤", "tasks", "选一步，读这一步发生的事",
            "「任务」默认展开明细，按任务列出各岗位和代理的最新回报。点「收起明细」只看标题和状态。可按主责或版本筛选，点「只看美术」查看美术工序。选稿时用「对照看图」并排查看，在项目对话中确认。",
            "点步骤或资料查看所选项。宽窗口在图的右侧显示详情，小窗口按 Esc 回到图上。从任务中预览原件，按 Esc 先回到打开原件的节点。",
            "打开任务列表", "tasks",
            "$producer-ask 请核对这项任务上一次送审、退回原因和再次送审后的结果，列出仍需复核的地方。"),
        new("讨论与决定", "discussion", "从一个想法查到最终决定",
            "在「讨论」切换「仅讨论」或「仅决定」，按轮次、编号或正文关键词查找。点标题读原文，再到「关联与证据」或「修订历史」追溯依据。",
            "讨论和提案可以先比较方案。批准小样或正式开发时，请在对话中另行写清对象和范围。引用历史指令、询问用法或打开记录都不会启动开发。",
            "查看讨论与决定", "discussions",
            "$producer-ask 请把本轮讨论中的建议、已确认决定和仍需取舍的问题分别列出。仅核对已有记录。"),
        new("成果与原件", "image", "从成果核对实际交付",
            "「成果」收录任务送审原件、改动记录、已选画风和成品审稿。展开「详情」看文件，点标题读任务。「美术图集」还包括未送审的工作稿。模型有同名配套渲染图时可看图，无图时可复制项目内相对路径。",
            "从「看板」或「成果」直接预览，按一次 Esc 就回到原位。无法预览时，可从任务的「送审证据」查登记信息。在「更多」的「游戏改动」可核对采纳情况。",
            "查看成果", "results",
            "$producer-ask 请按交付内容列出对应原件、独立复核结论、尚未验证的情况和最后采用的版本。"),
        new("团队与回报", "team", "看哪些任务在办，谁回报了什么",
            "顶栏点「团队」或按 Ctrl+6，查看各岗位的全部在办任务和每位代理的最新进展。点岗位可查各轮分工、回报原文和交接摘要。",
            "「更多」里的「动态」可以展开同一事项的多次更新。在办回报标注等待时，可核对最后一次登记时间。右上角核对时间只表示工作台何时读取了本机资料。",
            "查看团队", "team",
            "$producer-ask 请按岗位列出最近的实际回报，分开说明在办、等待、已暂停和已结束的工作。"),
        new("记忆与归档", "memory", "查看项目记忆和岗位交接",
            "点「更多」里的「项目记忆」，旁边的数字是本项目生效中的记忆条数。按归属和状态筛选，点标题查原文与修订。点「查看交接摘要」可切换岗位和交接范围。",
            "选「已归档」查旧交接。「更多」里的「归档」另存维护记录，维护任务与维护动态也有独立入口。维护资料不进入游戏记忆和岗位交接。",
            "查看项目记忆", "memory",
            "$producer-ask 请检查项目公共记忆和相关岗位交接，列出可能过时的内容及依据，暂不修订。"),
        new("新会话接班", "book", "让新会话接上同一项目",
            "在目标游戏的目录打开新会话，请制作人核对项目身份、当前交接、任务清单和工作区，再复述已经批准的范围。",
            "在「项目记忆」选择制作人，点「查看交接摘要」核对公共约定和岗位记忆。需要时可复制原文给新会话。接班本身不授权开工。",
            "查看制作人记忆", "memory/producer",
            "$producer-ask 请核对当前项目的交接资料、任务和工作区，概括版本、已批准范围、未决事项和风险。"),
        new("快捷键与同步", "refresh", "搜索、返回和重新核对",
            "Ctrl+1 至 Ctrl+7 切换主要页面。主页面按 Ctrl 加正负号调字号，Ctrl+0 恢复标准。可在设置里调整布局间距。Ctrl+K 搜索本项目的任务、岗位和记录，用上下键选择，按 Enter 打开。Esc 关闭当前预览、搜索或详情，Alt+← 返回列表或上一页。F1 打开本手册。",
            "工作台自动核对本机资料，按 F5 可立即重试。拖住标题栏或导航栏的空白处移动窗口。在右上角「设置」调整主题、字体和字号，外观只保存在本机。",
            "查看动态", "activity",
            "$producer-ask 请核对任务清单、登记簿和最近回报是否一致，先说明差异和未能读取的资料，不修改记录。")
    ];

    private FrameworkElement CommandGuide()
    {
        var article = Stack(Paragraph("制作人指令", 19, Dark, true),
            Margin(Paragraph("在 Codex 输入 / 搜索英文名，或复制指令到对话。", 13.5), t: 8),
            Margin(Paragraph("全局指令 · 未接入也可用", 16, Dark, true), t: 16, b: 6));

        void AddCommand(string id, string name, string hint)
        {
            string skill = "$" + id;
            var copy = Link("复制", () => ctx.Copy(skill), "copy", "只复制 " + skill);
            AutomationProperties.SetAutomationId(copy, "command.copy." + id);
            AutomationProperties.SetName(copy, "复制 " + name);
            var title = new WrapPanel();
            title.Children.Add(Margin(Paragraph(name, 14, Dark, true), r: 12));
            title.Children.Add(Paragraph(skill, 13, Green));
            bool ask = id == "producer-ask";
            copy.VerticalAlignment = VerticalAlignment.Center;
            var words = Stack(title, Margin(Paragraph(hint), t: Ui.Space(2, 7)));
            var row = Between(words, right: Margin(copy, l: 10));
            article.Children.Add(new Border { Padding = new Thickness(14, Ui.Space(9, 15), 9, Ui.Space(9, 15)), Child = row,
                CornerRadius = new CornerRadius(ask ? 8 : 0), Background = Brush(ask ? "#F1F9F6" : "Transparent"),
                BorderBrush = Brush(Rule), BorderThickness = new Thickness(0, 0, 0, ask ? 0 : 1) });
        }

        AddCommand("producer-ask", "Producer Ask", "问用法、下一步或 Tripo 授权条件。查进度请在已接入的游戏目录提问。");
        AddCommand("game-producer", "Game Producer", "在游戏目录接入新项目或接手已有项目。");
        AddCommand("producer-projects", "Producer Projects", "接入、改名、归档、恢复或迁移游戏项目。");
        AddCommand("producer-doctor", "Producer Doctor", "离线检查本机工作台、Blender 或 Tripo，不登录。");

        article.Children.Add(Margin(Paragraph("项目指令 · 接入后使用", 16, Dark, true), t: 20, b: 6));
        AddCommand("producer-discuss", "Producer Discuss", "讨论想法和取舍，暂不开工。");
        AddCommand("producer-proposal", "Producer Proposal", "把讨论整理成待确认的版本提案和验收条件。");
        AddCommand("producer-prototype", "Producer Prototype", "批准小样，写清对象和范围，保留原版作对照。");
        AddCommand("producer-develop", "Producer Develop", "批准正式开发，写明本轮改动对象和范围。");
        AddCommand("producer-handoff", "Producer Handoff", "核对成果、证据和未测风险，交接不会发版。");
        AddCommand("producer-workbench", "Producer Workbench", "供制作人登记讨论、决定、分工和改动。");

        article.Children.Add(Margin(Paragraph("美术指令 · 接入后使用", 16, Dark, true), t: 20, b: 6));
        AddCommand("art-pipeline", "Art Pipeline", "安排美术工序、跟踪证据与费用。默认离线。");
        AddCommand("art-direction", "Art Direction", "对比风格试稿和独立审美复核意见，明确画风选择与保留范围。");
        AddCommand("art-concept", "Art Concept", "准备原画、多视图和分件要求。");
        AddCommand("art-tripo", "Art Tripo", "云端生成须明确素材外发许可、次数和积分上限。");
        AddCommand("art-blender", "Art Blender", "用本机 Blender 合装并检查网格与材质。");
        AddCommand("art-review", "Art Review", "按实际显示尺寸独立复核美术效果。");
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
            var copy = Link("复制示例", () => ctx.Copy(part.Prompt), "copy", "复制后，请在目标游戏目录的 Codex 对话中发送");
            var quote = new Border { Background = Brush("#F1F9F6"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 8, 13, 14),
                Child = Stack(Between(Paragraph("可以这样提问", 13, Dark, true), right: copy),
                    Margin(Paragraph(part.Prompt, 13, Body), t: 3)) };
            var article = Stack(Paragraph(part.Heading, 19, Dark, true),
                Margin(Paragraph(part.First, 13.5), t: 13));
            if (key == "0")
            {
                var map = Stack(Fact("首页", Paragraph("先看当前重点，展开总览查看团队进展。")),
                    Fact("看板", Paragraph("点轮次，按连线看任务和分工。")),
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
            b.MinHeight = Ui.Space(40, 48);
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
