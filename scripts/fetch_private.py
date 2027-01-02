"""Fetch the moves, models and sounds from the private asset library (needs ASSETS_TOKEN, read-only).
The files go to a git-ignored folder: they may be built into the game but never committed."""
import io, json, os, subprocess, sys, tempfile, zipfile

sys.path.append(os.path.dirname(os.path.abspath(__file__)))   # -I leaves the script folder out
from glb2obj import convert, corolla
import sounds

REPO = "richid-stack/Game-Asset"
WANT = {"mixamo-locomotion.zip": ["gh_Walking", "gh_Running", "gh_Fast_Run", "gh_Walking_Backwards", "gh_Left_Strafe_Walking", "gh_Right_Strafe_Walking"],
        "mixamo-idle.zip": ["gh_Breathing_Idle"], "mixamo-daily.zip": ["gh_Treading_Water", "gh_Swimming"],
        "mixamo-climb-jump.zip": ["Idle_To_Braced_Hang", "gh_Falling_Idle", "Braced_Hang", "Braced_Hang_Shimmy", "Braced_Hang_Shimmy_2", "Braced_Hang_Drop"],
        "mixamo-stealth.zip": ["Braced_Hang_To_Crouch", "Crouch_Look_Around_Corner", "Crouch_Idle", "Crouch_Walk_Forward", "Crouched_Sneaking_Left", "Crouched_Sneaking_Right"],
        "mixamo-firearms.zip": ["Cover_Idle", "Grenade_Throw"],
        "mixamo-reactions.zip": ["Death_From_The_Front", "Death_From_The_Back"]}
# (release, pack, [(file in the pack, name to save as, only this mesh)]). Credits are in CREDITS.md.
PACKS = [
    ("assets-weapons", "sketchfab-weapons.part-001.zip", [("sf-0a775c7a54b7484a8d5be57d986cf00d/springfield-xd-mod2-tan.glb", "pistol", None)]),
    ("assets-weapons", "sketchfab-weapons-extra.part-001.zip", [("sf-88f06fc7905b4be0a980a417919cb631/ww1-grenades.glb", "grenade", "MK2")]),
    ("assets-buildings", "sketchfab-tech-props.part-001.zip", [("sf-a9adf249c419442d97d96c2de15dc29a/modern-mini-surveillance-drone.glb", "drone", None)]),
    ("assets-environments", "polyhaven-interiors.part-001.zip", [("Barrel_01/gltf/Barrel_01_2k.gltf", "barrel", None)]),
    ("assets-buildings", "sketchfab-ghana-streets.part-001.zip", [
        ("low-poly-african-market-cart-fruit-vendor-stall.glb", "cart", None),
        ("freight-shipping-container-rusted.glb", "container", None),
        ("wooden-boxes.glb", "crates", None),
        ("13-8kv-power-pole.glb", "pole", None),
        ("generator-lp.glb", "generator", None),
        ("realistic-palm-tree-4-free.glb", "palm", None),
        ("realistic-tree-2-free.glb", "tree", None),
        ("realistic-palm-tree-free.glb", "palm2", None),
        ("elephant-ear-bush.glb", "bush", None),
        ("classic-shipping-container-free-gameready.glb", "container2", None),
        ("mosquee-al-qods.glb", "mosque", None)]),
    ("assets-environments", "sketchfab-streetprops.part-001.zip", [
        ("outdated-soviet-bus-stop.glb", "busstop", None),
        ("streetlamp-2048px.glb", "lamppole", None),
        ("dumpster.glb", "dumpster", None)]),
    ("assets-buildings", "sketchfab-stealth-places.part-001.zip", [
        ("/house.glb", "redhouse", None),
        ("abandoned-warehouse.glb", "warehouse", None),
        ("old-house-wooden-enterable-rusty.glb", "oldhouse", None)]),
    ("assets-buildings", "sketchfab-buildings.part-001.zip", [
        ("low-poly-old-american-brick-building-with-shop.glb", "brickshop", None)]),
    ("assets-vehicles", "sketchfab-vehicles.part-002.zip", [
        ("2014-toyota-corolla-e180-eu-with-interior.glb", "corolla", None)]),
    ("assets-audio", "freesound-combat-extra.part-001.zip", [("609587_grenade-explosion-sfx-medium-sized-meaty-realistic.ogg", "boom", None)]),
]


