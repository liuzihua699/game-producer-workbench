"""在已登记的当前游戏更新原装项目技能。默认只读，不改游戏、岗位或工作台运行时。"""

import sys

sys.dont_write_bytecode = True

import argparse
import hashlib
import os
import re
import stat
import uuid
from pathlib import Path

TOOL = Path(__file__).absolute()
APP = TOOL.parents[2]
DESK = APP / "Production/Desk"
VERSION = "1.3.0"
BACKUPS = "Work/Desk/skill-upgrades"
START = "Production/Start.md"
SKILLS = ".agents/skills/"
PAIR = ("SKILL.md", "agents/openai.yaml")
CORE = ("producer-develop", "producer-discuss", "producer-handoff",
        "producer-proposal", "producer-prototype", "producer-workbench")
ART = ("art-pipeline", "art-concept", "art-tripo", "art-blender", "art-review")
HELP = "producer-help"
HELP_DIRS = (SKILLS + HELP, SKILLS + HELP + "/agents")

# 整组指纹来自原发行包的 starter 目录。混用不同版本的文件不会命中。
LEGACY = {
    "aa39b60b93c2c976fe0410d7724da358990acf882ef14765a7da0e22d74a55dd": "1.0.0",
    "36b90427f4f8073fe49eff9e9650319bd9bc8cd2c86fe454aa1c372c034d47b5": "1.1.0",
    "1098182b26d51572eb1bb125a4c9140549d3d24f1939a748bd7ae11c7ad739a2": "1.2.0",
    "75a71fa8ab87f4d929833f9b5167fd64814366f58e1cee44b415fb701602c128": "1.2.1",
}
LEGACY_ART = "d33427a158f2e99d3e5f3380e1ad56b38a3add5b6b5876717a93a038d1b18040"
LEGACY_START = {"9cfbb79c54cec7f921b7d4dd0d90aafefd79914027db1018556f7266f5f3ebb5",
                "eebf7e15009116262079b76952834e57ec292a9b26d5ad1382302efd1fe00729"}


def paths(skills):
    return {f"{SKILLS}{key}/{part}" for key in skills for part in PAIR}


PRODUCER = paths((*CORE, HELP))
ART_FILES = paths(ART)
ALLOWED = PRODUCER | ART_FILES | {START}
MODULES = ("__init__", "common", "projects")

# 先排除加载路径中的联接和链接。只加载随工具安装的服务，绝不从项目导入。
try:
    for path in (*reversed(TOOL.parents), TOOL, DESK, DESK / "service",
                 *(DESK / f"service/{name}.py" for name in MODULES)):
        info = path.lstat()
        if (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
                or not (stat.S_ISDIR(info.st_mode) or stat.S_ISREG(info.st_mode) and info.st_nlink == 1)):
            sys.exit("工作台组件含链接或非常规文件，请先核验安装。")
    sys.path.insert(0, str(DESK))
    from service.common import decode, encode, local, read_json, require, writer
    from service.projects import checked_path, current, writing
except (OSError, ImportError, SyntaxError):
    sys.exit(f"缺少 {VERSION} 组件，请核验工作台安装。")


def digest(data):
    return None if data is None else hashlib.sha256(data).hexdigest()


def read(root, name):
    path = local(root, name)
    if not path.exists():
        return None
    require(path.is_file(), f"文件位置被目录占用，{name}")
    return path.read_bytes()


def source():
    """安装版核对本机收据与英文菜单来源。发行源码须在同一版本目录内。"""
    home = checked_path(APP.parent)
    receipt = local(home, ".workbench-install.json")
    hashes = None
    if receipt.exists():
        info = read_json(receipt)
        require(isinstance(info, dict) and info.get("product") == "GameProducerWorkbench"
                and type(info.get("schema")) is int and info["schema"] == 1 and info.get("version") == VERSION
                and isinstance(info.get("files"), dict) and type(info.get("sandbox", False)) is bool,
                f"工作台安装记录或版本不符，请核验 {VERSION}")
        hashes = info["files"]
        profile = home.parent.parent / "UserProfile" if info.get("sandbox") else Path.home()
        skills = local(checked_path(profile), ".agents")
    else:
        require((read(home, "VERSION") or b"").strip() == VERSION.encode(),
                f"需要 {VERSION} 的完整安装或发行源码")
        skills = home

    def verified(root, name):
        data = read(root, name)
        require(data and (hashes is None or hashes.get(name) == digest(data)),
                f"工作台安装文件缺失或校验失败，{name}")
        return data

    verified(home, "App/Production/Tools/UpdateSkills.py")
    for name in MODULES:
        verified(home, f"App/Production/Desk/service/{name}.py")
    for part in PAIR:
        verified(skills, f"skills/producer-ask/{part}")
    files = {name: verified(home, "App/Production/Desk/starter/" + name)
             for name in paths(CORE + ART) | {START}}
    return files | dict.fromkeys(paths((HELP,)))


