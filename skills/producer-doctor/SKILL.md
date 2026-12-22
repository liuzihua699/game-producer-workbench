---
name: producer-doctor
description: 只读检查 Windows 游戏制作人工作台、当前游戏接入和可选美术工具。用于询问本机缺什么、Blender 能否找到、Tripo 是否配置或如何提前授权。离线诊断不登录、不修复、不生成。
---

# 制作人 · 环境检查

## 选择检查范围

| 在对话中发送 | 检查内容 | 脚本 `--scope` |
| --- | --- | --- |
| `$producer-doctor` 或 `$producer-doctor all` | 本机和当前项目的全部检查 | `all` |
| `$producer-doctor workbench` | 基础依赖、工作台、当前项目接入、岗位和技能 | `workbench` |
| `$producer-doctor art` | 当前项目的美术流程、Blender 和 Tripo 配置 | `art` |
| `$producer-doctor blender` | Blender 程序、桥接脚本和 MCP 配置 | `blender` |
| `$producer-doctor tripo` | 本机 Tripo 技能和 MCP 配置 | `tripo` |

- 命令后带有 `help` 或 `--help`（如 `$producer-doctor help`、`$producer-doctor --help`）、引用示例或只问用法时，只列相关的可复制对话命令，不执行。只问 Tripo 授权方法时，按下方说明回答。
- 用户也可以直接用中文提问。只有直接发送 `$producer-doctor`、指定 `all` 或要求检查整个环境时，才检查全部。参数无法识别、互相冲突或多余时，只列可用命令，不做任何检查。

## 离线执行

接入第一款游戏前也可使用。没有所在机器的命令权限时，明确说明无法实测。

在用户当前目录执行本技能附带的 [检查脚本](scripts/check.py)。不要先切换到安装目录或工作台最近打开的游戏。只用受信任的 Python 3.12 x64。Windows PowerShell 示例使用用户级安装位置。若直接从已核实的发行包调用，改用同一技能目录下脚本的绝对路径。

~~~powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$check = Join-Path $env:USERPROFILE '.agents\skills\producer-doctor\scripts\check.py'
py -3.12 -I -B -S -X utf8 $check --scope blender --json
~~~

示例只查 Blender。按上表选取固定范围值替换 `blender`，不要拼接用户原文。没有 `py` 时用同版 `python.exe` 替换 `py -3.12`。找不到解释器或脚本时，先报告哪个缺失，其余标为未检查。不要下载、安装或改配置。诊断无需打开窗口，不运行游戏或 Blender，不查询账号、联网服务、令牌库或余额，不登记任务或项目记忆。

## 怎样答复

- 先回答用户要做的事现在能否继续。按 `checks` 的 `state`、`impact` 和 `next` 说明实际缺项与一个可执行的下一步。不要只看 `ok`。可选项不影响其他路径，离线未核验要明确写出。
- 没有接入的目录仍可检查本机。未登记、归档或身份不符时不要另找项目。文件存在只能说明静态检查结果。不要将其说成运行验证、完整性认证或已登录。
- 不显示原始配置、个人路径、凭据或其他项目资料。用户只问一个工具时，只答该工具和直接影响。用户要修复时，针对具体缺项另行处理。

## 提前授权 Tripo

`$producer-help tripo auth` 或只问授权方法时，只说明步骤，提醒用户在终端执行下列命令会发起联网授权。不要代为运行命令、检查配置、打开浏览器或登录。

- 已配置官方连接时，可运行 `codex mcp login tripo`。使用别名时换成实际连接名。
- 尚未配置且名称可用时，可运行 `codex mcp add tripo --url https://msapi.tripo3d.ai/mcp`。遇到同名但地址不符的配置先核实，不覆盖。
- 用户在浏览器中完成授权后，新开 Codex 会话。不要在聊天中收取密钥。离线无法确认登录、令牌有效期或余额。

如用户另行明确要求代为连接，再按 [Tripo 官方 Codex 说明](https://github.com/Tripo-Developer/Tripo-Studio-MCP/blob/main/INSTALL.md#connect-in-codex) 核对地址和连接名。仅获准登录时，连接账号后就停止。开工、上传、生成或消费需另行授权，使用云端服务前核实允许外发的文件、操作、次数与费用上限。
