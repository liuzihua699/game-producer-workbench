"""受限 GLB 2.0 预检。只接受单个内嵌缓冲区，不解析或打开 URI。"""

import struct

from service.common import decode, require


MAX_FILES = 8
MAX_BYTES = 256 << 20
LIMITS = dict(vertices=2_000_000, triangles=4_000_000, nodes=2048, pixels=96_000_000,
              joints=2048, keyframes=200_000, materials=512, images=256)
EXTENSIONS = {"KHR_texture_transform", "KHR_mesh_quantization", "KHR_materials_unlit",
              "KHR_materials_pbrSpecularGlossiness", "KHR_materials_clearcoat",
              "KHR_materials_sheen", "KHR_materials_specular", "KHR_materials_ior",
              "KHR_materials_transmission", "KHR_materials_volume", "KHR_materials_iridescence",
              "KHR_materials_anisotropy", "KHR_materials_emissive_strength", "KHR_materials_dispersion"}
WIDTHS = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}
SIZES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def _number(value, low=0, high=MAX_BYTES):
    require(type(value) is int and low <= value <= high, "GLB 的计数、偏移或引用超出范围")
    return value


def _item(items, index):
    return items[_number(index, 0, len(items) - 1)]


def _rows(parent, name, limit=8192):
    rows = parent.get(name, [])
    require(isinstance(rows, list) and len(rows) <= limit and all(isinstance(r, dict) for r in rows),
            f"GLB 的 {name} 不是支持的对象数组或数量过多")
    return rows


def _scan(value, depth=0):
    require(depth < 40, "GLB 数据嵌套过深")
    if isinstance(value, dict):
        for key, child in value.items():
            require(key.casefold() not in {"uri", "url", "script", "scripts", "filepath"},
                    "GLB 不允许 URI、脚本或外部文件，请把贴图嵌入 BIN 后导出")
            if key in ("extensions", "extensionsUsed", "extensionsRequired"):
                require(isinstance(child, dict if key == "extensions" else list)
                        and all(isinstance(k, str) and k in EXTENSIONS for k in child),
                        "GLB 含未支持的扩展，请在副本中导出未压缩的标准 GLB")
            _scan(child, depth + 1)
    elif isinstance(value, list):
        for child in value:
            _scan(child, depth + 1)
    elif isinstance(value, (int, float)):
        require(-1e20 <= value <= 1e20, "GLB 含异常数值")
    elif isinstance(value, str):
        require("\0" not in value and len(value) <= 4096, "GLB 文本无效或过长")
        value.encode("utf-8")


def _jpeg_size(data):
    require(data[:2] == b"\xff\xd8", "JPEG 头部无效")
    pos = 2
    while pos + 9 <= min(len(data), 1 << 20) and data[pos] == 255:
        if data[pos + 1] == 255:
            pos += 1
            continue
        length = struct.unpack_from(">H", data, pos + 2)[0]
        require(length >= 2 and pos + 2 + length <= len(data), "JPEG 段长度无效")
        if data[pos + 1] in (0xc0, 0xc1, 0xc2):
            height, width = struct.unpack_from(">HH", data, pos + 5)
            return width, height
        pos += 2 + length
    raise ValueError("JPEG 不是支持的基线或渐进编码")


