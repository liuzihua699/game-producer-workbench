"""制作人工作台 · 当前项目的命令行入口"""

import argparse
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
try:
    from service.common import decode, encode, read_json
    from service.projects import current
    from service.registry import PHASES, write
except (ImportError, SyntaxError):
    sys.exit("工作台组件缺失或无效，请核对 Production/Desk/service 和 Python 3.12")

ROOT = Path(__file__).resolve().parents[2]


def parser():
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    sub = cli.add_subparsers(dest="command", required=True, title="本机命令")
    for command, help_text in (
        ("state", "输出当前状态与完整历史（JSON）"),
        ("maintenance", "单独列出维护任务进度和维护档案编号、修订（JSON）"),
        ("brief", "输出项目或单个岗位的有效交接摘要"),
        ("record", "原子登记或修订一批记录，修改需给出 id 和当前 rev"),
        ("report", "追加一条真实工作回报，不改变任务状态"),
    ):
        item = sub.add_parser(command, help=help_text, description=help_text, allow_abbrev=False)
        if command == "brief":
            item.add_argument("role", help="project、producer 或本项目岗位编号")
            item.add_argument("--full", action="store_true", help="列出全部有效记忆与该岗位历次分工")
        elif command == "record":
            item.add_argument("--file", required=True, help="UTF-8 JSON 文件，或 - 从标准输入读取")
        elif command == "report":
            item.add_argument("--task", required=True, help="本项目任务编号")
            item.add_argument("--role", required=True, help="本项目岗位编号")
            item.add_argument("--phase", required=True, choices=PHASES, help="本次工作阶段")
            item.add_argument("--text", required=True, help="实际进展或等待原因")
            item.add_argument("--agent", default="", help="实际分工代号，默认留空")
    return cli


def main(argv=None):
    for stream in (sys.stdout, sys.stderr):
        if stream is not None:
            stream.reconfigure(encoding="utf-8", newline="\n")
    args = parser().parse_args(argv)
    if args.command == "record":
        current(ROOT)  # 先核对脚本归属，再读取用户指定的输入。落盘时持锁复查。
        payload = decode(sys.stdin.buffer.read()) if args.file == "-" else read_json(Path(args.file))
        result = write(ROOT, payload=payload)
    elif args.command == "report":
        result = write(ROOT, report={k: v for k, v in vars(args).items() if k != "command"})
    else:
        from service.state import Desk, brief, maintenance_list
        result = Desk(ROOT).state()
        if args.command == "maintenance":
            result = maintenance_list(result)
        if args.command == "brief":
            print(brief(result, args.role, full=args.full))
            return
    sys.stdout.buffer.write(encode(result, indent=2))


if __name__ == "__main__":
    try:
        main()
    except (ImportError, SyntaxError, OSError, ValueError, RuntimeError, OverflowError) as error:
        sys.exit(f"工作台未完成操作：{error}")
    except KeyboardInterrupt:
        sys.exit(130)
