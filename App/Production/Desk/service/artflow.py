"""项目内的美术工序。只记录人工操作，读取时按顺序重放，绝不请求外部服务。"""

import hashlib
import re
from pathlib import PurePosixPath

from . import evidence, registry
from .common import (atomic, check_text, check_timestamp, encode, local, read_json,
                     require, timestamp, writer)
from .projects import writing

FILE = "Production/Records/art.json"
PREVIEW = 1_000_000_000
MODELS = {".blend", ".fbx", ".glb", ".gltf", ".obj", ".usdz", ".usd", ".stl"}
CLOSED = {"done", "skipped"}
IMAGES = {ext for ext, mime in evidence.TYPES.items() if mime.startswith("image/")}
DIRECTION = ("studies", "critique", "direction")
_SECRET = re.compile(r"(?i)\b(?:tsk[_-]|sk-|gh[pousr]_|bearer\s+)\S+|"
                     r"(?:api[ _-]?key|access[ _-]?token|token|password|secret)\b['\" \t]*[:：=]"
                     r"|(?:密钥|口令|密码|令牌)\s*[:：=]|https?://\S*\?\S+")


def _text(value, label):
    check_text(value, label, True)
    require(evidence.public(value) == value and not _SECRET.search(value),
            f"{label} 含凭据、私有路径或带参数的链接，请删除敏感内容")
    return value


def role_prefix(project):
    return getattr(project, "role_prefix", "game_").rstrip("_") + "_"


def preset(name, project, roles):
    require(name in ("prop", "character", "illustration"), "未知美术预设")
    prefix = role_prefix(project)
    engine = "engine" if prefix + "engine" in roles else "ue"
    steps = [("brief", "需求与授权", "producer")]
    if name != "prop":
        steps += [
            ("studies", "风格试稿", "visual"),
            ("critique", "独立审美复核", "art"),
            ("direction", "选定画风", "producer"),
        ]
    steps += [
        ("concept", "原画与多视图", "visual"),
        ("split", "分件与命名", "visual"),
        ("review", "原画复核", "art"),
        ("tripo", "Tripo 初模", "model"),
        ("blender", "Blender 整理与拓扑", "techart"),
        ("material", "UV 与材质", "techart"),
    ]
    if name == "character":
        steps += [("rig", "骨骼与蒙皮", "techart"), ("animation", "动作验证", "fx")]
    steps += [
        ("engine", "引擎接入与实显", engine),
        ("qa", "成品验收", "qa"),
        ("final", "成品审稿", "art"),
        ("feedback", "用户定稿反馈", "producer"),
    ]
    if name == "illustration":
        steps = [step for step in steps if step[0] in {"brief", *DIRECTION, "concept", "review", "final", "feedback"}]
        steps[4] = ("concept", "正式原画", "visual")
        steps[5] = ("review", "画面与用途验收", "art")
    return [dict(id=key, title=title, role=role if role == "producer" else prefix + role,
                 optional=key in ("tripo", "animation")) for key, title, role in steps]


def _stage(row, project, roles):
    require(isinstance(row, dict) and row.keys() - {"optional"} == {"id", "title", "role"},
            "每道工序需要 id、title、role，可附 optional")
    key = _text(row["id"], "工序编号")
    require(re.fullmatch(r"[a-z][a-z0-9_-]{0,47}", key), "工序编号请用小写字母开头的英文、数字、- 或 _")
    _text(row["title"], "工序标题")
    role = _text(row["role"], "工序岗位")
    require(project.role.fullmatch(role) and (roles is None or role in roles),
            f"岗位目录缺少 {role}，请核对岗位或使用自定义工序")
    optional = row.get("optional", False)
    require(type(optional) is bool, "optional 必须是布尔值")
    if key == "feedback":
        require(role == "producer" and not optional, "用户定稿反馈须由制作人据实登记，不能跳过")
    return dict(row, optional=optional, status="queued", at="", note="", evidence=[], history=[])


