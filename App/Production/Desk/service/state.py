"""业务快照与按职责筛选的项目交接。"""

import hashlib
from datetime import datetime, timedelta
from threading import Lock

from . import artflow, evidence, registry
from .common import CATALOG, LEDGER, encode, local, require
from .projects import PROFILE, current
from .sources import (AGENTS, STATUS, TASK_DIR, configurations, participation,
                      read_roles, read_tasks, task_files)


def _stamp(info):
    if info is None:
        return None
    return info.st_size, info.st_mtime_ns, info.st_ctime_ns, info.st_ino


def _business(root, project):
    files = [PROFILE, CATALOG + "roles.json", CATALOG + "participation.json",
             registry.MAINTENANCE, LEDGER, artflow.FILE]
    files.extend(TASK_DIR + "/" + name for name in task_files(root, project))
    agents = local(root, AGENTS)
    if agents.exists():
        files.extend(AGENTS + "/" + f.name for f in sorted(agents.glob(artflow.role_prefix(project) + "*.toml")))
    result, checked = {}, {}
    for name in files:
        path = local(root, name, checked)
        result[name] = _stamp(checked.get(path))
    return result


def _proofs(root, paths, locator=evidence.proof_path):
    result, checked = {}, {}
    for rel in paths:
        try:
            path = locator(root, rel, checked)
            result[rel] = _stamp(checked.get(path))
        except (OSError, ValueError):
            result[rel] = None
    return result


class Desk:
    """各读者共用不可改写的快照，仅文件变化时重新解析和计算对应的摘要。"""

    def __init__(self, root, project=None):
        self.root = root
        self.project = project
        self._lock = Lock()
        self._signature = self._state = None
        self._proof = {}
        self._art_proof = {}
        self._hashes = {}

    def state(self):
        with self._lock:
            for _ in range(3):
                project = self.project or current(self.root)
                source = _business(self.root, project)
                if self._signature and self._signature[registry.MAINTENANCE] and not source[registry.MAINTENANCE]:
                    raise ValueError("维护分类 maintenance.json 暂时缺失，请恢复文件后重试")
                if self._signature and self._signature[artflow.FILE] and not source[artflow.FILE]:
                    raise ValueError("美术工序 art.json 暂时缺失，请恢复文件后重试")
                if (self._signature == source and _proofs(self.root, self._proof) == self._proof
                        and _proofs(self.root, self._art_proof, artflow.proof_path) == self._art_proof):
                    return self._state
                tasks = read_tasks(self.root, project)
                _, flows, _ = artflow.load(self.root, project, tasks)
                paths = {p["path"] for flow in flows.values() for p in artflow.proofs(flow)}
                art_stamps = _proofs(self.root, paths, artflow.proof_path)
                stamps = _proofs(self.root, {p for t in tasks for p in t.get("evidence", [])})
                for task in tasks:
                    task.pop("artFlow", None)  # 只信任项目身份匹配且已重放的独立工序记录。
                    if task["id"] in flows:
                        task["artFlow"] = flow = flows[task["id"]]
                        artflow.inspect(self.root, flow, art_stamps, self._hashes)
                    evidence.inspect(self.root, task, stamps, self._hashes)
                state = self._assemble(tasks, source, project)
                if (source != _business(self.root, project) or stamps != _proofs(self.root, stamps)
                        or art_stamps != _proofs(self.root, art_stamps, artflow.proof_path)):
                    continue  # 读取期间恰有原子替换。整轮重读，不发布混合快照。
                self._state = state
                self._signature = source
                self._proof = stamps
                self._art_proof = art_stamps
                self._hashes = {p: value for p, value in self._hashes.items() if p in stamps or p in art_stamps}
                return state
        raise ValueError("资料正在连续更新，请稍后重试")

    def _assemble(self, tasks, source, project):
        warnings = []
        roles = read_roles(self.root, project)
        configurations(self.root, roles, warnings)
        parts = participation(self.root, roles, tasks)
        book = registry.load(self.root, project)
        maintenance_tasks, maintenance_records = registry.maintenance(self.root, tasks, book["records"], project)
        for task in tasks:
            task["maintenance"] = task["id"] in maintenance_tasks
        records = registry.current(book, maintenance_records)
        activity = book["activity"]
        ids = {t["id"] for t in tasks}
        people = {r["id"] for r in roles}
        assigned = {(p["task"], p["role"]) for p in parts}
        for task in tasks:
            for step in task.get("artFlow", {}).get("stages", []):
                key = task["id"], step["role"]
                if step["role"] not in people:
                    warnings.append(f"{task['id']} 的工序 {step['id']} 缺少对应岗位")
                elif key not in assigned:
                    parts.append(dict(task=task["id"], role=step["role"], part="参与", agent="", report=""))
                    assigned.add(key)
        if any(t not in ids for r in records for t in r["tasks"]) or any(
                event["task"] not in ids for event in activity):
            warnings.append("有历史记录指向当前任务目录中不存在的任务")
        if any(r["role"] != "project" and r["role"] not in people for r in records) or any(
                event["role"] not in people for event in activity):
            warnings.append("有历史记录指向当前目录中不存在的岗位")
        latest = max(stamp[1] for stamp in source.values() if stamp)
        updated = datetime.fromtimestamp(latest / 1e9).astimezone().isoformat(timespec="microseconds")
        view = evidence.public(dict(project=project.name, updatedAt=updated, tasks=tasks, records=records,
                                    roles=roles, participation=parts, warnings=warnings, activity=activity))
        view["revision"] = hashlib.sha256(encode(view)).hexdigest()
        return view

    def preview(self, task_id, index):
        task = next((t for t in self.state()["tasks"] if t["id"] == task_id), None)
        require(task is not None, "无对应任务")
        require(type(index) is int, "证据编号无效")
        if index >= artflow.PREVIEW:
            return artflow.preview(self.root, task, index)
        return evidence.preview(self.root, task, index)


