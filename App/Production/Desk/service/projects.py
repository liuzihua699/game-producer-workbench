"""项目自己的身份文件和本机索引。索引只存身份、根目录和归档状态。"""

import os
import re
import stat
import unicodedata
from contextlib import contextmanager
from dataclasses import asdict, dataclass
from pathlib import Path, PureWindowsPath

from .common import CATALOG, LEDGER, NUMBER, atomic, check_text, encode, file_lock, local, read_json, require

PROFILE = CATALOG + "project.json"
KEY = re.compile(r"[A-Z][A-Z0-9]{1,11}")
RESERVED = {"DIS", "DEC", "CHG", "MEM", "ITR"}
REQUIRED = (LEDGER, CATALOG + "roles.json", CATALOG + "maintenance.json", CATALOG + "participation.json")
DATA_DIRS = ("Production", ".agents", ".codex", "Work/Desk", "Proof", "QA/Reports", "QA/Trials")


def name_key(name):
    return unicodedata.normalize("NFKC", name).casefold()


@dataclass(frozen=True)
class Project:
    id: str
    key: str
    name: str

    @property
    def task(self):
        return re.compile(self.key + "-" + NUMBER)

    @property
    def role(self):
        return re.compile(r"producer|game_[a-z0-9_]+")

    def json(self):
        return asdict(self)


def identity(data):
    require(isinstance(data, dict) and data.keys() == {"id", "key", "name"}, "项目身份字段不完整")
    project = Project(**data)
    require(isinstance(project.id, str) and re.fullmatch("[a-f0-9]{32}", project.id), "项目 id 无效")
    require(isinstance(project.key, str) and KEY.fullmatch(project.key) and project.key not in RESERVED,
            "项目代号须为 2 到 12 位大写字母或数字，以字母开头，不能使用记录前缀")
    name = check_text(project.name, "项目名称", True)
    require(name == name.strip() and not re.search(r"[\t\r\n]", name), "项目名称不能换行或带首尾空白")
    return project


def absolute(value):
    """仅接受本机绝对路径。此步不探测磁盘，离线项目不会拖累索引解析。"""
    require(isinstance(value, (str, Path)) and str(value), "请提供绝对路径")
    path = Path(value)
    require(path.is_absolute() and path != Path(path.anchor) and not str(value).startswith(("\\\\", "//"))
            and all(not p.endswith((".", " ")) and not re.search(r'[<>:"|?*\x00-\x1f]', p)
                    and not PureWindowsPath(p).is_reserved() for p in path.parts[1:]),
            "请使用本机绝对路径，不允许盘符根目录、网络位置、设备名或上级路径")
    return path


def checked_path(value):
    path = absolute(value)
    # 不先 resolve，避免把一个联接悄悄变成另一个项目的主目录。
    current = Path(path.anchor)
    for part in path.parts[1:]:
        current /= part
        try:
            info = current.lstat()
        except FileNotFoundError:
            break
        require(not stat.S_ISLNK(info.st_mode)
                and not (getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT),
                "项目和索引路径不能经由链接或目录联接")
        require(stat.S_ISDIR(info.st_mode)
                or (current == path and stat.S_ISREG(info.st_mode) and info.st_nlink == 1),
                "路径包含非常规文件或硬链接")
    require(path.resolve() == path, "请提供真实目录，不能使用路径别名")
    return path


def index_path():
    if "PRODUCER_DESK_REGISTRY" in os.environ:
        return checked_path(os.environ["PRODUCER_DESK_REGISTRY"])
    home = os.environ.get("LOCALAPPDATA")
    require(home, "缺少 LOCALAPPDATA，无法定位本机项目索引")
    return checked_path(Path(home) / "GameProducerWorkbench/projects.json")


def validate_index(rows):
    require(isinstance(rows, list), "本机项目索引格式无效")
    ids, keys, names, paths = set(), set(), set(), set()
    for row in rows:
        require(isinstance(row, dict) and row.keys() == {"id", "key", "name", "root", "archived"}
                and type(row["archived"]) is bool, "本机索引中的项目信息不完整")
        project = indexed_identity(row)
        path = absolute(row["root"])
        for other in paths:
            if path in other.parents or other in path.parents:
                child, parent = (path, other) if other in path.parents else (other, path)
                require(not any(child.is_relative_to(parent / folder) for folder in DATA_DIRS),
                        "项目主目录不能放在其他项目的管理资料或证据目录中")
        for value, used, label in ((project.id, ids, "id"), (project.key, keys, "代号"),
                                   (name_key(project.name), names, "名称"), (path, paths, "目录")):
            require(value not in used, f"项目{label}重复，请用 list 核对原登记")
            used.add(value)
    return rows


def read_index():
    file = index_path()
    if not file.exists():
        return []
    data = read_json(file)
    require(isinstance(data, dict) and data.keys() == {"schema", "projects"}
            and type(data["schema"]) is int and data["schema"] == 1, "本机项目索引结构或版本无效")
    return validate_index(data["projects"])


def save_index(rows):
    atomic(index_path(), encode(dict(schema=1, projects=validate_index(rows)), indent=2))


def index_lock():
    path = index_path()
    return file_lock(checked_path(path.with_name(path.name + ".lock")))


def indexed_identity(row):
    return identity({k: row[k] for k in ("id", "key", "name")})


def lookup(rows, selector):
    row = next((r for r in rows if selector == r["id"] or selector.upper() == r["key"]), None)
    require(row is not None, "找不到此项目，请用 list 核对项目代号或 id")
    return row


def verify(row):
    root = checked_path(row["root"])
    require(root.is_dir(), "找不到项目目录，移动后请用 relink 重新关联")
    profile = local(root, PROFILE)
    require(profile.is_file(), "缺少项目身份文件 project.json，请从同一项目的备份恢复")
    project = identity(read_json(profile))
    require(project == indexed_identity(row), "项目身份与原登记不符，请核对目录和 project.json")
    require(local(root, "Production/Tasks").is_dir(), "缺少项目任务目录")
    for name in REQUIRED:
        require(local(root, name).is_file(), f"缺少项目资料 {name}，请从备份恢复")
    return project


def current(root):
    """业务命令必须在脚本所属的已登记主目录运行。"""
    require(Path.cwd() == root, "工作目录与项目不符，请在已登记主目录运行命令")
    require(index_path().is_file(), "缺少本机项目索引，请先用 init 或 register 登记项目")
    rows = read_index()
    row = next((r for r in rows if Path(r["root"]) == root), None)
    require(row is not None, "当前目录不是已登记的项目主目录，请核对副本、register 或 relink")
    require(not row["archived"], "此项目已归档，请先用 restore 恢复")
    return verify(row)


@contextmanager
def writing(root):
    """登记、归档、移动和两种业务写入串行复核身份。只读请求不创建锁。"""
    require(Path.cwd() == root, "工作目录与项目不符，请在已登记主目录运行写命令")
    require(index_path().is_file(), "缺少本机项目索引，请先核对登记")
    with index_lock():
        yield current(root)
