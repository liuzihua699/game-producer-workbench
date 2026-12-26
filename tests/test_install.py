"""Windows 离线安装测试，仅在临时目录内操作。"""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[1] / "install.py"
SPEC = importlib.util.spec_from_file_location("workbench_installer", SCRIPT)
installer = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = installer
SPEC.loader.exec_module(installer)


def snapshot(folder):
    return {path.relative_to(folder).as_posix(): (path.read_bytes(), path.stat().st_mtime_ns)
            for path in folder.rglob("*") if path.is_file()}


def read_only_snapshot(folder):
    return snapshot(folder), {path.relative_to(folder).as_posix(): path.stat().st_mtime_ns
                              for path in folder.rglob("*") if path.is_dir()}


def manifest(folder):
    entries = []
    for path in sorted(folder.rglob("*")):
        if path.is_file() and path.name != installer.MANIFEST:
            entries.append(hashlib.sha256(path.read_bytes()).hexdigest()
                           + "  " + path.relative_to(folder).as_posix() + "\n")
    (folder / installer.MANIFEST).write_bytes("".join(entries).encode())


@unittest.skipUnless(sys.platform == "win32" and sys.version_info[:2] == (3, 12),
                     "Windows x64 Python 3.12 required")
class InstallTests(unittest.TestCase):
    def use_sandbox(self, name):
        self.sandbox = self.base / name
        self.home = self.sandbox / "LocalAppData" / installer.PRODUCT
        self.skills = self.sandbox / "UserProfile" / ".agents" / "skills"
        self.doctor = self.skills / "producer-doctor"
        self.ask = self.skills / "producer-ask"
        self.shortcut = self.sandbox / "Desktop" / installer.SHORTCUT

    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="工作台 offline ")
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.package = self.base / "release"
        self.use_sandbox("sandbox 测试")
        self.sentinel = self.base / "must-not-execute"
        self.package.mkdir()
        shutil.copyfile(SCRIPT, self.package / "install.py")
        for key in ("App/" + installer.EXE, "App/Production/Desk/server.py",
                    *installer.DIRECTION_COMPONENTS, *installer.DESKTOP_COMPONENTS,
                    "App/Production/Desk/Templates/项目/board.py",
                    "skills/game-producer/SKILL.md", "skills/producer-projects/SKILL.md",
                    "skills/game-producer/agents/openai.yaml",
                    "skills/producer-projects/agents/openai.yaml",
                    "skills/producer-doctor/SKILL.md", "skills/producer-doctor/agents/openai.yaml",
                    "skills/producer-doctor/scripts/check.py",
                    "skills/producer-ask/SKILL.md", "skills/producer-ask/agents/openai.yaml",
                    "README.md", "docs/说明.md", "json.py"):
            path = self.package / key
            path.parent.mkdir(exist_ok=True, parents=True)
            if path.suffix == ".py":
                path.write_bytes(b'raise RuntimeError("never execute package or project Python code")\n')
            else:
                path.write_bytes(key.encode())
        (self.base / "json.py").write_text(
            f"open({str(self.sentinel)!r}, 'w').close()\n", encoding="utf-8")
        self.version("2.0.0")

    def version(self, number):
        (self.package / "VERSION").write_bytes((number + "\n").encode())
        (self.package / "App" / installer.EXE).write_bytes(b"mock EXE " + number.encode())
        (self.package / "skills/game-producer/SKILL.md").write_bytes(b"mock skill " + number.encode())
        manifest(self.package)

    def invoke(self, action, *options, code=0, root=None):
        env = dict(os.environ, TEMP=str(self.base), TMP=str(self.base),
                   PYTHONPATH=str(self.base), PRIVATE_SENTINEL="test-secret-never-log",
                   LOCALAPPDATA=str(self.base / "unused-local"),
                   USERPROFILE=str(self.base / "unused-profile"))
        proc = subprocess.run(
            [sys.executable, "-I", "-B", "-S", "-X", "utf8", str(self.package / "install.py"),
             action, "--sandbox-root", str(root if root is not None else self.sandbox), *options],
            cwd=self.base, env=env, capture_output=True, text=True, encoding="utf-8", timeout=30)
        self.assertEqual(proc.returncode, code, proc.stdout + proc.stderr)
        self.assertEqual(proc.stderr, "")
        result = json.loads(proc.stdout)
        self.assertEqual(result["code"], code)
        self.assertEqual(result["ok"], code == 0)
        self.assertIn("next", result)
        if code:
            self.assertTrue(result["next"])
        self.assertNotIn("test-secret-never-log", proc.stdout)
        self.assertNotIn(self.base.name, proc.stdout)
        self.assertFalse(self.sentinel.exists())
        self.assertFalse((self.base / "unused-local").exists())
        self.assertFalse((self.base / "unused-profile").exists())
        return result

    def test_fresh_repeat_verify_and_shortcut(self):
        source = snapshot(self.package)
        self.assertEqual(self.invoke("--check")["state"], "ready")
        self.assertFalse(self.sandbox.exists())
        self.invoke("--verify", code=7)
        self.assertFalse(self.sandbox.exists())
        self.assertEqual(self.invoke("--install")["state"], "installed")
        self.assertTrue(self.shortcut.is_file())
        self.assertTrue(installer.shortcut_valid(self.shortcut, self.home / "App" / installer.EXE))
        self.assertEqual(sorted(p.name for p in self.skills.iterdir()), list(installer.SKILLS))
        self.assertEqual(set(snapshot(self.ask)), {"SKILL.md", "agents/openai.yaml"})
        self.assertFalse((self.home / "projects.json").exists())
        self.assertFalse((self.home / "appearance.json").exists())
        before = snapshot(self.sandbox)
        self.assertFalse(any("README.md" in name or "说明.md" in name for name in before))
        self.assertEqual(self.invoke("--install")["state"], "unchanged")
        self.assertEqual(self.invoke("--verify")["state"], "verified")
        self.assertEqual(self.invoke("--check")["state"], "unchanged")
        self.assertEqual(snapshot(self.sandbox), before)
        self.assertEqual(source, snapshot(self.package))

    def test_without_shortcut_and_add_later(self):
        self.invoke("--install", "--no-shortcut")
        self.invoke("--verify", "--no-shortcut")
        self.assertFalse(self.shortcut.parent.exists())
        self.invoke("--verify", code=7)
        self.invoke("--install")
        self.assertTrue(self.shortcut.exists())
        self.invoke("--verify")

    def test_cp936_json_pipe_and_interactive_chinese(self):
        for action, code, message, next_step in (
            ("--check", 0, "预检通过，未写入文件。", "请运行 --install。"),
            ("--verify", 7, "未找到受管安装。", "请先运行 --check 和 --install。"),
        ):
            with self.subTest(action=action):
                args = [action, "--sandbox-root", str(self.sandbox)]
                script = str(self.package / "install.py")
                proc = subprocess.run([sys.executable, "-I", "-B", "-S", "-X", "utf8", script, *args],
                                      cwd=self.base, capture_output=True, timeout=30)
                self.assertEqual(proc.returncode, code)
                self.assertEqual(proc.stderr, b"")
                self.assertTrue(proc.stdout.isascii())
                result = json.loads(proc.stdout.decode("cp936"))
                self.assertEqual((result["code"], result["message"], result["next"]),
                                 (code, message, next_step))
                console = io.StringIO()
                with mock.patch.object(installer, "__file__", script), \
                        mock.patch.object(console, "isatty", return_value=True), \
                        contextlib.redirect_stdout(console):
                    self.assertEqual(installer.main(args), code)
                self.assertIn(message, console.getvalue())
                self.assertEqual(json.loads(console.getvalue()), result)
        self.assertFalse(self.sandbox.exists())

    def test_untrusted_paths_and_argument_errors(self):
        self.invoke("--install", "--verify", code=2)
        self.invoke("--install", root="relative", code=2)
        self.invoke("--install", root=self.base / ".." / "unsafe", code=2)
        self.invoke("--install", root=r"\\invalid.example\share\folder", code=2)
        self.invoke("--install", root=self.package / "nested", code=5)
        self.sandbox.mkdir()
        self.invoke("--install", code=5)
        self.assertEqual(list(self.sandbox.iterdir()), [])

    def test_source_only_missing_extra_and_modified_files(self):
        exe = self.package / "App" / installer.EXE
        exe.unlink()
        self.assertIn("Release", self.invoke("--check", code=4)["next"])
        self.version("2.0.0")
        (self.package / "README.md").write_bytes(b"modified")
        self.invoke("--install", code=4)
        manifest(self.package)
        (self.package / "new.bin").write_bytes(b"extra")
        self.invoke("--install", code=4)
        manifest(self.package)
        (self.package / "skills/producer-projects/SKILL.md").unlink()
        manifest(self.package)
        self.invoke("--check", code=4)
        self.assertFalse(self.sandbox.exists())

    def test_200_release_requires_complete_desktop_and_art_direction_components(self):
        for name in installer.DIRECTION_COMPONENTS | installer.DESKTOP_COMPONENTS:
            with self.subTest(name=name):
                file = self.package / name
                original = file.read_bytes()
                file.unlink()
                manifest(self.package)
                self.invoke("--install", code=4)
                self.assertFalse(self.sandbox.exists())
                file.write_bytes(original)
        self.version("1.3.1")
        self.invoke("--check", code=4)
        self.assertFalse(self.sandbox.exists())

    def test_manifest_paths_and_encoding(self):
        listing = self.package / installer.MANIFEST
        valid = listing.read_bytes()
        for name in ["../parent", "App/../../file", "/absolute", r"C:\file", "App/foo:stream",
                     "App/NUL.txt", "App/. /name", "app/gameproducerworkbench.exe",
                     "install.py", "SHA256SUMS.txt"]:
            with self.subTest(name=name):
                listing.write_bytes(valid + ("0" * 64 + "  " + name + "\n").encode())
                self.invoke("--install", code=4)
        for content in [valid.replace(b"\n", b"\r\n"), b"\xef\xbb\xbf" + valid, b"\xff"]:
            listing.write_bytes(content)
            self.invoke("--install", code=4)
        self.assertFalse(self.sandbox.exists())

    def managed_root(self):
        self.sandbox.mkdir()
        (self.sandbox / installer.SANDBOX).write_bytes(installer.SANDBOX_TAG)

    def seed_legacy(self, version="1.1.0"):
        # 旧版管理两个全局技能，1.2.0 起为三个，1.3.0 起为四个。
        self.managed_root()
        files = {}
        keys = ["App/" + installer.EXE, "App/Production/Desk/server.py",
                "App/Production/Desk/starter/.agents/skills/producer-help/SKILL.md",
                "App/Production/Desk/starter/.agents/skills/producer-help/agents/openai.yaml",
                "skills/game-producer/SKILL.md", "skills/game-producer/agents/openai.yaml",
                "skills/producer-projects/SKILL.md", "skills/producer-projects/agents/openai.yaml"]
        if version in ("1.2.0", "1.2.1", "1.3.0", "1.3.1"):
            keys.extend(["skills/producer-doctor/SKILL.md", "skills/producer-doctor/agents/openai.yaml",
                         "skills/producer-doctor/scripts/check.py"])
        if version in ("1.3.0", "1.3.1"):
            keys = [key for key in keys if "/producer-help/" not in key]
            keys.extend(["App/Production/Tools/UpdateSkills.py", "skills/producer-ask/SKILL.md",
                         "skills/producer-ask/agents/openai.yaml"])
        for key in keys:
            target = self.skills / key.removeprefix("skills/") if key.startswith("skills/") else self.home / key
            target.parent.mkdir(parents=True, exist_ok=True)
            content = (version + key).encode()
            target.write_bytes(content)
            files[key] = hashlib.sha256(content).hexdigest()
        data = dict(product="GameProducerWorkbench", schema=1, sandbox=True,
                    version=version, files=files, shortcut=None)
        (self.home / installer.RECEIPT).write_bytes(json.dumps(data).encode())

    def test_legacy_upgrade_after_interrupted_commit(self):
        for version in ("1.0.0", "1.1.0", "1.2.0", "1.2.1", "1.3.0", "1.3.1"):
            with self.subTest(version=version):
                self.use_sandbox(version)
                self.seed_legacy(version)
                before = read_only_snapshot(self.sandbox)
                self.assertEqual(self.invoke("--check", "--no-shortcut")["state"], "upgrade-available")
                self.invoke("--install", "--no-shortcut", code=5)
                self.invoke("--verify", "--no-shortcut", code=7)
                self.assertEqual(read_only_snapshot(self.sandbox), before)
                args = installer.parse_args(["--upgrade", "--no-shortcut", "--sandbox-root", str(self.sandbox)])

                placed = []

                def interrupt(*args, **kwargs):
                    placed.append(((self.doctor / "scripts/check.py").exists(),
                                   (self.ask / "agents/openai.yaml").exists(),
                                   json.loads((self.home / installer.RECEIPT).read_bytes())["version"]))
                    raise KeyboardInterrupt

                with mock.patch.object(installer, "validate_installed", side_effect=interrupt):
                    with self.assertRaisesRegex(installer.Problem, "已回滚"):
                        installer.run(self.package, args)
                self.assertEqual(placed, [(True, True, "2.0.0")])
                after = read_only_snapshot(self.sandbox)
                self.assertEqual(after[0], before[0])
                self.assertEqual(after[1].keys(), before[1].keys())
                self.assertEqual(self.invoke("--upgrade", "--no-shortcut")["state"], "upgraded")
                self.assertEqual(self.invoke("--verify", "--no-shortcut")["state"], "verified")
                self.assertEqual(set(snapshot(self.doctor)), {"SKILL.md", "agents/openai.yaml", "scripts/check.py"})
                self.assertEqual(set(snapshot(self.ask)), {"SKILL.md", "agents/openai.yaml"})
                self.assertEqual(self.invoke("--check", "--no-shortcut")["state"], "unchanged")

    def test_refuse_unmanaged_ask_including_matching_bytes_and_forged_ownership(self):
        for version in (None, "1.0.0", "1.1.0", "1.2.0", "1.2.1"):
            with self.subTest(version=version):
                self.use_sandbox(version or "fresh")
                if version:
                    self.seed_legacy(version)
                else:
                    self.managed_root()
                source = self.package / "skills/producer-ask"
                shutil.copytree(source, self.ask)
                before = read_only_snapshot(self.sandbox)
                self.invoke("--check", code=5)
                self.invoke("--upgrade" if version else "--install", code=5)
                self.assertEqual(read_only_snapshot(self.sandbox), before)
                if version:
                    receipt = self.home / installer.RECEIPT
                    data = json.loads(receipt.read_bytes())
                    for name in snapshot(source):
                        data["files"]["skills/producer-ask/" + name] = installer.digest(source / name)
                    receipt.write_bytes(json.dumps(data).encode())
                    before = read_only_snapshot(self.sandbox)
                    self.invoke("--upgrade", code=5)
                    self.assertEqual(read_only_snapshot(self.sandbox), before)

    def test_reject_non_release_ask_files_and_incomplete_receipts(self):
        ask = self.package / "skills/producer-ask"
        for name in ("SKILL.md", "agents/openai.yaml"):
            path = ask / name
            original = path.read_bytes()
            path.unlink()
            manifest(self.package)
            self.invoke("--install", code=4)
            path.write_bytes(original)
        extra = ask / "extra.py"
        extra.write_bytes(b"private")
        manifest(self.package)
        self.invoke("--check", code=4)
        extra.unlink()
        self.version("1.2.1")
        self.invoke("--check", code=4)
        self.assertFalse(self.sandbox.exists())
        self.version("2.0.0")
        self.seed_legacy("1.2.1")
        receipt = self.home / installer.RECEIPT
        data = json.loads(receipt.read_bytes())
        for version in ("1.2.2", "1.3.0", "1.3.1", "1.4.0"):
            data["version"] = version
            receipt.write_bytes(json.dumps(data).encode())
            before = read_only_snapshot(self.sandbox)
            self.invoke("--upgrade", code=5)
            self.invoke("--verify", code=7)
            self.assertEqual(read_only_snapshot(self.sandbox), before)

    def test_legacy_refuses_existing_doctor_or_missing_managed_skill(self):
        import _winapi
        self.seed_legacy()
        self.doctor.mkdir()
        self.invoke("--check", code=5)
        self.invoke("--upgrade", code=5)
        self.doctor.rmdir()
        outside = self.base / "custom"
        shutil.copytree(self.package / "skills/producer-doctor", outside)
        before = snapshot(outside)
        _winapi.CreateJunction(str(outside), str(self.doctor))
        try:
            self.invoke("--check", code=5)
            self.invoke("--upgrade", code=5)
        finally:
            self.doctor.rmdir()
        self.assertEqual(snapshot(outside), before)
        outside.rename(self.doctor)
        # 即使内容完全相同，未受旧版管理的技能也不属于旧安装。
        before = read_only_snapshot(self.sandbox)
        self.invoke("--check", code=5)
        self.invoke("--upgrade", code=5)
        self.assertEqual(read_only_snapshot(self.sandbox), before)
        self.doctor.rename(outside)
        skill = self.skills / "producer-projects/SKILL.md"
        for content in (b"modified", None):
            if content is None:
                skill.unlink()
            else:
                skill.write_bytes(content)
            before = read_only_snapshot(self.sandbox)
            self.invoke("--check", code=5)
            self.invoke("--upgrade", code=5)
            self.assertEqual(read_only_snapshot(self.sandbox), before)

    def test_legacy_upgrade_refuses_skill_created_during_commit(self):
        self.refuse_concurrent_skill("1.1.0", self.doctor)
        self.use_sandbox("legacy with doctor")
        self.refuse_concurrent_skill("1.2.1", self.ask)

    def refuse_concurrent_skill(self, version, target):
        self.seed_legacy(version)
        before = snapshot(self.sandbox)
        original = installer.Transaction.replace
        custom = target / "SKILL.md"

        def replace(transaction, source, destination, previous):
            if destination == target:
                target.mkdir()
                custom.write_bytes(b"new custom skill")
            original(transaction, source, destination, previous)

        args = installer.parse_args(["--upgrade", "--no-shortcut", "--sandbox-root", str(self.sandbox)])
        with mock.patch.object(installer.Transaction, "replace", replace):
            with self.assertRaises(installer.Problem) as failed:
                installer.run(self.package, args)
        self.assertEqual(failed.exception.code, 5)
        self.assertEqual(custom.read_bytes(), b"new custom skill")
        target.rename(self.base / ("retained-" + version))
        self.assertEqual(snapshot(self.sandbox), before)
        self.assertEqual(self.invoke("--upgrade", "--no-shortcut")["state"], "upgraded")
        self.invoke("--verify", "--no-shortcut")

    def test_no_partial_or_unlisted_doctor_files(self):
        doctor = self.package / "skills/producer-doctor"
        for rel in ("SKILL.md", "agents/openai.yaml", "scripts/check.py"):
            path = doctor / rel
            content = path.read_bytes()
            path.unlink()
            manifest(self.package)
            self.invoke("--check", code=4)
            path.write_bytes(content)
        extra = doctor / "scripts/private.py"
        extra.write_bytes(b"unknown")
        manifest(self.package)
        self.invoke("--install", code=4)
        self.assertFalse(self.sandbox.exists())
        extra.unlink()
        manifest(self.package)
        self.seed_legacy()
        receipt = self.home / installer.RECEIPT
        record = json.loads(receipt.read_bytes())
        receipt.write_bytes(b'{"version":"1.2.0",' + receipt.read_bytes()[1:])
        self.invoke("--check", code=5)
        record["version"] = "1.2.0"
        receipt.write_bytes(json.dumps(record).encode())
        self.invoke("--check", code=5)
        self.invoke("--verify", code=7)
        # 旧收据不能将原有定制技能纳入受管范围。
        shutil.copytree(doctor, self.doctor)
        for rel in snapshot(doctor):
            record["files"]["skills/producer-doctor/" + rel] = installer.digest(doctor / rel)
        for version in ("1.1.0", "v1.0.0", "1.1.1"):
            record["version"] = version
            receipt.write_bytes(json.dumps(record).encode())
            before = read_only_snapshot(self.sandbox)
            self.invoke("--upgrade", code=5)
            self.assertEqual(read_only_snapshot(self.sandbox), before)

    def test_unmanaged_home_skill_and_desktop_conflicts(self):
        self.managed_root()
        self.home.mkdir(parents=True)
        self.invoke("--install", code=5)
        self.home.rmdir()
        occupied = self.skills / "game-producer"
        occupied.mkdir(parents=True)
        self.invoke("--install", code=5)
        occupied.rmdir()
        self.shortcut.parent.mkdir()
        self.shortcut.write_bytes(b"other app")
        self.invoke("--install", code=5)
        self.invoke("--install", "--no-shortcut")
        self.assertEqual(self.shortcut.read_bytes(), b"other app")

    def test_refuse_linked_source_or_destination(self):
        import _winapi
        self.managed_root()
        outside = self.base / "untouched"
        outside.mkdir()
        for link in [self.package / "linked", self.sandbox / "LocalAppData"]:
            with self.subTest(link=link):
                _winapi.CreateJunction(str(outside), str(link))
                try:
                    self.invoke("--install", code=4 if link.parent == self.package else 5)
                finally:
                    link.rmdir()
                self.assertEqual(list(outside.iterdir()), [])
        os.link(self.package / "README.md", outside / "hardlink")
        self.invoke("--install", code=4)

    def test_refuse_installed_tamper_and_unknown_folders(self):
        self.invoke("--install")
        for path in [self.shortcut, self.home / "App" / installer.EXE,
                     self.skills / "producer-projects" / "SKILL.md",
                     self.ask / "SKILL.md", self.ask / "agents/openai.yaml",
                     self.doctor / "scripts/check.py"]:
            with self.subTest(name=path.name):
                original = path.read_bytes()
                path.write_bytes(b"user modification")
                self.invoke("--verify", code=7)
                self.invoke("--install", code=5)
                self.assertEqual(path.read_bytes(), b"user modification")
                path.write_bytes(original)
        (self.home / "App" / "unknown").mkdir()
        self.version("2.0.1")
        self.invoke("--upgrade", code=5)
        self.assertTrue((self.home / "App" / "unknown").is_dir())

    def test_explicit_upgrade_protects_projects_and_appearance(self):
        self.invoke("--upgrade", code=5)
        help_path = "App/Production/Desk/starter/.agents/skills/producer-help"
        self.seed_legacy("1.2.1")
        self.assertTrue((self.home / help_path / "SKILL.md").is_file())
        keep = [self.home / "projects.json", self.home / "appearance.json",
                self.skills / "other-skill" / "SKILL.md", self.sandbox / "project" / "project.md",
                self.sandbox / "project/.agents/skills/producer-help/SKILL.md",
                self.sandbox / "project/.agents/skills/producer-help/agents/openai.yaml",
                self.sandbox / "project/.agents/skills/producer-workbench/SKILL.md",
                self.sandbox / "project/.agents/skills/art-pipeline/SKILL.md",
                self.sandbox / "project/.agents/skills/art-direction/SKILL.md",
                self.sandbox / "project/Production/Start.md",
                self.sandbox / "project/Production/Desk/service/installation.py"]
        for path in keep:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"private user content")
        before = snapshot(self.sandbox)
        self.assertEqual(self.invoke("--check")["state"], "upgrade-available")
        self.invoke("--install", code=5)
        self.invoke("--verify", code=7)
        self.assertEqual(snapshot(self.sandbox), before)
        self.assertEqual(self.invoke("--upgrade")["state"], "upgraded")
        self.invoke("--verify")
        self.assertFalse((self.home / help_path).exists())
        for skill in ("producer-ask", "producer-doctor"):
            for rel in ("SKILL.md", "agents/openai.yaml"):
                self.assertEqual((self.skills / skill / rel).read_bytes(),
                                 (self.package / "skills" / skill / rel).read_bytes())
        for path in keep:
            self.assertEqual((path.read_bytes(), path.stat().st_mtime_ns),
                             before[path.relative_to(self.sandbox).as_posix()])
        self.assertFalse(any(".backup" in str(p) for p in self.sandbox.rglob("*")))
        self.version("2.0.1")
        self.invoke("--upgrade")
        self.version("2.0.0")
        self.invoke("--upgrade", code=5)

    def test_migrates_only_the_registered_legacy_link_with_rollback(self):
        self.invoke("--install")
        old = self.shortcut.with_name(installer.OLD_SHORTCUT)
        self.shortcut.rename(old)
        receipt = self.home / installer.RECEIPT
        saved = json.loads(receipt.read_bytes())
        saved["version"] = "1.4.0"
        receipt.write_text(json.dumps(saved), encoding="utf8")
        before = snapshot(self.sandbox)
        self.assertEqual(self.invoke("--check")["state"], "upgrade-available")
        args = installer.parse_args(["--upgrade", "--sandbox-root", str(self.sandbox)])
        with mock.patch.object(installer, "validate_installed", side_effect=OSError):
            with self.assertRaises(installer.Problem) as raised:
                installer.run(self.package, args)
            self.assertEqual(raised.exception.code, 6)
        self.assertEqual(snapshot(self.sandbox), before)
        self.shortcut.write_bytes(b"user link")
        self.invoke("--upgrade", code=5)
        self.assertEqual(self.shortcut.read_bytes(), b"user link")
        self.shortcut.unlink()
        self.invoke("--upgrade")
        self.invoke("--verify")
        self.assertFalse(old.exists())
        self.assertEqual(installer.digest(self.shortcut), saved["shortcut"])

    def test_failed_commit_rolls_back_first_install_and_upgrade(self):
        def failed(action):
            args = installer.parse_args([action, "--sandbox-root", str(self.sandbox)])
            with mock.patch.object(installer, "known_folder", side_effect=AssertionError), \
                    mock.patch.object(installer, "validate_installed", side_effect=OSError):
                with self.assertRaises(installer.Problem) as raised:
                    installer.run(self.package, args)
                self.assertEqual(raised.exception.code, 6)
                self.assertIn("已回滚", str(raised.exception))
        failed("--install")
        self.assertFalse(self.sandbox.exists())
        self.invoke("--install")
        before = snapshot(self.sandbox)
        self.version("2.1.0")
        failed("--upgrade")
        self.assertEqual(snapshot(self.sandbox), before)
        self.version("2.0.0")
        self.invoke("--verify")

    def test_prerequisite_diagnostics(self):
        output = io.StringIO()
        error = installer.Problem(3, "环境不满足", installer.RUNTIME_HELP)
        with mock.patch.object(installer, "__file__", str(self.package / "install.py")), \
                mock.patch.object(installer, "desktop_runtime", side_effect=error), \
                contextlib.redirect_stdout(output):
            self.assertEqual(installer.main(["--check", "--sandbox-root", str(self.sandbox)]), 3)
        self.assertIn(".NET 10 Desktop Runtime x64", json.loads(output.getvalue())["next"])
        (self.package / "App" / installer.EXE).unlink()
        with mock.patch.object(installer, "desktop_runtime", side_effect=AssertionError):
            with self.assertRaises(installer.Problem) as failed:
                installer.run(self.package, installer.parse_args(["--check", "--sandbox-root", str(self.sandbox)]))
        self.assertEqual(failed.exception.code, 4)
        self.assertIn("Release", failed.exception.next)
        self.assertFalse(self.sandbox.exists())

    def test_partial_shortcut_rollback(self):
        def interrupted(path, exe):
            path.write_bytes(b"partial shortcut")
            raise OSError("interrupted")

        args = installer.parse_args(["--install", "--sandbox-root", str(self.sandbox)])
        before = {key: os.environ.get(key) for key in ("LOCALAPPDATA", "USERPROFILE", "APPDATA", "TEMP", "TMP")}
        with mock.patch.object(installer, "create_shortcut", side_effect=interrupted):
            with self.assertRaises(installer.Problem) as failed:
                installer.run(self.package, args)
        self.assertEqual(failed.exception.code, 6)
        self.assertIn("已回滚", str(failed.exception))
        self.assertTrue(all(os.environ.get(key) == value for key, value in before.items()))
        self.assertFalse(self.sandbox.exists())


if __name__ == "__main__":
    unittest.main(verbosity=2)
