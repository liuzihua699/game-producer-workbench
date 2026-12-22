---
name: art-pipeline
description: Plan and track production of a game art asset, including roles, parts, optional Tripo and Blender work, costs, evidence, revisions, and approval.
---

# Art Pipeline

只问用法、现状或其他问题时，由用户级 `$producer-ask` 用中文只读回答，不执行下列操作。只发入口不授权制作、运行工具、外发或消费。

主会话担任制作人。先读[本项目工作台](../producer-workbench/SKILL.md)，从登记主目录核对身份、已有约定和任务。用户问怎么做时先解释，不运行写命令。岗位只回传结果，由制作人单独登记。没有所需工具或审批时，给出能做的部分和下一步，不能把规划或本地验证当成云端结果。

**默认离线。** 安装、接班、规划、验证和 Blender 作业都不连接 Tripo，不查账号，不提示登录。用户明确要执行具体云端操作时，再核对该操作所需的接入和授权。只在实际需要时启用相应工具。先按[Tripo 制作](../art-tripo/SKILL.md)确认本次可外发的内容和次数、积分上限及预留。

## 先选适合这件作品的路径

- 先明确它出现在哪里、画面上有多大、谁是主角、要看的方向和动作。留存当前同机位原帧、目标分辨率和不许改动的识别特征。先定验收，再派人。
- 只需二维绘制时保持二维。需要可复用几何时，分清离线辅助出图、实时模型和两者都要。工具的选择不改变游戏的运行方式。一次只批准小样时，止于对应的证据和对照。
- 每件能独立退回的资产对应一个任务。先查重。明确获准实施后按制作人工作台建单，锁定写入范围，先执行正式任务的 `start`。工具演练建维护单，用自定义工序，标清“测试夹具”。已有任务只按实际范围接入。

## 组织工序

| 阶段 | 责任与交付 |
| --- | --- |
| 需求、原画、多视图与分件 | 制作人写清范围。原画岗位按[概念设计](../art-concept/SKILL.md)交付一致的参考。独立美术总监先审剪影和设计。 |
| 三维来源 | 三维资产制作岗按 [Tripo 制作](../art-tripo/SKILL.md)提交分件计划、预估和来源。制作人核实外发许可、预留积分后才允许指定操作者提交。仅复用本地资产时明确跳过可选云端步骤。 |
| 合装与材质 | 技术美术岗按 [Blender 技术美术](../art-blender/SKILL.md)处理可编辑副本，核对网格、UV、材质与参考视角。人物另查骨骼蒙皮，动效岗检查姿态与动作。 |
| 接入、验收和定稿 | 主程序按项目技术栈和获准范围接入。QA 检查技术表现，独立美术总监按[复核办法](../art-review/SKILL.md)盲看同场对照，制作人把结论交给用户定稿。 |

派单前按实际角色 id 读 `brief`。写清任务、目标、输入版本、允许目录、禁止项、资产归属、证据位置和退出条件。岗位名称与 id 查本项目 `Production/Desk/catalog/roles.json`。模型、贴图和工程各保留有编号的新副本。共享同一个 Blender 工程、云端请求、引擎实例和构建目标的写入须串行。每一步回传本次版本、变动、证据、未测项和下一步。不支持委派时保留待独立复核。

## 登记与核验

以下为 PowerShell 示例。先执行本项目身份核验，所有变量都来自本次已核实的任务与资料。`python` 指 Python 3.12。只在本项目主目录调用受信任的工具。

```powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$art = 'Production/Desk/art.py'
if (-not (Test-Path -LiteralPath $art -PathType Leaf)) { throw '本项目未接入美术工序，请先核对版本' }
python -I -B -S -X utf8 $art --help
```

在当前游戏的工作台 `state` 查任务。已存在 `artFlow` 时直接回读，否则在获准后初始化一次。`prop` 用于道具，`character` 增加骨骼和动作。局部或离线演练可以将 `--preset prop` 换为 `--stages $file`。文件为项目内相对路径，UTF-8 JSON 数组，每项含工序 `id`、`title`、完整岗位 `role`，确实允许跳过才写 `optional: true`。仅通过自定义列表缩小或细分工作，不能绕开外发、费用、验收或定稿要求。

```powershell
python -I -B -S -X utf8 $art init $task --preset prop --title $title
```

**每次变化前后都回读。** 不要把下列示例串成自动批准脚本。非零退出码、修订冲突或结果不明时先核实实际状态。

```powershell
$raw = python -I -B -S -X utf8 $art show $task
if ($LASTEXITCODE -ne 0) { throw '无法核实美术工序' }
$flow = ($raw -join [Environment]::NewLine) | ConvertFrom-Json
$rev = $flow.rev
$flow.stages | Select-Object id,title,role,status
```

选择本次动作。`$stage` 为回读的工序 id，`$note` 是已经发生的事实和理由。每次都要更新 `$rev`。

| 时机 | 在 `python -I -B -S -X utf8 $art` 后使用的参数 |
| --- | --- |
| 实际开工 | `start $task $stage --rev $rev --note $note` |
| 受阻、恢复 | `block $task $stage --rev $rev --note $note` 或 `resume $task $stage --rev $rev --note $note` |
| 改派 | `assign $task $stage --rev $rev --role $role --note $note` |
| 略过明确可选项 | `skip $task $stage --rev $rev --note $note` |
| 结清工序 | `done $task $stage --rev $rev --note $note --evidence $path`，多件重复 `--evidence` |
| 退回出错位置 | `rework $task $stage --rev $rev --reviewer $reviewRole --note $note` |

证据按版本放在 `Production/Reports`、`Proof`、`QA/Trials` 或 `QA/Reports`，使用项目相对路径，交付后不可覆盖。高容量源件留在已批准的位置，可提交缩图和带有文件摘要的审计报告。写后核对证据状态、历史与下一步。同步真实岗位回报和任务流转。终审 `feedback` 只有在用户明确采纳本版后才用 `done` 加 `--confirmed`。普通验收、定稿、合入和发布各自独立。按真实结果更新工作台变更记录并交接。
