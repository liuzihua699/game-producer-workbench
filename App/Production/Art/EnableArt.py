"""在已登记的游戏主目录启用美术工序。默认只读，一次只处理当前项目。"""

import sys

sys.dont_write_bytecode = True

import argparse
import hashlib
import os
import re
import stat
import uuid
from pathlib import Path

APP = Path(__file__).absolute().parents[2]
DESK = APP / "Production/Desk"
# 发行版本独立于项目模板版本。单独更换桌面端不应使已有技能备份失效。
RELEASE_VERSION = "2.0.0"
VERSION = "1.4.0"


def check_import(path):
    info = path.lstat()
    if (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
            or not (stat.S_ISDIR(info.st_mode) or stat.S_ISREG(info.st_mode) and info.st_nlink == 1)):
        sys.exit("工作台加载路径含链接或非常规文件，请先核验安装。")


try:
    # 模板检查在加载服务之后执行，服务本身的链接必须在导入之前拒绝。
    for location in (*reversed(Path(__file__).absolute().parents), Path(__file__).absolute(),
                     DESK, DESK / "service"):
        check_import(location)
    for module in (DESK / "service").glob("*.py"):
        check_import(module)
    sys.path.insert(0, str(DESK))
    from service.common import decode, encode, local, read_json, require, writer
    from service.installation import ROLES, SCRIPTS, TEMPLATE, _starter
    from service.projects import checked_path, current, writing
    from service.state import Desk
except (OSError, ImportError, SyntaxError):
    sys.exit(f"缺少 {RELEASE_VERSION} 组件，请先核对工作台安装。")

