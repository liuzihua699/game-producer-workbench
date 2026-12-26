"""用独立索引、临时项目及实际内嵌通道验证看板的过程稿。"""

import base64
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
from datetime import datetime
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "App"
STUDIO = APP / "Production/Desk/studio.py"
BOARD = "Production/Tools/board.py"
ART = "Production/Desk/art.py"
TASK = "Production/Tasks/DR-001.json"
READER = (ROOT / "src/Windows/Host/reader.py").read_text(encoding="utf-8")
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUB"
                       "AScY42YAAAAASUVORK5CYII=")


class ReaderArtTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory(prefix="只读图册 ")
        self.addCleanup(folder.cleanup)
        self.home = Path(folder.name).resolve()
        self.root = self.home / "临时项目"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.home / "索引/projects.json"),
                        TEMP=str(self.home), TMP=str(self.home), LOCALAPPDATA=str(self.home / "本机"))
        self.project = self.call(STUDIO, "init", "--root", self.root, "--key", "DR",
                                 "--name", "图册测试", cwd=self.home)["id"]
        self.call(BOARD, "new", "--owner", "producer", "--title", "角色", "--milestone", "样机",
                  "--scope", "Art/角色", "--scope", "Art/角色/B", "--scope", "Proof/样稿",
                  "--scope", "Art/附件.glb", "--scope", "QA/Reports/Avatars", "--scope", "Tools",
                  "--goal", "试稿", "--accept", "看图")
        self.connect()

    def call(self, *args, cwd=None):
        run = subprocess.run([*PYTHON, *args], cwd=cwd or self.root, env=self.env, capture_output=True,
                             text=True, encoding="utf-8", timeout=30)
        self.assertEqual(run.returncode, 0, run.stderr)
        if args[0] != BOARD or args[1] == "show":
            return json.loads(run.stdout)

    def connect(self):
        # 和客户端一样用 -c，覆盖内嵌脚本在 Windows 上的实际命令行长度限制。
        self.reader = subprocess.Popen([*PYTHON, "-c", READER, APP], cwd=APP, env=self.env,
                                       stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        self.addCleanup(self.disconnect, self.reader)

    def disconnect(self, reader):
        _, err = reader.communicate(timeout=10)
        self.assertEqual(reader.returncode, 0, err)

    def request(self, op="state", **fields):
        fields.setdefault("projectId", self.project)
        self.reader.stdin.write((json.dumps(dict(op=op, **fields)) + "\n").encode())
        self.reader.stdin.flush()
        size = int.from_bytes(self.reader.stdout.read(4), "little")
        self.assertGreater(size, 0)
        header = json.loads(self.reader.stdout.read(size))
        if "length" in header:
            header["bytes"] = self.reader.stdout.read(header["length"])
        return header

    def preview(self, index, task="DR-001"):
        return self.request("proof", task=task, index=index)

    def write(self, path, data=PNG):
        item = self.root / path
        item.parent.mkdir(exist_ok=True, parents=True)
        item.write_bytes(data)
        return item

    def rows(self, view):
        rows = view["tasks"][0]["artDrafts"]
        self.assertEqual(len(rows), len({i["path"] for i in rows}))
        return {i["path"]: i for i in rows}

    def test_model_review_images_follow_only_the_assigned_subfolder(self):
        rel = "QA/Reports/Avatars/角色/Review.png"
        self.write(rel)
        self.write("QA/Reports/Other/Review.png")
        self.write("QA/Reports/Avatars/角色/Review.json", b"{}")
        rows = self.rows(self.request()["state"])
        self.assertEqual(list(rows), [rel])
        self.assertEqual(self.preview(rows[rel]["previewIndex"])["bytes"], PNG)

    def test_recursive_live_refresh_preview_and_worker_restart(self):
        before = (self.root / TASK).read_bytes()
        empty = self.request()["state"]
        self.assertFalse(self.rows(empty))
        rel = "Art/角色/B/v04/立绘.PNG"
        path = self.write(rel)
        self.write("Art/附件.glb", b"model")
        self.write("Proof/样稿/侧面.obj", b"model")
        first = self.request(revision=empty["revision"])["state"]
        rows = self.rows(first)
        self.assertEqual(set(rows), {rel, "Art/附件.glb", "Proof/样稿/侧面.obj"})
        self.assertEqual((rows["Art/附件.glb"]["status"], rows["Art/附件.glb"]["previewIndex"]), ("info", -1))
        self.assertIsNotNone(datetime.fromisoformat(rows[rel]["at"]).tzinfo)
        self.assertEqual(rows[rel]["sha256"], hashlib.sha256(PNG).hexdigest())
        self.assertEqual(self.request(revision=first["revision"]), {})
        index = rows[rel]["previewIndex"]
        self.assertTrue(2_000_000_100 <= index < 2**31)
        self.assertEqual(self.preview(index)["bytes"], PNG)
        self.assertIn("error", self.preview(index, "DR-002"))
        self.assertIn("error", self.request("proof", task="DR-001", index=index, projectId="other"))
        self.connect()
        self.assertEqual(self.preview(index)["bytes"], PNG)
        self.assertEqual(self.request(revision=first["revision"]), {})
        path.write_bytes(PNG + b"v2")
        self.assertIn("error", self.preview(index))
        changed = self.request(revision=first["revision"])["state"]
        new = self.rows(changed)[rel]["previewIndex"]
        self.assertNotEqual(index, new)
        self.assertIn("error", self.preview(index))
        self.assertEqual(self.preview(new)["bytes"], PNG + b"v2")
        path.unlink()
        self.assertIn("error", self.preview(new))
        self.assertNotIn(rel, self.rows(self.request(revision=changed["revision"])["state"]))
        self.assertEqual((self.root / TASK).read_bytes(), before)
        self.assertNotIn("artDrafts", self.call("Production/Desk/server.py", "state")["tasks"][0])

    def test_same_stamp_change_and_archived_project(self):
        rel = "Art/角色/头像.png"
        path = self.write(rel)
        first = self.request()["state"]
        index = self.rows(first)[rel]["previewIndex"]
        stamp = path.stat()
        path.write_bytes(PNG[:-1] + b"x")
        os.utime(path, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
        self.assertIn("error", self.preview(index))
        refreshed = self.request(revision=first["revision"])["state"]
        current = self.rows(refreshed)[rel]["previewIndex"]
        self.assertNotEqual(index, current)
        self.call(STUDIO, "archive", "--project", self.project, cwd=self.home)
        self.assertIn("error", self.preview(current))
        self.assertFalse(self.request()["state"]["tasks"])

    def test_boundaries_and_dropped_scope(self):
        for name in ("Tools/外部.png", "Art/角色/.cache/图.png", "Art/角色/文字.txt", "Art/附件.png",
                     "Art/其他/原图.png", "Proof/样稿/附件.html", "Art/角色/token=abcdef.png"):
            self.write(name)
        self.write("Art/角色/伪装.png", b"not an image")
        self.write("Art/角色/空文件.png", b"")
        huge = self.write("Art/角色/过大.png")
        with huge.open("r+b") as stream:
            stream.truncate(32 * 1024 * 1024 + 1)
        os.link(self.root / "Tools/外部.png", self.root / "Art/角色/硬链接.png")
        rel = "Proof/样稿/立绘.png"
        self.write(rel)
        task = self.call(BOARD, "show", "DR-001")
        task["scope"].extend(["Art/../Tools", "Art/绝对路径:流", "Proof/缺失"])
        task["artDrafts"] = [{"previewIndex": 2000001001, "path": "Art/附件.png"}]
        self.write(TASK, json.dumps(task).encode())
        rows = self.rows(self.request()["state"])
        self.assertEqual(list(rows), [rel])
        self.assertIn("error", self.preview(2000001001))
        task["scope"] = ["Tools"]
        self.write(TASK, json.dumps(task).encode())
        self.assertIn("error", self.preview(rows[rel]["previewIndex"]))
        self.assertFalse(self.rows(self.request()["state"]))

    def test_registered_proofs_and_verified_history(self):
        rel = "Proof/样稿/原件.png"
        path = self.write(rel)
        draft = self.rows(self.request()["state"])[rel]["previewIndex"]
        self.call(BOARD, "start", "DR-001")
        self.call(ART, "init", "DR-001", "--preset", "prop")
        self.call(ART, "start", "DR-001", "brief", "--rev", "1", "--note", "开始")
        self.call(ART, "done", "DR-001", "brief", "--rev", "2", "--note", "完成", "--evidence", rel)
        self.assertIn("error", self.preview(draft))
        view = self.request()["state"]
        self.assertFalse(self.rows(view))
        registered = view["tasks"][0]["artFlow"]["stages"][0]["evidence"][0]["previewIndex"]
        self.assertEqual(self.preview(registered)["bytes"], PNG)
        path.write_bytes(PNG + b"changed")
        self.assertFalse(self.rows(self.request()["state"]))
        self.assertIn("error", self.preview(registered))
        self.call(ART, "rework", "DR-001", "brief", "--rev", "3", "--reviewer", "game_art", "--note", "退修")
        self.assertFalse(self.rows(self.request()["state"]))
        path.write_bytes(PNG)
        old = self.rows(self.request()["state"])[rel]
        self.assertTrue(old["historical"])
        self.assertEqual(self.preview(old["previewIndex"])["bytes"], PNG)
        self.assertIn("error", self.preview(registered))
        self.call(BOARD, "review", "DR-001", "--changes", "登记到任务", "--evidence", rel, "--risk", "无")
        self.assertFalse(self.rows(self.request()["state"]))
        self.assertEqual(self.preview(0)["bytes"], PNG)


if __name__ == "__main__":
    unittest.main()
