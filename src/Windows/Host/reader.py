"""制作人工作台内嵌只读通道。一个进程只服务一个项目，不接受脚本或项目路径。"""

import json
import sys
from pathlib import Path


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
    # Only the application directory is supplied by the host. Registered game
    # folders are data, never Python import paths or process working directories.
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
                send({} if request.get("revision") == view["revision"] else {"state": view})
                continue
            if op not in ("brief", "proof"):
                raise ValueError("不支持的读取请求。")
            # A direct CLI invocation may omit the project identifier.
            # The embedded (-c) client always supplies the stable id, including
            # after a worker restart. Never pass an empty id to a detail request.
            if "__file__" in globals() and "projectId" not in request:
                project = bound or hub.state("", False)["studio"]["activeId"]
            if not project:
                raise ValueError("请选择可用的项目。")
            bound = project
            if op == "brief":
                text = hub.brief(project, request["role"], request["full"])
                send({"projectId": project, "text": text})
            else:
                mime, data = hub.preview(project, request["task"], request["index"])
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
