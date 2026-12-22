"""本机 Blender 离线审图。CLI 与 MCP stdio 共用项目核验、GLB 检查及固定后台作业。"""

import sys

if __name__ == "__main__" and not (sys.flags.isolated and sys.flags.no_site):
    sys.exit("请用 python -I -B -S -X utf8 启动此工具。")

import argparse
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE.parent / "Desk"), str(HERE)]
from service import projects
from service.common import check_text, decode, encode, local, read_json, require
import glb_check


INBOX = "Work/Art/Inbox"
OUTPUT = "Work/Art/Blender"
VIEWS = ["front", "three_quarter", "side", "back"]
SIZES = [256, 512, 1024]
FLAGS = ["--background", "--factory-startup", "--disable-autoexec", "--offline-mode"]
PROTOCOLS = ("2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05")
MAX_LINE = 65536

TOOLS = [
    dict(name="blender_probe", description="离线检查已配置的本机 Blender 版本，不访问项目。",
         inputSchema=dict(type="object", properties={}, additionalProperties=False),
         annotations=dict(readOnlyHint=True, openWorldHint=False)),
    dict(name="blender_prepare", description=(
        "在已登记的活动项目内导入自有 GLB，审计模型并生成新的 .blend 和透明审图 PNG。"
        "多件沿用原坐标，不替代手工装配。仅处理已获授权的本地资产。"),
         inputSchema=dict(type="object", additionalProperties=False, required=["projectRoot", "inputs", "job"],
                          properties=dict(
                              projectRoot=dict(type="string", description="已登记的本机项目主目录绝对路径"),
                              inputs=dict(type="array", minItems=1, maxItems=glb_check.MAX_FILES,
                                          uniqueItems=True, items=dict(type="string"),
                                          description=f"相对于 {INBOX} 的 GLB 文件名，子目录分隔符使用 /"),
                              job=dict(type="string", minLength=1, maxLength=64,
                                       description=f"{OUTPUT} 下尚不存在的单层目录名"),
                              views=dict(type="array", items=dict(type="string", enum=VIEWS),
                                         minItems=1, maxItems=len(VIEWS), uniqueItems=True, default=VIEWS),
                              size=dict(type="integer", enum=SIZES, default=512),
                              normalize=dict(type="boolean", default=False,
                                             description="仅增加父级变换，将整体居中并把最长边缩放至 2"))),
         annotations=dict(readOnlyHint=False, destructiveHint=False, idempotentHint=False,
                          openWorldHint=False)),
]


def local_disk(value):
    path = projects.absolute(value)
    if os.name == "nt":
        import ctypes
        require(ctypes.windll.kernel32.GetDriveTypeW(path.anchor) in (2, 3), "需要本机磁盘，请勿使用映射盘")
    return path


def project(value):
    root = local_disk(check_text(value, "projectRoot", True))
    # 在登记读取器访问磁盘前屏蔽映射网络盘。目录和身份校验仍交给工作台。
    index_base = os.environ.get("PRODUCER_DESK_REGISTRY", os.environ.get("LOCALAPPDATA"))
    if index_base is not None:
        local_disk(index_base)
    rows = projects.read_index()
    row = next((r for r in rows if Path(r["root"]) == root), None)
    require(row is not None and not row["archived"], "项目未登记或已归档，请核对项目主目录与本机索引")
    require(not any(Path(r["root"]).is_relative_to(root / "Work/Art") for r in rows),
            "美术工序目录与另一个登记项目相交")
    return root, projects.verify(row)


def executable(value):
    path = projects.checked_path(local_disk(value))
    require(path.name.lower() == "blender.exe" and path.is_file() and path.stat().st_size > 0,
            "未找到可信的 blender.exe，请核对启动参数 --blender")
    return path


def scratch():
    temp = os.environ.get("TEMP") or os.environ.get("TMP")
    require(temp, "请配置可用的本机 TEMP 临时目录")
    root = projects.checked_path(local_disk(temp))
    require(root.is_dir(), "TEMP 临时目录不可用")
    return tempfile.TemporaryDirectory(prefix="art-review-", dir=root)


