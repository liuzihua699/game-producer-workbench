---
name: producer-projects
description: Manage the local game registry in the Windows production workbench. Use for explicit requests to list, register, rename, archive, restore, or relink games.
---

# Producer Projects

用法、项目现状和其他提问统一交同级 [Producer Ask](../producer-ask/SKILL.md)（`$producer-ask`）只读回答。只发 `$producer-projects` 时介绍可选操作，不查询或变更登记。

只执行用户本次指定的动作。问用法、举例和选择看板上的游戏不授予写权限。已给出明确目标和范围时直接处理，只追问缺失的关键信息。接入只建立项目管理资料。

## 准备入口

使用本机安装的管理工具。下面的 `python` 始终指 Python 3.12，可按实际安装用 `py -3.12` 或完整路径。不要把显示名、路径或用户文字直接拼成命令字符串。

```powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$studio = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Desk\studio.py'
if (-not (Test-Path -LiteralPath $studio -PathType Leaf)) { throw '没有找到安装的工作台' }
python -I -B -S -X utf8 $studio --help
```

所有命令都要检查退出码。遇到失败或结果不明，停下依赖此结果的操作，报告问题。不要手改身份或索引、切换到其他游戏重试。若存在 `PRODUCER_DESK_REGISTRY` 覆盖，先核实为本次获准的隔离测试。

## 查询

- 核实本次管理目标时，在当前目录运行 `python -I -B -S -X utf8 $studio here`。它只匹配未归档项目的登记主目录。不能从上级或同名目录猜测。
- 列清单用 `python -I -B -S -X utf8 $studio list`。用 `id` 或 `key` 作为 `$project`，名称只用于识别。
- 目标根目录和 `here` 身份匹配后，回读单个项目进度用 `python -I -B -S -X utf8 $studio status --project $project`。仅在用户要求查看全部项目进度时使用不带项目参数的 `status`。区分空项目、已归档和不可用。统计的是任务数量。

## 接入

先核对用户指定的游戏主目录 `$root`、显示名 `$name` 和代号 `$key`。当前目录可用 `$root = (Get-Location).Path`。使用本机绝对路径，不能是盘符根、网络路径、链接、目录联接、构建输出或临时工作树。代号由 2 至 12 位大写字母与数字组成，首位为字母。记录保留 `DIS`、`DEC`、`CHG`、`MEM`、`ITR`。归档项目仍占用名称、身份和代号。不同游戏不共用管理资料目录。

仅按实际情况选择一条命令。

| 情况 | 操作 |
|---|---|
| 新游戏，或尚无工作台资料的既有工程 | `python -I -B -S -X utf8 $studio init --root $root --key $key --name $name` |
| 已经有完整身份、任务、岗位及记录的工作台项目，需登记到这台电脑 | `python -I -B -S -X utf8 $studio register --root $root --key $key --name $name` |

`init` 安装空白项目资料、项目技能和可选的专业岗位，不依赖 Git。已有 `AGENTS.md` 会保留，把返回的 `notice` 告知用户。遇到文件冲突先报告路径，不覆盖、不重置。`register` 的名称与代号必须和已有身份一致，不复用他人的身份，不用它修补不完整资料。已登记且可用的项目核对即可，迁址按下节处理。

## 变更登记

先确认稳定身份、原名称、代号和目标。可访问时在目标根用 `here` 复核，已归档或失联时用 `list` 与原身份文件核实。

| 用户意图 | 操作 |
|---|---|
| 改显示名，原编号与历史不变 | `python -I -B -S -X utf8 $studio rename --project $project --name $newName` |
| 归档整款游戏，保留原文件并停止业务读写 | `python -I -B -S -X utf8 $studio archive --project $project` |
| 重新校验资料并恢复登记 | `python -I -B -S -X utf8 $studio restore --project $project` |
| 用户已搬迁整个项目，原路径不再存在 | `python -I -B -S -X utf8 $studio relink --project $project --root $newRoot` |

`relink` 只改变索引，需验证原稳定身份和完整资料。不要自行移动项目。恢复登记不意味着恢复开发。

## 回读

按返回的稳定身份核对清单、归档状态及指定项目的状态。接入后在目标根运行 `here`，确认 `id`、`key`、`name`、`root`。需要后续业务时由本项目的 `.agents/skills/producer-workbench/SKILL.md` 处理。回复中说明项目名、代号、操作结果与下一步用法，不公开个人路径、凭据或跨项目内容。
