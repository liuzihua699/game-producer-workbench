"""只在临时游戏及临时索引内验证逐项目升级和回滚。"""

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
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "App"
TOOL = "Production/Art/EnableArt.py"
STUDIO = "Production/Desk/studio.py"
ART = "Production/Desk/art.py"
BOARD = "Production/Tools/board.py"
CATALOG = "Production/Desk/catalog/roles.json"
BACKUPS = "Work/Desk/art-upgrades"
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")
V100 = "b9454e3276c9e7b85f633fc86a47708d286a55ab"


def snapshot(root):
    return {p.relative_to(root).as_posix(): (p.read_bytes(), p.stat().st_mtime_ns)
            for p in root.rglob("*") if p.is_file()}


class UpgradeTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="工序升级 ")
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name).resolve()
        self.game = self.home / "测试游戏"
        self.index = self.home / "本机/projects.json"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.index), USERPROFILE=str(self.home / "用户"),
                        LOCALAPPDATA=str(self.home / "本机"), APPDATA=str(self.home / "漫游"),
                        TMP=str(self.home), TEMP=str(self.home))

    def call(self, *args, cwd=None, reject=None):
        process = subprocess.run([*PYTHON, *map(str, args)], cwd=cwd or self.game, env=self.env,
                                 capture_output=True, text=True, encoding="utf8", timeout=30)
        self.assertNotIn("Traceback", process.stderr)
        if reject is not None:
            self.assertNotEqual(process.returncode, 0, process.stdout)
            self.assertIn(reject, process.stderr)
            return
        self.assertEqual(process.returncode, 0, process.stderr)
        return process.stdout

    def init(self, app=APP, *, game=None, key="TT"):
        return json.loads(self.call(app / STUDIO, "init", "--root", game or self.game,
                                    "--name", "临时" + key, "--key", key, cwd=self.home))

    def upgrade(self, *args, **kwargs):
        return json.loads(self.call(APP / TOOL, *args, **kwargs))

    def original_app(self):
        """只取原版允许的 39 项并在执行前逐项核对。缺少 Git 历史时也可指定离线 App 目录。"""
        with patch.object(sys, "path", sys.path.copy()), patch.dict(sys.modules):
            pins = runpy.run_path(str(APP / TOOL))["ORIGINAL"]
        source = os.environ.get("WORKBENCH_TEST_V100_APP")
        if not source:
            if not shutil.which("git") or not (ROOT / ".git").exists():
                self.skipTest("需要本地 1.0.0 提交或 WORKBENCH_TEST_V100_APP")
            git = ["git", "-C", str(ROOT)]
            archive = subprocess.run([*git, "archive", "--format=zip", V100, "App/Production"],
                                     capture_output=True, timeout=30)
            if archive.returncode:
                # 只有明确缺少旧提交时才能跳过。Git 配置、权限或归档故障必须使回归失败。
                probe = subprocess.run([*git, "cat-file", "--batch-check=%(objecttype)"],
                                       input=(V100 + "\n").encode(), capture_output=True, timeout=30)
                if probe.returncode == 0 and probe.stdout.strip() == (V100 + " missing").encode():
                    self.skipTest("本地缺少 1.0.0 提交，浅克隆可用 WORKBENCH_TEST_V100_APP 指定原版 App")
                self.fail(f"git archive 读取 1.0.0 失败（退出码 {archive.returncode}），请检查 Git 配置及仓库")
            with zipfile.ZipFile(io.BytesIO(archive.stdout)) as package:
                payload = {n.removeprefix("App/"): package.read(n) for n in package.namelist()
                           if not n.endswith("/")}
        app = self.home / "原版 App"
        self.assertEqual(len(pins), 39)
        for name, expected in pins.items():
            rel = name if name.endswith(".py") else "Production/Desk/starter/" + name
            data = (Path(source) / rel).read_bytes() if source else payload[rel]
            self.assertEqual(hashlib.sha256(data).hexdigest(), expected, name)
            path = app / rel
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        return app

    def test_100_to_121_keeps_user_data_and_can_restore_after_real_art_init(self):
        original = self.original_app()
        project = self.init(original)
        other = self.home / "另一款"
        self.init(original, game=other, key="TN")
        other_before = snapshot(other)
        self.call(BOARD, "new", "--owner", "producer", "--title", "台灯", "--goal", "有灯",
                  "--scope", "Art/Test", "--milestone", "样机", "--accept", "看得清")
        kept = ("AGENTS.md", "Production/Start.md", ".codex/agents/game_engine.toml",
                ".agents/skills/producer-workbench/SKILL.md", ".agents/skills/producer-help/SKILL.md",
                ".agents/skills/producer-help/agents/openai.yaml")
        for name in kept:
            with (self.game / name).open("ab") as stream:
                stream.write(b"\n# custom\n")
        proof = self.game / "Proof/证据.txt"
        proof.parent.mkdir()
        proof.write_bytes(b"immutable")
        before = snapshot(self.home)
        report = self.upgrade()
        self.assertEqual(report["version"], "1.2.1")
        self.assertEqual(report, self.upgrade("--check"))
        self.assertEqual(report["project"]["id"], project["id"])
        self.assertEqual(report["state"], "ready")
        self.assertEqual(set(report["kept"]), set(kept))
        self.assertEqual(set(report["replace"]), {CATALOG, *(f"Production/Desk/service/{n}.py"
                                                          for n in ("state", "installation", "evidence"))})
        self.assertEqual(len(report["add"]), 14)
        self.assertEqual(before, snapshot(self.home))
        originals = snapshot(self.game)
        result = self.upgrade("--apply")
        self.assertEqual(result["state"], "applied")
        self.assertFalse((self.game / "Production/Art").exists())
        self.assertTrue((self.game / BACKUPS / result["backup"] / "complete").is_file())
        after = snapshot(self.home)
        self.assertEqual(self.upgrade("--apply")["state"], "unchanged")
        self.assertEqual(snapshot(self.home), after)
        self.assertEqual(snapshot(other), other_before)
        installed = snapshot(self.game)
        for name in originals.keys() - set(report["replace"]):
            self.assertEqual(installed[name], originals[name], name)
        flow = json.loads(self.call(ART, "init", "TT-001", "--preset", "prop"))
        self.assertEqual(flow["budget"], 0)
        self.assertTrue({"game_engine", "game_model", "game_techart"} <= {s["role"] for s in flow["stages"]})
        self.assertEqual(flow, json.loads(self.call(ART, "show", "TT-001")))
        business = self.game / "Production/Records/art.json"
        data = business.read_bytes()
        self.assertEqual(self.upgrade("--rollback", result["backup"])["state"], "rolled-back")
        restored = snapshot(self.game)
        self.assertEqual(self.upgrade("--rollback", result["backup"])["state"], "unchanged")
        self.assertEqual(snapshot(self.game), restored)
        for name in originals:
            self.assertEqual(restored[name][0], originals[name][0], name)
        self.assertTrue(set(report["add"]).isdisjoint(restored))
        self.assertEqual(data, business.read_bytes())
        self.assertIn("TT-001", self.call(BOARD, "status"))
        self.assertEqual(self.upgrade("--apply")["state"], "applied")
        self.assertEqual(flow, json.loads(self.call(ART, "show", "TT-001")))
        self.assertEqual(snapshot(other), other_before)

    def test_legacy_backups_keep_both_existing_help_files(self):
        self.init(self.original_app())
        help_dir = self.game / ".agents/skills/producer-help"
        help_files = snapshot(help_dir)
        # 1.1.0 和 1.2.0 的美术文件、清单字段及备份编号算法均相同。
        for version in ("1.1.0", "1.2.0", "1.0.0"):
            result = self.upgrade("--apply")
            self.assertEqual(snapshot(help_dir), help_files)
            folder = self.game / BACKUPS / result["backup"]
            record = json.loads((folder / "manifest.json").read_bytes())
            self.assertEqual(record["version"], "1.2.1")
            record["version"] = version
            raw = json.dumps(record, ensure_ascii=False, indent=2).encode() + b"\n"
            key = hashlib.sha256(raw).hexdigest()[:32]
            (folder / "manifest.json").write_bytes(raw)
            folder = folder.rename(folder.with_name(key))
            before = snapshot(self.home)
            self.assertEqual(self.upgrade("--check")["state"], "unchanged")
            self.assertEqual(snapshot(self.home), before)
            if version == "1.0.0":
                self.call(APP / TOOL, "--rollback", key, reject="版本不符")
                self.assertEqual(snapshot(self.home), before)
            else:
                self.assertEqual(self.upgrade("--rollback", key)["state"], "rolled-back")
                self.assertEqual(snapshot(help_dir), help_files)
                self.assertEqual(self.upgrade("--check")["state"], "ready")

    def test_registered_root_archive_and_identity_are_required(self):
        self.init()
        copy = self.home / "副本"
        shutil.copytree(self.game, copy)
        self.call(APP / TOOL, "--apply", cwd=copy, reject="主目录")
        self.call(APP / TOOL, "--apply", cwd=self.game / "Production", reject="主目录")
        profile = self.game / "Production/Desk/catalog/project.json"
        data = profile.read_bytes()
        profile.write_bytes(json.dumps(dict(json.loads(data), name="不同")).encode())
        self.call(APP / TOOL, "--apply", reject="身份")
        profile.write_bytes(data)
        self.call(APP / STUDIO, "archive", "--project", "TT")
        self.call(APP / TOOL, "--apply", reject="归档")
        self.assertFalse((self.game / BACKUPS).exists())

    def test_global_release_version_and_template_integrity(self):
        self.init()
        app = self.home / "程序/App"
        shutil.copytree(APP / "Production", app / "Production")
        (app.parent / "VERSION").write_bytes(b"1.2.0")
        self.call(app / TOOL, "--check", reject="1.2.1")
        receipt = dict(schema=1, product="GameProducerWorkbench", version="1.2.1",
                       files={"App/" + name: hashlib.sha256(entry[0]).hexdigest()
                              for name, entry in snapshot(app).items()})
        (app.parent / ".workbench-install.json").write_text(json.dumps(receipt), encoding="utf8")
        self.assertEqual(json.loads(self.call(app / TOOL))["state"], "unchanged")
        (app / "Production/Desk/starter/.codex/agents/game_model.toml").write_bytes(b"changed")
        self.call(app / TOOL, "--apply", reject="安装文件校验失败")
        os.link(app / "Production/Desk/service/state.py", self.home / "bad-link")
        self.call(app / TOOL, "--apply", reject="链接")

    def test_fresh_and_conflicts_are_read_only(self):
        self.init()
        before = snapshot(self.home)
        self.assertEqual(self.upgrade("--apply")["state"], "unchanged")
        self.assertEqual(snapshot(self.home), before)
        for name in (ART, CATALOG, "Production/Desk/service/state.py", "Production/Desk/service/common.py",
                     ".codex/agents/game_techart.toml", ".agents/skills/art-review/SKILL.md"):
            with self.subTest(name=name):
                path = self.game / name
                data = path.read_bytes()
                path.write_bytes(b'raise RuntimeError("do not import project Python")')
                before = snapshot(self.home)
                self.call(APP / TOOL, "--apply", reject=name)
                self.assertEqual(snapshot(self.home), before)
                path.write_bytes(data)
        (self.game / ".codex/agents/game_pipeline.toml").unlink()
        self.call(APP / TOOL, "--apply", reject="game_pipeline")

    def test_mixed_runtime_version_and_incomplete_upgrade(self):
        original = self.original_app()
        self.init(original)
        name = "Production/Desk/service/state.py"
        old = (self.game / name).read_bytes()
        shutil.copyfile(APP / name, self.game / name)
        self.call(APP / TOOL, "--apply", reject="混用")
        (self.game / name).write_bytes(old)
        # 模拟后段提交失败，前面已放置的新文件和已替换的原件都须恢复。
        with patch.object(sys, "path", sys.path.copy()), patch.dict(sys.modules), \
                patch.object(os, "environ", self.env.copy()):
            module = runpy.run_path(str(APP / TOOL))
            with unittest.mock.patch("pathlib.Path.cwd", return_value=self.game):
                args = type("Args", (), dict(rollback=None, apply=True))
                real_move = module["move"]
                def fail(src, dst):
                    if dst == self.game / name and src.suffix == ".new":
                        raise OSError("simulated late failure")
                    real_move(src, dst)
                before = snapshot(self.game)
                with patch.dict(module["commit"].__globals__, move=fail):
                    with self.assertRaisesRegex(OSError, "simulated"):
                        module["run"](args)
                after = snapshot(self.game)
                self.assertEqual({k: v for k, v in after.items() if not k.startswith("Work/")}, before)
                self.assertFalse(list((self.game / BACKUPS).glob("*/complete")))
        self.assertEqual(self.upgrade("--apply")["state"], "applied")

    def test_refuse_links_and_backup_traversal(self):
        self.init()
        outside = self.home / "外部"
        outside.mkdir()
        os.link(self.game / ART, outside / "hardlink")
        self.call(APP / TOOL, "--apply", reject="硬链接")
        (outside / "hardlink").unlink()
        target = self.game / "Work"
        if os.name == "nt":
            import _winapi
            _winapi.CreateJunction(str(outside), str(target))
        else:
            target.symlink_to(outside, target_is_directory=True)
        try:
            self.call(APP / TOOL, "--apply", reject="链接")
            self.assertFalse(list(outside.iterdir()))
        finally:
            if os.name == "nt":
                target.rmdir()
            else:
                target.unlink()
        self.call(APP / TOOL, "--rollback", "../outside", reject="编号")
        self.assertFalse(list(outside.iterdir()))

    def test_tampered_backup_or_changed_art_refuses_rollback(self):
        self.init()
        (self.game / ART).unlink()
        result = self.upgrade("--apply")
        self.assertEqual(result["add"], [ART])
        key = result["backup"]
        manifest = self.game / BACKUPS / key / "manifest.json"
        saved = manifest.read_bytes()
        manifest.write_bytes(saved + b" ")
        self.call(APP / TOOL, "--rollback", key, reject="清单")
        manifest.write_bytes(saved)
        (self.game / ART).write_bytes(b"custom")
        self.call(APP / TOOL, "--rollback", key, reject=ART)
        self.assertEqual((self.game / ART).read_bytes(), b"custom")
        shutil.copyfile(APP / ART, self.game / ART)
        self.assertEqual(self.upgrade("--rollback", key)["state"], "rolled-back")
        self.assertFalse((self.game / ART).exists())
        self.assertTrue((self.game / ".codex/agents/game_model.toml").exists())


if __name__ == "__main__":
    unittest.main()
