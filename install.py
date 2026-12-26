"""游戏制作人工作台的 Windows 离线安装器，仅面向当前用户。

发行清单用于检查文件完整性。运行本脚本或包内其他代码前，先核对发布者
另行公布的 ZIP 校验值。解压后运行 python -I -B -S -X utf8 install.py --check。
"""
from __future__ import annotations

import sys

# 禁止从安装器所在目录或项目目录导入模块。文档中的隔离命令还会禁用 Python 启动钩子。
if __name__ == "__main__":
    sys.dont_write_bytecode = True
    if sys.platform == "win32" and not sys.flags.isolated:
        sys.path[:] = [sys.base_prefix + suffix for suffix in
                       (r"\Lib", r"\DLLs", "", rf"\python{sys.version_info.major}{sys.version_info.minor}.zip")]

import argparse
import ctypes
import hashlib
import json
import os
import re
import stat
import uuid
from contextlib import contextmanager
from dataclasses import dataclass
from pathlib import Path, PureWindowsPath


PRODUCT = "GameProducerWorkbench"
EXE = "GameProducerWorkbench.exe"
LEGACY_SKILLS = ("game-producer", "producer-projects")
DOCTOR_SKILLS = (*LEGACY_SKILLS, "producer-doctor")
SKILLS = tuple(sorted((*DOCTOR_SKILLS, "producer-ask")))
ASK_VERSION = (1, 3, 0)
DIRECTION_VERSION = (1, 4, 0)
DESKTOP_VERSION = (2, 0, 0)
DESKTOP_COMPONENTS = {"App/" + name for name in (
    "TeamProgress.dll", "TeamProgress.Core.dll", "TeamProgress.deps.json", "TeamProgress.runtimeconfig.json",
    "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
    "WebView2Loader.dll", "runtimes/win-x64/native/WebView2Loader.dll", "Usage.md",
    "licenses/fflate.txt", "licenses/lucide.txt", "licenses/meshoptimizer.txt",
    "licenses/shadcn-admin.txt", "licenses/third-party.md", "licenses/webview2-notice.txt", "licenses/webview2.txt",
)}
DIRECTION_COMPONENTS = {
    "App/Production/Art/EnableArt.py", "App/Production/Tools/UpdateSkills.py",
    "App/Production/Desk/art.py", "App/Production/Desk/service/artflow.py",
    "App/Production/Desk/service/installation.py",
    "App/Production/Desk/starter/.agents/skills/art-direction/SKILL.md",
    "App/Production/Desk/starter/.agents/skills/art-direction/agents/openai.yaml",
}
COMPONENTS = ("App", *("skills/" + name for name in SKILLS))
SHORTCUT = "团队进度.lnk"
OLD_SHORTCUT = "游戏制作人工作台.lnk"
RECEIPT = ".workbench-install.json"
LOCK = ".workbench-installing"
SANDBOX = ".workbench-sandbox"
MANIFEST = "SHA256SUMS.txt"
SANDBOX_TAG = b"GameProducerWorkbench sandbox v1\n"
RELEASE_HELP = "请下载含 Windows 程序的完整 Release ZIP，核对独立公布的校验值后解压到新的本地目录。"
CONFLICT_HELP = "请保留现有文件并检查目录归属、链接或本地改动。先备份，再人工处理冲突。"
IO_HELP = "请关闭工作台，检查目录权限、可用空间和路径长度，再运行 --check。"
VERIFY_HELP = "请核对安装版本、受管文件与快捷方式，保留现有项目和设置。"
PYTHON_HELP = "请使用 Windows x64 的 Python 3.12，按 README 中的隔离命令重试。"
RUNTIME_HELP = "请从 Microsoft 获取并安装 .NET 10 Desktop Runtime x64，再运行 --check。"
DIGEST = re.compile(r"[0-9a-f]{64}")


class Problem(Exception):
    def __init__(self, code, message, next_step):
        super().__init__(message)
        self.code = code
        self.next = next_step


def require(value, code, message, next_step):
    if not value:
        raise Problem(code, message, next_step)


