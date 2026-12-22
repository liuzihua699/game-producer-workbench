# 游戏制作人工作台 · Game Producer Workbench

**和 AI 聊游戏，打开看板看结果。** 在对话里讨论玩法、批准试做、跟进分工。Windows 工作台用带连线的节点显示版本走向，点开就能看某一步的讨论、回报和交付物。

[下载 Windows 版](https://github.com/liuzihua699/game-producer-workbench/releases/latest) · [安装与故障排查](docs/INSTALL.md) · [制作人技能](skills/game-producer/SKILL.md) · [从源码构建](https://github.com/liuzihua699/game-producer-workbench/blob/main/docs/DEVELOPMENT.md)

## 把这句话交给你的 AI

复制到能在本机执行命令的 Codex 或其他 AI 助手。只想安装时，可以在游戏目录之外执行。

```text
请阅读 https://github.com/liuzihua699/game-producer-workbench 的 README 和 docs/INSTALL.md，帮当前 Windows 用户安装游戏制作人工作台、配套 Skill 和桌面快捷方式。从官方仓库最新正式 Release 下载 Windows ZIP 与配套 SHA256，先核验，再预检、安装、自检。缺依赖、发现已有同名文件或需要升级时先说明情况，不覆盖。暂不接入游戏。完成后告诉我验证结果和第一条使用指令。
```

需要 Windows x64、Python 3.12 x64 和 .NET 10 Desktop Runtime x64。安装包包含程序和技能，安装器使用 Python 标准库。无需游戏引擎、Git、编译器或额外的后台服务。

![看板上方按时间排列五轮开发，下方连到任务、讨论、成果和团队。左侧可在四款游戏间切换。](docs/images/board.png)

*三张图均为 Windows 客户端实拍，使用虚构项目。新安装会从空看板开始。*

## 接入第一款游戏

1. 在**游戏主目录**打开新会话。把下面的名称和代号换成自己的。也可以先在空文件夹试用。
2. 让 AI 接入，确认它回报了正确的名称、代号和目录。已有制作资料时说明“重新登记已有项目”，保留原有身份。
3. 打开桌面「游戏制作人工作台」，按 `F5`，从左侧选择项目。发第二条消息后到「讨论」核对编号和正文。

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
| 查看现状 | `$producer-help 现在卡在哪里？只读。` |
| 讨论想法 | `$producer-discuss 雨天看不清路标，先聊解决办法。` |
| 整理提案 | `$producer-proposal 把刚才的讨论整理成待确认方案，写明验收条件。` |
| 试做一小块 | `$producer-prototype 批准试做码头的一个路标，保留前后对照，先别合入。` |
| 组织实施 | `$producer-develop 批准只在码头应用已选路标，验收晴天和雨天的可读性。` |
| 换会话 | `$producer-handoff 整理进度、证据和未决事项，准备交接。` |

新会话从同一游戏主目录发 `$game-producer 请接任制作人，先只读交接。`。用 `$producer-projects` 查看登记、改显示名、归档、恢复或在移动工程后重新关联。上面的示例不会自行执行。讨论和提案不启动开发，试做、正式实施和对外发布各自需要明确的授权。

## 进度从哪里来

- **对话负责登记。** 制作人通过本机命令记录任务、决定、回报和证据，写完回读编号。窗口关闭时也能登记。
- **工作台只读项目资料。** 窗口定期核对本地文件，更新已经登记的进展。它不会监听全部聊天或推测某个岗位正在工作。`Ctrl+K` 搜索，`F1` 查用法，`Esc` 返回。
- **项目记忆用于交接。** 已确认的公共约定和岗位经验分别保留，工具维护另行归档。工作台本身无需联网运行。使用外部 AI 时，按该客户端的权限和数据处理方式选择交给它的材料。

<details>
<summary>查看一项任务的完整流程与分工</summary>

实线表示经过的步骤，虚线连到相关资料。选中「责任分工」后，右侧只展示这项分工。

![送信路标任务的四个步骤，旁边有责任分工、岗位回报、送审证据和关联记录。](docs/images/flow.png)

</details>

<details>
<summary>查看项目记忆、理由和修订历史</summary>

![项目记忆保留错过末班船仍能完成投递的设计、原因和后续验收要求。](docs/images/memory.png)

</details>
