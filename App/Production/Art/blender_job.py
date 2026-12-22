"""仅由 BlenderBridge 在独立工作目录内启动。无命令行脚本或路径参数。"""

import json
import math
from array import array
from pathlib import Path

import bpy
from mathutils import Vector


WORK = Path.cwd()
OUT = WORK / "out"
VIEWS = {"front": (0, -1, 0), "three_quarter": (0.75, -1, 0.35),
         "side": (1, 0, 0), "back": (0, 1, 0)}
stage = "启动"


class ReviewError(ValueError):
    """可安全返回给客户端的固定提示，不含 Blender 日志或模型元数据。"""


def check(ok, message):
    if not ok:
        raise ReviewError(message)


def emit(name, data):
    with (WORK / name).open("x", encoding="utf-8") as stream:
        json.dump(data, stream, ensure_ascii=False, allow_nan=False)


def import_parts(parts):
    for index, part in enumerate(parts, 1):
        source = WORK / f"part-{index}.glb"
        before = set(bpy.context.scene.objects)
        actions = len(bpy.data.actions)
        result = bpy.ops.import_scene.gltf(
            filepath=str(source), import_pack_images=True, import_shading="NORMALS",
            merge_vertices=False, disable_bone_shape=True, import_scene_as_collection=True,
            import_scene_extras=False, import_merge_material_slots=False)
        objects = set(bpy.context.scene.objects) - before
        check("FINISHED" in result and any(o.type == "MESH" for o in objects), "未导入网格")
        if part["skins"]:
            check(any(o.type == "ARMATURE" for o in objects), "未导入骨架")
        if part["animations"]:
            check(len(bpy.data.actions) - actions >= part["animations"], "未完整导入动作")
    check(not bpy.data.libraries and not bpy.data.texts, "含链接库或文本脚本")
    images = []
    for index, image in enumerate(bpy.data.images):
        if image.type in {"RENDER_RESULT", "COMPOSITING"}:
            continue
        check(image.packed_file and min(image.size) > 0 and image.source == "FILE", "贴图缺失或未打包")
        # 保留内嵌图像。另存的工程中不引用临时目录。
        image.filepath_raw = f"//images/packed-{index:03d}." + ("jpg" if image.file_format == "JPEG" else "png")
        images.append(dict(name=image.name, size=list(image.size), packed=True))
    return images


def bounds(meshes):
    graph = bpy.context.evaluated_depsgraph_get()
    points = []
    for obj in meshes:
        live = obj.evaluated_get(graph)
        points.extend(live.matrix_world @ Vector(corner) for corner in live.bound_box)
    check(points and all(math.isfinite(n) for p in points for n in p), "包围盒无效")
    low, high = (Vector(op(p[a] for p in points) for a in range(3)) for op in (min, max))
    span = high - low
    check(1e-6 <= max(span) <= 1e8, "模型为空或尺度异常")
    return dict(min=list(low), max=list(high), size=list(span)), (low + high) / 2, span


def audit(scene, images, normalize):
    scene.frame_set(1)
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    before, center, span = bounds(meshes)
    factor, offset = 1.0, Vector((0, 0, 0))
    if normalize:
        # 仅增加父级变换，不改动网格、骨架、蒙皮或动画通道。
        roots = [obj for obj in scene.objects if obj.parent is None]
        placement = bpy.data.objects.new("Review placement", None)
        scene.collection.objects.link(placement)
        for obj in roots:
            obj.parent = placement
        factor = 2.0 / max(span)
        offset = -center * factor
        placement.scale = (factor,) * 3
        placement.location = offset
        scene.frame_set(1)
    after, center, span = bounds(meshes)
    details = []
    materials = set()
    for obj in meshes:
        mesh = obj.data
        slots = [slot.material for slot in obj.material_slots if slot.material]
        materials.update(slots)
        details.append(dict(name=obj.name, vertices=len(mesh.vertices), faces=len(mesh.polygons),
                            triangles=len(mesh.loop_triangles), customNormals=mesh.has_custom_normals,
                            uvLayers=[layer.name for layer in mesh.uv_layers],
                            materials=[mat.name for mat in slots], vertexGroups=len(obj.vertex_groups),
                            skinned=any(m.type == "ARMATURE" for m in obj.modifiers)))
    rigs = [dict(name=o.name, bones=len(o.data.bones)) for o in scene.objects if o.type == "ARMATURE"]
    clips = [dict(name=a.name, frameRange=list(a.frame_range)) for a in bpy.data.actions]
    counts = dict(meshes=len(meshes), materials=len(materials), images=len(images),
                  armatures=len(rigs), bones=sum(r["bones"] for r in rigs), actions=len(clips),
                  **{key: sum(item[key] for item in details) for key in ("vertices", "faces", "triangles")})
    check(counts["triangles"] > 0, "网格不含三角形")
    report = dict(blender=bpy.app.version_string, frame=1, counts=counts, meshes=details,
                  armatures=rigs, images=images, actions=clips, originalBounds=before, bounds=after,
                  placement=dict(normalize=normalize, scale=factor, offset=list(offset)))
    return report, center, span