def clean_part(part):
    return (part and part not in (".", "..") and part[-1] not in " ."
            and not re.search(r'[\x00-\x1f<>:"/\\|?*]', part)
            and not PureWindowsPath(part).is_reserved())


def valid_relative(name):
    return isinstance(name, str) and all(clean_part(item) for item in name.split("/"))


def local_path(path, code=5, help_text=CONFLICT_HELP):
    # 在访问上级目录之前排除网络路径。
    require(path.is_absolute() and re.fullmatch(r"[a-zA-Z]:", path.drive)
            and all(clean_part(item) for item in path.parts[1:]),
            code, "需要完整的本地路径，不能使用网络、设备或上级路径。", help_text)
    require(ctypes.windll.kernel32.GetDriveTypeW(str(path.anchor)) in (2, 3),
            code, "仅支持本地磁盘。", help_text)


def entry(path, code=5, help_text=CONFLICT_HELP):
    try:
        info = path.lstat()
    except FileNotFoundError:
        return None
    require(not (info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)
            and (stat.S_ISDIR(info.st_mode)
                 or (stat.S_ISREG(info.st_mode) and info.st_nlink == 1)),
            code, "检测到重解析点、硬链接或特殊文件。", help_text)
    return info


def inspect(path, code=5, help_text=CONFLICT_HELP):
    local_path(path, code, help_text)
    item = Path(path.anchor)
    info = entry(item, code, help_text)
    for part in path.parts[1:]:
        if info is None:
            return None
        require(stat.S_ISDIR(info.st_mode), code, "路径的上级不是目录。", help_text)
        item /= part
        info = entry(item, code, help_text)
    return info


def directory(path, code=5, help_text=CONFLICT_HELP):
    info = inspect(path, code, help_text)
    if info is None:
        return False
    require(stat.S_ISDIR(info.st_mode), code, "目录位置已被文件占用。", help_text)
    return True


def read_small(path, code, message, help_text):
    info = inspect(path, code, help_text)
    require(info and stat.S_ISREG(info.st_mode) and info.st_size <= 4 * 1024 * 1024,
            code, message, help_text)
    return path.read_bytes()


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inventory(root, code, help_text, *, package=False):
    require(directory(root, code, help_text), code, "所需目录不存在。", help_text)
    result = {}
    folders = set()
    seen = set()
    pending = [root]
    while pending:
        folder = pending.pop()
        for item in folder.iterdir():
            key = item.relative_to(root).as_posix()
            require(clean_part(item.name) and key.casefold() not in seen,
                    code, "发现不安全的文件名或大小写冲突。", help_text)
            seen.add(key.casefold())
            info = entry(item, code, help_text)
            require(info, code, "扫描期间文件已变动。", help_text)
            if stat.S_ISDIR(info.st_mode):
                pending.append(item)
                folders.add(key)
            elif not (package and key == MANIFEST):
                result[key] = digest(item)
    if not package:
        parents = {str(p.as_posix()) for name in result for p in Path(name).parents}
        require(folders <= parents, code, "受管目录含额外空目录。", help_text)
    return result


def parse_version(value, code, help_text):
    require(isinstance(value, str) and re.fullmatch(r"v?[0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8}", value),
            code, "版本号缺失或格式错误。", help_text)
    return tuple(map(int, value.removeprefix("v").split(".")))


def managed(name):
    return any(name.startswith(prefix + "/") for prefix in COMPONENTS)


def validate_files(files, code, help_text, *, version, skills=SKILLS):
    required = {f"skills/{skill}/{name}" for skill in skills for name in ("SKILL.md", "agents/openai.yaml")}
    if "producer-doctor" in skills:
        required.add("skills/producer-doctor/scripts/check.py")
    require(isinstance(files, dict) and "App/" + EXE in files
            and (version < DIRECTION_VERSION or DIRECTION_COMPONENTS <= files.keys())
            and (version < DESKTOP_VERSION or DESKTOP_COMPONENTS <= files.keys())
            and {name for name in files if name.startswith("skills/")} == required
            and any(name.startswith("App/Production/Desk/") and name.endswith(".py") for name in files)
            and all(valid_relative(name) and managed(name) and isinstance(value, str)
                    and DIGEST.fullmatch(value) for name, value in files.items())
            and len({name.casefold() for name in files}) == len(files),
            code, "工作台或全局技能不完整。", help_text)


