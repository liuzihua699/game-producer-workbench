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
| [src/Core](../src/Core) | 只读项目登记、任务和工序，核对项目身份，合并文件变更，按需索引产物。 |
| [src/Desktop](../src/Desktop) | WinForms 和 WebView2 宿主、离线资源与预览。 |
| [web/src](../web/src) | React 进度概览、团队、任务、节点图和进度记录。 |

## Windows x64 构建

准备 Python 3.12 x64、.NET 10 SDK、Node.js 24、pnpm 11、PowerShell 和 WebView2 运行时。在仓库根目录运行以下命令。

```powershell
.\Build.ps1
```

- 输出目录默认为 `.artifacts`。`TeamProgress-2.0.0-win-x64` 和同名 ZIP 可用作便携客户端。`-DesktopOnly` 仅构建此部分。
- 默认还会生成以 `-installer` 结尾的目录，包含完整的 `GameProducerWorkbench-win-x64.zip` 和配套 SHA256。安装包使用明确的文件清单，保留原来的 `App\GameProducerWorkbench.exe` 入口，实际运行「团队进度」。项目清单和本机偏好不会装入包内。
- 可用 `-OutputDirectory` 指定其他目录。`-StoreDirectory` 指定 pnpm 存储位置。只有已按锁文件安装前端依赖时才使用 `-SkipInstall`。
- [桌面实现与测试](Desktop.md)介绍离线数据流、依赖许可、预览界限和浏览器交互回归。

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

1. 空窗口提示登记项目。用隔离的项目清单登记两个不同代号、不同目录的虚构游戏。
2. 在甲游戏登记一项任务，确认概览更新。在乙游戏确认看不到甲的任务。
3. 检查岗位的多项并行分工。按任务展开节点，打开工序、回报和产物，确认文件版本与任务归属。
4. 在甲尝试使用过期修订写回，确认原文不被覆盖。归档甲后确认业务写入被拒绝。
5. 在测试游戏的 `Production/Tools/board.py` 执行 `validate`。检查普通岗位交接中没有工具维护内容。

## 调整模板

项目级总技能、五个制作入口和六个美术技能在 `starter/.agents/skills`，十二个专业岗位在 `starter/.codex/agents`，岗位目录在 `starter/Production/Desk/catalog/roles.json`。调整文件名或新增岗位时，同时核对 `service/installation.py` 的初始化清单、`tools/package.py` 的发行清单和自动化测试。版本变更需核对 `VERSION`、打包校验和发行标签。模板默认仅用于新游戏。已有项目通过[单项目升级](UPGRADE.md)单独接入。

请使用虚构的名称、讨论和证据制作演示。检查仓库与安装包的精确清单，留意截图、构建元数据、个人路径和访问凭据。不要把本机项目索引、开发资料或用户偏好加入发行文件。
