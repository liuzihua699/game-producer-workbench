using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private static string ArtAction(JsonObject entry) => S(entry, "action") switch
    {
        "start" => "开始", "resume" => "恢复", "block" => "阻塞", "skip" => "跳过",
        "done" => "完成", "rework" => "退回修改", "invalidate" => "上游退回",
        "assign" => "改派", "reserve" => "预留积分", "settle" => "核对积分",
        "authorize" => "登记授权", "revoke" => "撤销授权",
        _ => First(S(entry, "action"), "记录")
    };

    private void ArtDetails(StackPanel body, JsonObject item)
    {
        string id = S(item, "id");
        var history = Rows(item, "history");
        if (DirectionGate && id is "studies" or "critique" or "direction")
        {
            string tip = id switch
            {
                "studies" => "同一主体、同一尺寸，比较轮廓、表演、线条与用色。已有认可的基准图可沿用。",
                "critique" => "请未参与试稿的人对照目标与反例，说明哪张适合游戏、哪些地方需要改。",
                _ when S(item, "status") == "done" => "已选定画风。成品定稿与外发授权单独记录。",
                _ when S(stages[2], "status") != "done" => "等独立审美复核完成，再选定画风。",
                _ when !DirectionEvidenceOk => "试稿或审美复核原件发生变化，请先核对原件或退回重做。",
                _ => "看完对照后，在对话中告诉制作人选哪张、想保留什么。也可以全部退回。"
            };
            Add(body, Box(Body(tip, 13, Accent, true), Mint, 9, new Thickness(12)), 14);
            if (id == "direction" && S(stages[2], "status") == "done")
            {
                Block(body, "审美复核意见", S(stages[2], "note"), "submit");
                Add(body, SmallButton("查看复核报告", "file", () => Select(nodes[2])), 14);
            }
        }
        var images = ArtImages(item);
        if (images.Length > 1) Add(body, CompareButton(images, "stage-compare"), 14);
        Fact(body, "负责人", First(Role(item), "待分派"), "user");
        if (S(item, "at") != "") Fact(body, "更新时间", Time(item), "clock");
        if (Flag(item, "optional")) Fact(body, "工序要求", "可跳过", "flow");
        if (id == "tripo")
        {
            var approvals = Rows(ArtFlow, "authorizations");
            history = history.Concat(approvals);
            Fact(body, "授权记录", First(S(ArtFlow, "authorization"),
                approvals.Any() ? "授权已撤销" : "未登记授权"), "lock");
            if (Flag(ArtFlow, "pending"))
                Add(body, Body("尚有扣款待核对，确认前不可重试。", 13, Colors("orange").Ink));
            if (Flag(ArtFlow, "overBudget"))
                Add(body, Body("已超预算，暂停预留新积分。", 13, Colors("red").Ink));
        }
        if (S(item, "status") == "blocked")
        {
            var block = history.LastOrDefault(e => S(e, "action") == "block" || S(e, "result") == "unknown");
            if (block != null) Block(body, "阻塞原因", S(block, "note"), "alert");
            if (block == null || S(block, "note") != S(item, "note"))
                Block(body, "工序记录", S(item, "note"), "discussion");
        }
        else Block(body, "工序记录", S(item, "note"), "discussion");

        var evidence = Rows(item, "evidence").ToArray();
        if (evidence.Length > 0)
        {
            Heading(body, "本工序证据", "proof", evidence.Length);
            for (int i = 0; i < evidence.Length; i++) ArtProof(body, id, i, evidence[i]);
        }
        else if (S(item, "status") == "active" && images.Length == 0 && TaskImages.Length > 0)
        {
            var all = CompareButton(TaskImages, "stage-task-images", $"查看任务图片 · {TaskImages.Length}");
            all.ToolTip = "本工序尚未登记原件，可查看同一任务下的图片和过程稿";
            Add(body, all, 17);
        }
        else if (!(DirectionGate && id == "direction")) Add(body, Body("本工序尚无证据。", 13, Muted), 17);

        var charges = Rows(ArtFlow, "charges").Where(c => S(c, "stage") == id).ToArray();
        if (id == "tripo" || charges.Length > 0)
        {
            Rule(body);
            Heading(body, "积分记录", "chart", charges.Length);
            foreach (var charge in charges.Reverse()) ArtCharge(body, charge);
        }

        var events = history.OrderByDescending(e => int.TryParse(S(e, "rev"), out int rev) ? rev : 0).ToArray();
        if (events.Length == 0) return;
        Rule(body);
        var entries = new StackPanel();
        var fold = Fold("art.history." + id, $"工序历史 · {events.Length} 条", entries);
        AutomationProperties.SetAutomationId(fold, "art-history-" + id);
        void Populate()
        {
            if (entries.Children.Count != 0) return;
            foreach (var entry in events) ArtEvent(entries, entry);
        }
        fold.Expanded += (_, _) => Populate();
        if (fold.IsExpanded) Populate();
        Add(body, fold);
    }

    private void ArtEvent(StackPanel entries, JsonObject entry)
    {
        string Person(string field) => roles.GetValueOrDefault(S(entry, field), S(entry, field));
        string details = S(entry, "action") switch
        {
            "assign" => Person("previousRole") + " → " + Role(entry),
            "rework" or "invalidate" when Person("reviewer") != "" => "复核人 " + Person("reviewer"),
            "authorize" => $"上限 {S(entry, "budget")} 积分",
            "reserve" => Join(S(entry, "ref"), S(entry, "amount") + " 积分"),
            "settle" => Join(S(entry, "ref"), S(entry, "result") switch
            {
                "unknown" => "待核对", "released" => "已释放", "spent" => "已核实", _ => ""
            }),
            "done" when Flag(entry, "confirmed") && S(entry, "stage") == "direction" => "用户已选定画风",
            "done" when Flag(entry, "established") => "沿用已确认的基准图",
            "done" when Flag(entry, "confirmed") => "用户已确认定稿",
            _ => Role(entry)
        };
        var (_, tone) = ArtState(entry);
        var card = new StackPanel();
        Add(card, Body(Join(ArtAction(entry), details), 13, Colors(tone).Ink, true), 4);
        Add(card, Body(Join(Time(entry), "修订 " + S(entry, "rev")), 12, Muted), 3);
        if (S(entry, "note") != "") Add(card, Body(S(entry, "note")), 4);
        // 历史文件只保留原路径和摘要值。
        // 禁止用已失效的送审编号向宿主请求新文件。
        foreach (var proof in Rows(entry, "evidence"))
        {
            Add(card, Body(S(proof, "path"), 12, Sub), 2);
            Add(card, Body("SHA-256  " + S(proof, "sha256"), 12, Muted), 4);
        }
        Add(entries, Box(card, Pale, 8, new Thickness(11)));
    }

    private static void ArtCharge(StackPanel body, JsonObject charge)
    {
        string amount = S(charge, "amount");
        var (state, tone) = S(charge, "status") switch
        {
            "reserved" => ($"预留 {amount}", "blue"),
            "unknown" => ($"扣款待核对 · 占用 {amount}", "orange"),
            "spent" => ($"实扣 {S(charge, "spent")}", "green"),
            "released" => ($"已释放 {amount}", "gray"),
            _ => ("状态未记录", "gray")
        };
        var card = new StackPanel();
        Add(card, Body(Join(S(charge, "ref"), state + " 积分"), 13, Colors(tone).Ink, true), 4);
        if (S(charge, "at") != "") Add(card, Body(Time(charge), 12, Muted), 4);
        if (S(charge, "note") != "") Add(card, Body(S(charge, "note")), 0);
        Add(body, Box(card, Pale, 8, new Thickness(11)), 12);
    }

    // 宿主为已核验的美术原件单独分配一组序号。
    // 即使模型的摘要值已核验，也可能不支持预览。
    private static int? ArtPreviewIndex(JsonObject proof) =>
        S(proof, "status") == "ok" && S(proof, "path").Length > 0 && S(proof, "sha256").Length > 0 &&
        int.TryParse(S(proof, "previewIndex"), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
        index >= 1_000_000_000 ? index : null;

    private void ArtProof(StackPanel body, string id, int i, JsonObject proof)
    {
        string file = S(proof, "path"), digest = S(proof, "sha256");
        string status = S(proof, "status") switch
        {
            "ok" => "校验通过", "missing" => "无法核对", "changed" => "内容已变", _ => "未校验"
        };
        Add(body, Body(file, 13, Ink, true), 5);
        var row = new DockPanel();
        if (ArtPreviewIndex(proof) is int index)
        {
            var button = SmallButton("预览原件", "file", () => OpenPreview(index, file, digest));
            button.Background = Ui.Brush("#F0F6F5");
            AutomationProperties.SetName(button, "预览原件 · " + FileLabel(file));
            AutomationProperties.SetAutomationId(button, $"art-preview-{id}-{i}");
            Dock(row, button, System.Windows.Controls.Dock.Right);
        }
        else if (S(proof, "status") == "ok")
            Dock(row, Label("仅供核对", 12, Muted), System.Windows.Controls.Dock.Right);
        row.Children.Add(Ui.Badge(status, Tone(status)));
        Add(body, row, 5);
        Add(body, Fold($"digest.{PanelPosition}.{i}", "SHA-256", Body(First(digest, "未登记"), 12, Sub)), 17);
    }
}
