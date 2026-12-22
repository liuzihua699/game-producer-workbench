# Blender 离线审图

制作人工作台的 Blender 工具可把已获授权的模型放进一个可编辑的工程，检查导入情况并生成透明背景的多视角预览。输入可以来自已下载的 Tripo 结果、外包交付或自有资产。获取资产、授权、费用和上传均在此工具之外处理。

## 首次使用

准备 Windows x64、Python 3.12、已登记且未归档的游戏项目，以及项目目录外已核实来源的 Blender。后台流程已在 Blender 5.2.6 LTS 实测。工作台只安装 Python 脚本，使用 Blender 自带的 glTF 导入器和 Cycles，不需要 pip、插件、账号或服务端口。新项目无需复制审图脚本。

先在 PowerShell 中将示例里的 Python、Blender 和游戏路径换成本机实际的绝对路径。示例使用受管安装位置。若在源码树检查，把 $art 指向源码的 App\Production\Art\BlenderBridge.py 即可。

~~~powershell
$python = 'C:\Tools\Python312\python.exe'
$blender = 'C:\Tools\Blender\blender.exe'
$art = Join-Path $env:LOCALAPPDATA 'GameProducerWorkbench\App\Production\Art\BlenderBridge.py'
$game = 'D:\Games\示例 游戏'
$bridge = @('-I', '-B', '-S', '-X', 'utf8', $art, '--blender', $blender)
& $python @bridge probe
~~~

probe 只检查本机可执行文件与版本。首次使用时再跑一次实际导入，确认随附组件可用。

把需要审图的 GLB 副本放到项目的 **Work/Art/Inbox**。下例使用其中的 **角色/衣装 01.glb**。输入名相对此目录，分隔符使用正斜线。每轮选一个新的 job 名称。

~~~powershell
& $python @bridge prepare --project-root $game --input '角色/衣装 01.glb' --job '衣装 初审'
if ($LASTEXITCODE -ne 0) { throw '审图未完成，请检查命令返回的错误' }
~~~

处理成功会给出项目代号、输出位置、文件列表、模型统计和提醒。打开 **Work/Art/Blender/衣装 初审** 检查结果。

| 文件 | 查看内容 |
| --- | --- |
| scene.blend | 保留导入层级、可用的骨架与动作、打包贴图、审图灯光和正交相机。保存后自动禁用脚本重开，复核网格、骨架、动作和图像数量。 |
| audit.json | 原文件名与 SHA256、源法线和 UV 覆盖、网格和材质、骨架和关键帧、导入前后尺度信息、可见像素数、警告及结果文件 SHA256。包围盒取导入后的固定第 1 帧，分别记录父级变换前后。 |
| front.png、three_quarter.png、side.png、back.png | 默认输出四张 512 × 512 的 RGBA 预览。正面相机在 Blender 的负 Y 方向，侧面在正 X 方向。实际朝向由原资产决定。 |

以下命令把两件资产按原坐标放入同一个场景，仅查看两个方向。--normalize 为整体新增父级变换，将第 1 帧的包围盒中心移到原点，最长边设为 2 个 Blender 单位。原始顶点、对象间的相对位置与骨架数据保留。按真实游戏比例检查时省略此选项。

~~~powershell
& $python @bridge prepare --project-root $game --input '角色/衣装 01.glb' --input '角色/背包.glb' --job '合装 01' --views front three_quarter --size 1024 --normalize
~~~

## MCP 标准输入输出

用与 CLI 相同的 Python 绝对路径作为 command。args 使用上文的 $bridge 数组并在末尾增加一项 **stdio**。每个参数独立传递，路径含空格也不要额外嵌套引号。以下命令只显示配置值，便于核对，不会登记或启动服务。

~~~powershell
@{command=$python; args=($bridge + 'stdio')} | ConvertTo-Json -Depth 4
~~~