def release(root):
    try:
        require(inspect(root / "App" / EXE, 4, RELEASE_HELP), 4,
                "找不到工作台 EXE，源码压缩包不能直接安装。", RELEASE_HELP)
        text = read_small(root / MANIFEST, 4, "缺少有效的发行清单。", RELEASE_HELP).decode("utf-8")
        expected = {}
        seen = set()
        for line in text.removesuffix("\n").split("\n"):
            match = re.fullmatch(r"([0-9a-f]{64})  (.+)", line)
            require(match, 4, "发行清单格式错误。", RELEASE_HELP)
            value, name = match.groups()
            require(valid_relative(name) and name.casefold() not in seen
                    and name.casefold() != MANIFEST.casefold(),
                    4, "清单含重复、不安全或自引用路径。", RELEASE_HELP)
            expected[name] = value
            seen.add(name.casefold())
        require({"install.py", "VERSION"} <= expected.keys() and
                inventory(root, 4, RELEASE_HELP, package=True) == expected,
                4, "发行包含缺失、多余或遭修改的文件。", RELEASE_HELP)
        version = read_small(root / "VERSION", 4, "找不到发行版本。", RELEASE_HELP).decode("utf-8").strip()
        incoming = parse_version(version, 4, RELEASE_HELP)
        require(incoming >= DESKTOP_VERSION,
                4, "发行版本与安装器不匹配。", RELEASE_HELP)
        files = {name: value for name, value in expected.items() if name.startswith(("App/", "skills/"))}
        validate_files(files, 4, RELEASE_HELP, version=incoming)
        return version, files
    except (OSError, UnicodeError) as exc:
        raise Problem(4, "发行包无法完整读取。", RELEASE_HELP) from exc


def desktop_runtime():
    import winreg
    key = r"SOFTWARE\dotnet\Setup\InstalledVersions\x64"
    for view in (winreg.KEY_WOW64_32KEY, winreg.KEY_WOW64_64KEY):
        try:
            with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, key, 0, winreg.KEY_READ | view) as handle:
                base, _ = winreg.QueryValueEx(handle, "InstallLocation")
            home = Path(base)
            shared = home / "shared"
            desktop = shared / "Microsoft.WindowsDesktop.App"
            core = shared / "Microsoft.NETCore.App"
            if not inspect(home / "dotnet.exe") or not directory(desktop) or not directory(core):
                continue
            def versions(path, names):
                return sorted((item.name for item in path.iterdir()
                               if re.fullmatch(r"10\.0\.[0-9]+", item.name)
                               and all(inspect(item / name) for name in names)),
                              key=lambda item: int(item.split(".")[-1]))
            found = versions(desktop, ["System.Windows.Forms.dll"])
            if found and versions(core, ["coreclr.dll"]):
                return found[-1]
        except (OSError, TypeError, Problem):
            continue
    raise Problem(3, "未找到可用的 .NET 10 Desktop Runtime x64。", RUNTIME_HELP)


def registered_webview():
    """Read-only hint. A custom WebView2 distribution may not use EdgeUpdate."""
    import winreg
    key = r"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
    for hive in (winreg.HKEY_CURRENT_USER, winreg.HKEY_LOCAL_MACHINE):
        try:
            with winreg.OpenKey(hive, key, 0, winreg.KEY_READ | winreg.KEY_WOW64_32KEY) as handle:
                value, _ = winreg.QueryValueEx(handle, "pv")
            if isinstance(value, str) and re.fullmatch(r"[1-9][0-9]{0,4}(?:\.[0-9]{1,8}){3}", value):
                return value
        except OSError:
            continue
    return None


def check_python():
    require(sys.platform == "win32" and sys.version_info[:2] == (3, 12)
            and "AMD64" in sys.version and ctypes.sizeof(ctypes.c_void_p) == 8,
            3, "当前 Python 版本或架构不符合要求。", PYTHON_HELP)


