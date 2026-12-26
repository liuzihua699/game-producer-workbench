"""从源码目录和指定的 Windows 构建产物生成可复现的离线发行包。"""

import argparse
import hashlib
import os
import re
import stat
import sys
import zipfile
from contextlib import suppress
from pathlib import Path, PureWindowsPath


ROOT = Path(__file__).absolute().parents[1]
# Keep the installed executable path stable for upgrades and existing shortcuts.
EXE = "GameProducerWorkbench.exe"
HOST = "TeamProgress.exe"
DESKTOP_FILES = (
    "TeamProgress.dll", "TeamProgress.Core.dll", "TeamProgress.deps.json", "TeamProgress.runtimeconfig.json",
    "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
    "WebView2Loader.dll", "runtimes/win-x64/native/WebView2Loader.dll", "Usage.md",
    "licenses/fflate.txt", "licenses/lucide.txt", "licenses/meshoptimizer.txt",
    "licenses/shadcn-admin.txt", "licenses/third-party.md", "licenses/webview2-notice.txt", "licenses/webview2.txt",
)
ARCHIVE = "GameProducerWorkbench-win-x64.zip"
MANIFEST = "SHA256SUMS.txt"
STARTER = "App/Production/Desk/starter"
DESK_MODULES = ("__init__", "artflow", "common", "evidence", "installation", "portfolio", "projects",
                "registry", "sources", "state")
PROJECT_SKILLS = ("producer-develop", "producer-discuss", "producer-handoff",
                  "producer-proposal", "producer-prototype", "producer-workbench",
                  "art-pipeline", "art-direction", "art-concept", "art-tripo", "art-blender", "art-review")
ROLES = ("art", "visual", "design", "story", "audio", "fx", "engine", "pipeline", "qa", "release",
         "model", "techart")
SKILL_FILES = ("SKILL.md", "agents/openai.yaml")

# 新增发行文件要明确更新这份清单，不能遍历仓库、安装目录或编译输出补齐。
FILES = tuple(sorted((
    "VERSION", "install.py", "README.md", "docs/INSTALL.md",
    "docs/ART.md", "docs/ART-CLI.md", "docs/BLENDER.md", "docs/UPGRADE.md",
    *(f"docs/images/{name}.png" for name in ("board", "flow", "team", "tasks")),
    *(f"App/{name}" for name in DESKTOP_FILES),
    f"App/{EXE}", "App/Production/Tools/board.py", "App/Production/Tools/UpdateSkills.py",
    "App/Production/Desk/server.py",
    "App/Production/Desk/studio.py", "App/Production/Desk/art.py",
    *(f"App/Production/Art/{name}.py" for name in ("EnableArt", "BlenderBridge", "blender_job", "glb_check")),
    *(f"App/Production/Desk/service/{name}.py" for name in DESK_MODULES),
    f"{STARTER}/AGENTS.md", f"{STARTER}/Production/Start.md",
    f"{STARTER}/Production/Desk/catalog/roles.json",
    *(f"{STARTER}/.agents/skills/{skill}/{name}"
      for skill in PROJECT_SKILLS for name in SKILL_FILES),
    *(f"{STARTER}/.codex/agents/game_{role}.toml" for role in ROLES),
    *(f"skills/{skill}/{name}"
      for skill in ("game-producer", "producer-projects", "producer-doctor", "producer-ask")
      for name in SKILL_FILES),
    "skills/producer-doctor/scripts/check.py",
)))


