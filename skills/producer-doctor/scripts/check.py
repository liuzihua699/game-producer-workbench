"""只读离线诊断。仅检查文件与配置，不执行应用、项目脚本或 MCP 命令。"""
import sys

if __name__ == "__main__" and not (sys.flags.isolated and sys.flags.no_site):
    sys.exit("请用 python -I -B -S -X utf8 运行此工具。")

import argparse
import ctypes
import json
import os
import re
import stat
import unicodedata
from itertools import islice
from pathlib import Path, PureWindowsPath

try:
    import tomllib
except ImportError:  # 让较早的 Python 也能输出基础依赖提示。
    tomllib = None


PRODUCT = "GameProducerWorkbench"
EXE = "GameProducerWorkbench.exe"
RECEIPT = ".workbench-install.json"
GLOBAL_SKILLS = ("game-producer", "producer-projects", "producer-doctor", "producer-ask")
ROLE_PREFIX = "game_"
CORE_ROLES = ("art", "visual", "design", "story", "audio", "fx", "engine", "pipeline", "qa", "release")
ART_ROLES = ("model", "techart")
CORE_SKILLS = ("producer-develop", "producer-discuss", "producer-handoff",
               "producer-proposal", "producer-prototype", "producer-workbench")
ART_SKILLS = ("art-pipeline", "art-direction", "art-concept", "art-tripo", "art-blender", "art-review")
APP_FILES = ("Production/Desk/studio.py", "Production/Desk/server.py", "Production/Desk/service/projects.py")
PROJECT_FILES = ("Production/Tools/board.py", "Production/Desk/server.py", "Production/Records/desk.json",
                 "Production/Desk/catalog/maintenance.json", "Production/Desk/catalog/participation.json")
BRIDGE_FILES = ("Production/Art/BlenderBridge.py", "Production/Art/blender_job.py", "Production/Art/glb_check.py")
ART_FILES = ("Production/Desk/art.py", "Production/Desk/service/artflow.py")
CATALOG = "Production/Desk/catalog"
TRIPO_URL = "https://msapi.tripo3d.ai/mcp"
STATES = {"ready": "已就绪", "missing": "未找到", "unconfigured": "未配置",
          "disabled": "已禁用", "unverified": "待核实", "skipped": "跳过"}
ERRORS = (OSError, ValueError, RecursionError, OverflowError)
VERIFY = "核对发行包和安装位置，用安装器 --verify 单独自检。"


def absolute(path):
    return (path.is_absolute() and len(path.parts) > 1 and re.fullmatch("[A-Za-z]:", path.drive)
            and all(not p.endswith((" ", ".")) and not re.search(r'[<>:"|?*\x00-\x1f\ud800-\udfff]', p)
                    and not PureWindowsPath(p).is_reserved() for p in path.parts[1:]))


def inspect(path, directory=False):
    """逐级检查。不能先 resolve、exists 或枚举，否则可能已经访问了链接目标。"""
    if (sys.platform != "win32" or not absolute(path)
            or ctypes.windll.kernel32.GetDriveTypeW(path.anchor) not in (2, 3)):
        raise ValueError
    for item in (*reversed(path.parents), path):
        info = item.lstat()
        if info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError
        if directory or item != path:
            if not stat.S_ISDIR(info.st_mode):
                raise ValueError
        elif not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not info.st_size:
            raise ValueError
    return info


def status(path, directory=False):
    try:
        inspect(path, directory)
        return "ready"
    except FileNotFoundError:
        return "missing"
    except ERRORS:
        return "unverified"