def _new(spec, project, roles=None):
    require(isinstance(spec, dict) and set(spec) - {"directionGate"} ==
            {"taskCreatedAt", "at", "title", "stages", "events", "rev"},
            "美术工序字段不完整")
    check_timestamp(spec["at"])
    rows = spec["stages"]
    require(isinstance(rows, list) and rows, "工序必须是非空数组")
    stages = [_stage(row, project, roles) for row in rows]
    require(len({s["id"] for s in stages}) == len(stages), "工序编号重复")
    # 旧版自定义工序也可能有同名节点。只对明确启用的新流程应用选稿约束。
    if "directionGate" in spec:
        require(spec["directionGate"] is True and tuple(s["id"] for s in stages[:4]) == ("brief", *DIRECTION)
                and not any(s["optional"] for s in stages[:4]) and stages[3]["role"] == "producer"
                and stages[1]["role"] != stages[2]["role"], "画风工序或分工无效")
    require(isinstance(spec["events"], list) and type(spec["rev"]) is int
            and spec["rev"] == 1 + len(spec["events"]) <= 10_000_000, "美术工序历史或修订号无效")
    return dict(title=_text(spec["title"], "美术流程标题"), rev=1, at=spec["at"], stages=stages,
                **({"directionGate": True} if "directionGate" in spec else {}),
                budget=0, spent=0, reserved=0, pending=False, overBudget=False,
                authorization="", charges=[], authorizations=[])


def _suffix(rel):
    _text(rel, "证据路径")
    ext = PurePosixPath(rel).suffix.lower()
    require(rel.startswith(evidence.FOLDERS) and ext in MODELS | evidence.TYPES.keys()
            and not any(p.startswith(".") for p in rel.split("/")), "不支持该证据路径")
    return ext


def proof_path(root, rel, checked=None):
    _suffix(rel)
    return local(root, rel, checked)


def _digest(root, rel):
    file = proof_path(root, rel)
    require(file.is_file() and file.stat().st_size, "工序证据必须是已存在的非空文件")
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def _proofs(rows, rev):
    require(isinstance(rows, list) and 1 <= len(rows) <= 100, "每次完成工序需要 1 至 100 份证据")
    result, seen = [], set()
    for i, row in enumerate(rows):
        require(isinstance(row, dict) and row.keys() == {"path", "sha256"}, "工序证据字段无效")
        suffix = _suffix(row["path"])
        key = row["path"].casefold()
        require(key not in seen and isinstance(row["sha256"], str)
                and re.fullmatch("[0-9a-f]{64}", row["sha256"]), "工序证据重复或摘要无效")
        seen.add(key)
        # 只有当前成果有预览编号。修订递增，返工后的新文件不会复用旧编号。
        result.append(dict(row, previewIndex=PREVIEW + rev * 100 + i if suffix in evidence.TYPES else -1))
    return result


def proofs(flow):
    return [item for stage in flow["stages"] for item in stage["evidence"]]


def inspect(root, flow, stamps, cache):
    rows = proofs(flow)
    manifest = dict(evidence=[item["path"] for item in rows], sha256=[item["sha256"] for item in rows])
    evidence.inspect(root, manifest, stamps, cache, locator=proof_path)
    for item, status in zip(rows, manifest["evidenceStatus"], strict=True):
        item["status"] = status


def preview(root, task, index):
    flow = task.get("artFlow")
    require(flow and index >= PREVIEW, "无对应工序证据")
    row = next((item for item in proofs(flow) if item["previewIndex"] == index), None)
    require(row, "工序证据已失效或不存在")
    return evidence.preview(root, dict(evidence=[row["path"]], sha256=[row["sha256"]]), 0)


def _record(stage, event, rev, status, action=None):
    stage.update(status=status, at=event["at"], note=event["note"])
    row = dict(event, action=action or event["action"], rev=rev, status=status, role=stage["role"])
    row.setdefault("evidence", [])
    stage["history"].append(row)


def _credits(amount):
    require(type(amount) is int and 0 <= amount <= 2_147_483_647, "积分必须是非负整数且不能超出范围")
    return amount


def _authorization(flow, event):
    require(any(s["id"] == "tripo" for s in flow["stages"]), "离线工序没有 Tripo 环节")
    if event["action"] == "authorize":
        cap = _credits(event["budget"])
        require(cap >= flow["spent"] + flow["reserved"], "上限低于已花费和已预占积分")
        flow.update(budget=cap, authorization=event["note"])
    else:
        flow.update(budget=min(flow["budget"], flow["spent"] + flow["reserved"]), authorization="")
    flow["overBudget"] = flow["spent"] > flow["budget"]
    flow["authorizations"].append(dict(event, rev=flow["rev"]))


