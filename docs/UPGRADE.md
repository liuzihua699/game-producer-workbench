# 从 1.x 升级到团队进度 2.0.0


**先升级工作台，再按需选择一款游戏。** 安装器只处理程序、四个全局技能和所选快捷方式。现有游戏保持原样。1.4.0 新建的游戏已包含美术方向、试稿、独立审美复核和选稿工序，项目内共 12 个技能、12 个专业岗位。

整个升级过程在本机完成，不联网、不登录、不安装 Blender 或云端插件，也不会上传素材、预占积分或创建制作任务。

## 1. 升级本机程序

先按[安装指南](INSTALL.md)核验正式 ZIP，解压到新目录，在解压目录运行预检。关闭工作台。预检返回 `upgrade-available`，且已明确决定升级时，才运行第二段命令。此前使用 `--no-shortcut` 的用户可在每条安装器命令末尾继续加这个选项。

```powershell
py -3.12 -I -B -S -X utf8 .\install.py --check
```

```powershell
py -3.12 -I -B -S -X utf8 .\install.py --upgrade
if ($LASTEXITCODE -ne 0) { throw '程序升级未完成，请先检查安装器提示' }
py -3.12 -I -B -S -X utf8 .\install.py --verify
```

自检返回 `verified` 后，可在任意目录发 `$producer-ask commands` 查看用法。要检查本机环境，可以发 `$producer-ask blender` 或 `$producer-doctor blender`。全局技能随工作台升级，旧项目中的技能保留原样。安装器若报告同名技能冲突，请先核对来源和备份，保留定制文件。

升级沿用原程序路径和项目清单。安装器只迁移通过校验的受管旧快捷方式。若桌面另有同名文件，保留原件并先核实归属。首次启动请在左上角核对项目，查看「项目概览」和「团队角色」。旧版外观文件会保留，2.0 主题偏好单独保存。

## 2. 为已有项目启用新版美术流程

1.4.0 的美术运行时在本次桌面升级中保持不变。美术工具仍按 1.4.0 核对既有美术备份。已有原版 1.4.0 模板的项目如需更新桌面导航说明，可直接看第 3 节。

只想让以后新建的游戏使用新版，可在上一步完成后结束。要给旧游戏使用新版，先保留独立备份，停止该游戏的并行编辑和登记命令。在**已登记的游戏主目录**运行。窗口中选中的游戏不会改变命令目标。每次预检都要核实 `root`、`project.name`、`project.key` 和稳定的 `project.id`。

- 已有美术工序的 1.1.0 至 1.3.1 项目，以及单独启用过美术工序的 1.0.0 项目，先按本节升级运行时，再按第 3 节更新技能。
- 仍未启用美术工序的 1.0.0 项目，先按第 4 节启用，再按第 3 节更新制作人技能。只更新技能不会自动启用美术工序。

```powershell
$tool = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Art\EnableArt.py'
py -3.12 -I -B -S -X utf8 $tool --upgrade-runtime --check
```

`--upgrade-runtime` 仅核对并升级已启用美术的原版项目脚本。`ready` 时 `replace` 应列出 `Production/Desk/art.py`、`Production/Desk/service/artflow.py` 和 `Production/Desk/service/installation.py`，`add` 为空。定制、混装或缺件会停止升级。`unchanged` 表示脚本已是新版，可继续第 3 节。省略 `--upgrade-runtime` 只检查普通启用和补件状态，不代表运行时已升级。

仅在用户已选定项目并批准改动后执行。保存返回的 `backup` 编号，按第 5 节撤回。

```powershell
py -3.12 -I -B -S -X utf8 $tool --upgrade-runtime --apply
if ($LASTEXITCODE -ne 0) { throw '脚本升级未完成，请保留现场并核对提示' }
py -3.12 -I -B -S -X utf8 $tool --upgrade-runtime --check
py -3.12 -I -B -S -X utf8 .\Production\Desk\art.py init --help
```

复查应为 `unchanged`，帮助中应有 `illustration` 和 `--with-direction`。升级保留任务、记录、证据和既有工序，选稿节点仅用于启用新版选稿的新流程。旧脚本无法读取含选稿节点的新记录，创建此类流程前先确认版本。

## 3. 更新已有项目的技能菜单

新项目的技能名称和指令用英文，简介和详细说明用中文。已启用美术的项目新增 `$art-direction`，用于讨论视觉方向、比较试稿并由创意总监选稿。到选定游戏的登记根目录运行以下只读检查。

```powershell
$update = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Tools\UpdateSkills.py'
py -3.12 -I -B -S -X utf8 $update --check
```

核对输出中的 `root`、`project` 和 `changes`。`unchanged` 说明已是新版。`ready` 表示可以更新当前项目。若原版技能有定制、缺失或混用，预检会停止，保留原件。其他自定义技能和 `AGENTS.md` 保持原样。只有原装 `Production/Start.md` 会一同更新，定制说明列在 `kept` 中。没有美术工序的项目不会因此安装美术工具。

用户选定该项目并明确要求更新时，先关闭编辑这些文件的工具，运行下面的命令。核对 `applied`，记下 `backup` 编号，再确认复查为 `unchanged`。备份在项目的 `Work/Desk/skill-upgrades/<编号>/`。

