using TeamProgress.Core;

internal sealed class Sample : IDisposable
{
    internal readonly string Root = Path.Combine(Path.GetTempPath(), "TeamProgress_Check_" + Guid.NewGuid().ToString("N"));
    internal string Registry => Path.Combine(Root, "projects.json");
    internal string Project(string id) => Path.Combine(Root, id);
    internal string Catalog(string file) => Path.Combine(Project("a"), "Production", "Desk", "catalog", file + ".json");
    internal string Tasks => Path.Combine(Project("a"), "Production", "Tasks");
    internal string Records => Path.Combine(Project("a"), "Production", "Records");
    internal string Art => Path.Combine(Records, "art.json");
    internal string Desk => Path.Combine(Records, "desk.json");
    internal string Job(int number) => Path.Combine(Tasks, $"TEST-{number:D3}.json");
    internal ProjectSource Source => new(Registry);
    internal const string Start = "2025-01-01T00:00:00+08:00";

    internal Sample()
    {
        Directory.CreateDirectory(Root);
        foreach (var id in new[] { "a", "b" })
        {
            var prod = Path.Combine(Project(id), "Production");
            var catalog = Directory.CreateDirectory(Path.Combine(prod, "Desk", "catalog")).FullName;
            Directory.CreateDirectory(Path.Combine(prod, "Records"));
            Directory.CreateDirectory(Path.Combine(prod, "Tasks"));
            Write(Path.Combine(catalog, "project.json"), new { id, name = "同名项目", key = "TEST" });
            Write(Path.Combine(catalog, "roles.json"), new[]
            {
                new {id="r",name="设计",aliases=new[]{"设计","设计师"}},
                new {id="q",name="复核",aliases=new[]{"验收","复核"}}
            });
            Write(Path.Combine(catalog, "maintenance.json"), new { tasks = new[] { "TEST-099" }, records = Array.Empty<string>() });
            Write(Path.Combine(prod, "Records", "desk.json"), new { schema = 1, activity = Array.Empty<object>(), records = new { } });
        }
        Register();
    }

    internal void Register(bool archive = false) => Write(Registry, new
    {
        schema = 1,
        projects = new[]{
            new {id="a",key="TEST",name="同名项目",root=Project("a"),archived=archive},
            new {id="b",key="TEST",name="同名项目",root=Project("b"),archived=false}}
    });

    internal static void Write(string path, object payload)
    {
        File.WriteAllText(path + ".new", Wire.Encode(payload));
        File.Move(path + ".new", path, true);
    }
    internal void SetJob(int number, string title = "当前", string status = "active", bool upkeep = false)
    {
        Write(Job(number), new
        {
            id = $"TEST-{number:D3}",
            title,
            owner = "设计师",
            reviewer = "自由文本",
            status,
            maintenance = upkeep,
            history = new[] { new { action = "new", at = Start } },
            accept = new[] { "能够核对" },
            evidence = new[] { @"\\unavailable.invalid\share\sample.png" },
            artFlow = new { stages = new[] { new { id = "forged" } } }
        });
    }
    internal void SetReports()
    {
        Write(Desk, new
        {
            schema = 1,
            records = new Dictionary<string, object>
            {
                ["IT-01"] = new[] { new { kind = "iteration", state = "进行中", title = "工作", version = "1.2.3", createdAt = Start } },
                ["IT-02"] = new[] { new { kind = "iteration", state = "进行中", title = "维护", version = "9", createdAt = "2025-06-02T12:00:00Z", tasks = new[] { "TEST-099" } } }
            },
            activity = new[]{
                new{task="TEST-001",role="r",agent="agent",phase="done",text="旧同号任务",at="2024-01-01T00:00:00Z"},
                new{task="TEST-001",role="r",agent="agent",phase="working",text="较新",at="2025-01-02T00:05:00Z"},
                new{task="TEST-001",role="q",agent="",phase="waiting",text="较早",at="2025-01-01T00:01:00Z"}
            }
        });
        Write(Catalog("participation"), new[] { new { task = "TEST-001", role = "q", agent = "agent2", part = "复核", report = "安排" } });
    }
    internal void Stages(string[] actions, string createdAt = Start, string projectId = "a")
    {
        var steps = new[] { "design", "tripo", "test" }.Select(id => new { id, title = id, role = "r" });
        var events = actions.Select((eventName, i) =>
        {
            var parts = eventName.Split(':');
            return new
            {
                stage = parts[0],
                action = parts[1],
                note = "备注" + i,
                role = "q",
                result = parts.Length > 2 ? parts[2] : "",
                at = $"2025-01-02T00:{i:D2}:00Z"
            };
        });
        Write(Art, new
        {
            schema = 1,
            projectId,
            flows = new Dictionary<string, object>
            {
                ["TEST-001"] = new { taskCreatedAt = createdAt, stages = steps, events }
            }
        });
    }