def unique(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError
    return result


def load(path, *, toml=False):
    limit = 4 * 1024 * 1024
    if inspect(path).st_size > limit:
        raise ValueError
    with path.open("rb") as stream:
        raw = stream.read(limit + 1)
    if len(raw) > limit:
        raise ValueError
    if toml and tomllib is None:
        raise ValueError
    text = raw.decode("utf-8-sig")
    return tomllib.loads(text) if toml else json.loads(text, object_pairs_hook=unique)


def children(folder, pattern):
    if status(folder, True) == "ready":
        try:
            with os.scandir(folder) as entries:
                for entry in islice(entries, 64):
                    if re.fullmatch(pattern, entry.name, re.I):
                        yield folder / entry.name
        except OSError:
            pass


def native_x64():
    if sys.platform != "win32":
        return False
    info = ctypes.create_string_buffer(64)
    ctypes.windll.kernel32.GetNativeSystemInfo(info)
    return ctypes.c_ushort.from_buffer(info).value == 9  # PROCESSOR_ARCHITECTURE_AMD64


def dotnet_homes():
    if sys.platform == "win32":
        import winreg
        key = r"SOFTWARE\dotnet\Setup\InstalledVersions\x64"
        for view in (winreg.KEY_WOW64_32KEY, winreg.KEY_WOW64_64KEY):
            try:
                with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, key, 0, winreg.KEY_READ | view) as handle:
                    base, _ = winreg.QueryValueEx(handle, "InstallLocation")
                if isinstance(base, str):
                    yield Path(base)
            except OSError:
                pass


def desktop_runtime():
    for home in dotnet_homes():
        def has_version(folder, *files):
            return any(all(status(item / f) == "ready" for f in files)
                       for item in children(home / "shared" / folder, r"10\.0\.[0-9]+"))
        if (status(home / "dotnet.exe") == "ready" and has_version("Microsoft.NETCore.App", "coreclr.dll")
                and has_version("Microsoft.WindowsDesktop.App", "PresentationFramework.dll", "System.Windows.Forms.dll")):
            return True
    return False


def group(values):
    states = set(values)
    return "unverified" if "unverified" in states else "missing" if "missing" in states else "ready"


def skill_files(root, names):
    return {name: group(status(root / name / f) for f in ("SKILL.md", "agents/openai.yaml"))
            for name in names}


def summary(items):
    # 标签只来自本工具的固定清单，拒绝回显本地配置、文件内容和异常信息。
    problems = [Path(name).name for name, state in items.items() if state != "ready"]
    return "、".join(problems) if problems else f"{len(items)} 项"


def validate_index(data):
    if (not isinstance(data, dict) or set(data) != {"schema", "projects"} or type(data["schema"]) is not int
            or data["schema"] != 1 or not isinstance(data["projects"], list)):
        raise ValueError
    roots, keys, names, ids = set(), set(), set(), set()
    for row in data["projects"]:
        if (not isinstance(row, dict) or set(row) != {"id", "key", "name", "root", "archived"}
                or type(row["archived"]) is not bool
                or not all(isinstance(row[k], str) for k in ("id", "key", "name", "root"))):
            raise ValueError
        root, name = Path(row["root"]), row["name"]
        if (not absolute(root) or not re.fullmatch("[a-f0-9]{32}", row["id"])
                or not re.fullmatch("[A-Z][A-Z0-9]{1,11}", row["key"])
                or row["key"] in ("DIS", "DEC", "CHG", "MEM", "ITR") or not name or name.strip() != name
                or re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]", name)):
            raise ValueError
        for seen, value in ((ids, row["id"]), (keys, row["key"]), (roots, root),
                            (names, unicodedata.normalize("NFKC", name).casefold())):
            if value in seen:
                raise ValueError
            seen.add(value)
    # 另一个项目不能占用当前项目的管理资料，检查登记路径时始终不探测其他目录。
    folders = ("Production", ".agents", ".codex", "Work/Desk", "Proof", "QA/Reports", "QA/Trials")
    for root in roots:
        for parent in root.parents:
            if parent in roots and any(root.is_relative_to(parent / f) for f in folders):
                raise ValueError
    return data["projects"]


def project_identity(index, root):
    try:
        if index.name.casefold() in ("auth.json", "credentials.json", ".credentials.json", "tokens.json"):
            raise ValueError
        rows = validate_index(load(index))
    except FileNotFoundError:
        return "unconfigured", "无本机索引"
    except ERRORS:
        return "unverified", "索引不可安全读取或格式不符"
    current = next((r for r in rows if Path(r["root"]) == root), None)
    if not current:
        return "unconfigured", "当前目录未登记"
    if current["archived"]:
        return "disabled", "当前项目已归档"
    try:
        profile = load(root / CATALOG / "project.json")
    except FileNotFoundError:
        return "missing", "身份文件缺失"
    except ERRORS:
        return "unverified", "身份文件无法安全核对"
    if profile != {k: current[k] for k in ("id", "key", "name")}:
        return "unverified", "身份与登记不符"
    return "ready", "当前主目录与登记一致"