def _charge(flow, stage, event, refs):
    ref = _text(event["ref"], "单次引用号")
    require(re.fullmatch("[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}", ref), "引用号应为 1 至 64 位英文、数字或 ._-")
    require(stage["id"] == "tripo", "积分只能登记在 Tripo 工序")
    if event["action"] == "reserve":
        require(ref.casefold() not in refs, "单次引用号已使用，不得重复提交")
        require(not flow["pending"], "已有未结清或结果未知的引用号，禁止重试")
        require(flow["authorization"] and stage["status"] == "active", "请先获授权并启动 Tripo 工序")
        amount = _credits(event["amount"])
        require(flow["spent"] + flow["reserved"] + amount <= flow["budget"], "超出积分预算")
        refs.add(ref.casefold())
        flow["charges"].append(dict(stage="tripo", ref=ref, amount=amount, spent=0, status="reserved",
                                    note=event["note"], at=event["at"], rev=flow["rev"]))
        flow["reserved"] += amount
        flow["pending"] = True  # 免费请求同样需要核实结果，不能用预占数额代替状态。
    else:
        charge = next((row for row in flow["charges"] if row["ref"] == ref), None)
        require(charge and charge["status"] in ("reserved", "unknown"), "引用号不存在或已结清")
        result = event["result"]
        require(result in ("unknown", "spent", "released") and result != charge["status"], "结算结果无效或重复")
        require(result == "spent" or "amount" not in event, "仅实际扣费可以指定积分")
        if result == "spent":
            paid = _credits(event.get("amount", charge["amount"]))
            charge["spent"] = paid
            flow["spent"] += paid
            flow["overBudget"] = flow["spent"] > flow["budget"]
        if result != "unknown":
            flow["reserved"] -= charge["amount"]
            flow["pending"] = False
        charge.update(status=result, at=event["at"], note=event["note"])
        if result == "unknown":
            stage["status"] = "blocked"
    _record(stage, event, flow["rev"], stage["status"])


_FIELDS = {
    "assign": {"stage", "role"}, "start": {"stage"}, "block": {"stage"}, "resume": {"stage"},
    "skip": {"stage"}, "done": {"stage", "evidence"}, "rework": {"stage", "reviewer"},
    "authorize": {"budget"}, "revoke": set(), "reserve": {"ref", "amount"}, "settle": {"ref", "result"},
}


def _direction_proofs(flow, event, items):
    key = event["stage"]
    if key == "studies":
        require(all(_suffix(row["path"]) in IMAGES for row in items), "试稿只收图片，每个候选单独一张")
        if event.get("established"):
            require(len(items) == 1, "沿用既定画风请只提交一张已获认可的基准图")
        else:
            require(len(items) >= 2 and len({row["sha256"] for row in items}) == len(items),
                    "请交至少两张内容不同的候选图，沿用已确认的基准才可用 --established")
    elif key == "critique":
        require(any(_suffix(row["path"]) in (".txt", ".md") for row in items),
                "请附独立审美复核报告 .md 或 .txt，写明取舍、辨识度与待修问题")
    elif key == "direction":
        require(len(items) == 1 and any(row["sha256"] == items[0]["sha256"] and row["path"] == items[0]["path"]
                                       for row in flow["stages"][1]["evidence"]),
                "请从本轮试稿中选定一张原图，混合或重画须先退回试稿")


def _inspect_submission(root, event):
    # 只在提交时核对原件格式。历史重放即使遇到原件丢失也能继续显示和退回。
    for row in event["evidence"]:
        ext = _suffix(row["path"])
        if event["stage"] == "critique" and ext not in (".md", ".txt"):
            continue
        _, data = evidence.preview(root, dict(evidence=[row["path"]], sha256=[row["sha256"]]), 0)
        if event["stage"] == "critique":
            require(data.decode("utf-8").strip(), "审美复核报告不能为空")