```powershell
py -3.12 -I -B -S -X utf8 $update --apply
if ($LASTEXITCODE -ne 0) { throw '更新未完成，请保留现场并核对提示' }
py -3.12 -I -B -S -X utf8 $update --check
```

在该项目重新打开会话。已启用美术的项目搜索 `Art Direction`，选中时应只填 `$art-direction`。`Producer Ask` 标题下应显示中文用途说明，选中时只填 `$producer-ask`。旧的独立 Help 入口应已移出技能列表。仅需撤销这次菜单更新时，在同一目录将下列占位文字替换成之前保存的备份编号。

```powershell
py -3.12 -I -B -S -X utf8 $update --rollback '替换成备份编号'
```

连续更新时按操作的相反顺序回退。先还原后做的菜单更新，再按第 5 节回退运行时或美术工序。技能工具支持 1.3.0、1.3.1、1.4.0 和 2.0.0 生成的原版备份。回滚仅移除本次添加的文件，可能留下空目录。

如果原来定制的项目约定里还有旧的帮助指令，可用 `$producer-ask` 提问。保留自定义文件，由维护者核实后按需更新引用。第 4 节仅适用于需要为旧游戏补齐美术工序的情况。

## 4. 为尚未启用美术的 1.0.0 项目补齐工序

停止该游戏的登记命令和并行编辑，先保留一份独立备份。在**已登记的游戏主目录**打开 PowerShell。核对输出中的 `root`、`project.name`、`project.key` 和稳定的 `project.id`。窗口内选中的游戏不会改变命令的目标。

```powershell
$tool = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Art\EnableArt.py'
py -3.12 -I -B -S -X utf8 $tool --check
```

省略参数也是只读预检。没有批量升级或另行指定目录的参数。未登记的副本、归档项目、身份不符的项目都会被拒绝。项目迁址或索引丢失时，先依据[管理项目技能](../skills/producer-projects/SKILL.md)核对原登记，避免重新初始化。

| 输出 | 含义 |
| --- | --- |
| `state=ready` | 有可执行的改动，请先核对下面三份清单。 |
| `state=unchanged` | 当前操作已完成，重复执行没有写入。 |
| `replace` | 仅替换与 1.0.0 原件 SHA-256 相符的文件。标准旧项目为 `state.py`、`evidence.py`、`installation.py` 和岗位目录 `roles.json`。 |
| `add` | 补入缺少的 `Desk/art.py`、`Desk/service/artflow.py`、`game_model`、`game_techart` 及六个 `art-*` 项目技能。标准旧项目共新增 16 个文件。 |
| `kept` | 已经定制或缺少的旧模板。保留现状，请人工核对需要合并的约定。 |

已有 `AGENTS.md`、`Production/Start.md`、已有的制作人技能和十个原岗位的 TOML 均留在原处。美术工序可直接从 `.agents/skills/art-pipeline/SKILL.md` 进入。全局的 `EnableArt.py` 及 Blender 辅助脚本无需复制进游戏。

### 明确应用并回读

仅在确认当前项目和改动范围后执行。每一款游戏都需单独核对。

```powershell
py -3.12 -I -B -S -X utf8 $tool --apply
if ($LASTEXITCODE -ne 0) { throw '项目升级未完成，请保留现场并核对报错' }
py -3.12 -I -B -S -X utf8 $tool --check
py -3.12 -I -B -S -X utf8 .\Production\Desk\art.py --help
```

保留 `applied` 结果中的 `backup` 编号。第二次预检应为 `unchanged`。任务、记录、证据、身份、索引和外观偏好均不重写。之后按[美术流程](ART.md)和[命令参考](ART-CLI.md)操作。

## 5. 撤回运行时升级或美术工序启用

在同一项目主目录，输入该次升级返回的 32 位小写十六进制编号。回滚运行时也只传 `--rollback` 和编号。请区分备份编号与项目 id。

```powershell
$backup = Read-Host '输入升级时返回的 backup 编号'
py -3.12 -I -B -S -X utf8 $tool --rollback $backup
```

成功返回 `rolled-back`。原件及清单位于 `Work/Desk/art-upgrades/<编号>/`，清单的条目顺序从 0 开始，对应 `0.before`、`1.before` 等旧文件。新增文件没有旧副本。回滚只撤回该次操作，已经存在的相同文件不会被移除。保留备份、锁文件和可能的空目录。之后登记的 `Production/Records/art.json` 仍然存在，1.0.0 项目脚本不显示该工序，再次升级后可回读。

## 遇到拒绝或中断

- 已建立新版选稿流程时，撤销 `--upgrade-runtime` 更新会被拒绝。保留记录和当前运行时。
- 运行时有定制、混装或缺件，岗位目录已改，新增目标与模板内容不一致，或者路径含链接、目录联接或硬链接时，先停下核对。保留原件，在独立副本里人工比较差异。没有强制覆盖选项。
- 回滚前会核对登记身份、备份清单、原件和升级后文件。如已编辑新技能或脚本，先单独保存变更，确认合并方案再处理。不要将其他游戏的备份移入当前项目。
- 普通写入失败会尝试按逆序撤回本次移动。如遇断电、系统强制终止或并发改动，请保留整个备份目录和项目现状，依据清单、独立备份和错误提示核对。缺少 `complete` 标记的备份不能用于自动回滚。
