using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private readonly Action? changeGraph;
    private readonly JsonObject[] stages = [];
    private readonly int currentStage;
    private int artIndex;
    private Button? selectedMode;
    private bool ArtGraph => section == Section.Art;
    private string CompactKey => ArtGraph ? "art.compact" : "compact";
    private string ZoomKey => ArtGraph ? "art.zoom" : "zoom";
    private JsonObject ArtFlow => task["artFlow"]!.AsObject();
    private bool DirectionGate => ArtGraph && stages.Length >= 4 && Flag(ArtFlow, "directionGate") &&
        S(stages[1], "id") == "studies" && S(stages[2], "id") == "critique" && S(stages[3], "id") == "direction";
    private bool DirectionEvidenceOk => DirectionGate && stages.Skip(1).Take(2).All(s =>
        S(s, "status") == "done" && Rows(s, "evidence").Any() && Rows(s, "evidence").All(p => S(p, "status") == "ok"));
    private static bool Flag(JsonObject item, string key) =>
        item[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    internal void FocusMode() => root.Dispatcher.InvokeAsync(() =>
    {
        if (selectedMode is { IsVisible: true }) selectedMode.Focus();
    }, DispatcherPriority.Loaded);

    private Border GraphSwitch()
    {
        Button Mode(bool art, string name)
        {
            bool selected = ArtGraph == art;
            var button = Link(Label(name, 13, selected ? "OnPrimary" : Sub, selected), name, () =>
            {
                if (selected) return;
                Set("diagram", art ? "art" : "task");
                changeGraph?.Invoke();
            }, new Thickness(11, 5, 11, 5));
            AutomationProperties.SetAutomationId(button, art ? "art-mode" : "task-mode");
            if (selected)
            {
                selectedMode = button;
                button.Background = Ui.Brush("Primary");
                AutomationProperties.SetItemStatus(button, "已选中");
            }
            return button;
        }
        var group = Box(Row(Mode(true, "美术工序"), Mode(false, "任务流程")), "#EFF4F4", 9, new Thickness(3));
        group.Margin = new Thickness(2, 0, 12, 0);
        return group;
    }

    private int CurrentStage()
    {
        foreach (var status in new[] { "blocked", "active", "queued" })
        {
            int index = Array.FindIndex(stages, s => S(s, "status") == status);
            if (index >= 0) return index;
        }
        return stages.Length - 1;
    }

    private static (string Label, string Tone) ArtState(JsonObject item) => S(item, "status") switch
    {
        "done" => ("已完成", "green"),
        "skipped" => ("已跳过", "gray"),
        "blocked" => ("阻塞", "red"),
        "active" => ("进行中", "blue"),
        "queued" => ("待开始", "gray"),
        _ => ("未记录", "gray")
    };

    private static string ArtIcon(string id) => id switch
    {
        "studies" => "image", "critique" => "submit", "direction" => "approve",
        "brief" => "book", "concept" => "image", "split" => "iterations", "tripo" => "cube",
        "blender" => "mesh", "material" => "grid", "rig" => "flow", "animation" => "motion",
        "engine" => "screen", "qa" => "tasks", "review" or "final" => "submit", "feedback" => "discussion",
        _ => "target"
    };

    private void BuildArtGraph()
    {
        for (int i = 0; i < stages.Length; i++)
        {
            var item = stages[i];
            var (state, tone) = ArtState(item);
            if (S(item, "status") == "queued")
            {
                var last = Rows(item, "history").LastOrDefault(h => S(h, "action") != "assign");
                if (last != null && S(last, "action") is "rework" or "invalidate")
                    (state, tone) = (S(last, "action") == "rework" ? "已退回" : "待重做", "orange");
                else if (i == currentStage) tone = "blue";
            }
            if (S(item, "id") == "feedback" && S(item, "status") == "done" &&
                Rows(item, "history").LastOrDefault() is { } final && Flag(final, "confirmed"))
                state = "已定稿";
            if (DirectionGate && S(item, "id") == "direction")
            {
                if (S(item, "status") == "done") state = "画风已选";
                else if (i == currentStage && S(item, "status") != "blocked")
                    (state, tone) = DirectionEvidenceOk ? ("等你选稿", "orange") : ("核对原件", "red");
            }
            nodes.Add(new Node(Section.Art, i, i, S(item, "title"), ArtIcon(S(item, "id")),
                tone, First(Role(item), "待分派"), state));
        }

        RowsOf(flow, GridLength.Auto, Star);
        var head = new DockPanel();
        var latest = SmallButton("定位当前", "locate", () => Select(nodes[currentStage], open: false));
        latest.ToolTip = Join("定位当前", nodes[currentStage].Title, nodes[currentStage].Tag);
        AutomationProperties.SetAutomationId(latest, "art-current");
        Dock(head, latest, System.Windows.Controls.Dock.Right);
        TaskGallery(head, "art-compare");
        var icon = Glyph("iterations", 18, Accent);
        icon.Margin = new Thickness(0, 0, 9, 0);
        Dock(head, icon, System.Windows.Controls.Dock.Left);

        int done = stages.Count(s => S(s, "status") == "done");
        int skipped = stages.Count(s => S(s, "status") == "skipped");
        var progress = Label(Join($"已完成 {done} / {stages.Length}", skipped == 0 ? "" : $"跳过 {skipped}"), 12, Muted);
        progress.Margin = new Thickness(12, 0, 10, 0);
        Dock(head, progress, System.Windows.Controls.Dock.Right);
        var title = Label(First(S(ArtFlow, "title"), "美术工序"), 15, Ink, true);
        title.ToolTip = Join(title.Text, "修订 " + S(ArtFlow, "rev"));
        head.Children.Add(title);
        Place(flow, Strip(head, new Thickness(16, 5, 12, 5)));
        Place(flow, BuildCanvas(), 1);
        Highlight();
    }

    private WrapPanel ArtBudget()
    {
        if (!stages.Any(s => S(s, "id") == "tripo")) return new WrapPanel();
        string Credits(string key) => First(S(ArtFlow, key), "—");
        string spent = $"积分  {Credits("spent")} / {Credits("budget")}";
        string reserved = $"占用 {Credits("reserved")}";
        bool over = Flag(ArtFlow, "overBudget"), pending = Flag(ArtFlow, "pending");
        string warning = Join(over ? "超预算" : "", pending ? "待核对" : "");
        string ink = over ? Colors("red").Ink : pending ? Colors("orange").Ink : Sub;
        var legend = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        legend.Children.Add(Row(Glyph("chart", 16, Muted), Label("  " + spent, 12, Sub)));
        var hold = Label(reserved, 12, Sub);
        hold.Margin = new Thickness(14, 0, 0, 0);
        legend.Children.Add(hold);
        if (warning != "")
        {
            var notice = Row(Glyph("alert", 16, ink), Label("  " + warning, 12, ink, true));
            notice.Margin = new Thickness(14, 0, 0, 0);
            legend.Children.Add(notice);
        }
        legend.ToolTip = Join(spent, reserved, warning) + "\n整项美术工序的实扣 / 预算。占用包含尚未确认扣款的预留积分。";
        AutomationProperties.SetAutomationId(legend, "art-budget");
        return legend;
    }
}