LEGACY_VERSIONS = ("1.1.0", "1.2.0", "1.2.1")
BACKUP_VERSIONS = (*LEGACY_VERSIONS, "1.3.0", "1.3.1", VERSION)
BACKUPS = "Work/Desk/art-upgrades"
CATALOG = "Production/Desk/catalog/roles.json"
# 1.0.0 (b9454e3) 的 init 直接复制文件，没有项目运行时版本号。
# 仅脚本和岗位目录中的旧版原件可被替换。其余指纹只用于报告项目定制项。
ORIGINAL = {
    ".agents/skills/producer-develop/agents/openai.yaml": "302b5d13a8a393701e92b0ef651da5ffb0604f7f773bc7fbdee14c382025644b",
    ".agents/skills/producer-develop/SKILL.md": "7c317ef10477ce5f5d38d741c67d032f6c0e2e9b03e8f85955aa7bfb53babb24",
    ".agents/skills/producer-discuss/agents/openai.yaml": "9809ce66e59ca6ca6a7ea1c2d2ae3183817b5ec373497b36dbbd89d43b1184d5",
    ".agents/skills/producer-discuss/SKILL.md": "dbffe9625bc2a600046b8f118d31cd0965fb8c4a52a75015c1d81574a0613081",
    ".agents/skills/producer-handoff/agents/openai.yaml": "7734e3108aa3e1c18a5cec1ed698ee0498662a742993c06425ede15e591ebcb3",
    ".agents/skills/producer-handoff/SKILL.md": "9ac62d15c66ebc8b4939c6cb559f5b3726116c8432a303e19374cf97cd0db9d7",
    ".agents/skills/producer-help/agents/openai.yaml": "d4cc6a249a46b39789e48ffb48c8e9c97912e742d193f45d2f27561837bf2b2f",
    ".agents/skills/producer-help/SKILL.md": "c5fc70655023b430adc6ec78280ad63c8a5e5e417a384f5fdd071deafcf0c3a8",
    ".agents/skills/producer-proposal/agents/openai.yaml": "3cf39c7171ff1703597bbdbd8e96e2107f1bef937b7e0aa57042d35d8787bba5",
    ".agents/skills/producer-proposal/SKILL.md": "8edb0efda2f180624192bede308b635c5629a62b99f71708267938c0bf493bd1",
    ".agents/skills/producer-prototype/agents/openai.yaml": "309b472e879d2f657f05ae90119a637839b761303a21d1ae6f4b5a4fd6358f74",
    ".agents/skills/producer-prototype/SKILL.md": "cb4b72a89314d4d696d75992b48c1a4248d6ba2e69ef2cd3a5dd76191956fe4c",
    ".agents/skills/producer-workbench/agents/openai.yaml": "9b16f8f3cddc2c31f71421d76ca119e76411f0f4c05cdda634fdc3bca48444cd",
    ".agents/skills/producer-workbench/SKILL.md": "cd1e92c3a33b04d4c9e1a4bc30a39b9cf2f83465912caeee28c9534cc16d546c",
    ".codex/agents/game_art.toml": "c501b7f1f4b1460f653334ff530002099db689ca671eb4e0d540ee68c0910b19",
    ".codex/agents/game_audio.toml": "9be2d33911002338cf7b7d36bc0f5ab70120d9f110048d32210d6fcf4b7c0fe2",
    ".codex/agents/game_design.toml": "9522b85deb58b881f7fb074bfe9926aba4881bd8bd66ddb0d08e5057e7b0961e",
    ".codex/agents/game_engine.toml": "263f75795687d6142a3b5a33bbb4c2d5250c09c8d81d8871c3b0570ba3034bf9",
    ".codex/agents/game_fx.toml": "5da8c1507186ae1d3e242d19fd504e2a3abf2ee19f9ee962229be9733c7c57d2",
    ".codex/agents/game_pipeline.toml": "78abeb7e4f01ee0e68c1452d5bd3cd6655f6023097995dfb97324868f2d373a1",
    ".codex/agents/game_qa.toml": "e172b61b9d4d73da508209d0f56819f45deea56a9b67c8f3753f8995767612ad",
    ".codex/agents/game_release.toml": "02591c8da39fa28d068b5d30283f58115067e3ac764ca34c3896b041eeb86d1b",
    ".codex/agents/game_story.toml": "9d1a96e9a3ee613e71439a08cd0f204fe46af9037ff91e6b6f787d4e1673308b",
    ".codex/agents/game_visual.toml": "56e2274dfc5a6a1f4dbbedd54277feecec3fde956a9f8a8f800720ccc7d970af",
    "AGENTS.md": "96587005c12fd40b23bbe0749b36c7d7142d53d01a838d0442970dd2ba4c33d4",
    "Production/Desk/catalog/roles.json": "b3f1c6d2e1f9b17653de8a0c56a45fd0235f04d7fa5e86bbbb6c03954dae48ba",
    "Production/Desk/server.py": "263fabb33df3297e826a3dbd9ce7cad8ee89394353c6c472c0c1423e0768db48",
    "Production/Desk/service/__init__.py": "c98f741208434c7fd32cec9136c311b2e14b6f098a69bd0e9afafe70a73ffd0f",
    "Production/Desk/service/common.py": "523e8f862fc7e0645e714d1c37365e0e608483defcc2791454dcac0f7cfc04eb",
    "Production/Desk/service/evidence.py": "e91551e3feedad082cee2d753c885a0a9cbeb93c1ddf097938a200ba3acf0a48",
    "Production/Desk/service/installation.py": "e7a7b6819058ebe258be3bd3a9da564af03dd4772596cde66cf70defe60838d4",
    "Production/Desk/service/portfolio.py": "f23ed466da5fc947146416a55dcad3180b24d4acbe61bdc7ef6325b577e21818",
    "Production/Desk/service/projects.py": "2204f78fc75e195913af410d05e89d5a1e1a113b197eda42936e22e2173e2f4a",
    "Production/Desk/service/registry.py": "a9093caaf9ebdc0d5fc2ac9c6b9d1a3a441cadb1afe99bd65fea03d6f9c180ad",
    "Production/Desk/service/sources.py": "4e5991e56b645afc00cb925ede53727189c498ce94a8c63fb2cb7edd8a87bc23",
    "Production/Desk/service/state.py": "0a4a2a57d20f30daf366d3852537da2f83775d7a5c59e6eed502e1d5e4195d4d",
    "Production/Desk/studio.py": "b1325fb87b898a589b69f58a693b89c7261c0c2f47487b1e33414662e50961c4",
    "Production/Start.md": "9cfbb79c54cec7f921b7d4dd0d90aafefd79914027db1018556f7266f5f3ebb5",
    "Production/Tools/board.py": "908e6b3f88f2723c70c27297d370de3a1bc8a36d033f2aa345d72e8df5954c0a",
}
REPLACE = {*SCRIPTS, CATALOG} & ORIGINAL.keys()
ADDITIONS = {*SCRIPTS, *TEMPLATE} - ORIGINAL.keys()
# 1.1.0、1.2.0 和 1.2.1 写入同一套美术工序。其余受管脚本沿用 ORIGINAL。
LEGACY_ART = {
    ".agents/skills/art-blender/SKILL.md": "afcf45ed0ee49a574e781de98a16c2497dec9e07fc925ac9aa28a070b5b9eb7f",
    ".agents/skills/art-blender/agents/openai.yaml": "e4d0ff1cf344b148101d48d853f8b7a6628332794b69600dbc2ff0ce63a8f18f",
    ".agents/skills/art-concept/SKILL.md": "cf8a82b43237cfb8aa205669eabf93e5403dfd7996eb6f93b8a69f589ec4882b",
    ".agents/skills/art-concept/agents/openai.yaml": "89b03ded23c4286b199dcc5855e8ee3c4e2828c016d98901d4c5b696aca07504",
    ".agents/skills/art-pipeline/SKILL.md": "2bb161e7929f828e5d8542d58f14836cad978de1c8e377525690d46f9d804d55",
    ".agents/skills/art-pipeline/agents/openai.yaml": "e57cc844531eaf8f80d3ead8774d6a18004ff6136cda3cde4aac53004c0365f4",
    ".agents/skills/art-review/SKILL.md": "cca54cac36189db45027d5ec86d0376c5359207a3902af7090c71d33187bf099",
    ".agents/skills/art-review/agents/openai.yaml": "3fb9d1c1d6f8eca36723633929c20578b9efef8ad337c85bbd27aeb21bbfeebe",
    ".agents/skills/art-tripo/SKILL.md": "ae258306c6345b61fd7eea8425bcd8ab59250b4e9fd0c64d8cd2e8276f5af2cf",
    ".agents/skills/art-tripo/agents/openai.yaml": "b023bfa2b775092b120ab6ef28ce83fad8cc9081cd385827bb42a16824ae84a0",
    ".codex/agents/game_model.toml": "e8dd1915792e1ca417826f003e715ac6a52cc72208674a4ce66abb704b10668a",
    ".codex/agents/game_techart.toml": "5f056f73c92ba4904e86a21df6070bdd3c6fea3b2021052605fd7f72fb14cc46",
    "Production/Desk/art.py": "e0a8db13de83befbdfc7b7ae2fad89b14c13b2f2ea5b18fdc2a0a2c8eee14aa5",
    "Production/Desk/catalog/roles.json": "767da0294b041db7379903a34a6a024937038b2a93bc8cbf46565a562967e2fb",
    "Production/Desk/service/artflow.py": "bed32344992a4c40fbf9e8902947daaa2bc795580886e3567530732b3f5c6fb1",
    "Production/Desk/service/evidence.py": "b88483b294dbef5b1845043e83b6a53d78cd484d1ac022098384436e8fa0a286",
    "Production/Desk/service/installation.py": "2c751b321a3bdab00c0b13d6d3712c2869b9e90dfa678b09cd1ec362d23193a8",
    "Production/Desk/service/state.py": "fe107c4e4e61919c4ee8976b911af4c93b1fc77783e5f8ced4adcb9c5068e712",
}
ART_SKILL_FILES = {name for name in ADDITIONS if name.startswith(".agents/skills/art-")}
# 1.3.0 更换了美术菜单和安装脚本。旧备份含单文件修复，须逐文件核验当时写入的内容。
ART_130 = LEGACY_ART | {
    "Production/Desk/service/installation.py": "857b579dbc20d45ba9eb0bc1bae1e98ded58f215b460c9942c590674a0d67c5a",
    ".agents/skills/art-blender/SKILL.md": "ad38ee908305ce8d61780d9fb1803a8764e9be01523578d9d6e063e3863e30cf",
    ".agents/skills/art-blender/agents/openai.yaml": "2a74146ec08978df32521aa3029a05229900a4ed9a418cdb774429693bcf9e4f",
    ".agents/skills/art-concept/SKILL.md": "9d4f361a42a559b2d54680328d60c61e90118889f322d0b56c196aeb5dfba6ec",
    ".agents/skills/art-concept/agents/openai.yaml": "8f7964964b0d1992bd58098420548d26b34744cfc843d5e2db7b3fc1b74e5475",
    ".agents/skills/art-pipeline/SKILL.md": "cba855f986faa6cd9ab89fabb4532de6588bfb8db1fe351b61cb10c38dd8825a",
    ".agents/skills/art-pipeline/agents/openai.yaml": "a628ecaab02506cb45301bdecded07d9235d47e91af0d79b44c811f1ef9e949c",
    ".agents/skills/art-review/SKILL.md": "f25bbbdebd8cd23ae97f26054dfa0947200da8e9c1db585a75a5f10e43920680",
    ".agents/skills/art-review/agents/openai.yaml": "3d63de6e083db154c418d938ddc894d859da7d1b4b6db6d3a49e57d6d981708c",
    ".agents/skills/art-tripo/SKILL.md": "7c07124687faf5d4c2b6b2de2565275b1dab6b9714346622ccbec1037a45f0ff",
    ".agents/skills/art-tripo/agents/openai.yaml": "1ad8d8f189529a6aafc97a74cd269ac8f6e879b173efbf7e8f37d8c5184ff8fa",
}
# 制作人技能只用于辨别保留的原装文件，不在美术工具的写入范围内。
PRODUCER_130 = {
    ".agents/skills/producer-develop/SKILL.md": "1806674dd36f0aa11607d4735bd7ad792442020b30f151874444bd273ef0841c",
    ".agents/skills/producer-develop/agents/openai.yaml": "3c1e7b5f055ad193eae66fe40d8a45492363001d9e9b80089b05d8bedd9816f2",
    ".agents/skills/producer-discuss/SKILL.md": "e1e0f7b5ac422c65bbd9d31676d9b581a1bbdc43be24cd26d2235227fec1e929",
    ".agents/skills/producer-discuss/agents/openai.yaml": "8aec22e474975b6e1147e200f4270fee2bf937f0bdd79ed1774aaa9333b3effd",
    ".agents/skills/producer-handoff/SKILL.md": "a63abedffa06c9e4e4f8f24a1382f5c33d4283faefb4e9d1ad3d698befbb7ad8",
    ".agents/skills/producer-handoff/agents/openai.yaml": "88506d8267d88838b9428388ea23763d95aa58b10d29f7dbe854d52633eb0fdc",
    ".agents/skills/producer-proposal/SKILL.md": "35564e34e332a1fa0b6b1c8c4b49f375e08edb436a2449b949b388c6d1d939d3",
    ".agents/skills/producer-proposal/agents/openai.yaml": "52cc97fe98c07d1288ac866c2fdfd54d4f34a602df3277defb085c3669371593",
    ".agents/skills/producer-prototype/SKILL.md": "51ebccf79f0db862123e6d11b671e2c6b8989b0f6ab2323fd1e1269a60e8f03b",
    ".agents/skills/producer-prototype/agents/openai.yaml": "d3d63e3406109dce204f7ba50020dd313778d237cb86cdd083ca27c23bc0a0c6",
    ".agents/skills/producer-workbench/SKILL.md": "3a729732a2c94fe47c449a81e1be413151e8e4f4a1178e7ac8c2deea36ef7f71",
    ".agents/skills/producer-workbench/agents/openai.yaml": "97cb4026082eb606ee103c80e5c57b20ee4eb75aa13bebe8228ed5e6be91c698",
}
# 1.3.1 仅更换菜单和说明，项目运行时仍与 1.3.0 相同。
ART_131 = ART_130 | {
    ".agents/skills/art-blender/SKILL.md": "6aad32d9b4bd7042c752d784b5a1750780977ac939455aaee25b80769c28340c",
    ".agents/skills/art-blender/agents/openai.yaml": "1ae51aba7d3d7c74c4e91fd51006dad32ca44b963a6c31e1f0e246a30dc6af7a",
    ".agents/skills/art-concept/SKILL.md": "b97dff97655481a6f4b93290109311eaf27e445368198ea169162326ab5e87e9",
    ".agents/skills/art-concept/agents/openai.yaml": "81b4ec76ca0019776ef6ade7ab63a3115d25e56872c79ee674698d3d7d1f3c45",
    ".agents/skills/art-pipeline/SKILL.md": "73fef98ff241c1d088c193959b780d52dce003e16ec595c367b09804de10ce41",
    ".agents/skills/art-pipeline/agents/openai.yaml": "dc4352ef93648ec7162f2e5dfa380ff0a61332ced76fffae8fbeead40f8f8d02",
    ".agents/skills/art-review/SKILL.md": "c83e47c6fe12a8c1e945ce66f2019b415f695c81b1eda83968890fa239f7ca5c",
    ".agents/skills/art-review/agents/openai.yaml": "21bdfbf2307fa1ee9c713a7a6e2f443bdbab8e27d2b723aa5dcad3c59bb5fd97",
    ".agents/skills/art-tripo/SKILL.md": "e52e1b44eb3ae697ac063439b5e9fd6cd92986e8d4f7624ebdca9d0dc7d24962",
    ".agents/skills/art-tripo/agents/openai.yaml": "2d58ea32777cdfaba858aa0517201858377951057362d3d5e2e20749abe5c115",
}
PRODUCER_131 = {
    ".agents/skills/producer-develop/SKILL.md": "ddc9f82219479775a14bea196cb98dd435acfd0b1fc11b7564f50812ac0baba0",
    ".agents/skills/producer-develop/agents/openai.yaml": "11ee2e9ece01e5a25cc929cd06229e7e31bc664961ad8e1edbbd0bc623522a08",
    ".agents/skills/producer-discuss/SKILL.md": "45dab1e09c9896af44ce7254fdfcd325fcc43f4229335201d57734953cb590c7",
    ".agents/skills/producer-discuss/agents/openai.yaml": "f5643a48490a1cc039b1511a5264677c563cf427f8080afde7ad699c01900b83",
    ".agents/skills/producer-handoff/SKILL.md": "238c214a694f5a6761a77902734b4e06472a745ed3a357e7fc4f1041c85bd470",
    ".agents/skills/producer-handoff/agents/openai.yaml": "ccc7ac7143c475a7c6a2e4cd248854f8c4d6d110aa148d0289d44aeccd2f1245",
    ".agents/skills/producer-proposal/SKILL.md": "eb959fafe11478bc47e562599d88162b78a7616731bdcf5da66378d450c68806",
    ".agents/skills/producer-proposal/agents/openai.yaml": "7cb66cecc4a10c8eee5f711e01d6ed1caa3d9d4bbb2219295f62e81029d74f36",
    ".agents/skills/producer-prototype/SKILL.md": "36db6a17e6145e861a41a0d8d51c9a4fc5b945205c0d819b9818162080db5c34",
    ".agents/skills/producer-prototype/agents/openai.yaml": "6cae25d8d45a7fcfeecb024799dfacdff9d8d0b26037e5897d789bb9799a3e50",
    ".agents/skills/producer-workbench/SKILL.md": "04a869584e2a37d76dc7bf4170a67927626c0336c98b5e00ebf0613a594f0f5a",
    ".agents/skills/producer-workbench/agents/openai.yaml": "eddc2bbf14aa166b941b6ab39655d7864a5020ccb9b9008616bf9737fdd2b242",
}
HISTORY = {**dict.fromkeys(LEGACY_VERSIONS, LEGACY_ART), "1.3.0": ART_130, "1.3.1": ART_131}
INSTALLATION = "Production/Desk/service/installation.py"
# 只区分原装模板与项目定制项，旧帮助可保留或移出，不参与任何写入。
LEGACY_KEPT = {
    ".agents/skills/producer-help/SKILL.md": {
        "1806da0cb74dd6a51c0d4aa6b81fbf2bc797de84eb6698fd769f289a36957cdd",
        "47ffa761a530ac04e5dfe3876598be27aef1b78b82363274d6578192d59a100f",
    },
    ".agents/skills/producer-help/agents/openai.yaml": {
        "1253427be4364281424decde6676e14995059845e8f20bebccad177e4dbfdea4",
        "6731779a8da93b6430a79368effa329496b05b641c26f2f64a38e205fa7472f7",
    },
    ".agents/skills/producer-workbench/SKILL.md": {
        "776df068ec25cbb7dd45dbde62dd5f4c1657a5dd75013c3036110c1b3134ceac",
    },
    "AGENTS.md": {
        "55982cc4459356dac8af455ab89f51459260fe1f5f4c10b1ee8c62a8a8a25613",
    },
    "Production/Start.md": {
        "46e1c3687b2fad7126d29fa0ece0daee731d4d81cf0e44d165d6abae37de9b8f",
        "eebf7e15009116262079b76952834e57ec292a9b26d5ad1382302efd1fe00729",
    },
}


