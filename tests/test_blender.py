"""独立测试目录内的最小 GLB 夹具。设置 PRODUCER_TEST_BLENDER 可追加后台导入和渲染实测。"""

import hashlib
import json
import os
import struct
import subprocess
import sys
import tempfile
import unittest
import zlib
from pathlib import Path


APP = Path(__file__).resolve().parents[1] / "App/Production"
BRIDGE = APP / "Art/BlenderBridge.py"
STUDIO = APP / "Desk/studio.py"
PYTHON = (sys.executable, "-I", "-B", "-S", "-X", "utf8")
BLENDER = os.environ.get("PRODUCER_TEST_BLENDER")


def png():
    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    ihdr = struct.pack(">IIBBBBB", 2, 2, 8, 6, 0, 0, 0)
    pixels = (b"\x00" + b"\x4b\xa9\xc0\xff" * 2) * 2
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b"")


def triangle(*, rigged=False, mutate=None):
    """单个三角面，仅用于验证导入，不作美术样品。"""
    views, accessors = [], []
    binary = bytearray()

    def add(data):
        start = len(binary)
        views.append(dict(buffer=0, byteOffset=start, byteLength=len(data)))
        binary.extend(data)
        binary.extend(b"\0" * (-len(binary) % 4))
        return len(views) - 1

    def acc(kind, n, data, component=5126, **extra):
        fmt = {5126: "f", 5123: "H", 5121: "B"}[component]
        view = add(struct.pack(f"<{len(data)}{fmt}", *data))
        accessors.append(dict(bufferView=view, type=kind, count=n, componentType=component, **extra))
        return len(accessors) - 1

    position = acc("VEC3", 3, [-1, 0, -0.5, 1, 0, 0.5, 0, 1, 0], min=[-1, 0, -0.5], max=[1, 1, 0.5])
    attrs = dict(POSITION=position, NORMAL=acc("VEC3", 3, [-0.4472136, 0, 0.8944272] * 3),
                 TEXCOORD_0=acc("VEC2", 3, [0, 0, 1, 0, 0.5, 1]))
    prim = dict(attributes=attrs, indices=acc("SCALAR", 3, [0, 1, 2], 5123), material=0)
    doc = dict(asset=dict(version="2.0"), scene=0, scenes=[dict(nodes=[0])], nodes=[dict(mesh=0)],
               meshes=[dict(primitives=[prim])], bufferViews=views, accessors=accessors,
               materials=[dict(doubleSided=True, pbrMetallicRoughness=dict(
                   baseColorTexture=dict(index=0), metallicFactor=0.0))],
               textures=[dict(source=0)], images=[dict(bufferView=add(png()), mimeType="image/png")])
    if rigged:
        attrs.update(JOINTS_0=acc("VEC4", 3, [0] * 12, 5121),
                     WEIGHTS_0=acc("VEC4", 3, [1, 0, 0, 0] * 3))
        doc["nodes"][0]["skin"] = 0
        doc["nodes"].append(dict(name="joint"))
        doc["scenes"][0]["nodes"].append(1)
        matrix = acc("MAT4", 1, [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1])
        doc["skins"] = [dict(joints=[1], inverseBindMatrices=matrix)]
        time = acc("SCALAR", 2, [0, 1], min=[0], max=[1])
        values = acc("VEC3", 2, [0, 0, 0, 0, 0.1, 0])
        doc["animations"] = [dict(name="motion", samplers=[dict(input=time, output=values)],
                                  channels=[dict(sampler=0, target=dict(node=1, path="translation"))])]
    doc["buffers"] = [dict(byteLength=len(binary))]
    if mutate:
        mutate(doc)
    header = json.dumps(doc).encode()
    header += b" " * (-len(header) % 4)
    return (struct.pack("<4sIII4s", b"glTF", 2, 28 + len(header) + len(binary), len(header), b"JSON")
            + header + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def request(identifier, method, **params):
    return dict(jsonrpc="2.0", id=identifier, method=method, params=params)


def call(identifier, arguments, name="blender_prepare"):
    return request(identifier, "tools/call", name=name, arguments=arguments)


class BlenderTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="美术 测试 ")
        self.addCleanup(temp.cleanup)
        self.home = Path(temp.name).resolve()
        self.root = self.home / "演示 游戏"
        self.index = self.home / "索引" / "projects.json"
        self.env = dict(os.environ, PRODUCER_DESK_REGISTRY=str(self.index),
                        **{k: str(self.home) for k in ("LOCALAPPDATA", "APPDATA", "TEMP", "TMP",
                                                        "HOME", "USERPROFILE")})
        self.run_cli(STUDIO, "init", "--root", self.root, "--key", "PR", "--name", "临时游戏")
        self.inbox = self.root / "Work/Art/Inbox"
        self.output = self.root / "Work/Art/Blender"
        self.inbox.mkdir(parents=True)
        self.file = self.inbox / "衣料 乙.glb"
        self.file.write_bytes(triangle())
        self.args = dict(projectRoot=str(self.root), job="第一 版", inputs=[self.file.name])
        self.fake = self.home / "missing/blender.exe"
        # 即使 cwd 指向游戏目录，也不能从项目中引入模块。
        for name in ("glb_check.py", "json.py", "service.py"):
            (self.root / name).write_text('raise RuntimeError("project module loaded")', encoding="utf-8")

    def run_cli(self, *args, data=None, error=None):
        p = subprocess.run([*PYTHON, *args], env=self.env, cwd=self.root if self.root.exists() else self.home,
                           input=data, capture_output=True, encoding="utf-8", timeout=180)
        self.assertNotIn("Traceback", p.stderr, (args, p.stderr))
        if error:
            self.assertNotEqual(p.returncode, 0)
            self.assertIn(error, p.stderr)
        else:
            self.assertEqual(p.returncode, 0, p.stderr)
        return p.stdout

    def rpc(self, *messages, blender=None):
        lines = [request(0, "initialize", protocolVersion="2025-06-18", capabilities={}),
                 dict(jsonrpc="2.0", method="notifications/initialized"), *messages]
        data = "".join((line if isinstance(line, str) else json.dumps(line, ensure_ascii=False)) + "\n"
                       for line in lines)
        out = self.run_cli(BRIDGE, "--blender", blender or self.fake, "stdio", data=data)
        responses = [json.loads(line) for line in out.splitlines()]
        self.assertEqual(responses[0]["result"]["protocolVersion"], "2025-06-18")
        self.assertEqual(len(responses), len(messages) + 1)
        return responses[1:]

    def test_mcp_protocol_errors_recover(self):
        messages = [request(1, "tools/list"), "{bad", "x" * 70000, request(2, "run_script"),
                    call(3, {}, name="shell"), call(4, dict(path="x.py"), name="blender_probe"),
                    request(5, "ping")]
        tools, broken, large, method, tool, injected, ping = self.rpc(*messages)
        self.assertEqual([t["name"] for t in tools["result"]["tools"]], ["blender_probe", "blender_prepare"])
        self.assertTrue(all(not t["inputSchema"]["additionalProperties"] for t in tools["result"]["tools"]))
        self.assertEqual([r["error"]["code"] for r in (broken, large, method, tool)],
                         [-32700, -32700, -32601, -32602])
        self.assertTrue(injected["result"]["isError"])
        self.assertEqual(ping, dict(jsonrpc="2.0", id=5, result={}))

    def test_unsafe_arguments_and_missing_dependency(self):
        cases = [dict(job="../outside"), dict(job="CON"), dict(job="bad."), dict(job="/tmp"),
                 dict(script="test.py"), dict(blender="bad.exe"), dict(normalize=1), dict(size=True),
                 dict(views=["front", "front"]), dict(views=["../../other"]), dict(views=[]),
                 dict(inputs=[]), dict(inputs=[self.file.name] * 2), dict(projectRoot=str(self.home)),
                 dict(projectRoot="."), dict(projectRoot=r"\\server\share")]
        cases += [dict(inputs=[s]) for s in ("../逃逸.glb", r"..\other.glb", "model.blend", "script.py",
                                             "bad.glb:stream", "//server/share.glb", str(self.file),
                                             "ftp://host/a.glb", "CON.glb", "a/./b.glb", "missing.glb")]
        replies = self.rpc(*(call(i, self.args | case) for i, case in enumerate(cases, 1)),
                           call(80, self.args), call(81, {}, "blender_probe"))
        for case, row in zip(cases, replies):
            self.assertTrue(row["result"]["isError"], case)
            self.assertNotIn("blender.exe", row["result"]["content"][0]["text"], case)
        for row in replies[-2:]:
            self.assertIn("blender.exe", row["result"]["content"][0]["text"])
        self.assertFalse(self.output.exists())

    def test_glb_validation_rejects_before_blender(self):
        broken = [b"", b"not an asset", triangle()[:-1], triangle() + b"junk",
                  triangle(mutate=lambda d: d["buffers"][0].update(uri="file:///other.bin")),
                  triangle(mutate=lambda d: d["images"][0].update(uri="https://example.invalid/t.png")),
                  triangle(mutate=lambda d: d["images"][0].update(uri="data:image/png;base64,AA==")),
                  triangle(mutate=lambda d: d.update(extensionsUsed=["EXT_meshopt_compression"])),
                  triangle(mutate=lambda d: d.update(extras={"script": "run something"})),
                  triangle(mutate=lambda d: d["nodes"][0].update(children=[0])),
                  triangle(mutate=lambda d: d["bufferViews"][0].update(byteOffset=900000)),
                  triangle(mutate=lambda d: d["accessors"][0].update(count=2_000_001)),
                  triangle(mutate=lambda d: d["accessors"][0].update(sparse={})),
                  triangle(mutate=lambda d: d["images"][0].update(mimeType="image/svg+xml")),
                  triangle(rigged=True, mutate=lambda d: d["animations"][0]["channels"][0]["target"].update(
                      path="weights"))]
        calls = []
        for i, data in enumerate(broken, 1):
            name = f"坏数据{i}.glb"
            (self.inbox / name).write_bytes(data)
            calls.append(call(i, dict(self.args, inputs=[name])))
        for row in self.rpc(*calls):
            self.assertTrue(row["result"]["isError"], row)
            self.assertNotIn("blender.exe", row["result"]["content"][0]["text"], row)
        self.assertFalse(self.output.exists())

    def test_registry_archived_and_identity(self):
        self.run_cli(STUDIO, "archive", "--project", "PR")
        archived, = self.rpc(call(1, self.args))
        self.assertIn("已归档", archived["result"]["content"][0]["text"])
        self.run_cli(STUDIO, "restore", "--project", "PR")
        profile = self.root / "Production/Desk/catalog/project.json"
        original = profile.read_bytes()
        profile.write_text(json.dumps(dict(json.loads(original), name="不同身份")), encoding="utf-8")
        mismatch, = self.rpc(call(1, self.args))
        self.assertIn("身份", mismatch["result"]["content"][0]["text"])
        profile.write_bytes(original)
        recovered, = self.rpc(call(1, self.args))
        self.assertIn("blender.exe", recovered["result"]["content"][0]["text"])
        self.assertFalse(self.output.exists())

    def test_hardlink_and_output_conflict(self):
        linked = self.inbox / "硬链接.glb"
        os.link(self.file, linked)
        existing = self.output / self.args["job"]
        existing.mkdir(parents=True)
        kept = existing / "scene.blend"
        kept.write_bytes(b"keep")
        blocked, conflict = self.rpc(call(1, dict(self.args, inputs=[linked.name], job="另存")),
                                     call(2, self.args))
        self.assertIn("硬链接", blocked["result"]["content"][0]["text"])
        self.assertIn("已存在", conflict["result"]["content"][0]["text"])
        self.assertEqual(kept.read_bytes(), b"keep")
        self.assertEqual([existing], list(self.output.iterdir()))

    def test_linked_directories(self):
        destination = self.home / "外面"
        destination.mkdir()
        for link in (self.inbox / "link", self.output):
            if os.name == "nt":
                import _winapi
                _winapi.CreateJunction(str(destination), str(link))
            else:
                link.symlink_to(destination, target_is_directory=True)
        blocked, = self.rpc(call(1, self.args))
        self.assertIn("链接", blocked["result"]["content"][0]["text"])
        if os.name == "nt":
            self.output.rmdir()
        else:
            self.output.unlink()
        blocked, = self.rpc(call(1, dict(self.args, inputs=["link/test.glb"])))
        self.assertIn("链接", blocked["result"]["content"][0]["text"])
        self.assertFalse(any(destination.iterdir()))

    @unittest.skipUnless(BLENDER, "设置 PRODUCER_TEST_BLENDER 后运行真实 Blender 回归")
    def test_render_failure_leaves_no_job(self):
        data = bytearray(triangle())
        # 顶点均在原点，仍是自包含 GLB。后台包围盒核验应中止且同一 job 可重试。
        start = 28 + struct.unpack_from("<I", data, 12)[0]
        data[start:start + 36] = bytes(36)
        (self.inbox / "退化.glb").write_bytes(data)
        args = dict(self.args, views=["front"], size=256)
        failed, = self.rpc(call(1, dict(args, inputs=["退化.glb"])), blender=BLENDER)
        self.assertTrue(failed["result"]["isError"], failed)
        self.assertIn("Blender 后台处理失败", failed["result"]["content"][0]["text"])
        self.assertFalse(self.output.exists())
        self.assertFalse(any(self.home.glob("art-review-*")))
        recovered, = self.rpc(call(1, args), blender=BLENDER)
        self.assertFalse(recovered["result"]["isError"], recovered)

    @unittest.skipUnless(BLENDER, "设置 PRODUCER_TEST_BLENDER 后运行真实 Blender 回归")
    def test_real_cli_static_and_repeat(self):
        args = (BRIDGE, "--blender", BLENDER, "prepare", "--project-root", self.root,
                "--input", self.file.name, "--job", "静态 首测", "--size", "256", "--views", "front")
        data = self.file.read_bytes()
        index = self.index.read_bytes()
        result = json.loads(self.run_cli(*args))
        folder = self.root / result["output"]
        before = {p.name: p.read_bytes() for p in folder.iterdir()}
        self.assertEqual(set(before), {"scene.blend", "front.png", "audit.json"})
        self.assertTrue(before["scene.blend"].startswith(b"BLENDER"))
        self.assertEqual(struct.unpack(">IIBB", before["front.png"][16:26]), (256, 256, 8, 6))
        report = json.loads(before["audit.json"])
        self.assertTrue(report["reopened"])
        self.assertEqual(report["sources"][0]["sha256"], hashlib.sha256(data).hexdigest())
        self.assertEqual(report["counts"]["triangles"], 1)
        self.assertTrue(report["images"][0]["packed"])
        self.assertFalse(report["placement"]["normalize"])
        self.assertEqual(report["originalBounds"], report["bounds"])
        self.assertGreater(report["visiblePixels"]["front"], 100)
        self.run_cli(*args, error="已存在")
        self.assertEqual(before, {p.name: p.read_bytes() for p in folder.iterdir()})
        self.assertEqual(data, self.file.read_bytes())
        self.assertEqual(index, self.index.read_bytes())

    @unittest.skipUnless(BLENDER, "设置 PRODUCER_TEST_BLENDER 后运行真实 Blender 回归")
    def test_real_mcp_rigged_multi_view_and_recovery(self):
        folder = self.inbox / "角色 甲"
        folder.mkdir()
        rig = folder / "骨架.glb"
        rig.write_bytes(triangle(rigged=True))
        self.file.write_bytes(triangle(mutate=lambda d: d["nodes"][0].update(translation=[3, 0, 0])))
        args = dict(self.args, inputs=["角色 甲/骨架.glb", self.file.name], size=256, normalize=True)
        unchanged = [p.read_bytes() for p in (self.file, rig, self.index)]
        probe, bad, good, retry = self.rpc(call(1, {}, "blender_probe"), call(2, dict(args, inputs=["bad.py"])),
                                           call(3, args), call(4, args), blender=BLENDER)
        self.assertRegex(json.loads(probe["result"]["content"][0]["text"])["version"], r"^\d+\.\d+\.\d+$")
        self.assertTrue(bad["result"]["isError"])
        self.assertFalse(good["result"]["isError"], good)
        self.assertTrue(retry["result"]["isError"])
        self.assertIn("已存在", retry["result"]["content"][0]["text"])
        result = json.loads(good["result"]["content"][0]["text"])
        output = self.root / result["output"]
        self.assertEqual(set(result["files"]), {p.name for p in output.iterdir()})
        audit = json.loads((output / "audit.json").read_bytes())
        self.assertTrue(audit["reopened"])
        self.assertEqual(audit["frame"], 1)
        self.assertEqual(audit["counts"]["meshes"], 2)
        self.assertEqual(audit["counts"]["images"], 2)
        self.assertEqual(audit["counts"]["armatures"], 1)
        self.assertEqual(audit["counts"]["bones"], 1)
        self.assertEqual(audit["counts"]["actions"], 1)
        self.assertEqual(audit["sources"][0]["counts"]["keyframes"], 2)
        self.assertTrue(any(mesh["skinned"] for mesh in audit["meshes"]))
        self.assertTrue(all(mesh["uvLayers"] and mesh["customNormals"] for mesh in audit["meshes"]))
        self.assertAlmostEqual(max(audit["bounds"]["size"]), 2, places=4)
        self.assertAlmostEqual(audit["placement"]["scale"], 0.4, places=4)
        self.assertEqual(set(audit["visiblePixels"]), {"front", "three_quarter", "side", "back"})
        self.assertTrue(all(0 < n < 256 * 256 for n in audit["visiblePixels"].values()))
        for name, digest in audit["sha256"].items():
            self.assertEqual(hashlib.sha256((output / name).read_bytes()).hexdigest(), digest)
        self.assertEqual(unchanged, [p.read_bytes() for p in (self.file, rig, self.index)])
        self.assertEqual([output], list(self.output.iterdir()))
        self.assertFalse(any(self.home.glob("art-review-*")))


if __name__ == "__main__":
    unittest.main()
