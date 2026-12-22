"""读取项目管理资料。只取岗位配置的名称与简介，不跟随交接里的资料路径。"""

import tomllib

from .common import CATALOG, check_text, check_timestamp, local, read_json, require
from .projects import current

TASK_DIR = "Production/Tasks"
AGENTS = ".codex/agents"
STATUS = dict(active="进行中", review="待复核", blocked="已阻塞",
              queued="待派单", done="已完成", cancelled="已取消")


def task_files(root, project):
    files = []
    pattern = project.task
    for file in local(root, TASK_DIR).iterdir():
        if file.suffix.casefold() != ".json":
            continue
        valid = file.suffix == ".json" and pattern.fullmatch(file.stem)
        require(valid, f"任务编号与 {project.key} 项目不符，请核对任务目录")
        files.append(file.name)
    return sorted(files, key=lambda name: int(name.split("-")[1][:-5]))


def _texts(values, label):
    require(isinstance(values, list), f"{label} 应为数组")
    for value in values:
        check_text(value, label, True)


def read_tasks(root, project=None):
    project = project or current(root)
    tasks = []
    for name in task_files(root, project):
        task = read_json(local(root, TASK_DIR + "/" + name))
        require(isinstance(task, dict) and task.get("id") == name[:-5], f"{name} 编号不一致")
        require(type(task.get("maintenance", False)) is bool, f"{name} 的 maintenance 必须是布尔值")
        for field in ("title", "owner", "status", "milestone", "goal"):
            check_text(task.get(field), field, True)
        require(task["status"] in STATUS, f"{name} 状态错误")
        for field in ("reviewer", "verdict", "changes", "risk", "reason"):
            check_text(task.get(field, ""), field)
        for field in ("evidence", "sha256", "accept", "scope", "resources"):
            _texts(task.get(field, []), field)
        history = task.get("history")
        require(isinstance(history, list) and history, f"{name} 历史无效")
        for event in history:
            require(isinstance(event, dict), f"{name} 历史项无效")
            check_timestamp(event.get("at"))
            check_text(event.get("action"), "action", True)
        tasks.append(task)
    return tasks


def read_roles(root, project=None):
    project = project or current(root)
    roles = read_json(local(root, CATALOG + "roles.json"))
    require(isinstance(roles, list) and roles, "岗位目录应为非空数组")
    seen = set()
    for row in roles:
        require(isinstance(row, dict) and set(row) ==
                {"id", "name", "group", "mission", "deliverables", "review", "reads", "aliases"},
                "岗位目录字段错误")
        for field in ("id", "name", "group", "mission", "deliverables", "review"):
            check_text(row[field], field, field in {"id", "name"})
        for field in ("reads", "aliases"):
            _texts(row[field], field)
        require(project.role.fullmatch(row["id"]) and row["id"] not in seen, "岗位编号无效或重复")
        seen.add(row["id"])
    require("producer" in seen, "岗位目录缺少制作人")
    return roles


def configurations(root, roles, warnings):
    for role in roles:
        key = role["id"]
        if key == "producer":
            role.update(description=role["mission"], configured=True)
            continue
        try:
            file = local(root, f"{AGENTS}/{key}.toml")
            with file.open("rb") as stream:
                config = tomllib.load(stream)
            require(config.get("name") == key, "岗位配置与编号不符")
            description = check_text(config.get("description"), "description", True)
            role.update(description=description, configured=True)
        except (OSError, ValueError):
            role.update(description="", configured=False)
            warnings.append(f"{role['name']} 的岗位配置缺失或无效")


def participation(root, roles, tasks):
    path = local(root, CATALOG + "participation.json")
    entries = read_json(path)
    require(isinstance(entries, list), "分工目录应为数组")
    role_ids = {r["id"] for r in roles}
    task_ids = {t["id"] for t in tasks}
    result = {}
    for row in entries:
        require(isinstance(row, dict) and set(row) == {"task", "role", "part", "agent", "report"},
                "分工目录字段错误")
        for field in row:
            check_text(row[field], field)
        key = row["task"], row["role"], row["part"]
        require(row["task"] in task_ids and row["role"] in role_ids
                and row["part"] in {"主责", "参与", "复核"}, "分工目录的岗位、任务或类型错误")
        require(key not in result, "分工目录重复，请合并同一岗位与分工的回报")
        result[key] = row
    for task in tasks:
        for field, part in (("owner", "主责"), ("reviewer", "复核")):
            for role in roles:
                if task.get(field) == role["id"] or task.get(field) in role["aliases"]:
                    key = task["id"], role["id"], part
                    result.setdefault(key, dict(task=task["id"], role=role["id"], part=part,
                                                report="", agent=""))
    return list(result.values())