def _apply(flow, event, project, refs, roles=None):
    require(isinstance(event, dict), "工序历史格式无效")
    action = _text(event.get("action"), "操作")
    require(action in _FIELDS, "未知工序操作")
    fields = _FIELDS[action] | {"action", "at", "note"}
    gated = flow.get("directionGate")
    if gated and action == "done":
        if event.get("stage") == "studies" and "established" in event:
            fields.add("established")
            require(event["established"] is True, "既定画风须明确登记")
        if event.get("stage") == "direction":
            fields.add("confirmed")
            require(event.get("confirmed") is True, "只在用户明确选定画风后登记 --confirmed 和依据")
    if action == "done" and event.get("stage") == "feedback":
        fields.add("confirmed")
        require(event.get("confirmed") is True, "仅用户明确同意定稿后才能登记 --confirmed")
    if action == "settle" and "amount" in event:
        fields.add("amount")
    require(event.keys() == fields, "工序操作字段不完整或含多余字段")
    check_timestamp(event["at"])
    _text(event["note"], "说明")
    flow["rev"] += 1
    flow["at"] = event["at"]
    rev = flow["rev"]
    if action in ("authorize", "revoke"):
        if gated and action == "authorize":
            require(flow["stages"][3]["status"] == "done", "请先完成审美复核并由用户选定画风")
        _authorization(flow, event)
        return
    stages = flow["stages"]
    key = event.get("stage", "tripo")
    stage = next((s for s in stages if s["id"] == key), None)
    require(stage, "工序不存在")
    if action in ("reserve", "settle"):
        _charge(flow, stage, event, refs)
        return
    status = stage["status"]
    pos = stages.index(stage)
    if action in ("assign", "rework"):
        role = _text(event.get("role", event.get("reviewer")), "岗位")
        require(project.role.fullmatch(role) and (roles is None or role in roles), "岗位不存在")
        require(role != stage["role"], "请指定不同的岗位，不能自审或重复指派")
        if action == "assign":
            require(status in ("queued", "blocked") and key != "feedback", "只能改派待办或阻塞工序，用户定稿反馈不可改派")
            if gated:
                require(key != "direction", "选定画风只能由制作人据实登记")
                if key in ("studies", "critique"):
                    require(role != stages[2 if key == "studies" else 1]["role"], "试稿与审美复核须由不同岗位负责")
            previous = stage["role"]
            stage["role"] = role
            _record(stage, event, rev, status)
            stage["history"][-1]["previousRole"] = previous
            return
        require(status in CLOSED, "只能退回已完成或已跳过的工序")
        require(not flow["pending"], "请先核实挂起积分，不能带未结清的引用号退回")
        for old in stages[pos:]:
            if old["id"] == "tripo" and flow["authorization"]:
                _authorization(flow, dict(action="revoke", at=event["at"], note="上游返工，需重新确认授权"))
            if old["status"] != "queued":
                old["evidence"] = []
                _record(old, event, rev, "queued", "rework" if old is stage else "invalidate")
        return
    require(all(s["status"] in CLOSED for s in stages[:pos]), "上游工序尚未完成或明确跳过")
    if key == "tripo" and action in ("start", "resume", "done"):
        require(flow["authorization"], "Tripo 未获外发授权，请先阻塞或明确跳过")
    if key == "tripo" and action in ("resume", "skip", "done"):
        require(not flow["pending"], "存在挂起或结果未知的引用号，请先核实，禁止重试")
    if action == "start":
        require(status == "queued", "只能启动待办工序")
        status = "active"
    elif action == "block":
        require(status in ("queued", "active"), "只能阻塞待办或进行中工序")
        status = "blocked"
    elif action == "resume":
        require(status == "blocked", "只能恢复已阻塞的工序")
        status = "active"
    elif action == "skip":
        require(stage["optional"] and status not in CLOSED, "只能跳过未完成的可选工序")
        status = "skipped"
    elif action == "done":
        require(status == "active", "只能完成进行中工序")
        if key == "tripo":
            last_reset = max((row["rev"] for row in stage["history"] if row["action"] in
                              ("invalidate", "rework")), default=0)
            require(any(c["status"] == "spent" and c["rev"] > last_reset for c in flow["charges"]),
                    "本轮没有已核实的扣费或免费交付，离线请明确跳过 Tripo")
        stage["evidence"] = _proofs(event["evidence"], rev)
        if gated:
            _direction_proofs(flow, event, stage["evidence"])
        status = "done"
    _record(stage, event, rev, status)


