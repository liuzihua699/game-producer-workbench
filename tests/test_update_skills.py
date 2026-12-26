"""仅用独立索引、临时游戏和离线原件测试项目技能迁移。"""

import hashlib
import io
import json
import os
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from argparse import Namespace
from contextlib import chdir
from functools import lru_cache
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "App"
TOOL = "Production/Tools/UpdateSkills.py"
STUDIO = "Production/Desk/studio.py"
STARTER = "Production/Desk/starter"
START = "Production/Start.md"
SKILLS = ".agents/skills/"
HELP = SKILLS + "producer-help/"
BACKUPS = "Work/Desk/skill-upgrades"
VERSIONS = {
    "1.4.0": "56e6ce34ce5e77248ba490d80585287d057c5336",
    "1.3.1": "547876add63bfdde884fe2fa02fe5ecac78714cd",
    "1.3.0": "9655c3f2a331bd2db71bd0a8db0afd3db47f2c80",
    "1.0.0": "b9454e3276c9e7b85f633fc86a47708d286a55ab",
    "1.1.0": "4f4e825fe45bc4e98d807e7a5b1b70815daed4e2",
    "1.2.0": "7396bc618a3a51c987a1ec9cc88665f8c713868e",
    "1.2.1": "ad0d8e665344378fe9e14997b5f7b439481653da",
}
DIRECTION = SKILLS + "art-direction/"
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")


def snapshot(root):
    return {p.relative_to(root).as_posix(): (p.read_bytes(), p.stat().st_mtime_ns)
            for p in root.rglob("*") if p.is_file()}


@lru_cache
def legacy(version):
    """只取旧模板，不执行历史包中的程序。无 Git 时可指定包含 <版本>/App 的目录。"""
    directory = os.environ.get("WORKBENCH_TEST_RELEASES")
    prefix = f"App/{STARTER}/"
    if directory:
        root = Path(directory) / version / prefix
        return {name: data for name, (data, _) in snapshot(root).items()
                if name == START or name.startswith(SKILLS)}
    if not shutil.which("git") or not (ROOT / ".git").exists():
        raise unittest.SkipTest("需要历史提交或环境变量 WORKBENCH_TEST_RELEASES")
    git = ("git", "-C", str(ROOT))
    commit = VERSIONS[version]
    probe = subprocess.check_output([*git, "cat-file", "--batch-check=%(objecttype)"],
                                    input=(commit + "\n").encode(), timeout=20)
    if probe.strip() == (commit + " missing").encode():
        raise unittest.SkipTest(f"缺少 {commit}，可指定 WORKBENCH_TEST_RELEASES")
    raw = subprocess.check_output([*git, "archive", "--format=zip", commit, prefix], timeout=20)
    with zipfile.ZipFile(io.BytesIO(raw)) as archive:
        return {n[len(prefix):]: archive.read(n) for n in archive.namelist() if not n.endswith("/")
                and (n == prefix + START or n.startswith(prefix + SKILLS))}


class MenuUpdateTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="菜单更新 ")
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name).resolve()
        self.game = self.home / "本机 测试游戏"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.home / "索引/projects.json"),
                        USERPROFILE=str(self.home / "用户"), LOCALAPPDATA=str(self.home / "本机"),
                        TEMP=str(self.home), TMP=str(self.home))
        self.call("init", "--root", self.game, "--name", "测试游戏", "--key", "TT", cwd=self.home,
                  tool=APP / STUDIO)

    def call(self, *args, cwd=None, tool=APP / TOOL, reject=None):
        result = subprocess.run([*PYTHON, str(tool), *map(str, args)], cwd=cwd or self.game,
                                env=self.env, capture_output=True, encoding="utf8", timeout=30)
        self.assertNotIn("Traceback", result.stderr)
        if reject is not None:
            self.assertNotEqual(result.returncode, 0, result.stdout)
            self.assertIn(reject, result.stderr)
            return
        self.assertEqual(result.returncode, 0, result.stderr)
        return json.loads(result.stdout)

    def seed(self, version="1.2.1", *, new_art=False):
        files = legacy(version)
        self.assertEqual(len(files), {"1.0.0": 15, "1.3.0": 23, "1.3.1": 23}.get(version, 25))
        if not new_art:
            for path in (self.game / SKILLS).glob("art-*"):
                if version == "1.0.0" or path.name == "art-direction":
                    self.assertTrue(path.resolve().is_relative_to(self.game))
                    for part in ("SKILL.md", "agents/openai.yaml"):
                        (path / part).unlink(missing_ok=True)
                    (path / "agents").rmdir()
                    path.rmdir()
        for name, raw in files.items():
            path = self.game / name
            self.assertTrue(path.resolve().is_relative_to(self.game))
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(raw)

    def test_all_releases_check_apply_rollback_and_repeat(self):
        custom = self.game / "AGENTS.md"
        custom.write_bytes(b"project rules")
        other = self.game / SKILLS / "custom/SKILL.md"
        other.parent.mkdir()
        other.write_bytes(b"kept")
        for version in VERSIONS:
            with self.subTest(version=version):
                self.seed(version)
                before = snapshot(self.home)
                original = snapshot(self.game)
                report = self.call()
                self.assertEqual(self.call("--check"), report)
                self.assertEqual(report["fromVersion"], version)
                self.assertEqual(report["state"], "ready")
                expected = {n for n, data in legacy(version).items()
                            if n.startswith(HELP) or data != (APP / STARTER / n).read_bytes()}
                if version not in ("1.0.0", "1.4.0"):
                    expected.update(DIRECTION + part for part in ("SKILL.md", "agents/openai.yaml"))
                self.assertEqual(set(report["changes"]), expected)
                self.assertEqual(snapshot(self.home), before)

                result = self.call("--apply")
                self.assertEqual(result["state"], "applied")
                key = result["backup"]
                self.assertFalse((self.game / HELP).exists())
                self.assertTrue((self.game / BACKUPS / key / "complete").is_file())
                for name in report["changes"]:
                    if name.startswith(HELP):
                        self.assertFalse((self.game / name).exists())
                    else:
                        self.assertEqual((self.game / name).read_bytes(), (APP / STARTER / name).read_bytes())
                after = snapshot(self.game)
                for name in original.keys() - set(report["changes"]):
                    self.assertEqual(after[name], original[name])
                if version == "1.0.0":
                    self.assertFalse(any(n.startswith(SKILLS + "art-") for n in after))
                self.assertEqual(self.call("--apply")["state"], "unchanged")
                self.assertEqual(snapshot(self.game), after)
                self.assertEqual(self.call("--rollback", key)["state"], "rolled-back")
                restored = snapshot(self.game)
                self.assertEqual({n for n in restored if n.startswith(DIRECTION)},
                                 {n for n in original if n.startswith(DIRECTION)})
                for name, (data, _) in original.items():
                    self.assertEqual(restored[name][0], data, name)
                self.assertEqual(self.call("--rollback", key)["state"], "unchanged")
                self.assertEqual(snapshot(self.game), restored)

    def test_140_menu_backup_restores_after_reversing_desktop_update(self):
        # Build the old receipt from the pinned public templates, without
        # executing an old installer or trusting any project script.
        self.seed("1.4.0")
        project = json.loads((self.game / "Production/Desk/catalog/project.json").read_bytes())
        source, target = legacy("1.3.1"), legacy("1.4.0")
        digest = lambda b: hashlib.sha256(b).hexdigest() if b is not None else None
        changes = {n: [digest(source.get(n)), digest(target[n])] for n in sorted(target)
                   if target[n] != source.get(n)}
        receipt = dict(schema=1, version="1.4.0", project=project["id"], nonce="0" * 32,
                       fromVersion="1.3.1", changes=changes)
        raw = json.dumps(receipt).encode()
        key = digest(raw)[:32]
        folder = self.game / BACKUPS / key
        folder.mkdir(parents=True)
        (folder / "manifest.json").write_bytes(raw)
        (folder / "complete").write_bytes(b"ok\n")
        for i, name in enumerate(sorted(changes)):
            if name in source:
                (folder / f"{i}.before").write_bytes(source[name])
        result = self.call("--apply")
        self.assertEqual(set(result["changes"]), {START, SKILLS + "producer-workbench/SKILL.md"})
        self.call("--rollback", key, reject="拒绝回滚")
        self.call("--rollback", result["backup"])
        self.assertEqual(self.call("--rollback", key)["state"], "rolled-back")
        for name, data in source.items():
            self.assertEqual((self.game / name).read_bytes(), data)
        self.assertFalse((self.game / DIRECTION / "SKILL.md").exists())

    def test_131_custom_files_and_new_skill_collision_are_read_only(self):
        self.seed("1.3.1")
        for name in (SKILLS + "art-pipeline/SKILL.md", SKILLS + "producer-develop/SKILL.md",
                     DIRECTION + "SKILL.md", DIRECTION + "agents/openai.yaml", DIRECTION + "local.txt"):
            with self.subTest(name=name):
                path = self.game / name
                path.parent.mkdir(exist_ok=True, parents=True)
                path.write_bytes(b"custom")
                before = snapshot(self.home)
                self.call("--apply", reject="冲突")
                self.assertEqual(snapshot(self.home), before)
                if name in legacy("1.3.1"):
                    path.write_bytes(legacy("1.3.1")[name])
                else:
                    path.unlink()
        key = self.call("--apply")["backup"]
        changed = self.game / DIRECTION / "SKILL.md"
        changed.write_bytes(b"new content")
        before = snapshot(self.home)
        self.call("--rollback", key, reject="拒绝回滚")
        self.assertEqual(snapshot(self.home), before)

    def test_100_with_new_art_and_custom_start(self):
        self.seed("1.0.0", new_art=True)
        (self.game / START).write_bytes(b"custom")
        before = snapshot(self.game)
        result = self.call("--apply")
        self.assertEqual(result["kept"], [START])
        self.assertEqual(set(result["changes"]), legacy("1.0.0").keys() - {START})
        self.assertEqual(self.call("--rollback", result["backup"])["state"], "rolled-back")
        after = snapshot(self.game)
        for name in before.keys() - set(result["changes"]):
            self.assertEqual(after[name], before[name])

    def test_current_wrong_directory_identity_and_archive(self):
        before = snapshot(self.home)
        self.assertEqual(self.call("--apply")["state"], "unchanged")
        self.call("--apply", cwd=self.home, reject="主目录")
        self.call("--apply", cwd=self.game / "Production", reject="主目录")
        self.call("--rollback", "../outside", reject="编号")
        self.assertEqual(snapshot(self.home), before)
        profile = self.game / "Production/Desk/catalog/project.json"
        data = profile.read_bytes()
        profile.write_bytes(json.dumps(dict(json.loads(data), key="AB")).encode())
        self.call("--apply", reject="身份")
        profile.write_bytes(data)
        self.call("archive", "--project", "TT", tool=APP / STUDIO)
        self.call("--apply", reject="归档")
        self.assertFalse((self.game / BACKUPS).exists())

    def test_mixed_custom_missing_and_link_conflicts_do_not_write(self):
        self.seed()
        files = {HELP + "SKILL.md": b"custom", SKILLS + "producer-develop/agents/openai.yaml": b"",
                 SKILLS + "art-review/SKILL.md": b"custom", SKILLS + "producer-ask/SKILL.md": b"local",
                 SKILLS + "producer-prototype/SKILL.md": (APP / STARTER / SKILLS / "producer-prototype/SKILL.md").read_bytes()}
        for name, data in files.items():
            with self.subTest(name=name):
                path = self.game / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                before = snapshot(self.home)
                self.call("--apply", reject="冲突")
                self.assertEqual(snapshot(self.home), before)
                if name in legacy("1.2.1"):
                    path.write_bytes(legacy("1.2.1")[name])
                else:
                    path.unlink()
                    path.parent.rmdir()
        note = self.game / HELP / "my-notes.txt"
        note.write_bytes(b"custom")
        self.call("--apply", reject="定制")
        self.assertEqual(note.read_bytes(), b"custom")
        note.unlink()
        old = self.game / HELP / "agents/openai.yaml"
        old.unlink()
        self.call("--apply", reject="冲突")
        external = self.home / "外部文件"
        external.write_bytes(legacy("1.2.1")[HELP + "agents/openai.yaml"])
        os.link(external, old)
        self.call("--apply", reject="链接")
        self.assertFalse((self.game / BACKUPS).exists())

    def test_130_mixed_and_custom_skills_cannot_be_overwritten(self):
        self.seed("1.3.0")
        for name in (SKILLS + "producer-develop/SKILL.md", SKILLS + "art-review/agents/openai.yaml"):
            with self.subTest(path=name):
                path = self.game / name
                original = path.read_bytes()
                for invalid in (b"custom", (APP / STARTER / name).read_bytes(), None):
                    if invalid is None:
                        path.unlink()
                    else:
                        path.write_bytes(invalid)
                    before = snapshot(self.home)
                    self.call("--check", reject="冲突")
                    self.call("--apply", reject="冲突")
                    self.assertEqual(snapshot(self.home), before)
                path.write_bytes(original)
        self.assertFalse((self.game / BACKUPS).exists())

    def test_tampered_backup_and_user_edits_block_rollback(self):
        self.seed()
        key = self.call("--apply")["backup"]
        folder = self.game / BACKUPS / key
        for path in (folder / "0.before", folder / "manifest.json",
                     self.game / SKILLS / "producer-discuss/SKILL.md", self.game / START):
            data = path.read_bytes()
            path.write_bytes(b"new user content")
            before = snapshot(self.home)
            self.call("--rollback", key, reject="未完成")
            self.assertEqual(snapshot(self.home), before)
            path.write_bytes(data)
        self.assertEqual(self.call("--rollback", key)["state"], "rolled-back")

    def test_failed_write_reverses_moves_before_retry(self):
        self.seed()
        original = snapshot(self.game)
        with patch.object(sys, "path", sys.path.copy()), patch.dict(sys.modules), \
                patch.object(os, "environ", self.env), chdir(self.game):
            run = runpy.run_path(str(APP / TOOL))["run"]
            move = run.__globals__["move"]
            actions = []

            def fail_once(src, dst):
                actions.append(src)
                if len(actions) == 4:
                    raise PermissionError("injected")
                move(src, dst)

            save = run.__globals__["save"]

            def fail_marker(path, data):
                if path.name in {"complete", "rolled-back"}:
                    raise PermissionError("injected")
                save(path, data)

            for faults in (dict(move=fail_once), dict(save=fail_marker)):
                with patch.dict(run.__globals__, faults), self.assertRaisesRegex(PermissionError, "injected"):
                    run(Namespace(apply=True, rollback=None))
                self.assertTrue((self.game / HELP / "agents/openai.yaml").is_file())
        after = snapshot(self.game)
        for name in original:
            self.assertEqual(original[name], after[name])
        key = self.call("--apply")["backup"]
        with patch.object(os, "environ", self.env), chdir(self.game), patch.dict(run.__globals__, save=fail_marker):
            with self.assertRaisesRegex(PermissionError, "injected"):
                run(Namespace(apply=False, rollback=key))
        self.assertFalse((self.game / HELP).exists())
        self.assertEqual(self.call("--rollback", key)["state"], "rolled-back")

    def test_installation_record_and_global_ask_are_checked(self):
        self.seed()
        home = self.home / "LocalAppData/GameProducerWorkbench"
        app = home / "App"
        ask = self.home / "UserProfile/.agents/skills/producer-ask"
        shutil.copytree(APP / "Production", app / "Production")
        shutil.copytree(ROOT / "skills/producer-ask", ask)
        tool = app / TOOL
        (home / "VERSION").write_bytes(b"1.2.1")
        self.call("--apply", tool=tool, reject="2.0.0")
        files = {prefix + n: hashlib.sha256(data).hexdigest()
                 for base, prefix in ((app, "App/"), (ask, "skills/producer-ask/"))
                 for n, (data, _) in snapshot(base).items()}
        receipt = dict(schema=1, product="GameProducerWorkbench", sandbox=True, version="2.0.0",
                       files=files, shortcut=None)
        marker = home / ".workbench-install.json"
        marker.write_bytes(json.dumps(receipt).encode())
        self.assertEqual(self.call(tool=tool)["state"], "ready")
        for path in (tool, ask / "SKILL.md", ask / "agents/openai.yaml", app / STARTER / START):
            original = path.read_bytes()
            path.write_bytes(original + b"\n")
            before = snapshot(self.home)
            self.call("--apply", tool=tool, reject="校验失败")
            self.assertEqual(snapshot(self.home), before)
            path.write_bytes(original)
        self.assertEqual(self.call("--apply", tool=tool)["state"], "applied")


if __name__ == "__main__":
    unittest.main()
