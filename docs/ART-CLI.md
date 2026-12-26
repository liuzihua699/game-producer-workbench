# 在任务中登记美术工序

在已登记的项目根目录使用 Python 3.12。下文的 AL-001 代表本项目已有任务，执行时换成实际编号。所有命令只读写本机资料，既不连接 Tripo，也不启动 Blender、上传素材或扣费。工作台窗口保持只读。

## 首次登记

先核对项目和任务。在待派单或进行中任务上可以创建工序。已有工序直接用 show，不要重复 init。

~~~powershell
python -B Production/Desk/studio.py here
python -B Production/Tools/board.py show AL-001
python -B Production/Desk/art.py init AL-001 --preset prop --title 灯具
python -B Production/Desk/art.py show AL-001
~~~

prop 是道具预设，character 是人物预设。两者都按需求与授权、原画与多视图、分件与命名、原画复核、Tripo 初模、Blender 整理与拓扑、UV 与材质、引擎接入与实显、成品验收、成品审稿、用户定稿反馈的顺序推进。人物在需求后增加风格试稿、独立审美复核和选定画风，在材质后增加骨骼与蒙皮、动作验证。Tripo 和动作验证可明确跳过。预设需要相应岗位配置，缺少时请先核对项目岗位目录。

如需定制，改用以下命令。步骤文件是项目内 UTF-8 JSON 数组，工序依数组顺序执行。岗位用项目岗位目录中的完整编号，optional 默认为 false。

~~~powershell
python -B Production/Desk/art.py init AL-002 --stages Proof/本地步骤.json --title 本地验证
~~~

~~~json
[
  {"id":"brief","title":"确认范围","role":"producer"},
  {"id":"draw","title":"分层示例","role":"game_visual"},
  {"id":"check","title":"审图","role":"game_art","optional":false}
]
~~~

自定义 id 用小写英文字母开头，可含小写字母、数字、短横线和下划线。保留 tripo 专用于需要外发授权的 Tripo 环节，feedback 专用于制作人登记用户明确同意的定稿反馈。纯本地定制流程可不含这两项。旧任务不会自动添加工序。

## 新画风和已有基准

三维角色用 `--preset character`，二维立绘或插画用 `--preset illustration`。二维流程依次是 brief、studies、critique、direction、concept、review、final、feedback。需要定画风的道具和定制流程可以在 init 时加 `--with-direction`。它保留开头的 brief（没有时补上），再插入以下三步，不要重复写这些步骤。

假设 AL-003 已开工并完成需求，rev 为 3，以下示例中的批准均需有实际依据。每次操作前核对当前 rev。

~~~powershell
python -B Production/Desk/art.py start AL-003 studies --rev 3 --note "同一画幅比较两种造型与表演"
python -B Production/Desk/art.py done AL-003 studies --rev 4 --note "各案用途与取舍见简报" --evidence Proof/A.png --evidence Proof/B.png
python -B Production/Desk/art.py start AL-003 critique --rev 5 --note "未参与试稿的美术总监盲评"
python -B Production/Desk/art.py done AL-003 critique --rev 6 --note "B 在小尺寸下更易辨认，A 的手势不清楚" --evidence Proof/审美复核.md
python -B Production/Desk/art.py start AL-003 direction --rev 7 --note "并排给用户看，等选择"
python -B Production/Desk/art.py done AL-003 direction --rev 8 --confirmed --note "用户选择 B 作为本轮立绘基准，保留眼神与重心" --evidence Proof/B.png
~~~

- 试稿用至少两张不同的 PNG、JPEG 或 WebP。只有沿用创意总监已选定的基准时，才可改为 `--established --evidence Proof/B.png` 并在说明中给出原决定和适用范围。仍需独立复核并据实引用原选择。
- 试稿人与审美复核人须独立。复核报告须含非空 UTF-8 的 .md 或 .txt。选稿仅接受本轮试稿中的一个文件。未选时保留待办，或退回重画，不登记虚构的确认。
- 本机校验岗位、文件类型和摘要。文件不同并不能证明画面有实质区别，仍要有人看图判断。选定后才可在该流程继续正式制作或另行登记外发授权。退回试稿使后续成果和旧授权失效，账目保留。外部客户端的请求不受本机记录器控制。

## 推进、阻塞和退回

工序不改变任务的正式状态。待派单只能 init 或 show。请先按项目流程正式开工，取得写入范围和必要资源。进行中任务可以正常登记。正式任务阻塞或待复核时仅可查询、登记阻塞、核对费用、撤回授权或退回工序。任务完成或取消后只可查询和核实已有未结费用。用户定稿、正式任务完成及对外发布分别确认。

每次改动都用上一次输出中的 rev。新建后从 1 开始。下面假定任务已正式开工，并且已有可核实的真实证据文件。