def run_blender(exe, work, *, probe=False):
    # 子进程不继承用户扩展、偏好、Python 环境、项目目录、密钥或代理设置。
    env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR", "SystemDrive", "NUMBER_OF_PROCESSORS",
                                     "PROCESSOR_ARCHITECTURE") if k in os.environ}
    for key in ("USERPROFILE", "HOME", "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "TMPDIR",
                "BLENDER_USER_RESOURCES", "BLENDER_USER_CONFIG", "BLENDER_USER_SCRIPTS",
                "BLENDER_USER_EXTENSIONS", "BLENDER_USER_DATAFILES"):
        path = work / key
        path.mkdir()
        env[key] = str(path)
    env["PATH"] = os.pathsep.join([str(exe.parent), os.path.join(env.get("SystemRoot", ""), "System32")])
    env.update(PYTHONNOUSERSITE="1", PYTHONDONTWRITEBYTECODE="1", CUDA_CACHE_DISABLE="1")
    args = [str(exe), *FLAGS]
    if probe:
        args.append("--version")
    else:
        worker = projects.checked_path(HERE / "blender_job.py")
        require(worker.is_file() and worker.stat().st_size, "缺少固定 Blender 脚本，请核对工作台安装")
        args.extend(["--threads", "4", "--python-exit-code", "20", "--python", str(worker)])
    with (work / "blender.log").open("x+b") as log:
        try:
            result = subprocess.run(args, cwd=work, env=env, stdin=subprocess.DEVNULL,
                                    stdout=log, stderr=subprocess.STDOUT, timeout=30 if probe else 600,
                                    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        except subprocess.TimeoutExpired:
            raise ValueError("Blender 超时，已停止。请减小网格或预览尺寸后重试") from None
        if result.returncode:
            stage = ""
            if (work / "failure.json").is_file():
                failure = read_json(work / "failure.json")
                stage = f"（{failure['stage']}，{failure['error']}）"
            raise ValueError(f"Blender 后台处理失败{stage}，退出码 {result.returncode}。请检查版本与 GLB")
        if probe:
            log.seek(0)
            match = re.search(rb"Blender (\d+\.\d+\.\d+)", log.read(8192))
            require(match, "未能确认 Blender 版本")
            return match[1].decode("ascii")


def validate(options):
    schema = TOOLS[1]["inputSchema"]
    require(schema["properties"].keys() >= options.keys() >= set(schema["required"]), "缺少参数或含未知字段")
    names = options["inputs"]
    require(isinstance(names, list) and 1 <= len(names) <= glb_check.MAX_FILES, "需要 1 到 8 个 GLB 文件")
    for name in names:
        check_text(name, "inputs", True)
        require(len(name) <= 240 and name.lower().endswith(".glb") and not name.startswith("/"),
                "请输入 Inbox 中的相对 .glb 文件名")
    require(len({name.casefold() for name in names}) == len(names), "GLB 重复")
    job = check_text(options["job"], "job", True)
    require(re.fullmatch(r"[\w][\w .-]{0,63}", job), "job 需为 1 到 64 字的单层目录名")
    views = options.get("views", VIEWS)
    size = options.get("size", 512)
    normalize = options.get("normalize", False)
    require(isinstance(views, list) and 1 <= len(views) <= len(VIEWS)
            and all(view in VIEWS for view in views) and len(set(views)) == len(views), "视角无效或重复")
    require(type(size) is int and size in SIZES and type(normalize) is bool, "预览尺寸或归中选项无效")
    return names, job, views, size, normalize


def snapshot(root, names, work):
    records, total = [], 0
    for idx, name in enumerate(names, 1):
        path = local(root, f"{INBOX}/{name}")
        require(path.is_file(), "请先把 GLB 放入项目的 Work/Art/Inbox")
        with path.open("rb") as stream:
            stamp = os.fstat(stream.fileno())
            total += stamp.st_size
            require(0 < stamp.st_size and total <= glb_check.MAX_BYTES, "GLB 为空或输入合计超过 256 MiB")
            data = stream.read(stamp.st_size + 1)
            current = local(root, f"{INBOX}/{name}").stat()
            require(len(data) == stamp.st_size and os.path.samestat(stamp, current)
                    and stamp.st_mtime_ns == current.st_mtime_ns, "GLB 在读取期间发生变化")
        counts = glb_check.inspect(data)
        with (work / f"part-{idx}.glb").open("xb") as target:
            target.write(data)
        records.append(dict(input=name, bytes=len(data), sha256=hashlib.sha256(data).hexdigest(), counts=counts))
        del data
    glb_check.check_totals([r["counts"] for r in records])
    return records


def destination(root, job):
    folder = local(root, f"{OUTPUT}/{job}")
    require(not folder.exists(), "job 已存在，未覆盖。请使用新的名称")
    return folder


def publish(root, identity, job, work, views, size, report):
    source = local(work, "out")
    files = ["scene.blend", *(view + ".png" for view in views)]
    require(set(p.name for p in source.iterdir()) == set(files), "Blender 输出文件不完整或有额外内容")
    folder = destination(root, job)
    folder.parent.mkdir(parents=True, exist_ok=True)
    # 同卷暂存，最后以 Windows 不覆盖的目录重命名一次发布。中途失败不留下半套结果。
    with tempfile.TemporaryDirectory(dir=folder.parent, prefix=".publish-") as stage:
        ready = Path(stage) / "ready"
        ready.mkdir()
        hashes = {}
        for name in files:
            file = local(source, name)
            require(file.is_file() and 0 < file.stat().st_size <= 2 << 30, "Blender 输出为空或过大")
            with file.open("rb") as stream:
                header = stream.read(26)
                if name.endswith(".png"):
                    require(header[:16] == b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR"
                            and header[16:] == struct.pack(">IIBB", size, size, 8, 6), "需要指定尺寸的透明 PNG")
                else:
                    require(header.startswith(b"BLENDER"), "未生成有效的 Blender 工程")
                stream.seek(0)
                with (ready / name).open("xb") as target:
                    shutil.copyfileobj(stream, target, 1 << 20)
            with (ready / name).open("rb") as stream:
                hashes[name] = hashlib.file_digest(stream, "sha256").hexdigest()
        with (ready / "audit.json").open("xb") as target:
            target.write(encode(dict(report, sha256=hashes), indent=2))
        require(project(str(root)) == (root, identity), "处理期间项目身份已变化，请重新核对登记")
        ready.rename(destination(root, job))
    return [*files, "audit.json"]


def prepare(binary, options):
    names, job, views, size, normalize = validate(options)
    root, identity = project(options["projectRoot"])
    destination(root, job)
    with scratch() as tmp:
        work = Path(tmp)
        records = snapshot(root, names, work)
        exe = executable(binary)
        require(not exe.is_relative_to(root), "请使用安装在项目外的 Blender")
        request = dict(views=views, size=size, normalize=normalize, parts=[r["counts"] for r in records])
        with (work / "request.json").open("xb") as stream:
            stream.write(encode(request))
        run_blender(exe, work)
        report = read_json(local(work, "result.json"))
        warnings = []
        if any(r["counts"]["withNormals"] < r["counts"]["primitives"] for r in records):
            warnings.append("部分网格没有源法线，请检查自动生成的法线与接缝")
        if any(r["counts"]["withUV"] < r["counts"]["primitives"] for r in records):
            warnings.append("部分网格缺少第一套 UV")
        if not report["counts"]["materials"]:
            warnings.append("未导入材质")
        if len(names) > 1:
            warnings.append("多件沿用输入坐标，请检查装配关系、穿插和比例")
        for view, count in report["visiblePixels"].items():
            if not count:
                warnings.append(f"{view} 视角无可见像素，请检查朝向和透明度")
        report.update(schema=1, sources=records, views=views, size=size, warnings=warnings)
        require(project(str(root)) == (root, identity), "处理期间项目身份已变化，请重新核对登记")
        files = publish(root, identity, job, work, views, size, report)
        return dict(project=identity.key, output=f"{OUTPUT}/{job}", files=files, blender=report["blender"],
                    frame=report["frame"], counts=report["counts"], warnings=warnings)


def invoke(binary, name, options):
    require(isinstance(options, dict), "工具参数须为对象")
    try:
        if name == "blender_probe":
            require(not options, "blender_probe 不接受参数")
            exe = executable(binary)
            with scratch() as tmp:
                version = run_blender(exe, Path(tmp), probe=True)
            return dict(version=version, inbox=INBOX, output=OUTPUT, views=VIEWS, sizes=SIZES)
        require(name == "blender_prepare", "未知工具")
        return prepare(binary, options)
    except OSError as error:
        raise ValueError(f"本机文件或程序不可用（{error.__class__.__name__}），请核对路径、权限和可用空间") from None


def dispatch(binary, request, state):
    def error(code, message):
        return dict(jsonrpc="2.0", id=identifier, error=dict(code=code, message=message))

    identifier = None
    if not (isinstance(request, dict) and request.get("jsonrpc") == "2.0"
            and isinstance(request.get("method"), str)):
        return error(-32600, "Invalid Request")
    method = request["method"]
    if "id" not in request:
        return None
    if type(request["id"]) not in (str, int):
        return error(-32600, "Invalid Request")
    identifier = request["id"]
    params = request.get("params", {})
    if not isinstance(params, dict):
        return error(-32602, "Invalid params")
    if method == "initialize":
        requested = params.get("protocolVersion")
        state["version"] = requested if requested in PROTOCOLS else PROTOCOLS[0]
        answer = dict(protocolVersion=state["version"], capabilities=dict(tools=dict(listChanged=False)),
                      serverInfo=dict(name="game-art-blender", version="1.0.0"))
    elif method == "ping":
        answer = {}
    elif not state:
        return error(-32002, "Initialize first")
    elif method == "tools/list":
        answer = dict(tools=TOOLS)
    elif method == "tools/call":
        if params.keys() - {"name", "arguments", "_meta"} or params.get("name") not in [t["name"] for t in TOOLS]:
            return error(-32602, "Invalid tool or params")
        try:
            result = invoke(binary, params["name"], params.get("arguments", {}))
            answer = dict(content=[dict(type="text", text=json.dumps(result, ensure_ascii=False))], isError=False)
        except (ValueError, RecursionError) as exc:
            answer = dict(content=[dict(type="text", text=str(exc))], isError=True)
    else:
        return error(-32601, "Method not found")
    return dict(jsonrpc="2.0", id=identifier, result=answer)


def stdio(binary):
    state = {}
    stream = sys.stdin.buffer
    while line := stream.readline(MAX_LINE + 1):
        try:
            if len(line) > MAX_LINE:
                while line and not line.endswith(b"\n"):
                    line = stream.readline(MAX_LINE + 1)
                raise ValueError
            request = decode(line)
            response = dispatch(binary, request, state)
        except (ValueError, RecursionError):
            response = dict(jsonrpc="2.0", id=None, error=dict(code=-32700, message="Parse error"))
        if response is not None:
            # ASCII 转义也能无损回应含非法代理字符的请求 id。
            sys.stdout.buffer.write((json.dumps(response, ensure_ascii=True) + "\n").encode("ascii"))
            sys.stdout.buffer.flush()


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--blender", required=True, help="可信 blender.exe 的本机绝对路径")
    sub = parser.add_subparsers(dest="action", required=True)
    sub.add_parser("probe", help="检查 Blender 版本")
    sub.add_parser("stdio", help="启动 MCP 标准输入输出服务")
    cmd = sub.add_parser("prepare", help="审计并渲染内嵌 GLB", allow_abbrev=False)
    cmd.add_argument("--project-root", required=True, dest="projectRoot")
    cmd.add_argument("--input", required=True, action="append", dest="inputs")
    cmd.add_argument("--job", required=True)
    cmd.add_argument("--views", nargs="+", choices=VIEWS, default=VIEWS)
    cmd.add_argument("--size", type=int, choices=SIZES, default=512)
    cmd.add_argument("--normalize", action="store_true")
    options = vars(parser.parse_args())
    binary, action = options.pop("blender"), options.pop("action")
    if action == "stdio":
        return stdio(binary)
    try:
        sys.stdout.buffer.write(encode(invoke(binary, "blender_" + action, options), indent=2))
    except (ValueError, RecursionError) as exc:
        sys.exit(str(exc))


if __name__ == "__main__":
    main()