def digest(data):
    return None if data is None else hashlib.sha256(data).hexdigest()


def read(root, name):
    path = local(root, name)
    if not path.exists():
        return None
    require(path.is_file(), f"文件位置被目录占用，{name}")
    return path.read_bytes()


def source():
    """从已安装的 App 或有明确 VERSION 的发行源码读取，绝不导入项目中的实现。"""
    checked_path(APP)
    files = _starter(APP)
    receipt = local(APP.parent, ".workbench-install.json")
    if receipt.exists():
        info = read_json(receipt)
        require(isinstance(info, dict) and info.get("product") == "GameProducerWorkbench"
                and info.get("schema") == 1 and info.get("version") == RELEASE_VERSION
                and isinstance(info.get("files"), dict), f"工作台安装记录或版本不符，请先核验 {RELEASE_VERSION}")
        require(info["files"].get("App/Production/Art/EnableArt.py") == digest(Path(__file__).read_bytes()),
                "升级工具与安装记录不符")
        for name, data in files.items():
            prefix = "App/Production/Desk/starter/" if name in TEMPLATE else "App/"
            require(info["files"].get(prefix + name) == digest(data), f"安装文件校验失败，{name}")
    else:
        require((read(APP.parent, "VERSION") or b"").strip() == RELEASE_VERSION.encode(),
                f"需要 {RELEASE_VERSION} 的完整安装或发行源码")
    return files


