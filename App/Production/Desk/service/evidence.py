"""只预览受信目录内当前任务引用的交付证据。"""

import hashlib
import re
from pathlib import PurePosixPath

from .common import local, require

TYPES = {**dict.fromkeys((".txt", ".md", ".log", ".csv", ".json", ".steps"),
                         "text/plain; charset=utf-8"),
         ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg",
         ".webp": "image/webp"}
FOLDERS = ("Production/Reports/", "QA/Trials/", "QA/Reports/", "Proof/")
# 隐藏日志中常见的使用者目录和意外粘贴的凭据。
_PRIVATE = re.compile(
    r"(?i)(?:[A-Z]:[/\\]+Users|/Users|/home)[/\\]+[^\\/\r\n,，。<>\"']+|"
    r"\b(?:sk-[\w-]{16,}|gh[pousr]_[A-Za-z0-9_]{16,})\b|"
    r"\b(?:api[_-]?key|access[_-]?token|password|secret)\b[\"' \t]*[:=][\"' \t]*[^,\r\n\"' \t]+|"
    r"\bBearer\s+[\w.~-]{12,}", re.ASCII)


def public(value):
    if isinstance(value, str):
        return _PRIVATE.sub("[已隐藏]", value)
    if isinstance(value, dict):
        return {k: public(v) for k, v in value.items()}
    if isinstance(value, list):
        return [public(v) for v in value]
    return value


def proof_path(root, rel, checked=None):
    suffix = PurePosixPath(rel).suffix.lower()
    require(rel.startswith(FOLDERS) and suffix in TYPES
            and not any(p.startswith(".") for p in rel.split("/")), "不支持该证据路径")
    return local(root, rel, checked)


def expected(task, index):
    hashes = task.get("sha256", [])
    return hashes[index] if index < len(hashes) else ""


def inspect(root, task, signature, cache, *, locator=proof_path):
    statuses = []
    for index, rel in enumerate(task.get("evidence", [])):
        try:
            stamp = signature[rel]
            if not stamp:
                statuses.append("missing")
                continue
            if not stamp[0]:
                statuses.append("changed")
                continue
            if cache.get(rel, (None,))[0] != stamp:
                with locator(root, rel).open("rb") as stream:
                    cache[rel] = stamp, hashlib.file_digest(stream, "sha256").hexdigest()
            actual = cache[rel][1]
            statuses.append("ok" if actual == expected(task, index) else "changed")
        except (OSError, ValueError):
            statuses.append("missing")
    task["evidenceStatus"] = statuses


def preview(root, task, index):
    require(0 <= index < len(task.get("evidence", [])), "无对应证据")
    path = proof_path(root, task["evidence"][index])
    # 必须对实际返回的同一份字节进行校验，禁止用上次状态缓存授权。
    data = path.read_bytes()
    require(data and hashlib.sha256(data).hexdigest() == expected(task, index), "证据校验失败")
    media = TYPES[path.suffix.lower()]
    if media.startswith("text/"):
        text = data.decode("utf-8-sig")
        require("\0" not in text, "不支持二进制内容")
        data = public(text).encode()
    else:
        valid = ((media == "image/png" and data.startswith(b"\x89PNG\r\n\x1a\n"))
                 or (media == "image/jpeg" and data.startswith(b"\xff\xd8\xff"))
                 or (media == "image/webp" and data.startswith(b"RIFF") and data[8:12] == b"WEBP"))
        require(valid, "图像格式不匹配")
    return media, data
