"""可信运行时内的只读多项目视图。任何项目目录都仅作为数据来源。"""

import hashlib
import re
from datetime import datetime
from pathlib import Path

from .common import CATALOG, LEDGER, encode, local, require
from .evidence import public
from .projects import lookup, read_index, verify
from .sources import STATUS
from .state import Desk, brief

INVALID = (ValueError, RuntimeError, OSError, OverflowError, TypeError, KeyError)
INACTIVE = re.compile(r"撤回|撤销|作废|废弃|取消|否决|未采纳|未采用|放弃|已替换|过期|待讨论|待确认|草案|待批准"
                      r"|withdrawn|cancelled|rejected|pending|draft", re.I)


def _summary(row):
    return dict(id=row["id"], key=row["key"], name=public(row["name"]), archived=row["archived"],
                available=False, error="", version="", stage="", updatedAt="", **dict.fromkeys(STATUS, 0))


def _counts(item, state):
    for task in state["tasks"]:
        if not task.get("maintenance"):
            item[task["status"]] += 1
    iterations = (r for r in state["records"] if r["kind"] == "iteration"
                  and not r["maintenance"] and not r["archived"] and not INACTIVE.search(r["state"]))
    latest = max(iterations, key=lambda r: (datetime.fromisoformat(r["createdAt"]), int(r["id"][4:])),
                 default=None)
    if latest:
        item.update(version=latest["version"], stage=latest["state"])
    item.update(available=True, updatedAt=state["updatedAt"])


def _view(selected, items, error, state=None):
    studio = dict(activeId=selected, projects=items, error=error)
    if state is None:
        name = next((r["name"] for r in items if r["id"] == selected), "")
        state = dict(project=name, revision="", updatedAt="", tasks=[], records=[], activity=[],
                     warnings=[], roles=[], participation=[])
    revision = hashlib.sha256(encode([state["revision"], studio])).hexdigest()
    return dict(state, studio=studio, revision=revision)


class Portfolio:
    """每个项目独占一份 Desk 及证据缓存。启动参数可用项目代号，业务详情必须用稳定 id。"""

    def __init__(self, root):
        # 命令行管理索引时使用 None。窗口传入的是程序根目录，不会随界面切换。
        self.root = root
        self._desks = {}
        self._bound = ""

    def _entries(self):
        rows = read_index()
        if self.root is None:
            return rows, ""
        own = next((r for r in rows if Path(r["root"]) == self.root), None)
        if own:
            self._bound = own["id"]
            return rows, self._bound
        # 安装目录没有项目数据。识别到未登记的游戏副本时，不允许其冒用主目录身份。
        require(not self._bound and not any(local(self.root, rel).exists() for rel in
                                            (CATALOG.rstrip("/"), "Production/Tasks", LEDGER)),
                "当前副本尚未登记，请核对主目录或重新关联")
        return rows, ""

    def _desk(self, row):
        require(not row["archived"], "项目已归档，请先恢复")
        project = verify(row)
        root = Path(row["root"])
        desk = self._desks.get(row["id"])
        if desk is None or desk.root != root or desk.project != project:
            desk = self._desks[row["id"]] = Desk(root, project)
        return desk

    def _selected(self, project_id):
        require(isinstance(project_id, str) and project_id, "请明确指定项目 id")
        rows, _ = self._entries()
        row = next((r for r in rows if r["id"] == project_id), None)
        require(row is not None, "未找到指定项目，请重新核对项目列表")
        return self._desk(row)

    def state(self, project_id="", had_history=False):
        require(isinstance(project_id, str) and type(had_history) is bool, "项目请求格式错误")
        try:
            rows, own = self._entries()
        except INVALID:
            return _view(project_id or self._bound, [], "本机索引或项目身份无效，请核对原登记")
        selected = next((r["id"] for r in rows if r["key"] == project_id.upper()), project_id or own)
        return self._state(rows, selected, had_history)

    def status(self, selector=None):
        """CLI 指定项目时在打开任何游戏资料之前先缩小范围。"""
        rows, selected = self._entries()
        if selector is not None:
            row = lookup(rows, selector)
            rows, selected = [row], row["id"]
        return self._state(rows, selected, False)["studio"]

    def _state(self, rows, selected, had_history):
        active, items = None, []
        for row in rows:
            item = _summary(row)
            items.append(item)
            if row["archived"]:
                item.update(error="项目已归档，请先恢复")
                continue
            try:
                desk = self._desk(row)
                if selected == row["id"] and had_history:
                    require(local(desk.root, LEDGER).is_file(), "已读取的登记簿暂时缺失")
                state = desk.state()
                _counts(item, state)
            except INVALID as error:
                # 绝不把项目路径、异常堆栈或其他游戏资料带到窗口。
                item.update(error="项目目录或资料缺失，请检查移动位置和文件"
                            if isinstance(error, FileNotFoundError)
                            else "项目身份或资料校验失败，请核对目录、任务与登记簿")
                continue
            if not selected:
                selected = row["id"]
            if row["id"] == selected:
                active = state
        available = {i["id"] for i in items if i["available"]}
        self._desks = {k: v for k, v in self._desks.items() if k in available}
        error = ""
        if active is None and (selected or items):
            error = next((r["error"] for r in items if r["id"] == selected),
                         "指定项目不在本机索引中" if selected else "暂无可用项目")
        return _view(selected, items, error, active)

    def brief(self, project_id, role, full=False):
        return brief(self._selected(project_id).state(), role, full=full)

    def preview(self, project_id, task_id, index):
        require(isinstance(task_id, str) and type(index) is int, "证据请求格式错误")
        return self._selected(project_id).preview(task_id, index)
