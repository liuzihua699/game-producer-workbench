"""本地制作看板。任务 JSON 是唯一数据源。"""
import argparse
import hashlib
import json
import re
import sys
import unicodedata
from contextlib import contextmanager, nullcontext
from datetime import datetime
from html import escape
from pathlib import Path, PureWindowsPath
from urllib.parse import quote


ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Production/Desk"))
try:
    from service.common import atomic, local, read_json, require, writer
    from service.projects import current, writing
    from service.registry import inputs
except (ImportError, SyntaxError):
    sys.exit("工作台组件缺失或无效，请核对 Production/Desk/service 和 Python 3.12")

TASKS = ROOT / "Production" / "Tasks"
BOARD = ROOT / "Production" / "Board.html"
LABEL = {"active": "进行中", "review": "待复核", "blocked": "已阻塞",
         "queued": "待派单", "done": "已完成", "cancelled": "已取消"}
HELD = {"active", "review"}
# 来源状态、目标状态、历史条目必须携带的字段。恢复时回到阻塞前的状态。
FLOW = {
    "new": ({None}, "queued", ()),
    "start": ({"queued"}, "active", ()),
    "review": ({"active"}, "review", ("changes", "evidence", "sha256", "risk")),
    "approve": ({"review"}, "done", ("reviewer", "verdict")),
    "rework": ({"review"}, "active", ("reviewer", "verdict")),
    "block": ({"queued", "active", "review"}, "blocked", ("reason",)),
    "resume": ({"blocked"}, None, ()),
    "cancel": ({"queued", "active", "review", "blocked"}, "cancelled", ("reason",)),
}


@contextmanager
def workspace(edit):
    with writing(ROOT) if edit else nullcontext(current(ROOT)) as info:
        if edit:
            inputs(ROOT, info)
        yield info.key, info.name


def number(key):
    return int(key.split("-")[1])


def clean(value, field):
    require(isinstance(value, str) and value.strip(), f"{field} 不能为空")
    require(not any(unicodedata.category(c) in ("Cc", "Cf", "Cs") and c not in "\n\t"
                    for c in value), f"{field} 含控制字符")
    return value.strip()


def identity(name):
    return "".join(unicodedata.normalize("NFKC", name).casefold().split())


def relative(value):
    """按 Windows 语义拒绝越界路径、设备名、流、通配符和重解析别名。"""
    path = clean(value, "路径").replace("\\", "/").rstrip("/")
    require(value == value.strip(), f"路径首尾不能有空白：{value!r}")
    parts = path.split("/")
    require(all(p and not p.endswith((" ", ".")) and not re.search(r'[<>:"|?*\x00-\x1f]', p)
                and not PureWindowsPath(p).is_reserved() for p in parts),
            f"请用项目内相对路径，不允许绝对路径、点段、通配符或设备名：{value}")
    require(parts[0].casefold() != ".git", "不能操作 .git")
    resolved = local(ROOT, path).resolve()
    require(resolved.is_relative_to(ROOT) and
            resolved.relative_to(ROOT).as_posix().casefold() == path.casefold(),
            f"路径越界或经由链接/别名：{path}")
    return path


def overlaps(left, right):
    a, b = left.casefold() + "/", right.casefold() + "/"
    return a.startswith(b) or b.startswith(a)


def work_path(value):
    path = relative(value)
    for reserved in ("Production/Tasks", "Production/Board.html"):
        require(not overlaps(path, reserved), f"{reserved} 由制作人脚本维护，请另选具体路径")
    return path


def items(values, field, convert):
    require(isinstance(values, list) and values, f"{field} 至少一项")
    return list(dict.fromkeys(convert(v) for v in values))


def resource(value):
    name = unicodedata.normalize("NFKC", clean(value, "资源")).casefold()
    require(re.fullmatch(r"[\w-]+", name), f"资源名只用文字、数字、下划线或连字符：{name}")
    return name


def digest(path):
    file = ROOT / relative(path)
    require(file.is_file() and file.stat().st_size, f"证据必须是已存在的非空文件：{path}")
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_files(task):
    for path, expected in zip(task["evidence"], task["sha256"], strict=True):
        require(digest(path) == expected, f"证据内容已改变：{path}")


