"""Turn a static .glb model into .obj plus its colour and normal textures (Unity reads those natively)."""
import json, os, struct


def mul(a, b):   # 4x4 column-major
    return [sum(a[k * 4 + r] * b[c * 4 + k] for k in range(4)) for c in range(4) for r in range(4)]


def local(n):
    if "matrix" in n:
        return n["matrix"]
    x, y, z, w = n.get("rotation", [0, 0, 0, 1])
    s, t = n.get("scale", [1, 1, 1]), n.get("translation", [0, 0, 0])
    r = [1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w),
         2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w),
         2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)]
    return [r[0] * s[0], r[1] * s[0], r[2] * s[0], 0, r[3] * s[1], r[4] * s[1], r[5] * s[1], 0,
            r[6] * s[2], r[7] * s[2], r[8] * s[2], 0, t[0], t[1], t[2], 1]


def load(data, fetch):
    """The model description and its binary buffers, from a .glb or a .gltf (with fetch() for its side files)."""
    if data[:4] != b"glTF":
        js = json.loads(data)
        return js, [fetch(b["uri"]) for b in js["buffers"]]
    pos, js, blob = 12, None, b""
    while pos < len(data):
        size, kind = struct.unpack_from("<I4s", data, pos)
        chunk = data[pos + 8:pos + 8 + size]
        if kind == b"JSON":
            js = json.loads(chunk)
        else:
            blob = chunk
        pos += 8 + size
    return js, [blob]


def corolla(path, x, y, z):   # +x is the car's left and +z its front in glTF
    if "corolla_e180_wheels" in path:
        return "wheel_" + ("F" if z > 0 else "R") + ("L" if x > 0 else "R")
    door = any(n in path for n in ("e180_body", "e180_windows", "e180_interior1"))
    return "door" if door and x > 0.68 and -0.22 < z < 0.86 and 0.23 < y < 1.36 else "body"


def convert(data, out, name, only=None, fetch=None, split=None):
    """Writes name.obj, name.mtl, name.txt (one material a line) and textures. 'only' keeps meshes so named.
    'split(nodes, x, y, z)' names the object each triangle goes to, by its node path and centre (a car's wheels, its door)."""
    js, buffers = load(data, fetch)

    def view(i):
        v = js["bufferViews"][i]
        return buffers[v["buffer"]], v.get("byteOffset", 0), v.get("byteStride", 0), v["byteLength"]

    def read(i):
        a = js["accessors"][i]
        blob, off, stride, _ = view(a["bufferView"])
        off += a.get("byteOffset", 0)
        n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        c = {5121: "B", 5123: "H", 5125: "I", 5126: "f"}[a["componentType"]]
        step = stride or struct.calcsize(c) * n
        return [struct.unpack_from("<%d%s" % (n, c), blob, off + k * step) for k in range(a["count"])]

    lines, count, used = ["mtllib %s.mtl" % name], [0], []

    def walk(i, parent, path=""):
        node = js["nodes"][i]
        path = path + "/" + node.get("name", "")
        m = mul(parent, local(node))
        if "mesh" in node and (not only or only in js["meshes"][node["mesh"]].get("name", "")):
            for p in js["meshes"][node["mesh"]]["primitives"]:
                at = p["attributes"]
                v = read(at["POSITION"])
                nr = read(at["NORMAL"]) if "NORMAL" in at else [(0, 1, 0)] * len(v)
                uv = read(at["TEXCOORD_0"]) if "TEXCOORD_0" in at else [(0, 0)] * len(v)
                for x, y, z in v:
                    lines.append("v %f %f %f" % tuple(m[r] * x + m[4 + r] * y + m[8 + r] * z + m[12 + r] for r in range(3)))
                for x, y, z in nr:
                    d = [m[r] * x + m[4 + r] * y + m[8 + r] * z for r in range(3)]
                    l = sum(q * q for q in d) ** 0.5 or 1
                    lines.append("vn %f %f %f" % tuple(q / l for q in d))
                for q in uv:
                    lines.append("vt %f %f" % (q[0], 1 - q[1]))
                mat = p.get("material", 0)
                if mat not in used:
                    used.append(mat)
                lines.append("usemtl m%d" % mat)
                idx = [q[0] for q in read(p["indices"])] if "indices" in p else list(range(len(v)))
                groups = {}
                for k in range(0, len(idx), 3):
                    corner = "body"
                    if split:
                        c = [sum(m[r] * v[j][0] + m[4 + r] * v[j][1] + m[8 + r] * v[j][2] + m[12 + r] for j in idx[k:k + 3]) / 3 for r in range(3)]
                        corner = split(path, *c)
                    groups.setdefault(corner, []).append("f " + " ".join("%d/%d/%d" % ((j + 1 + count[0],) * 3) for j in idx[k:k + 3]))
                for corner, faces in groups.items():
                    if split:
                        lines.append("g " + corner)
                        lines.append("usemtl m%d" % mat)
                    lines.extend(faces)
                count[0] += len(v)
        for c in node.get("children", []):
            walk(c, m, path)

    for root in js["scenes"][js.get("scene", 0)]["nodes"]:
        walk(root, [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1])
    with open(os.path.join(out, name + ".obj"), "w") as f:
        f.write("\n".join(lines))
    with open(os.path.join(out, name + ".mtl"), "w") as f:
        f.write("".join("newmtl m%d\n" % i for i in used))

    table = []
    for i in used:
        mat = js.get("materials", [{}])[i] if js.get("materials") else {}
        pbr = mat.get("pbrMetallicRoughness", {})
        colour = [c ** (1 / 2.2) for c in pbr.get("baseColorFactor", [1, 1, 1, 1])[:3]]
        files = []
        for suffix, tex in (("color", pbr.get("baseColorTexture")), ("normal", mat.get("normalTexture"))):
            if not tex:
                files.append("-")
                continue
            img = js["images"][js["textures"][tex["index"]]["source"]]
            if "uri" in img:
                raw, ext = fetch(img["uri"]), os.path.splitext(img["uri"])[1]
            else:
                blob, off, _, length = view(img["bufferView"])
                raw, ext = blob[off:off + length], ".png" if img["mimeType"] == "image/png" else ".jpg"
            file = "%s_%d_%s%s" % (name, i, suffix, ext)
            with open(os.path.join(out, file), "wb") as f:
                f.write(raw)
            files.append(file)
        base = pbr.get("baseColorFactor", [1, 1, 1, 1])
        alpha = base[3] if mat.get("alphaMode") == "BLEND" else 1
        table.append("m%d %f %f %f %s %s %f" % (i, *colour, *files, alpha))
    with open(os.path.join(out, name + ".txt"), "w") as f:
        f.write("\n".join(table))
    return count[0]
