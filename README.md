# 团队进度 · Game Producer Workbench

**打开应用就能看项目进度。** 首页列出任务完成率、工序完成率、进行中的任务和需要跟进的事项。点数字就能筛选相应任务。遇到卡住的工序时，首页会给最近受阻的一项留出位置。

![环岛邮差的项目概览，左侧是任务进度，右侧是团队动态](docs/images/board.png)

| 状态 | 读法 |
| --- | --- |
| 蓝色 · 进行中 | 任务正在推进。进度条旁显示已完成工序数和总数。 |
| 绿色 · 已完成 | 任务或工序已完成。 |
| 琥珀色 · 待复核 | 工作已提交，等待检查。 |
| 红色 · 工序受阻 | 在办任务中的步骤卡住了。可在「任务列表」的状态筛选里单独查看。 |
| 紫色 · 已暂停 | 整项任务已暂停。 |
| 灰色 · 未开始、已取消或历史回报 | 结合文字和图标查看具体状态。 |

## 安装或升级

2.0 沿用原仓库、安装目录、项目登记和制作人命令。新版桌面入口名为「团队进度」。已有项目无需重新接入。只升级桌面端时，旧游戏的模板、任务和文件保持原样。

- Windows x64 需要 .NET 10 Desktop Runtime 和 Edge WebView2 运行时。安装器与配套命令使用 Python 3.12 x64 标准库。
- 从[正式发布页](https://github.com/liuzihua699/game-producer-workbench/releases)选择 **2.0 或更高版本**的 `GameProducerWorkbench-win-x64.zip`，按[安装指南](docs/INSTALL.md)校验和安装。若正式发布页仍是 1.x，可按[构建说明](https://github.com/liuzihua699/game-producer-workbench/blob/main/docs/DEVELOPMENT.md)从主分支构建。
- [从旧版升级](docs/UPGRADE.md)时，安装器会检查原快捷方式并迁移。安装与查看进度无需 Tripo 账号或游戏引擎。
- 启动后按 `Ctrl+K` 搜索，`Ctrl+B` 收起侧栏，`F5` 刷新，`Esc` 关闭详情。项目数据只读，制作决策和任务登记在对应的项目对话中进行。

## 看团队和任务

**团队角色**可以按岗位或成员查看。一个人同时负责三项工作，就能逐项看到进展、卡点和最近回报。

在「团队角色」右上角点 **团队动态**，可以按时间查看已登记的问题、决定和改动。输入「返工」或角色名就能查找相关事项。选中一条动态，可查看原来的要求、处理结果和关联任务，也能点进任务的工序与成果。

![角色原画岗位同时处理三项工作，包含进行中、待复核和工序受阻](docs/images/team.png)

**节点视图**可以按岗位或任务展开。点节点打开右侧详情，沿工序查看交接和文件，或在任务全图检查跨任务关系。

![从项目展开各岗位和对应任务，节点显示状态及明细](docs/images/flow.png)

**任务列表**可以切换「任务进度」和「任务成果」。原画、模型、动作、音视频和文档都挂在对应的任务下。选择版本可回看该轮产出。

![任务列表按状态标记工序进度，支持搜索、筛选和查看产物](docs/images/tasks.png)

以上截图使用虚构项目。桌面端只呈现已经登记的任务和最近回报。旧回报会标注时间，不能据此推断成员仍在线。

## 有问题就问 Producer Ask

在 Codex 里选 **Producer Ask**，或直接发 `$producer-ask` 加你的问题。技能名称和指令用英文，菜单简介和详细说明用中文。选中技能只填指令名，可以接着用中文提问。

| 想知道什么 | 发给助手 |
| --- | --- |
| 怎么用这套工具 | `$producer-ask commands` |
| 这个项目走到哪了 | `$producer-ask status` |
| 下一步做什么 | `$producer-ask next` |
| 有什么风险 | `$producer-ask risks` |
| 装好了 Blender 吗 | `$producer-ask blender` |
| 怎样提前授权 Tripo | `$producer-ask tripo auth` |

不用记参数。例如发 `$producer-ask 首次接入之前要准备什么？` 就能问安装和用法。查项目进度请在对应的游戏主目录发问。Ask 只读，不写入讨论、不派单。需要把想法留在工作台时，另发 `$producer-discuss`。

**环境检查**可以直接发 `$producer-doctor` 查全部，或在指令后加 `workbench`、`art`、`blender`、`tripo` 中的一项。Ask 遇到检查请求时会按相应范围交给 Doctor。只问授权方法时不会登录，离线检查也不会上传、生成或消费。

[安装与诊断](docs/INSTALL.md#环境检查) · [升级旧项目的技能菜单](docs/UPGRADE.md#更新已有项目的技能菜单) · [Tripo 授权](docs/ART.md#提前连接-tripo)

## 接入第一款游戏

1. 在**游戏主目录**打开新会话。把下面的名称和代号换成自己的。也可以先在空文件夹试用。
2. 让 AI 接入，确认它回报了正确的名称、代号和目录。已有制作资料时说明“重新登记已有项目”，保留原有身份。
3. 打开桌面「团队进度」，点左上角项目名选择游戏。发第二条消息后，核对制作人返回的讨论编号和正文。

```text
$game-producer 请把当前目录接入工作台，游戏名为「环岛邮差」，代号 POST。只建立管理资料，保留已有文件，先不开发。
```

```text
$producer-discuss 如果玩家错过末班船，还能不能送完最后一封信？请记录讨论，给我两个方案，先不开发。
```

接入会在该游戏下建立 `Production` 管理资料、`.agents/skills` 和 `.codex/agents`，已有 `AGENTS.md` 保留。支持多款游戏和不同引擎。每款游戏独立保管任务、记录和岗位记忆。**切换窗口里的项目只改变你看到的内容。** 写入前要核对会话所在的主目录与登记身份。

如果客户端还没发现技能，重新打开项目会话，或让 AI 直接读取 `%USERPROFILE%\.agents\skills\game-producer\SKILL.md`。在已接入的游戏中也可直接读 `.agents/skills/producer-workbench/SKILL.md`。能否自动加载技能、显示命令菜单或并行派人，取决于所用客户端。

## 平时怎么用

| 你想做什么 | 可以直接发给制作人的话 |
| --- | --- |
| 查看现状 | `$producer-ask status` |
| 讨论想法 | `$producer-discuss 雨天看不清路标，先聊解决办法。` |
| 整理提案 | `$producer-proposal 把刚才的讨论整理成待确认方案，写明验收条件。` |
| 试做一小块 | `$producer-prototype 批准试做码头的一个路标，保留前后对照，先别合入。` |
| 组织实施 | `$producer-develop 批准只在码头应用已选路标，验收晴天和雨天的可读性。` |
| 换会话 | `$producer-handoff 整理进度、证据和未决事项，准备交接。` |

新会话从同一游戏主目录发 `$game-producer 请接任制作人，先只读交接。`。用 `$producer-projects` 查看登记、改显示名、归档、恢复或在移动工程后重新关联。上面的示例不会自行执行。讨论和提案不启动开发，试做、正式实施和对外发布各自需要明确的授权。

## 怎样跟进一件美术资产

在游戏主目录里发一句话，先看方案。

```text
$art-pipeline 码头路标在雨天很难辨认。先说怎么分工、需要哪些参考、怎么验收。只做离线规划。
```

获准制作后，从任务列表进入对应任务。点「工序」看各步的负责人和产物，点「团队回报」看进展。可在「任务成果」中按类型和版本查看原画、模型等文件。画风选择和复核结论在制作对话中记录。

[六个美术技能与分工](docs/ART.md) · [Blender 离线审图](docs/BLENDER.md) · [工序命令与费用记录](docs/ART-CLI.md)

## 实现与许可

桌面端使用 .NET、WebView2 和 React。界面基于 [Sat Naing 的 Shadcn Admin](https://github.com/satnaing/shadcn-admin)，原始 MIT 许可证和第三方许可随安装包提供。详见[桌面技术说明](https://github.com/liuzihua699/game-producer-workbench/blob/main/docs/Desktop.md)。
