"""Download a few CC0 assets from Poly Haven into unity/Assets/PH (run on the CI runner)."""
import json, os, sys, urllib.request

API = "https://api.polyhaven.com"
URP = len(sys.argv) > 1
OUT = (sys.argv[1] if URP else "unity/Assets/PH")

def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "richid-stack-unity-test/1.0"})
    return urllib.request.urlopen(req, timeout=120).read()

def save(url, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, "wb").write(get(url))

def assets(kind):
    return json.loads(get(f"{API}/assets?t={kind}"))

def pick(lib, wanted, words):
    for w in wanted:
        if w in lib:
            return w
    found = [k for k, v in lib.items()
             if all(x in (k + " " + " ".join(v.get("tags", []) + v.get("categories", []))).lower() for x in words)]
    found.sort(key=lambda k: -lib[k].get("download_count", 0))
    return found[0] if found else None

tex = assets("textures")
for role, wanted, words in [
    ("road", ["asphalt_02", "asphalt_01"], ["asphalt"]),
    ("sidewalk", ["concrete_pavement", "concrete_tiles"], ["concrete", "floor"]),
    ("brick", ["red_brick_03", "brick_wall_001"], ["brick", "wall"]),
    ("plaster", ["plastered_wall", "painted_plaster_wall"], ["plaster"]),
]:
    a = pick(tex, wanted, words)
    if not a:
        print("no texture for", role); continue
    f = json.loads(get(f"{API}/files/{a}"))
    for key, short in [("Diffuse", "diff"), ("nor_gl", "nor"), ("Rough", "rough"), ("AO", "ao")]:
        if key in f:
            save(f[key]["2k"]["jpg"]["url"], f"{OUT}/tex/{role}_{short}.jpg")
    print("texture", role, "=", a)

sky = assets("hdris")
a = (pick(sky, ["kloofendal_48d_partly_cloudy_puresky"], ["puresky"]) if URP else
     pick(sky, ["urban_street_01", "potsdamer_platz"], ["urban", "clear"]) or pick(sky, [], ["urban"]))
f = json.loads(get(f"{API}/files/{a}"))
save(f["hdri"]["2k"]["hdr"]["url"], f"{OUT}/sky/sky.hdr")
print("sky =", a)

mod = assets("models")
for role, words in [("lamp", ["street", "lamp"]), ("hydrant", ["hydrant"]), ("bench", ["bench"]),
                    ("barrel", ["barrel"]), ("trash", ["trash"]), ("bollard", ["barrier"]), ("crate", ["crate"])]:
    if URP and role == "bollard":
        role, words = "car", ["covered", "car"]
    a = pick(mod, ["covered_car"] if role == "car" else [], words)
    if not a:
        print("no model for", role); continue
    f = json.loads(get(f"{API}/files/{a}"))
    try:
        e = f["fbx"]["1k"]["fbx"]
        save(e["url"], f"{OUT}/models/{role}/{role}.fbx")
        for rel, inc in e.get("include", {}).items():
            save(inc["url"], f"{OUT}/models/{role}/{rel}")
        print("model", role, "=", a)
    except KeyError as err:
        print("skip model", role, a, err)
