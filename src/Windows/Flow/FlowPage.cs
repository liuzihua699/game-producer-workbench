using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameProducerWorkbench;

public static class FlowPage
{
    internal static bool HasArt(JsonObject task) => task["artFlow"] is JsonObject art &&
        art["stages"] is JsonArray { Count: > 0 } stages && stages.All(s => s is JsonObject item &&
            !string.IsNullOrWhiteSpace(item["id"]?.ToString()) && !string.IsNullOrWhiteSpace(item["title"]?.ToString()));

    internal static void ClearPreview(Dictionary<string, string> memory, string id)
    {
        string prefix = $"flow.{id}.";
        foreach (var key in new[] { "proofDirect", "proofIndex", "proofFile", "proofDigest", "proofOrigin" })
            memory.Remove(prefix + key);
    }

    public static FrameworkElement Build(DeskContext ctx)
    {
        var task = (ctx.Data["tasks"] as JsonArray)?.OfType<JsonObject>()
            .FirstOrDefault(t => t["id"]?.ToString() == ctx.Id);
        if (task != null)
        {
            if (!HasArt(task)) return new FlowView(ctx, task).Build();
            // Only one graph is mounted. Switching diagrams doesn't push a new reader
            // onto the navigation stack or keep its previous listeners alive.
            var frame = new Border();
            void Show(bool focus)
            {
                var view = new FlowView(ctx, task, () => Show(true));
                var page = view.Build();
                frame.Child = page;
                frame.Resources["desk.try-escape"] = page.Resources["desk.try-escape"];
                if (focus) view.FocusMode();
            }
            Show(false);
            return frame;
        }

        var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center };
        empty.Children.Add(Ui.Text("没有找到该任务", 18, bold: true));
        var back = Ui.Button("查看任务清单", () => ctx.Go("tasks"), "tasks");
        back.Margin = new Thickness(0, 16, 0, 0);
        empty.Children.Add(back);
        return empty;
    }
}

// All UI state belongs to this route. Only simple view preferences survive a rebuild.
internal sealed partial class FlowView
{
    private const string Ink = "#202831", Sub = "#53606F", Muted = "#5B707C",
        Accent = "#087D68", Mint = "#E2F4EE", Line = "#DFE7E8", Pale = "#F6F9F9";
    private enum Section { Detail, Team, Reports, Proofs, Records, Art }

    private readonly DeskContext ctx;
    private readonly JsonObject task;
    private readonly JsonObject[] steps, people, reports, records;
    private readonly JsonObject[] outcomes;
    private readonly Dictionary<string, string> roles;
    private readonly Grid root = new() { Background = Ui.Brush("#FFFFFF"), ClipToBounds = true };
    private readonly Grid workspace = new();
    private readonly Grid flow = new();
    private readonly Grid panel = new();
    private readonly Grid headings = new();
    private readonly Grid panelHeader = new();
    private readonly ScrollViewer panelScroll = Scroller("详情");
    private bool narrow, showPanel;
    private Section section;
    private int step, batch;
    private readonly int currentBatch;
    private readonly bool directPreview;