def snapshot(root):
    require(not local(root, SKILLS + "producer-ask").exists(), "项目内已有 producer-ask，与用户级技能冲突")
    for key in (*CORE, *ART, HELP):
        for suffix, names in (("", {"SKILL.md", "agents"}), ("/agents", {"openai.yaml"})):
            folder = local(root, SKILLS + key + suffix)
            require(not folder.exists() or folder.is_dir() and all(p.name in names for p in folder.iterdir()),
                    f"技能目录含定制内容或冲突，{key}{suffix}")
    return {name: read(root, name) for name in ALLOWED}


def fingerprint(files, names):
    return digest("".join(f"{name} {digest(files[name])}\n" for name in sorted(names)).encode())


def plan(before, target):
    """1.0 可以未启用美术，也可以通过 EnableArt 单独装入整套新旧美术技能。"""
    version = LEGACY.get(fingerprint(before, PRODUCER))
    if not version:
        require(all(before[n] == target[n] for n in PRODUCER),
                "producer 技能缺失、定制或版本冲突，请核对原装技能及 producer-help")
        version = VERSION
    art = any(before[n] is not None for n in ART_FILES)
    if art:
        legacy = fingerprint(before, ART_FILES) == LEGACY_ART
        modern = all(before[n] == target[n] for n in ART_FILES)
        require((legacy and version != VERSION) or (modern and version in ("1.0.0", VERSION)),
                "art 技能缺失、定制或版本冲突，请先核对整套美术技能")
    else:
        require(version in ("1.0.0", VERSION), "缺少原版美术技能，请核对项目备份")
    eligible = PRODUCER | (ART_FILES if art else set())
    kept = []
    if digest(before[START]) in LEGACY_START:
        eligible.add(START)
    elif before[START] != target[START]:
        kept.append(START)
    changes = {n: (before[n], target[n]) for n in sorted(eligible) if before[n] != target[n]}
    return version, changes, kept


def save(path, data):
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def move(src, dst):
    """不覆盖预检后出现的新文件。"""
    if os.name == "nt":
        src.rename(dst)
    else:
        os.link(src, dst)
        src.unlink()


def stamps(changes):
    return {n: [digest(old), digest(new)] for n, (old, new) in changes.items()}


def backup(root, project, version, changes):
    record = dict(schema=1, version=VERSION, project=project.id, nonce=uuid.uuid4().hex,
                  fromVersion=version, changes=stamps(changes))
    raw = encode(record, indent=2)
    key = digest(raw)[:32]
    folder = local(root, f"{BACKUPS}/{key}")
    folder.mkdir(parents=True)
    save(local(folder, "manifest.json"), raw)
    return key


def restore_plan(root, project, target, before, key):
    require(re.fullmatch("[0-9a-f]{32}", key), "备份编号无效")
    folder = local(root, f"{BACKUPS}/{key}")
    raw = read(folder, "manifest.json")
    require(raw and digest(raw)[:32] == key and read(folder, "complete") == b"ok\n",
            "缺少完整备份或清单校验失败")
    record = decode(raw)
    require(isinstance(record, dict) and record.get("schema") == 1 and record.get("version") == VERSION
            and record.get("project") == project.id and isinstance(record.get("changes"), dict)
            and record["changes"] and record["changes"].keys() <= ALLOWED, "备份与当前项目或版本不符")
    marker = read(folder, "rolled-back")
    require(marker in (None, b"ok\n"), "回滚标记损坏")
    originals = before.copy()
    for i, name in enumerate(sorted(record["changes"])):
        old = read(folder, f"{i}.before")
        require(old and [digest(old), digest(target[name])] == record["changes"][name],
                f"备份或目标版本校验失败，{name}")
        require(before[name] == (old if marker else target[name]), f"项目文件已变化，拒绝回滚，{name}")
        originals[name] = old

    # 即使有人重写清单并重算编号，也必须能从整套原件推导出完全相同的更新。
    version, changes, kept = plan(originals, target)
    require(version == record.get("fromVersion") and stamps(changes) == record["changes"],
            "备份不是原装技能的完整更新")
    undo = {} if marker else {n: (new, old) for n, (old, new) in changes.items()}
    return version, undo, kept


