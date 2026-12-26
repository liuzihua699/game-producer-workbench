"""离线诊断的隔离回归。所有安装、配置、索引、项目和运行时均为临时夹具。"""
import contextlib
import importlib.util
import io
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


SCRIPT = Path(__file__).resolve().parents[1] / "skills/producer-doctor/scripts/check.py"
spec = importlib.util.spec_from_file_location("doctor", SCRIPT)
doctor = importlib.util.module_from_spec(spec)
spec.loader.exec_module(doctor)


def write(file, text="fixture"):
    file.parent.mkdir(parents=True, exist_ok=True)
    file.write_text(text, encoding="utf-8")
    return file


def skills(folder, names):
    for key in names:
        for file in ("SKILL.md", "agents/openai.yaml"):
            write(folder / key / file)


@unittest.skipUnless(sys.platform == "win32", "Windows 本机路径检查")
class DoctorTests(unittest.TestCase):
    def setUp(self):
        box = tempfile.TemporaryDirectory(prefix="离线诊断 本地 ")
        self.addCleanup(box.cleanup)
        self.temp = Path(box.name).resolve()
        self.root = self.temp / "游戏 甲"
        self.root.mkdir()
        self.profile = self.temp / "用户"
        self.local = self.temp / "本机"
        self.home = self.local / doctor.PRODUCT
        self.app = self.home / "App"
        self.index = self.temp / "独立索引.json"
        self.codex = self.temp / "配置"
        self.config = self.codex / "config.toml"
        self.binary = self.temp / "便携版 中文" / "blender.exe"
        self.bridge = self.app / doctor.BRIDGE_FILES[0]
        self.dotnet = self.temp / "运行时"
        self.identity = dict(id="a" * 32, name="禁止回显的游戏", key="AL")
        self.row = dict(self.identity, root=str(self.root), archived=False)
        env = dict(USERPROFILE=str(self.profile), LOCALAPPDATA=str(self.local), CODEX_HOME=str(self.codex),
                   PRODUCER_DESK_REGISTRY=str(self.index), ProgramW6432=str(self.temp / "程序"),
                   ProgramFiles=str(self.temp / "程序"), SystemRoot=os.environ["SystemRoot"],
                   TMP=str(self.temp), TEMP=str(self.temp))
        # Windows 下清空再恢复原生环境会丢失空值变量。只替换 Python 映射，子进程显式使用夹具。
        self.enterContext(patch.object(os, "environ", env))
        self.enterContext(patch.object(Path, "cwd", return_value=self.root))
        self.enterContext(patch.object(doctor, "dotnet_homes", return_value=[self.dotnet]))
        self.enterContext(patch("socket.socket", side_effect=AssertionError("禁止联网")))
        self.enterContext(patch("os.startfile", side_effect=AssertionError("禁止启动程序")))

    def install(self):
        write(self.dotnet / "dotnet.exe")
        write(self.dotnet / "shared/Microsoft.NETCore.App/10.0.1/coreclr.dll")
        for name in ("PresentationFramework.dll", "System.Windows.Forms.dll"):
            write(self.dotnet / "shared/Microsoft.WindowsDesktop.App/10.0.1" / name)
        for name in (doctor.EXE, *doctor.APP_FILES, *doctor.BRIDGE_FILES):
            write(self.app / name)
        write(self.home / doctor.RECEIPT, json.dumps(dict(product=doctor.PRODUCT, schema=1, version="1.3.0",
                                                         files={"App/" + doctor.EXE: "0" * 64})))
        global_skills = self.profile / ".agents/skills"
        skills(global_skills, doctor.GLOBAL_SKILLS)
        write(global_skills / "producer-doctor/scripts/check.py")

    def register(self, *rows):
        write(self.index, json.dumps(dict(schema=1, projects=list(rows))))

    def project(self, art=True):
        self.register(self.row)
        write(self.root / doctor.CATALOG / "project.json", json.dumps(self.identity))
        for name in (*doctor.PROJECT_FILES, *(doctor.ART_FILES if art else ())):
            write(self.root / name)
        (self.root / "Production/Tasks").mkdir()
        skills(self.root / ".agents/skills", doctor.CORE_SKILLS + (doctor.ART_SKILLS if art else ()))
        ids = [{"id": "producer"}]
        for role in doctor.CORE_ROLES + (doctor.ART_ROLES if art else ()):
            name = doctor.ROLE_PREFIX + role
            ids.append({"id": name})
            write(self.root / ".codex/agents" / (name + ".toml"), f'name = "{name}"\n')
        write(self.root / doctor.CATALOG / "roles.json", json.dumps(ids))

    def blender(self, path=None, *, enabled=True):
        args = ["-I", "-B", "-S", "-X", "utf8", str(self.bridge), "--blender", str(path or self.binary), "stdio"]
        return (f"[mcp_servers.render]\ncommand = {json.dumps(str(write(self.temp / 'python.exe')))}\n"
                f"args = {json.dumps(args)}\nenabled = {json.dumps(enabled)}\n")

    def diagnose(self, scope="all", *, ok=True):
        with patch.object(subprocess, "Popen", side_effect=AssertionError("禁止启动子进程")):
            result = doctor.Diagnosis().run(scope)
        self.assertEqual((result["schema"], result["scope"], result["ok"]), (1, scope, ok), result)
        text = json.dumps(result, ensure_ascii=False)
        for private in ("禁止回显", self.temp.name, "private-value", "config.toml", "test-alias"):
            self.assertNotIn(private, text)
        rows = {row["id"]: row for row in result["checks"]}
        self.assertEqual(len(rows), len(result["checks"]))
        for row in rows.values():
            self.assertEqual(set(row), {"id", "label", "state", "required", "detail", "impact", "next"})
            self.assertIn(row["state"], doctor.STATES)
            if row["state"] not in ("ready", "skipped"):
                self.assertTrue(row["impact"] and row["next"])
        return {key: row["state"] for key, row in rows.items()}

    def test_all_repeat_read_only_and_redacted(self):
        self.install()
        self.project()
        write(self.binary)
        write(self.codex / "skills/tripo-studio-mcp/SKILL.md")
        write(self.config, self.blender() + f'[mcp_servers.test-alias]\nurl = "{doctor.TRIPO_URL}"\n'
              'http_headers = { Authorization = "private-value" }\n')
        write(self.codex / "auth.json", "private-value")

        def snapshot():
            return {p: (p.stat().st_mtime_ns, p.read_bytes() if p.is_file() else None) for p in self.temp.rglob("*")}

        before = snapshot()
        with patch.object(doctor, "load", wraps=doctor.load) as opened:
            results = self.diagnose()
        reads = [call.args[0] for call in opened.call_args_list]
        self.assertNotIn(self.codex / "auth.json", reads)
        self.assertNotIn(self.root / "Production/Records/desk.json", reads)
        self.assertEqual(self.diagnose(), results)
        self.assertEqual(snapshot(), before)
        self.assertEqual(results.pop("tripo_online"), "unverified")
        self.assertEqual(set(results.values()), {"ready"})

    def test_component_counts_and_first_use_guidance(self):
        self.install()
        with contextlib.redirect_stdout(io.StringIO()) as stream:
            self.assertEqual(doctor.main([]), 0)
        text = stream.getvalue()
        self.assertIn("全局技能 4 个技能、1 个检查脚本", text)
        self.assertIn("Blender MCP 配置", text)
        self.assertIn("Tripo MCP 配置", text)
        self.assertIn("$producer-projects", text)
        self.assertIn("$producer-ask", text)
        self.assertIn("已登记主目录", text)
        self.assertFalse(self.index.exists())

        def checks():
            return {row["id"]: row for row in doctor.Diagnosis().run("workbench")["checks"]}

        self.register()
        with patch.object(doctor, "GLOBAL_SKILLS", ("producer-projects", "producer-doctor", "producer-ask")):
            report = checks()
            self.assertEqual(report["global_skills"]["detail"], "3 个技能、1 个检查脚本")
            self.assertIn("$producer-projects", report["project"]["next"])
        self.register(dict(self.row, archived=True))
        (self.profile / ".agents/skills/producer-projects/SKILL.md").unlink()
        (self.profile / ".agents/skills/producer-doctor/scripts/check.py").unlink()
        report = checks()
        self.assertNotIn("$producer-projects", report["project"]["next"])
        self.assertEqual(report["global_skills"]["detail"], "producer-projects、check.py")

    def test_global_ask_required_old_project_help_optional(self):
        self.install()
        self.project()
        self.assertEqual(set(doctor.GLOBAL_SKILLS),
                         {"game-producer", "producer-projects", "producer-doctor", "producer-ask"})
        self.assertEqual(len(doctor.CORE_SKILLS), 6)
        self.assertEqual(len(doctor.ART_SKILLS), 6)
        self.assertIn("art-direction", doctor.ART_SKILLS)
        self.assertEqual(self.diagnose("art")["art_skills"], "ready")
        (self.root / ".agents/skills/art-direction/SKILL.md").unlink()
        self.assertEqual(self.diagnose("art")["art_skills"], "missing")
        self.assertNotIn("producer-help", doctor.CORE_SKILLS)
        self.assertNotIn("producer-ask", doctor.CORE_SKILLS)
        self.assertEqual(self.diagnose("workbench")["project_skills"], "ready")
        skills(self.root / ".agents/skills", ("producer-help",))
        self.assertEqual(self.diagnose("workbench")["project_skills"], "ready")
        for name in ("SKILL.md", "agents/openai.yaml"):
            path = self.profile / ".agents/skills/producer-ask" / name
            path.unlink()
            result = self.diagnose("workbench", ok=False)
            self.assertEqual(result["global_skills"], "missing")
            self.assertEqual(result["project_skills"], "ready")
            write(path)

    def test_basic_dependency_and_optional_missing(self):
        self.install()
        results = self.diagnose()
        self.assertEqual(results["blender_exe"], "missing")
        self.assertEqual(results["tripo_mcp"], "unconfigured")
        self.assertEqual(results["project"], "unconfigured")
        self.assertEqual(results["art_roles"], "skipped")
        write(self.dotnet / "shared/Microsoft.NETCore.App/10.0.1/coreclr.dll", "")
        write(self.home / doctor.RECEIPT, "private-value")
        (self.app / doctor.EXE).unlink()
        (self.profile / ".agents/skills/game-producer/SKILL.md").unlink()
        with patch.object(doctor, "mcp_servers", side_effect=AssertionError("不应读取 MCP 配置")):
            failed = self.diagnose("workbench", ok=False)
        for key in ("dotnet", "receipt", "app", "global_skills"):
            self.assertNotEqual(failed[key], "ready")
        self.assertNotIn("blender_exe", failed)
        self.assertNotIn("art_skills", failed)

    def test_current_root_only_skip_unregistered_archived_ambiguous_or_mismatched(self):
        other = dict(id="b" * 32, name="禁止回显乙", key="BL", root=str(self.temp / "乙"), archived=False)
        profile = write(self.root / doctor.CATALOG / "project.json", json.dumps(dict(self.identity, id="c" * 32)))
        for rows, state in (([other], "unconfigured"), ([dict(self.row, archived=True)], "disabled"),
                            ([self.row, self.row], "unverified"), ([other, self.row], "unverified")):
            with self.subTest(state=state):
                self.register(*rows)
                with patch.object(doctor, "inspect", wraps=doctor.inspect) as checked:
                    result = self.diagnose("art")
                self.assertEqual(result["project"], state)
                self.assertEqual(result["art_skills"], "skipped")
                files = [c.args[0] for c in checked.call_args_list]
                self.assertFalse(any(f.is_relative_to(other["root"]) for f in files))
                self.assertEqual([f for f in files if f.is_relative_to(self.root)], [profile] if len(rows) == 2
                                 and rows[0] == other else [])

    def test_old_project_and_partial_upgrade(self):
        self.project(art=False)
        original = self.diagnose("art")
        for key in ("art_files", "art_roles", "art_skills"):
            self.assertEqual(original[key], "unconfigured")
        self.assertEqual(original["project_roles"], "ready")
        write(self.root / doctor.ART_FILES[0])
        write(self.root / ".codex/agents/game_audio.toml", 'name="private-value"')
        (self.root / ".agents/skills/producer-workbench/SKILL.md").unlink()
        partial = self.diagnose("art")
        self.assertEqual(partial["art_files"], "missing")
        self.assertEqual(partial["art_skills"], "missing")
        self.assertEqual(partial["project_roles"], "unverified")
        self.assertEqual(partial["project_skills"], "missing")

    def test_reject_overlapping_roots_credential_redirect_and_damaged_index_then_recover(self):
        self.project()
        self.register(self.row, dict(id="b" * 32, name="乙", key="BL", archived=False,
                                     root=str(self.root / "Production/Desk")))
        with patch.object(doctor, "inspect", wraps=doctor.inspect) as checked:
            self.assertEqual(self.diagnose("art")["project"], "unverified")
            self.assertFalse(any(call.args[0].is_relative_to(self.root) for call in checked.call_args_list))
        for broken in ("", "private-value", '{"schema":1,"schema":1,"projects":[]}', " " * (4 * 1024 * 1024 + 1)):
            write(self.index, broken)
            self.assertEqual(self.diagnose("art")["project"], "unverified")
        redirected = write(self.codex / "auth.json", "private-value")
        with patch.object(os, "environ", dict(os.environ, PRODUCER_DESK_REGISTRY=str(redirected))):
            with patch.object(doctor, "load", wraps=doctor.load) as opened:
                self.assertEqual(self.diagnose("art")["project"], "unverified")
                self.assertNotIn(redirected, [call.args[0] for call in opened.call_args_list])
        self.register(self.row)
        self.assertEqual(self.diagnose("art")["project"], "ready")
        with patch.object(doctor, "dotnet_homes", return_value=[]), patch.object(doctor, "native_x64", return_value=False):
            with patch.object(sys, "version_info", (3, 11, 0)):
                failed = self.diagnose("workbench", ok=False)
                self.assertTrue(all(failed[key] == "missing" for key in ("windows", "python", "dotnet")))

    def test_tripo_alias_disabled_broken_and_unverified_login(self):
        plugin = self.codex / "plugins/cache/tripo-studio/tripo-studio-mcp/2.0.0/skills/tripo-studio-mcp/SKILL.md"
        write(plugin)
        url = f'url = "{doctor.TRIPO_URL}"\n'
        header = "[mcp_servers.test-alias]\n"
        for config, state in ((header + url, "ready"), (header + url + "enabled = false", "disabled"),
                              (header + url + 'enabled = "private-value"', "unverified"),
                              ('[mcp_servers.tripo]\nurl="https://private-value.invalid"', "unverified"),
                              (header + "url = private-value", "unverified"),
                              ("[mcp_servers]\ntest-alias = 4", "unverified"),
                              ("[mcp_servers.abc]\nurl='https://other.invalid'", "unconfigured")):
            with self.subTest(state=state):
                write(self.config, config)
                result = self.diagnose("tripo")
                self.assertEqual(result, dict(tripo_skill="unverified", tripo_mcp=state, tripo_online="unverified"))
        for enabled, state in (("false", "disabled"), ("true", "ready")):
            write(self.config, f'[plugins."tripo-studio-mcp@tripo-studio"]\nenabled={enabled}\n')
            self.assertEqual(self.diagnose("tripo")["tripo_skill"], state)

    def test_blender_portable_missing_disabled_and_standard_install(self):
        self.install()
        write(self.config, self.blender())
        self.assertEqual(self.diagnose("blender"), dict(blender_bridge="ready", blender_exe="missing",
                                                     blender_mcp="missing"))
        write(self.binary)
        self.assertEqual(set(self.diagnose("blender").values()), {"ready"})
        write(self.config, self.blender(enabled=False))
        self.assertEqual(self.diagnose("blender")["blender_mcp"], "disabled")
        write(self.config, self.blender())
        write(self.app / doctor.BRIDGE_FILES[1], "")
        result = self.diagnose("blender")
        self.assertEqual(result["blender_bridge"], "unverified")
        self.assertEqual(result["blender_mcp"], "unverified")
        self.config.unlink()
        write(self.temp / "程序/Blender Foundation/Blender 5.2/blender.exe")
        result = self.diagnose("blender")
        self.assertEqual(result["blender_exe"], "ready")
        self.assertEqual(result["blender_mcp"], "unconfigured")

    def test_mcp_malformed_or_unrelated_commands(self):
        self.install()
        write(self.binary)
        valid = self.blender()
        write(self.temp / "other.exe")
        for invalid in (valid.replace("python.exe", "other.exe"),
                        valid.replace('"-I"', '"-c", "private-value", "-I"'),
                        valid.replace("stdio", "probe"), valid.replace("BlenderBridge.py", "other.py"),
                        self.blender("blender.exe"), "[mcp_servers.blender]\nargs = []"):
            write(self.config, invalid)
            self.assertEqual(self.diagnose("blender")["blender_mcp"], "unverified")
        for url, allowed in ((doctor.TRIPO_URL + "/", True), (doctor.TRIPO_URL + "?token=private-value", False),
                             ("https://private-value@msapi.tripo3d.ai/mcp", False),
                             ("https://msapi.tripo3d.ai.invalid/mcp", False)):
            write(self.config, f'[mcp_servers.tripo]\nurl = "{url}"')
            self.assertEqual(self.diagnose("tripo")["tripo_mcp"] == "ready", allowed)

    def test_links_unc_and_mapped_drive_never_traversed(self):
        import _winapi
        self.register(self.row)
        other = self.temp / "乙"
        write(other / "Desk/catalog/project.json", json.dumps(self.identity))
        _winapi.CreateJunction(str(other), str(self.root / "Production"))
        self.assertEqual(self.diagnose("art")["project"], "unverified")
        target = write(self.temp / "原件", f'[mcp_servers.tripo]\nurl = "{doctor.TRIPO_URL}"')
        self.config.parent.mkdir()
        os.link(target, self.config)
        self.assertEqual(self.diagnose("tripo")["tripo_mcp"], "unverified")
        with patch.object(Path, "lstat", side_effect=AssertionError("不应探测磁盘")):
            for path in (r"\\offline.invalid\share\thing", r"\\?\C:\data\item", r"C:\..\data", r"C:\NUL"):
                self.assertEqual(doctor.status(Path(path)), "unverified")
            with patch.object(doctor.ctypes.windll.kernel32, "GetDriveTypeW", return_value=4):
                self.assertEqual(doctor.status(self.binary), "unverified")

    def test_cli_json_and_human_text(self):
        # 启动被测脚本本身，单工具范围不访问系统运行时登记或游戏。
        write(self.root / "tomllib.py", "raise RuntimeError('private-value')")
        write(self.config, '[mcp_servers.test-alias]\nurl = "private-value')
        command = [sys.executable, "-I", "-B", "-S", "-X", "utf8", SCRIPT, "--scope", "tripo"]
        for flags in ([], ["--json"]):
            result = subprocess.run(command + flags, cwd=self.root, env=os.environ, text=True, encoding="utf-8",
                                    capture_output=True, timeout=10)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertFalse(result.stderr)
            self.assertNotIn("private-value", result.stdout)
            self.assertNotIn(str(self.temp), result.stdout)
            if flags:
                self.assertEqual(len(result.stdout.splitlines()), 1)
                self.assertEqual(json.loads(result.stdout)["scope"], "tripo")
            else:
                self.assertIn("待核实", result.stdout)
                self.assertNotIn("已登录", result.stdout)
                self.assertNotIn("未登录", result.stdout)
        with contextlib.redirect_stdout(io.StringIO()) as stream:
            self.assertEqual(doctor.main(["--json"]), 1)
            self.assertFalse(json.loads(stream.getvalue())["ok"])


if __name__ == "__main__":
    unittest.main()