def validate(root, project, *, upgraded):
    state = Desk(root, project).state()
    required = {"game_" + role for role in ROLES}
    if not upgraded:
        required -= {"game_model", "game_techart"}
    configured = {r["id"] for r in state["roles"] if r["configured"]}
    missing = sorted(required - configured)
    require(not missing, "缺少或无法读取岗位配置，" + "、".join(missing))
    return state


def art_hashes(files, version):
    if version != VERSION:
        pins = ORIGINAL | HISTORY[version]
        return {name: pins.get(name) for name in REPLACE | ADDITIONS}
    return {name: digest(files[name]) for name in REPLACE | ADDITIONS}


def plan(root, project, files, *, restore_version=None):
    """逐文件检查整个运行时，拒绝未知版本、混装和新增目标冲突。"""
    before = {name: read(root, name) for name in files.keys() | ORIGINAL.keys()}
    hashes = {name: digest(data) for name, data in before.items()}
    # 安装脚本区分运行时。旧版备份回滚到 1.0.0 时仍核验原来部署的版本。
    script = hashes[INSTALLATION]
    runtime = restore_version or VERSION
    if script == LEGACY_ART[INSTALLATION]:
        runtime = LEGACY_VERSIONS[-1]
    elif script == ART_130[INSTALLATION]:
        runtime = "1.3.0" if restore_version == "1.3.0" else "1.3.1"
    target = art_hashes(files, runtime)
    # 运行时与菜单可分别更新。只接受整套原版菜单，不隐式增添新版入口。
    if script != ORIGINAL[INSTALLATION]:
        for version in (VERSION, "1.3.1", "1.3.0", LEGACY_VERSIONS[-1]):
            menu = art_hashes(files, version)
            if all(hashes[n] == menu[n] for n in ART_SKILL_FILES):
                target.update({n: menu[n] for n in ART_SKILL_FILES})
                break
    old = {name for name in REPLACE if hashes[name] == ORIGINAL[name]}
    new = {name for name in REPLACE if hashes[name] == target[name]}
    conflicts = (REPLACE - old - new) | {name for name in ADDITIONS
                                       if before[name] is not None and hashes[name] != target[name]}
    hint = "，请先还原技能至备份对应的版本" if restore_version and conflicts & ART_SKILL_FILES else ""
    require(not conflicts, "项目文件有冲突，未覆盖，" + "、".join(sorted(conflicts)) + hint)
    require(REPLACE in (old, new), f"运行时版本混用，需完整的 1.0.0 或 {' / '.join(BACKUP_VERSIONS)} 原件")
    changes = {name: (before[name], target[name]) for name in sorted(REPLACE | ADDITIONS)
               if hashes[name] != target[name]}
    kept = sorted(name for name in ORIGINAL.keys() - REPLACE
                  if hashes[name] != ORIGINAL[name] and before[name] != files.get(name)
                  and (name not in PRODUCER_130 or hashes[name] != PRODUCER_130[name])
                  and (name not in PRODUCER_131 or hashes[name] != PRODUCER_131[name])
                  and hashes[name] not in LEGACY_KEPT.get(name, ()))
    # 即使没有业务记录，也要检查备份位置和岗位的可用性。
    path = local(root, BACKUPS)
    require(not path.exists() or path.is_dir(), "备份位置被文件占用")
    validate(root, project, upgraded=not changes)
    return changes, kept