def role_files(root, roles):
    try:
        rows = load(root / CATALOG / "roles.json")
        if not isinstance(rows, list) or not all(isinstance(r, dict) and isinstance(r.get("id"), str) for r in rows):
            raise ValueError
        ids = {row["id"] for row in rows}
        if len(ids) != len(rows):
            raise ValueError
    except FileNotFoundError:
        return {"roles.json": "missing"}
    except ERRORS:
        return {"roles.json": "unverified"}
    result = {"producer": "ready" if "producer" in ids else "missing"}
    for key in roles:
        name = ROLE_PREFIX + key
        try:
            agent = load(root / ".codex/agents" / (name + ".toml"), toml=True)
            result[name] = "ready" if name in ids and agent.get("name") == name else "unverified"
        except FileNotFoundError:
            result[name] = "unverified" if name in ids else "missing"
        except ERRORS:
            result[name] = "unverified"
    return result


def mcp_servers(codex):
    try:
        config = load(codex / "config.toml", toml=True)
        servers = config.get("mcp_servers", {})
        if not isinstance(servers, dict) or not all(isinstance(s, dict) for s in servers.values()):
            raise ValueError
        return servers, config.get("plugins", {})
    except FileNotFoundError:
        return {}, {}
    except ERRORS:
        return None, None


def enabled(server):
    flag = server.get("enabled", True)
    return "ready" if flag is True else "disabled" if flag is False else "unverified"


def best(states):
    return next((s for s in ("ready", "unverified", "disabled", "missing") if s in states), "unconfigured")


def tripo_server(servers):
    if servers is None:
        return "unverified"
    states = []
    for alias, server in servers.items():
        url = server.get("url")
        if url in (TRIPO_URL, TRIPO_URL + "/") and "command" not in server and "args" not in server:
            states.append(enabled(server))
        elif "tripo" in alias.casefold() or isinstance(url, str) and "tripo3d.ai" in url.casefold():
            states.append("unverified")
    return best(states)


def tripo_skill(skills, codex, plugins):
    name = "tripo-studio-mcp"
    direct = [status(base / name / "SKILL.md") for base in (skills, codex / "skills")]
    if "ready" in direct:
        return "ready", "已发现技能文件"
    cache = codex / "plugins/cache/tripo-studio" / name
    for version in children(cache, r"[0-9][0-9a-z.+_-]*"):
        if status(version / "skills" / name / "SKILL.md") == "ready":
            plugin = plugins.get(name + "@tripo-studio") if isinstance(plugins, dict) else None
            if isinstance(plugin, dict) and "enabled" in plugin:
                return enabled(plugin), "插件技能文件与启用设置"
            return "unverified", "仅发现插件缓存"
    return group(direct), "在常用技能目录中检查"


def blender_servers(servers, bridge):
    """只检查标准 stdio 形式。损坏的路径与安装目录中的独立副本分开报告。"""
    if servers is None:
        return "unverified", []
    states, binaries = [], []
    for alias, server in servers.items():
        args = server.get("args")
        if not isinstance(args, list) or not all(isinstance(a, str) for a in args):
            if "blender" in alias.casefold():
                states.append("unverified")
            continue
        if "--blender" not in args and "blender" not in alias.casefold() and not any(
                a.casefold().endswith("blenderbridge.py") for a in args):
            continue
        if args.count("--blender") != 1 or args[-1] == "--blender":
            states.append("unverified")
            continue
        i = args.index("--blender")
        binary = Path(args[i + 1])
        binary_state = status(binary) if binary.name.casefold() == "blender.exe" else "unverified"
        binaries.append(binary_state)
        command = server.get("command")
        if (not isinstance(command, str) or Path(command).name.casefold() != "python.exe"
                or status(Path(command)) != "ready" or args[:i - 1] != ["-I", "-B", "-S", "-X", "utf8"]
                or i != 6 or Path(args[i - 1]) != bridge or args[i + 2:] != ["stdio"] or "url" in server):
            states.append("unverified")
        elif enabled(server) != "ready":
            states.append(enabled(server))
        else:
            states.append(group([binary_state, status(bridge)]))
    return best(states), binaries