def maintenance_list(state):
    """只列当前副本中实际存在的维护条目，完整修订和回报仍从 state 回读。"""
    return dict(project=state["project"], revision=state["revision"],
                tasks=[{k: task[k] for k in ("id", "title", "owner", "status")}
                       for task in state["tasks"] if task.get("maintenance")],
                records=[{k: row[k] for k in ("id", "kind", "title", "rev", "archived")}
                         for row in state["records"] if row.get("maintenance")])


def _memory(lines, state, scope, full, game_ids):
    rows = [r for r in state["records"] if r["role"] == scope and r.get("effective")
            and not r.get("maintenance")]
    rows.sort(key=lambda r: (r["pinned"], datetime.fromisoformat(r["updatedAt"])), reverse=True)
    limit = len(rows) if full else sum(r["pinned"] for r in rows) + 8
    if not rows:
        lines.append("暂无有效记忆。")
    if len(rows) > limit:
        lines.append(f"另有 {len(rows) - limit} 条未置顶的有效记忆未展开。"
                     "请在记忆页查看全部，或运行完整交接命令（brief 岗位编号 --full）。")
    for item in rows[:limit]:
        lines.append(f"• {item['id']} · 修订 {item['rev']} · {item['title']}")
        lines.extend("  " + part for part in item["body"].splitlines())
        if item["outcome"]:
            lines.append(f"  后续措施　{item['outcome']}")
        linked = [key for key in item["tasks"] if key in game_ids]
        if linked:
            lines.append(f"  关联任务　{'、'.join(linked)}")


def _report_label(task, update):
    if task["status"] in {"done", "cancelled", "blocked"}:
        return f"历史回报（任务{STATUS[task['status']]}）"
    labels = dict(working="处理中", review="复核中", waiting="等待中", paused="已暂停", done="分工完成")
    label = labels[update["phase"]]
    age = datetime.now().astimezone() - datetime.fromisoformat(update["at"])
    if age > timedelta(minutes=15) and update["phase"] in {"working", "review", "waiting"}:
        return f"等待新回报（上次登记为{label}）"
    return "上次登记为" + label


def brief(state, key, *, full=False):
    role = next((r for r in state["roles"] if r["id"] == key), None)
    require(role is not None or key == "project", "岗位不存在")
    name = role["name"] if role else "项目公用"
    lines = [f"{state['project']} · {name}交接", "以下是工作记录，派单范围与授权以制作人本次交接为准。",
             "", "项目公用记忆"]
    game_ids = {t["id"] for t in state["tasks"] if not t.get("maintenance")}
    _memory(lines, state, "project", full, game_ids)
    if key == "project":
        return "\n".join(lines)
    lines += ["", f"{name} · {key}", role["mission"]]
    if role["reads"]:
        lines.append("按需查阅　" + "、".join(role["reads"]))
    lines.append("岗位记忆")
    _memory(lines, state, key, full, game_ids)

    lines += ["", "任务交接（以任务状态为准，回报仅代表登记时的进展）"]
    parts = {}
    for row in state["participation"]:
        if row["role"] == key:
            parts.setdefault(row["task"], []).append(row)
    updates = {}
    for item in state["activity"]:
        if item["role"] == key:
            updates.setdefault(item["task"], {})[item["agent"]] = item
    order = ["active", "review", "blocked", "queued"]
    tasks = [task for task in state["tasks"] if task["id"] in game_ids
             and (task["id"] in parts or task["id"] in updates)]
    if not tasks:
        lines.append("暂无已登记分工。")
    opened = [task for task in tasks if task["status"] in order]
    opened.sort(key=lambda task: (order.index(task["status"]), -int(task["id"].split("-")[1])))
    closed = [task for task in tasks if task["status"] not in order]
    closed.sort(key=lambda task: datetime.fromisoformat(task["history"][-1]["at"]), reverse=True)
    if not full and len(closed) > 3:
        lines.append(f"另有 {len(closed) - 3} 项已结任务未展开。"
                     f"请在团队履历查看，或运行 brief {key} --full。")
        closed = closed[:3]
    for task in opened + closed:
        task_id = task["id"]
        lines.append(f"• {task_id} · {STATUS[task['status']]} · {task['title']}")
        if task["status"] not in {"cancelled", "done"}:
            lines.append(f"  目标　{task['goal']}")
        for part in parts.get(task_id, []):
            detail = " · ".join(v for v in (part["part"], part["agent"], part["report"]) if v)
            lines.append("  " + detail)
        labels = dict(queued="待办", active="进行中", blocked="已阻塞", done="已完成", skipped="已跳过")
        for stage in task.get("artFlow", {}).get("stages", []):
            if stage["role"] == key:
                note = f" · {stage['note']}" if stage["note"] else ""
                lines.append(f"  美术工序　{stage['title']} · {labels[stage['status']]}{note}")
        for text in ("reason", "verdict", "risk"):
            if task.get(text):
                lines.append(f"  {dict(reason='原因', verdict='复核', risk='风险')[text]}　{task[text]}")
        for update in updates.get(task_id, {}).values():
            agent = f" · {update['agent']}" if update["agent"] else ""
            lines.append(f"  {_report_label(task, update)}　{update['at']}{agent} · {update['text']}")
    return "\n".join(lines)
