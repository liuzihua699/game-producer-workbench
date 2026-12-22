"""单份登记簿。每个 id 仅有一套完整快照，最后一项即当前版本。"""

import re
from datetime import date

from .common import (CATALOG, LEDGER, NUMBER, atomic, check_text, check_timestamp,
                     encode, local, read_json, require, timestamp, writer)
from .projects import current as current_project, writing

PREFIX = dict(discussion="DIS", decision="DEC", change="CHG", memory="MEM", iteration="ITR")
KEY = re.compile("(?:" + "|".join(PREFIX.values()) + ")-" + NUMBER)
MAINTENANCE = CATALOG + "maintenance.json"
PHASES = ("working", "review", "waiting", "paused", "done")
ACTIVE_MEMORY = {"", "有效", "已生效", "已确认", "已采纳", "执行中", "长期有效", "使用中", "已批准"}
DEFAULTS = dict(source="", area="", role="project", iteration="", tasks=[], links=[],
                state="", archived=False, pinned=False, before="", after="", outcome="",
                reason="", date="", version="", author="制作人")
FIELDS = {"id", "kind", "title", "body", "rev", "maintenance", *DEFAULTS}
SNAPSHOT = (FIELDS - {"maintenance"}) | {"createdAt", "updatedAt"}


def _snapshot(row, project):
    # 标记为可选字段，读取和修订时原样保留旧快照。
    require(isinstance(row, dict) and row.keys() - {"maintenance"} == SNAPSHOT, "记录字段不完整或多出未知字段")
    require(type(row.get("maintenance", False)) is bool, "maintenance 必须是布尔值")
    for field in SNAPSHOT - {"rev", "tasks", "links", "pinned", "archived"}:
        check_text(row[field], field, field in {"title", "kind", "body", "author"})
    require(row["kind"] in PREFIX and KEY.fullmatch(row["id"])
            and row["id"].startswith(PREFIX[row["kind"]] + "-"), "记录类型或编号错误")
    require(type(row["rev"]) is int and row["rev"] > 0, "rev 必须是正整数")
    require(row["role"] == "project" or project.role.fullmatch(row["role"]), "记录归属错误")
    require(not row["iteration"] or re.fullmatch("ITR-" + NUMBER, row["iteration"]), "迭代编号错误")
    for field, pattern in (("links", KEY), ("tasks", project.task)):
        values = row[field]
        require(isinstance(values, list)
                and all(isinstance(v, str) and pattern.fullmatch(v) for v in values)
                and len(set(values)) == len(values), f"{field} 应为无重复的编号数组")
    require(row["id"] not in [*row["links"], row["iteration"]], "记录不能引用自己")
    require(type(row["archived"]) is bool and type(row["pinned"]) is bool,
            "archived 和 pinned 必须是布尔值")
    if row["date"]:
        try:
            require(date.fromisoformat(row["date"]).isoformat() == row["date"], "日期格式错误")
        except ValueError:
            raise ValueError("date 必须是有效的 YYYY-MM-DD 日期") from None
    check_timestamp(row["createdAt"])
    check_timestamp(row["updatedAt"])


def _activity(item, project):
    require(isinstance(item, dict) and set(item) == {"at", "role", "task", "phase", "text", "agent"},
            "工作回报字段错误")
    for key, value in item.items():
        check_text(value, key, key != "agent")
    check_timestamp(item["at"])
    require(project.role.fullmatch(item["role"]) and project.task.fullmatch(item["task"])
            and item["phase"] in PHASES, "工作回报的岗位、任务或阶段无效")


def load(root, project=None):
    project = project or current_project(root)
    path = local(root, LEDGER)
    require(path.is_file(), "缺少项目登记簿，请先核对备份")
    book = read_json(path)
    require(isinstance(book, dict) and set(book) == {"schema", "records", "activity"}
            and type(book["schema"]) is int and book["schema"] == 1
            and isinstance(book["records"], dict) and isinstance(book["activity"], list),
            "登记簿结构或版本不受支持，请先核对备份")
    for key, history in book["records"].items():
        require(isinstance(history, list) and history, "记录缺少历史")
        for rev, row in enumerate(history, 1):
            _snapshot(row, project)
            require(row["id"] == key and row["rev"] == rev
                    and row["createdAt"] == history[0]["updatedAt"], f"{key} 历史序号或创建时间错误")
            _links(row, book["records"])
    for item in book["activity"]:
        _activity(item, project)
    return book