def blender_candidates(profile, local):
    roots = {Path(os.environ[key]) for key in ("ProgramW6432", "ProgramFiles") if os.getenv(key)}
    for base in roots | {local / "Programs"}:
        yield base / "Blender/blender.exe"
        for folder in children(base / "Blender Foundation", r"Blender [0-9.]+"):
            yield folder / "blender.exe"
    yield profile / "Apps/Blender/blender.exe"


class Diagnosis:
    def __init__(self):
        self.local = Path(os.getenv("LOCALAPPDATA", ""))
        self.profile = Path(os.getenv("USERPROFILE", ""))
        self.home = self.local / PRODUCT
        self.app = self.home / "App"
        self.skills = self.profile / ".agents/skills"
        self.codex = Path(os.getenv("CODEX_HOME", self.profile / ".codex"))
        self.checks = []

    def add(self, key, label, state, detail="", impact="", advice="", *, required=False):
        self.checks.append(dict(id=key, label=label, state=state, required=required, detail=detail,
                                impact="" if state == "ready" else impact,
                                next="" if state == "ready" else advice))

    def workbench(self):
        python = sys.version_info[:2] == (3, 12) and "AMD64" in sys.version and ctypes.sizeof(ctypes.c_void_p) == 8
        for key, label, found, advice in (
                ("windows", "Windows x64", native_x64(), "请在 Windows x64 环境复查。"),
                ("python", "Python 3.12 x64", python, "请改用 Python 3.12 x64 解释器。"),
                ("dotnet", ".NET 10 桌面运行时 x64", desktop_runtime(), "核对 x64 桌面运行时与系统登记。")):
            self.add(key, label, "ready" if found else "missing", "", "基础环境不符。", advice, required=True)
        files = {f: status(self.app / f) for f in (EXE, *APP_FILES)}
        self.add("app", "工作台程序", group(files.values()), summary(files), "可能无法启动。", VERIFY, required=True)
        if RECEIPT:
            try:
                receipt = load(self.home / RECEIPT)
                if (not isinstance(receipt, dict) or receipt.get("product") != PRODUCT
                        or type(receipt.get("schema")) is not int or receipt["schema"] != 1
                        or not isinstance(receipt.get("files"), dict)
                        or not re.fullmatch("[0-9a-f]{64}", str(receipt["files"].get("App/" + EXE)))
                        or not isinstance(receipt.get("version"), str)
                        or not re.fullmatch(r"v?[0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8}", receipt["version"])):
                    raise ValueError
                state = "ready"
            except FileNotFoundError:
                state = "missing"
            except ERRORS:
                state = "unverified"
            self.add("receipt", "受管安装记录", state, "未校验哈希", "无法确认受管安装。", VERIFY, required=True)
        skills = skill_files(self.skills, GLOBAL_SKILLS)
        skills["check.py"] = status(self.skills / "producer-doctor/scripts/check.py")
        state = group(skills.values())
        detail = f"{len(GLOBAL_SKILLS)} 个技能、1 个检查脚本" if state == "ready" else summary(skills)
        self.add("global_skills", "全局技能", state, detail, "入口可能不全。", VERIFY, required=True)

    def project(self, art):
        index = Path(os.getenv("PRODUCER_DESK_REGISTRY", self.home / "projects.json"))
        root = Path.cwd()
        state, detail = project_identity(index, root)
        advice = ("使用问题可问 $producer-ask。首次接入可用 $producer-projects，已有项目请回到已登记主目录核实。"
                  if state == "unconfigured" else "在已登记主目录复查索引、归档状态和身份文件，保留原件。")
        self.add("project", "当前项目", state, detail, "跳过项目内部检查。", advice)
        groups = [("project_files", "项目文件"), ("project_skills", "项目技能"), ("project_roles", "基础岗位")]
        if art:
            groups += [("art_files", "美术工序"), ("art_skills", "美术技能"), ("art_roles", "美术扩展岗位")]
        if state != "ready":
            for key, label in groups:
                self.add(key, label, "skipped", "身份未通过")
            return
        files = {f: status(root / f) for f in PROJECT_FILES}
        files["Production/Tasks"] = status(root / "Production/Tasks", True)
        roles = role_files(root, CORE_ROLES + (ART_ROLES if art else ()))
        extra = {ROLE_PREFIX + k: roles.pop(ROLE_PREFIX + k, "unverified") for k in ART_ROLES} if art else {}
        checks = [files, skill_files(root / ".agents/skills", CORE_SKILLS), roles]
        if art:
            checks.extend([{f: status(root / f) for f in ART_FILES},
                           skill_files(root / ".agents/skills", ART_SKILLS), extra])
        old = art and all(value == "missing" for items in checks[3:] for value in items.values())
        for i, ((key, label), items) in enumerate(zip(groups, checks)):
            if old and i >= 3:
                self.add(key, label, "unconfigured", "当前项目未启用美术", "仅影响美术工序。",
                         "需要时按旧项目升级说明先做只读预检。")
            elif (key == "art_skills" and items.get("art-direction") == "missing"
                  and all(value == "ready" for name, value in items.items() if name != "art-direction")):
                self.add(key, label, "missing", "art-direction", "美术方向入口缺失，可能是旧版项目。",
                         "按升级说明分别预检项目脚本与技能，保留定制内容。")
            else:
                self.add(key, label, group(items.values()), summary(items),
                         "该流程可能不完整。", "核对列出的项目组件和同一项目的备份。")

    def blender(self, servers):
        files = {f: status(self.app / f) for f in BRIDGE_FILES}
        self.add("blender_bridge", "Blender 桥接脚本", group(files.values()), summary(files),
                 "影响本地审图。", VERIFY)
        mcp, binaries = blender_servers(servers, self.app / BRIDGE_FILES[0])
        if "ready" not in binaries:
            binaries.extend(status(path) for path in blender_candidates(self.profile, self.local))
        self.add("blender_exe", "Blender 程序", best(binaries), "仅查配置和常用位置，未运行。",
                 "无法确认本机可审图。", "核对便携版或已安装的 blender.exe 本机绝对路径。")
        if mcp == "ready":
            mcp = group(files.values())
        self.add("blender_mcp", "Blender MCP 配置", mcp, "仅查全局 stdio 配置。",
                 "不影响独立命令行。", "核对 Python、桥接脚本、--blender 绝对路径、stdio 和启用设置。")

    def tripo(self, servers, plugins):
        state, detail = tripo_skill(self.skills, self.codex, plugins)
        self.add("tripo_skill", "Tripo 官方技能", state, detail, "仅影响云端指引。",
                 "需要时核对官方 tripo-studio-mcp 技能与插件设置。")
        self.add("tripo_mcp", "Tripo MCP 配置", tripo_server(servers), "仅查全局官方地址配置。",
                 "无法确认云端入口。", "按官方说明核对 MCP 地址与启用设置。")
        self.add("tripo_online", "Tripo 在线状态", "unverified", "未联网，未验证登录或额度。",
                 "无法判断云端可用性。", "仅在获准使用时通过官方界面确认。")

    def run(self, scope):
        self.checks = []
        if scope in ("all", "workbench"):
            self.workbench()
        if scope in ("all", "workbench", "art"):
            self.project(scope != "workbench")
        if scope != "workbench":
            servers, plugins = mcp_servers(self.codex)
            if scope in ("all", "art", "blender"):
                self.blender(servers)
            if scope in ("all", "art", "tripo"):
                self.tripo(servers, plugins)
        ok = all(c["state"] == "ready" for c in self.checks if c["required"])
        return dict(schema=1, scope=scope, ok=ok, checks=self.checks)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--scope", choices=("all", "workbench", "art", "blender", "tripo"), default="all")
    parser.add_argument("--json", action="store_true", help="输出单行 JSON")
    args = parser.parse_args(argv)
    result = Diagnosis().run(args.scope)
    if args.json:
        print(json.dumps(result, ensure_ascii=False))
    else:
        print("离线静态检查，未启动程序或连接服务。")
        lines = {}
        for item in result["checks"]:
            detail = " ".join(x for x in (item["detail"], item["impact"], item["next"]) if x)
            lines.setdefault((item["state"], detail), []).append(item["label"])
        for (state, detail), labels in lines.items():
            print(f"[{STATES[state]}] {'、'.join(labels)} {detail}".rstrip())
    return 0 if result["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
