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


def convert(data, out, name):
    pos, js, blob = 12, None, b""
    while pos < len(data):
        size, kind = struct.unpack_from("<I4s", data, pos)
        chunk = data[pos + 8:pos + 8 + size]
        if kind == b"JSON":
            js = json.loads(chunk)
        else:
            blob = chunk
        pos += 8 + size

    def view(i):
        v = js["bufferViews"][i]
        return v.get("byteOffset", 0), v.get("byteStride", 0)

    def read(i):
        a = js["accessors"][i]
        off, stride = view(a["bufferView"])
        off += a.get("byteOffset", 0)
        n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        c = {5121: "B", 5123: "H", 5125: "I", 5126: "f"}[a["componentType"]]
        step = stride or struct.calcsize(c) * n
        return [struct.unpack_from("<%d%s" % (n, c), blob, off + k * step) for k in range(a["count"])]

    lines, count = [], [0]

    def walk(i, parent):
        node = js["nodes"][i]
        m = mul(parent, local(node))
        if "mesh" in node:
            for p in js["meshes"][node["mesh"]]["primitives"]:
                at = p["attributes"]
                v, nr, uv = read(at["POSITION"]), read(at["NORMAL"]), read(at["TEXCOORD_0"])
                for x, y, z in v:
                    lines.append("v %f %f %f" % tuple(m[r] * x + m[4 + r] * y + m[8 + r] * z + m[12 + r] for r in range(3)))
                for x, y, z in nr:
                    d = [m[r] * x + m[4 + r] * y + m[8 + r] * z for r in range(3)]
                    l = sum(q * q for q in d) ** 0.5 or 1
                    lines.append("vn %f %f %f" % tuple(q / l for q in d))
                for u, w in uv:
                    lines.append("vt %f %f" % (u, 1 - w))
                idx = [q[0] for q in read(p["indices"])]
                for k in range(0, len(idx), 3):
                    lines.append("f " + " ".join("%d/%d/%d" % ((j + 1 + count[0],) * 3) for j in idx[k:k + 3]))
                count[0] += len(v)
        for c in node.get("children", []):
            walk(c, m)

    for root in js["scenes"][js.get("scene", 0)]["nodes"]:
        walk(root, [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1])
    with open(os.path.join(out, name + ".obj"), "w") as f:
        f.write("\n".join(lines))

    mat = js["materials"][0]
    wanted = {"_color": mat.get("pbrMetallicRoughness", {}).get("baseColorTexture"), "_normal": mat.get("normalTexture")}
    for suffix, tex in wanted.items():
        if not tex:
            continue
        img = js["images"][js["textures"][tex["index"]]["source"]]
        off, _ = view(img["bufferView"])
        ext = ".png" if img["mimeType"] == "image/png" else ".jpg"
        with open(os.path.join(out, name + suffix + ext), "wb") as f:
            f.write(blob[off:off + js["bufferViews"][img["bufferView"]]["byteLength"]])
    return count[0]
