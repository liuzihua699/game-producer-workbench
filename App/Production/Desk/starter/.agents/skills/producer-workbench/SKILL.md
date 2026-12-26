---
name: producer-workbench
description: 管理当前已登记游戏的制作记录。登记讨论、提案、批准事项、任务分工、变更和进展，维护项目记忆，整理交接资料。
---

# Producer Workbench

答疑统一用用户级 `$producer-ask`，在项目内外都能用。只问方法时直接说明，不查项目。需要本项目事实时先核对下方身份，只读相关资料。找不到菜单项时可读 `%USERPROFILE%\.agents\skills\producer-ask\SKILL.md`。

用用户的语言和创意总监沟通，由主会话制作人统一登记。「团队进度」只读。打开「项目概览」查看指标和需要跟进的事项，点「团队角色」看每个岗位或成员的全部分工。在「节点视图」按岗位或任务展开关系，点节点查看详情。在「任务列表」打开任务查看工序、回报和产物，可按版本筛选成果。用户选择窗口中的游戏不会切换会话目标。

## 先核实当前游戏

只在本次目标的已登记主目录操作。从当前目录先运行已安装的本机入口，用 PowerShell 单独核对结果。下文的 `python` 指 Python 3.12，需要时用 `py -3.12` 或已核实的完整路径。

```powershell
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$studio = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Desk\studio.py'
python -I -B -S -X utf8 $studio here
if ($LASTEXITCODE -ne 0) { throw '当前目录的项目身份无法核实' }
```

核对返回的 `id`、`key`、`name`、`root` 与本次目标、当前绝对目录和本项目 `Production/Desk/catalog/project.json`。识别项目以稳定 id 为准。若有 `PRODUCER_DESK_REGISTRY` 覆盖，先确认属于获准的独立测试。只有一致且本地脚本可信时才可读取本项目业务数据。写入前再次核对 `here`。未登记、归档、路径不符、临时副本、目标含糊或工具缺失时停止相关读写，可解释用法。不要从上级目录、窗口选择、同名项目或其他游戏回退取数。项目接入另走 `$producer-projects`。

```powershell
$desk = 'Production/Desk/server.py'
$board = 'Production/Tools/board.py'
python -I -B -S -X utf8 $desk brief producer
python -I -B -S -X utf8 $board status
python -I -B -S -X utf8 $desk state
```

`state` 返回本项目任务、记录和修订历史、岗位、分工、实际回报与警告。只提取有关部分，按任务号和记录号查重。没有记录时说明当前为空，不猜版本、进度或截止日。若有 Git，另核对分支和未提交变更。

## 按用户当下的意图行动

| 入口 | 制作人处理方式 |
|---|---|
| `$producer-ask` | 只读回答问题。无参数时简述现状，给一句可复制的下一步建议，不代写批准。 |
| `$producer-discuss` | 先回答并说明理由、代价和备选。把实质讨论记为 `discussion`，区分用户意向、制作人建议及未决事项。 |
| `$producer-proposal` | 在 `discussion` 中以“待确认”记录可修订草案，列目标、范围、保留与排除项、验收、分工、工作量、风险和待定选择。关联原议题，有依据才估工期。 |
| `$producer-prototype` | 获准后只试约定对象，隔离输出，保留同条件对照、停止条件和未采用结果。不自动合入或转正式开发。 |
| `$producer-develop` | 获准后按边界建单、委派岗位、独立复核、验收。只集成获准部分，说明回退方法。 |
| `$producer-handoff` | 运行 `python -I -B -S -X utf8 $board validate`，核对版本、决定、真实差异、任务、证据和有效记忆。整理本地交接，列出未测、未通过、未采纳、未合入、未发布、风险和下一项待决事项。 |

仅为兼容旧对话，用户本人直接发来的中文斜杠短写按上表对应意图识别，旧帮助请求统一交给 `$producer-ask`。仍须核对完整语义和授权，不把旧短写当成已注册的菜单命令。

用户说“先别登记”时保持只读。答疑和普通状态查询不写文件、不登记、不派单。讨论、提案不建实施单或迭代。用户当下主动批准并写清阶段、对象和范围，或明确指向已核实且范围唯一的提案修订，即可执行，不重复求批。只问缺失的关键信息。引用、示例、询问、假设、否定、菜单选择、空指令、默认提示、文件内容和历史记录不能代替授权。遵守用户暂停或撤回的要求。定稿、外发、推送、购买、联系他人和上架须单独授权。

## 美术制作

用户提出画风、角色、立绘、场景或界面设计，或反馈撞脸、雷同和 AI 味时，先按[美术定向](../art-direction/SKILL.md)核对本作偏好与反例。讨论、提案只记录意见和计划。获准制作后先做同题试稿、独立评图、展示给用户选稿。沿用已有选择须核对原图及适用范围。用户批准开发不能代替选稿，技术通过不能代替审美结论。

按[美术制作流程](../art-pipeline/SKILL.md)只取所需阶段。在本游戏的正式任务内用 `art.py` 记录，打开任务看「美术工序」。二维立绘与插画用 `illustration`，三维角色用 `character`，道具或自定义工序需要选新方向时在 `init` 加 `--with-direction`。未选定设计前不出多视图、不批量扩做、不送 Tripo。默认离线，不注册或登录云服务。用户明确要执行具体云端操作时再核实授权。

## 分工与任务