def runtime_plan(root, project, files, *, rollback=False):
    """单独升级已启用美术的项目运行时。既不补件也不改菜单、岗位和记录。"""
    before = {name: read(root, name) for name in SCRIPTS}
    hashes = {name: digest(data) for name, data in before.items()}
    target = {name: digest(files[name]) for name in SCRIPTS}
    if hashes != target:
        require(any(all(hashes[n] == pins.get(n, ORIGINAL.get(n)) for n in SCRIPTS)
                    for pins in (LEGACY_ART, ART_130)),
                "需要完整的原版美术运行时，请先核对项目版本、缺件或定制内容")
    path = local(root, BACKUPS)
    require(not path.exists() or path.is_dir(), "备份位置被文件占用")
    state = validate(root, project, upgraded=True)
    if rollback:
        require(not any(task.get("artFlow", {}).get("directionGate") for task in state["tasks"]),
                "项目已使用新版选稿流程，旧脚本无法读取，拒绝回滚")
    changes = {n: (before[n], target[n]) for n in sorted(SCRIPTS) if hashes[n] != target[n]}
    return changes, []


def save(path, data):
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def move(src, dst):
    """独占放置，不能覆盖检查后新出现的文件。"""
    if os.name == "nt":
        src.rename(dst)  # Windows 在目标已存在时失败
    else:
        os.link(src, dst)
        src.unlink()


