# 从源码构建

想把工作台装到自己的电脑上，请按[安装指南](INSTALL.md)使用正式发布的 ZIP。以下步骤供检查代码、复现构建或修改模板的开发者使用。

## 目录与数据流

| 目录 | 职责 |
| --- | --- |
| [skills](../skills) | 四个用户级技能。Producer Ask 只读答疑，Game Producer 接手制作，Producer Projects 管理登记，Producer Doctor 做离线检查。 |
| [App/Production/Desk/starter](../App/Production/Desk/starter) | 生成新游戏的空白模板，含本地工作流、岗位说明和角色目录。项目名称、代号和稳定身份在接入时生成。 |
| [App/Production/Desk](../App/Production/Desk) | `studio.py` 管理本机索引。项目中的 `server.py` 是本地命令行入口，提供登记、回报、状态和交接。 |
| [App/Production/Art](../App/Production/Art) | Blender 后台审图和 MCP stdio 服务、逐项目升级。安装不启动这些命令。 |
| [App/Production/Tools](../App/Production/Tools) | `board.py` 控制正式任务状态、范围冲突、复核和证据校验。 |
| [src/Windows](../src/Windows) | WPF 窗口与内嵌的只读 Python 通道。 |
| [tools/package.py](../tools/package.py) 与 [install.py](../install.py) | 发行文件清单、完整性核对、受管安装与升级。 |

工作台从安装目录加载读取器，经过本机标准输入输出交换请求和结果。项目中的资料按数据读取。窗口约每 1.5 秒核对修订，当前游戏由稳定身份定位。外观偏好只存本机。

业务写入在登记的游戏主目录执行。命令持锁复核索引、项目身份与归档状态。任务在 `Production/Tasks`，记录与回报在 `Production/Records/desk.json`。记录修改只提交编号、当前修订和差异。写入冲突时重新获取状态，由制作人判断如何合并。窗口的阅读位置不参与业务写入。

## Windows x64 构建

准备 Python 3.12 x64 和带 WPF 构建组件的 .NET 10 x64 SDK。运行以下 PowerShell 命令时，当前目录应为本仓库根。无 `py` 启动器时可切换到已核实的同版 `python.exe`。若本机策略不允许执行脚本，请遵循本机的软件审核要求。

```powershell
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ('gpw-build-' + [Guid]::NewGuid().ToString('N'))
$build = Join-Path $work 'publish'
$dist = Join-Path $work 'dist'
& .\src\Windows\Build.ps1 -OutputDir $build
$exe = Join-Path $build 'GameProducerWorkbench.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw '缺少构建输出' }
py -3.12 -I -B -S -X utf8 tools/package.py --exe $exe --output $dist
if ($LASTEXITCODE -ne 0) { throw '打包失败' }
Get-ChildItem -LiteralPath $dist
```

构建使用本地 SDK，输出依赖框架的 Windows x64 单文件。运行时还需要发行包中的 `App/Production`。不要将裸 EXE 放进别人的游戏目录，也不要从已使用过的游戏收集文件制作安装包。

打包器显式列出允许分发的文件，将文件顺序、时间和存储方式固定。两个附件分别是 ZIP 和独立的 SHA256 文件。包内的 `SHA256SUMS.txt` 列出除自身外每一个文件。用同一份 EXE 和同样的源文件，在另一个新目录重打包可比较两份 ZIP 的 SHA256。不同 SDK 的构建结果可能不同。

## 验证

```powershell
py -3.12 -I -B -S -X utf8 -m unittest discover -s tests -v
if ($LASTEXITCODE -ne 0) { throw '回归测试未通过' }
```

- `tests/test_core.py` 在临时游戏中覆盖初始化、归档与迁移、身份检查、修订、维护隔离、任务和证据。
- `tests/test_artflow.py` 验证工序、退回、证据、授权与费用。`tests/test_upgrade_art.py` 验证旧项目升级与恢复。`tests/test_blender.py` 可按[离线审图](BLENDER.md)开启实际后台测试。
- `tests/test_doctor.py` 在隔离目录中检查项目定位、可选美术依赖与受损配置。诊断不得向外发起请求、执行配置中的程序或输出个人配置。
- `tests/test_install.py` 在临时目录中检查重复安装、路径与冲突、升级和失败回滚。
- `tests/test_package.py` 核对固定清单、校验值、可重复打包和异常路径。

自动化脚本通过后，再用[隔离试装](INSTALL.md#可选的隔离试装)检验实际安装包。新游戏应能按 [项目技能](../App/Production/Desk/starter/.agents/skills/producer-workbench/SKILL.md) 完成以下检查。

1. 空窗口按 `F1` 可以找到接入指引。在「制作人指令」分别复制 `$producer-ask` 和 `$producer-doctor`，确认仅复制指令名。登记两个不同代号、不同目录的虚构游戏。
2. 在甲游戏写一条讨论并回读，窗口应自动显示。切到乙游戏看不到甲的讨论。允许两款游戏都有自己的 `DIS-001`。
3. 在甲尝试使用过期修订写回，确认原文不被覆盖。归档甲后确认业务写入被拒绝。
4. 从任务流程依次打开创建、开始、回报、证据和分工，右侧内容要对应所选节点。这里只能检查已实际生成的步骤。
5. 在测试游戏的 `Production/Tools/board.py` 执行 `validate`。另查普通岗位交接中没有工具维护内容。

## 调整模板

项目级总技能、五个制作入口和六个美术技能在 `starter/.agents/skills`，十二个专业岗位在 `starter/.codex/agents`，岗位目录在 `starter/Production/Desk/catalog/roles.json`。调整文件名或新增岗位时，同时核对 `service/installation.py` 的初始化清单、`tools/package.py` 的发行清单和自动化测试。版本变更需核对 `VERSION`、打包校验和发行标签。模板默认仅用于新游戏。已有项目通过[单项目升级](UPGRADE.md)单独接入。

请使用虚构的名称、讨论和证据制作演示。检查仓库与安装包的精确清单，留意截图、构建元数据、个人路径和访问凭据。不要把本机项目索引、开发资料或用户偏好加入发行文件。
