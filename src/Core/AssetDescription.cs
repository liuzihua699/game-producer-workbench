using System.Text.Json;
namespace TeamProgress.Core;

internal sealed partial class AssetReader
{
    private string Photo(string name) => rows.TryGetValue(name, out var item) && item.Type == "image" && Attach(item) ? item.File!.Id : "";
    private string One(params string[] choices) => choices.Select(Photo).FirstOrDefault(v => v != "") ?? "";

    private readonly Dictionary<string, JsonElement> manifests = new(StringComparer.OrdinalIgnoreCase);
    private JsonElement Manifest(Entry item)
    {
        string directory = Path.GetDirectoryName(item.Path)!;
        if (!manifests.TryGetValue(directory, out var doc))
        {
            var file = Path.Combine(root, directory, "Manifest.json");
            try { doc = io.Read(file, true); }
            catch (Exception ex) when (Recoverable(ex)) { doc = default; }
            manifests[directory] = doc;
        }
        return doc;
    }

    // A revision can reuse the base export's coordinates and materials. Link only
    // an unambiguous pair of registered file hashes. Never follow manifest paths.
    private Entry? BaseExport(Entry item)
    {
        if (item.File?.Format != "FBX" || item.Digest.Length != 64 || Category(item) == "动作") return null;
        var doc = Manifest(item);
        string file = Path.GetFileName(item.Path);
        string digest = doc.Text("base_fbx_sha256");
        if (digest.Length != 64 || doc.Text("mesh") != file
            || !doc.Text("sha256").Equals(item.Digest, StringComparison.OrdinalIgnoreCase)
            || !doc.Rows("reuse").Any(v => v.ValueKind == JsonValueKind.String && v.GetString() == "../Textures")) return null;
        var matches = rows.Values.Where(row => row != item && row.Type == "model" && row.Current
            && row.Digest.Equals(digest, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(row.Path).Equals(file, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 && Attach(matches[0]) ? matches[0] : null;
    }

    private ModelHints? Hints(Entry item)
    {
        if (item.File?.Format != "FBX" || Category(item) == "动作") return null;
        var doc = Manifest(item);
        if (!doc.Rows("files").Any(v => v.ValueKind == JsonValueKind.String && v.GetString() == Path.GetFileName(item.Path))) return null;
        return new(doc.Text("up") == "+Z", doc.Text("facing") == "+X", doc.Prop("mask").ValueKind == JsonValueKind.Object,
            doc.Text("face_material").Contains("FaceAtlas", StringComparison.Ordinal));
    }

    private static string Category(Entry item)
    {
        var path = item.Path;
        bool Has(string text) => path.Contains(text, StringComparison.OrdinalIgnoreCase);
        return item.Type switch
        {
            "video" => "视频",
            "audio" => "音频",
            "text" => "文档",
            "package" => "交付包",
            "model" or "source" when item.Kind == "动作" || Has("/Animations/") => "动作",
            "source" when item.File!.Format is "PSD" or "KRA" => "原画",
            "source" when item.File!.Format is "TGA" or "EXR" or "TIF" or "TIFF" => "贴图",
            "model" or "source" => "模型",
            _ => item.Medium switch
            {
                _ when item.Label == "贴图原件" || Has("/Textures/") => "贴图",
                _ when Has("/contrast/") || Has("/details_hd/") => "检查图",
                "三视图" or "其他图稿" or "" when Has("/Animations/") || Has("QA/Reports/Avatars/") || Has("QA/Reports/Adversaries/") => "检查图",
                _ when Has("/Portraits/") && path.StartsWith("Proof/", StringComparison.OrdinalIgnoreCase) && Has("/Post") => "实机",
                "相约" => "原画",
                "全身原画" or "卡面" or "角色立绘" or "面部局部" or "三视图" or "对照图" or "评审图" or "主视觉"
                    or "遗物" or "风景" or "插画" or "原画" or "角色原画" or "封面" or "概念图" or "纪念物" => "原画",
                "实机" or "场景" or "特效" => item.Medium,
                "模型" or "动作" => "检查图",
                _ when Has("/Illustrations/") || Has("/Concept") || Has("/Studies/") || Has("/Collection/") || Has("/Sketch") || Has("/Portrait") || Has("原画") || Has("立绘") => "原画",
                _ when Has("/Engine/") || Has("Screenshots/") || Has("Preview/") || Has("实机") => "实机",
                _ when Has("/Scenes/") || Has("/Environment/") => "场景",
                _ when Has("/VFX/") || Has("/Effects/") => "特效",
                _ when Has("/Models/") || Has("/Avatars/") || Has("/Adversaries/") => "检查图",
                _ => "其他图稿"
            }
        };
    }

    private (string poster, string rig, string[] textures) Related(Entry row, Entry? original)
    {
        string poster = Photo(row.Poster), rig = "";
        var textures = Array.Empty<string>();
        if (row.Type is not ("model" or "source")) return (poster, rig, textures);

        string file = Path.GetFileNameWithoutExtension(row.Path);
        var sep = row.Path.LastIndexOf('/');
        var dir = row.Path[..sep];
        if (poster == "") poster = One(dir + "/" + file + ".png", dir + "/front.png", dir + "/preview.png", dir + "/render.png");
        if (original != null)
        {
            if (poster == "" && dir.EndsWith("/Delivery", StringComparison.OrdinalIgnoreCase))
                poster = Photo(dir[..^9] + "/FrontNew.png");
            dir = original.Path[..original.Path.LastIndexOf('/')];
        }
        // Only associate an animation with a sibling skeleton from its own export.
        // Textures are passed as known asset IDs. The model loader cannot follow paths.
        if (dir.EndsWith("/Animations", StringComparison.OrdinalIgnoreCase) || dir.EndsWith("/Editable", StringComparison.OrdinalIgnoreCase))
            dir = dir[..dir.LastIndexOf('/')];
        var prefix = dir + "/Textures/";
        if (row.File!.Format == "FBX")
        {
            textures = rows.Values.Where(t => t.Type == "image" && t.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Where(Attach).Take(12).Select(Dependency).ToArray();
            if (Category(row) == "动作")
            {
                var models = rows.Values.Where(t => t.Type == "model" && t.Path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    t.Path.StartsWith(dir + "/SK_", StringComparison.OrdinalIgnoreCase) && !t.Path[(dir.Length + 1)..].Contains('/')).Where(Attach).Take(2).ToArray();
                if (models.Length == 1) rig = Dependency(models[0]);
            }
        }
        if (dir.EndsWith("-Exchange", StringComparison.OrdinalIgnoreCase))
        {
            var folder = dir[..^9];
            if (poster == "" && file.StartsWith("A_", StringComparison.Ordinal))
            {
                var parts = file.Split('_', 3);
                if (parts.Length == 3) poster = One(folder + "/poses/front/" + parts[2] + ".png", folder + "/poses/" + parts[2] + "_00.png");
            }
            if (poster == "" && file.StartsWith("SM_", StringComparison.Ordinal))
                poster = Photo(folder + "/details/" + file.Split('_').Last() + ".png");
            if (poster == "") poster = One(folder + "/bind/front.png", folder + "/bind/three_quarter.png", folder + "/poses/front/Idle.png");
        }
        if (poster == "" && row.File.Format == "GLB" && file.EndsWith("Raw", StringComparison.OrdinalIgnoreCase))
        {
            var who = file[..^3];
            if (row.Path.StartsWith("Proof/" + who + "B/", StringComparison.OrdinalIgnoreCase))
                poster = One("QA/Reports/Avatars/" + who + "/Source01/front.png", "QA/Reports/Adversaries/" + who + "/Source/views/front.png");
        }
        return (poster, rig, textures);
    }

    private Asset Describe(Entry item)
    {
        var file = item.File!;
        string kind = Category(item);
        var original = BaseExport(item);
        var (poster, rig, textures) = Related(item, original);
        bool historical = item.Tasks.Count > 0 && !item.Current || item.Label is "退修稿" or "历史工序" ||
            item.Label.Contains("留档") || item.Label.Contains("未采用");
        var label = !item.Current ? (historical ? "历史记录" : "工作文件") : item.Label;
        if ((kind is "模型" or "视频" or "动作" or "音频") && label == "工序完成") label = "";
        var edition = item.Edition == "未标版本" ? "" : item.Edition;
        if (edition == "" && item.Path.Contains("-Exchange/")) edition = item.Path.Split("-Exchange/")[0].Split('/').Last();
        return new(file.Id, item.Path, item.Title != "" ? item.Title : Path.GetFileNameWithoutExtension(item.Path),
            kind, item.Medium, label, edition, file.Format, item.Type, [.. item.Tasks], item.At, file.Bytes, item.Note,
            poster, rig, textures, historical, [.. item.Origins], Hints(original ?? item));
    }
}