def commit(root, project, files, folder, changes, *, restore_version=None, runtime=False):
    """先刷盘所有新内容，原件逐个移入本次备份。失败时按相反顺序撤销移动。"""
    rollback = restore_version is not None
    for i, (_, data) in enumerate(changes.values()):
        if data is not None:
            save(local(folder, f"{i}.new"), data)

    moves = []
    try:
        for i, (name, (old, new)) in enumerate(changes.items()):
            require(read(root, name) == old, f"操作期间文件已变化，{name}")
            path = local(root, name)
            if old is not None:
                saved = local(folder, f"{i}.before")
                move(path, saved)
                moves.append((saved, path, None))
                require(read(folder, saved.name) == old, f"原件出现并发改动，{name}")
            if new is not None:
                path.parent.mkdir(parents=True, exist_ok=True)
                stage = local(folder, f"{i}.new")
                move(stage, local(root, name))
                moves.append((path, stage, new))
        require(current(root) == project, "登记身份在操作中变化")
        for name, (_, data) in changes.items():
            require(read(root, name) == data, f"写入后核对失败，{name}")
        expected = {name: (data, digest(old)) for name, (old, data) in changes.items()} if rollback else {}
        actual = (runtime_plan(root, project, files, rollback=rollback) if runtime else
                  plan(root, project, files, restore_version=restore_version))
        require(actual[0] == expected, "写入后的运行时不完整")
        save(local(folder.parent if rollback else folder, "rolled-back" if rollback else "complete"), b"ok\n")
    except BaseException:
        unresolved = []
        for src, dst, expected in reversed(moves):
            try:
                checked_path(src)
                checked_path(dst)
                if expected is not None:
                    require(src.read_bytes() == expected, "新文件已被修改")
                move(src, dst)
            except (OSError, ValueError):
                unresolved.append(src.name)
        if unresolved:
            raise ValueError(f"未覆盖并发改动，需手工核对备份 {folder.relative_to(root)}") from None
        raise