    private static string S(JsonObject obj, string key) => obj[key]?.ToString() ?? "";
    private static string[] Values(JsonObject obj, string key) =>
        (obj[key] as JsonArray)?.Select(x => x?.ToString() ?? "").ToArray() ?? [];
    private static IEnumerable<JsonObject> Rows(JsonObject obj, string key) =>
        (obj[key] as JsonArray)?.OfType<JsonObject>() ?? [];
    private string Field(string name) => S(task, name);
    private string Get(string name) => ctx.Memory.GetValueOrDefault($"flow.{ctx.Id}.{name}", "");
    private void Set(string name, string value) => ctx.Memory[$"flow.{ctx.Id}.{name}"] = value;
    private string Role(JsonObject item) => roles.GetValueOrDefault(S(item, "role"), S(item, "role"));
    private static bool Archived(JsonObject item) => item["archived"]?.GetValue<bool>() == true;
    private static DateTimeOffset When(JsonObject row, string field = "at") =>
        DateTimeOffset.TryParse(S(row, field), CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value.ToLocalTime() : DateTimeOffset.MinValue;
    private static string Time(JsonObject row, string format = "yyyy-MM-dd HH:mm:ss", string field = "at") =>
        When(row, field) is var stamp && stamp != DateTimeOffset.MinValue
            ? stamp.ToString(format, CultureInfo.InvariantCulture) : "时间未记录";
    private static string Join(params string[] items) => string.Join(" · ", items.Where(s => s.Length != 0));
    private static string First(params string[] items) => items.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
    private bool Live => Field("status") is "active" or "review";
    private bool Discuss => Field("status") == "queued" &&
        (Field("milestone").Contains("讨论") || records.Any(r => !Archived(r)
            && S(r, "kind") == "discussion" && S(r, "state") == "待讨论"));
    private string Status => Field("status") switch
    {
        "queued" => Discuss ? "待讨论" : "待派单", "active" => "进行中", "review" => "待复核",
        "blocked" => "已暂停", "cancelled" => "已取消", "done" => "已完成", _ => "状态未记录"
    };
    private static string Tone(string state) => state switch
    {
        "已撤回" or "已取消" or "内容已变" or "无法核对" => "red",
        "未采纳" or "待讨论" or "等待新回报" or "已暂停" or "等待中" or "待派单" => "orange",
        "已采用" or "已采纳" or "进行中" or "处理中" or "已完成" or "校验通过" => "green",
        "复核中" or "待复核" or "已确认" => "blue", _ => "gray"
    };
    private static string Kind(JsonObject item) => S(item, "kind") switch
    {
        "decision" => "决定", "discussion" => "讨论", "change" => "变更",
        "iteration" => "迭代", "memory" => "记忆", _ => "记录"
    };
    private static string ActionTitle(JsonObject item) => S(item, "action") switch
    {
        "new" => "创建任务", "start" => "开始工作", "block" => "暂停任务", "resume" => "恢复任务",
        "review" => "提交复核", "rework" => "退回修改", "approve" => "复核通过", "cancel" => "取消任务",
        _ => First(S(item, "action"), "任务单")
    };

    public FlowView(DeskContext context, JsonObject source, Action? changeGraph = null)
    {
        ctx = context;
        task = source;
        directPreview = Get("proofDirect") == "1";
        steps = Rows(task, "history").ToArray();
        roles = Rows(ctx.Data, "roles").ToDictionary(r => S(r, "id"), r => S(r, "name"));
        people = Rows(ctx.Data, "participation").Where(p => S(p, "task") == ctx.Id)
            .OrderBy(p => S(p, "part") switch { "主责" => 0, "参与" => 1, _ => 2 }).ToArray();
        // The service supplies oldest first, including ties at second precision.
        reports = Rows(ctx.Data, "activity").Where(a => S(a, "task") == ctx.Id).Reverse().ToArray();
        records = Rows(ctx.Data, "records").Where(r => Values(r, "tasks").Contains(ctx.Id))
            .OrderBy(Archived).ThenByDescending(r => When(r, "updatedAt"))
            .ThenByDescending(r => S(r, "id")).ToArray();
        outcomes = records.Where(r => !Archived(r) && (Discuss ?
            S(r, "kind") == "discussion" && S(r, "state") == "待讨论" : S(r, "kind") == "change")).ToArray();
        step = int.TryParse(Get("step"), out int i) && i >= 0 && i < steps.Length ? i : steps.Length - 1;
        section = Enum.TryParse<Section>(Get("tab"), out var t) && Enum.IsDefined(t) && t != Section.Art
            ? t : Section.Detail;
        this.changeGraph = changeGraph;
        if (!directPreview && changeGraph != null && Get("diagram") != "task")
        {
            section = Section.Art;
            stages = Rows(ArtFlow, "stages").ToArray();
            currentStage = CurrentStage();
            artIndex = Array.FindIndex(stages, item => S(item, "id") == Get("art.stage"));
            if (artIndex < 0) artIndex = currentStage;
        }
        // Results links describe the current manifest. A preview already opened from
        // this graph may instead refer to a file shared by two review rounds.
        currentBatch = Array.FindLastIndex(steps, item => S(item, "action") == "review" &&
            Values(item, "evidence").SequenceEqual(Values(task, "evidence")) &&
            Values(item, "sha256").SequenceEqual(Values(task, "sha256")));
        if (!directPreview && section == Section.Proofs && Get("proofIndex") != "" && Get("proofOrigin") != PreviewKey)
            Set("batch", currentBatch.ToString(CultureInfo.InvariantCulture));
        batch = int.TryParse(Get("batch"), out int saved) && saved >= 0 && saved < steps.Length &&
            S(steps[saved], "action") == "review" ? saved : currentBatch;
        showPanel = Get(CompactKey) == "panel";
    }

    public FrameworkElement Build()
    {
        RowsOf(root, GridLength.Auto, Star);
        root.Resources["desk.try-escape"] = new Func<bool>(TryEscape);
        root.PreviewKeyDown += OnKey;
        root.Loaded += OnLoad;
        root.Unloaded += OnUnload;
        // A direct preview borrows this reader only for the original. Do not
        // mount a task panel below it or disturb the user's previous selection.
        if (directPreview) return root;
        Place(root, headings);
        Place(root, workspace, 1);
        ColumnsOf(workspace, Star, GridLength.Auto);
        Place(workspace, flow);
        Place(workspace, panel, column: 1);
        RowsOf(panel, GridLength.Auto, Star);
        Place(panel, panelHeader);
        Place(panel, panelScroll, 1);
        var rail = new Border { Width = 1, Background = Ui.Brush(Line), HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRowSpan(rail, 2);
        panel.Children.Add(rail);
        panelScroll.ScrollChanged += (_, e) =>
        {
            if (!restoring && e.OriginalSource == panelScroll && panelScroll.IsVisible)
                Set(PanelPosition, e.VerticalOffset.ToString(CultureInfo.InvariantCulture));
        };
        BuildHeader();
        if (ArtGraph) BuildArtGraph();
        else BuildTimeline();
        panel.Visibility = showPanel ? Visibility.Visible : Visibility.Collapsed;
        if (showPanel) BuildPanel();
        root.SizeChanged += (_, e) => ArrangePage(e.NewSize.Width);
        return root;
    }

    private void OnLoad(object sender, RoutedEventArgs e)
    {
        if (!directPreview)
        {
            if (Live) ctx.Session.Checked += CheckFreshness;
            RevealSelection();
        }
        RestorePreview();
    }

    private void OnUnload(object sender, RoutedEventArgs e)
    {
        ctx.Session.Checked -= CheckFreshness;
        if (preview != null) root.Children.Remove(preview);
        preview = null;
        invoker = null;
        workspace.IsEnabled = headings.IsEnabled = true;
    }

    private void ArrangePage(double width)
    {
        bool compact = width < 956;
        if (compact != narrow)
        {
            narrow = compact;
            BuildHeader();
        }
        panel.Width = narrow ? width : Math.Clamp(Math.Round(width * .37), 382, 556);
        flow.Visibility = narrow && showPanel ? Visibility.Collapsed : Visibility.Visible;
        panel.Visibility = showPanel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseDetails()
    {
        showPanel = false;
        Set(CompactKey, "graph");
        ArrangePage(root.ActualWidth);
        RevealSelection(focus: true);
    }

    private void CopyFeedback() => ctx.Copy(
        $"关于 {ctx.Id}《{Field("title")}》的反馈\n任务状态为{Status}。\n我看到的结果是……\n希望保留……\n还需核实……\n请制作人先记录为讨论，等我确认范围再开工。");

    private void BuildHeader()
    {
        var bar = new DockPanel();
        if (narrow)
        {
            Dock(bar, IconButton("copy", "复制反馈模板", CopyFeedback), System.Windows.Controls.Dock.Right);
        }
        else
        {
            var feedback = Ui.Button("复制反馈", CopyFeedback, "copy");
            feedback.ToolTip = "复制反馈模板，在与制作人的对话里补充意见";
            Dock(bar, feedback, System.Windows.Controls.Dock.Right);
        }
        if (changeGraph != null) Dock(bar, GraphSwitch(), System.Windows.Controls.Dock.Right);
        var id = Label(ctx.Id, 12, Accent, true);
        id.MaxWidth = Ui.Size(12) * 9;
        id.ToolTip = ctx.Id;
        Dock(bar, Box(id, Mint, 6, new Thickness(9, 5, 9, 5)), System.Windows.Controls.Dock.Left);
        var state = Ui.Badge(Status, Tone(Status));
        if (changeGraph != null) state.ToolTip = "整项任务 · " + Status;
        state.VerticalAlignment = VerticalAlignment.Center;
        state.Margin = new Thickness(8, 0, 14, 0);
        Dock(bar, state, System.Windows.Controls.Dock.Right);
        var title = Label(Field("title"), 16, Ink, true);
        title.Margin = new Thickness(12, 0, 6, 0);
        title.ToolTip = Join(Field("title"), Field("milestone"), "主责 " + Field("owner"));
        bar.Children.Add(title);
        Replace(headings, Strip(bar, narrow ? new Thickness(13, 6, 10, 6) : new Thickness(18, 9, 18, 9)));
    }

    private void Select(Node node, bool open = true)
    {
        bool changed = !IsPicked(node);
        section = node.Section;
        if (section == Section.Detail)
        {
            step = node.Index;
            // Once the reader picks an entry, appending a new action must not move them.
            Set("step", step.ToString(CultureInfo.InvariantCulture));
        }
        if (section == Section.Proofs)
        {
            batch = node.Index;
            Set("batch", batch.ToString(CultureInfo.InvariantCulture));
        }
        if (ArtGraph)
        {
            artIndex = node.Index;
            Set("art.stage", S(stages[artIndex], "id"));
        }
        else Set("tab", section.ToString());
        Highlight();
        if (showPanel && changed || !showPanel && open) BuildPanel();
        if (!showPanel && open)
        {
            showPanel = true;
            Set(CompactKey, "panel");
            ArrangePage(root.ActualWidth);
        }
        if (narrow && showPanel) panelScroll.Focus();
        else RevealSelection();
    }

    private bool TryEscape()
    {
        if (preview != null) ClosePreview();
        else if (showPanel) CloseDetails();
        else return false;
        return true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) e.Handled = TryEscape();
        else if (preview == null && flow.IsVisible && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            switch (e.Key)
            {
                case Key.OemPlus: case Key.Add: ZoomBy(1); break;
                case Key.OemMinus: case Key.Subtract: ZoomBy(-1); break;
                case Key.D0: case Key.NumPad0: FitGraph(); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
