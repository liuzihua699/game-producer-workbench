"""本机制作工具的端到端回归。所有游戏、环境目录和项目索引都在本次临时目录内。"""

import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


APP = Path(__file__).resolve().parents[1] / "App"
STUDIO = APP / "Production/Desk/studio.py"
BOARD = Path("Production/Tools/board.py")
SERVER = Path("Production/Desk/server.py")
PROFILE = Path("Production/Desk/catalog/project.json")
LEDGER = Path("Production/Records/desk.json")
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")


class CoreTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="制作工具 测试 ")
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name).resolve()
        self.index = self.home / "目录" / "projects.json"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.index),
                        LOCALAPPDATA=str(self.home / "本机"), TMP=str(self.home), TEMP=str(self.home))
        self.a = self.home / "项目 甲"
        self.b = self.home / "项目 乙"

    def invoke(self, *args, cwd=None, reject=None, data=None, env=None):
        proc = subprocess.run([*PYTHON, *map(str, args)], input=data, cwd=cwd or self.home,
                              env=env if env is not None else self.env, capture_output=True,
                              text=True, encoding="utf-8", timeout=30)
        self.assertNotIn("Traceback", proc.stderr, (args, proc.stderr))
        if reject is not None:
            self.assertNotEqual(proc.returncode, 0, (args, proc.stdout))
            self.assertIn(reject, proc.stderr, (args, proc.stderr))
            return proc.stderr
        self.assertEqual(proc.returncode, 0, (args, proc.stderr))
        return proc.stdout

    def studio(self, *args, **kwargs):
        return json.loads(self.invoke(STUDIO, *args, **kwargs))

    def init(self, path=None, key="A7", name="样例甲"):
        return self.studio("init", "--root", path or self.a, "--key", key, "--name", name)

    def board(self, *args, **kwargs):
        return self.invoke(self.a / BOARD, *args, cwd=self.a, **kwargs)

    def desk(self, *args, **kwargs):
        return self.invoke(self.a / SERVER, *args, cwd=self.a, **kwargs)

    def record(self, payload, **kwargs):
        return self.desk("record", "--file", "-", data=json.dumps(payload, ensure_ascii=False), **kwargs)

    def new(self, *args, title="角色移动", scope="Source/Player", **kwargs):
        return self.board("new", "--title", title, "--milestone", "样机", "--owner", "游戏策划",
                          "--goal", "能操作", "--scope", scope, "--accept", "响应输入", *args, **kwargs)

    def test_project_lifecycle_and_reinstall(self):
        self.a.mkdir()
        rules = self.a / "AGENTS.md"
        rules.write_text("保留现有约定", encoding="utf-8")
        first = self.init()
        self.assertIn("保留", first["notice"])
        self.assertEqual(rules.read_text(encoding="utf-8"), "保留现有约定")
        self.assertEqual({p.name for p in (self.a / ".agents/skills").glob("producer-*")},
                         {f"producer-{name}" for name in ("develop", "discuss", "handoff", "proposal",
                                                          "prototype", "workbench")})
        self.assertEqual({p.stem for p in (self.a / ".codex/agents").glob("game_*.toml")},
                         {f"game_{name}" for name in ("art", "visual", "design", "story", "audio", "fx",
                                                       "engine", "pipeline", "qa", "release", "model", "techart")})
        skills = self.a / ".agents/skills"
        self.assertEqual({p.name for p in skills.glob("art-*")},
                         {"art-pipeline", "art-direction", "art-concept", "art-tripo", "art-blender", "art-review"})
        for folder in skills.iterdir():
            for name in ("SKILL.md", "agents/openai.yaml"):
                self.assertGreater((folder / name).stat().st_size, 0)
        for name in ("art.py", "service/artflow.py"):
            self.assertTrue((self.a / "Production/Desk" / name).is_file())
        self.assertFalse((self.a / "Production/Art").exists())
        self.assertFalse((self.a / "Production/Tools/UpdateSkills.py").exists())
        second = self.init(self.b, "B23456789012", "样例乙")
        self.assertNotEqual(first["id"], second["id"])
        rows = self.studio("list")["projects"]
        self.assertEqual([r["id"] for r in rows], [first["id"], second["id"]])
        self.assertEqual(self.studio("here", cwd=self.a)["root"], str(self.a))
        self.invoke(STUDIO, "init", "--root", self.a, "--key", "A7", "--name", "样例甲", reject="已登记")
        self.invoke(STUDIO, "rename", "--project", "A7", "--name", "样例乙", reject="名称重复")
        self.studio("rename", "--project", first["id"], "--name", "新名称")
        self.assertEqual(self.studio("here", cwd=self.a)["name"], "新名称")
        self.studio("archive", "--project", "A7")
        self.assertFalse(self.studio("status", "--project", "A7")["projects"][0]["available"])
        self.invoke(STUDIO, "here", cwd=self.a, reject="已归档")
        self.new(reject="已归档")
        self.desk("state", reject="已归档")
        self.record(dict(kind="discussion", title="归档", body="禁止写入"), reject="已归档")
        self.studio("restore", "--project", "A7")
        self.new()
        moved = self.home / "移动后"
        self.assertEqual(self.a.resolve().parent, moved.resolve().parent)
        self.a.rename(moved)
        self.invoke(STUDIO, "here", cwd=moved, reject="已登记")
        self.assertEqual(self.studio("relink", "--project", "A7", "--root", moved)["id"], first["id"])
        self.assertIn("A7-001", self.invoke(moved / BOARD, "status", cwd=moved))
        # 模拟重装后尚未登记的独立索引，必须显式登记，不能给已有游戏另发身份。
        isolated = dict(self.env, PRODUCER_DESK_REGISTRY=str(self.home / "重装" / "projects.json"))
        self.invoke(moved / BOARD, "start", "A7-001", env=isolated, cwd=moved, reject="索引")
        self.invoke(moved / SERVER, "state", env=isolated, cwd=moved, reject="索引")
        for _ in range(2):
            restored = self.studio("register", "--root", moved, "--key", "A7", "--name", "新名称", env=isolated)
            self.assertEqual(restored["id"], first["id"])
        self.assertEqual(len(self.studio("list", env=isolated)["projects"]), 1)
        self.assertIn("queued", self.invoke(moved / BOARD, "show", "A7-001", env=isolated, cwd=moved))
        self.assertFalse((self.home / "本机").exists())

    def test_no_cross_project_access_or_identity_repair(self):
        self.init()
        self.init(self.b, "BC", "样例乙")
        before = (self.a / LEDGER).read_bytes()
        for script, args in ((SERVER, ["state"]), (SERVER, ["record", "--file", "-"]),
                             (BOARD, ["status"]), (BOARD, ["html"])):
            self.invoke(self.a / script, *args, cwd=self.b, data="{}", reject="工作目录")
        self.assertFalse((self.a / "Production/Board.html").exists())
        other = self.home / "副本"
        shutil.copytree(self.a, other)
        self.invoke(other / BOARD, "html", cwd=other, reject="已登记")
        self.invoke(other / SERVER, "state", cwd=other, reject="已登记")
        self.invoke(STUDIO, "register", "--root", other, "--key", "A7", "--name", "样例甲", reject="重复")
        self.invoke(STUDIO, "relink", "--project", "A7", "--root", other, reject="原目录仍存在")
        self.invoke(STUDIO, "init", "--root", self.a / "Proof" / "嵌套", "--key", "XX",
                    "--name", "嵌套", reject="其他项目")
        self.new("--id", "BC-001", reject="编号")
        self.record(dict(kind="memory", title="岗位", body="测试", role="other_qa"), reject="归属")
        profile = self.a / PROFILE
        original = profile.read_bytes()
        profile.write_bytes((self.b / PROFILE).read_bytes())
        self.desk("state", reject="身份")
        self.new(reject="身份")
        profile.unlink()
        self.desk("state", reject="project.json")
        self.board("status", reject="project.json")
        self.record({}, reject="project.json")
        isolated = dict(self.env, PRODUCER_DESK_REGISTRY=str(self.home / "空索引.json"))
        self.invoke(STUDIO, "register", "--root", self.a, "--key", "A7", "--name", "样例甲",
                    reject="project.json", env=isolated)
        self.assertFalse(profile.exists())
        self.assertEqual(before, (self.a / LEDGER).read_bytes())
        profile.write_bytes(original)
        self.assertEqual(self.studio("here", cwd=self.a)["key"], "A7")
        (self.a / LEDGER).unlink()
        self.new(reject="desk.json")
        self.assertFalse((self.a / LEDGER).exists())
        (self.a / LEDGER).write_bytes(before)
        self.assertIn("A7-001", self.new())

    def test_revision_brief_reports_and_maintenance(self):
        self.init()
        self.new()
        self.new("--maintenance", title="环境维护", scope="Tools")
        self.board("start", "A7-001")
        self.desk("report", "--task", "A7-001", "--role", "game_design", "--phase", "review",
                  "--agent", "本轮设计", "--text", "移动验证完成")
        self.desk("report", "--task", "A7-002", "--role", "game_design", "--phase", "working",
                  "--text", "维护过程")
        self.desk("report", "--task", "BC-001", "--role", "game_design", "--phase", "done",
                  "--text", "无效回报", reject="工作回报")
        self.assertEqual(json.loads(self.board("show", "A7-001"))["status"], "active")
        proposal = self.a / "初始 讨论.json"
        proposal.write_text(json.dumps(dict(kind="discussion", title="移动方式", body="方向键"),
                                       ensure_ascii=False), encoding="utf-8-sig")
        discussion = json.loads(self.desk("record", "--file", proposal))[0]
        self.assertEqual((discussion["id"], discussion["rev"]), ("DIS-001", 1))
        revised = json.loads(self.record(dict(id="DIS-001", rev=1, body="方向键和手柄")))[0]
        self.assertEqual(revised["rev"], 2)
        before = (self.a / LEDGER).read_bytes()
        self.record([dict(kind="discussion", title="无效批次", body="不可落盘"),
                     dict(id="DIS-001", rev=1, body="冲突")], reject="版本冲突")
        self.assertEqual((self.a / LEDGER).read_bytes(), before)
        self.record([
            dict(kind="decision", title="确认操作", body="两种输入", links=["DIS-001"]),
            dict(kind="iteration", title="操作样机", body="操作", version="0.1", state="进行中"),
            dict(kind="change", title="移动", body="增加手柄", before="键盘", after="键盘和手柄",
                 links=["DEC-001"], iteration="ITR-001", tasks=["A7-001"]),
            dict(kind="memory", title="公共", body="兼容两种输入", role="project", pinned=True),
            dict(kind="memory", title="策划", body="支持单手操作", role="game_design", tasks=["A7-001"]),
            dict(kind="memory", title="评审", body="验证断开重连", role="game_qa"),
            dict(kind="memory", title="撤回", body="旧方案内容", role="game_design", archived=True),
            dict(kind="change", title="修复工具", body="工具维护", tasks=["A7-002"]),
            dict(kind="discussion", title="工具讨论", body="维护事项", maintenance=True),
        ])
        view = json.loads(self.desk("state"))
        self.assertEqual(len(view["activity"]), 2)
        records = {r["id"]: r for r in view["records"]}
        self.assertEqual([r["body"] for r in records["DIS-001"]["history"]], ["方向键", "方向键和手柄"])
        self.assertTrue(records["MEM-002"]["effective"])
        self.assertFalse(records["MEM-004"]["effective"])
        brief = self.desk("brief", "game_design", "--full")
        for text in ("兼容两种输入", "支持单手操作", "移动验证完成", "A7-001"):
            self.assertIn(text, brief)
        for text in ("验证断开重连", "旧方案内容", "A7-002", "环境维护", "维护过程"):
            self.assertNotIn(text, brief)
        self.assertNotIn("支持单手操作", self.desk("brief", "producer"))
        self.assertIn("兼容两种输入", self.desk("brief", "project"))
        archive = json.loads(self.desk("maintenance"))
        self.assertEqual([t["id"] for t in archive["tasks"]], ["A7-002"])
        self.assertEqual({r["id"] for r in archive["records"]}, {"CHG-002", "DIS-002"})
        self.assertTrue(all(r["archived"] for r in archive["records"]))
        self.record(dict(id="CHG-002", rev=1, maintenance=False), reject="维护档案")
        overview = self.studio("status", "--project", "A7")["projects"][0]
        self.assertEqual((overview["version"], overview["active"], overview["queued"]), ("0.1", 1, 0))

    def test_task_conflict_rework_and_evidence(self):
        self.init()
        self.new("--resource", "build", title="<移动>")
        self.new("--resource", "build", title="第二项", scope="Source/Menu")
        self.board("start", "A7-001")
        self.board("start", "A7-002", reject="占用资源")
        self.board("block", "A7-001", "--reason", "等待确认")
        self.board("start", "A7-002")
        self.board("resume", "A7-001", reject="占用资源")
        self.board("cancel", "A7-002", "--reason", "合并范围")
        self.board("resume", "A7-001")
        proof = self.a / "Proof/操作 证据.txt"
        proof.parent.mkdir()
        proof.touch()
        review = ["review", "A7-001", "--changes", "支持移动", "--evidence", "Proof/操作 证据.txt", "--risk", "无"]
        self.board(*review, reject="非空文件")
        data = "通过全部操作".encode()
        proof.write_bytes(data)
        self.board(*review)
        self.board("approve", "A7-001", "--reviewer", "游戏策划", "--verdict", "自评", reject="不能自审")
        self.board("rework", "A7-001", "--reviewer", "质量评审", "--verdict", "补充操作说明")
        self.board(*review)
        self.board("block", "A7-001", "--reason", "复核排队")
        self.board("resume", "A7-001")
        approve = ["approve", "A7-001", "--reviewer", "质量评审", "--verdict", "复测通过"]
        proof.write_bytes(b"modified")
        self.board(*approve, reject="证据内容已改变")
        self.board("validate", reject="证据内容已改变")
        self.assertEqual(json.loads(self.desk("state"))["tasks"][0]["evidenceStatus"], ["changed"])
        proof.write_bytes(data)
        self.board(*approve)
        result = json.loads(self.board("show", "A7-001"))
        self.assertEqual(result["status"], "done")
        self.assertEqual(result["sha256"], [hashlib.sha256(data).hexdigest()])
        self.assertEqual([event["action"] for event in result["history"]],
                         ["new", "start", "block", "resume", "review", "rework", "review", "block", "resume", "approve"])
        self.assertIn("通过", self.board("validate"))
        self.board("html")
        self.assertIn("&lt;移动&gt;", (self.a / "Production/Board.html").read_text(encoding="utf-8"))
        self.assertEqual(json.loads(self.board("show", "A7-002"))["status"], "cancelled")
        self.board("start", "A7-001", reject="不能执行")
        self.new(scope="../outside", reject="相对路径")

    def test_portfolio_uses_installed_modules_and_verifies_live_data(self):
        first = self.init()["id"]
        second = self.init(self.b, "BC", "样例乙")["id"]
        self.new()
        self.board("start", "A7-001")
        proof = self.a / "Proof/简报.md"
        proof.parent.mkdir()
        proof.write_text("原件", encoding="utf-8")
        self.board("review", "A7-001", "--changes", "移动", "--evidence", "Proof/简报.md", "--risk", "无")
        self.record(dict(kind="memory", title="目标", body="甲的手柄方案"))
        # 故意破坏游戏内的 Python 文件。安装目录的只读服务必须仍可工作。
        for root in (self.a, self.b):
            (root / "Production/Desk/service/__init__.py").write_text("raise RuntimeError()", encoding="utf-8")
        self.assertTrue(all(row["available"] for row in self.studio("status")["projects"]))
        with patch.object(os, "environ", self.env.copy()), patch.dict(sys.modules), \
                patch.object(sys, "path", [str(APP / "Production/Desk"), *sys.path]):
            from service.portfolio import Portfolio

            hub = Portfolio(APP)
            view = hub.state(first)
            self.assertEqual(view["studio"]["activeId"], first)
            self.assertEqual(view["tasks"][0]["evidenceStatus"], ["ok"])
            self.assertEqual(hub.state(second)["tasks"], [])
            self.assertIn("甲的手柄方案", hub.brief(first, "game_design"))
            self.assertNotIn("甲的手柄方案", hub.brief(second, "game_design"))
            self.assertEqual(hub.preview(first, "A7-001", 0)[1].decode(), "原件")
            with self.assertRaises(ValueError):
                hub.preview(second, "A7-001", 0)
            with self.assertRaises(ValueError):
                hub.brief("A7", "game_design")
            proof.write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "校验失败"):
                hub.preview(first, "A7-001", 0)
            self.assertNotEqual(view["revision"], hub.state(first)["revision"])
            self.studio("archive", "--project", first)
            self.assertEqual(hub.state(first)["tasks"], [])
            with self.assertRaisesRegex(ValueError, "归档"):
                hub.brief(first, "producer")
            self.studio("restore", "--project", first)
            self.assertEqual(len(hub.state(first)["tasks"]), 1)
            (self.a / PROFILE).unlink()
            unavailable = hub.state(first, had_history=True)
            self.assertTrue(unavailable["studio"]["error"])
            self.assertEqual(unavailable["tasks"], [])
            self.assertEqual(hub.state(second)["project"], "样例乙")

    def test_failed_init_and_invalid_data_are_recoverable(self):
        runtime = self.home / "临时安装"
        shutil.copytree(APP / "Production", runtime / "Production")
        starter = runtime / "Production/Desk/starter"
        template = starter / ".codex/agents/game_qa.toml"
        pristine = template.read_bytes()
        self.a.mkdir()
        rules = self.a / "AGENTS.md"
        rules.write_bytes(b"original")
        args = (runtime / "Production/Desk/studio.py", "init", "--root", self.a, "--key", "A7", "--name", "样例甲")
        for content, error in ((b"", "模板"), (b"broken =", "岗位")):
            template.write_bytes(content)
            self.invoke(*args, reject=error)
            self.assertEqual(list(self.a.iterdir()), [rules])
            self.assertEqual(rules.read_bytes(), b"original")
            self.assertFalse(self.index.exists())
        template.write_bytes(pristine)
        self.invoke(*args)
        original = self.index.read_bytes()
        self.index.write_bytes(b"")
        self.new(reject="projects.json")
        self.assertEqual(self.index.read_bytes(), b"")
        self.index.write_bytes(original)
        ledger = self.a / LEDGER
        saved = ledger.read_bytes()
        ledger.write_bytes(b"")
        self.new(reject="desk.json")
        self.assertFalse(any((self.a / "Production/Tasks").glob("*.json")))
        ledger.write_bytes(saved)
        self.new()
        broken = self.a / "Production/Desk/service/projects.py"
        broken.unlink()
        self.board("start", "A7-001", reject="组件缺失")
        self.desk("state", reject="组件缺失")
        shutil.copyfile(APP / "Production/Desk/service/projects.py", broken)
        self.assertIn("active", self.board("start", "A7-001"))

    def test_index_location_with_mock_local_profile(self):
        local = self.home / "模拟配置"
        env = dict(self.env, LOCALAPPDATA=str(local))
        del env["PRODUCER_DESK_REGISTRY"]
        # 仅计算索引位置，不读写文件。
        script = ("import sys; sys.path.insert(0, sys.argv[1]); "
                  "from service.projects import index_path; print(index_path())")
        actual = self.invoke("-c", script, APP / "Production/Desk", env=env).strip()
        self.assertEqual(Path(actual), local / "GameProducerWorkbench/projects.json")
        self.assertFalse(local.exists())


if __name__ == "__main__":
    unittest.main()