def guid(value):
    return (ctypes.c_ubyte * 16).from_buffer_copy(uuid.UUID(value).bytes_le)


def known_folder(identifier):
    # 使用 KF_FLAG_DONT_VERIFY，让目录查询在预检时也保持只读。
    value = ctypes.c_wchar_p()
    result = ctypes.windll.shell32.SHGetKnownFolderPath(
        guid(identifier), 0x4000, None, ctypes.byref(value))
    require(result == 0 and value.value, 3, "无法定位当前用户的 Windows 目录。", IO_HELP)
    try:
        return Path(value.value)
    finally:
        ctypes.windll.ole32.CoTaskMemFree(value)


@contextmanager
def shell_link():
    # 通过 Windows 的 IShellLinkW 和 IPersistFile 接口创建快捷方式，不调用脚本宿主。
    ole = ctypes.windll.ole32
    pointer = ctypes.c_void_p
    link = pointer()
    store = pointer()

    def check(result):
        if result < 0:
            raise OSError("Windows Shell link operation failed")

    def call(obj, index, argtypes, *args):
        table = ctypes.cast(obj, ctypes.POINTER(ctypes.POINTER(pointer))).contents
        method = ctypes.WINFUNCTYPE(ctypes.c_long, pointer, *argtypes)(table[index])
        check(method(obj, *args))

    check(ole.CoInitializeEx(None, 6))
    try:
        check(ole.CoCreateInstance(guid("00021401-0000-0000-c000-000000000046"),
                                   None, 1, guid("000214f9-0000-0000-c000-000000000046"),
                                   ctypes.byref(link)))
        call(link, 0, (pointer, pointer),
             guid("0000010b-0000-0000-c000-000000000046"), ctypes.byref(store))
        yield call, link, store
    finally:
        if store:
            call(store, 2, ())
        if link:
            call(link, 2, ())
        ole.CoUninitialize()


def create_shortcut(path, exe):
    with shell_link() as (call, link, store):
        call(link, 20, (ctypes.c_wchar_p,), str(exe))
        call(link, 9, (ctypes.c_wchar_p,), str(exe.parent))
        call(store, 6, (ctypes.c_wchar_p, ctypes.c_int), str(path), 1)


def shortcut_valid(path, exe):
    # 仅打开与本地安装记录逐字节匹配的文件。不调用 Resolve、不启动目标，也不切换到目标工作目录。
    with shell_link() as (call, link, store):
        text = ctypes.c_wchar_p
        integer = ctypes.c_int
        call(store, 5, (text, integer), str(path), 0)
        value = ctypes.create_unicode_buffer(32768)
        call(link, 3, (text, integer, ctypes.c_void_p, integer), value, len(value), None, 4)
        if Path(value.value) != exe:
            return False
        call(link, 8, (text, integer), value, len(value))
        if Path(value.value) != exe.parent:
            return False
        call(link, 10, (text, integer), value, len(value))
        return not value.value


@dataclass(frozen=True)
class Locations:
    home: Path
    skills: Path
    desktop: Path | None
    sandbox: Path | None

    @property
    def exe(self):
        return self.home / "App" / EXE

    @property
    def receipt(self):
        return self.home / RECEIPT

    @property
    def shortcut(self):
        return self.desktop / SHORTCUT if self.desktop else None

    @property
    def previous_shortcut(self):
        return self.desktop / OLD_SHORTCUT if self.desktop else None

    def components(self):
        yield "App", self.home / "App"
        for name in SKILLS:
            yield "skills/" + name, self.skills / name


