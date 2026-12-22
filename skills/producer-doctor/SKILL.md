---
name: producer-doctor
description: Run an explicitly requested offline check of the Windows workbench, current project setup, Blender, or Tripo configuration. Route questions and invalid input to Producer Ask.
---

# Producer Doctor

用中文报告实际结果。

## 选择检查范围

| 在对话中发送 | 检查内容 | 脚本 `--scope` |
| --- | --- | --- |
| `$producer-doctor` 或 `$producer-doctor all` | 本机和当前项目的全部检查 | `all` |
| `$producer-doctor workbench` | 基础依赖、工作台、当前项目接入、岗位和技能 | `workbench` |
| `$producer-doctor art` | 当前项目的美术流程、Blender 和 Tripo 配置 | `art` |
| `$producer-doctor blender` | Blender 程序、桥接脚本和 MCP 配置 | `blender` |
| `$producer-doctor tripo` | 本机 Tripo 技能和 MCP 配置 | `tripo` |

- 只执行明确要求的离线检查。咨询用法、Tripo 授权、引用示例、附带 `help` 或 `--help`，以及未知、冲突或多余的参数，全部交给同级 [Producer Ask](../producer-ask/SKILL.md)（`$producer-ask`）只读答疑，不运行脚本。
- 仅直接发送 `$producer-doctor`、指定 `all` 或明确要查整个环境时才检查全部。收到 `$producer-ask` 转来的检查请求时，使用已经明确的单个范围。意图不清时不执行。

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

- 核实退出码和 JSON。脚本返回 1 仍可能有有效的检查结果。输出为空、无法解析或范围不符时说明未能完成检查。先回答用户要做的事现在能否继续。按 `checks` 的 `state`、`impact` 和 `next` 说明实际缺项与一个可执行的下一步。不要只看 `ok`。可选项不影响其他路径，离线未核验要明确写出。
- 没有接入的目录仍可检查本机。未登记、归档或身份不符时不要另找项目。文件存在只能说明静态检查结果。不要将其说成运行验证、完整性认证或已登录。
- 不显示原始配置、个人路径、凭据或其他项目资料。用户只问一个工具时，只答该工具和直接影响。用户要修复时，针对具体缺项另行处理。
