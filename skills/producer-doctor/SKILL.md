---
name: producer-doctor
description: 只读检查 Windows 游戏制作人工作台、当前游戏接入和可选美术工具。用于询问本机缺什么、Blender 能否找到、Tripo 是否配置或如何提前授权。离线诊断不登录、不修复、不生成。
---

# 制作人 · 环境检查

只问用法或如何授权时，直接解释对应步骤。明确要求检查或单独调用本技能时，执行下方本地检查。可以在接入第一款游戏前使用。没有所在机器的命令权限时，明确说明无法实测。

## 按问题选择范围

| 用户想知道 | `--scope` |
| --- | --- |
| 本机还缺什么，或未限定范围 | `all` |
| 工作台能否使用，当前目录有没有接入，岗位或项目技能缺哪些 | `workbench` |
| 当前项目是否具备美术工序及本地、云端工具 | `art` |
| 有没有 Blender，能否找到本地桥接脚本 | `blender` |
| Tripo 的本机技能和 MCP 连接是否已配置 | `tripo` |

在用户当前目录执行本技能附带的 [检查脚本](scripts/check.py)。不要先切换到安装目录或工作台最近打开的游戏。只用受信任的 Python 3.12 x64。Windows PowerShell 示例使用用户级安装位置。若直接从已核实的发行包调用，改用同一技能目录下脚本的绝对路径。

~~~powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$check = Join-Path $env:USERPROFILE '.agents\skills\producer-doctor\scripts\check.py'
py -3.12 -I -B -S -X utf8 $check --scope all --json
~~~

按表替换 `all`。没有 `py` 时用同版 `python.exe` 替换 `py -3.12`。找不到解释器或脚本时，先报告哪个缺失，其余标为未检查。不要下载、安装或改配置。诊断无需打开窗口，不运行游戏或 Blender，不查询账号、联网服务、令牌库或余额，不登记任务或项目记忆。

## 怎样答复

- 先回答用户要做的事现在能否继续。按 `checks` 的 `state`、`impact` 和 `next` 说明实际缺项与一个可执行的下一步。不要只看 `ok`。可选项不影响其他路径，离线未核验要明确写出。
- 没有接入的目录仍可检查本机。未登记、归档或身份不符时不要另找项目。文件存在只能说明静态检查结果。不要将其说成运行验证、完整性认证或已登录。
- 不显示原始配置、个人路径、凭据或其他项目资料。用户只问一个工具时，只答该工具和直接影响。用户要修复时，针对具体缺项另行处理。

## 提前授权 Tripo

本地配置只能说明是否找到连接。离线无法判定账号是否登录、令牌是否过期。只问授权方式时，告诉用户可另发「只连接 Tripo，让我在浏览器里授权，不上传、不生成、不消费」。**诊断到此结束。**

收到用户明确的连接请求后，才另按 [Tripo 官方 Codex 说明](https://github.com/Tripo-Developer/Tripo-Studio-MCP/blob/main/INSTALL.md#connect-in-codex) 核对服务地址和连接名，让用户在浏览器里完成授权。不在聊天中收取密钥。不要覆盖已有连接。连接账号不授予上传、开工或消费权限。仅需登录时到此停止。