# Mixamo's car moves, from a public copy pinned to one commit. Built into the game, never committed.
CAR_MOVES = "https://raw.githubusercontent.com/kirbycope/godot-3d-player-controller-addon/88cf708c9aac596f815b43ac2f9d8a8f3fd2d966/addons/3d_player_controller/assets/mixamo/animations/source/"


def get(url, accept, to=None):
    # curl does not pass the token on when GitHub redirects to its file store.
    auth = 'header = "Authorization: Bearer %s"\n' % os.environ["ASSETS_TOKEN"]
    save = ["-o", to] if to else []
    return subprocess.run(["curl", "-fsSL", "--retry", "3", "-K", "-", "-H", "Accept: " + accept, *save, url],
                          input=auth.encode(), check=True, capture_output=True).stdout


def main(out):
    if not os.environ.get("ASSETS_TOKEN"):
        sys.exit("ASSETS_TOKEN is empty: add it as a repository secret")
    os.makedirs(out, exist_ok=True)
    rel = json.loads(get(f"https://api.github.com/repos/{REPO}/releases/tags/animations-ready", "application/vnd.github+json"))
    ids = {a["name"]: a["id"] for a in rel["assets"]}
    left = {n for names in WANT.values() for n in names}
    for pack in WANT:
        z = zipfile.ZipFile(io.BytesIO(get(f"https://api.github.com/repos/{REPO}/releases/assets/{ids[pack]}", "application/octet-stream")))
        for member in z.namelist():
            name = os.path.basename(member).removeprefix("hf_").removesuffix(".fbx")
            if name in left:
                with open(os.path.join(out, name + ".fbx"), "wb") as f:
                    f.write(z.read(member))
                left.discard(name)
    if left:
        sys.exit("missing moves: " + ", ".join(sorted(left)))
    for file, name in (("Driving", "car_drive"), ("Entering%20Car", "car_enter"), ("Exiting%20Car", "car_exit")):
        subprocess.run(["curl", "-fsSL", "--retry", "3", "-o", os.path.join(out, name + ".fbx"), CAR_MOVES + file + ".fbx"], check=True)
    for tag, pack, wanted in PACKS:
        rel = json.loads(get(f"https://api.github.com/repos/{REPO}/releases/tags/{tag}", "application/vnd.github+json"))
        aid = {a["name"]: a["id"] for a in rel["assets"]}[pack]
        with tempfile.NamedTemporaryFile(suffix=".zip") as tmp:   # some packs are large: keep them off the heap
            get(f"https://api.github.com/repos/{REPO}/releases/assets/{aid}", "application/octet-stream", tmp.name)
            z = zipfile.ZipFile(tmp.name)
            for member, name, only in wanted:
                found = [m for m in z.namelist() if m.endswith(member)]
                if not found:
                    sys.exit("not in the library: " + member)
                if member.endswith(".ogg"):
                    with open(os.path.join(out, name + ".ogg"), "wb") as f:
                        f.write(z.read(found[0]))
                    continue
                folder = found[0].rsplit("/", 1)[0] + "/"
                print(name, "points:", convert(z.read(found[0]), out, name, only, lambda uri: z.read(folder + uri),
                                               corolla if name == "corolla" else None))
    os.makedirs(os.path.join(out, "Resources", "music"), exist_ok=True)   # the owner's own tracks
    for track in ("main", "sneak", "fight", "drive", "escape"):
        get(f"https://api.github.com/repos/{REPO}/contents/music/{track}.mp3", "application/vnd.github.raw+json",
            os.path.join(out, "Resources", "music", track + ".mp3"))
    with tempfile.TemporaryDirectory() as tmp:
        rel = json.loads(get(f"https://api.github.com/repos/{REPO}/releases/tags/assets-audio", "application/vnd.github+json"))
        ids = {a["name"]: a["id"] for a in rel["assets"]}
        packs = []
        for part in ("foley", "foley-extra", "combat", "combat-extra", "ghana-world"):
            packs.append(os.path.join(tmp, part + ".zip"))
            get(f"https://api.github.com/repos/{REPO}/releases/assets/{ids[f'freesound-{part}.part-001.zip']}", "application/octet-stream", packs[-1])
        sounds.main(packs, os.path.join(out, "sfx"))
    print("private moves ready:", len(os.listdir(out)))


if __name__ == "__main__":
    main(sys.argv[1])
