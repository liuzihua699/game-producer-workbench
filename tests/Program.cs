using System.Diagnostics;
using System.Text.Json;
using TeamProgress.Core;

if (args is ["--catalog"])
{
    var reader = new ProjectSource(ProjectSource.DefaultRegistry);
    var result = reader.Catalog().Select(p =>
    {
        var watch = Stopwatch.StartNew();
        var current = reader.Read(p.Id);
        return new
        {
            tasks = current.Tasks.Length,
            stages = current.Tasks.Sum(t => t.Stages.Length),
            roles = current.Roles.Length,
            warnings = current.Warnings.Length,
            milliseconds = watch.ElapsedMilliseconds,
        };
    }).ToArray();
    Console.WriteLine(Wire.Encode(result));
    return;
}

if (args is ["--library" or "--verify-media", var selected])
{
    var timer = Stopwatch.StartNew();
    var lib = AssetLibrary.Read(new ProjectSource(ProjectSource.DefaultRegistry), selected);
    var items = lib.Summary.Items;
    Console.WriteLine($"Catalog {timer.ElapsedMilliseconds}ms {items.Length} items, {items.Count(v => v.Tasks.Length > 0)} linked, {Wire.Encode(lib.Summary).Length} chars. {string.Join(" / ", lib.Summary.Warnings)}");
    foreach (var group in items.GroupBy(v => v.Kind)) Console.WriteLine($"{group.Key} {group.Count()} linked {group.Count(v => v.Tasks.Length > 0)} posters {group.Count(v => v.Poster != "")} attached rigs {group.Count(v => v.Rig != "")} first {group.First().Title}");
    if (args[0] == "--verify-media")
    {
        var found = 0; var errors = 0; long bytes = 0;
        foreach (var task in items.Where(a => a.Poster != "" || a.Rig != "" || a.Textures.Length > 0).SelectMany(a => a.Tasks).Distinct())
        {
            var focus = AssetLibrary.Read(new ProjectSource(ProjectSource.DefaultRegistry), selected, scope: task);
            var byId = focus.Summary.Items.ToDictionary(a => a.Id);
            if (byId.Values.Any(a => !a.Tasks.Contains(task))) throw new Exception("Task scope crossed a boundary.");
            var lost = items.Where(a => a.Tasks.Contains(task) && (!byId.TryGetValue(a.Id, out var scoped) || a.Poster != scoped.Poster || a.Rig != scoped.Rig || !a.Textures.SequenceEqual(scoped.Textures))).ToArray();
            if (lost.Length > 0)
            {
                errors += lost.Length;
                Console.WriteLine($"{task}: {lost.Length} preview dependency mismatches, first {lost[0].Title}");
            }
        }
        foreach (var item in items.Where(a => a.Preview is not ("source" or "package") && a.Tasks.Length > 0))
        {
            try { using var file = lib.Find(item.Id)!.Open(); if (file.Length != item.Bytes) throw new IOException(); found++; bytes += file.Length; }
            catch (Exception ex) { if (errors++ < 6) Console.WriteLine($"Failed {item.Path} {ex.Message}"); }
        }
        Console.WriteLine($"File access check: {found} files, {bytes >> 20} MiB, {errors} errors, {timer.ElapsedMilliseconds}ms");
        if (errors > 0) Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--preview", var id, var output])
{
    var data = new ProjectSource(ProjectSource.DefaultRegistry);
    var projects = data.Catalog();
    var active = projects.Single(p => p.Id == id);
    var clock = Stopwatch.StartNew();
    var snapshot = data.Read(id);
    long first = clock.ElapsedMilliseconds;
    var bundle = Wire.Encode(new { projects, data = snapshot });
    File.WriteAllText(output, bundle);
    var samples = new List<double>();
    for (var i = 0; i < 10; i++)
    {
        clock.Restart();
        _ = Wire.Encode(data.Read(id));
        samples.Add(clock.Elapsed.TotalMilliseconds);
    }
    Console.WriteLine($"{active.Name} {snapshot.Tasks.Length} tasks, {snapshot.Tasks.Sum(x => x.Stages.Length)} stages. {bundle.Length} chars. Load {first}ms, warmed median {samples.Order().ElementAt(5):0.00}ms");
    return;
}

int checks = 0;
void Test(bool expected, string description)
{
    if (!expected) throw new InvalidOperationException(description);
    checks++;
}
void Reject(Action action, string description)
{
    bool failed = false;
    try { action(); }
    catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
    { failed = true; }
    Test(failed, description);
}
using (var graph = new Sample())
{
    var created = new[] { new { action = "new", at = Sample.Start } };
    Sample.Write(graph.Job(1), new
    {
        id = "TEST-001",
        title = "原画",
        status = "active",
        history = created,
        blocks = new[] { "TEST-002", "TEST-099", "TEST-404", "TEST-001" },
        children = new[] { "TEST-003", "TEST-004" },
        goal = "另见 TEST-005"
    });
    Sample.Write(graph.Job(2), new
    {
        id = "TEST-002",
        title = "模型",
        status = "queued",
        history = created,
        dependsOn = new[] { "TEST-001", "TEST-001" }
    });
    Sample.Write(graph.Job(3), new
    {
        id = "TEST-003",
        title = "交付",
        status = "queued",
        history = created,
        parentTask = "TEST-001",
        blocked_by = "TEST-002"
    });
    graph.SetJob(4, upkeep: true);
    graph.SetJob(5);
    graph.SetJob(99);
    Sample.Write(graph.Art, new
    {
        schema = 1,
        projectId = "a",
        flows = new Dictionary<string, object>
        {
            ["TEST-001"] = new
            {
                taskCreatedAt = Sample.Start,
                stages = new[] { new { id = "a", title = "可选工序", role = "r", optional = true } },
                events = Array.Empty<object>()
            }
        }
    });
    Sample.Write(graph.Desk, new
    {
        schema = 1,
        activity = Array.Empty<object>(),
        records = new Dictionary<string, object>
        {
            ["IT-1"] = new[] { new { kind = "iteration", state = "进行中", title = "一", createdAt = Sample.Start } },
            ["DEC-1"] = new object[] {
                new { kind = "decision", title = "旧内容", tasks = new[] { "TEST-005" } },
                new { kind = "decision", title = "采用", outcome = "采用 B", body = "候选 A、B", iteration = "IT-1", createdAt = Sample.Start,
                    area = "角色美术", source = "重做服饰", reason = "旧版不适合", before = "旧装", after = "新装",
                    links = new[] { "DIS-1", "DEC-1", "DIS-2", "UNKNOWN" }, tasks = new[] { "TEST-001", "TEST-099", "TEST-001", "TEST-404" } }
            },
            ["DIS-1"] = new[] { new { kind = "discussion", title = "方案", body = "B", tasks = new[] { "TEST-002" } } },
            ["DIS-2"] = new[] { new { kind = "discussion", title = "维护", tasks = new[] { "TEST-099" } } },
            ["MEM-1"] = new[] { new { kind = "memory", title = "旧", maintenance = true } }
        }
    });
    var snap = graph.Source.Read("a");
    Test(snap.Links.Length == 3 && snap.Links.Contains(new("TEST-001", "TEST-002", "requires"))
        && snap.Links.Contains(new("TEST-002", "TEST-003", "requires")) && snap.Links.Contains(new("TEST-001", "TEST-003", "parent")),
        "task links have known endpoints and explicit direction; exclude self, duplicates, mentions and maintenance");
    Test(snap.Tasks.Single(t => t.Id == "TEST-001").Stages.Single().Optional, "stage optional flag");
    Test(snap.Notes.Length == 2 && snap.Notes.All(n => n.Id is "DEC-1" or "DIS-1"), "latest visible production records only");
    var note = snap.Notes.Single(n => n.Id == "DEC-1");
    Test(note.Tasks.SequenceEqual(["TEST-001"]) && note.Links.SequenceEqual(["DIS-1"]) && note.Text == "采用 B" && note.At > 0,
        "decision retains final wording, task links, timestamp and valid related record");
    Test(note.Body == "候选 A、B" && note.Area == "角色美术" && note.Source == "重做服饰"
        && note.Reason == "旧版不适合" && note.Before == "旧装" && note.After == "新装",
        "team updates keep the original question and context when a conclusion exists");
    Test(snap.Iterations.Single().Tasks.SequenceEqual(["TEST-001"]), "version scoped by a non-maintenance decision");
}
using (var mediaFixture = new Sample())
{
    mediaFixture.Outputs();
    var data = mediaFixture.Source.Read("a");
    Test(data.Version == "0.2" && data.Iterations.Length == 2 && data.Iterations[1].Archived, "current and archived iterations");
    Test(data.Roles.Length == 2 && data.Roles[0].Mission == "设计角色" && data.Roles[1].Name == "待命岗位", "role profiles without tasks");
    Test(data.Iterations[0].Tasks.Order().SequenceEqual(["TEST-001", "TEST-003"]) && data.Iterations[1].Tasks.SequenceEqual(["TEST-002"]), "round membership from task, change and iteration");
    var assets = AssetLibrary.Read(mediaFixture.Source, "a");
    var items = assets.Summary.Items;
    Test(items.Length == 4 && assets.Summary.Warnings.Length == 0, "allow local typed evidence only");
    var image = items.Single(a => a.Kind == "原画");
    Test(image.Title == "登记原画" && image.Label == "正式选稿" && image.Tasks.SequenceEqual(["TEST-001"]), "join approved evidence and showcase metadata");
    var focused = AssetLibrary.Read(mediaFixture.Source, "a", scope: "TEST-001").Summary.Items.Single();
    Test(focused.Id == image.Id && focused.Origins.Single().Source == "submission" && focused.Origins.Single().Task == "TEST-001", "a task opens only its own submission, including artwork");
    Test(AssetLibrary.Read(mediaFixture.Source, "a", scope: "TEST-002").Find(image.Id) == null, "other tasks cannot open this task's files");
    Reject(() => AssetLibrary.Read(mediaFixture.Source, "a", scope: "TEST-999"), "unknown task id");
    Test(items.Count(a => a.Tasks.Length == 0) == 1 && !Wire.Encode(data).Contains("art.png"), "unregistered work kept separate");
    Test(AssetLibrary.Read(mediaFixture.Source, "b").Find(image.Id) == null && assets.Find(image.Path) == null, "no file-name lookup or cross-project access");
    Reject(() => assets.Find(items.First(a => a.Kind == "交付包").Id)!.Open(), "never open executable or archive contents");
    var original = assets.Find(image.Id)!;
    using (var read = original.Open()) Test(read.ReadByte() == 137, "verified stream at byte zero");
    string full = original.Locate();
    var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using (var changes = assets.Watch(() => signal.TrySetResult()))
    {
        File.AppendAllText(full, "invalid");
        await signal.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    Reject(() => original.Open(), "changed media invalidates an old link");
    var current = AssetLibrary.Read(mediaFixture.Source, "a");
    Reject(() => current.Find(current.Summary.Items.Single(a => a.Kind == "原画").Id)!.Open(), "mismatched attachment digest");
    var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(full)));
    Sample.Write(mediaFixture.Job(2), new
    {
        id = "TEST-002",
        title = "同路径重写",
        owner = "设计师",
        status = "done",
        history = new[] { new { action = "new", at = Sample.Start } },
        evidence = new[] { image.Path },
        sha256 = new[] { digest }
    });
    var resolved = AssetLibrary.Read(mediaFixture.Source, "a").Summary.Items.Single(a => a.Path == image.Path);
    Test(resolved.Tasks.SequenceEqual(["TEST-002"]) && resolved.Title != "登记原画", "only the matching version gets a reused path");
    mediaFixture.Outputs();
    File.WriteAllText(Path.Combine(mediaFixture.Project("a"), "Production/Reports/Showcase/index-data.js"), "window.TEST_SHOWCASE = {}; alert(1)");
    var broken = AssetLibrary.Read(mediaFixture.Source, "a");
    Test(broken.Summary.Warnings.Length > 0 && broken.Summary.Items.Length == 4, "untrusted script is not evaluated");
    using var stop = new CancellationTokenSource();
    stop.Cancel();
    try { AssetLibrary.Read(mediaFixture.Source, "a", stop.Token); Test(false, "cancellation"); }
    catch (OperationCanceledException) { checks++; }
}
using (var revisions = new Sample())
{
    revisions.Outputs();
    const string art = "Proof/Studies/art.png", old = "Art/wip.png", notes = "Proof/notes.txt";
    void Submit(string state)
    {
        Sample.Write(revisions.Job(1), new
        {
            id = "TEST-001",
            title = "审核样张",
            owner = "设计师",
            status = state,
            history = new object[]{
                new{action="new",at=Sample.Start},
                new{action="review",at="2025-01-01T01:00:00Z",evidence=new[]{old}},
                new{action="reject",at="2025-01-01T02:00:00Z"},
                new{action="review",at="2025-01-02T00:00:00Z",evidence=new[]{art}}
            },
            evidence = new[] { art }
        });
    }
    Submit("review");
    Sample.Write(revisions.Art, new
    {
        schema = 1,
        projectId = "a",
        flows = new Dictionary<string, object>
        {
            ["TEST-001"] = new
            {
                taskCreatedAt = Sample.Start,
                stages = new[] { new { id = "concept", title = "角色原画", role = "r" } },
                events = new object[]{
            new{stage="concept",action="done",at="2025-01-01T01:00:00Z",evidence=new[]{new{path=notes}}},
            new{stage="concept",action="rework",at="2025-01-01T01:01:00Z"},
            new{stage="concept",action="done",at="2025-01-01T01:02:00Z",evidence=new[]{new{path=art}}}
        }
            }
        }
    });
    Asset[] TaskFiles() => AssetLibrary.Read(revisions.Source, "a", scope: "TEST-001").Summary.Items;
    var group = TaskFiles();
    var drawing = group.Single(a => a.Path == art);
    Test(drawing.Origins.Any(o => o.Source == "submission") && drawing.Origins.Any(o => o.Source == "stage" && o.Step == "concept" && o.Stage == "角色原画"), "one drawing can be both a stage result and a submission without duplication");
    Test(group.Single(a => a.Path == old).Origins.Single().Source == "previous", "older submission kept out of current delivery");
    var shared = group.Single(a => a.Path == notes);
    Test(shared.Origins.Single(o => o.Task == "TEST-001").Source == "retired" && shared.Origins.Single(o => o.Task == "TEST-002").Source == "submission", "retired stage kept separate from another task's submission");
    Submit("active");
    var active = TaskFiles().Single(a => a.Path == art);
    Test(active.Origins.Any(o => o.Source == "previous") && !active.Origins.Any(o => o.Source == "submission"), "reopened task cannot claim current approval for a previous submission");
}
using (var swapping = new Sample())
using (var monitor = new ProjectMonitor(swapping.Source))
{
    swapping.Outputs();
    var received = System.Threading.Channels.Channel.CreateUnbounded<string>();
    monitor.Message += packet => received.Writer.TryWrite(packet);
    monitor.Select("a");
    string first = await received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    using (var writer = File.Open(swapping.Job(1), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var snapshot = monitor.ReadAssets("a", "TEST-001");
        Test(snapshot.Summary.Items.Single().Path == "Proof/Studies/art.png", "open a task from the accepted snapshot while another process holds the task file");
    }
    var revised = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(swapping.Job(1)))!;
    revised["evidence"]![0] = "Art/wip.png";
    Sample.Write(swapping.Job(1), revised);
    string next = await received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    Test(first == next && monitor.ReadAssets("a", "TEST-001").Summary.Items.Single().Path == "Art/wip.png",
      "same task, updated evidence only, no file paths sent in dashboard packet");
    monitor.Select("b");
    Reject(() => monitor.ReadAssets("a", "TEST-001"), "previous snapshot discarded immediately on project change");
}
using var fixture = new Sample();
{
    var home = Path.Combine(fixture.Root, "profile");
    var managed = Path.Combine(home, "GameProducerWorkbench");
    var legacy = Path.Combine(home, "ProducerWorkbench");
    var priorData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
    try
    {
        Environment.SetEnvironmentVariable("LOCALAPPDATA", home);
        Test(ProjectSource.LocalData == home, "isolated profile for browser and saved project");
    }
    finally { Environment.SetEnvironmentVariable("LOCALAPPDATA", priorData); }
    var current = Path.Combine(managed, "projects.json");
    var previous = Path.Combine(legacy, "projects.json");
    Directory.CreateDirectory(legacy);
    File.WriteAllText(previous, "{}");
    Test(ProjectSource.RegistryFor(fixture.Root, home) == previous, "portable legacy registry");
    Test(ProjectSource.RegistryFor(Path.Combine(managed, "App"), fixture.Root) == current,
        "new sandbox stays isolated even before first registration");
    Directory.CreateDirectory(managed);
    File.WriteAllText(current, "{}");
    Test(ProjectSource.RegistryFor(fixture.Root, home) == current, "portable managed registry");
    Test(ProjectSource.RegistryFor(Path.Combine(legacy, "App"), home) == previous, "legacy installed registry");
    Test(ProjectSource.RegistryFor(fixture.Root, home, previous) == previous, "same explicit registry as CLI");
    Test(ProjectSource.RegistryFor(fixture.Root, home, "relative.json") == current, "ignore relative overrides");
}
var source = fixture.Source;
Snapshot Read() => source.Read("a");
Test(source.Catalog().Length == 2 && Read().Tasks.Length == 0, "empty projects");
Reject(() => source.Read("TEST"), "a key cannot stand in for a stable ID");
fixture.SetJob(1);
fixture.SetJob(2, "完成", "done");
fixture.SetJob(3, "取消", "cancelled");
fixture.SetJob(4, "工具", "active", true);
fixture.SetJob(99, "维护");
fixture.SetReports();
File.WriteAllText(Path.Combine(fixture.Tasks, "ANOTHER-001.json"), "{");
var trial = Read();
var one = trial.Tasks.Single(x => x.Id == "TEST-001");
Test(trial.Tasks.Length == 3 && source.Read("b").Tasks.Length == 0, "project and maintenance isolation");
Test(one.Owner == "设计" && one.Assigned.Length == 2 && one.Assigned[0].Report == "安排", "aliases and assignments");
Test(one.Reports.Length == 2 && one.Reports[0].Text == "较新", "sort reports and discard stale IDs");
Test(one.Accept.SequenceEqual(["能够核对"]), "acceptance");
Test(one.Stages.Length == 0, "ignore task-embedded stages");
Test(!Wire.Encode(trial).Contains("unavailable.invalid") && !Wire.Encode(source.Catalog()).Contains(fixture.Root), "no evidence paths in message");
Test(trial.Version == "1.2.3", "do not promote maintenance iterations");
fixture.Stages(["design:start", "design:done", "tripo:skip", "test:assign", "test:start"]);
one = Read().Tasks.Single(x => x.Id == "TEST-001");
Test(one.Stages.Select(x => x.State).SequenceEqual(["done", "skipped", "active"]) && one.Stages[2].Role == "复核", "ordered events, skip and reassignment");
Test(one.Events.Length == 5, "progress history");
Test(one.Updated == one.Reports[0].At, "a recent team report moves the task forward");
fixture.Stages(["design:start", "design:done", "tripo:start", "tripo:done", "test:start", "design:rework", "test:rework"]);
one = Read().Tasks.Single(x => x.Id == "TEST-001");
Test(one.Updated == one.Events[^1].At && one.Updated > one.Stages.Max(s => s.At),
    "rework of an already queued stage still counts as a timeline event");
fixture.Stages(["design:done", "tripo:skip", "test:start", "design:rework"]);
Test(Read().Tasks.Single(x => x.Id == "TEST-001").Stages.All(s => s.State == "queued"), "invalidate downstream work on rework");
fixture.Stages(["design:done", "tripo:start", "tripo:reserve", "tripo:settle:unknown"]);
Test(Read().Tasks.Single(x => x.Id == "TEST-001").Stages[1].State == "blocked", "unknown result pauses a step");
fixture.Stages(["design:done", "tripo:start", "tripo:reserve", "tripo:settle:unknown", "tripo:settle:released", "tripo:resume"]);
Test(Read().Tasks.Single(x => x.Id == "TEST-001").Stages[1].State == "active", "explicit resume");
fixture.Stages(["design:done"], "2024-01-01T00:00:00Z");
Test(Read().Warnings.Length == 1 && Read().Tasks.All(t => t.Stages.Length == 0), "do not count an old flow under a reused task ID");
fixture.Stages(["design:done"], projectId: "b");
Reject(() => Read(), "foreign project flow");
fixture.Stages(["wrong:done"]);
Reject(() => Read(), "unknown stage");
fixture.Stages(["design:wrong"]);
Reject(() => Read(), "unknown action");
fixture.Stages(["design:start"]);
fixture.SetJob(3, status: "bad");
Reject(() => Read(), "unknown task state");
fixture.SetJob(3, "取消", "cancelled");
fixture.Register(true);
Reject(() => Read(), "archived identity");
fixture.Register();
Sample.Write(fixture.Catalog("project"), new { id = "b", name = "同名项目", key = "TEST" });
Reject(() => Read(), "mismatched identity");
Sample.Write(fixture.Catalog("project"), new { id = "a", name = "同名项目", key = "TEST" });
var saved = File.ReadAllText(fixture.Catalog("maintenance"));
File.Delete(fixture.Catalog("maintenance"));
Reject(() => Read(), "do not mix maintenance and project tasks if missing");
File.WriteAllText(fixture.Catalog("maintenance"), saved);
File.WriteAllText(fixture.Desk, "{");
Reject(() => Read(), "torn input");
fixture.SetReports();

var queue = System.Threading.Channels.Channel.CreateUnbounded<string>();
async Task<JsonElement> Next(int timeout = 5000)
{
    using var deadline = new CancellationTokenSource(timeout);
    var message = await queue.Reader.ReadAsync(deadline.Token);
    return JsonSerializer.Deserialize<JsonElement>(message);
}
using (var monitor = new ProjectMonitor(source))
{
    monitor.Message += json => queue.Writer.TryWrite(json);
    monitor.Select("a");
    Test((await Next()).GetProperty("data").GetProperty("id").GetString() == "a", "first read");
    var quiet = monitor.Reads;
    var media = Directory.CreateDirectory(Path.Combine(fixture.Project("a"), "Production", "Reports", "Media")).FullName;
    for (int i = 0; i < 100; i++) File.WriteAllText(Path.Combine(media, i + ".png"), "x");
    File.WriteAllText(Path.Combine(fixture.Records, "other.json"), "{}");
    await Task.Delay(580);
    Test(monitor.Reads == quiet, "no refresh on media and unrelated ledgers");
    var timer = Stopwatch.StartNew();
    for (int i = 1; i <= 40; i++) fixture.SetJob(1, "Burst" + i);
    var batch = (await Next()).GetProperty("data");
    Test(batch.GetProperty("tasks").EnumerateArray().Any(row => row.GetProperty("title").GetString() == "Burst40"), "coalescing multiple renames keeps final data");
    Console.WriteLine($"40 writes -> update in {timer.ElapsedMilliseconds}ms");
    await Task.Delay(350);
    Test(monitor.Notifications == 2 && monitor.Reads <= quiet + 2, "merge a burst of file events");
    fixture.SetJob(1, "Burst40");
    await Task.Delay(420);
    Test(!queue.Reader.TryPeek(out _), "unchanged data does not redraw");
    File.WriteAllText(fixture.Job(1), "{");
    await Task.Delay(320);
    fixture.SetJob(1, "Recovered");
    Test((await Next()).TryGetProperty("data", out _), "short partial save recovers without rendering an error");
    await Task.Delay(480);
    File.WriteAllText(fixture.Job(1), "{");
    Test((await Next()).TryGetProperty("error", out _), "persistent malformed data reports an error");
    fixture.SetJob(1, "Restored");
    Test((await Next(2600)).TryGetProperty("data", out _), "watcher survives the read failure");
    File.Delete(fixture.Art);
    Test((await Next()).TryGetProperty("error", out _), "missing established stage file cannot silently reset totals");
    fixture.Stages(["design:start"]);
    Test((await Next(2600)).TryGetProperty("data", out _), "restoring the stage file recovers the dashboard");
    fixture.SetJob(5, "New");
    Test((await Next()).GetProperty("data").GetProperty("tasks").GetArrayLength() == 4, "new tasks appear");
    File.Delete(fixture.Job(5));
    Test((await Next()).GetProperty("data").GetProperty("tasks").GetArrayLength() == 3, "removed tasks disappear");
    monitor.Select("b");
    Test((await Next()).GetProperty("data").GetProperty("tasks").GetArrayLength() == 0, "switch identical names and keys");
    fixture.SetJob(1, "Other");
    await Task.Delay(560);
    Test(!queue.Reader.TryPeek(out _), "no work from old project leaks through");
    monitor.Select("a");
    Test((await Next()).GetProperty("data").GetProperty("id").GetString() == "a", "switch back");
    fixture.Register(true);
    Test((await Next()).TryGetProperty("error", out _), "archive while open, no fallback to another game");
    fixture.Register();
    Test((await Next()).GetProperty("data").GetProperty("id").GetString() == "a", "registry restoration");
    monitor.Refresh();
    Test((await Next()).TryGetProperty("data", out _), "manual refresh always acknowledges");
    Console.WriteLine($"Watcher reads {monitor.Reads}, messages {monitor.Notifications}");
}
var bench = Stopwatch.StartNew();
for (int i = 100; i < 400; i++) fixture.SetJob(i, "任务" + i);
bench.Restart();
var larger = Read();
var size = Wire.Encode(larger).Length;
Test(larger.Tasks.Length == 303, "larger project");
Console.WriteLine($"Synthetic {larger.Tasks.Length} tasks, {size} chars, {bench.ElapsedMilliseconds}ms");
Console.WriteLine($"Passed {checks} data checks");