def maintenance(root, tasks, records, project=None):
    """维护任务及其关联记录单独存档，分类清单与逐条标记共同生效。"""
    project = project or current_project(root)
    path = local(root, MAINTENANCE)
    require(path.is_file(), "缺少维护分类 maintenance.json，请先核对备份")
    catalog = read_json(path)
    require(isinstance(catalog, dict) and set(catalog) == {"tasks", "records"},
            "maintenance.json 必须同时包含 tasks 和 records")
    for field, pattern in (("tasks", project.task), ("records", KEY)):
        ids = catalog[field]
        require(isinstance(ids, list) and all(isinstance(k, str) and pattern.fullmatch(k) for k in ids)
                and len(set(ids)) == len(ids), f"maintenance.json 的 {field} 必须是无重复的有效编号数组")
    task_ids = set(catalog["tasks"])
    task_ids.update(t["id"] for t in tasks if t.get("maintenance"))
    record_ids = set(catalog["records"])
    references = {}
    for key, history in records.items():
        row = history[-1]
        # 同一轮维护可能也有游戏决定。仅关联维护任务时才继承任务分类。
        if row.get("maintenance") or (row["tasks"] and task_ids.issuperset(row["tasks"])):
            record_ids.add(key)
        elif row["kind"] == "memory" and not row["tasks"] and (row["links"] or row["iteration"]):
            references[key] = set(row["links"] + [row["iteration"]]) - {""}
    # 未挂任务的记忆只在全部引用都明确归入维护时继承。允许同批前向引用和循环引用。
    while inherited := [key for key, refs in references.items() if refs <= record_ids]:
        record_ids.update(inherited)
        for key in inherited:
            del references[key]
    return task_ids, record_ids


def current(book, maintenance_ids=()):
    result = []
    for key, history in book["records"].items():
        row = dict(history[-1], history=history)
        row["maintenance"] = key in maintenance_ids or row.get("maintenance", False)
        if row["kind"] == "memory":
            row["effective"] = (not row["maintenance"] and not row["archived"]
                                and row["state"].strip() in ACTIVE_MEMORY)
        result.append(row)
    return result


def _links(row, records):
    for key in [*row["links"], row["iteration"]]:
        require(not key or key in records, f"{row['id']} 引用不存在的记录 {key}")


def _next(kind, used):
    prefix = PREFIX[kind] + "-"
    number = max((int(k[4:]) for k in used if k.startswith(prefix)), default=0) + 1
    return f"{prefix}{number:03d}"


def _batch(records, payload, roles, tasks, project):
    patches = [payload] if isinstance(payload, dict) else payload
    require(isinstance(patches, list) and patches, "输入应为一条记录或非空数组")
    reserved = set(records)
    for patch in patches:
        require(isinstance(patch, dict) and patch.keys() <= FIELDS, "记录含未知或只读字段")
        if "id" in patch:
            require(isinstance(patch["id"], str) and KEY.fullmatch(patch["id"]), "记录编号错误")
            reserved.add(patch["id"])

    changed = {}
    for patch in patches:
        key = patch.get("id")
        require(key not in changed, f"同一批不能重复写 {key}")
        now = timestamp()
        if key in records:
            old = records[key][-1]
            rev = old["rev"]
            require(type(patch.get("rev")) is int and patch["rev"] == rev,
                    f"{key} 版本冲突，当前 rev 为 {rev}，请先读取最新内容")
            require(patch.get("kind", old["kind"]) == old["kind"], "不能改变记录类型")
            require(patch.keys() - {"id", "rev", "kind"}, "请提供要更新的字段")
            require(not old.get("maintenance") or patch.get("maintenance", True),
                    f"{key} 已归入维护档案，不能直接移入游戏记忆")
            row = dict(old | patch, rev=rev + 1, updatedAt=now)
        else:
            require("rev" not in patch, "新建记录请省略 rev，修改时请核对目标 id")
            kind = check_text(patch.get("kind"), "kind", True)
            require(kind in PREFIX, "未知记录类型")
            if key is None:
                key = _next(kind, reserved)
                reserved.add(key)
            row = dict(DEFAULTS | patch, id=key, createdAt=now, updatedAt=now, rev=1)
        _snapshot(row, project)
        require(row["role"] == "project" or row["role"] in roles, f"{key} 指定的岗位不存在")
        for task in row["tasks"]:
            require(task in tasks, f"{key} 引用不存在的任务 {task}")
        records.setdefault(key, []).append(row)
        changed[key] = row
    for row in changed.values():
        _links(row, records)
    return list(changed.values())


def inputs(root, project):
    """已登记项目写入前核对目录及现有账本，避免在损坏的副本上继续追加。"""
    from .sources import participation, read_roles, read_tasks
    book = load(root, project)
    roles = read_roles(root, project)
    tasks = read_tasks(root, project)
    participation(root, roles, tasks)
    maintenance(root, tasks, book["records"], project)
    return book, {r["id"] for r in roles}, tasks


def write(root, *, payload=None, report=None):
    with writing(root) as project, writer(root):
        book, roles, tasks = inputs(root, project)
        task_ids = {t["id"] for t in tasks}
        if report is not None:
            result = dict(report, at=timestamp())
            _activity(result, project)
            require(result["task"] in task_ids, "回报的任务不存在")
            require(result["role"] in roles, "回报的岗位不存在")
            book["activity"].append(result)
        else:
            result = _batch(book["records"], payload, roles, task_ids, project)
            _, maintenance_ids = maintenance(root, tasks, book["records"], project)
            for row in result:
                if row["id"] in maintenance_ids:
                    row.update(maintenance=True, archived=True)
        atomic(local(root, LEDGER), encode(book, indent=2))
        return result
