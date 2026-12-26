"""美术工序的独立离线回归。只操作临时项目、合成证据和本次专用索引。"""

import base64
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


APP = Path(__file__).resolve().parents[1] / "App"
STUDIO = APP / "Production/Desk/studio.py"
ART = "Production/Desk/art.py"
SERVER = "Production/Desk/server.py"
BOARD = "Production/Tools/board.py"
FILE = "Production/Records/art.json"
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")
IMAGE = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUB"
                         "AScY42YAAAAASUVORK5CYII=")


class ArtFlowTests(unittest.TestCase):
    def setUp(self):
        box = tempfile.TemporaryDirectory(prefix="美术工序 验证 ")
        self.addCleanup(box.cleanup)
        self.home = Path(box.name).resolve()
        self.root = self.home / "项目 甲"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.home / "索引" / "projects.json"),
                        TEMP=str(self.home), TMP=str(self.home), LOCALAPPDATA=str(self.home / "本机"))
        self.project = json.loads(self.call(STUDIO, "init", "--root", self.root, "--key", "AL",
                                            "--name", "临时项目", cwd=self.home))["id"]
        self.assertTrue((self.root / ART).is_file())
        self.file = self.root / FILE
        self.task = "AL-001"
        self.new()
        self.rel = "Proof/样例 甲.png"
        self.proof = self.root / self.rel
        self.proof.parent.mkdir()
        self.proof.write_bytes(IMAGE)
        self.rev = 0

    def call(self, *args, reject=None, cwd=None):
        proc = subprocess.run([*PYTHON, *map(str, args)], env=self.env, cwd=cwd or self.root,
                              text=True, capture_output=True, encoding="utf8", timeout=30)
        self.assertNotIn("Traceback", proc.stderr, (args, proc.stderr))
        if reject:
            self.assertNotEqual(proc.returncode, 0, args)
            self.assertIn(reject, proc.stderr, args)
            return proc.stderr
        self.assertEqual(proc.returncode, 0, (args, proc.stderr))
        return proc.stdout

    def new(self, *extra):
        self.call(BOARD, "new", "--owner", "producer", "--title", "测试灯具", "--scope", "Art/" + self.task,
                  "--goal", "核对工序", "--milestone", "样机", "--accept", "逐项核实", *extra)

    def init(self, stages=None, preset="prop", active=True):
        if active:
            self.call(BOARD, "start", self.task)
        args = ["--preset", preset]
        if stages is not None:
            path = "验证步骤.json"
            (self.root / path).write_text(json.dumps(stages, ensure_ascii=False), encoding="utf-8-sig")
            args = ["--stages", path]
        flow = json.loads(self.call(ART, "init", self.task, *args))
        self.rev = flow["rev"]
        return flow

    def update(self, action, *args, note="临时回归", reject=None):
        before = self.file.read_bytes()
        raw = self.call(ART, action, self.task, *args, "--rev", self.rev, "--note", note, reject=reject)
        if reject:
            self.assertEqual(before, self.file.read_bytes())
            return raw
        flow = json.loads(raw)
        self.rev += 1
        self.assertEqual(flow["rev"], self.rev)
        return flow

    def done(self, key, *args, **opts):
        return self.update("done", key, "--evidence", self.rel, *args, **opts)

    def show(self):
        return json.loads(self.call(ART, "show", self.task))

    def cloud(self):
        return self.init([dict(id="tripo", title="云端交付", role="game_model", optional=True)])

    def test_presets_offline_skip_and_final_confirmation(self):
        task = self.root / "Production/Tasks/AL-001.json"
        before = task.read_bytes()
        flow = self.init(active=False)
        self.assertEqual((flow["rev"], flow["budget"], flow["authorization"]), (1, 0, ""))
        self.assertEqual(task.read_bytes(), before)
        self.assertEqual(flow, self.show())
        self.update("start", "brief", reject="尚未开工")
        self.update("authorize", "--budget", 50, reject="尚未开工")
        self.call(BOARD, "start", self.task)
        before = task.read_bytes()
        self.call(ART, "init", self.task, "--preset", "prop", reject="已登记")
        self.call(ART, "block", self.task, "brief", "--rev", 0, "--note", "旧修订", reject="版本冲突")
        self.update("start", "split", reject="上游")
        self.update("skip", "brief", reject="可选工序")
        self.update("assign", "split", "--role", "game_model")
        self.update("assign", "split", "--role", "game_absent", reject="岗位不存在")
        self.assertIn("分件与命名", self.call(SERVER, "brief", "game_model"))
        for key in ("brief", "concept", "split", "review"):
            self.update("start", key)
            self.done(key)
        self.update("start", "tripo", reject="未获外发授权")
        self.update("block", "tripo", note="未获授权")
        self.update("resume", "tripo", reject="未获外发授权")
        flow = self.update("skip", "tripo", note="离线验证，未调用")
        self.assertEqual(flow["stages"][4]["status"], "skipped")
        self.assertEqual((flow["charges"], flow["spent"]), ([], 0))
        for key in ("blender", "material", "engine", "qa", "final"):
            self.update("start", key)
            self.done(key)
        self.update("block", "feedback", note="等待用户意见")
        self.update("resume", "feedback")
        self.done("feedback", reject="明确同意")
        self.done("feedback", "--confirmed", note="合成案例，模拟已明确同意")
        self.assertEqual(task.read_bytes(), before)
        self.assertEqual(json.loads(self.call(BOARD, "show", self.task))["status"], "active")
        self.task = "AL-002"
        self.new("--maintenance")
        self.assertNotIn("artFlow", json.loads(self.call(SERVER, "state"))["tasks"][1])
        flow = self.init(preset="character")
        roles = {s["id"]: s["role"] for s in flow["stages"]}
        self.assertEqual((roles["rig"], roles["animation"], roles["engine"]),
                         ("game_techart", "game_fx", "game_engine"))
        self.assertNotIn(self.task, self.call(SERVER, "brief", "game_fx"))

    def test_art_proofs_live_refresh_rework_and_old_preview(self):
        self.init([dict(id="draw", title="原画", role="game_visual"),
                   dict(id="review", title="复核", role="game_art")])
        self.update("start", "draw")
        model = self.root / "Proof/附件.glb"
        model.write_bytes(b"test-data-only")
        self.done("draw", "--evidence", "Proof/附件.glb")
        self.update("start", "review")
        original = self.done("review")
        image, asset = original["stages"][0]["evidence"]
        self.assertEqual(image["sha256"], hashlib.sha256(IMAGE).hexdigest())
        self.assertEqual((asset["previewIndex"], asset["status"]), (-1, "ok"))
        self.update("rework", "draw", "--reviewer", "game_visual", reject="不能自审")
        with patch.object(os, "environ", self.env.copy()), patch.dict(sys.modules), \
                patch.object(sys, "path", [str(APP / "Production/Desk"), *sys.path]):
            from service.portfolio import Portfolio

            hub = Portfolio(APP)
            view = hub.state(self.project)
            self.assertEqual(view["tasks"][0]["artFlow"], original)
            self.assertEqual(view["tasks"][0]["evidence"], [])
            index = image["previewIndex"]
            self.assertEqual(hub.preview(self.project, self.task, index), ("image/png", IMAGE))
            for invalid in (-1, 0, index + 1, True):
                with self.assertRaises(ValueError):
                    hub.preview(self.project, self.task, invalid)
            self.proof.write_bytes(b"altered")
            model.unlink()
            with self.assertRaisesRegex(ValueError, "校验失败"):
                hub.preview(self.project, self.task, index)
            current = hub.state(self.project)
            self.assertNotEqual(view["revision"], current["revision"])
            rows = current["tasks"][0]["artFlow"]["stages"][0]["evidence"]
            self.assertEqual([r["status"] for r in rows], ["changed", "missing"])
            flow = self.update("rework", "draw", "--reviewer", "game_art", note="修复证据")
            for step in flow["stages"]:
                self.assertEqual((step["status"], step["evidence"]), ("queued", []))
                self.assertEqual(step["history"][-2]["evidence"][0]["sha256"], image["sha256"])
            self.assertEqual(flow["stages"][-1]["history"][-1]["action"], "invalidate")
            self.proof.write_bytes(IMAGE)
            self.update("start", "draw")
            new = self.done("draw")
            self.assertNotEqual(new["stages"][0]["evidence"][0]["previewIndex"], index)
            with self.assertRaisesRegex(ValueError, "失效"):
                hub.preview(self.project, self.task, index)
            self.proof.write_bytes(b"modified")
            self.update("start", "review", reject="证据内容已改变")
            self.proof.write_bytes(IMAGE)
            self.update("start", "review")

    def test_budget_unknown_and_actual_overrun(self):
        self.cloud()
        self.update("authorize", "--budget", -1, reject="非负整数")
        self.update("authorize", "--budget", 15, note="模拟授权，仅此合成示例")
        self.update("start", "tripo")
        self.update("reserve", "--amount", 16, "--ref", "A", reject="超出积分预算")
        self.update("reserve", "--amount", 12, "--ref", "A")
        self.update("authorize", "--budget", 11, reject="低于")
        self.update("reserve", "--amount", 1, "--ref", "B", reject="禁止重试")
        flow = self.update("settle", "--ref", "A", "--result", "unknown")
        self.assertTrue(flow["pending"])
        self.assertEqual((flow["stages"][0]["status"], flow["reserved"]), ("blocked", 12))
        self.update("resume", "tripo", reject="禁止重试")
        self.update("skip", "tripo", reject="禁止重试")
        self.update("reserve", "--amount", 1, "--ref", "B", reject="禁止重试")
        flow = self.update("settle", "--ref", "A", "--result", "spent", "--amount", 10)
        self.assertEqual((flow["spent"], flow["reserved"]), (10, 0))
        self.update("settle", "--ref", "A", "--result", "spent", reject="已结清")
        self.update("resume", "tripo")
        self.update("reserve", "--amount", 1, "--ref", "a", reject="已使用")
        self.update("reserve", "--amount", 6, "--ref", "B", reject="超出积分预算")
        self.update("reserve", "--amount", 5, "--ref", "B")
        flow = self.update("settle", "--ref", "B", "--result", "spent", "--amount", 8)
        self.assertEqual((flow["spent"], flow["reserved"], flow["overBudget"]), (18, 0, True))
        self.update("reserve", "--amount", 0, "--ref", "C", reject="超出积分预算")
        self.done("tripo")
        flow = self.update("rework", "tripo", "--reviewer", "game_art")
        self.assertEqual((flow["spent"], flow["authorization"]), (18, ""))
        self.update("start", "tripo", reject="未获外发授权")
        self.update("authorize", "--budget", 20)
        self.update("start", "tripo")
        self.done("tripo", reject="本轮没有")
        self.task = "AL-002"
        self.new()
        self.cloud()
        self.update("authorize", "--budget", 5)
        self.update("start", "tripo")
        self.update("reserve", "--amount", 1, "--ref", "A", reject="已使用")

    def test_free_authorized_call_does_not_imply_payment(self):
        self.cloud()
        self.update("reserve", "--ref", "F", "--amount", 0, reject="授权")
        self.update("authorize", "--budget", 0, note="模拟明确外发，限定免费")
        self.update("start", "tripo")
        self.update("reserve", "--ref", "F", "--amount", 0)
        self.update("reserve", "--ref", "G", "--amount", 0, reject="禁止重试")
        self.update("settle", "--ref", "F", "--result", "unknown")
        self.update("resume", "tripo", reject="禁止重试")
        self.update("settle", "--ref", "F", "--result", "released")
        self.update("resume", "tripo")
        self.done("tripo", reject="本轮没有")
        self.update("reserve", "--ref", "G", "--amount", 0)
        self.update("settle", "--ref", "G", "--result", "spent", "--amount", 0)
        flow = self.done("tripo")
        self.assertEqual((flow["spent"], flow["reserved"], flow["pending"]), (0, 0, False))
        self.assertEqual([c["status"] for c in flow["charges"]], ["released", "spent"])

    def test_task_state_and_settlement_after_cancel(self):
        self.cloud()
        self.update("authorize", "--budget", 10)
        self.update("start", "tripo")
        self.update("reserve", "--amount", 7, "--ref", "U1")
        self.call(BOARD, "block", self.task, "--reason", "等待收据")
        self.update("reserve", "--amount", 1, "--ref", "U2", reject="任务阻塞")
        self.update("block", "tripo")
        self.update("resume", "tripo", reject="任务阻塞")
        self.update("settle", "--ref", "U1", "--result", "unknown")
        self.update("revoke")
        self.call(BOARD, "cancel", self.task, "--reason", "停止试验")
        self.update("authorize", "--budget", 10, reject="已取消")
        self.update("reserve", "--ref", "U2", "--amount", 1, reject="已取消")
        flow = self.update("settle", "--ref", "U1", "--result", "spent", "--amount", 4)
        self.assertEqual((flow["spent"], flow["reserved"], flow["pending"]), (4, 0, False))
        self.update("settle", "--ref", "U1", "--result", "spent", reject="已结清")
        self.task = "AL-002"
        self.new()
        self.init([dict(id="proof", title="复查", role="game_qa")])
        self.update("start", "proof")
        self.call(BOARD, "review", self.task, "--changes", "模拟", "--risk", "无", "--evidence", self.rel)
        self.done("proof", reject="待复核")
        self.call(BOARD, "approve", self.task, "--reviewer", "game_qa", "--verdict", "验证通过")
        self.update("block", "proof", reject="已完成")
        self.assertEqual(self.show()["stages"][0]["status"], "active")

    def test_input_validation_and_recovery(self):
        self.call(BOARD, "start", self.task)
        self.call(ART, "init", "ZZ-001", "--preset", "prop", reject="找不到")
        self.call(ART, "init", self.task, "--stages", "../逃逸.json", reject="路径")
        row = dict(id="draft", title="本地验证", role="game_qa")
        for data, message in (([], "非空数组"), ([row, row], "工序编号重复"),
                              ([dict(row, optional="true")], "布尔值"),
                              ([dict(row, role="game_absent")], "岗位目录"),
                              ([dict(row, password="模拟")], "每道工序")):
            (self.root / "步骤.json").write_text(json.dumps(data), encoding="utf-8")
            self.call(ART, "init", self.task, "--stages", "步骤.json", reject=message)
            self.assertFalse(self.file.exists())
        self.init([row], active=False)
        self.update("authorize", "--budget", 1, reject="离线工序")
        for value in ("TRIPO_API_KEY=DEMO", "Bearer TEST", "tsk_" + "x" * 12, "token:demo"):
            reason = self.update("start", "draft", note=value, reject="敏感内容")
            self.assertNotIn(value, reason)
            self.assertNotIn(value.encode(), self.file.read_bytes())
        self.update("start", "draft")
        for value in ("../越界.png", "Proof/../越界.png", "Proof/.私有.png", str(self.proof),
                      "Production/Records/desk.json", "Proof/示例.exe", "Proof//示例.jpg"):
            self.update("done", "draft", "--evidence", value, reject="路径")
        self.proof.write_bytes(b"")
        self.done("draft", reject="非空文件")
        self.proof.write_bytes(IMAGE)
        extra = self.proof.with_name("另一个文件.png")
        os.link(self.proof, extra)
        self.done("draft", reject="硬链接")
        extra.unlink()
        self.done("draft", "--evidence", self.rel, reject="证据重复")
        self.done("draft")
        valid = self.file.read_bytes()
        for data, reason in ((b"", "JSON"), (b'{"schema":1,"schema":1}', "JSON"),
                             (valid.replace(self.project.encode(), b"f" * 32), "项目身份"),
                             (valid.replace(b'"rev": 3', b'"rev": 2'), "修订号"),
                             (valid.replace(b'"action": "start"', b'"action": "invalid"'), "未知工序操作")):
            self.file.write_bytes(data)
            self.call(ART, "show", self.task, reject=reason)
            self.update("rework", "draft", "--reviewer", "game_art", reject=reason)
        self.file.write_bytes(valid)
        self.assertEqual(self.show()["rev"], self.rev)
        path = self.root / "Production/Desk/service/artflow.py"
        data = path.read_bytes()
        try:
            path.unlink()
            self.call(ART, "show", self.task, reject="组件缺失")
        finally:
            path.write_bytes(data)
        self.assertEqual(self.show()["rev"], self.rev)

    def test_concurrent_write_archive_and_failed_replace(self):
        self.init()
        cmd = [*PYTHON, ART, "start", self.task, "brief", "--rev", "1", "--note", "并发验证"]
        procs = [subprocess.Popen(cmd, cwd=self.root, env=self.env, stdout=subprocess.PIPE,
                                  stderr=subprocess.PIPE, text=True, encoding="utf-8") for _ in range(2)]
        try:
            results = [p.communicate(timeout=30) for p in procs]
        finally:
            for proc in procs:
                if proc.poll() is None:
                    proc.kill()
                    proc.wait()
        self.assertEqual(sorted(p.returncode for p in procs), [0, 1])
        self.assertIn("版本冲突", "".join(error for _, error in results))
        self.rev = self.show()["rev"]
        self.assertEqual(self.rev, 2)
        before = self.file.read_bytes()
        script = (
            "import sys; sys.path.insert(0, 'Production/Desk'); import art; from unittest.mock import patch\n"
            "with patch('pathlib.Path.replace', side_effect=OSError('模拟磁盘故障')):\n"
            "    try: art.main(['block', 'AL-001', 'brief', '--rev', '2', '--note', '故障验证'])\n"
            "    except OSError: print('已拒绝替换')\n"
        )
        self.assertIn("已拒绝替换", self.call("-c", script))
        self.assertEqual(self.file.read_bytes(), before)
        self.assertFalse(list(self.file.parent.glob("*.tmp")))
        self.call(self.root / ART, "show", self.task, cwd=self.home, reject="工作目录")
        self.call(STUDIO, "archive", "--project", self.project)
        self.call(ART, "show", self.task, reject="归档")
        self.update("block", "brief", reject="归档")
        self.call(STUDIO, "restore", "--project", self.project)
        self.update("block", "brief")
        self.call(STUDIO, "rename", "--project", self.project, "--name", "项目改名")
        self.update("resume", "brief")
        self.assertEqual(self.show()["rev"], 4)

    def test_character_direction_and_reset(self):
        flow = self.init(preset="character")
        self.assertTrue(flow["directionGate"])
        self.assertEqual(len(flow["stages"]), 16)
        self.update("authorize", "--budget", 50, reject="选定画风")
        self.update("assign", "studies", "--role", "game_art", reject="不同岗位")
        self.update("assign", "critique", "--role", "game_visual", reject="不同岗位")
        self.update("assign", "direction", "--role", "game_art", reject="制作人")
        self.update("start", "brief")
        self.done("brief")
        self.update("start", "studies")
        self.done("studies", reject="两张")
        second = "Proof/候选乙.png"
        (self.root / second).write_bytes(IMAGE)
        self.done("studies", "--evidence", second, reject="内容不同")
        (self.root / second).write_bytes(b"wrong")
        self.done("studies", "--evidence", second, reject="图像格式")
        (self.root / second).write_bytes(IMAGE + b"B")
        self.done("studies", "--evidence", second, "--established", reject="一张")
        options = self.done("studies", "--evidence", second)
        self.assertEqual(len(options["stages"][1]["evidence"]), 2)
        self.update("start", "direction", reject="上游")
        self.update("start", "critique")
        self.done("critique", reject="复核报告")
        report = "Proof/反馈.md"
        (self.root / report).write_text("  ", encoding="utf-8")
        self.update("done", "critique", "--evidence", report, reject="不能为空")
        (self.root / report).write_text("乙的重心更低，手势在卡面仍能读出", encoding="utf-8")
        self.update("done", "critique", "--evidence", report)
        self.update("start", "direction")
        self.update("start", "concept", reject="上游")
        self.done("direction", reject="明确选定")
        self.done("direction", "--confirmed", "--evidence", second, reject="一张原图")
        self.update("done", "direction", "--evidence", report, "--confirmed", reject="本轮试稿")
        self.done("direction", "--confirmed")
        self.assertEqual(self.show()["authorization"], "")
        (self.root / second).write_bytes(IMAGE + b"C")
        self.update("authorize", "--budget", 10, reject="内容已改变")
        (self.root / second).write_bytes(IMAGE + b"B")
        self.update("authorize", "--budget", 10)
        self.update("start", "concept")
        reset = self.update("rework", "studies", "--reviewer", "game_art")
        self.assertEqual((reset["authorization"], reset["budget"]), ("", 0))
        self.assertTrue(all(s["status"] == "queued" and not s["evidence"] for s in reset["stages"][1:]))
        self.update("authorize", "--budget", 10, reject="选定画风")
        self.update("start", "studies")
        self.done("studies", "--established", note="模拟用户指定已有基准")
        self.update("start", "critique")
        self.update("done", "critique", "--evidence", report)
        self.update("start", "direction")
        self.update("done", "direction", "--evidence", second, "--confirmed", reject="本轮试稿")
        self.done("direction", "--confirmed")
        self.assertEqual(self.show()["stages"][3]["status"], "done")

    def test_illustration_and_custom_direction(self):
        flow = self.init(preset="illustration")
        self.assertEqual([s["id"] for s in flow["stages"]],
                         "brief studies critique direction concept review final feedback".split())
        self.update("authorize", "--budget", 0, reject="选定画风")
        self.task = "AL-002"
        self.new()
        path = "自定义.json"
        (self.root / path).write_text('[{"id":"shot","title":"Test","role":"game_visual"}]')
        custom = json.loads(self.call(ART, "init", self.task, "--stages", path, "--with-direction"))
        self.assertEqual([s["id"] for s in custom["stages"]], "brief studies critique direction shot".split())

    def test_old_custom_direction_does_not_acquire_new_rules(self):
        flow = self.init([dict(id="direction", title="历史自定义步骤", role="game_visual")])
        self.assertNotIn("directionGate", flow)
        self.update("start", "direction")
        self.done("direction")

    def test_custom_role_prefix_and_engine_suffix(self):
        with patch.dict(sys.modules), patch.object(sys, "path", [str(APP / "Production/Desk"), *sys.path]):
            from service.artflow import preset
            from types import SimpleNamespace

            for prefix in ("test_", "test"):
                rows = preset("character", SimpleNamespace(role_prefix=prefix), {"test_ue"})
                roles = {s["id"]: s["role"] for s in rows}
                self.assertEqual((roles["engine"], roles["tripo"], roles["blender"], roles["feedback"]),
                                 ("test_ue", "test_model", "test_techart", "producer"))


if __name__ == "__main__":
    unittest.main()