def locations(sandbox_root, no_shortcut):
    sandbox = None
    desk = None
    if sandbox_root is not None:
        sandbox = Path(sandbox_root)
        tip = "请指定新的本地绝对目录，或先前由本安装器创建的沙盒根。"
        local_path(sandbox, 2, tip)
        require(len(sandbox.parts) > 1, 2, "不能将磁盘根用作沙盒。", tip)
        if directory(sandbox):
            require(read_small(sandbox / SANDBOX, 5, "测试目录不属于本安装器。", tip)
                    == SANDBOX_TAG, 5, "测试目录标识不匹配。", tip)
        local = sandbox / "LocalAppData"
        profile = sandbox / "UserProfile"
        if not no_shortcut:
            desk = sandbox / "Desktop"
    else:
        local = known_folder("f1b32785-6fba-4fcf-9d55-7b8e7f157091")  # 本地应用数据
        profile = known_folder("5e6c858f-0e22-4760-9afe-ea3317b67173")  # 用户配置目录
        if not no_shortcut:
            desk = known_folder("b4bfcc3a-db2c-424c-b029-7fe99a87c641")  # 桌面
    return Locations(local / PRODUCT, profile / ".agents" / "skills", desk, sandbox)


@contextmanager
def shell_environment(loc):
    # Windows 保存 .lnk 时可能创建用户缓存。仅重定向当前进程的环境，不修改用户设置。
    if not loc.sandbox or not loc.shortcut:
        yield
        return
    mapping = {"LOCALAPPDATA": loc.home.parent, "USERPROFILE": loc.sandbox / "UserProfile",
               "APPDATA": loc.sandbox / "RoamingAppData", "TEMP": loc.sandbox, "TMP": loc.sandbox}
    previous = {key: os.environ.get(key) for key in mapping}
    try:
        for key, path in mapping.items():
            directory(path)
            os.environ[key] = str(path)
        yield
    finally:
        for key, value in previous.items():
            if value is None:
                os.environ.pop(key, None)
            else:
                os.environ[key] = value


def component_files(files, component):
    prefix = component + "/"
    return {name[len(prefix):]: value for name, value in files.items() if name.startswith(prefix)}


def previous_files(receipt, component):
    # 新增技能若未受旧版管理，即使同名目录内容完全相同，也不能接管。
    if receipt:
        return component_files(receipt["files"], component) or None
    return None


def receipt_for(loc, version, files, shortcut):
    return {"product": PRODUCT, "schema": 1, "sandbox": bool(loc.sandbox),
            "version": version, "files": files, "shortcut": shortcut}


def read_receipt(loc, code, tip):
    def unique_keys(pairs):
        result = dict(pairs)
        if len(result) != len(pairs):
            raise ValueError("duplicate receipt key")
        return result

    try:
        data = json.loads(read_small(loc.receipt, code, "已有同名目录，缺少安装记录。", tip)
                          .decode("utf-8"), object_pairs_hook=unique_keys)
    except (UnicodeError, ValueError, RecursionError) as exc:
        raise Problem(code, "安装记录已损坏。", tip) from exc
    require(isinstance(data, dict) and type(data.get("schema")) is int and data["schema"] == 1
            and data.get("product") == PRODUCT
            and data.get("sandbox") is bool(loc.sandbox)
            and set(data) == {"schema", "product", "sandbox", "version", "files", "shortcut"}
            and (data["shortcut"] is None or
                 (isinstance(data["shortcut"], str) and DIGEST.fullmatch(data["shortcut"]))),
            code, "同名目录的安装记录不匹配。", tip)
    version = parse_version(data["version"], code, tip)
    if version in ((1, 0, 0), (1, 1, 0)):
        skills = LEGACY_SKILLS
    elif version in ((1, 2, 0), (1, 2, 1)):
        skills = DOCTOR_SKILLS
    else:
        require(version >= ASK_VERSION, code, "无法识别旧版安装记录。", tip)
        skills = SKILLS
    validate_files(data["files"], code, tip, version=version, skills=skills)
    return data


