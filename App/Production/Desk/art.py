"""制作人工作台 · 在项目根目录登记美术工序。只写本地记录，不会上传、调用工具或扣费。"""

import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Production/Desk"))

try:
    from service import artflow
    from service.common import encode
    from service.state import Desk
except (ImportError, SyntaxError):
    sys.exit("工作台组件缺失或无效，请核对 Production/Desk/service 和 Python 3.12")


def parse(argv):
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    sub = cli.add_subparsers(dest="action", required=True, title="离线登记")
    for action, label in (
        ("init", "为本项目已有任务建立独立美术工序"),
        ("show", "回读当前工序、历史、证据校验与积分记录"),
        ("assign", "改派待办或阻塞工序"),
        ("start", "启动下一道待办工序"),
        ("block", "登记阻塞，例如 Tripo 没有获得授权"),
        ("resume", "处理阻塞后恢复到进行中"),
        ("skip", "明确跳过可选工序，记录原因"),
        ("done", "登记完成与非空证据，自动计算 SHA-256"),
        ("rework", "由另一岗位退回指定工序，保留历史并使后续成果失效"),
        ("authorize", "按明确授权记录 Tripo 外发范围和本任务累计积分上限"),
        ("revoke", "撤回外发授权，保留已发生和挂起的费用"),
        ("reserve", "以未用过的引用号登记一次 Tripo 积分预占"),
        ("settle", "核实实际扣费、未扣费或结果未知，未知时阻塞并保留预占"),
    ):
        op = sub.add_parser(action, help=label, description=label, allow_abbrev=False,
                            argument_default=argparse.SUPPRESS)
        op.add_argument("task_id", help="本项目任务编号")
        if action == "show":
            continue
        if action == "init":
            op.add_argument("--title", help="流程标题，省略时沿用任务标题")
            spec = op.add_mutually_exclusive_group(required=True)
            spec.add_argument("--preset", choices=("prop", "character", "illustration"), help="道具、三维角色或二维原画")
            spec.add_argument("--stages", help="项目内 UTF-8 JSON 工序数组相对路径")
            op.add_argument("--with-direction", action="store_true", help="给自定义工序或道具加入试稿、审美复核和选稿")
            continue
        if action in ("start", "block", "resume", "skip", "done", "rework", "assign"):
            op.add_argument("stage", help="工序编号")
        op.add_argument("--rev", type=int, required=True, help="show 回读的当前 rev")
        op.add_argument("--note", required=True, help="实际说明或授权依据，禁止填写凭据")
        if action == "assign":
            op.add_argument("--role", required=True, help="本项目岗位编号")
        elif action == "done":
            op.add_argument("--evidence", required=True, action="append", help="受信目录内的相对路径，可重复")
            op.add_argument("--confirmed", action="store_true", help="仅 direction 或 feedback，用户已明确选定画风或同意定稿")
            op.add_argument("--established", action="store_true", help="仅 studies，沿用用户已确认的单张基准图，在说明中注明依据")
        elif action == "rework":
            op.add_argument("--reviewer", required=True, help="不同于该工序主责的复核岗位编号")
        elif action == "authorize":
            op.add_argument("--budget", type=int, required=True, help="获准的累计积分上限，0 仅限明确批准的免费调用")
        elif action in ("reserve", "settle"):
            op.add_argument("--ref", required=True, help="项目内唯一的本地引用号")
            op.add_argument("--amount", type=int, required=action == "reserve", help="预占积分或已核实的实际扣费")
            if action == "settle":
                op.add_argument("--result", required=True, choices=("spent", "released", "unknown"),
                                help="已核实实付（免费交付为 0）、未扣费且无交付、结果未知")
    return cli.parse_args(argv)


def main(argv):
    args = parse(argv)
    result = (artflow.show(Desk(ROOT), args.task_id) if args.action == "show"
              else artflow.write(ROOT, **vars(args)))
    sys.stdout.buffer.write(encode(result, indent=2))


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", newline="\n")
    try:
        main(sys.argv[1:])
    except (ImportError, SyntaxError, ValueError, RuntimeError, OverflowError) as error:
        sys.exit(f"美术工序未完成操作：{error}")
    except OSError:
        sys.exit("美术工序读写失败，请核对目录或文件，并用 show 确认最新记录")
    except KeyboardInterrupt:
        sys.exit(130)