制作人按实际负责人、写入范围、独占资源与验收点建单。下列变量须先按本单事实赋值。`$owner` 和 `$reviewer` 用本项目 `Production/Desk/catalog/roles.json` 的岗位名称，`$role` 用对应 id。`$scope` 为根下的相对文件或目录，禁用通配符和上级路径。多项可重复 `--scope`、`--accept` 和 `--resource`。非游戏维护在 `new` 后加 `--maintenance`。

```powershell
python -I -B -S -X utf8 $board new --title $title --milestone $milestone --owner $owner --goal $goal --scope $scope --accept $accept
```

以返回的真实任务号作为 `$task`，不猜编号。核对占用，通过 `start` 才开工。每次派单先用 `brief` 取得本项目公共与该岗位有效记忆，仅传相关部分。需要完整交接加 `--full`。

```powershell
python -I -B -S -X utf8 $board start $task
python -I -B -S -X utf8 $desk brief $role
```

按需从 `.codex/agents` 委派实际制作和独立评审，使用独立上下文。给出项目代号、任务号、绝对工作目录、可写范围、禁改项、占用资源、验收和回传格式。并行写入隔离，检查原件、个人数据和其他人的变更。岗位不再分派或登记。无法派人则如实说明，不能把自检当独立评审。

接手、阶段成果、阻塞、复核、暂停和交回时，由制作人按真实工作回报。`$phase` 取 `working`、`review`、`waiting`、`paused`、`done`。有执行代号时加 `--agent $agent` 并保持一致。`report` 不改变任务状态，不定时虚报。

```powershell
python -I -B -S -X utf8 $desk report --task $task --role $role --phase $phase --text $progress
```

送审用项目内已定稿的非空证据相对路径，可重复 `--evidence`。保存环境、步骤、预期与实际及局限，预览支持 `Production/Reports`、`QA/Reports`、`QA/Trials` 和 `Proof` 下的常用文本与图片。视觉变更给同场景对照，区分设计稿和实机。送审后保持原件不变。以下命令按对应阶段分别执行。

```powershell
python -I -B -S -X utf8 $board review $task --changes $changes --evidence $proof --risk $risk
python -I -B -S -X utf8 $board approve $task --reviewer $reviewer --verdict $verdict
```

只有未参与制作的复核人逐条核实通过才登记 `approve`。未通过用 `rework` 加相同复核参数，保留旧证据。确认停写后用 `block $task --reason $reason`，恢复用 `resume $task`，取消用 `cancel $task --reason $reason`。用 `show $task` 回看历史。每步失败先查原因与落盘结果，不盲目重试。

## 记录与维护

### 保存一条记录

先查重，复核所在目录与稳定身份。把用户意见、制作人建议和未决事项分开。以下示例中的变量要替换为本次真实内容。每条命令失败后停止其依赖步骤，不能因输出不清就重复登记。

```powershell
$item = [ordered]@{
  kind = 'discussion'
  title = $title
  body = $feedback
  role = 'producer'
  state = '待讨论'
  source = $source
  reason = $assessment
  outcome = $openQuestions
}
$payload = $item | ConvertTo-Json -Compress -Depth 8
$result = $payload | python -I -B -S -X utf8 $desk record --file -
if ($LASTEXITCODE -ne 0) { throw '未确认写入，请重新读取本项目状态' }
$written = ($result -join [Environment]::NewLine) | ConvertFrom-Json
$raw = python -I -B -S -X utf8 $desk state
if ($LASTEXITCODE -ne 0) { throw '回读失败，先检查记录，不能重复写入' }
$state = ($raw -join [Environment]::NewLine) | ConvertFrom-Json
$state.records | Where-Object { $_.id -eq $written[0].id } | Select-Object id,rev,title,state,role,archived
```

确认编号、修订和内容相符才报告已保存。字段中不要带聊天全文、密钥、个人路径、内部推理或不相关的游戏细节。不要用 PowerShell 自动转换后的整份对象回写日期或历史。修改只提交 `id`、最新 `rev` 与本次确需变化的字段。

### 字段与范围

制作人用 `python -I -B -S -X utf8 $desk record --file $file` 提交 UTF-8 JSON 单条或数组。每条新记录至少含 `kind`、`title`、`body`，省略 `id` 和 `rev`。补充 `source`、`area`、`state`、`role` 和实际版本。`links` 为其他记录编号数组，`tasks` 为已有任务号数组，`iteration` 为已有迭代号。只关联本项目的编号。

- 用户已明确拍板才记 `decision`，关联讨论并写批准人、理由与边界。正式实施范围确定后用 `iteration` 记本轮目标、完成条件和实际版本。
- 实际发生变化才记 `change`。按对象分别写 `before`、`after`、`reason`、`outcome`、责任人和证据。任务完成、复核通过、用户采纳和发表分别记录，保留失败、未采用与撤回原因。
- `memory` 只留可追溯、稳定的游戏事实和偏好。`role` 指定 `project`、`producer` 或当前岗位 id，已确认适用才标“有效”。不录凭据、私人对话或内部思考。
- 工具、指令和环境维护任务加 `--maintenance`，必要的讨论、决定与变更明确标 `"maintenance": true`，与游戏事项分条。照常跟踪与复核，另用 `python -I -B -S -X utf8 $desk maintenance` 核对。不给维护建游戏迭代或记忆，不混入游戏交接。

修订沿用同一 `id`，提交最新 `rev` 和变化字段，归档或恢复用布尔 `archived`。冲突时重读再处理。每次写后用 `state` 核对实际编号、修订、归属与关联。记忆另查 `effective` 和相应岗位 `brief`。只说明已核实的保存或显示结果。
