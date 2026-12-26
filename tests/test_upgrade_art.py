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
MENU = "Production/Tools/UpdateSkills.py"
STUDIO = "Production/Desk/studio.py"
ART = "Production/Desk/art.py"
BOARD = "Production/Tools/board.py"
CATALOG = "Production/Desk/catalog/roles.json"
BACKUPS = "Work/Desk/art-upgrades"
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")
# 各版的不可变提交及离线发行包中本测试所需原件的联合校验值。
RELEASES = {
    "1.0.0": ("b9454e3276c9e7b85f633fc86a47708d286a55ab",
              "7dcf0d4a49a0d56ae182824662e7fd0e3dae62829a06afd7c94c06307540fcfc"),
    "1.1.0": ("4f4e825fe45bc4e98d807e7a5b1b70815daed4e2",
              "dc28415c24b60fcf7801e5eaa25742a3e349c8580698bfe7b62a49f83090a269"),
    "1.2.0": ("7396bc618a3a51c987a1ec9cc88665f8c713868e",
              "f01e1ce23217096cd3db21a85a37aa6f4d17a07cbd9a736cc683377700a26a90"),
    "1.2.1": ("ad0d8e665344378fe9e14997b5f7b439481653da",
              "8c67d99f38597df03de6a126971b5c8b4cbf5ce653e944505a74abed56a2f6ac"),
    "1.3.1": ("547876add63bfdde884fe2fa02fe5ecac78714cd",
              "d4cbcc7d86ddea6b27794d9638884736ff484ff820853d36aa7a6a733a8ef795"),
    "1.3.0": ("9655c3f2a331bd2db71bd0a8db0afd3db47f2c80",
              "14b1ed2b5c3fc28a3f16a662d1ed94e497b2b8afe4285a5fa608c9ca864e2d7b"),
}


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

    def original_app(self, version="1.0.0"):
        """只取历史模板和运行时并在执行前核对。浅克隆可指定已解压的离线 App 目录。"""
        with patch.object(sys, "path", sys.path.copy()), patch.dict(sys.modules):
            tool = runpy.run_path(str(APP / TOOL))
        pins = tool["ORIGINAL"]
        self.assertEqual(len(pins), 39)
        names = set(pins)
        if version != "1.0.0":
            names.update(tool["LEGACY_ART"])
            names.add(TOOL)
            self.assertEqual(len(names), 54)
        paths = ["App/Production"]
        if version in ("1.3.0", "1.3.1"):
            names = {name for name in names if "/producer-help/" not in name}
            names.update((MENU, "skills/producer-ask/SKILL.md", "skills/producer-ask/agents/openai.yaml"))
            paths.append("skills/producer-ask")
            self.assertEqual(len(names), 55)
        commit, seal = RELEASES[version]
        variable = "WORKBENCH_TEST_V" + version.replace(".", "") + "_APP"
        source = os.environ.get(variable)
        if not source and os.environ.get("WORKBENCH_TEST_RELEASES"):
            source = Path(os.environ["WORKBENCH_TEST_RELEASES"]) / version / "App"
        if not source:
            if not shutil.which("git") or not (ROOT / ".git").exists():
                self.skipTest(f"需要本地 {version} 提交或 {variable}")
            git = ["git", "-C", str(ROOT)]
            archive = subprocess.run([*git, "archive", "--format=zip", commit, *paths],
                                     capture_output=True, timeout=30)
            if archive.returncode:
                # 只有明确缺少旧提交时才能跳过。Git 配置、权限或归档故障必须使回归失败。
                probe = subprocess.run([*git, "cat-file", "--batch-check=%(objecttype)"],
                                       input=(commit + "\n").encode(), capture_output=True, timeout=30)
                if probe.returncode == 0 and probe.stdout.strip() == (commit + " missing").encode():
                    self.skipTest(f"本地缺少 {version} 提交，浅克隆可用 {variable} 指定原版 App")
                self.fail(f"git archive 读取 {version} 失败（退出码 {archive.returncode}），请检查 Git 配置及仓库")
            with zipfile.ZipFile(io.BytesIO(archive.stdout)) as package:
                payload = {n.removeprefix("App/"): package.read(n) for n in package.namelist()
                           if not n.endswith("/")}
        app = self.home / ("原版 " + version) / "App"
        actual = hashlib.sha256()
        for name in sorted(names):
            global_skill = name.startswith("skills/")
            rel = name if global_skill or name.endswith(".py") else "Production/Desk/starter/" + name
            if source:
                folder = Path(source).parent if global_skill else Path(source)
                data = (folder / rel).read_bytes()
            else:
                data = payload[rel]
            actual.update(name.encode() + b"\0" + hashlib.sha256(data).digest())
            expected = pins if version == "1.0.0" else tool["LEGACY_ART"]
            if version == "1.3.0":
                expected = tool["ART_130"] | tool["PRODUCER_130"]
            elif version == "1.3.1":
                expected = tool["ART_131"] | tool["PRODUCER_131"]
            if name in expected:
                self.assertEqual(hashlib.sha256(data).hexdigest(), expected[name], name)
            path = (app.parent if global_skill else app) / rel
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        self.assertEqual(actual.hexdigest(), seal)
        (app.parent / "VERSION").write_bytes(version.encode())
        return app

    def test_100_to_140_keeps_user_data_and_can_restore_after_real_art_init(self):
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
        self.assertEqual(report["version"], "1.4.0")
        self.assertEqual(report, self.upgrade("--check"))
        self.assertEqual(report["project"]["id"], project["id"])
        self.assertEqual(report["state"], "ready")
        self.assertEqual(set(report["kept"]), set(kept))
        self.assertEqual(set(report["replace"]), {CATALOG, *(f"Production/Desk/service/{n}.py"
                                                          for n in ("state", "installation", "evidence"))})
        self.assertEqual(len(report["add"]), 16)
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

    def test_real_legacy_backups_and_pristine_projects(self):
        original = self.original_app()
        previous = self.original_app("1.3.0")
        for i, version in enumerate(("1.1.0", "1.2.0", "1.2.1", "1.3.0")):
            with self.subTest(version=version):
                old = previous if version == "1.3.0" else self.original_app(version)
                pristine = self.home / ("原装 " + version)
                self.init(old, game=pristine, key=f"TN{i}")
                before = snapshot(pristine)
                report = self.upgrade("--apply", cwd=pristine)
                self.assertEqual((report["state"], report["kept"]), ("unchanged", []))
                self.assertEqual(snapshot(pristine), before)
                backups = []
                if version != "1.3.0":
                    backups.append(json.loads(self.call(previous / MENU, "--apply", cwd=pristine))["backup"])
                updated = json.loads(self.call(APP / MENU, "--apply", cwd=pristine))
                self.assertEqual((updated["fromVersion"], len(updated["changes"])), ("1.3.0", 25))
                backups.append(updated["backup"])
                for key in reversed(backups):
                    undo = json.loads(self.call(APP / MENU, "--rollback", key, cwd=pristine))
                    self.assertEqual(undo["state"], "rolled-back")
                restored = snapshot(pristine)
                self.assertEqual({k: v[0] for k, v in restored.items() if not k.startswith("Work/")},
                                 {k: v[0] for k, v in before.items()})

                self.game = self.home / ("美术升级 " + version)
                self.init(original, key=f"TT{i}")
                originals = snapshot(self.game)
                result = json.loads(self.call(old / TOOL, "--apply"))
                self.assertEqual((result["version"], result["state"]), (version, "applied"))
                backup = result["backup"]
                before = snapshot(self.game)
                self.assertEqual(self.upgrade("--check")["state"], "unchanged")
                self.assertEqual(self.upgrade("--apply")["state"], "unchanged")
                self.assertEqual(snapshot(self.game), before)
                self.assertEqual(self.upgrade("--rollback", backup)["state"], "rolled-back")
                after = snapshot(self.game)
                self.assertEqual(self.upgrade("--rollback", backup)["state"], "unchanged")
                self.assertEqual(snapshot(self.game), after)
                self.assertEqual(self.upgrade("--check")["state"], "ready")
                for name in originals:
                    self.assertEqual(after[name][0], originals[name][0], name)
                self.assertTrue(set(result["add"]).isdisjoint(after))

    def test_130_menu_then_200_and_reverse_restores_originals(self):
        original = self.original_app()
        previous = self.original_app("1.3.0")
        for i, version in enumerate(v for v in RELEASES if v != "1.3.1"):
            with self.subTest(art=version):
                self.game = self.home / ("连续更新 " + version)
                self.init(original, key=f"TK{i}")
                if i == 1:
                    (self.game / "Production/Start.md").write_bytes(b"custom start")
                pristine = snapshot(self.game)
                if i:
                    art = previous if version == "1.3.0" else self.original_app(version)
                    art_key = json.loads(self.call(art / TOOL, "--apply"))["backup"]
                first = json.loads(self.call(previous / MENU, "--apply"))
                self.assertEqual((first["version"], first["state"]), ("1.3.0", "applied"))
                installed = snapshot(self.game)
                self.assertEqual(self.upgrade("--check")["state"], "unchanged" if i else "ready")
                second = json.loads(self.call(APP / MENU, "--apply"))
                self.assertEqual((second["fromVersion"], second["version"]), ("1.3.0", "2.0.0"))
                self.assertEqual(len(second["changes"]), 24 if i == 1 else 25 if i else 13)
                updated = snapshot(self.game)
                self.call(APP / MENU, "--rollback", first["backup"], reject="拒绝回滚")
                if i:
                    self.call(APP / TOOL, "--rollback", art_key, reject="先还原技能")
                self.assertEqual(snapshot(self.game), updated)
                self.assertEqual(json.loads(self.call(APP / MENU, "--rollback", second["backup"]))["state"],
                                 "rolled-back")
                restored = snapshot(self.game)
                for name, (data, _) in installed.items():
                    self.assertEqual(restored[name][0], data, name)
                for state in ("rolled-back", "unchanged"):
                    result = json.loads(self.call(APP / MENU, "--rollback", first["backup"]))
                    self.assertEqual(result["state"], state)
                if i:
                    self.assertEqual(self.upgrade("--rollback", art_key)["state"], "rolled-back")
                restored = snapshot(self.game)
                self.assertEqual({k: v[0] for k, v in restored.items() if not k.startswith("Work/")},
                                 {k: v[0] for k, v in pristine.items()})

    def test_old_runtime_opt_in_check_upgrade_and_restore(self):
        for i, version in enumerate(("1.1.0", "1.2.0", "1.2.1", "1.3.0", "1.3.1")):
            with self.subTest(version=version):
                self.game = self.home / ("原版脚本 " + version)
                self.init(self.original_app(version), key=f"OR{i}")
                before = snapshot(self.game)
                self.assertEqual(self.upgrade("--check")["state"], "unchanged")
                check = self.upgrade("--upgrade-runtime", "--check")
                self.assertEqual(check["state"], "ready")
                self.assertEqual(set(check["replace"]), {ART, "Production/Desk/service/artflow.py",
                                                         "Production/Desk/service/installation.py"})
                self.assertEqual(check["add"], [])
                self.assertEqual(snapshot(self.game), before)
                key = self.upgrade("--upgrade-runtime", "--apply")["backup"]
                for n, original in before.items():
                    if n in check["replace"]:
                        self.assertEqual((self.game / n).read_bytes(), (APP / n).read_bytes())
                    else:
                        self.assertEqual((self.game / n).read_bytes(), original[0], n)
                self.assertEqual(self.upgrade("--upgrade-runtime", "--apply")["state"], "unchanged")
                self.assertEqual(self.upgrade("--check")["state"], "unchanged")
                menu = json.loads(self.call(APP / MENU, "--apply"))
                self.assertEqual(menu["fromVersion"], version)
                self.assertTrue((self.game / ".agents/skills/art-direction/SKILL.md").is_file())
                self.assertEqual(self.upgrade("--check")["state"], "unchanged")
                self.call(APP / MENU, "--rollback", menu["backup"])
                for state in ("rolled-back", "unchanged"):
                    self.assertEqual(self.upgrade("--rollback", key)["state"], state)
                restored = snapshot(self.game)
                self.assertEqual({n: v[0] for n, v in restored.items() if not n.startswith("Work/")},
                                 {n: v[0] for n, v in before.items()})

    def test_runtime_conflict_and_edit_after_upgrade_do_not_write(self):
        self.init(self.original_app("1.3.1"))
        path = self.game / ART
        original = path.read_bytes()
        for value in (b"custom", (APP / ART).read_bytes(), None):
            if value is None:
                path.unlink()
            else:
                path.write_bytes(value)
            before = snapshot(self.home)
            self.call(APP / TOOL, "--upgrade-runtime", "--apply", reject="完整")
            self.assertEqual(snapshot(self.home), before)
        path.write_bytes(original)
        key = self.upgrade("--upgrade-runtime", "--apply")["backup"]
        path.write_bytes(b"edited")
        before = snapshot(self.home)
        self.call(APP / TOOL, "--rollback", key, reject="拒绝回滚")
        self.assertEqual(snapshot(self.home), before)

    def test_new_direction_records_block_incompatible_runtime_rollback(self):
        self.init(self.original_app("1.3.1"))
        key = self.upgrade("--upgrade-runtime", "--apply")["backup"]
        self.call(BOARD, "new", "--owner", "producer", "--title", "试稿", "--goal", "选稿",
                  "--scope", "Art/Test", "--milestone", "试稿", "--accept", "能辨认")
        flow = json.loads(self.call(ART, "init", "TT-001", "--preset", "illustration"))
        self.assertTrue(flow["directionGate"])
        before = snapshot(self.home)
        self.call(APP / TOOL, "--rollback", key, reject="选稿流程")
        self.assertEqual(snapshot(self.home), before)
        self.assertEqual(flow, json.loads(self.call(ART, "show", "TT-001")))

    def test_131_legacy_backups_restore_through_140(self):
        self.init(self.original_app())
        source = self.original_app("1.3.1")
        pristine = snapshot(self.game)
        keys = []
        for app, tool, options in ((source, TOOL, []), (source, MENU, []),
                                   (APP, TOOL, ["--upgrade-runtime"]), (APP, MENU, [])):
            result = json.loads(self.call(app / tool, *options, "--apply"))
            self.assertEqual(result["state"], "applied")
            keys.append((tool, result["backup"]))
        for tool, key in reversed(keys):
            result = json.loads(self.call(APP / tool, "--rollback", key))
            self.assertEqual(result["state"], "rolled-back")
        restored = snapshot(self.game)
        self.assertEqual({n: v[0] for n, v in restored.items() if not n.startswith("Work/")},
                         {n: v[0] for n, v in pristine.items()})

    def test_recomputed_130_menu_backup_cannot_replace_custom_files(self):
        self.init(self.original_app("1.2.1"))
        previous = self.original_app("1.3.0")
        result = json.loads(self.call(previous / MENU, "--apply"))
        folder = self.game / "Work/Desk/skill-upgrades" / result["backup"]
        for name in (".agents/skills/producer-develop/SKILL.md", ".agents/skills/art-tripo/agents/openai.yaml",
                     "Production/Start.md"):
            with self.subTest(path=name):
                path = self.game / name
                original = path.read_bytes()
                path.write_bytes(b"custom")
                record = json.loads((folder / "manifest.json").read_bytes())
                record["changes"][name][1] = hashlib.sha256(path.read_bytes()).hexdigest()
                raw = json.dumps(record, ensure_ascii=False, indent=2).encode() + b"\n"
                key = hashlib.sha256(raw).hexdigest()[:32]
                fake = folder.with_name(key)
                shutil.copytree(folder, fake)
                (fake / "manifest.json").write_bytes(raw)
                before = snapshot(self.home)
                self.call(APP / MENU, "--rollback", key, reject="备份")
                self.assertEqual(snapshot(self.home), before)
                path.write_bytes(original)
        self.assertEqual(json.loads(self.call(APP / MENU, "--rollback", result["backup"]))["state"], "rolled-back")

    def test_menu_first_then_separately_enable_art(self):
        original = self.original_app()
        previous = self.original_app("1.3.0")
        for i, steps in enumerate((((APP, MENU), (APP, TOOL)),
                                   ((previous, MENU), (APP, MENU), (APP, TOOL)),
                                   ((previous, MENU), (APP, TOOL), (APP, MENU)),
                                   ((previous, MENU), (previous, TOOL), (APP, MENU)))):
            with self.subTest(order=i):
                self.game = self.home / f"技能在先 {i}"
                self.init(original, key=f"KA{i}")
                pristine = snapshot(self.game)
                keys = []
                for app, tool in steps:
                    result = json.loads(self.call(app / tool, "--apply"))
                    self.assertEqual(result["state"], "applied")
                    keys.append((tool, result["backup"]))
                self.assertEqual(self.upgrade("--check")["state"], "unchanged")
                self.assertEqual(json.loads(self.call(APP / MENU, "--check"))["state"], "unchanged")
                for tool, key in reversed(keys):
                    result = json.loads(self.call(APP / tool, "--rollback", key))
                    self.assertEqual(result["state"], "rolled-back")
                restored = snapshot(self.game)
                self.assertEqual({k: v[0] for k, v in restored.items() if not k.startswith("Work/")},
                                 {k: v[0] for k, v in pristine.items()})

    def test_legacy_menu_requires_a_complete_set_and_restore_before_art_rollback(self):
        self.init(self.original_app())
        old = self.original_app("1.2.1")
        backup = json.loads(self.call(old / TOOL, "--apply"))["backup"]
        starter = APP / "Production/Desk/starter/.agents/skills"
        skills = self.game / ".agents/skills"
        (skills / "producer-help").rename(self.home / "旧帮助")
        for path in starter.glob("producer-*/**/*"):
            if path.is_file() and path.relative_to(starter).parts[0] != "producer-help":
                shutil.copyfile(path, skills / path.relative_to(starter))
        updated = {p.relative_to(starter): p.read_bytes() for p in starter.glob("art-*/**/*") if p.is_file()}
        original = {name: (skills / name).read_bytes() for name in updated if (skills / name).exists()}
        self.assertEqual(len(original), 10)
        changed = [name for name in original if updated[name] != original[name]]
        self.assertGreater(len(changed), 1)
        (skills / changed[0]).write_bytes(updated[changed[0]])
        before = snapshot(self.game)
        self.call(APP / TOOL, "--check", reject="冲突")
        self.call(APP / TOOL, "--apply", reject="冲突")
        self.assertEqual(snapshot(self.game), before)
        for name, data in updated.items():
            (skills / name).parent.mkdir(exist_ok=True, parents=True)
            (skills / name).write_bytes(data)
        before = snapshot(self.game)
        report = self.upgrade("--check")
        self.assertEqual((report["state"], report["kept"]), ("unchanged", []))
        self.assertEqual(self.upgrade("--apply")["state"], "unchanged")
        self.call(APP / TOOL, "--rollback", backup, reject="先还原技能")
        self.assertEqual(snapshot(self.game), before)
        for name in updated.keys() - original.keys():
            (skills / name).unlink()
        for name, data in original.items():
            (skills / name).write_bytes(data)
        self.assertEqual(self.upgrade("--rollback", backup)["state"], "rolled-back")
        self.assertFalse((skills / "producer-help").exists())
        self.assertEqual(self.upgrade("--check")["state"], "ready")
        self.assertEqual(self.upgrade("--apply")["state"], "applied")
        self.assertFalse((skills / "producer-help").exists())

    def test_relabelling_a_new_backup_as_legacy_is_rejected(self):
        self.init(self.original_app())
        result = self.upgrade("--apply")
        folder = self.game / BACKUPS / result["backup"]
        record = json.loads((folder / "manifest.json").read_bytes())
        self.assertEqual(record["version"], "1.4.0")
        for version in ("1.0.0", "1.1.0", "1.2.0", "1.2.1", "1.3.0", "1.3.1"):
            record["version"] = version
            raw = json.dumps(record, ensure_ascii=False, indent=2).encode() + b"\n"
            key = hashlib.sha256(raw).hexdigest()[:32]
            fake = folder.with_name(key)
            shutil.copytree(folder, fake)
            (fake / "manifest.json").write_bytes(raw)
            before = snapshot(self.home)
            self.call(APP / TOOL, "--rollback", key,
                      reject="版本不符" if version == "1.0.0" else "备份原件校验失败")
            self.assertEqual(snapshot(self.home), before)

    def test_partial_legacy_backup_only_restores_its_own_file(self):
        old = self.original_app("1.2.0")
        self.init(old)
        role = ".codex/agents/game_model.toml"
        for name in (role, ART, ".agents/skills/art-review/agents/openai.yaml"):
            with self.subTest(name=name):
                path = self.game / name
                data = path.read_bytes()
                path.unlink()
                before = snapshot(self.game)
                result = json.loads(self.call(old / TOOL, "--apply"))
                self.assertEqual((result["replace"], result["add"]), ([], [name]))
                self.assertEqual(self.upgrade("--rollback", result["backup"])["state"], "rolled-back")
                self.assertFalse(path.exists())
                after = snapshot(self.game)
                self.assertEqual(self.upgrade("--rollback", result["backup"])["state"], "unchanged")
                self.assertEqual(snapshot(self.game), after)
                for key in before:
                    self.assertEqual(before[key], after[key], key)
                if name == role:
                    repaired = self.upgrade("--apply")
                    self.assertEqual(repaired["add"], [name])
                    self.assertEqual(path.read_bytes(), data)
                else:
                    self.call(APP / TOOL, "--apply", reject="同版备份")
                    self.assertEqual(snapshot(self.game), after)
                    path.write_bytes(data)

    def test_newer_single_file_repair_preserves_existing_runtime_and_menus(self):
        old = self.original_app("1.2.1")
        previous = self.original_app("1.3.0")
        for i, (base, menu, repair) in enumerate(((old, None, previous), (old, previous, APP),
                                                  (old, APP, APP), (previous, None, APP))):
            with self.subTest(case=i):
                self.game = self.home / f"单项修复 {i}"
                self.init(base, key=f"KR{i}")
                if menu:
                    self.assertEqual(json.loads(self.call(menu / MENU, "--apply"))["state"], "applied")
                repair_name = ".codex/agents/game_model.toml"
                (self.game / repair_name).unlink()
                before = snapshot(self.game)
                result = json.loads(self.call(repair / TOOL, "--apply"))
                self.assertEqual((result["replace"], result["add"]), ([], [repair_name]))
                for state in ("rolled-back", "unchanged"):
                    self.assertEqual(self.upgrade("--rollback", result["backup"])["state"], state)
                after = snapshot(self.game)
                self.assertFalse((self.game / repair_name).exists())
                for name in before:
                    self.assertEqual(before[name], after[name], name)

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
        (app.parent / "VERSION").write_bytes(b"1.2.1")
        self.call(app / TOOL, "--check", reject="2.0.0")
        receipt = dict(schema=1, product="GameProducerWorkbench", version="2.0.0",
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