def current(loc, verifying=False, *, locked=False):
    code, tip = (7, VERIFY_HELP) if verifying else (5, CONFLICT_HELP)
    exists = directory(loc.home, code, tip)
    require(exists or not verifying, 7, "未找到受管安装。", "请先运行 --check 和 --install。")
    if not locked:
        require(not inspect(loc.home / LOCK, code, tip), code,
                "发现正在进行或中断的安装。", "请等待安装结束。若曾异常中断，保留备份并人工核对后再操作。")
    data = read_receipt(loc, code, tip) if exists else None
    for component, target in loc.components():
        previous = previous_files(data, component)
        if previous is None:
            require(not inspect(target, code, tip), code, "已有同名文件或技能目录。", tip)
        else:
            require(inventory(target, code, tip) == previous,
                    code, "受管文件缺失、多余或已被修改。", tip)
    if loc.shortcut:
        info = inspect(loc.shortcut, code, tip)
        saved = data and data["shortcut"]
        path = loc.shortcut
        if saved and not verifying and not info:
            # The 1.x receipt records the link digest, not its display name.
            path = loc.previous_shortcut
            info = inspect(path, code, tip)
        if info:
            require(saved and stat.S_ISREG(info.st_mode) and saved == digest(path),
                    code, "桌面已有其他同名快捷方式或文件。", tip)
            try:
                require(shortcut_valid(path, loc.exe), code, "快捷方式目标不匹配。", tip)
            except OSError as exc:
                raise Problem(code, "无法读取快捷方式。", tip) from exc
        elif verifying:
            raise Problem(7, "未找到桌面快捷方式。", "若安装时指定了 --no-shortcut，请自检时也加上该选项。")
    return data


def validate_installed(loc, version, files, *, locked=False):
    data = current(loc, True, locked=locked)
    require(data and data["version"] == version and data["files"] == files,
            7, "未安装该版本或安装内容与当前发行包不一致。", VERIFY_HELP)


def same_content(path, expected):
    if isinstance(expected, dict):
        return inventory(path, 6, IO_HELP) == expected
    info = inspect(path, 6, IO_HELP)
    return info and stat.S_ISREG(info.st_mode) and digest(path) == expected


def remove_backup(path, expected):
    require(same_content(path, expected), 6, "备份在操作中发生变化，已保留。", IO_HELP)
    if isinstance(expected, dict):
        dirs = set()
        for name in expected:
            file = path / name
            file.unlink()
            dirs.update(path / item for item in Path(name).parents)
        for folder in sorted(dirs, key=lambda item: len(item.parts), reverse=True):
            folder.rmdir()
    else:
        path.unlink()


@dataclass
class Change:
    source: Path
    destination: Path
    previous: dict | str | None
    backup: Path | None = None
    placed: bool = False


def temporary(parent, suffix):
    return parent / (".workbench-" + uuid.uuid4().hex + suffix)


class Transaction:
    """在目标旁边暂存，确保文件移动不跨卷。"""

    def __init__(self):
        self.created = []
        self.changes = []
        self.lock = None

    def remember(self, path):
        info = inspect(path, 6, IO_HELP)
        require(info, 6, "刚写入的文件已移动。", IO_HELP)
        self.created.append((path, info))

    def mkdir(self, folder, *, exclusive=False):
        if directory(folder):
            require(not exclusive, 5, "目标目录已被占用。", CONFLICT_HELP)
            return
        self.mkdir(folder.parent)
        folder.mkdir()
        self.remember(folder)

    def write(self, path, data):
        require(directory(path.parent), 6, "写入位置不存在。", IO_HELP)
        with path.open("xb") as stream:
            self.remember(path)
            stream.write(data)

    def prepare(self, loc, old):
        if loc.sandbox and not directory(loc.sandbox):
            self.mkdir(loc.sandbox, exclusive=True)
            self.write(loc.sandbox / SANDBOX, SANDBOX_TAG)
        self.mkdir(loc.home, exclusive=not old)
        self.write(loc.home / LOCK, uuid.uuid4().bytes)
        self.lock = self.created[-1]
        self.mkdir(loc.skills)
        if loc.desktop:
            self.mkdir(loc.desktop)

    def stage(self, root, component, target, files):
        folder = temporary(target.parent, ".new")
        self.mkdir(folder, exclusive=True)
        for name in files:
            source = root / component / name
            info = inspect(source, 4, RELEASE_HELP)
            require(info and stat.S_ISREG(info.st_mode), 4, "发行文件在安装时发生变化。", RELEASE_HELP)
            destination = folder / name
            self.mkdir(destination.parent)
            with source.open("rb") as src, destination.open("xb") as dst:
                self.remember(destination)
                while block := src.read(1024 * 1024):
                    dst.write(block)
        require(inventory(folder, 4, RELEASE_HELP) == files, 4, "暂存文件校验失败。", RELEASE_HELP)
        return folder

    def replace(self, source, destination, previous):
        change = Change(source, destination, previous)
        self.changes.append(change)
        if previous is not None:
            require(same_content(destination, previous), 5, "目标在安装期间已变动。", CONFLICT_HELP)
            backup = temporary(destination.parent, ".backup")
            destination.rename(backup)
            change.backup = backup
        else:
            require(not inspect(destination), 5, "安装期间出现同名文件。", CONFLICT_HELP)
        # 在 Windows 上，若其他进程占用目标位置，重命名会失败。
        source.rename(destination)
        change.placed = True

    @staticmethod
    def discard(path, info):
        now = inspect(path, 6, IO_HELP)
        if now is None:
            return
        require(os.path.samestat(now, info), 6, "临时文件归属发生变化，已保留。", IO_HELP)
        if stat.S_ISDIR(now.st_mode):
            path.rmdir()
        else:
            path.unlink()

    def rollback(self):
        for item in reversed(self.changes):
            if item.placed:
                item.destination.rename(item.source)
            if item.backup:
                item.backup.rename(item.destination)
        for path, info in reversed(self.created):
            self.discard(path, info)

    def finish(self):
        try:
            for item in self.changes:
                if item.backup:
                    remove_backup(item.backup, item.previous)
        finally:
            self.discard(*self.lock)


