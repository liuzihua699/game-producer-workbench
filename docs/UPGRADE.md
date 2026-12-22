# 从 1.0.0、1.1.0、1.2.0、1.2.1 或 1.3.0 升级到 1.3.1

**先升级工作台，再按需选择一款游戏。** 安装器只处理程序、四个全局技能和所选快捷方式。现有游戏保持原样。1.1.0 起新接入的游戏已经包含美术工序。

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

## 更新已有项目的技能菜单

新项目的技能名称和指令用英文，简介和详细说明用中文。旧项目如果还显示 Help、中文标题或 1.3.0 的英文说明，请先按上节安装新版，再到需要更新的那款游戏的登记根目录运行以下只读检查。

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

在该项目重新打开会话，搜索 `Producer Ask`。标题下应显示中文用途说明，选中时只填 `$producer-ask`。旧的独立 Help 入口应已移出技能列表。仅需撤销这次菜单更新时，在同一目录将下列占位文字替换成之前保存的备份编号。

```powershell
py -3.12 -I -B -S -X utf8 $update --rollback '替换成备份编号'
```

如果项目曾经从 1.0.0 单独启用美术工序，按操作的相反顺序回退。先还原后做的菜单更新，再回退原美术工序。

如果原来定制的项目约定里还有旧的帮助指令，可用 `$producer-ask` 提问。保留自定义文件，由维护者核实后按需更新引用。下文只适用于需要为旧游戏补齐美术工序的情况。

## 2. 在选定游戏中预检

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
| `add` | 补入缺少的 `Desk/art.py`、`Desk/service/artflow.py`、`game_model`、`game_techart` 及五个 `art-*` 项目技能。标准旧项目共新增 14 个文件。 |
| `kept` | 已经定制或缺少的旧模板。保留现状，请人工核对需要合并的约定。 |

已有 `AGENTS.md`、`Production/Start.md`、已有的制作人技能和十个原岗位的 TOML 均留在原处。美术工序可直接从 `.agents/skills/art-pipeline/SKILL.md` 进入。全局的 `EnableArt.py` 及 Blender 辅助脚本无需复制进游戏。

## 3. 明确应用并回读

仅在确认当前项目和改动范围后执行。每一款游戏都需单独核对。

```powershell
py -3.12 -I -B -S -X utf8 $tool --apply
if ($LASTEXITCODE -ne 0) { throw '项目升级未完成，请保留现场并核对报错' }
py -3.12 -I -B -S -X utf8 $tool --check
py -3.12 -I -B -S -X utf8 .\Production\Desk\art.py --help
```

保留 `applied` 结果中的 `backup` 编号。第二次预检应为 `unchanged`。任务、记录、证据、身份、索引和外观偏好均不重写。之后按[美术流程](ART.md)和[命令参考](ART-CLI.md)操作。

## 4. 需要撤回时

在同一项目主目录、使用同一版工具，输入该次升级返回的 32 位小写十六进制编号。请区分备份编号与项目 id。

```powershell
$backup = Read-Host '输入升级时返回的 backup 编号'
py -3.12 -I -B -S -X utf8 $tool --rollback $backup
```

成功返回 `rolled-back`。原件及清单位于 `Work/Desk/art-upgrades/<编号>/`，清单的条目顺序从 0 开始，对应 `0.before`、`1.before` 等旧文件。新增文件没有旧副本。回滚只撤回该次操作，已经存在的相同文件不会被移除。保留备份、锁文件和可能的空目录。之后登记的 `Production/Records/art.json` 仍然存在，1.0.0 项目脚本不显示该工序，再次升级后可回读。

## 遇到拒绝或中断

- 运行时有定制、混装或缺件，岗位目录已改，新增目标与模板内容不一致，或者路径含链接、目录联接或硬链接时，先停下核对。保留原件，在独立副本里人工比较差异。没有强制覆盖选项。
- 回滚前会核对登记身份、备份清单、原件和升级后文件。如已编辑新技能或脚本，先单独保存变更，确认合并方案再处理。不要将其他游戏的备份移入当前项目。
- 普通写入失败会尝试按逆序撤回本次移动。如遇断电、系统强制终止或并发改动，请保留整个备份目录和项目现状，依据清单、独立备份和错误提示核对。缺少 `complete` 标记的备份不能用于自动回滚。
