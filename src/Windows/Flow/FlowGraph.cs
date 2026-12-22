using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    // Index identifies the source entry. Anchor only places a reference on the diagram.
    private sealed record Node(Section Section, int Index, int Anchor, string Title, string Icon,
        string Tone, string Footer, string Tag);
    private readonly List<Node> nodes = [];
    private readonly Dictionary<Node, Button> targets = [];
    private readonly List<Action> highlights = [];
    private readonly List<Action> arrangeCards = [];
    private readonly TextBlock above = Label("", 12, Sub);
    private Button? jumpToFirst;

    private static (string Icon, string Tone) Stage(string action) => action switch
    {
        "new" => ("book", "blue"), "start" => ("play", "green"),
        "block" => ("pause", "orange"), "resume" => ("refresh", "green"),
        "review" => ("submit", "violet"), "rework" => ("changes", "orange"),
        "approve" => ("approve", "green"), "cancel" => ("x", "red"),
        _ => ("history", "gray")
    };

    private int RoundNumber(int index) => steps.Take(index + 1).Count(item => S(item, "action") == "review");
    private string BatchLabel(int index) => index < 0 ? "当前清单" : $"第 {RoundNumber(index)} 次送审";

    private Node ProofNode(int index, int anchor)
    {
        var files = Values(index < 0 ? task : steps[index], "evidence");
        var states = Values(task, "evidenceStatus");
        bool current = index == currentBatch;
        bool valid = files.Length == states.Length && states.All(state => state == "ok");
        string status = !current ? "历史批次" : valid ? "校验通过" : "待核对";
        return new Node(Section.Proofs, index, anchor, "送审证据", "proof",
            current && !valid ? "red" : "violet", Join(BatchLabel(index), status), $"{files.Length} 份");
    }

    private IEnumerable<Node> Branches()
    {
        int last = Math.Max(0, steps.Length - 1);
        if (people.Length > 0)
            yield return new Node(Section.Team, -1, 0, "责任分工", "team", "blue",
                Join("整项任务", First(Field("owner"), "主责未定")), $"{people.Length} 项");
        if (reports.Length > 0)
        {
            int start = Array.FindIndex(steps, item => S(item, "action") == "start");
            int count = reports.Select(r => S(r, "role")).Distinct().Count();
            yield return new Node(Section.Reports, -1, start < 0 ? 0 : start, "岗位回报", "discussion",
                "green", $"整项任务 · {count} 个岗位", $"{reports.Length} 条");
        }
        // Each submission owns its own files, including superseded manifests.
        for (int i = 0; i < steps.Length; i++)
            if (S(steps[i], "action") == "review" && Values(steps[i], "evidence").Length > 0)
                yield return ProofNode(i, i);
        if (currentBatch < 0 && Values(task, "evidence").Length > 0)
            yield return ProofNode(-1, last);
        if (records.Length > 0)
            yield return new Node(Section.Records, -1, last, "关联记录", "related", "gray",
                $"整项任务 · {records.Select(Kind).Distinct().Count()} 类记录", $"{records.Length} 条");
    }

    private void BuildTimeline()
    {
        for (int i = 0; i < steps.Length; i++)
        {
            var item = steps[i];
            string action = S(item, "action");
            var (icon, tone) = Stage(action);
            string tag = i == steps.Length - 1 ? "最新" :
                action == "review" && steps.Count(h => S(h, "action") == "review") > 1
                    ? $"第 {RoundNumber(i)} 次" : "";
            nodes.Add(new Node(Section.Detail, i, i, ActionTitle(item), icon, tone,
                Time(item, "MM-dd  HH:mm:ss"), tag));
        }
        nodes.AddRange(Branches().OrderBy(n => n.Anchor));
        if (!nodes.Any(IsPicked))
        {
            section = steps.Length > 0 ? Section.Detail : nodes.FirstOrDefault()?.Section ?? Section.Detail;
            showPanel = false;
            Set("compact", "graph");
        }

        RowsOf(flow, GridLength.Auto, Star);
        var head = new DockPanel();
        var iconMark = Glyph("flow", 18, Accent);
        iconMark.Margin = new Thickness(0, 0, 8, 0);
        Dock(head, iconMark, System.Windows.Controls.Dock.Left);
        Dock(head, Label("任务流程", 15, Ink, true), System.Windows.Controls.Dock.Left);
        if (steps.Length > 0)
        {
            var latest = SmallButton("到最新", "locate", () => Select(nodes[steps.Length - 1], open: false));
            AutomationProperties.SetAutomationId(latest, "flow-latest");
            latest.ToolTip = "定位到最后一步";
            Dock(head, latest, System.Windows.Controls.Dock.Right);
            above.Margin = new Thickness(5, 0, 0, 0);
            jumpToFirst = Link(Row(Glyph("up", 15, Sub), above), "回到第一步",
                () => Select(nodes[0], open: false), new Thickness(8, 6, 8, 6));
            jumpToFirst.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(jumpToFirst, "flow-first");
            Dock(head, jumpToFirst, System.Windows.Controls.Dock.Right);
        }
        var counts = Label($"{steps.Length} 步   ·   {nodes.Count - steps.Length} 组资料", 12, Muted);
        counts.Margin = new Thickness(14, 0, 0, 0);
        head.Children.Add(counts);
        Place(flow, Strip(head, new Thickness(16, 5, 12, 5)));
        Place(flow, BuildCanvas(), 1);
        Highlight();
    }

    private bool IsPicked(Node n) => section == n.Section && section switch
    {
        Section.Detail => step == n.Index,
        Section.Proofs => batch == n.Index,
        Section.Art => artIndex == n.Index,
        _ => true
    };

    private void Highlight()
    {
        foreach (var update in highlights) update();
        foreach (FrameworkElement port in ports.Children)
            if (port is System.Windows.Shapes.Ellipse { Tag: Node node } dot)
                dot.Stroke = Ui.Brush(IsPicked(node) ? Accent : Muted);
    }

    private void RevealSelection(bool focus = false)
    {
        if (nodes.FirstOrDefault(IsPicked) is not { } selected) return;
        root.Dispatcher.InvokeAsync(() =>
        {
            var button = targets[selected];
            if (flow.Visibility != Visibility.Visible || !IsPicked(selected)) return;
            if (focus && button.IsVisible) button.Focus();
            Reveal(button);
        }, DispatcherPriority.Loaded);
    }

    private void MoveNode(Node node, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (ArtGraph)
        {
            MoveStage(node, e);
            return;
        }
        bool main = node.Section == Section.Detail;
        var column = nodes.Where(n => (n.Section == Section.Detail) == main).ToList();
        Node? next = e.Key switch
        {
            Key.Up => column.ElementAtOrDefault(column.IndexOf(node) - 1),
            Key.Down => column.ElementAtOrDefault(column.IndexOf(node) + 1),
            Key.Home => column.First(),
            Key.End => column.Last(),
            Key.Right when main => nodes.FirstOrDefault(n => n.Section != Section.Detail && n.Anchor == node.Anchor),
            Key.Left when !main => nodes.FirstOrDefault(n => n.Section == Section.Detail && n.Index == node.Anchor),
            _ => null
        };
        if (next == null) return;
        targets[next].Focus();
        e.Handled = true;
    }

    private static Border TitleStrip(UIElement content)
    {
        var strip = Strip(content, new Thickness(16, 7, 16, 7));
        strip.MinHeight = 53;
        return strip;
    }

    private static Border StepNumber(int index)
    {
        var digits = Label($"{index + 1:00}", 12, "OnPrimary", true);
        digits.TextAlignment = TextAlignment.Center;
        var badge = Box(digits, "Primary", 7, new Thickness(5, 0, 5, 0));
        badge.Height = badge.MinWidth = Ui.Size(26);
        return badge;
    }

    private Button Card(Node node)
    {
        bool main = node.Section == Section.Detail;
        string number = $"{node.Index + 1:00}";
        string shade = Colors(node.Tone).Ink;
        var icon = Tile(node.Icon, node.Tone, 34);
        var title = Label(node.Title, 15, main && node.Tone is "orange" or "red" ? shade : Ink, true);
        var tag = Label(main ? number : node.Tag, 12, main ? Muted : shade, !main);
        var chevron = Glyph("next", 15, Muted);
        string scope = node.Section != Section.Proofs ? "整单" :
            node.Index < 0 ? "当前" : $"第{RoundNumber(node.Index)}次";
        var line = new DockPanel();
        Dock(line, icon, System.Windows.Controls.Dock.Left);
        Dock(line, chevron, System.Windows.Controls.Dock.Right);
        Dock(line, tag, System.Windows.Controls.Dock.Right);
        line.Children.Add(title);

        string glyph = node.Section switch
        {
            Section.Team => "user", Section.Reports => "history", Section.Records => "iterations",
            Section.Proofs => node.Tone == "red" ? "alert" : "proof", _ => "clock"
        };
        var footer = new DockPanel();
        var pic = Glyph(glyph, 15, shade);
        pic.Margin = new Thickness(0, 0, 6, 0);
        Dock(footer, pic, System.Windows.Controls.Dock.Left);
        if (main && node.Tag.Length > 0)
            Dock(footer, Label(node.Tag, 12, node.Tag == "最新" ? Accent : shade, true),
                System.Windows.Controls.Dock.Right);
        footer.Children.Add(Label(node.Footer, 12, Muted));
        var edge = new Border { Height = 1, Background = Ui.Brush("#E7EEEE") };
        var body = new Grid();
        RowsOf(body, Star, GridLength.Auto, GridLength.Auto);
        Place(body, line);
        Place(body, edge, 1);
        Place(body, footer, 2);
        string hint = main ? Join($"第 {node.Index + 1} 步", node.Title, Time(steps[node.Index]), node.Tag)
            : Join(node.Title, node.Tag, node.Footer);
        string id = main ? $"flow-node-{node.Index}" : node.Section == Section.Proofs && node.Index != currentBatch
            ? $"flow-Proofs-{node.Index}" : $"flow-{node.Section}";
        var button = CardFrame(node, body, hint, id);
        arrangeCards.Add(() =>
        {
            button.Width = cardWidth;
            button.Height = cardHeight;
            bool compact = cardHeight < Ui.Size(68);
            var visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            footer.Visibility = edge.Visibility = visibility;
            icon.Height = icon.Width = compact ? 25 : cardHeight < 90 ? 30 : 36;
            icon.Margin = new Thickness(0, 0, compact ? 6 : 11, 0);
            int inset = compact ? 9 : 14;
            body.Margin = new Thickness(inset, 0, inset, 0);
            footer.Height = Math.Clamp(Math.Round(cardHeight * .37), Ui.Size(25), 40);
            if (main)
            {
                title.Text = compact ? number + "  " + node.Title : node.Title;
                tag.Text = compact ? Time(steps[node.Index], "HH:mm:ss") : number;
            }
            else tag.Text = compact ? Join(scope, node.Tag) : node.Tag;
            chevron.Margin = new Thickness(compact ? 0 : 3, 0, -2, 0);
            chevron.Visibility = Visibility.Visible;
            if (compact)
            {
                // Give the action, timestamp and counts priority over the affordance.
                var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
                title.Measure(unbounded);
                tag.Measure(unbounded);
                double room = cardWidth - 2 * inset - 4 - icon.Width - icon.Margin.Right;
                if (title.DesiredSize.Width + tag.DesiredSize.Width + chevron.Width + 5 > room)
                    chevron.Visibility = Visibility.Collapsed;
            }
        });
        return button;
    }

    private Button CardFrame(Node node, FrameworkElement body, string hint, string id,
        string paper = "#FFFFFF", string edge = "#CBD8DE")
    {
        var face = new Border { Child = body, CornerRadius = new CornerRadius(12), Background = Ui.Brush(paper) };
        var glow = new Border { CornerRadius = new CornerRadius(15) };
        var layer = new Grid();
        layer.Children.Add(glow);
        layer.Children.Add(face);
        var button = Link(layer, hint, () => Select(node));
        AutomationProperties.SetAutomationId(button, id);
        button.PreviewKeyDown += (_, e) => MoveNode(node, e);
        button.GotKeyboardFocus += (_, _) => Reveal(button);
        targets.Add(node, button);
        highlights.Add(() =>
        {
            bool active = IsPicked(node);
            AutomationProperties.SetItemStatus(button, active ? "已选中" : "");
            face.BorderBrush = Ui.Brush(active ? "Focus" : edge);
            face.BorderThickness = new Thickness(active ? 2 : 1);
            face.Padding = new Thickness(active ? 0 : 1);
            glow.Margin = active ? new Thickness(-4) : new Thickness(-1, 1, -1, -3);
            glow.Background = Ui.Brush(active ? "#22089B7C" : "#0A2B4355");
        });
        return button;
    }
}