def install(root, loc, version, files, old):
    transaction = Transaction()
    try:
        transaction.prepare(loc, old)
        if old:
            require(read_receipt(loc, 5, CONFLICT_HELP) == old, 5, "安装记录已变动。", CONFLICT_HELP)
        old_hash = digest(loc.receipt) if old else None
        staged = []
        for component, target in loc.components():
            previous = previous_files(old, component)
            incoming = component_files(files, component)
            if incoming != previous:
                staged.append((transaction.stage(root, component, target, incoming), target, previous))
        for operation in staged:
            transaction.replace(*operation)
        shortcut = old and old["shortcut"]
        if loc.shortcut and shortcut and not inspect(loc.shortcut) and inspect(loc.previous_shortcut):
            # Same executable path. Rename only the verified managed link inside
            # the transaction, so a failed post-install check restores its name.
            legacy = loc.previous_shortcut
            require(digest(legacy) == shortcut and shortcut_valid(legacy, loc.exe), 5,
                    "原快捷方式在升级期间已变动。", CONFLICT_HELP)
            transaction.replace(legacy, loc.shortcut, None)
        if loc.shortcut and not inspect(loc.shortcut):
            path = temporary(loc.desktop, ".lnk")
            require(not inspect(path), 5, "临时快捷方式被占用。", CONFLICT_HELP)
            if loc.sandbox:
                transaction.mkdir(loc.home.parent / "Microsoft" / "Windows" / "Caches")
            try:
                create_shortcut(path, loc.exe)
            finally:
                if inspect(path):
                    transaction.remember(path)
            shortcut = digest(path)
            transaction.replace(path, loc.shortcut, None)
        receipt = receipt_for(loc, version, files, shortcut)
        temp = temporary(loc.home, ".json")
        transaction.write(temp, (json.dumps(receipt, ensure_ascii=False, sort_keys=True) + "\n").encode("utf-8"))
        transaction.replace(temp, loc.receipt, old_hash)
        validate_installed(loc, version, files, locked=True)
    except (Exception, KeyboardInterrupt) as error:
        try:
            transaction.rollback()
        except (Exception, KeyboardInterrupt) as rollback_error:
            raise Problem(6, "安装中断，未能完整回滚。", "请保留 .workbench-* 备份，人工核对后再操作。") from rollback_error
        if isinstance(error, Problem):
            raise
        raise Problem(6, "写入失败，已回滚本次改动。", IO_HELP) from error
    try:
        transaction.finish()
    except (Exception, KeyboardInterrupt) as error:
        raise Problem(6, "安装已验证，但临时备份未清理完毕。", "请保留剩余备份，核对后运行 --verify。") from error