def commit(root, project, target, before, changes, key, rollback):
    folder = local(root, f"{BACKUPS}/{key}")
    work = folder
    if rollback:
        work = local(folder, "restore-" + uuid.uuid4().hex)
        work.mkdir()
    for i, (_, data) in enumerate(changes.values()):
        if data is not None:
            save(local(work, f"{i}.new"), data)

    # 所有新文件先刷盘。逐件移动原件，出现失败时仅撤销本次成功的移动。
    moves, created = [], []
    try:
        update_help = paths((HELP,)) <= changes.keys()
        if rollback and update_help:
            for name in HELP_DIRS:
                folder_path = local(root, name)
                if not folder_path.exists():
                    folder_path.mkdir()
                    created.append(name)
        for i, (name, (old, new)) in enumerate(changes.items()):
            require(read(root, name) == old, f"操作期间文件已变化，{name}")
            path = local(root, name)
            if old is not None:
                saved = local(checked_path(work), f"{i}.before")
                move(path, saved)
                moves.append((saved, path, None))
                require(read(work, saved.name) == old, f"原件出现并发改动，{name}")
            if new is not None:
                stage = local(checked_path(work), f"{i}.new")
                move(stage, local(root, name))
                moves.append((path, stage, new))
        if not rollback and update_help:
            # 仅移除随旧入口腾空的两个目录。若中途出现新内容，rmdir 会失败并撤销本次移动。
            for name in reversed(HELP_DIRS):
                local(root, name).rmdir()
        expected = before | {n: new for n, (_, new) in changes.items()}
        require(current(root) == project and source() == target and snapshot(root) == expected,
                "写入后的项目身份、安装或技能不一致")
        save(local(checked_path(folder), "rolled-back" if rollback else "complete"), b"ok\n")
    except BaseException:
        unresolved = False
        for src, dst, expected in reversed(moves):
            try:
                checked_path(src)
                checked_path(dst)
                require(expected is None or src.read_bytes() == expected, "新文件已被修改")
                if dst.is_relative_to(root / SKILLS / HELP):
                    dst.parent.mkdir(parents=True, exist_ok=True)
                move(src, dst)
            except (OSError, ValueError):
                unresolved = True
        for name in reversed(created):
            try:
                local(root, name).rmdir()
            except (OSError, ValueError):
                unresolved = True
        if unresolved:
            raise ValueError(f"存在并发改动，请手工核对备份 {key}") from None
        raise


def run(args):
    root = checked_path(Path.cwd())
    require(not APP.is_relative_to(root) and not root.is_relative_to(APP), "工作台与项目目录不能重叠")
    project = current(root)
    target = source()
    before = snapshot(root)
    directory = local(root, BACKUPS)
    require(not directory.exists() or directory.is_dir(), "备份位置被文件占用")
    key = args.rollback
    rollback = key is not None
    proposal = restore_plan(root, project, target, before, key) if rollback else plan(before, target)
    version, changes, kept = proposal
    report = dict(project=project.json(), root=str(root), version=VERSION, fromVersion=version,
                  changes=list(changes), kept=kept)
    if not changes or not (args.apply or rollback):
        return dict(report, state="ready" if changes else "unchanged", backup=key)
    with writing(root) as locked, writer(root):
        require(project == locked and source() == target and snapshot(root) == before,
                "预检后项目或安装已变化，请重新运行 --check")
        if rollback:
            require(restore_plan(root, project, target, before, key) == proposal, "备份已变化")
        else:
            key = backup(root, project, version, changes)
        commit(root, project, target, before, changes, key, rollback)
    return dict(report, state="rolled-back" if rollback else "applied", backup=key)


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="只读核对当前项目的技能（默认）")
    mode.add_argument("--apply", action="store_true", help="备份并更新本项目的原装技能")
    mode.add_argument("--rollback", metavar="ID", help="按本项目的菜单备份编号恢复原件")
    try:
        sys.stdout.buffer.write(encode(run(parser.parse_args()), indent=2))
    except (OSError, ValueError, RuntimeError, OverflowError) as error:
        sys.exit(f"技能更新未完成，{error}")
    except KeyboardInterrupt:
        sys.exit(130)


if __name__ == "__main__":
    main()
