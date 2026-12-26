using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.OverviewData;

namespace GameProducerWorkbench;

// 提交清单、工序原件和本机工作稿共享同一份索引。展示分组不改变任务状态或验收结论。
internal sealed partial record StudioProof
{
    private static bool IsImage(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant()
        is ".jpg" or ".png" or ".webp" or ".jpeg";
    internal bool Model => System.IO.Path.GetExtension(Path).ToLowerInvariant()
        is ".glb" or ".gltf" or ".blend" or ".obj" or ".fbx" or ".stl" or ".usd" or ".usdz";
    internal bool Selected => (Ready || Model && Status is "info" or "ok") &&
        Source is "画风基准" or "已定稿" or "已采用" or "已交付";
    internal bool Visual => Image || Model;
    internal string ContentKey => Image && Ready ? Digest : Path;

    // 仅按同目录、同模型名识别配套渲染，避免把建模参考图当成模型实显。
    internal StudioProof? Render
    {
        get
        {
            if (!Model || Status is not ("ok" or "info")) return null;
            string stem = System.IO.Path.ChangeExtension(Path, null);
            return Job.Proofs.FirstOrDefault(f => f.Image && f.Ready &&
                System.IO.Path.ChangeExtension(f.Path, null).StartsWith(stem, StringComparison.OrdinalIgnoreCase) &&
                System.IO.Path.ChangeExtension(f.Path, null)[stem.Length..].ToLowerInvariant() is
                    ".preview" or ".render" or "_preview" or "_render" or "-preview" or "-render");
        }
    }

    internal static string Caption(string path)
    {
        var parts = path.Split('/');
        var name = System.IO.Path.GetFileNameWithoutExtension(parts[^1]);
        var title = name.ToLowerInvariant() switch
        {
            "overview" => "总览对照", "faces" => "面部对照", "face" => "面部局部",
            "history" => "历次对照", "front" => "正面", "back" => "背面", "side" => "侧面",
            "preview" => "预览图", "render" => "渲染图", _ => name
        };
        if (parts.Length > 2 && Regex.IsMatch(parts[^2], @"^[vV]\d+$"))
            return Join(parts[^3], parts[^2], title);
        return parts.Length > 1 && title != name ? Join(parts[^2], title) : title;
    }

    private sealed record FileRow(int Index, string Path, string Digest, string Status,
        string Source, bool Result, DateTimeOffset At);

    private static IEnumerable<FileRow> Files(JsonObject task)
    {
        var hashes = Strings(task, "sha256");
        var states = Strings(task, "evidenceStatus");
        int i = 0;
        foreach (var path in Strings(task, "evidence"))
        {
            yield return new(i, path, hashes.ElementAtOrDefault(i) ?? "", states.ElementAtOrDefault(i) ?? "",
                "送审原件", true, default);
            i++;
        }
        if (task["artFlow"] is JsonObject flow)
        {
            foreach (var stage in Rows(flow, "stages"))
            {
                string kind = Field(stage, "status") == "done" ? Id(stage) : "";
                string source = kind switch
                {
                    "feedback" => "已定稿", "direction" when flow["directionGate"]?.GetValue<bool>() == true => "画风基准",
                    "final" => "成品审稿", "studies" => "试稿", "tripo" => "初模", _ => "工序原件"
                };
                foreach (var row in Rows(stage, "evidence"))
                    yield return Read(row, source, source is "已定稿" or "成品审稿" or "画风基准", Time(stage));
            }
        }
        foreach (var row in Rows(task, "artDrafts"))
            yield return Read(row, row["historical"]?.GetValue<bool>() == true ? "历史稿" : "工作稿", false, Time(row));
    }

    private static FileRow Read(JsonObject row, string source, bool result, DateTimeOffset at) =>
        new(int.TryParse(Field(row, "previewIndex"), out int index) ? index : -1,
            Field(row, "path"), Field(row, "sha256"), Field(row, "status"), source, result, at);

    // 原图阅读器也通过这份快照复核任务、文件、编号和摘要，不能将客户端路径交给宿主读取。
    internal static (int Index, string Path, string Digest)[] Images(JsonObject task) =>
        Files(task).Where(f => f.Index >= 0 && f.Status == "ok" && f.Digest.Length > 0 && IsImage(f.Path))
            .Select(f => (f.Index, f.Path, f.Digest)).ToArray();

    // 旧项目可能把选稿仅登记在决定中。仅认已生效、关联本任务且明确点名唯一原件的记录。
    // 只在已发现的文件中匹配，不把记录文本当作读取路径，也不按文件名猜测定稿。
    private static readonly Regex Reference = new(
        @"(?:^|[\s""'“‘(（「])(?<file>(?:Art|Proof)/[^\s""'”’）)」]+?\.(?:png|jpe?g|webp|glb|gltf|blend|obj|fbx|stl|usd[z]?))(?=$|[\s""'”’）)」，。；、,;])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Dictionary<string, (string Source, DateTimeOffset At)> Decisions(ShellJob job, JsonObject[] records)
    {
        var picked = new Dictionary<string, (string, DateTimeOffset)>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in records.Where(r => Field(r, "kind") is "decision" or "change" &&
            Strings(r, "tasks").Contains(job.Id)).OrderBy(r => Time(r, "updatedAt")))
        {
            var state = State(r);
            bool remove = Rejected(state);
            if (!remove && state is not ("已批准" or "已确认" or "已采用" or "已采纳" or "已交付" or "已定稿")) continue;
            var body = First(r, "after", "body").Replace('\\', '/').Replace((char)96, ' ');
            var refs = Reference.Matches(body).Select(m => m.Groups["file"].Value)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if (refs.Length != 1) continue;
            if (remove) { picked.Remove(refs[0]); continue; }
            var source = state switch
            {
                "已定稿" or "已交付" => state,
                "已采用" or "已采纳" => "已采用",
                _ when body.Contains("已选定") || body.Contains("已亲自选定") =>
                    body.Contains("美术基准") || body.Contains("画风") ? "画风基准" : "已采用",
                _ => ""
            };
            if (source != "") picked[refs[0]] = (source, Time(r, "updatedAt"));
        }
        return picked;
    }

    internal static StudioProof[] For(ShellJob job, JsonObject[] records)
    {
        var decisions = Decisions(job, records);
        return Files(job.Row).Where(f => f.Path.Length != 0)
            .Select(f => new StudioProof(job, f.Index, f.Path, f.Digest, f.Status, f.Source, f.Result, f.At))
            .Where(f => f.Visual || f.Source == "送审原件")
            .Select(f => f.Visual && (f.Ready || f.Model && f.Status is "ok" or "info") &&
                decisions.TryGetValue(f.Path, out var choice)
                ? f with { Source = choice.Source, Result = true, At = choice.At } : f)
            .OrderByDescending(f => f.Selected).ThenByDescending(f => f.Source == "已定稿")
            .ThenByDescending(f => f.Result)
            .ThenByDescending(f => f.Source == "成品审稿")
            .ThenByDescending(f => f.Ready || f.Model)
            .DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IEnumerable<StudioProof> Gallery(OverviewScope scope) => scope.Jobs.SelectMany(job => job.Proofs)
        .Where(f => f.Visual)
        .OrderByDescending(f => f.Selected).ThenByDescending(f => f.Source == "已定稿")
        .ThenByDescending(f => f.Result)
        .ThenByDescending(f => f.Path.StartsWith("Art/", StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(f => f.At == default ? f.Job.At : f.At);

    // 送审时往往会复制工作稿，搜索应匹配每个任务，结果只展示一次相同的像素文件。
    internal static StudioProof[] Unique(IEnumerable<StudioProof> files) =>
        files.DistinctBy(f => f.ContentKey, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(f => f.Selected)
            .ThenByDescending(f => f.At == default ? f.Job.At : f.At)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
}