def run(root, args):
    check_python()
    version, files = release(root)
    runtime = desktop_runtime()
    loc = locations(args.sandbox_root, args.no_shortcut)
    # 包括测试沙盒在内，解压后的发行目录都应保持原样。
    targets = [loc.home, *(path for _, path in loc.components()), loc.shortcut, loc.previous_shortcut, loc.sandbox]
    for target in filter(None, targets):
        require(not target.is_relative_to(root) and not root.is_relative_to(target),
                5, "发行包与安装目录重叠。", "请将发行包解压到安装目录以外的独立目录。")
    with shell_environment(loc):
        return perform(root, args, runtime, version, files, loc)


def perform(root, args, runtime, version, files, loc):
    action = args.action
    result = dict(ok=True, code=0, action=action, version=version, files=len(files),
                  runtime=runtime, webview2=registered_webview(), sandbox=bool(loc.sandbox), shortcut=bool(loc.shortcut))
    if action == "verify":
        validate_installed(loc, version, files)
        return result | dict(state="verified", message="受管文件和所选快捷方式核验通过。", next="")
    old = current(loc)
    if old:
        previous = parse_version(old["version"], 5, CONFLICT_HELP)
        incoming = parse_version(version, 4, RELEASE_HELP)
        require(incoming >= previous, 5, "拒绝降级现有安装。", "请使用当前版本或更新版本的发行包。")
        same = previous == incoming
        require(not same or (old["version"] == version and old["files"] == files),
                5, "同版本的安装内容不一致。", "请检查发行包来源和版本，勿覆盖现有安装。")
        if not same:
            tip = "请关闭工作台，确认要升级后运行 --upgrade。"
            if action == "check":
                return result | dict(state="upgrade-available", message="预检通过，已有受管旧版本。", next=tip)
            require(action == "upgrade", 5, "需要明确指定升级。", tip)
        elif not loc.shortcut or inspect(loc.shortcut):
            return result | dict(state="unchanged", message="已安装该版本，核验通过，未改动文件。", next="")
    else:
        require(action != "upgrade", 5, "未找到受管安装。", "请先运行 --check 和 --install。")
    if action == "check":
        return result | dict(state="ready", message="预检通过，未写入文件。", next="请运行 --install。")
    install(root, loc, version, files, old)
    state = "upgraded" if old and old["version"] != version else "installed"
    return result | dict(state=state, message="安装完成且自检通过。", next="可运行 --verify 再次核验。")


class Parser(argparse.ArgumentParser):
    def error(self, message):
        raise Problem(2, "命令参数不合法。", "请使用 --help 查看安装器参数。")


def parse_args(argv):
    parser = Parser(prog="install.py", allow_abbrev=False, description="团队进度本地安装器")
    group = parser.add_mutually_exclusive_group(required=True)
    for action, description in (("check", "只读预检"), ("install", "安装或核对当前版本"),
                                ("verify", "只读安装自检"), ("upgrade", "升级到更高版本")):
        group.add_argument("--" + action, action="store_const", const=action,
                           dest="action", help=description)
    parser.add_argument("--sandbox-root", metavar="PATH", help="新建本地绝对目录，或复用本工具的测试根")
    parser.add_argument("--no-shortcut", action="store_true", help="跳过桌面快捷方式的创建和检查")
    return parser.parse_args(argv)


def main(argv=None):
    action = None
    try:
        args = parse_args(argv)
        action = args.action
        result = run(Path(__file__).absolute().parent, args)
    except Problem as error:
        result = dict(ok=False, code=error.code, action=action, message=str(error), next=error.next)
    except (OSError, ValueError, OverflowError, ctypes.ArgumentError, KeyboardInterrupt):
        result = dict(ok=False, code=7 if action == "verify" else 6, action=action,
                      message="无法完成本地文件检查或操作。", next=IO_HELP)
    # Windows PowerShell 5.1 可能按本地代码页解码原生程序的管道输出。
    print(json.dumps(result, ensure_ascii=not sys.stdout.isatty(), sort_keys=True))
    return result["code"]


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