~~~powershell
python -B Production/Desk/art.py start AL-001 brief --rev 1 --note "开始核对范围"
python -B Production/Desk/art.py done AL-001 brief --rev 2 --note "确认尺寸与使用场景" --evidence Proof/需求.md
python -B Production/Desk/art.py assign AL-001 concept --rev 3 --role game_model --note "改派多视图校对"
python -B Production/Desk/art.py block AL-001 concept --rev 4 --note "缺背面参考"
python -B Production/Desk/art.py resume AL-001 concept --rev 5 --note "参考已补齐，继续校对"
python -B Production/Desk/art.py done AL-001 concept --rev 6 --note "已检查三个方向" --evidence Proof/正面.png --evidence Proof/背面.png
python -B Production/Desk/art.py rework AL-001 concept --rev 7 --reviewer game_art --note "轮廓需调整"
~~~

- assign 适用于待办或已阻塞的工序。block 可以直接登记当前待办的障碍，resume 恢复为进行中。
- done 仅适用于进行中工序。先完成或明确跳过上游，再推进下一环。每个 done 须有 1 至 100 份非空证据，重复使用 --evidence 添加多份。
- rework 指定退回的目标环节。复核岗位须与该环节主责不同。目标和后续已执行环节回到待办，旧成果仍保留在 history，旧预览失效。退回涉及 Tripo 或其上游时，原外发授权自动撤回，已有费用仍保留。先核实挂起费用再退回。
- 用户没有明确同意定稿时，feedback 留待办或阻塞。仅在取得明确意见后，用 done AL-001 feedback 配合 --confirmed、当前 --rev、意见说明和 --evidence 登记。此项由制作人记录，程序无法核实说话人身份。

## Tripo 外发和积分

新流程默认未授权，积分上限为 0。没有外发授权时，按事实登记阻塞或明确跳过。复用已有合法资产也可明确跳过并注明来源。以下各例中的版本号取决于实际历史。

~~~powershell
python -B Production/Desk/art.py block AL-001 tripo --rev 9 --note "外发范围未确认"
python -B Production/Desk/art.py skip AL-001 tripo --rev 10 --note "本轮仅做本地验证，未调用 Tripo"
~~~

仅在已获得真实授权时，以 authorize 记录允许的素材、服务、用途、次数和本任务累计积分上限。先登记 reserve，再由获授权人员在外部核对结果。引用号只用自拟的本地编号，整个项目不分大小写、一次一号，不要填写密钥、令牌、付费凭据或带签名的链接。命令行、终端历史及证据文件均不适合保存秘密。

~~~powershell
python -B Production/Desk/art.py authorize AL-001 --rev 9 --budget 20 --note "已获准仅外发本轮道具参考图至 Tripo，限测试一次"
python -B Production/Desk/art.py start AL-001 tripo --rev 10 --note "核对授权材料"
python -B Production/Desk/art.py reserve AL-001 --rev 11 --ref prop-01 --amount 12 --note "登记本次预估"
python -B Production/Desk/art.py settle AL-001 --rev 12 --ref prop-01 --result spent --amount 10 --note "已核实实付"
python -B Production/Desk/art.py done AL-001 tripo --rev 13 --note "核对服务交付和导出文件" --evidence Proof/交付说明.md --evidence Proof/道具.glb
~~~

| 操作或字段 | 使用方式 |
| --- | --- |
| authorize | 仅记录已取得的明确授权。免费交付同样要有授权，使用 --budget 0、--amount 0 的预占和 spent 结算。上限是累计值，不是增量。 |
| reserve | 已花费加上预占不得超预算。一次只允许一个挂起引用号，零积分也占用。 |
| settle --result unknown | 结果未知时阻塞并保留预占，禁止重试。人工核实后仍用原引用号结算，再根据实际情况 resume 或 skip。 |
| settle --result released | 确认未扣费且没有交付后释放预占，不能当作成功。 |
| settle --result spent | 记录实付，用 --amount 指定金额，省略则按预占全额。实付超预估按事实记录。超预算时 overBudget 为 true，禁止再预占，须取得新授权才可提高上限。扣费和交付分开登记。 |
| revoke | 用当前 --rev 和 --note 撤回后续外发授权。已有挂起费用仍要结算。 |

## 证据、刷新和恢复

证据须在项目内的 Proof/、QA/Trials/、QA/Reports/ 或 Production/Reports/。路径禁止越界、隐藏路径、链接、硬链接或目录联接。支持常用文本、PNG、JPEG、WebP 的受保护预览。blend、fbx、glb、gltf、obj、usdz、usd、stl 仅校验 SHA-256，窗口不打开模型。使用版本化文件名保留原件。

show 和工作台会回读当前工序。证据状态为 ok、changed 或 missing。修改或移除原件会阻止继续推进，恢复与原摘要一致的文件后重新 show，或由独立岗位 rework 并另交新版。历史证据只保留原路径与摘要。旧结果不能通过历史编号再打开。

记录保存在 Production/Records/art.json，绑定项目身份与任务创建时间，写入沿用项目索引锁、业务写锁和原子替换。不要手改修订号、删除记录、跨项目复制侧车或把凭据写进说明。遇到版本冲突先 show，核对他人最新记录。遇到磁盘或回读错误先核实实际落盘情况，涉及外部费用时禁止重复提交。文件破损时保留故障副本，再从同项目一致备份恢复。