def project(source, prefix):
    """重放事件，再核对落盘的当前状态，避免手改状态跳过复核。"""
    require(isinstance(source, dict), "任务必须是 JSON 对象")
    task = {k: clean(source.get(k), k) for k in ("id", "title", "milestone", "owner", "goal")}
    require(re.fullmatch(prefix + r"-(?:[0-9]{3}|[1-9][0-9]{3,})", task["id"])
            and task["id"] != prefix + "-000", f"编号应为 {prefix}-001、{prefix}-002 …")
    if "maintenance" in source:
        require(type(source["maintenance"]) is bool, "maintenance 必须是布尔值")
        task["maintenance"] = source["maintenance"]
    task["scope"] = items(source.get("scope"), "scope", work_path)
    task["accept"] = items(source.get("accept"), "accept", lambda x: clean(x, "验收条件"))
    task["resources"] = [] if source.get("resources") == [] else items(
        source.get("resources"), "resources", resource)
    task.update(status=None, changes="", evidence=[], sha256=[], risk="", reviewer="",
                verdict="", reason="", history=[])
    history = source.get("history")
    require(isinstance(history, list) and history, "缺少流转记录")
    back = None
    for event in history:
        require(isinstance(event, dict), "无效的流转记录")
        action = clean(event.get("action"), "action")
        require(action in FLOW, f"未知操作 {action}")
        allowed, target, fields = FLOW[action]
        before = task["status"]
        require(before in allowed, f"{task['id']} 当前为 {before}，不能执行 {action}")
        require(set(event) == {"at", "action", *fields}, f"{action} 字段有误")
        at = clean(event["at"], "at")
        require(datetime.fromisoformat(at).tzinfo, "时间必须包含时区")
        row = {"at": at, "action": action}
        for key in fields:
            if key == "evidence":
                row[key] = items(event[key], key, work_path)
            elif key == "sha256":
                hashes = event[key]
                require(isinstance(hashes, list) and len(hashes) == len(row["evidence"])
                        and all(isinstance(h, str) and re.fullmatch("[0-9a-f]{64}", h)
                                for h in hashes), "证据摘要无效")
                row[key] = hashes
            else:
                row[key] = clean(event[key], key)
            task[key] = row[key]
        if action == "review":
            task.update(reviewer="", verdict="")
        if action in ("approve", "rework"):
            require(identity(task["reviewer"]) != identity(task["owner"]), "主责不能自审")
        if action == "block":
            back = before
        if action == "resume":
            task["reason"] = ""
        task["status"] = target or back
        task["history"].append(row)
    return task


def conflict(task, tasks):
    for other in tasks.values():
        if other["id"] == task["id"] or other["status"] not in HELD:
            continue
        for path in task["scope"]:
            if any(overlaps(path, scope) for scope in other["scope"]):
                return f"{other['id']} 占用写入范围 {path}"
        common = set(task["resources"]).intersection(other["resources"])
        if common:
            return f"{other['id']} 占用资源 {', '.join(sorted(common))}"
    return ""


def available(task, tasks):
    message = conflict(task, tasks)
    require(not message, f"{task['id']} 无法并行，{message}")


def read_tasks(prefix):
    tasks = {}
    for file in TASKS.iterdir():
        if file.suffix.casefold() != ".json":
            continue
        try:
            relative(file.relative_to(ROOT).as_posix())
            raw = read_json(file)
            task = project(raw, prefix)
            require(task == raw, "任务字段或当前状态与流转记录不一致")
            require(file.name == task["id"] + ".json", "文件名和任务编号不一致")
            if task["status"] in HELD:
                available(task, tasks)
            tasks[task["id"]] = task
        except (OSError, ValueError) as error:
            raise ValueError(f"{file.name}：{error}") from error
    return dict(sorted(tasks.items(), key=lambda pair: number(pair[0])))


def change(args, tasks, prefix):
    action = args.command
    row = {"at": datetime.now().astimezone().isoformat(timespec="seconds"), "action": action}
    if action == "new":
        n = max(map(number, tasks), default=0) + 1
        key = args.id or f"{prefix}-{n:03d}"
        require(key not in tasks, f"{key} 已存在")
        raw = dict(id=key, title=args.title, milestone=args.milestone, owner=args.owner,
                   goal=args.goal, scope=args.scope, accept=args.accept,
                   resources=args.resource, history=[])
        if args.maintenance:
            raw["maintenance"] = True
    else:
        require(args.id in tasks, f"找不到任务 {args.id}")
        raw = tasks[args.id]
    for field in FLOW[action][2]:
        if field == "evidence":
            row[field] = items(args.evidence, field, work_path)
        elif field == "sha256":
            row[field] = [digest(path) for path in row["evidence"]]
        else:
            row[field] = getattr(args, field)
    task = project({**raw, "history": [*raw["history"], row]}, prefix)
    if task["status"] in HELD:
        available(task, tasks)
    if action == "approve":
        check_files(task)
    path = TASKS / f"{task['id']}.json"
    require(action != "new" or not path.exists(), f"{task['id']} 已存在")
    atomic(path, (json.dumps(task, ensure_ascii=False, indent=2) + "\n").encode())
    tasks[task["id"]] = task
    print(f"{task['id']}  {task['status']}  {task['title']}")
    if action == "resume" and task["status"] == "review":
        try:
            check_files(task)
        except (OSError, ValueError) as error:
            print(f"注意：{error}。请用 rework 退回修改后重新送审。", file=sys.stderr)