def apply(root, project, files, changes, *, runtime=False):
    record = dict(schema=1, version=VERSION, project=project.id, nonce=uuid.uuid4().hex,
                  changes={name: [digest(old), digest(new)] for name, (old, new) in changes.items()})
    if runtime:
        record["runtime"] = True
    raw = encode(record, indent=2)
    key = digest(raw)[:32]
    folder = local(root, BACKUPS + "/" + key)
    folder.mkdir(parents=True)
    save(local(folder, "manifest.json"), raw)
    commit(root, project, files, folder, changes, runtime=runtime)
    return key


def restore_plan(root, project, files, key):
    """清单只标识原操作，路径和允许还原的内容仍由程序白名单决定。"""
    require(re.fullmatch("[0-9a-f]{32}", key), "备份编号无效")
    folder = local(root, BACKUPS + "/" + key)
    raw = read(folder, "manifest.json")
    require(raw and digest(raw)[:32] == key and read(folder, "complete") == b"ok\n",
            "缺少完整备份或清单校验失败")
    record = decode(raw)
    require(isinstance(record, dict) and record.get("schema") == 1 and record.get("version") in BACKUP_VERSIONS
            and record.get("project") == project.id and isinstance(record.get("changes"), dict),
            "备份与当前项目或版本不符")
    marker = read(folder, "rolled-back")
    require(marker in (None, b"ok\n"), "回滚标记损坏")
    version = record["version"]
    target = art_hashes(files, version)
    runtime = record.get("runtime", False)
    require(type(runtime) is bool and (not runtime or version == VERSION), "备份类型与版本不符")
    if runtime:
        # 清单只作定位。旧运行时的完整差异必须由发行原件和本版运行时重新推导。
        candidates = []
        for pins in (LEGACY_ART, ART_130):
            old = ORIGINAL | pins
            candidates.append({n: [old[n], target[n]] for n in SCRIPTS if old[n] != target[n]})
        require(record["changes"] in candidates, "运行时备份不是完整的原版升级")
    changes = {}
    for i, (name, stamps) in enumerate(record["changes"].items()):
        require(name in REPLACE | ADDITIONS, "备份路径超出白名单")
        old = read(folder, f"{i}.before") if runtime or name in REPLACE else None
        expected = stamps[0] if runtime else ORIGINAL.get(name)
        require(digest(old) == expected and stamps == [digest(old), target[name]]
                and digest(old) != target[name], f"备份原件校验失败，{name}")
        installed = read(root, name)
        hint = "，请先还原技能至备份对应的版本" if name in ART_SKILL_FILES else ""
        require(digest(installed) == (digest(old) if marker else target[name]),
                f"备份状态与项目不匹配，拒绝回滚，{name}{hint}")
        changes[name] = installed, old
    require(changes, "备份清单为空")
    return folder, version, None if marker else changes, runtime


