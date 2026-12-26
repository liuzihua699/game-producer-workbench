"""发行清单、重复构建、安装器兼容性和拒绝覆盖的离线测试。"""

import hashlib
import os
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SCRIPT = ROOT / "tools/package.py"
ARCHIVE = "GameProducerWorkbench-win-x64.zip"
EXE = "GameProducerWorkbench.exe"
HOST = "TeamProgress.exe"
MANIFEST = "SHA256SUMS.txt"


class PackageTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="打包 回归 ")
        self.addCleanup(temporary.cleanup)
        self.home = Path(temporary.name).resolve()
        self.repo = self.home / "源目录"
        self.script = self.repo / "tools/package.py"
        self.script.parent.mkdir(parents=True)
        shutil.copyfile(SCRIPT, self.script)
        self.exe = self.home / "编译 结果" / HOST
        self.exe.parent.mkdir()
        self.exe.write_bytes(b"build fixture")
        definition = runpy.run_path(str(self.script))
        self.names = definition["FILES"]
        self.sidecars = definition["DESKTOP_FILES"]
        for name in self.sidecars:
            path = self.exe.parent / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(("sidecar:" + name).encode())
        for name in self.names:
            file = self.repo / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(name.encode())
        (self.repo / "VERSION").write_bytes(b"2.0.0\n")
        shutil.copyfile(ROOT / "install.py", self.repo / "install.py")

    def package(self, output, *, exe=None, reject=None):
        result = subprocess.run(
            [sys.executable, "-I", "-B", "-S", "-X", "utf8", self.script,
             "--exe", exe or self.exe, "--output", output],
            cwd=self.home, capture_output=True, text=True, encoding="utf-8", timeout=30)
        self.assertNotIn("Traceback", result.stderr)
        if reject is None:
            self.assertEqual(result.returncode, 0, result.stderr)
        else:
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(reject, result.stderr)

    def test_english_names_chinese_descriptions_and_command_only_prompts(self):
        folders = [Path(name).parent for name in self.names if name.endswith("/SKILL.md")]
        self.assertEqual(len(folders), 16)
        for folder in folders:
            with self.subTest(skill=folder.name):
                title = folder.name.replace("-", " ").title()
                skill = (ROOT / folder / "SKILL.md").read_text(encoding="utf8").splitlines()
                menu = (ROOT / folder / "agents/openai.yaml").read_text(encoding="utf8").splitlines()
                self.assertEqual(skill[:2], ["---", "name: " + folder.name])
                self.assertRegex(skill[2], r"^description: .*[\u4e00-\u9fff]")
                self.assertEqual(skill[3:6], ["---", "", "# " + title])
                self.assertEqual(menu[:2], ["interface:", f'  display_name: "{title}"'])
                self.assertRegex(menu[2], r'^  short_description: ".*[\u4e00-\u9fff].*"$')
                self.assertEqual(menu[3:], ['  default_prompt: "$' + folder.name + '"'])

    def test_exact_contents_and_reproducibility(self):
        for name in ("App/Production/Records/desk.json", "App/Production/Tasks/extra.json",
                     "App/Production/Desk/service/__pycache__/extra.pyc", "skills/extra/SKILL.md",
                     "skills/producer-doctor/scripts/extra.py", "skills/producer-doctor/private.log",
                     "skills/producer-ask/scripts/check.py", "skills/producer-ask/extra.md",
                     "App/Production/Desk/starter/.agents/skills/producer-help/SKILL.md",
                     "App/Production/Desk/starter/.agents/skills/producer-ask/SKILL.md",
                     "tests/extra.py", "projects.json", "App/extra.pdb"):
            extra = self.repo / name
            extra.parent.mkdir(parents=True, exist_ok=True)
            extra.write_bytes(b"unlisted")
        first, second = self.home / "首次", self.home / "第二次"
        self.package(first)
        os.utime(self.exe, (1, 1))
        os.utime(self.repo / "README.md", (1, 1))
        self.package(second)
        data = (first / ARCHIVE).read_bytes()
        self.assertEqual(data, (second / ARCHIVE).read_bytes())
        self.assertEqual({f.name for f in first.iterdir()}, {ARCHIVE, ARCHIVE + ".sha256"})
        self.assertEqual((first / (ARCHIVE + ".sha256")).read_bytes(),
                         f"{hashlib.sha256(data).hexdigest()}  {ARCHIVE}\n".encode())
        with zipfile.ZipFile(first / ARCHIVE) as package:
            names = package.namelist()
            self.assertEqual(len(names), 97)
            self.assertEqual(names, [*sorted(set(self.names)), MANIFEST])
            self.assertEqual(sum(n.startswith("App/Production/Desk/starter/") for n in names), 39)
            self.assertEqual(sum(n.startswith("App/Production/") and n.endswith(".py") for n in names), 19)
            self.assertIn("App/Production/Tools/UpdateSkills.py", names)
            project = "App/Production/Desk/starter/.agents/skills/"
            self.assertEqual({n for n in names if n.startswith(project)},
                             {f"{project}{skill}/{name}" for skill in
                              ("producer-develop", "producer-discuss", "producer-handoff", "producer-proposal",
                               "producer-prototype", "producer-workbench", "art-blender", "art-concept",
                               "art-direction", "art-pipeline", "art-review", "art-tripo")
                              for name in ("SKILL.md", "agents/openai.yaml")})
            self.assertEqual({n for n in names if n.startswith("App/Production/Art/")},
                             {f"App/Production/Art/{key}.py" for key in
                              ("BlenderBridge", "EnableArt", "blender_job", "glb_check")})
            self.assertTrue({"docs/ART.md", "docs/ART-CLI.md", "docs/BLENDER.md",
                             "docs/UPGRADE.md", "docs/images/tasks.png"} <= set(names))
            self.assertEqual({n for n in names if n.startswith("skills/")},
                             {f"skills/{skill}/{name}"
                              for skill in ("game-producer", "producer-projects", "producer-doctor", "producer-ask")
                              for name in ("SKILL.md", "agents/openai.yaml")}
                             | {"skills/producer-doctor/scripts/check.py"})
            self.assertEqual(package.read("App/" + EXE), self.exe.read_bytes())
            for sidecar in self.sidecars:
                self.assertEqual(package.read("App/" + sidecar), ("sidecar:" + sidecar).encode())
            self.assertFalse(package.comment)
            for entry in package.infolist():
                self.assertEqual(entry.date_time, (1980, 1, 1, 0, 0, 0))
                self.assertFalse(entry.extra or entry.comment or entry.create_system)
                self.assertFalse(entry.external_attr >> 16)
                self.assertNotIn("\\", entry.filename)
                self.assertNotIn("..", entry.filename.split("/"))
            expected = b"".join(f"{hashlib.sha256(package.read(n)).hexdigest()}  {n}\n".encode()
                                for n in names if n != MANIFEST)
            self.assertEqual(package.read(MANIFEST), expected)
            if sys.platform == "win32":
                extracted = self.home / "解压"
                package.extractall(extracted)
                installer = runpy.run_path(str(ROOT / "install.py"))
                version, files = installer["release"](extracted)
                self.assertEqual((version, len(files)), ("2.0.0", 84))
                (extracted / "README.md").write_bytes(b"modified")
                with self.assertRaises(installer["Problem"]):
                    installer["release"](extracted)

    def test_reject_unsafe_or_incomplete_build_and_recover(self):
        target = self.home / "新发行"
        self.package(target, exe=Path(HOST), reject="绝对路径")
        self.package(Path("output"), reject="绝对路径")
        self.package(self.home / ".." / "output", reject="绝对路径")
        self.package(target, exe=self.exe.parent / EXE, reject=HOST)
        sidecar = self.exe.parent / "TeamProgress.dll"
        sidecar.unlink()
        self.package(target, reject="缺少")
        sidecar.write_bytes(b"restored")
        self.exe.write_bytes(b"")
        self.package(target, reject="非空")
        self.exe.write_bytes(b"restored")
        image = self.repo / "docs/images/flow.png"
        image.unlink()
        self.package(target, reject="缺少")
        self.assertFalse(target.exists())
        image.write_bytes(b"image")
        (self.repo / "VERSION").write_bytes(b"invalid")
        self.package(target, reject="VERSION")
        self.assertFalse(target.exists())
        (self.repo / "VERSION").write_bytes(b"1.0.0\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.1.0\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.2.0\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.2.1\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.3.0\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.3.1\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"1.4.0\r\n")
        self.package(target, reject="VERSION")
        (self.repo / "VERSION").write_bytes(b"2.0.0\r\n")
        for name in ("skills/producer-doctor/scripts/check.py", "skills/producer-ask/SKILL.md",
                     "skills/producer-ask/agents/openai.yaml", "App/Production/Tools/UpdateSkills.py",
                     "App/Production/Desk/starter/.agents/skills/art-direction/SKILL.md",
                     "App/Production/Desk/starter/.agents/skills/art-direction/agents/openai.yaml"):
            script = self.repo / name
            script.unlink()
            self.package(target, reject="缺少")
            self.assertFalse(target.exists())
            script.write_bytes(b"restored")
        self.package(target)
        archive = (target / ARCHIVE).read_bytes()
        self.package(target, reject="已存在")
        self.assertEqual((target / ARCHIVE).read_bytes(), archive)

    def test_refuse_hard_link_in_allowlist(self):
        path = self.repo / "README.md"
        try:
            os.link(path, self.home / "other.md")
        except OSError as error:
            self.skipTest(f"当前文件系统不支持硬链接，{error}")
        target = self.home / "发行"
        self.package(target, reject="硬链接")
        self.assertFalse(target.exists())


if __name__ == "__main__":
    unittest.main()
