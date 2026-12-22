"""项目工作台的边界检查、UTF-8 读写和本地互斥。"""

import json
import os
import re
import stat
import tempfile
import time
from contextlib import contextmanager
from datetime import datetime
from functools import lru_cache
from pathlib import Path, PureWindowsPath

NUMBER = r"(?!(?:000)$)(?:[0-9]{3}|[1-9][0-9]{3,})"
LEDGER = "Production/Records/desk.json"
CATALOG = "Production/Desk/catalog/"
RUNTIME = "Work/Desk"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def check_text(value, label, required=False):
    require(isinstance(value, str) and (not required or value.strip()),
            f"{label} 需要{'非空' if required else ''}文字")
    require(not re.search(r"[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]", value),
            f"{label} 含无效字符")
    return value


def timestamp():
    return datetime.now().astimezone().isoformat(timespec="microseconds")


def check_timestamp(value):
    try:
        valid = isinstance(value, str) and datetime.fromisoformat(value).tzinfo is not None
    except ValueError:
        valid = False
    require(valid, "时间必须包含时区")


@lru_cache(maxsize=1024)
def _parts(rel):
    parts = rel.split("/")
    require(all(part and not part.endswith((" ", ".")) and not part.startswith(" ")
                and not re.search(r'[<>:"|?*\\~\x00-\x1f]', part)
                and not PureWindowsPath(part).is_reserved() for part in parts),
            "路径不在允许范围内")
    return parts


def local(root, rel, checked=None):
    """仅访问指定根目录下的普通路径。checked 只在一次文件变化检查内复用。"""
    current = root
    for part in _parts(rel):
        current = current / part
        if checked is not None and current in checked:
            continue
        try:
            info = current.lstat()
        except FileNotFoundError:
            continue
        require(not stat.S_ISLNK(info.st_mode)
                and not (getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT),
                "不允许使用符号链接或目录联接")
        require(stat.S_ISDIR(info.st_mode) or (stat.S_ISREG(info.st_mode) and info.st_nlink == 1),
                "不允许使用非常规文件或硬链接")
        if checked is not None:
            checked[current] = info
    return current


def _unique(pairs):
    value = dict(pairs)
    require(len(value) == len(pairs), "JSON 中存在重复字段")
    return value


def _invalid_number(_):
    raise ValueError("JSON 数字不合法")


def decode(data):
    return json.loads(data.decode("utf-8-sig"), object_pairs_hook=_unique,
                      parse_constant=_invalid_number)


def read_json(file):
    try:
        return decode(file.read_bytes())
    except (ValueError, RecursionError) as error:
        raise ValueError(f"{file.name} 不是有效的 UTF-8 JSON") from error


def encode(data, indent=None):
    return (json.dumps(data, ensure_ascii=False, allow_nan=False, indent=indent) + "\n").encode()


def atomic(file, data):
    """同目录写入并刷盘，最后一次替换使读者只看到完整版本。"""
    file.parent.mkdir(parents=True, exist_ok=True)
    stream = tempfile.NamedTemporaryFile(dir=file.parent, suffix=".tmp", delete=False)
    tmp = Path(stream.name)
    try:
        with stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        for attempt in range(25):
            try:
                tmp.replace(file)
                break
            except PermissionError:
                if attempt == 24:
                    raise
                time.sleep(0.04)
    finally:
        tmp.unlink(missing_ok=True)


@contextmanager
def writer(root):
    with file_lock(local(root, RUNTIME + "/records.lock")):
        yield


@contextmanager
def file_lock(path):
    """操作系统级锁随进程结束释放。锁文件不承载数据，不应在服务运行时清除。"""
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a+b") as lock:
        lock.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                deadline = time.monotonic() + 10
                while True:
                    try:
                        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
                        break
                    except PermissionError:
                        if time.monotonic() >= deadline:
                            raise
                        time.sleep(0.04)
            else:
                import fcntl
                fcntl.flock(lock, fcntl.LOCK_EX)
        except OSError as error:
            raise ValueError("登记簿忙，请稍后重试") from error
        yield
