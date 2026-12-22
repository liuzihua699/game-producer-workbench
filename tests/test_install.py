"""Offline Windows tests. All installation targets are disposable test directories."""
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
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="工作台 offline ")
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.package = self.base / "release"
        self.sandbox = self.base / "sandbox 测试"
        self.home = self.sandbox / "LocalAppData" / installer.PRODUCT
        self.skills = self.sandbox / "UserProfile" / ".agents" / "skills"
        self.shortcut = self.sandbox / "Desktop" / installer.SHORTCUT
        self.sentinel = self.base / "must-not-execute"
        self.package.mkdir()
        shutil.copyfile(SCRIPT, self.package / "install.py")
        for key in ("App/" + installer.EXE, "App/Production/Desk/server.py",
                    "App/Production/Desk/Templates/项目/board.py",
                    "skills/game-producer/SKILL.md", "skills/producer-projects/SKILL.md",
                    "skills/game-producer/agents/openai.yaml",
                    "skills/producer-projects/agents/openai.yaml",
                    "README.md", "docs/说明.md", "json.py"):
            path = self.package / key
            path.parent.mkdir(exist_ok=True, parents=True)
            if path.suffix == ".py":
                path.write_bytes(b'raise RuntimeError("never execute package or project Python code")\n')
            else:
                path.write_bytes(key.encode())
        (self.base / "json.py").write_text(
            f"open({str(self.sentinel)!r}, 'w').close()\n", encoding="utf-8")
        self.version("1.0.0")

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
        self.version("1.0.0")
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
                     self.skills / "producer-projects" / "SKILL.md"]:
            with self.subTest(name=path.name):
                original = path.read_bytes()
                path.write_bytes(b"user modification")
                self.invoke("--verify", code=7)
                self.invoke("--install", code=5)
                self.assertEqual(path.read_bytes(), b"user modification")
                path.write_bytes(original)
        (self.home / "App" / "unknown").mkdir()
        self.version("1.0.1")
        self.invoke("--upgrade", code=5)
        self.assertTrue((self.home / "App" / "unknown").is_dir())

    def test_explicit_upgrade_protects_projects_and_appearance(self):
        self.invoke("--upgrade", code=5)
        self.invoke("--install")
        keep = [self.home / "projects.json", self.home / "appearance.json",
                self.skills / "other-skill" / "SKILL.md", self.sandbox / "project" / "project.md"]
        for path in keep:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"private user content")
        before = snapshot(self.sandbox)
        self.version("1.1.2")
        self.assertEqual(self.invoke("--check")["state"], "upgrade-available")
        self.invoke("--install", code=5)
        self.invoke("--verify", code=7)
        self.assertEqual(snapshot(self.sandbox), before)
        self.assertEqual(self.invoke("--upgrade")["state"], "upgraded")
        self.invoke("--verify")
        for path in keep:
            self.assertEqual(path.read_bytes(), b"private user content")
        self.assertFalse(any(".backup" in str(p) for p in self.sandbox.rglob("*")))
        self.version("1.0.0")
        self.invoke("--upgrade", code=5)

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
        self.version("2.0.0")
        failed("--upgrade")
        self.assertEqual(snapshot(self.sandbox), before)
        self.version("1.0.0")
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
