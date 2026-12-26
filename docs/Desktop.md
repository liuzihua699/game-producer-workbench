# 团队进度 · TeamProgress

面向本地制作记录的只读 Windows 桌面应用。入口是项目概览。团队角色显示岗位与成员分工。节点视图展示并行工作、跨任务关系和工序交接。任务列表支持进度与成果两种视图。原画、模型及其他文件按任务展示，版本作为筛选条件。操作和指标口径见 [使用说明](../Usage.md)。

## 界面来源

以 [satnaing/shadcn-admin](https://github.com/satnaing/shadcn-admin/tree/de00d9aecf83d50a2aba9770fdf25c4811b39281) 为界面基础。保留 [Sat Naing 的 MIT 许可](../licenses/shadcn-admin.txt)。上游链接固定到选用的提交。

| 原版 | 本项目如何使用 |
| --- | --- |
| [Dashboard](https://github.com/satnaing/shadcn-admin/blob/de00d9aecf83d50a2aba9770fdf25c4811b39281/src/features/dashboard/index.tsx) | 沿用侧栏、四项指标和双栏概览，替换为任务进度和成员回报。 |
| [Tasks](https://github.com/satnaing/shadcn-admin/blob/de00d9aecf83d50a2aba9770fdf25c4811b39281/src/features/tasks/components/tasks-table.tsx) | 复用 TanStack 表格、筛选、排序、分页和显示列，点击行打开只读详情。 |
| [Chats](https://github.com/satnaing/shadcn-admin/blob/de00d9aecf83d50a2aba9770fdf25c4811b39281/src/features/chats/index.tsx) | 采用成员列表与详情分栏，右侧展示该成员的各项分工和回报。 |
| [React Flow](https://github.com/xyflow/xyflow) 与 [Dagre](https://github.com/dagrejs/dagre) | 使用 React Flow 浏览、平移、缩放和拖动节点。任务全图用 Dagre 做分层布局和连线路由。 |

界面组件在 `web/src`。程序图标复用 Lucide 的 Layers3，来源与许可证见 [Lucide](../licenses/lucide.txt)。发布时自动收录前端依赖的许可文本及 WebView2 许可。

## 结构和只读边界

- `src/Core` 根据本机登记的稳定项目编号选择一个目录，再核对 `Production/Desk/catalog/project.json`。默认视图只解析岗位、维护分类、分工、任务、desk 和可选的 art 台账。工序按记录顺序还原，核对项目和任务的创建时间。
- `ProjectMonitor` 在后台串行读取，合并 250 毫秒内的写入。每 45 秒做一次兜底核对，数据未变化时不发消息，手动刷新除外。任务进度和交付记录共用同一份已核对的快照。只替换附件也会通知界面，进度包不携带文件路径。项目切换会丢弃旧请求的结果。
- `src/Desktop` 使用 WinForms 和 WebView2。前端编译进程序，专用本地来源提供内嵌网页和当前项目的预览流，不启动网络服务。浏览器只能提交当前会话中的文件编号，不能提交任意路径。
- `AssetReader` 读取任务及工序证据、可选的 `Tools/Showcase/media.json` 和本地制作目录。展示索引只提取 JSON 说明，按已登记文件及任务关联，跳过网页和脚本。按任务标记当前送审、完成工序、登记影音、历史提交和退修工序。单个文件保留各任务对应的工序。预览所需的关联贴图与骨骼单独传递，工作文件不计入成果。迭代按记录和里程碑归属。文件读取限制在本地项目允许目录，拒绝路径穿越、链接和外部网址。预览前检查文件状态与登记的 SHA-256。遇到同一路径的多个摘要，有界核对现有内容。
- `AssetSession` 仅在任务列表、节点视图或打开任务详情时存活。从团队、概览或记录打开的单个任务按编号读取，页面切换时撤销旧请求。缩略图最多两路生成，内存缓存不超过 100 份和 10 MiB。图片上限 64 MiB，模型 96 MiB，文档 8 MiB，音视频按范围读取。按需加载 Three.js、FBX、GLB 和 Meshopt，模型依赖只能使用已登记的同组贴图或内嵌资源。第三方许可证随包提供。
- `web/src/model.ts` 定义进度和分工计算，`web/src/features` 包含概览、团队、任务、节点视图、进度记录与任务内预览。构建包不携带项目数据，测试快照、预览和发布产物不进入源码提交。
- 「团队角色」下的「团队动态」展示本项目已登记的讨论、提案、决定、变更和项目记忆。每条取最新修订，按记录更新时间排列。仅在正文相同、同版本、归档状态一致且明确关联唯一决定时，才将对应记忆合并在决定中。关联任务依据记录的任务列表或任务目标、验收项中的明确引用。其余同版本任务另列。应用不访问聊天记录，普通问答不会自动登记。
- 节点视图和图形依赖按需加载。项目树先显示岗位或状态分组，工序按任务展开。全图仅沿已登记的前置关系计算后续影响，另行标注父子、文件引用、共用和正文提及。版本范围外的端点、历史文件和维护工作不会产生当前的任务依赖。数据更新时保留所选节点的屏幕位置和缩放。

## 构建

在 Windows x64 下使用 .NET 10 SDK、Node.js 24、pnpm 11、Python 3.12 x64 和 PowerShell。项目锁定了 NuGet 和前端依赖。首次构建须可访问包仓库，已缓存的环境可复用包。

```powershell
.\Build.ps1
```

构建脚本会运行界面类型检查和模型测试，输出便携目录、便携 ZIP 和带配套命令及技能的完整安装包到 `.artifacts`。运行只需 .NET 10 桌面运行时和 WebView2 运行时。

便携部署可在程序同级预先创建 `UserData` 目录。若使用目录联接，程序先解析目标目录，再启动浏览器。程序会把上次选择的项目及 WebView2 配置和缓存写入该目录。项目登记仍从原位置只读加载。发布时无需携带用户数据。

## 验证

```powershell
dotnet run -c Release --project tests/Check.csproj
node tests/model.mjs
node tests/graph.mjs
dotnet run -c Release --project tests/Desktop/DeskSmoke.csproj -- --live .artifacts/isolated
dotnet run -c Release --project tests/Desktop/DeskSmoke.csproj -- --versions .artifacts/versions
```

桌面测试使用隐藏窗口、隔离浏览器目录和临时项目，覆盖连续写入、切页、空闲岗位、两个版本的产物归属、文件变动、同名项目隔离和 45 秒兜底检查。浏览器交互测试需本机可解析 Playwright 模块，默认使用系统 Chrome，亦可设置 `CHROME_PATH`。从输出目录运行即可把截图和测试文件留在该目录。

```powershell
Push-Location .artifacts
try { node ../tests/browser.cjs --sample --graph --status --updates --check } finally { Pop-Location }
```

真实项目核对仅限已获授权的项目，先在项目根目录按制作流程验证身份。以下两条命令分别读取指定稳定编号的项目并输出本机快照、运行隐藏窗口检查。快照和截图包含真实任务信息，应放在私有目录中。

```powershell
dotnet run -c Release --project tests/Check.csproj -- --preview $projectId .artifacts/snapshot.json
dotnet run -c Release --project tests/Desktop/DeskSmoke.csproj -- $projectId .artifacts/desktop
```

可选的 `--library` 和 `--verify-media` 模式用于本机文件核验。后者会读取已关联的可预览原件，可能产生较多磁盘读取。加上 `--graph` 可在具备正式选稿、多岗位、工序、被引用的原画及模型的项目中验证节点导航和预览。隐藏桌面测试的 `--gallery` 场景需要带正式选稿的原画任务、有卡面工序和送审附件的任务，以及已登记的骨骼、动作、关联渲染图、音视频及迭代，测试会静音检查播放、拖动进度、任务归属和窄窗口布局。

```powershell
dotnet run -c Release --project tests/Check.csproj -- --library $projectId
dotnet run -c Release --project tests/Check.csproj -- --verify-media $projectId
dotnet run -c Release --project tests/Desktop/DeskSmoke.csproj -- $projectId .artifacts/desktop --gallery
dotnet run -c Release --project tests/Desktop/DeskSmoke.csproj -- $projectId .artifacts/graph --graph
```
