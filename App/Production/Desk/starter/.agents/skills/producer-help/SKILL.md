---
name: producer-help
description: 查询当前游戏进度、下一步和制作人指令用法。问本机缺什么工具、Blender 或 Tripo 是否配置时，转到只读环境检查。
---

# 制作人 · 帮助

## 对话用法

| 在对话中发送 | 处理方式 |
| --- | --- |
| `$producer-help` | 只读查看当前项目进度和下一步 |
| `$producer-help doctor` | 同 `$producer-doctor`，离线检查整个环境 |
| `$producer-help doctor blender` | 同 `$producer-doctor blender`，只查 Blender |
| `$producer-help tripo auth` | 只说明如何提前授权，不检查、不登录 |

`doctor` 后可指定一个范围，支持 `all`、`workbench`、`art`、`blender`、`tripo`。用户也可以直接用中文提问。

- 命令后带有 `help` 或 `--help`（如 `$producer-help help`、`$producer-help doctor --help`）、引用示例或只问用法时，只列相关的可复制对话命令，不执行。
- 参数无法识别、互相冲突或多余时，只列可用命令，不查项目，也不检查环境。

## 环境检查与授权说明

问本机环境、依赖、安装缺项或 Tripo 授权时，按用户级 `$producer-doctor` 的对应范围或授权说明处理。只问授权方法时只讲步骤，不运行命令。若技能列表未刷新，读取 `%USERPROFILE%\.agents\skills\producer-doctor\SKILL.md`。无需接入游戏，不查项目任务。找不到诊断入口时说明缺失并停止。不要安装软件、修改文件、连接账号、上传、生成或消费。

## 当前项目

读取当前项目根的 `.agents/skills/producer-workbench/SKILL.md`，先按[制作人工作台](../producer-workbench/SKILL.md)运行已安装入口的 `here`，核对当前登记根目录、稳定 id、代号、显示名和本次目标。无法核实时只解释用法，不读写其他项目。

按主技能的“帮助”流程只读查看本项目制作人简报、任务与已有记录。无需补充内容。用用户的语言概括现状，给一句当下可复制的下一步建议，附六个入口及用法。方向未定时先建议讨论，不代写执行授权。标明无法核实的内容。不登记、不派单、不改文件。