def next_task(tasks):
    for t in tasks.values():
        if t["status"] == "queued" and not conflict(t, tasks):
            return f"{t['id']} · {t['title']} · {t['owner']}"
    return "当前没有可直接开工的待派任务"


def note(t, tasks):
    if t["status"] == "queued":
        return conflict(t, tasks)
    if t["reason"]:
        return t["reason"]
    if t["status"] == "active" and t["verdict"]:
        return f"退回修改 · {t['verdict']}"
    return ""


def status(tasks):
    print("下一项  " + next_task(tasks))
    for state, label in LABEL.items():
        group = [t for t in tasks.values() if t["status"] == state]
        print(f"\n{label} ({state})  {len(group)}")
        for t in group:
            print(f"  {t['id']}  {t['milestone']}  {t['owner']}  {t['title']}")
            if info := note(t, tasks):
                print("    " + info)


def evidence_link(path):
    if Path(path).suffix.casefold() in {".md", ".txt", ".log", ".json", ".pdf", ".png",
                                       ".jpg", ".jpeg", ".webp", ".mp4", ".wav"}:
        return f'<a href="../{quote(path)}" target="_blank" rel="noopener">{escape(path)}</a>'
    return escape(path)


def card(t, tasks):
    info = note(t, tasks)
    title = escape(t["title"])
    meta = " · ".join(escape(t[k]) for k in ("id", "milestone", "owner"))
    body = f'<article id="{t["id"]}"><small>{meta}</small><h3>{title}</h3><p>{escape(t["goal"])}</p>'
    if info:
        body += f'<p class="warning">{escape(info)}</p>'
    if t["evidence"]:
        label = "证据" if t["status"] in ("review", "done") else "上次送审"
        body += f'<p><b>{label}</b> ' + " · ".join(map(evidence_link, t["evidence"])) + "</p>"
    if t["reviewer"] and t["status"] == "done":
        body += f'<p><b>复核</b> {escape(t["reviewer"])} · {escape(t["verdict"])}</p>'
    body += "<details><summary>范围、验收与记录</summary>"
    for title, field in (("允许写入", "scope"), ("共享资源", "resources"), ("验收条件", "accept"),
                         ("变更", "changes"), ("剩余风险", "risk")):
        value = t[field]
        if value:
            text = "\n".join(value) if isinstance(value, list) else value
            body += f"<p><b>{title}</b><br>{escape(text)}</p>"
    body += f'<small>最近操作 · {escape(t["history"][-1]["at"])}</small>'
    return body + "</details></article>"


def render(tasks, name):
    html = """<!doctype html>
<html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'">
<title>制作看板 · {project}</title>
<style>
*{box-sizing:border-box}body{margin:auto;padding:clamp(16px,3vw,44px);max-width:1400px;background:#091827;color:#f1f4f6;
font:15px/1.65 "Microsoft YaHei",sans-serif;overflow-wrap:anywhere}
h1,h2,h3,p{margin:0 0 .5em}h2{font-size:1.12em;margin-top:1.3em}h3{font-size:1.2em;margin-top:.35em}
p{white-space:pre-wrap;color:#d1dce7}small,footer{color:#a3bdd0}header small{letter-spacing:.2em}
strong,b{color:#efc587}header p{background:#15314a;border-left:3px solid #efc587;padding:12px 16px}
nav{display:flex;gap:8px 24px;flex-wrap:wrap;margin-top:16px}nav a{text-decoration:none}
nav span{color:#96adbe}section{scroll-margin-top:1em}
.grid{display:grid;gap:16px;align-items:start;grid-template-columns:repeat(auto-fill,minmax(min(335px,100%),1fr))}
article{background:#12273a;padding:16px;border:1px solid #274359;border-radius:8px}
#blocked article{border-color:#b67563}#review article{border-color:#be975e}
.warning{color:#ffa997}summary,a{cursor:pointer;color:#8cdedb}summary{margin:8px 0}
details{border-top:1px solid #274359;margin-top:.75em;font-size:.93em}
footer{margin:2em 0}a:hover,summary:hover{color:white}
</style><header><small>{project}</small><h1>制作看板</h1>""".replace("{project}", escape(name))
    html += f"<p><strong>下一项</strong>　{escape(next_task(tasks))}</p></header><nav>"
    sections = []
    for state, label in LABEL.items():
        group = [t for t in tasks.values() if t["status"] == state]
        if not group:
            html += f"<span>{label} 0</span>"
            continue
        html += f'<a href="#{state}">{label} {len(group)}</a>'
        if state in ("done", "cancelled"):
            group.reverse()
        cards = "".join(card(t, tasks) for t in group)
        sections.append(f'<section id="{state}"><h2>{label}</h2><div class="grid">{cards}</div></section>')
    html += "</nav><main>" + "".join(sections) + "</main>"
    return html + "<footer>只读快照 · 制作人更新任务后请刷新页面 · 详细历史见 Tasks 下同编号 JSON</footer></html>\n"


