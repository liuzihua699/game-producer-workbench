# 给安装者和 AI 助手

安装仅涉及当前 Windows 用户。桌面程序从 2.0 起为「团队进度」。安装包可以从源码构建，也可在发布后下载自 [liuzihua699/game-producer-workbench 的正式发布页](https://github.com/liuzihua699/game-producer-workbench/releases/latest)。用户只要求安装时，到自检通过即结束。接入游戏、升级已有版本、安装系统依赖和公开资料分别处理。

**默认离线。** 获取安装包并备齐本机依赖后即可安装和使用。安装、自检、升级与新建项目均不接入 Tripo，不要求登录或购买积分，不安装 Blender，不修改客户端的 MCP 配置。使用本地审图时再按 [Blender 说明](BLENDER.md) 准备。使用云端服务时再按[美术流程](ART.md)确认当次授权。

## 1　核对环境

需要本机 Windows x64、可用的 **Python 3.12 x64** 和 **.NET 10 Desktop Runtime x64**。在 PowerShell 中运行。中文 Windows PowerShell 5.1 可能还在用旧代码页。每次开新终端，先运行第一行，将本次会话的输入管道和终端输出设为 UTF-8。

```powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
py -3.12 -I -B -S -X utf8 -c "import sys,struct; print(sys.version, struct.calcsize('P')*8)"
dotnet.exe --list-runtimes
```

Python 应显示 3.12、AMD64 和 64。没有 `py` 启动器时，核实 `python.exe` 版本后，以下所有 `py -3.12` 都可换成该命令或同一解释器的完整路径。Python 用于安装器和制作人命令。桌面窗口由 .NET 直接读取本机项目资料。

桌面端需要 Microsoft Edge WebView2 运行时，安装预检结果中的 `webview2` 返回检测到的注册版本。显示 `null` 时，请核实本机是否提供了 WebView2。

运行时列表应含 `Microsoft.WindowsDesktop.App 10.0.x`。缺少依赖时，说明缺少哪一项，取得安装依赖的授权后再从 [Python](https://www.python.org/downloads/windows/) 或 [Microsoft](https://dotnet.microsoft.com/download/dotnet/10.0) 获取对应 x64 版本。无需安装 Python 包或 .NET SDK。请勿关闭系统防护、绕过安全提示或用管理员权限覆盖已有文件。

## 2　下载并核对同一版本的两个附件

确认正式发布标签为 2.0.0 或更新版本。若最新标签仍为 1.x，请使用[源码构建](https://github.com/liuzihua699/game-producer-workbench/blob/main/docs/DEVELOPMENT.md)生成的完整安装包。下例只下载这个标签下的 Windows ZIP 和独立校验文件，校验成功后解压到全新本地目录。不要在游戏、已安装的程序或技能目录里解压，也不要把日志、脚本或下载的校验文件放进解压目录。

```powershell
$ErrorActionPreference = 'Stop'
$repo = 'liuzihua699/game-producer-workbench'
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/latest"
$tag = $release.tag_name
if ($release.draft -or $release.prerelease -or $tag -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') {
    throw '请核对正式发布页和版本号'
}
$name = 'GameProducerWorkbench-win-x64.zip'
$base = "https://github.com/$repo/releases/download/$tag"
$work = Join-Path ([IO.Path]::GetTempPath()) ('gpw-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$zip = Join-Path $work $name
$folder = Join-Path $work 'release'
Invoke-WebRequest -UseBasicParsing -Uri "$base/$name" -OutFile $zip
Invoke-WebRequest -UseBasicParsing -Uri "$base/$name.sha256" -OutFile "$zip.sha256"
$expected = [IO.File]::ReadAllText("$zip.sha256").TrimEnd()
$actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
if ($expected -cne "$actual  $name") { throw 'ZIP 校验失败，停止安装' }
Expand-Archive -LiteralPath $zip -DestinationPath $folder
if ([IO.File]::ReadAllText((Join-Path $folder 'VERSION')).Trim() -cne $tag.Substring(1)) {
    throw '包内版本与标签不符'
}
Set-Location -LiteralPath $folder
```

如果 API 访问受限，可在正式发布页人工选定同一标签的两个附件，做同样的 SHA256 与版本核对。发布页正文也列出 ZIP 摘要。请核实发布者和仓库来源。SHA256 用于核对字节，不能替代对来源的信任。此版 EXE 未做发行者代码签名。GitHub 自动生成的 `Source code` 压缩包仅供开发，里面没有已构建的 EXE。

## 3　先预检，再安装

从校验后的解压目录逐条执行。安装器输出一行 JSON。通过管道得到的 `\u` 转义由 `ConvertFrom-Json` 解码。每次都检查退出码和 `ok`。遇到非零退出码、`ok=false` 或结果不明，按 `message` 和 `next` 处理，不能接着执行下一条。

```powershell
$raw = py -3.12 -I -B -S -X utf8 .\install.py --check
$code = $LASTEXITCODE
$result = $raw | ConvertFrom-Json -ErrorAction Stop
$result
if ($code -ne 0 -or $result.ok -ne $true) { throw '预检未通过，请查看上面的提示' }
```

- `ready` 可以安装。`unchanged` 表示已装相同版本，直接自检。
- `upgrade-available` 表示检测到受管旧版本，先暂停。用户明确要求升级后，关闭工作台，单独运行 `py -3.12 -I -B -S -X utf8 .\install.py --upgrade` 并核对结果。升级成功后重新执行预检，再按 `unchanged` 自检。
- 如果用户不需要快捷方式，给预检、安装或升级、自检每条命令都加 `--no-shortcut`。这不会删除已有快捷方式。

```powershell
if ($result.state -eq 'ready') {
    $raw = py -3.12 -I -B -S -X utf8 .\install.py --install
    $code = $LASTEXITCODE
    $installed = $raw | ConvertFrom-Json -ErrorAction Stop
    $installed
    if ($code -ne 0 -or $installed.ok -ne $true) { throw '请查看安装器提示' }
} elseif ($result.state -ne 'unchanged') {
    throw '请按预检结果确认下一步'
}
$raw = py -3.12 -I -B -S -X utf8 .\install.py --verify
$code = $LASTEXITCODE
$verified = $raw | ConvertFrom-Json -ErrorAction Stop
$verified
if ($code -ne 0 -or $verified.ok -ne $true -or $verified.state -ne 'verified') {
    throw '请查看自检提示'
}
```

收到 `state=verified` 后，报告版本、校验结果、快捷方式是否已核对和第一条使用指令。自检核对安装文件及所选快捷方式。只有实际启动并观察过窗口，才能报告界面测试通过。

| 位置 | 内容 |
| --- | --- |
| `%LOCALAPPDATA%\GameProducerWorkbench\App` | 「团队进度」桌面程序、依赖、使用说明与新项目模板 |
| `%USERPROFILE%\.agents\skills\game-producer` | 游戏制作人总入口 |
| `%USERPROFILE%\.agents\skills\producer-projects` | 接入、改名、归档和恢复 |
| `%USERPROFILE%\.agents\skills\producer-ask` | 答疑、进度、风险与用法，接入游戏前也可提问 |
| `%USERPROFILE%\.agents\skills\producer-doctor` | 离线检查工作台、当前项目和可选美术工具 |
| 当前用户的桌面 | `团队进度.lnk` |
| `%LOCALAPPDATA%\GameProducerWorkbench` | 安装记录、使用后生成的 `projects.json` 索引，保留原有外观配置 |
| `%LOCALAPPDATA%\TeamProgress` | 上次打开的项目编号与 WebView2 本机缓存 |

## 4　接入与验证

回到目标游戏根目录开启新会话。用户明确要求接入且给出显示名及唯一代号后，按 [游戏制作人](../skills/game-producer/SKILL.md) 和 [项目管理](../skills/producer-projects/SKILL.md) 操作。代号为 2 至 12 位大写字母或数字，以字母开头，避开 `DIS`、`DEC`、`CHG`、`ITR`、`MEM`。不依赖 Git。

空白接入会建立独立身份、命令、岗位与项目技能，不覆盖已有 `AGENTS.md`。完整旧项目用 `register`，迁址用 `relink`。选择新项目后按 `F5`。只读验证可发 `$producer-ask status`。如需写入演示，用专门的测试目录，或取得用户对登记内容的确认。每次写入都应拿到编号并在同一项目回读。

## 环境检查

在 Codex 中发 `$producer-ask commands` 查看用法，发 `$producer-ask tripo auth` 仅了解登录步骤。需要实际检查时可直接发 `$producer-doctor`。如果菜单还没更新，先确认 `%USERPROFILE%\.agents\skills\producer-ask` 下有 `SKILL.md` 与 `agents\openai.yaml`，在当前目录新开会话，或让助手读取[答疑技能](../skills/producer-ask/SKILL.md)。若已有项目仍显示 Help 或中文标题，请看[旧项目的技能更新](UPGRADE.md#更新已有项目的技能菜单)。下列是[环境检查](../skills/producer-doctor/SKILL.md)使用的离线脚本。

~~~powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$check = Join-Path $env:USERPROFILE '.agents\skills\producer-doctor\scripts\check.py'
py -3.12 -I -B -S -X utf8 $check
~~~

| 检查范围 | Codex 对话 | 在上面的 PowerShell 命令末尾加 |
| --- | --- | --- |
| 全部 | `$producer-doctor` | 可省略或加 `--scope all` |
| 工作台和当前项目 | `$producer-doctor workbench` | `--scope workbench` |
| 项目美术工序和工具 | `$producer-doctor art` | `--scope art` |
| Blender 程序和桥接配置 | `$producer-doctor blender` | `--scope blender` |
| Tripo 技能和连接配置 | `$producer-doctor tripo` | `--scope tripo` |
| 只看用法 | `$producer-ask commands` | `--help` |

省略范围会检查全部。加 `--json` 可读取每项的 `state`、`detail`、`impact`、`next`。退出码 0 和 `ok=true` 只说明本次所检查的必需项没有报错。单独检查可选工具时也要看各项状态。退出码 1 表示基础项缺失或待核实，参数错误为 2。无法启动 Python 时先回到第一步核对解释器。

- **在游戏目录之外**　可以查本机。只有当前目录与登记身份一致且没有归档，才查项目内文件。缺少旧版美术工序时可按[升级说明](UPGRADE.md)处理。
- **未找到 Blender**　确认便携版的实际位置。检查只覆盖常用目录和全局桥接配置。本地程序和桥接配置分别报告，命令行审图不要求 MCP。
- **Tripo 待核实**　插件文件、MCP 连接和账号授权是三件事。仅找到缓存不会证明插件已启用。全局配置以 `CODEX_HOME` 或用户目录下的 `.codex` 为准。其他客户端或工作区单独设置的连接可能未覆盖。[按需连接](ART.md#提前连接-tripo)。
- **文件已找到**　这里只做静态诊断，不执行目标程序、不测试账号、不验证安装包哈希。完整的受管文件和快捷方式核验请使用对应版本的 `install.py --verify`。

## 常见情况

| 情况 | 下一步 |
| --- | --- |
| 找不到 EXE、清单或校验不通过 | 重新核对下载来源、版本和 ZIP，解压到全新目录。保留 `.agents`、`.codex` 等子目录，别把脚本或额外文件放入包内。 |
| 同名目录、快捷方式、受管文件变动、残留锁 | 保留原件并报告冲突。核实来源和备份后另行处理，不直接删除目录、锁或安装记录。 |
| 目标路径被拒绝 | 使用本机绝对路径。网络共享、目录联接、符号链接、盘符根和有冲突的管理目录不适合接入。 |
| 看不到技能 | 在新会话里直接读上表对应目录的 `SKILL.md`。已接入游戏的本地入口是 `.agents/skills/producer-workbench/SKILL.md`。 |
| 空看板或读不到项目 | 按 `F1` 看接入帮助。核对 Python、索引、游戏根目录、项目是否归档及权限，不要重建身份。 |
| 升级后游戏仍使用原约定 | 程序与全局技能可升级。已有游戏的脚本、技能和岗位留在原处，可按[现有项目升级](UPGRADE.md)逐个检查再决定。 |

备份时保存整个游戏的管理目录、岗位配置和证据。索引只保存定位信息，不能靠它恢复讨论和任务。在项目中提交或分享管理文件前，先检查它们是否包含不宜公开的内容。

## 可选的隔离试装

给预检、安装和自检命令都加 `--sandbox-root <全新本地绝对目录>`，例如 `--sandbox-root $testRoot`。安装器将使用该目录下的 `LocalAppData`、`UserProfile` 和 `Desktop`。试装根与解压目录必须分开，不能预先创建空的试装根。

**试装参数只约束安装器。** 若还要在隔离环境运行诊断、启动程序或登记测试游戏，使用单独测试进程，仅在该进程中设置以下变量。不要直接从真实桌面双击沙盒里的快捷方式。

```powershell
$env:LOCALAPPDATA = Join-Path $testRoot 'LocalAppData'
$env:USERPROFILE = Join-Path $testRoot 'UserProfile'
$env:HOME = $env:USERPROFILE
$env:APPDATA = Join-Path $testRoot 'AppData'
$env:CODEX_HOME = Join-Path $env:USERPROFILE '.codex'
$homeDir = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench'
$env:PRODUCER_DESK_REGISTRY = Join-Path $homeDir 'projects.json'
$env:PRODUCER_DESK_PREFS = Join-Path $homeDir 'appearance.json'
```

从该进程运行 `$env:USERPROFILE\.agents\skills\producer-doctor\scripts\check.py` 可以验证试装。请显式隔离 `CODEX_HOME`，否则可能读取原用户的全局 MCP 配置。试装仍使用本机的 Python、系统运行时和系统常用的程序目录。

从该进程调用 `$homeDir\App\GameProducerWorkbench.exe` 或 `$homeDir\App\Production\Desk\studio.py`。测试结束关闭测试进程。不要把测试变量设置为用户或系统的永久环境变量。
