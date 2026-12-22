"""项目登记操作。仅命令行加载，模板白名单与资料目录隔离。"""

import os
import uuid
from contextlib import contextmanager
from pathlib import Path

from .common import CATALOG, LEDGER, atomic, encode, local, read_json, require
from .projects import (PROFILE, checked_path, identity, index_lock, lookup, read_index, save_index,
                       validate_index, verify)
from .sources import TASK_DIR
from .state import Desk

SKILLS = ("producer-develop", "producer-discuss", "producer-handoff", "producer-help",
          "producer-proposal", "producer-prototype", "producer-workbench",
          "art-pipeline", "art-concept", "art-tripo", "art-blender", "art-review")
ROLES = ("art", "visual", "design", "story", "audio", "fx", "engine", "pipeline", "qa", "release",
         "model", "techart")
MODULES = ("__init__", "artflow", "common", "evidence", "installation", "portfolio", "projects",
           "registry", "sources", "state")
TEMPLATE = ("AGENTS.md", "Production/Start.md", CATALOG + "roles.json",
            *(f".agents/skills/{key}/{name}" for key in SKILLS
              for name in ("SKILL.md", "agents/openai.yaml")),
            *(f".codex/agents/game_{key}.toml" for key in ROLES))
SCRIPTS = ("Production/Tools/board.py", "Production/Desk/server.py", "Production/Desk/studio.py",
           "Production/Desk/art.py", *(f"Production/Desk/service/{key}.py" for key in MODULES))
DEFAULTS = {
    LEDGER: encode(dict(schema=1, records={}, activity=[]), indent=2),
    CATALOG + "maintenance.json": encode(dict(tasks=[], records=[]), indent=2),
    CATALOG + "participation.json": encode([]),
}


def _starter(runtime):
    starter = local(runtime, "Production/Desk/starter")
    require(starter.is_dir(), "此副本不含模板，请从已安装的制作人工作台执行 init")
    result = {}
    for source, names in ((starter, TEMPLATE), (runtime, SCRIPTS)):
        for name in names:
            file = local(source, name)
            require(file.is_file() and file.stat().st_size, f"模板或运行时缺失、为空，请核对 {name}")
            result[name] = file.read_bytes()
    return result


@contextmanager
def _create(root, files):
    """预检后仅独占创建新文件。发生错误只撤回本次新建且未经更改的内容。"""
    paths = [(local(root, rel), data) for rel, data in files.items()]
    for path, _ in paths:
        require(not path.exists(), f"已有 {path.relative_to(root)}，未覆盖任何文件")
    required = {local(root, TASK_DIR), *(p.parent for p, _ in paths)}
    new_dirs, created = [], []
    try:
        for folder in sorted(required):
            missing = []
            while not folder.exists():
                require(folder != folder.parent, "无法访问项目所在卷，请核对目录")
                missing.append(folder)
                folder = folder.parent
            for path in reversed(missing):
                path.mkdir()
                new_dirs.append(path)
        for path, data in paths:
            with path.open("xb") as stream:
                created.append((path, data))
                stream.write(data)
                stream.flush()
                os.fsync(stream.fileno())
        yield
    except BaseException:
        for path, data in reversed(created):
            if path.is_file() and path.read_bytes() == data:
                path.unlink()
        for folder in reversed(new_dirs):
            try:
                folder.rmdir()
            except OSError:
                pass  # 不清理已被其他程序使用的目录。
        raise


def _validate_data(row, *, template=False):
    project = verify(row)
    state = Desk(Path(row["root"]), project).state()
    if template:
        expected = {"producer", *("game_" + key for key in ROLES)}
        require({r["id"] for r in state["roles"]} == expected and all(r["configured"] for r in state["roles"]),
                "模板岗位目录或配置不完整，请核对 roles.json 和 game_*.toml")


def _public(row):
    return {k: row[k] for k in ("id", "key", "name", "archived")}


def enroll(runtime, root, key, name, *, init):
    root = checked_path(root)
    require(not root.exists() or root.is_dir(), "项目根路径必须是目录")
    profile = local(root, PROFILE)
    with index_lock():
        rows = read_index()
        known = next((r for r in rows if Path(r["root"]) == root), None)
        if known:
            require(not init, "此目录已登记，请用 here 或 status 核对")
            require(not known["archived"], "此项目已归档，请先用 restore 恢复")
            require(known["key"] == key and known["name"] == name, "已登记项目的代号或名称不一致")
            _validate_data(known)
            return _public(known)

        files, kept = {}, False
        if init:
            project = identity(dict(id=uuid.uuid4().hex, key=key, name=name))
            require(not profile.exists(), "已找到项目身份，请改用 register 或 relink")
            for rel in (TASK_DIR, CATALOG.rstrip("/"), "Production/Desk/service"):
                path = local(root, rel)
                require(not path.exists() or path.is_dir() and not any(path.iterdir()),
                        f"{rel} 已有内容，不能初始化，请核对是否需要 register")
            require(not local(root, "Production/Board.html").exists(), "已有离线看板，请先核对原项目")
            files.update(_starter(runtime))
            files.update(DEFAULTS)
            files[PROFILE] = encode(project.json(), indent=2)
            if local(root, "AGENTS.md").is_file():
                kept = True
                del files["AGENTS.md"]
        else:
            require(profile.is_file(), "缺少项目身份文件 project.json，请从备份恢复，新游戏请使用 init")
            project = identity(read_json(profile))
            require(project.key == key and project.name == name, "参数与原有项目身份不符")

        row = dict(project.json(), root=str(root), archived=False)
        validate_index([*rows, row])
        if not init:
            _validate_data(row)
            save_index([*rows, row])
            return _public(row)
        with _create(root, files):
            _validate_data(row, template=init)
            save_index([*rows, row])
        result = _public(row)
        if kept:
            result["notice"] = "已保留原 AGENTS.md，请遵循原项目约定并按需调用 .agents/skills 中的制作人技能。"
        return result


def manage(action, selector, *, root=None, name=None):
    with index_lock():
        rows = read_index()
        row = lookup(rows, selector)
        if action == "rename":
            require(not row["archived"], "此项目已归档，请先用 restore 恢复")
            project = verify(row)
            path = local(Path(row["root"]), PROFILE)
            updated = identity(dict(project.json(), name=name))
            row["name"] = name
            validate_index(rows)
            if project != updated:
                original = path.read_bytes()
                atomic(path, encode(updated.json(), indent=2))
                try:
                    save_index(rows)
                except BaseException:
                    atomic(path, original)
                    raise
        elif action == "relink":
            target = checked_path(root)
            original = checked_path(row["root"])
            require(target == original or not original.exists(), "原目录仍存在，不能把副本关联为主项目")
            row["root"] = str(target)
            validate_index(rows)
            _validate_data(row)
            if target != original:
                save_index(rows)
        else:
            require(action in {"archive", "restore"}, "未知项目操作")
            if action == "restore":
                _validate_data(row)
            archived = action == "archive"
            if row["archived"] != archived:
                row["archived"] = archived
                save_index(rows)
        return _public(row)