def _pixels(image, data):
    kind = image.get("mimeType")
    require(not any(c in image.get("name", "") for c in "/\\:"), "内嵌图像名不能是路径")
    if kind == "image/png":
        require(len(data) >= 33 and data[:16] == b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR", "PNG 头部无效")
        width, height = struct.unpack_from(">II", data, 16)
    elif kind == "image/jpeg":
        width, height = _jpeg_size(data)
    else:
        raise ValueError("GLB 仅支持 BIN 中的 PNG 或 JPEG 贴图")
    require(0 < width <= 8192 and 0 < height <= 8192, "GLB 贴图尺寸无效或超过 8192")
    return width * height


def _accessors(doc, binary):
    views, accessors = [], []
    for view in _rows(doc, "bufferViews"):
        require(_number(view["buffer"]) == 0, "仅支持单个 GLB 缓冲区")
        start = _number(view.get("byteOffset", 0))
        end = start + _number(view["byteLength"], 1)
        stride = _number(view.get("byteStride", 0), 0, 252)
        require(end <= len(binary) and stride % 4 == 0, "GLB 缓冲视图越界或跨距错误")
        views.append((binary[start:end], stride))

    budget = 0
    for acc in _rows(doc, "accessors"):
        require("sparse" not in acc, "不支持稀疏缓冲，请在副本中转为普通缓冲")
        data, stride = _item(views, acc["bufferView"])
        count = _number(acc["count"], 1, 3 * LIMITS["triangles"])
        kind = acc["type"]
        component = _number(acc["componentType"])
        size = WIDTHS[component] * SIZES[kind]
        start = _number(acc.get("byteOffset", 0))
        step = stride or size
        end = start + (count - 1) * step + size
        budget += count * size
        require(step >= size and end <= len(data) and budget <= MAX_BYTES,
                "GLB 访问器越界或展开后过大")
        accessors.append((kind, component, count, data[start:end], step))
    return views, accessors


def _mesh(mesh, accessors):
    result = dict(vertices=0, triangles=0, primitives=0, withNormals=0, withUV=0)
    for prim in _rows(mesh, "primitives", 1024):
        require(prim.get("mode", 4) == 4 and not prim.get("targets"),
                "仅支持三角网格，形态键模型请保留原件并另导审图副本")
        attrs = prim["attributes"]
        require(isinstance(attrs, dict) and len(attrs) <= 32, "GLB 的顶点属性无效或过多")
        kind, comp, count, data, step = _item(accessors, attrs["POSITION"])
        require(kind == "VEC3" and comp in (5120, 5121, 5122, 5123, 5126)
                and count + result["vertices"] <= LIMITS["vertices"]
                and all(_item(accessors, index)[2] == count for index in attrs.values()),
                "GLB 的顶点属性数量或位置格式错误")
        if comp == 5126:
            for offset in range(0, len(data), step):
                require(all(abs(v) <= 1e9 for v in struct.unpack_from("<3f", data, offset)),
                        "GLB 顶点坐标无效或过大")
        n = count
        if "indices" in prim:
            kind, comp, n, data, step = _item(accessors, prim["indices"])
            require(kind == "SCALAR" and comp in (5121, 5123, 5125) and WIDTHS[comp] == step
                    and n <= 3 * (LIMITS["triangles"] - result["triangles"]),
                    "GLB 三角形索引格式不受支持")
            fmt = {1: "<B", 2: "<H", 4: "<I"}[step]
            require(all(i < count for (i,) in struct.iter_unpack(fmt, data)), "GLB 三角形索引越界")
        require(n % 3 == 0, "GLB 三角形索引数量不完整")
        result["vertices"] += count
        result["triangles"] += n // 3
        result["primitives"] += 1
        result["withNormals"] += int("NORMAL" in attrs)
        result["withUV"] += int("TEXCOORD_0" in attrs)
    return result


def _animations(doc, nodes, accessors):
    clips = _rows(doc, "animations", 32)
    keys = 0
    for clip in clips:
        samplers = _rows(clip, "samplers", 2048)
        channels = _rows(clip, "channels", 2048)
        require(channels, "GLB 动画不能没有通道")
        for channel in channels:
            target = channel["target"]
            _item(nodes, target["node"])
            path = target["path"]
            sampler = _item(samplers, channel["sampler"])
            mode = sampler.get("interpolation", "LINEAR")
            require(path in ("rotation", "translation", "scale") and mode in ("LINEAR", "STEP", "CUBICSPLINE"),
                    "仅支持平移、旋转和缩放关键帧")
            kind, comp, n, data, step = _item(accessors, sampler["input"])
            value_kind, value_comp, count, values, value_step = _item(accessors, sampler["output"])
            keys += n
            require(keys <= LIMITS["keyframes"] and kind == "SCALAR" and comp == value_comp == 5126
                    and value_kind == ("VEC4" if path == "rotation" else "VEC3")
                    and count == n * (3 if mode == "CUBICSPLINE" else 1), "GLB 动画数据无效或过大")
            previous = -1
            for offset in range(0, len(data), step):
                t, = struct.unpack_from("<f", data, offset)
                require(0 <= t <= 3600 and t > previous, "GLB 动画时间轴无效或超过一小时")
                previous = t
            fmt = "<4f" if value_kind == "VEC4" else "<3f"
            for offset in range(0, len(values), value_step):
                require(all(abs(v) <= 1e9 for v in struct.unpack_from(fmt, values, offset)),
                        "GLB 动画通道数值无效或过大")
    return len(clips), keys


def _inspect(doc, binary):
    require(doc["asset"]["version"] == "2.0", "需要 GLB 2.0")
    _scan(doc)
    buffers = _rows(doc, "buffers", 1)
    length = _number(buffers[0]["byteLength"], 1)
    require(0 <= len(binary) - length <= 3, "GLB 内嵌缓冲区长度不符")
    views, accessors = _accessors(doc, binary[:length])
    images = _rows(doc, "images", LIMITS["images"])
    pixels = sum(_pixels(row, _item(views, row["bufferView"])[0]) for row in images)
    materials = _rows(doc, "materials", LIMITS["materials"])
    nodes = _rows(doc, "nodes", LIMITS["nodes"])
    skins = _rows(doc, "skins", 256)
    joints = 0
    for skin in skins:
        require(isinstance(skin["joints"], list) and 0 < len(skin["joints"]) <= len(nodes),
                "GLB 骨骼数据无效")
        for joint in skin["joints"]:
            _item(nodes, joint)
        joints += len(skin["joints"])

    scenes = _rows(doc, "scenes", 1)
    require(doc.get("scene", 0) == 0 and isinstance(scenes[0]["nodes"], list)
            and len(scenes[0]["nodes"]) <= len(nodes), "需要单一 GLB 场景")
    stack = [(idx, 0) for idx in scenes[0]["nodes"]]
    visited, mesh_cache = set(), {}
    meshes = _rows(doc, "meshes", LIMITS["nodes"])
    counts = dict(nodes=len(nodes), joints=joints, pixels=pixels, materials=len(materials),
                  images=len(images), skins=len(skins), vertices=0, triangles=0)
    while stack:
        idx, depth = stack.pop()
        node = _item(nodes, idx)
        require(idx not in visited and depth < 128, "GLB 节点重复、成环或层级过深")
        visited.add(idx)
        children = node.get("children", [])
        require(isinstance(children, list) and len(children) + len(stack) + len(visited) <= len(nodes),
                "GLB 子节点无效")
        stack.extend((i, depth + 1) for i in children)
        if "skin" in node:
            _item(skins, node["skin"])
        if "mesh" in node:
            index = node["mesh"]
            mesh = _item(meshes, index)
            if index not in mesh_cache:
                mesh_cache[index] = _mesh(mesh, accessors)
            for key, value in mesh_cache[index].items():
                counts[key] = counts.get(key, 0) + value
            check_totals([counts])
    require(len(visited) == len(nodes) and len(mesh_cache) == len(meshes) and counts["triangles"],
            "需要包含网格的单一完整场景，请移除孤立节点或空网格后重试")
    counts["animations"], counts["keyframes"] = _animations(doc, nodes, accessors)
    check_totals([counts])
    return counts


def check_totals(parts):
    for key, limit in LIMITS.items():
        require(sum(row.get(key, 0) for row in parts) <= limit, f"GLB 合计 {key} 超过上限 {limit}")


def inspect(data):
    """只允许 header、JSON 和 BIN 按顺序各出现一次。"""
    require(28 <= len(data) <= MAX_BYTES, "GLB 为空、过小或超过 256 MiB")
    try:
        magic, version, size, length, kind = struct.unpack_from("<4sIII4s", data)
        require(magic == b"glTF" and version == 2 and size == len(data)
                and kind == b"JSON" and length % 4 == 0 and length <= 8 << 20, "GLB 头部或 JSON 长度无效")
        offset = 20 + length
        size, kind = struct.unpack_from("<I4s", data, offset)
        require(kind == b"BIN\0" and size % 4 == 0 and offset + 8 + size == len(data),
                "GLB 必须只有 JSON 和内嵌 BIN 两个区块")
        return _inspect(decode(data[20:offset]), memoryview(data)[offset + 8:])
    except (TypeError, KeyError, IndexError, AttributeError, UnicodeError, RecursionError,
            struct.error, OverflowError) as exc:
        raise ValueError("GLB 数据不完整或格式不受支持，请检查导出选项") from exc