客户端通过标准输入输出发送逐行 UTF-8 JSON-RPC 消息，先初始化，再列出工具。每条消息最大 64 KiB，每个进程串行处理。含多视角的任务应给客户端预留足够等待时间。桥接器只提供两个工具。

- **blender_probe** 接受空对象，返回本地版本、目录约定和支持的视角、尺寸。
- **blender_prepare** 接受下面的参数。projectRoot、inputs、job 必填。其余字段分别默认为四个视角、512、false。可选尺寸为 256、512、1024。

~~~json
{
  "projectRoot": "D:\\Games\\示例 游戏",
  "inputs": ["角色/衣装 01.glb"],
  "job": "衣装 复审",
  "views": ["front", "three_quarter", "side", "back"],
  "size": 512,
  "normalize": false
}
~~~

工具从安装目录加载登记读取器，根据显式的项目主目录查本机索引，核验身份与归档状态，发布前再次核对。不读取游戏目录里的 Python 模块，不修改索引、任务和原件。MCP 不能指定其他可执行文件、任意脚本、命令行、网址、输出路径或现有 .blend。

## 输入边界与故障恢复

- 每次 1 至 8 个自包含 GLB 2.0 文件，合计最多 256 MiB。单文件须为一个场景、一个嵌入式 BIN 缓冲区和三角网格。PNG 或 JPEG 贴图须放在缓冲视图内。拒绝所有 URI，包括 data URI。
- 允许静态模型、骨架蒙皮和内嵌的平移、旋转、缩放关键帧。仅预览 Blender 第 1 帧。动作是否正确、蒙皮变形和完整动画范围仍需人工查看。
- 合计上限为 200 万顶点、400 万三角形、2048 节点、2048 关节、20 万通道关键帧、512 材质、256 张图和 9600 万贴图像素。单张图每边不超过 8192。后台导入、审计、渲染与保存合计最长 600 秒。
- 使用受限的材质扩展、纹理变换与网格量化白名单。遇到压缩网格、稀疏缓冲、形态键、外部贴图或不支持的扩展，保留完整原件，在获准的离线制作环境另导单场景、未压缩、内嵌贴图的审图副本。需要完整表情或特殊效果时，直接用原制作工具对副本复核，不以简化结果替代资产。
- 请使用正常本机文件夹，禁用网络盘、联接、符号链接、硬链接、上级路径和设备名。job 为单层目录名，最长 64 字，以字母、数字、中文或下划线开头。相同名称不覆盖。重试已有结果时使用新名称。
- 可用一份空的 GLB 验证拒绝路径。工具应报错，且没有这个 job 的正式输出。把有效的副本换到新输入文件名后，原先未成功的 job 名可再用。若后台崩溃或进程被强制中断，先核对已有结果与磁盘空间，不把临时目录当作交付文件。
- Blender 使用独立临时偏好、出厂设置、离线模式和禁自动执行，运行固定脚本。此流程未提供操作系统安全沙箱。仅接受来源可信、授权明确的本地文件。资产名称和元数据按数据处理。

## 继续制作

在新目录复制 scene.blend，或在打开后立即另存新版本。获准后可在副本中逐件校正接缝、布线、法线、UV、材质、蒙皮、动作、真实尺度和装配关系。若需离线脚本迭代，单独审查来源、授权、读写范围和结果，在副本上执行。桥接器只负责固定审图流程。

CPU 渲染使用中性布光和透明背景，方便比较轮廓、贴图和装配。进入游戏前还需在目标引擎核对着色、动画、性能和实际构图。固定视图、审计通过和成功重开均不能代替技术美术复核或用户定稿。

## 开发回归

在源码根目录运行以下命令。设置 PRODUCER_TEST_BLENDER 时会追加实际后台用例，测试使用独立的虚构项目、项目索引和极小三角面夹具。夹具只用于验证读写。

~~~powershell
$env:PRODUCER_TEST_BLENDER = $blender
& $python -I -B -S -X utf8 -m unittest discover -s tests -p 'test_blender*.py' -v
~~~
