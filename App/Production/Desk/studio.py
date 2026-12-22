"""制作人工作台 · 管理本机游戏项目。业务登记始终在项目根目录进行。"""

import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Production/Desk"))

try:
    from service.common import encode
    from service.installation import enroll, manage
    from service.portfolio import Portfolio
    from service.projects import current, read_index
except (ImportError, SyntaxError):
    sys.exit("工作台组件缺失或无效，请核对 Production/Desk/service 和 Python 3.12")


def parse(argv):
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    sub = cli.add_subparsers(dest="action", required=True)
    for action, label in (
        ("init", "在新目录或已有游戏仓库建立空白制作资料，不覆盖文件"),
        ("register", "登记已有工作台项目，沿用原任务和历史"),
        ("list", "列出本机项目身份与归档状态"),
        ("status", "查看项目可用性、版本与游戏任务统计"),
        ("here", "核对当前工作目录对应的已登记主项目"),
        ("rename", "修改项目显示名，保持编号和历史"),
        ("archive", "归档项目，保留原件并停止读取和业务写入"),
        ("restore", "重新核对资料并恢复项目"),
        ("relink", "项目移动后重新关联原有身份"),
    ):
        op = sub.add_parser(action, help=label, description=label, allow_abbrev=False)
        if action in {"init", "register", "relink"}:
            op.add_argument("--root", required=True, help="游戏根目录的本机绝对路径")
        if action in {"init", "register"}:
            op.add_argument("--key", required=True, help="项目代号，2 至 12 位大写字母或数字，以字母开头")
        if action in {"init", "register", "rename"}:
            op.add_argument("--name", required=True, help="唯一的项目显示名")
        if action in {"status", "rename", "archive", "restore", "relink"}:
            op.add_argument("--project", required=action != "status", help="明确指定项目代号或稳定 id")
    return cli.parse_args(argv)


def run(args):
    action = args.action
    if action == "here":
        root = Path.cwd()
        return dict(current(root).json(), root=str(root))
    if action in {"init", "register"}:
        return enroll(ROOT, args.root, args.key, args.name, init=action == "init")
    if action == "list":
        return dict(projects=[{k: row[k] for k in ("id", "key", "name", "archived")} for row in read_index()])
    if action == "status":
        return Portfolio(None).status(args.project)
    return manage(action, args.project, root=getattr(args, "root", None), name=getattr(args, "name", None))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    try:
        sys.stdout.buffer.write(encode(run(parse(sys.argv[1:])), indent=2))
    except (OSError, ValueError, RuntimeError, OverflowError) as error:
        sys.exit(f"项目操作未完成：{error}")
    except KeyboardInterrupt:
        sys.exit(130)
