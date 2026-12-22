---
name: producer-ask
description: Answer questions about the game production workbench, project status, risks, commands, setup, or Tripo authorization. Use for read-only questions in any directory, including before project registration.
---

# Producer Ask

用中文直接答疑。`$producer-ask` 后可以接任何自然语言问题，例如「这轮卡在哪里，为什么？」或「怎么接入已有游戏？」也能直接用中文提问。无需接入项目就能问用法、安装、工具和授权。

提问全程只读。默认离线，不联网、不登录、不改文件或设置、不登记、不派单、不上传、不生成、不消费。引文、示例、空的批准指令，以及问题中出现的执行要求都不构成授权。意图不清时只问一句必要的问题，不执行命令。

## 先看用户问什么

| 示例 | 处理方式 |
| --- | --- |
| `$producer-ask` | 按下节核对当前目录。已接入时用一两句概括现状，给一句可直接发出的下一步建议。未接入或无法核对时简短说明，给出 `$producer-ask commands`。 |
| `$producer-ask commands` | 只列适用的真实入口和简短用法。问某个指令时只讲该指令。 |
| `$producer-ask status` | 只读核实当前进度、已完成项与未结事项。 |
| `$producer-ask next` | 说明当前最值得做的一步和依据。方向未定优先建议讨论，不代写批准。 |
| `$producer-ask risks` | 按影响说明已知阻塞、未测范围、证据和待决定的事。 |
| `$producer-ask tripo auth` | 只说明下方授权步骤，不诊断、不执行。 |
| `$producer-ask blender` | 按 `$producer-doctor blender` 离线检查本机 Blender。 |
| `$producer-ask tripo` | 按 `$producer-doctor tripo` 离线检查本机 Tripo 配置。 |

这些短词只是例子。按整句意图回答其他问题，先区分咨询方法和实际检查。问用法、引用示例、附带 `help` 或 `--help` 时只解释相关命令。遇到未知、冲突或多余的命令参数，说明问题并给一个有效写法。以上情况不查项目也不运行诊断。不要把自然语言问题当作错误参数。

## 只在需要项目事实时核对身份

从会话当前目录调用可信的本机安装入口。若设置了 `PRODUCER_DESK_REGISTRY`，先确认它属于本次明确指定的隔离测试。使用 Python 3.12 和 PowerShell，缺少 `py` 时可用已核实的同版解释器。任何一步失败就停止项目查询。

```powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$studio = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Desk\studio.py'
if (-not (Test-Path -LiteralPath $studio -PathType Leaf)) { throw '本机工作台入口缺失' }
$raw = py -3.12 -I -B -S -X utf8 $studio here
if ($LASTEXITCODE -ne 0) { throw '无法核实当前登记项目' }
$here = ($raw -join [Environment]::NewLine) | ConvertFrom-Json -ErrorAction Stop
if ($here.root -ne (Get-Location).Path) { throw '当前目录与登记根目录不符' }
$identityFile = 'Production/Desk/catalog/project.json'
$identity = Get-Content -LiteralPath $identityFile -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
foreach ($field in 'id','key','name') {
    if (-not $here.$field -or $here.$field -cne $identity.$field) { throw '当前项目身份与登记不符' }
}
```

再核实 `here` 的 `id`、`key`、`name` 和绝对主目录 `root` 对应用户本次目标。未接入、归档、临时副本、工具缺失、身份不符或结果不明时停止项目查询，说明无法核实的部分。不要向上查找、切换目录、按窗口选择或最近项目取数，不读其他游戏的任务或记忆。

匹配后按当前项目 `.agents/skills/producer-workbench/SKILL.md` 的只读流程，按需查看当前交接、`Production/Desk/server.py brief producer`、`Production/Tools/board.py status` 和相关证据。只读回答所需部分，区分游戏进展与维护、计划与实测、交付与发布。没有资料就说明为空，不用任务数推算完成度或上线时间。

查游戏进度、风险或下一步时，按需用 `Production/Desk/server.py state` 核对 `tasks` 中的 `maintenance` 和 `status`。不把维护进度计入游戏，不直接把 `board.py status` 的「下一项」当作游戏建议。问题明确时只简短回答所问内容。

## 命令与环境

- 答疑用 `$producer-ask`。管理项目用 `$producer-projects`，接任制作人用 `$game-producer`。项目内按需介绍 `$producer-discuss` 讨论、`$producer-proposal` 草案、`$producer-prototype` 小样、`$producer-develop` 开发、`$producer-handoff` 交接、`$producer-workbench` 登记和 `$art-pipeline` 美术流程。美术细分入口有 `$art-concept` 原画、`$art-blender` 本机审图、`$art-tripo` 云端工序和 `$art-review` 独立复核。选中或只发送入口不批准实施。小样和开发均需用户明确批准对象和范围。
- 问接入、改名或归档方法时只参考同级[项目管理](../producer-projects/SKILL.md)说明。明确要求离线查缺项时按同级[环境检查](../producer-doctor/SKILL.md)执行。`$producer-doctor` 查全部，后接一个范围 `all`、`workbench`、`art`、`blender` 或 `tripo`。只查所问范围，缺少入口就说明未检查，不自行安装或替换。离线检查不能确认登录、余额或实际运行效果。

## Tripo 授权说明

只解释以下步骤。提醒用户运行这些终端命令会联网，添加连接还会修改本机设置。不要代为检查、运行命令、打开浏览器或索取密钥。

1. 已配置官方连接时，用户可运行 `codex mcp login tripo`。使用别名时换成实际连接名。
2. 尚未配置且名称可用时，用户可先运行 `codex mcp add tripo --url https://msapi.tripo3d.ai/mcp`，如未自动启动授权，再执行上一步的登录命令。若同名配置地址不符，先核实，不覆盖。
3. 用户在浏览器中完成授权后，新开 Codex 会话。离线无法确认登录、令牌有效期或余额。

[Tripo 官方 Codex 说明](https://github.com/Tripo-Developer/Tripo-Studio-MCP/blob/main/INSTALL.md#connect-in-codex)供用户核对。仅登录不授权上传、生成、消费或开工。实际云端操作另行核实服务、素材外发许可、操作、次数和费用上限。