def coverage(path, size):
    image = bpy.data.images.load(str(path), check_existing=False)
    try:
        check(list(image.size) == [size, size] and image.channels == 4, "PNG 尺寸或通道错误")
        pixels = array("f", [0]) * (size * size * 4)
        image.pixels.foreach_get(pixels)
        alpha = pixels[3::4]
        check(min(alpha) == 0, "PNG 缺少透明背景")
        return sum(a > 0.01 for a in alpha)
    finally:
        bpy.data.images.remove(image)


def review(scene, center, span, size, views):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16
    scene.cycles.max_bounces = 5
    scene.cycles.use_denoising = True
    scene.cycles.seed = 1
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.use_overwrite = False

    world = bpy.data.worlds.new("Neutral review")
    world.use_nodes = True
    background = world.node_tree.nodes.get("Background")
    background.inputs[0].default_value = (0.8, 0.8, 0.8, 1)
    background.inputs[1].default_value = 0.45
    scene.world = world
    rig = bpy.data.collections.new("Review lights and camera")
    scene.collection.children.link(rig)
    unit = max(span) * 0.5
    for name, direction, watts in (("Key", (-3, -4, 5), 700), ("Fill", (4, -2, 2), 300),
                                   ("Rim", (1, 4, 4), 600)):
        light = bpy.data.lights.new(name, "AREA")
        light.energy = watts * unit ** 2
        light.shape = "DISK"
        light.size = 3.5 * unit
        obj = bpy.data.objects.new(name, light)
        obj.location = center + Vector(direction) * unit
        obj.rotation_euler = (center - obj.location).to_track_quat("-Z", "Y").to_euler()
        rig.objects.link(obj)

    lens = bpy.data.cameras.new("Review")
    lens.type = "ORTHO"
    lens.ortho_scale = span.length * 1.12
    lens.clip_start, lens.clip_end = unit * 0.01, unit * 20
    camera = bpy.data.objects.new("Review", lens)
    rig.objects.link(camera)
    scene.camera = camera

    def angle(name):
        offset = Vector(VIEWS[name]).normalized() * (unit * 6)
        camera.location = center + offset
        camera.rotation_euler = (-offset).to_track_quat("-Z", "Y").to_euler()

    visible = {}
    for view in views:
        angle(view)
        scene.render.filepath = str(OUT / (view + ".png"))
        check("FINISHED" in bpy.ops.render.render(write_still=True), "渲染失败")
        visible[view] = coverage(scene.render.filepath, size)
    check(any(visible.values()), "所有审图视角均为空")
    angle(views[0])
    scene.render.filepath = "//review-"
    bpy.context.view_layer.update()
    return visible


def main():
    global stage
    check(bpy.app.background and not bpy.app.online_access, "需要离线后台模式")
    request = json.loads((WORK / "request.json").read_text(encoding="utf-8"))
    size, views, parts = request["size"], request["views"], request["parts"]
    check(size in (256, 512, 1024) and 1 <= len(parts) <= 8 and 1 <= len(views) <= len(VIEWS)
          and set(views) <= VIEWS.keys() and len(set(views)) == len(views), "审图参数无效")
    OUT.mkdir()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    check(not bpy.context.preferences.filepaths.use_scripts_auto_execute, "自动执行脚本未关闭")
    stage = "导入"
    images = import_parts(parts)
    stage = "审计"
    scene = bpy.context.scene
    report, center, span = audit(scene, images, request["normalize"])
    stage = "渲染"
    report["visiblePixels"] = review(scene, center, span, size, views)
    stage = "保存"
    result = bpy.ops.wm.save_as_mainfile(filepath=str(OUT / "scene.blend"),
                                         compress=False, relative_remap=False)
    check("FINISHED" in result, "保存失败")
    stage = "重开核对"
    reopened = bpy.ops.wm.open_mainfile(filepath=str(OUT / "scene.blend"), load_ui=False, use_scripts=False)
    check("FINISHED" in reopened and not bpy.app.online_access
          and not bpy.context.preferences.filepaths.use_scripts_auto_execute, "重开失败")
    counts = report["counts"]
    check(sum(o.type == "MESH" for o in bpy.context.scene.objects) == counts["meshes"]
          and sum(o.type == "ARMATURE" for o in bpy.context.scene.objects) == counts["armatures"]
          and len(bpy.data.actions) == counts["actions"]
          and sum(bool(image.packed_file) for image in bpy.data.images) == counts["images"],
          "重开后数据不符")
    report["reopened"] = True
    emit("result.json", report)


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        message = str(error) if isinstance(error, ReviewError) else type(error).__name__
        emit("failure.json", dict(stage=stage, error=message))
        raise