def run(args):
    root = checked_path(Path.cwd())
    require(not APP.is_relative_to(root) and not root.is_relative_to(APP), "工作台与项目主目录不能重叠")
    project = current(root)
    files = source()
    restore = restore_plan(root, project, files, args.rollback) if args.rollback is not None else None
    restore_version = restore[1] if restore else None
    runtime = getattr(args, "upgrade_runtime", False)
    require(not (restore and runtime), "回滚请只指定 --rollback 和备份编号")
    if restore:
        runtime = restore[3]

    def proposal(identity):
        if runtime:
            return runtime_plan(root, identity, files, rollback=bool(restore and restore[2]))
        return plan(root, identity, files, restore_version=restore_version)

    changes, kept = proposal(project)
    if not restore:
        missing = [name for name, (_, stamp) in changes.items() if digest(files[name]) != stamp]
        require(not missing, "请先从同版备份补齐旧美术文件，" + "、".join(missing))
    result = dict(project=project.json(), root=str(root), version=VERSION, kept=kept,
                  replace=[k for k, (old, _) in changes.items() if old is not None],
                  add=[k for k, (old, _) in changes.items() if old is None])
    if restore:
        if restore[2] is None:
            return dict(result, state="unchanged", backup=args.rollback)
        require(not changes, "当前项目的美术工序不完整，拒绝回滚")
    elif not args.apply or not changes:
        return dict(result, state="ready" if changes else "unchanged")
    with writing(root) as locked, writer(root):
        require(locked == project and source() == files
                and proposal(locked) == (changes, kept),
                "预检后项目已变化，请重新运行 --check")
        if restore:
            require(restore_plan(root, locked, files, args.rollback) == restore, "备份已变化，请重新核对")
            folder, _, changes, _ = restore
            work = local(folder, "restore-" + uuid.uuid4().hex)
            work.mkdir()
            commit(root, project, files, work, changes, restore_version=restore_version, runtime=runtime)
            return dict(result, state="rolled-back", backup=args.rollback)
        writes = {name: (old, files[name]) for name, (old, _) in changes.items()}
        return dict(result, state="applied", backup=apply(root, project, files, writes, runtime=runtime))


def main():
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    cli.add_argument("--upgrade-runtime", action="store_true", help="仅升级已启用美术的原版项目脚本，保留项目技能")
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="只读核对当前项目，列出改动和保留项（默认）")
    mode.add_argument("--apply", action="store_true", help="备份并升级当前项目")
    mode.add_argument("--rollback", metavar="ID", help="按本项目升级返回的备份编号回滚")
    try:
        result = run(cli.parse_args())
        sys.stdout.buffer.write(encode(result, indent=2))
    except (OSError, ValueError, RuntimeError, OverflowError) as error:
        sys.exit(f"美术工序升级未完成，{error}")
    except KeyboardInterrupt:
        sys.exit(130)


if __name__ == "__main__":
    main()
