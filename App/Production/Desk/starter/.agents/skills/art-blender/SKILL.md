---
name: art-blender
description: Inspect approved GLB copies in local Blender for the current game. Check assembly, mesh, UVs, materials, and rigging, and prepare review renders and handoffs offline.
---

# Art Blender

只问用法、现状或其他问题时，由用户级 `$producer-ask` 用中文只读回答，不执行下列操作。只发入口不授权制作、运行工具、外发或消费。

主会话先按[制作人工作台](../producer-workbench/SKILL.md)核对本项目身份与批准范围，再按[美术制作流程](../art-pipeline/SKILL.md)派单。岗位只读本次简报，向制作人回报。使用可信的本地安装和获准的素材副本，遵守项目的建模与制作限制。仅问流程时不启动程序。没有本机工具时说明缺项，不改用云端。

## 离线审图

本地助手提供 `blender_probe` 和 `blender_prepare` 两个 MCP 工具。前者接收空对象，检查本机版本。后者接收 `projectRoot`（项目主目录的绝对路径）、`inputs`（1 至 8 项，相对于 `Work/Art/Inbox` 的文件名）、`job`（未使用过的单层目录名），可选 `views`、`size`、`normalize`。使用确认过的本机连接。没有配置 MCP 时使用同一脚本的 CLI 即可，勿重复运行同一作业。

PowerShell 示例。先用本机的可信路径赋值给 `$python`、`$blender`。`$here` 来自工作台的身份核对，`$inputs` 只含批准的相对路径，`$job` 取本轮唯一名称。CLI 与 MCP 任选一个。

```powershell
$reply = python -I -B -S -X utf8 Production/Desk/studio.py here
if ($LASTEXITCODE -ne 0) { throw '当前项目身份核验失败' }
$here = ($reply -join [Environment]::NewLine) | ConvertFrom-Json
if ($here.root -ne (Get-Location).Path) { throw '请核对登记的项目主目录' }
$bridge = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Art\BlenderBridge.py'
$arg = @('-I','-B','-S','-X','utf8',$bridge,'--blender',$blender)
& $python @arg probe
if ($LASTEXITCODE -ne 0) { throw '请核对本机 Blender 位置和版本' }
```

已获准出图后再运行下列步骤。只检查工具时止于上面的 `probe`。

```powershell
$run = @('prepare','--project-root',$here.root,'--job',$job,'--size','512')
foreach ($item in $inputs) { $run += @('--input',$item) }
& $python @arg @run
if ($LASTEXITCODE -ne 0) { throw '审图失败，先核实错误与已有文件' }
```

- 仅接受可信的单场景自包含 GLB 2.0，使用内嵌数据与贴图，总量至多 256 MiB。遇到外部引用、压缩网格、表情形态键或不兼容结构时保留原件。需要时由授权人员另导一份简化检查件，另行核对丢失的属性。不要对来源不明的工程启用脚本。
- 结果在 `Work/Art/Blender/<job>`。核对 `scene.blend`、`audit.json`、`front.png`、`three_quarter.png`、`side.png` 和 `back.png`。多件按各自原坐标导入。默认保留尺度。`--normalize` 只用于明确要求统一画幅的预览，会以父级变换居中并缩放。自动审图只看第 1 帧。
- 桥接器负责导入、场景留存、审计和多角度出图。人工或另获批准的本机处理在独立的可编辑副本中进行。禁止通过桥接器传入自定义命令、任意脚本、网址或外部输出路径。审图失败时保留失败原因与来源信息，不覆盖现有作业。

## 合装与检查

1. 按分件表逐件对应父子关系和原点，检查单位、比例、轴向、深度、接缝及运动空间。确认同一机位下远近轮廓与设计一致。相互遮挡时分别看单件和合装。
2. 先核查面数与本项目性能预算，按镜头距离检查空洞、重叠面、法线、轮廓折线、关节布线和细长三角。未经许可不重建几何。需要修复时注明位置、原始数据与变更，保留可回退版本。
3. 检查 UV 岛、重叠意图、接缝、纹素密度和边缘留白。核对底色与非颜色贴图的色彩空间、法线方向、粗糙度、金属度和透明模式。以目标引擎对照为准。
4. 对角色检查骨架根节点、绑定、权重、极限姿态、脚底滑动与穿插。由动效岗另交原速循环和关键帧，静帧不可代替动作验收。检查件缺失的表情或材质需回到完整工程另验。
5. 交付工程、版本化对照、来源和审计摘要。二维项目按获准机位输出透明图层和遮挡说明。实时项目另核对引擎导入、材质、碰撞、动作和性能。只在获准时接入。交给制作人将小图和报告副本存入任务证据目录，按[复核办法](../art-review/SKILL.md)审查。
