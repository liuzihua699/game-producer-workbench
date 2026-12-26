"""制作人工作台内嵌只读通道。一个进程只服务一个项目，不接受脚本或项目路径。"""

import hashlib
import json
import os
import stat
import sys
from datetime import datetime
from itertools import islice
from pathlib import Path

# 工序号最大为 1_000_000_000 + 10_000_000 * 100 + 99。草稿另用一段 int32。
DRAFT = 2_000_001_000
MAX_BYTES = 32 * 1024 * 1024
IMAGES = {".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".webp": "image/webp"}


def _references(task):
    """已登记原件始终交由原来的证据通道处理。历史稿只允许显示当时留存的内容。"""
    current = {path.casefold() for path in task.get("evidence", [])}
    history = {}
    for event in task["history"]:
        paths, digests = event.get("evidence"), event.get("sha256")
        if isinstance(paths, list):
            for i, path in enumerate(paths):
                if isinstance(path, str):
                    digest = digests[i] if isinstance(digests, list) and i < len(digests) else ""
                    history.setdefault(path.casefold(), set()).add(str(digest))
    for stage in task.get("artFlow", {}).get("stages", []):
        current.update(item["path"].casefold() for item in stage["evidence"])
        for event in stage["history"]:
            for item in event.get("evidence", []):
                history.setdefault(item["path"].casefold(), set()).add(item["sha256"])
    return current, history


def _stamp(info):
    return info.st_size, info.st_mtime_ns, info.st_ctime_ns, info.st_ino


def _image(root, rel, stamp):
    from service.common import local, require

    # 缓存只用于减少轮询时的读取开销。预览时重新检查每一级目录和实际返回的字节。
    path = local(root, rel)
    mime = IMAGES[path.suffix.lower()]
    with path.open("rb") as stream:
        # Python 3.12 在 Windows 上对路径和文件描述符的 ctime 定义不同。
        size, modified, _, inode = stamp
        opened = os.fstat(stream.fileno())
        require(opened.st_nlink == 1 and (opened.st_size, opened.st_mtime_ns, opened.st_ino)
                == (size, modified, inode), "图片正在更新")
        data = stream.read(size + 1)
    require(len(data) == stamp[0] and _stamp(local(root, rel).lstat()) == stamp, "图片正在更新")
    valid = ((mime == "image/png" and data.startswith(b"\x89PNG\r\n\x1a\n"))
             or (mime == "image/jpeg" and data.startswith(b"\xff\xd8\xff"))
             or (mime == "image/webp" and data.startswith(b"RIFF") and data[8:12] == b"WEBP"))
    return mime, data, hashlib.sha256(data).hexdigest() if valid else ""


class Drafts:
    """仅为当前窗口补充制作中的原件。既不改动 Desk 快照，也不改动任务的送审记录。"""

    def __init__(self):
        self.cache = {}
        self.tasks = None
        self.previews = {}

    def _files(self, root, scopes):
        from service.artflow import MODELS, _text
        from service.common import local

        # 部分技术美术任务在独立的验收目录输出实机或 Blender 对照图。
        # 只补充同一美术任务明确列出的报告子目录，不扫描整个 QA 或项目。
        pending = [p for p in scopes if isinstance(p, str) and p.partition("/")[0].casefold() in ("art", "proof")]
        if pending:
            pending[:0] = [p for p in scopes if isinstance(p, str)
                           and p.casefold().startswith(("qa/reports/", "production/reports/"))]
        seen = set()
        while pending and self.remaining > 0:
            rel = pending.pop()
            key = rel.casefold()
            if key in seen or any(p.startswith(".") for p in rel.split("/")):
                continue
            self.remaining -= 1
            seen.add(key)
            try:
                _text(rel, "美术文件")
                path = local(root, rel, self.checked)
                info = self.checked.get(path)
                if info is None or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_HIDDEN:
                    continue
                if stat.S_ISDIR(info.st_mode):
                    with os.scandir(path) as entries:
                        room = max(0, self.remaining - len(pending))
                        children = [rel + "/" + p.name for p in islice(entries, room)]
                    pending.extend(sorted(children, reverse=True))
                elif info.st_size > 0 and (path.suffix.lower() in IMAGES or path.suffix.lower() in MODELS):
                    yield key, rel, path.suffix.lower(), info
            except (OSError, ValueError):
                continue

    def _rows(self, root, task):
        from service.common import encode

        current, history = _references(task)
        rows = []
        for key, rel, ext, info in self._files(root, task.get("scope", [])):
            if key in current:
                continue
            try:
                at = datetime.fromtimestamp(info.st_mtime).astimezone().isoformat()
                if ext not in IMAGES:
                    if key not in history:
                        rows.append(dict(path=rel, at=at, sha256="", previewIndex=-1, status="info"))
                    continue
                if info.st_size > MAX_BYTES:
                    continue
                stamp = _stamp(info)
                cache_key = (root, rel, stamp)
                digest = self.cache.get(cache_key)
                if digest is None:
                    # 大项目分多轮计算首次摘要，优先保证项目状态和用户点击的响应。
                    if self.budget < info.st_size:
                        continue
                    self.budget -= info.st_size
                    _, _, digest = _image(root, rel, stamp)
                    self.cache[cache_key] = digest
                self.keep[cache_key] = digest
                if not digest or (key in history and history[key] != {digest}):
                    continue
                # 文件增删不应使另一个原件占用旧稿的编号。重启读取器时也可按同一规则重建。
                token = hashlib.sha256(encode([task["id"], rel, digest])).digest()
                count = 2**31 - DRAFT
                index = DRAFT + int.from_bytes(token[:4]) % count
                while (task["id"], index) in self.previews:
                    index = DRAFT + (index - DRAFT + 1) % count
                self.previews[task["id"], index] = rel, stamp, digest
                row = dict(path=rel, at=at, sha256=digest, previewIndex=index, status="ok")
                if key in history:
                    row["historical"] = True
                rows.append(row)
            except (OSError, ValueError, OverflowError):
                continue
        return sorted(rows, key=lambda row: (row["at"], row["path"]), reverse=True)

    def state(self, desk, view):
        from service.common import encode

        self.tasks = None
        self.previews = {}
        self.checked, self.keep = {}, {}
        self.remaining, self.budget = 16_384, 128 * 1024 * 1024
        added = [self._rows(desk.root, task) for task in view["tasks"]]
        self.cache, self.keep, self.checked = self.keep, {}, {}
        self.tasks = view["tasks"]
        result = dict(view, tasks=[dict(task, artDrafts=rows) for task, rows in zip(self.tasks, added)])
        if self.remaining == 0:
            result["warnings"] = [*view["warnings"], "美术目录较大，仅列出本次检查范围内的文件。"]
        result["revision"] = hashlib.sha256(encode([view["revision"], added, self.remaining == 0])).hexdigest()
        return result

    def preview(self, desk, task, index):
        from service.common import require

        view = desk.state()
        if self.tasks is not view["tasks"]:
            self.state(desk, view)
        item = self.previews.get((task, index))
        require(item, "过程稿已变化，请重新选择图片。")
        rel, stamp, expected = item
        mime, data, digest = _image(desk.root, rel, stamp)
        if digest != expected:
            # 部分导出器会恢复旧时间戳，下次刷新必须重算此文件。
            self.cache.pop((desk.root, rel, stamp), None)
            raise ValueError("过程稿已变化，请重新选择图片。")
        return mime, data


def send(fields, data=b""):
    header = json.dumps(fields, ensure_ascii=False, allow_nan=False).encode()
    stream = sys.stdout.buffer
    stream.write(len(header).to_bytes(4, "little"))
    stream.write(header)
    if data:
        stream.write(data)
    stream.flush()


def runtime():
    if sys.version_info[:2] != (3, 12):
        raise ImportError
    # 宿主只传入应用目录。已登记的游戏目录仅作为数据，
    # 不得用作 Python 模块搜索路径或进程工作目录。
    root = Path(sys.argv[1])
    package = root / "Production/Desk/service"
    if not root.is_absolute() or not (package / "portfolio.py").is_file():
        raise ImportError
    if any(p.is_symlink() or p.is_junction() for p in (package, *package.parents, *package.glob("*.py"))):
        raise ImportError
    sys.path.append(str(package.parent))
    from service.evidence import public
    from service.portfolio import Portfolio
    return Portfolio(root), public


def main():
    try:
        hub, public = runtime()
    except (ImportError, OSError, SyntaxError, ValueError):
        send({"error": "请检查 Python 3.12 和安装目录中的 App/Production/Desk/service 文件。"})
        return

    bound = ""
    drafts = Drafts()
    for line in sys.stdin.buffer:
        try:
            request = json.loads(line)
            op = request["op"]
            project = request.get("projectId", bound if "__file__" in globals() else "")
            if not isinstance(project, str) or (bound and project != bound):
                raise ValueError("项目已切换，请重新打开当前资料。")
            if op == "state":
                view = hub.state(project, request.get("hadHistory", False))
                active = view["studio"]["activeId"]
                if bound and bound != active:
                    raise ValueError("项目标识已变化，请从项目栏重新选择。")
                bound = active
                if active and not view["studio"]["error"]:
                    # 仅使用本轮通过项目身份检查的 Desk。
                    view = drafts.state(hub._desks[active], view)
                send({} if request.get("revision") == view["revision"] else {"state": view})
                continue
            if op not in ("brief", "proof"):
                raise ValueError("不支持的读取请求。")
            # 直接从命令行调用时，可以省略项目标识。
            # 内嵌客户端（-c）始终提供稳定的项目 ID，工作进程重启后也一样。
            # 请求详情时，项目 ID 不得为空。
            if "__file__" in globals() and "projectId" not in request:
                project = bound or hub.state("", False)["studio"]["activeId"]
            if not project:
                raise ValueError("请选择可用的项目。")
            bound = project
            if op == "brief":
                text = hub.brief(project, request["role"], request["full"])
                send({"projectId": project, "text": text})
            else:
                task, index = request["task"], request["index"]
                if isinstance(task, str) and type(index) is int and index >= DRAFT:
                    mime, data = drafts.preview(hub._selected(project), task, index)
                else:
                    mime, data = hub.preview(project, task, index)
                send({"projectId": project, "mime": mime, "length": len(data)}, data)
        except UnicodeError:
            send({"error": "资料编码无效，请检查 UTF-8 文件。"})
        except ValueError as error:
            send({"error": public(str(error))})
        except OSError:
            send({"error": "无法读取本机资料，请检查文件是否完整且可读。"})
        except (KeyError, TypeError, OverflowError, RecursionError):
            send({"error": "项目资料结构异常，请核对原件。"})


if __name__ == "__main__":
    try:
        main()
    except BrokenPipeError:
        pass