def inspect(path, *, output=False):
    """按路径逐级检查，避免通过别名、目录联接或硬链接打包其他位置的数据。"""
    if (not path.is_absolute() or path == Path(path.anchor) or str(path).startswith(("\\\\", "//"))
            or any(p.endswith((" ", ".")) or re.search(r'[\x00-\x1f<>:"|?*]', p)
                   or PureWindowsPath(p).is_reserved() for p in path.parts[1:])):
        raise ValueError(f"需要本机绝对路径，不能包含上级路径或设备名：{path}")
    if os.name == "nt":
        import ctypes
        if ctypes.windll.kernel32.GetDriveTypeW(path.anchor) not in (2, 3):
            raise ValueError("仅支持本机磁盘")
    item = Path(path.anchor)
    for part in path.parts[1:]:
        item /= part
        try:
            info = item.lstat()
        except FileNotFoundError:
            if output:
                return
            raise ValueError(f"缺少发行文件：{path}") from None
        if (stat.S_ISLNK(info.st_mode) or
                getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
            raise ValueError(f"不允许链接或重解析点：{item}")
        if item != path and not stat.S_ISDIR(info.st_mode):
            raise ValueError(f"上级路径不是目录：{item}")
    if output:
        raise ValueError("输出位置已存在，请指定一个新目录")
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not info.st_size:
        raise ValueError(f"发行文件须为非空普通文件，禁止硬链接：{path}")
    return info


def add(archive, name, data):
    # 固定 DOS 文件属性、时间和存储方式，不带源目录、用户权限或压缩库版本差异。
    entry = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
    entry.create_system = 0
    entry.external_attr = 0x20
    archive.writestr(entry, data, compress_type=zipfile.ZIP_STORED)


def build(exe, output):
    if exe.name != HOST:
        raise ValueError(f"--exe 必须指向 {HOST}")
    inspect(output, output=True)
    sources = {name: exe if name == f"App/{EXE}" else ROOT / name for name in FILES}
    sources.update({f"App/{name}": exe.parent / name for name in DESKTOP_FILES})
    stamps = {name: inspect(path) for name, path in sources.items()}
    archive = output / ARCHIVE
    checksum = output / (ARCHIVE + ".sha256")
    created = {}
    output.mkdir(parents=True, exist_ok=False)
    try:
        with archive.open("xb") as target:
            created[archive] = os.fstat(target.fileno())
            with zipfile.ZipFile(target, "w") as package:
                lines = []
                for name, path in sources.items():
                    with path.open("rb") as source:
                        data = source.read()
                        info = os.fstat(source.fileno())
                    old = stamps[name]
                    if (not os.path.samestat(old, info) or info.st_nlink != 1 or len(data) != old.st_size
                            or info.st_size != old.st_size or info.st_mtime_ns != old.st_mtime_ns):
                        raise ValueError(f"读取期间发行文件发生变化：{name}")
                    if name == "VERSION" and data not in (b"2.0.0", b"2.0.0\n", b"2.0.0\r\n"):
                        raise ValueError("VERSION 应为 2.0.0")
                    add(package, name, data)
                    lines.append(f"{hashlib.sha256(data).hexdigest()}  {name}\n")
                add(package, MANIFEST, "".join(lines).encode("utf-8"))
        with archive.open("rb") as source:
            digest = hashlib.file_digest(source, "sha256").hexdigest()
        with checksum.open("xb") as target:
            created[checksum] = os.fstat(target.fileno())
            target.write(f"{digest}  {ARCHIVE}\n".encode("ascii"))
        return digest
    except BaseException:
        # 失败只清理本次独占创建且身份未变的两个文件，保留并发出现的其他内容。
        for path, info in created.items():
            with suppress(OSError):
                if os.path.samestat(info, path.lstat()):
                    path.unlink()
        with suppress(OSError):
            output.rmdir()
        raise


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--exe", type=Path, required=True, help=f"{HOST} 的本机绝对路径，旁边须有完整发布依赖")
    parser.add_argument("--output", type=Path, required=True, help="尚不存在的本机输出目录绝对路径")
    args = parser.parse_args()
    try:
        digest = build(args.exe, args.output)
    except (OSError, ValueError, zipfile.LargeZipFile) as error:
        sys.exit(f"打包未完成：{error}")
    print(f"{digest}  {ARCHIVE}")


if __name__ == "__main__":
    main()
