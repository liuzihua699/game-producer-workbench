using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using TeamProgress;
using TeamProgress.Core;

namespace DeskSmoke;

internal static class Program
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 2) return 2;
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var output = Path.GetFullPath(args[1]);
        using var fixture = args[0] is "--live" or "--versions" ? new Sample() : null;
        if (args[0] == "--versions") fixture!.Outputs();
        else if (fixture != null)
        {
            for (int i = 1; i <= 250; i++) fixture.SetJob(i, "示例任务" + i);
            fixture.SetReports();
            fixture.Stages(["design:start", "design:done", "tripo:start"]);
        }
        if (fixture != null)
        {
            var dir = Path.Combine(fixture.Root, "portable");
            var data = Path.Combine(dir, "UserData");
            if (TeamProgress.Program.StorageDirectory(dir, output) != Path.Combine(output, "TeamProgress"))
                throw new Exception("Unexpected default profile directory");
            Directory.CreateDirectory(data);
            if (TeamProgress.Program.StorageDirectory(dir, output) != data)
                throw new Exception("Portable profile not selected");
        }
        var registry = fixture?.Registry ?? ProjectSource.DefaultRegistry;
        var prefs = new Preferences(output);
        prefs.Save(fixture == null ? args[0] : "a");
        using var view = new DesktopWindow(new ProjectSource(registry), output)
        {
            ShowInTaskbar = false,
            Opacity = 0,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0)
        };
        var exit = 1;
        view.Posted += () => Console.WriteLine($"Native message delivered at {Clock.ElapsedMilliseconds} ms");
        view.Shown += async (_, _) =>
        {
            try
            {
                await Verify(view, output, args[0], fixture, args.Contains("--gallery"), args[0] == "--versions", args.Contains("--graph"));
                exit = 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.ToString()); }
            finally { view.Close(); }
        };
        Application.Run(view);
        return exit;
    }

    private static async Task Verify(DesktopWindow view, string output, string project, Sample? fixture, bool gallery, bool versions, bool graph)
    {
        var browser = view.Browser;
        async Task<string> Js(string js) => await browser.CoreWebView2.ExecuteScriptAsync(js);
        async Task Until(string test, int timeout = 7500)
        {
            var mark = Clock.ElapsedMilliseconds;
            while (true)
            {
                if (view.Error != null) throw new Exception(view.Error);
                if (browser.CoreWebView2 != null && await Js("!!(" + test + ")") == "true") return;
                if (Clock.ElapsedMilliseconds - mark > timeout)
                {
                    string status = browser.CoreWebView2 == null ? "no webview" :
                        await Js("[location.href,document.readyState,document.body?.innerText.slice(0,160),[...document.scripts].map(s=>s.src)]");
                    throw new Exception(test + " timed out: " + status);
                }
                await Task.Delay(15);
            }
        }
        async Task Click(string selector) => await Js("document.querySelector(" + JsonSerializer.Serialize(selector) + ").click()");
        async Task TeamUpdates()
        {
            await Until("document.querySelector('[data-team-updates]')");
            await Js("document.querySelector('[data-team-updates]').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))");
            await Until("document.querySelector('[data-team-updates]')?.getAttribute('aria-selected')==='true'");
        }
        async Task Shot(string name)
        {
            await Task.Delay(240);
            await using var file = File.Create(Path.Combine(output, name + ".png"));
            await browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
        }
        async Task Page(string label, string id)
        {
            var sw = Stopwatch.StartNew();
            await Click("[aria-label='" + label + "']");
            await Until("document.querySelector('[data-page=" + id + "] h1')");
            Console.WriteLine($"{label} DOM {sw.ElapsedMilliseconds} ms");
        }
        await Until("document.querySelector('[data-page=home] [data-metric]')", 20000);
        Console.WriteLine($"Desktop dashboard populated {Clock.ElapsedMilliseconds} ms, viewport " + await Js("[innerWidth,innerHeight,devicePixelRatio]"));
        Console.WriteLine("Metric text " + await Js("Array.from(document.querySelectorAll('[data-metric]'),b=>b.closest('[data-slot=card]').innerText)"));
        if (fixture != null && versions)
        {
            bool Slice(string range, long lo, long hi) => PreviewFiles.Slice(range, 128, out var begin, out var end) && begin == lo && end == hi;
            if (!Slice("bytes=1-6", 1, 6) || !Slice("bytes=120-", 120, 127) || !Slice("bytes=-6", 122, 127)
                || PreviewFiles.Slice("bytes=130-139", 128, out _, out _) || PreviewFiles.Slice("bytes=8-2", 128, out _, out _))
                throw new Exception("Range check failed");
            await Page("团队角色", "team");
            await Click("[data-role='r:待命岗位']");
            await Until("document.querySelector('[data-jobs]')?.innerText.includes('未分配工作')");
            await Click("[aria-label=团队角色]");
            await Until("document.querySelectorAll('[data-role]').length===2");
            await TeamUpdates();
            await Until("document.querySelector('[data-update-detail]')?.textContent.includes('标志返工')");
            await Until("document.querySelectorAll('[data-update-task]').length===2");
            await Click("[data-update-task='TEST-003']");
            await Until("document.querySelector('[data-slot=sheet-content]')");
            await Click("[data-slot=sheet-content] > button");
            await Until("!document.querySelector('[data-slot=sheet-content]')");
            Console.WriteLine("PASS team updates with original request, linked task and same-version work");
            await Page("任务列表", "tasks");
            await Until("document.querySelector('[data-open-results=TEST-001] img')?.naturalWidth");
            await Click("[data-open-results=TEST-001]");
            await Until("document.querySelector('[data-task-results=TEST-001] [data-format=PNG]')");
            await Click("[data-task-results=TEST-001] [data-format=PNG]");
            await Until("document.querySelector('[data-original]')?.naturalWidth&&document.querySelector('[data-related=TEST-001]')");
            var messages = view.Notifications;
            await Js("window.sameImage=document.querySelector('[data-original]')");
            await Click("[aria-label=刷新]");
            await Until("document.querySelector('[data-original]')===window.sameImage");
            for (int n = 0; n < 100 && view.Notifications == messages; n++) await Task.Delay(15);
            if (messages == view.Notifications) throw new Exception("No new board data while a preview was open.");
            await Task.Delay(350);
            await Until("document.querySelector('[data-original]')===window.sameImage&&window.sameImage.naturalWidth");
            await Js("window.sameImage.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}))");
            await Until("!document.querySelector('[data-preview]')&&document.querySelector('[data-task-results=TEST-001]')");
            await Click("[data-slot=sheet-content] > button");
            await Until("!document.querySelector('[data-slot=sheet-content]')");
            await Click("[data-view=outputs]");
            await Until("document.querySelectorAll('[data-task-output]').length===3");
            async Task SelectVersion(string id) => await Js("(()=>{const select=document.querySelector('[aria-label=选择版本]');select.value='" + id + "';select.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await SelectVersion("IT-02");
            await Until("document.querySelector('[data-iteration=IT-02]')&&document.querySelector('[data-format=ZIP]')&&document.querySelector('[data-format=PNG] img')?.naturalWidth");
            if (await Js("document.querySelectorAll('[data-file]').length") != "2") throw new Exception("included a file from the wrong iteration");
            await Click("[data-view=progress]");
            await Until("document.querySelectorAll('tbody [data-task]').length===2&&!document.querySelector('tbody [data-task=TEST-002]')");
            await Click("[data-view=outputs]");
            await Until("document.querySelectorAll('[data-task-output]').length===2&&document.querySelector('[data-iteration=IT-02]')");
            await Click("[data-format=PNG]");
            await Until("document.querySelector('[data-original]')?.naturalWidth");
            var old = await Js("document.querySelector('[data-original]').src");
            await Click("[data-preview] > [data-slot=dialog-close]");
            await Until("!document.querySelector('[data-preview]')");
            await SelectVersion("IT-01");
            await Until("document.querySelector('[data-iteration=IT-01]')&&document.querySelectorAll('[data-file]').length===1&&document.querySelector('[data-format=TXT]')");
            await Click("[data-format=TXT]");
            await Until("document.querySelector('[data-preview=text] pre')?.textContent==='<h1>first iteration</h1>'&&!document.querySelector('[data-preview=text] pre h1')");
            await Click("[data-preview] > [data-slot=dialog-close]");
            await Until("!document.querySelector('[data-preview]')");
            await SelectVersion("");
            await Until("document.querySelector('[data-unlinked] summary')");
            await Click("[data-unlinked] summary");
            await Until("document.querySelectorAll('[data-unlinked] [data-file]').length===1");
            var notices = view.Notifications;
            File.Copy(Path.Combine(fixture.Project("a"), "Art", "wip.png"), Path.Combine(fixture.Project("a"), "Art", "new.png"));
            await Until("document.querySelectorAll('[data-unlinked] [data-file]').length===2&&document.querySelectorAll('[data-task-output]').length===3");
            if (view.Notifications != notices) throw new Exception("gallery write refreshed project dashboard");
            await Js("document.querySelector('[aria-label=切换项目]').dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}))");
            await Until("document.querySelectorAll('[role=menuitem]').length===2");
            await Js("document.querySelectorAll('[role=menuitem]')[1].click()");
            await Until("document.body.innerText.includes('暂无有效任务')");
            await Page("任务列表", "tasks");
            await Click("[data-view=outputs]");
            await Until("document.body.innerText.includes('没有符合条件的任务成果')&&!document.querySelector('[data-file]')");
            await Js("window.refused=0;fetch(" + old + ").then(r=>window.refused=r.status)");
            await Until("window.refused===403");
            Console.WriteLine("PASS ranges, idle role, multi-version membership, offline media, text, live files and switch isolation");
            return;
        }
        if (fixture != null)
        {
            await Click("[data-task='TEST-001']");
            await Until("document.querySelector('[data-slot=sheet-title]')");
            var before = view.Notifications;
            var cycle = Stopwatch.StartNew();
            await Task.Run(() =>
            {
                for (int i = 1; i <= 60; i++) fixture.SetJob(1, "连续写入" + i);
                cycle.Restart();
            });
            await Until("document.querySelector('[data-slot=sheet-title]')?.textContent==='连续写入60'");
            Console.WriteLine($"Burst of 60 writes, open detail changed {cycle.ElapsedMilliseconds}ms after final write");
            await Task.Delay(420);
            if (view.Notifications - before != 1) throw new Exception("More than one redraw for a burst");
            await Click("[data-slot=sheet-content] > button");
            await Until("!document.querySelector('[data-slot=sheet-content]')");
            await Page("团队角色", "team");
            await Page("任务列表", "tasks");
            await Page("进度记录", "activity");
            await Page("项目概览", "home");
            for (int round = 0; round < 2; round++)
            {
                await Js("document.querySelector('[aria-label=切换项目]').dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}))");
                await Until("document.querySelectorAll('[role=menuitem]').length===2");
                await Js("document.querySelectorAll('[role=menuitem]')[" + (1 - round) + "].click()");
                await Until(round == 0 ? "document.body.innerText.includes('暂无有效任务')" : "document.querySelector('[data-task]')");
                var expected = round == 0 ? "b" : "a";
                if (new Preferences(output).Load() != expected) throw new Exception("Selection not persisted");
            }
            Console.WriteLine("Real desktop switch and persistence passed");
            var marks = await Js("performance.getEntriesByType('resource').map(r=>new URL(r.name).origin).filter(o=>o!==location.origin)");
            if (marks != "[]") throw new Exception("Nonlocal page resource");
            var counts = (view.Reads, view.Notifications);
            TimeSpan Cpu()
            {
                var total = Process.GetCurrentProcess().TotalProcessorTime;
                foreach (var proc in browser.CoreWebView2.Environment.GetProcessInfos())
                {
                    try { using var p = Process.GetProcessById(proc.ProcessId); total += p.TotalProcessorTime; }
                    catch (ArgumentException) { }
                }
                return total;
            }
            await Task.Delay(1500);
            var startCpu = Cpu();
            var idle = Stopwatch.StartNew();
            await Task.Delay(46500);
            var used = Cpu() - startCpu;
            Console.WriteLine($"Idle {idle.Elapsed.TotalSeconds:F1}s, host and WebView CPU delta {used.TotalMilliseconds:F0} ms, reads={view.Reads - counts.Reads}, notifications={view.Notifications - counts.Notifications}");
            if (view.Notifications != counts.Notifications || view.Reads - counts.Reads > 2) throw new Exception("Unnecessary redraw during idle");
            Console.WriteLine("Live desktop checks passed");
            return;
        }
        await Shot("desktop-home");
        string hostOnly = "performance.getEntriesByType('resource').filter(r=>r.name.includes('/thumb/')||r.name.includes('/asset/')||r.name.includes('model-view')||r.name.includes('viewer-')).length";
        if (await Js(hostOnly) != "0") throw new Exception("Loaded assets during normal navigation");
        if (graph)
        {
            if (await Js("performance.getEntriesByType('resource').some(r=>r.name.includes('/graph-'))") != "false")
                throw new Exception("Loaded graph on dashboard");
            async Task Ready() => await Until("document.querySelector('.graph-board[data-ready=true] .graph-card')");
            async Task SearchNode(string id)
            {
                await Js("(()=>{const el=document.querySelector('input[aria-label=搜索节点]');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el," + JsonSerializer.Serialize(id) + ");el.dispatchEvent(new Event('input',{bubbles:true}))})()");
                await Until("document.querySelector('#hit-0')");
                await Click("#hit-0");
                await Ready();
            }
            async Task ExitPreview()
            {
                await Click("[data-preview] > [data-slot=dialog-close]");
                await Until("!document.querySelector('[data-preview]')");
            }
            await Page("节点视图", "graph");
            await Ready();
            await Until("document.querySelector('[data-role-open]')");
            var source = new ProjectSource(ProjectSource.DefaultRegistry);
            var records = await Task.Run(() => AssetLibrary.Read(source, project).Summary.Items);
            var painting = records.First(a => a.Kind == "原画" && a.Label == "正式选稿" && a.Origins.Any(o => o.Source == "submission"));
            var id = painting.Origins.First(o => o.Source == "submission").Task;
            var model = records.First(a => a.Preview == "model" && !a.Historical && a.Origins.Any(o => o.Source == "submission" || o.Source == "media"));
            var modelTask = model.Origins.First(o => o.Source == "submission" || o.Source == "media").Task;
            await Task.Delay(530);
            var branches = await Js("document.querySelectorAll('[data-role-open]>.graph-row').length");
            Console.WriteLine($"Selected role branches {branches}");
            await Shot("desktop-graph");
            await Click("[aria-label=按任务]");
            await Until("document.querySelector('[data-mode=tasks] [data-node-kind=task]')");
            await Shot("desktop-graph-tasks");
            await Click("[aria-label=任务全图]");
            await Until("document.querySelector('[data-area=map] .graph-wire-use')");
            await Ready();
            await Shot("desktop-graph-map");
            await SearchNode(id);
            await Until("document.querySelector('[data-area=map] [data-details=task] [data-file] img')?.naturalWidth");
            await Shot("desktop-graph-map-art");
            await Click(".graph-weak input");
            await Ready();
            await Shot("desktop-graph-map-extra");
            await Click("[aria-label=返回任务树]");
            await Until("document.querySelector('[data-mode=tasks][data-area=tree]')");
            await SearchNode(id);
            await Until("document.querySelector('[data-details=task] [data-file] img')?.naturalWidth", 12000);
            await Shot("desktop-graph-art");
            await Click("[data-node-kind=files] .graph-card");
            await Until("document.querySelector('[data-details=files] [data-file] img')?.naturalWidth");
            await Shot("desktop-graph-files");
            await Click("[data-details=files] [data-file]");
            await Until("document.querySelector('[data-original]')?.naturalWidth");
            await Shot("desktop-graph-image");
            await ExitPreview();
            await Click("[data-node-kind=step] .graph-card");
            await Until("document.querySelector('[data-area=flow] [data-details=step]')");
            await Ready();
            await Shot("desktop-graph-flow");
            await Click("[aria-label=返回任务关系]");
            await Until("document.querySelector('[data-area=task]')");
            await Ready();
            await Click("[aria-label=返回任务树]");
            await Until("document.querySelector('[data-area=tree][data-mode=tasks]')");
            await SearchNode(modelTask);
            await Until("document.querySelector('[data-details=task] [data-file]')");
            await Ready();
            await Shot("desktop-graph-model-task");
            await Until("Array.from(document.querySelectorAll('[data-node-kind=files] .graph-card')).some(b=>b.textContent.includes('模型'))");
            await Js("Array.from(document.querySelectorAll('[data-node-kind=files] .graph-card')).find(b=>b.textContent.includes('模型')).click()");
            await Until("document.querySelector('[data-details=files] [data-type=model]')");
            await Click("[data-details=files] [data-type=model]");
            await Until("document.querySelector('[data-model=ready] canvas')", 25000);
            await Task.Delay(480);
            await Shot("desktop-graph-model");
            await ExitPreview();
            await Click("[aria-label=按岗位]");
            await Ready();
            await Click("[aria-label=切换主题]");
            await Shot("desktop-graph-dark");
            await Click("[aria-label=切换主题]");
            view.ClientSize = new Size(820, 540);
            await Until("document.querySelector('[data-size=narrow]')");
            await Shot("desktop-graph-small");
            await Page("项目概览", "home");
            if (await Js("document.querySelector('.react-flow')===null") != "true") throw new Exception("Graph still mounted");
            Console.WriteLine($"Desktop graph checks passed, image {id}, model {modelTask}");
            return;
        }

        await Page("团队角色", "team");
        await Until("document.querySelector('[data-role]')");
        await Shot("desktop-roles");
        Console.WriteLine("Visible role rows " + await Js("document.querySelectorAll('[data-role]').length"));
        await Click("[data-role]");
        await Until("document.querySelector('[data-jobs] [data-task]')");
        await Shot("desktop-role");
        await Js("Array.from(document.querySelectorAll('[role=tab]')).find(el=>el.textContent=='按成员').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))");
        await Until("document.querySelector('[data-person^=\"a:\"]')");
        await Js("Array.from(document.querySelectorAll('[data-person]')).sort((a,b)=>parseInt(b.querySelector('span.ms-auto')?.textContent||'0')-parseInt(a.querySelector('span.ms-auto')?.textContent||'0'))[0].click()");
        await Until("document.querySelector('[data-jobs] [data-task]')");
        await Shot("desktop-team");
        Console.WriteLine("Visible member jobs " + await Js("document.querySelectorAll('[data-jobs] [data-task]').length"));
        await Click("[data-jobs] [data-task]");
        await Until("document.querySelector('[data-slot=sheet-content]')");
        await Shot("desktop-detail");
        await Click("[data-slot=sheet-content] > button");
        await Until("!document.querySelector('[data-slot=sheet-content]')");
        await Page("任务列表", "tasks");
        if (gallery) await Until("document.querySelector('[data-open-results]')");
        await Task.Delay(620);
        await Shot("desktop-tasks");
        await Page("团队角色", "team");
        await TeamUpdates();
        await Shot("desktop-updates");
        await Page("进度记录", "activity");
        await Shot("desktop-activity");

        if (gallery)
        {
            async Task CloseViewer()
            {
                await Click("[data-preview] > [data-slot=dialog-close]");
                await Until("!document.querySelector('[data-preview]')");
            }
            async Task Type(string name)
            {
                await Click("[data-kind-row] [data-kind='" + name + "']");
                await Until("document.querySelector('[data-kind=" + name + "][aria-pressed=true]')&&document.querySelector('[data-file]')");
            }
            async Task First(string format)
            {
                await Until("document.querySelector('[data-format=" + format + "]')");
                await Click("[data-format=" + format + "]");
                await Until("document.querySelector('[data-preview]')");
            }
            async Task CheckModel(string name, bool motion = false)
            {
                try { await Until("document.querySelector('[data-model=ready] canvas')", 16000); }
                catch
                {
                    Console.WriteLine(await Js("document.querySelector('[data-preview]')?.innerText.slice(0,350)"));
                    await Shot("error-" + name); throw;
                }
                await Task.Delay(570);
                await Shot("desktop-" + name);
                Console.WriteLine(name + " " + await Js("document.querySelector('[data-preview]').innerText.slice(0,85)"));
                if (!motion)
                {
                    await Js("(()=>{const el=document.querySelector('canvas'),r=el.getBoundingClientRect();el.dispatchEvent(new WheelEvent('wheel',{bubbles:true,deltaY:-140,clientX:r.x+200,clientY:r.y+250}))})()");
                    await Task.Delay(140);
                    await Js("Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='复位').click()");
                }
                if (motion)
                {
                    await Until("Array.from(document.querySelectorAll('button')).some(b=>b.textContent==='播放动作')");
                    await Js("Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='播放动作').click()");
                    await Task.Delay(640);
                    await Js("Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='暂停动作').click()");
                    await Shot("desktop-animate");
                }
                await CloseViewer();
            }
            await Page("任务列表", "tasks");
            await Click("[data-view=outputs]");
            await Until("document.querySelector('[data-by-task] [data-file] img')?.naturalWidth>0");
            await Task.Delay(550);
            await Shot("desktop-outputs");
            await Type("原画");
            await Task.Delay(540);
            await Shot("desktop-art");
            Console.WriteLine("Artwork tasks " + await Js("Array.from(document.querySelectorAll('[data-task-output]'),t=>t.dataset.taskOutput)"));
            async Task Search(string query)
            {
                await Js("(()=>{const el=document.querySelector('input[aria-label=搜索任务]');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el," + JsonSerializer.Serialize(query) + ");el.dispatchEvent(new Event('input',{bubbles:true}))})()");
                if (query != "") await Until("document.querySelector('[data-task-output=" + query + "]')");
            }
            var snapshot = await Task.Run(() => AssetLibrary.Read(new ProjectSource(ProjectSource.DefaultRegistry), project).Summary.Items);
            var chosen = snapshot.First(a => a.Kind == "原画" && a.Label == "正式选稿" && a.Origins.Any(o => o.Source == "submission"));
            var painting = chosen.Origins.First(o => o.Source == "submission").Task;
            var archive = snapshot.Where(a => a.Kind == "原画" && a.Medium == "卡面" && !a.Historical)
                .SelectMany(a => a.Origins.Where(o => o.Source == "stage")).GroupBy(o => o.Task)
                .OrderByDescending(g => g.Select(o => o.Step).Distinct().Count()).First().Key;
            var countFiles = snapshot.Count(a => !a.Historical && a.Origins.Any(o => o.Task == archive && o.Source == "submission"));
            Console.WriteLine($"Checking selected image in {painting} and {countFiles} submissions in {archive}");
            await Search(painting);
            await Click("[data-task-output=" + painting + "] [data-open-results]");
            await Until("document.querySelector('[data-task-results=" + painting + "] [data-file] img')?.naturalWidth");
            await Shot("desktop-linked");
            await Click("[data-task-results=" + painting + "] [data-section=submission] [data-file]");
            await Until("document.querySelector('[data-related=" + painting + "]')&&document.querySelector('[data-preview]').innerText.includes(" + JsonSerializer.Serialize(chosen.Path) + ")");
            await Until("document.querySelector('[data-original]')?.naturalWidth>0");
            await Shot("desktop-original");
            await Click("[aria-label=放大]");
            await Until("document.querySelector('[data-original]').style.width==='150%'");
            var original = await Js("document.querySelector('[data-original]').src");
            await Click("[aria-label=下一个]");
            await Until("document.querySelector('[data-original]')?.naturalWidth>0&&document.querySelector('[data-original]').src!==" + original);
            await CloseViewer();
            await Until("document.querySelector('[data-task-results=" + painting + "]')");
            await Click("[data-slot=sheet-content] > button");
            await Until("!document.querySelector('[data-slot=sheet-content]')&&document.querySelector('[data-kind=原画][aria-pressed=true]')");
            var reference = chosen.Origins.FirstOrDefault(o => o.Task != painting && o.Source == "stage")?.Task;
            if (reference != null)
            {
                await Search(reference);
                if (await Js("Array.from(document.querySelectorAll('[data-task-output] [data-file]')).some(a=>a.dataset.file==='" + chosen.Id + "')") == "true")
                    throw new Exception("Reference appeared as a second delivery");
                await Click("[data-task-output=" + reference + "] [data-open-results]");
                await Until("document.querySelector('[data-section=reference] summary')");
                await Click("[data-section=reference] summary");
                await Until("Array.from(document.querySelectorAll('[data-section=reference] [data-file]')).some(el=>el.dataset.file==='" + chosen.Id + "')");
                await Click("[data-section=reference] [data-file='" + chosen.Id + "']");
                await Until("document.querySelector('[data-submitted-by=" + painting + "]')&&document.querySelector('[data-related=" + reference + "]')&&document.querySelector('[data-original]')?.naturalWidth");
                await Shot("desktop-reference");
                await CloseViewer();
                await Click("[data-slot=sheet-content] > button");
                await Until("!document.querySelector('[data-slot=sheet-content]')");
            }
            await Search("");
            await Until("document.querySelectorAll('[data-task-output]').length>1");
            await Js("(()=>{const s=document.querySelector('[aria-label=原画类别]');s.value='卡面';s.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await Until("document.querySelectorAll('[data-task-output]').length>0&&!document.querySelector('[data-task-output=" + painting + "]')");
            await Search(archive);
            await Shot("desktop-cards");
            await Click("[data-task-output=" + archive + "] [data-open-results]");
            await Until("document.querySelector('[data-task-results=" + archive + "] [data-file] img')?.naturalWidth");
            await Until("document.querySelector('[data-task-results] [aria-label=原画类别]')?.value==='卡面'");
            await Shot("desktop-card-art");
            await Js("(()=>{const el=document.querySelector('input[aria-label=搜索当前任务的文件]');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el,'no-match-9573');el.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await Until("document.querySelector('[data-task-results]').innerText.includes('没有匹配的文件')");
            await Js("(()=>{const el=document.querySelector('input[aria-label=搜索当前任务的文件]');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el,'');el.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await Click("[data-task-results=" + archive + "] [data-kind=全部]");
            await Until("document.querySelectorAll('[data-task-results=" + archive + "] [data-section=submission] [data-file]').length===Math.min(" + countFiles + ",15)");
            await Shot("desktop-delivery");
            await Js("Array.from(document.querySelectorAll('[role=tab]')).find(el=>el.textContent.startsWith('工序')).dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))");
            await Until("document.querySelector('[data-step-results]')");
            await Click("[data-step-results]");
            await Until("document.querySelector('[data-task-results=" + archive + "]')?.innerText.includes('全部工序')");
            await Shot("desktop-step");
            await Click("[data-slot=sheet-content] > button");
            await Until("!document.querySelector('[data-slot=sheet-content]')");
            await Search("");
            await Type("模型");
            await Task.Delay(720);
            await Shot("desktop-models");
            await First("GLB");
            await CheckModel("model");
            await First("FBX");
            await CheckModel("fbx");
            await First("BLEND");
            await Until("document.querySelector('[data-preview=source] img')?.naturalWidth>0");
            await Shot("desktop-source");
            await CloseViewer();
            await Type("动作");
            await First("FBX");
            await CheckModel("action", true);
            foreach (var pair in new[] { ("视频", "MP4", "video"), ("音频", "WAV", "audio") })
            {
                await Type(pair.Item1);
                await First(pair.Item2);
                var selector = "document.querySelector('" + pair.Item3 + "')";
                await Until(selector + "?.duration>0");
                Console.WriteLine(pair.Item1 + " " + await Js("[" + selector + ".duration," + selector + ".paused]"));
                await Js("(()=>{const m=" + selector + ";m.muted=true;m.currentTime=m.duration*0.65;return true})()");
                await Until(selector + ".readyState>=2&&!" + selector + ".seeking");
                await Js(selector + ".play()");
                await Until(selector + ".currentTime>" + selector + ".duration*.65+.05");
                await Js(selector + ".pause()");
                await Shot("desktop-" + pair.Item3);
                await CloseViewer();
            }
            await Type("全部");
            await Js("(()=>{const select=document.querySelector('[aria-label=选择版本]');select.selectedIndex=1;select.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await Until("document.querySelector('[data-iteration]')&&document.querySelector('[data-task-output]')");
            await Shot("desktop-version");
            await Page("项目概览", "home");
            await Js("window.denied=0;fetch(" + original + ").then(r=>window.denied=r.status)");
            await Until("window.denied===403");
        }
        await Page("项目概览", "home");
        var count = view.Notifications;
        await Click("[aria-label='刷新']");
        for (var n = 0; n < 120 && view.Notifications == count; n++) await Task.Delay(20);
        if (view.Notifications == count) throw new Exception("No refresh");
        await Task.Delay(440);
        view.Size = new Size(820, 540);
        await Until("innerWidth<900");
        await Shot("desktop-small");
        if (gallery)
        {
            await Page("任务列表", "tasks");
            await Until("document.querySelector('[data-open-results]')");
            await Shot("desktop-tasks-small");
            await Click("[data-view=outputs]");
            await Until("document.querySelector('[data-file] img')?.naturalWidth>0");
            await Task.Delay(500);
            await Shot("desktop-outputs-small");
            await Click("[data-kind-row] [data-kind=原画]");
            await Task.Delay(350);
            await Shot("desktop-art-small");
            await Page("团队角色", "team");
            await Shot("desktop-roles-small");
            await Page("项目概览", "home");
        }
        Console.WriteLine("Small viewport " + await Js("[innerWidth,innerHeight,document.body.scrollWidth,Array.from(document.querySelectorAll('[data-slot=card]'),b=>b.offsetTop)]"));
        Console.WriteLine($"Reader {view.Reads} passes, {view.Notifications} notifications, {Clock.ElapsedMilliseconds} ms total");
    }
}