def load(root, project, tasks):
    """按任务编号与最初创建时间核对归属。历史引用号在整个项目内只能使用一次。"""
    path = local(root, FILE)
    book = read_json(path) if path.exists() else dict(schema=1, projectId=project.id, flows={})
    require(isinstance(book, dict) and set(book) == {"schema", "projectId", "flows"}
            and type(book["schema"]) is int and book["schema"] == 1 and book["projectId"] == project.id
            and isinstance(book["flows"], dict), "美术工序格式无效或项目身份不符")
    owners = {t["id"]: t["history"][0]["at"] for t in tasks}
    flows, refs = {}, set()
    for key, spec in book["flows"].items():
        require(key in owners and isinstance(spec, dict) and spec.get("taskCreatedAt") == owners[key],
                "美术工序对应的任务不存在或已替换")
        flow = flows[key] = _new(spec, project)
        for event in spec["events"]:
            _apply(flow, event, project, refs)
    return book, flows, refs


def write(root, task_id, action, rev=None, **data):
    """与任务/登记簿共用写锁。仅改动侧车，提交后从磁盘重新读取快照。"""
    from .state import Desk

    with writing(root) as project, writer(root):
        _, roles, tasks = registry.inputs(root, project)
        task = next((row for row in tasks if row["id"] == task_id), None)
        require(task, "找不到本项目的任务")
        if task["status"] in ("done", "cancelled") or any(
                h["action"] in ("approve", "cancel") for h in task["history"]):
            require(action == "settle", "已完成或已取消任务仅能结清历史预占")
        elif task["status"] == "queued":
            require(action == "init", "任务尚未开工，仅能建立或查看工序")
        elif task["status"] in ("blocked", "review"):
            require(action in ("block", "settle", "revoke", "rework"),
                    "任务阻塞或待复核，仅能记录阻塞、核账、撤权或退回")
        book, flows, refs = load(root, project, tasks)
        if action == "init":
            require(task_id not in flows and rev is None, "此任务已登记美术工序，请先用 show 核对")
            if "stages" in data:
                name = data["stages"].replace("\\", "/")
                require(name.endswith(".json"), "自定义工序请使用项目内相对路径 .json 文件")
                stages = read_json(local(root, name))
            else:
                stages = preset(data["preset"], project, roles)
            spec = dict(taskCreatedAt=task["history"][0]["at"], at=timestamp(),
                        title=data.get("title", task["title"]), stages=stages, events=[], rev=1)
            if data.get("preset") in ("character", "illustration"):
                spec["directionGate"] = True
            elif data.get("with_direction"):
                head = preset("illustration", project, roles)[:4]
                require(isinstance(stages, list) and stages, "自定义工序必须是非空数组")
                if isinstance(stages[0], dict) and stages[0].get("id") == "brief":
                    head[0], stages = stages[0], stages[1:]
                spec.update(directionGate=True, stages=head + stages)
            _new(spec, project, roles)
            book["flows"][task_id] = spec
        else:
            require(task_id in flows, "此任务尚未登记美术工序，请先 init")
            flow = flows[task_id]
            require(type(rev) is int and rev == flow["rev"], f"版本冲突，当前 rev 为 {flow['rev']}，请先用 show 核对")
            if action in ("start", "resume", "skip", "done", "reserve") or (
                    flow.get("directionGate") and action == "authorize"):
                for item in proofs(flow):
                    require(_digest(root, item["path"]) == item["sha256"], "上游工序证据内容已改变，请恢复原件或退回")
            if action == "done":
                paths = [p.replace("\\", "/") for p in data["evidence"]]
                data["evidence"] = [dict(path=p, sha256=_digest(root, p)) for p in paths]
            event = dict(data, action=action, at=timestamp())
            _apply(flow, event, project, refs, roles)
            if flow.get("directionGate") and action == "done" and event["stage"] in DIRECTION:
                _inspect_submission(root, event)
            spec = book["flows"][task_id]
            spec["events"].append(event)
            spec["rev"] = flow["rev"]
        atomic(local(root, FILE), encode(book, indent=2))
        try:
            return show(Desk(root, project), task_id)
        except (OSError, ValueError) as error:
            raise ValueError("工序已登记，回读失败，请用 show 核对，切勿重复提交") from error


def show(desk, task_id):
    task = next((row for row in desk.state()["tasks"] if row["id"] == task_id), None)
    require(task is not None, "找不到本项目的任务")
    require("artFlow" in task, "此任务尚未登记美术工序，请先 init")
    return task["artFlow"]