def cli():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True, title="操作")
    for command, help_text in (
        ("status", "查看各列和下一项（默认）"), ("show", "查看单个任务和完整历史"),
        ("validate", "核对任务、流转、冲突和证据"), ("html", "重建离线 Board.html"),
        ("new", "建立待派任务"), ("start", "开工并独占范围和资源"),
        ("review", "提交证据，请求复核"), ("approve", "独立复核通过，完成任务"),
        ("rework", "退回修改，保留占用"), ("block", "阻塞并释放占用"),
        ("resume", "重新检查占用，回到阻塞前状态"), ("cancel", "记录原因，取消未完成任务"),
    ):
        op = sub.add_parser(command, help=help_text, description=help_text)
        if command == "new":
            op.add_argument("--id", help="默认取本项目下一个编号")
            op.add_argument("--maintenance", action="store_true", help="标记为非游戏维护，保留进度并从游戏交接排除")
            for field, label in (("title", "标题"), ("milestone", "版本或里程碑"),
                                 ("owner", "主责角色"), ("goal", "目标")):
                op.add_argument("--" + field, required=True, help=label)
            op.add_argument("--scope", action="append", required=True, help="允许写入的项目相对路径，可重复")
            op.add_argument("--accept", action="append", required=True, help="验收条件，可重复")
            op.add_argument("--resource", action="append", default=[], help="独占资源，如 build，可重复")
        elif command in FLOW or command == "show":
            op.add_argument("id", help="本项目任务编号")
            for field in FLOW.get(command, (None, None, ()))[2]:
                if field == "sha256":
                    continue
                label = {"changes": "变更", "evidence": "项目内非空文件，可重复", "risk": "剩余风险或无",
                         "reviewer": "独立复核角色", "verdict": "复核结论", "reason": "原因"}[field]
                op.add_argument("--" + field, action="append" if field == "evidence" else "store",
                                required=True, help=label)
    return parser.parse_args(sys.argv[1:] or ["status"])


def main():
    args = cli()
    cmd = args.command
    edit = cmd in FLOW or cmd == "html"
    with workspace(edit) as (prefix, name), writer(ROOT) if edit else nullcontext():
        relative("Production/Tasks")
        tasks = read_tasks(prefix)
        if cmd == "status":
            status(tasks)
        elif cmd == "show":
            require(args.id in tasks, f"找不到任务 {args.id}")
            print(json.dumps(tasks[args.id], ensure_ascii=False, indent=2))
        elif cmd == "validate":
            for t in tasks.values():
                if t["status"] in ("review", "done"):
                    try:
                        check_files(t)
                    except (OSError, ValueError) as error:
                        raise ValueError(f"{t['id']}：{error}") from error
            print(f"通过 · {len(tasks)} 项任务，状态、占用及送审/完成证据一致")
        else:
            relative("Production/Board.html")
            if cmd in FLOW:
                change(args, tasks, prefix)
                if cmd == "new" and args.id:
                    tasks = dict(sorted(tasks.items(), key=lambda pair: number(pair[0])))
            try:
                atomic(BOARD, render(tasks, name).encode())
            except OSError as error:
                if cmd in FLOW:
                    raise ValueError(f"任务已保存，看板未刷新。请执行 html 重建：{error}") from error
                raise
            if cmd == "html":
                print(BOARD)


if __name__ == "__main__":
    for output in (sys.stdout, sys.stderr):
        output.reconfigure(encoding="utf-8")
    try:
        main()
    except (ImportError, OSError, ValueError, RuntimeError) as error:
        sys.exit(f"错误：{error}")