    internal void Outputs()
    {
        string name = "Proof/Studies/art.png";
        string other = "Proof/notes.txt";
        string third = "Deliverables/Test.zip";
        byte[] pixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        foreach (var folder in new[] { "Proof/Studies", "Art", "Deliverables", "Production/Reports/Showcase" })
            Directory.CreateDirectory(Path.Combine(Project("a"), folder));
        File.WriteAllBytes(Path.Combine(Project("a"), name), pixel);
        File.WriteAllBytes(Path.Combine(Project("a"), "Art/wip.png"), pixel);
        File.WriteAllText(Path.Combine(Project("a"), other), "<h1>first iteration</h1>");
        File.WriteAllText(Path.Combine(Project("a"), third), "metadata only");
        File.WriteAllText(Path.Combine(Project("a"), "Production/Reports/Showcase/index-data.js"),
            "window.TEST_SHOWCASE = " + Wire.Encode(new
            {
                images = new[]{new{
                url="../../../"+name,title="登记原画", medium="角色立绘",label="正式选稿",version="B",refs=new[]{new{task="TEST-001"}}
            }}
            }) + ";");
        Write(Catalog("roles"), new[]{
            new{id="r",name="设计",group="视觉",mission="设计角色",aliases=new[]{"设计师"},deliverables="设计稿",review="复核"},
            new{id="e",name="待命岗位",group="设计",mission="未分配工作",aliases=Array.Empty<string>(),deliverables="",review=""}
        });
        foreach (var (id, path, milestone) in new[] { (1, name, "IT-02"), (2, other, ""), (3, third, "") })
        {
            string sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Project("a"), path))));
            Write(Job(id), new
            {
                id = $"TEST-{id:D3}",
                title = "版本任务 " + id,
                owner = "设计师",
                milestone,
                status = id == 2 ? "done" : "review",
                changes = id == 2 ? "已完成文字校验" : "",
                history = new[] { new { action = "new", at = Start } },
                evidence = new[] { path, "Proof/../../b/secret.png", "Art/bad:stream.png", "https://example.invalid/secret.png", @"\\other\drive\test.png" },
                sha256 = new[] { sha }
            });
        }
        Write(Desk, new
        {
            schema = 1,
            activity = Array.Empty<object>(),
            records = new Dictionary<string, object>
            {
                ["IT-01"] = new[] { new { kind = "iteration", state = "完成", title = "旧版", version = "0.1", createdAt = Start, tasks = new[] { "TEST-002" }, archived = true } },
                ["IT-02"] = new[] { new { kind = "iteration", state = "进行中", title = "本轮", version = "0.2", createdAt = Start } },
                ["CH-01"] = new[] { new { kind = "change", iteration = "IT-02", title = "更新码头标志", reason = "夜间不易看清",
                    body = "标志返工", outcome = "换用高对比配色", tasks = new[] { "TEST-003" }, createdAt = Start } }
            }
        });
    }

    public void Dispose()
    {
        var parent = Path.GetFullPath(Path.GetTempPath());
        var dir = Path.GetFullPath(Root);
        if (Path.GetDirectoryName(dir) == Path.TrimEndingDirectorySeparator(parent)
            && Path.GetFileName(dir).StartsWith("TeamProgress_Check_", StringComparison.Ordinal)
            && Directory.Exists(dir)) Directory.Delete(dir, true);
    }
}
