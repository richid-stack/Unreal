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

if URP:   # the night villa
    for role, wanted, words in [
        ("grass", ["sparse_grass", "forrest_ground_01"], ["grass"]),
        ("paving", ["concrete_tiles_02", "patterned_concrete_pavers"], ["paving"]),
        ("deck", ["wood_floor_deck", "weathered_planks"], ["wood", "planks"]),
        ("floor", ["marble_01", "large_floor_tiles_02"], ["floor", "tiles"]),
        ("dirt", ["red_laterite_soil_stones", "red_dirt_mud_01"], ["dirt"]),
        ("iron", ["corrugated_iron", "corrugated_iron_02"], ["corrugated"]),
        ("pooltile", ["blue_floor_tiles_01", "square_tiles_03"], ["tiles"]),
        ("stone", ["stone_brick_wall_001", "stone_wall"], ["stone", "wall"]),
        ("sand", ["coast_sand_01", "sand_01"], ["sand"]),
        ("rock", ["coast_sand_rocks_02", "rock_boulder_dry"], ["rock"]),
    ]:
        a = pick(tex, wanted, words)
        if not a:
            print("no texture for", role); continue
        f = json.loads(get(f"{API}/files/{a}"))
        for key, short in [("Diffuse", "diff"), ("nor_gl", "nor"), ("Rough", "rough"), ("AO", "ao")]:
            if key in f:
                save(f[key]["2k"]["jpg"]["url"], f"{OUT}/tex/{role}_{short}.jpg")
        print("texture", role, "=", a)
    a = pick(sky, ["kloppenheim_02", "satara_night"], ["night"])
    f = json.loads(get(f"{API}/files/{a}"))
    save(f["hdri"]["2k"]["hdr"]["url"], f"{OUT}/sky/night.hdr")
    print("night sky =", a)
    for role, wanted, words in [
        ("sofa", ["sofa_02", "Sofa_01"], ["sofa"]),
        ("armchair", ["mid_century_lounge_chair", "ArmChair_01"], ["armchair"]),
        ("coffeetable", ["modern_coffee_table_01", "coffee_table_round_01"], ["coffee", "table"]),
        ("cabinet", ["modern_wooden_cabinet", "drawer_cabinet"], ["cabinet"]),
        ("plant", ["potted_plant_01", "potted_plant_02"], ["potted", "plant"]),
        ("patio", ["outdoor_table_chair_set_01"], ["outdoor", "table"]),
        ("lounger", ["outdoor_lounger", "plastic_monobloc_chair_01"], ["outdoor", "chair"]),
        ("shrub", ["shrub_02", "shrub_01"], ["shrub"]),
        ("boulder", ["namaqualand_boulder_02", "coast_rocks_05"], ["boulder"]),
        ("boulder2", ["namaqualand_boulder_05", "namaqualand_boulder_03"], ["rock"]),
        ("driftwood", ["dead_tree_trunk_02", "dead_tree_trunk"], ["trunk"]),
        ("bucket", ["wooden_bucket_01", "wooden_bucket_02"], ["bucket"]),
    ] + [(n, [n], [n]) for n in (   # the furnished rooms
        "WoodenTable_01", "WoodenTable_02", "dining_chair_02", "wine_bottles_01", "brass_candleholders", "vintage_grandfather_clock_01",
        "painted_wooden_cabinet", "fancy_picture_frame_01", "jug_01", "GreenChair_01", "desk_lamp_arm_01", "steel_frame_shelves_01",
        "side_table_01", "Television_01", "cardboard_box_01", "GothicBed_01", "ClassicNightstand_01", "vintage_cabinet_01")
    ]:
        a = pick(mod, wanted, words)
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

if URP:   # the warehouse
    for role, wanted, words in [("whfloor", ["concrete_floor_worn_001", "cracked_concrete", "concrete_floor_02"], ["concrete", "floor"]),
                                ("whwood", ["rough_wood", "weathered_planks", "wood_planks_dirt"], ["wood"])]:
        a = pick(tex, wanted, words)
        if not a:
            print("no texture for", role); continue
        f = json.loads(get(f"{API}/files/{a}"))
        for key, short in [("Diffuse", "diff"), ("nor_gl", "nor"), ("Rough", "rough"), ("AO", "ao")]:
            if key in f:
                save(f[key]["2k"]["jpg"]["url"], f"{OUT}/tex/{role}_{short}.jpg")
        print("texture", role, "=", a)
    for role, wanted, words in [
        ("drum", ["Barrel_01"], ["barrel"]), ("drum2", ["barrel_03", "Barrel_02"], ["metal", "barrel"]),
        ("cardboard", ["cardboard_box_01"], ["cardboard"]), ("woodcrate", ["wooden_crate_02", "wooden_crate_01"], ["crate"]),
        ("rack", ["steel_frame_shelves_01"], ["shelves"]), ("tyre", ["old_tyre"], ["tyre"]),
        ("toolchest", ["metal_tool_chest", "tool_chest"], ["tool"]), ("jerrycan", ["metal_jerrycan", "Jerrycan_01"], ["jerrycan"]),
        ("stool", ["metal_stool_01", "metal_stool_02"], ["stool"]), ("table", ["WoodenTable_02"], ["table"]),
        ("ladder", ["wooden_ladder", "ladder"], ["ladder"]), ("extinguisher", ["korean_fire_extinguisher_01"], ["extinguisher"]),
        ("debris", ["concrete_debris", "rocks_debris"], ["debris"]),
    ]:
        a = pick(mod, wanted, words)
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
