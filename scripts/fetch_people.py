"""Download a few Microsoft Rocketbox characters (MIT licence) and two mocap clips each sex (run on the CI runner)."""
import os, sys, time, urllib.request

RAW = "https://raw.githubusercontent.com/microsoft/Microsoft-Rocketbox/master/Assets"
OUT = sys.argv[1]
PEOPLE = {"Male_Adult_12": "m", "Male_Adult_17": "m", "Female_Adult_01": "f", "Female_Adult_07": "f"}

def save(url, path, required=True):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for attempt in range(6):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "unity-test"})
            data = urllib.request.urlopen(req, timeout=300).read()
            break
        except Exception as e:
            print("retry", url.rsplit("/", 1)[-1], e, flush=True)
            if attempt == 5:
                if required: raise
                return
            time.sleep(20 * (attempt + 1))   # GitHub rate-limits shared runner addresses for a short while
    open(path, "wb").write(data)

TEXTURES = {'Male_Adult_12': ['m007_body_color.tga', 'm007_body_normal.tga', 'm007_head_color.tga', 'm007_head_normal.tga'], 'Male_Adult_17': ['m022_body_color.tga', 'm022_body_normal.tga', 'm022_head_color.tga', 'm022_head_normal.tga'], 'Female_Adult_01': ['f001_body_color.tga', 'f001_body_normal.tga', 'f001_head_color.tga', 'f001_head_normal.tga', 'f001_opacity_color.tga'], 'Female_Adult_07': ['f007_body_color.tga', 'f007_body_normal.tga', 'f007_head_color.tga', 'f007_head_normal.tga', 'f007_opacity_color.tga']}

for name in PEOPLE:
    base = f"{RAW}/Avatars/Adults/{name}"
    save(f"{base}/Export/{name}.fbx", f"{OUT}/{name}/{name}.fbx")
    for t in TEXTURES[name]:
        save(f"{base}/Textures/{t}", f"{OUT}/{name}/{t}")
    print("person", name)
for sex in "mf":
    save(f"{RAW}/Animations/all_animations_max_motextr_static/{sex}_idle_neutral_01.max.fbx", f"{OUT}/anim/{sex}_idle.fbx")
    save(f"{RAW}/Animations/all_animations_max_motextr_xy/{sex}_walk_neutral.max.fbx", f"{OUT}/anim/{sex}_walk.fbx")

# The player character (Rocketbox, MIT) and the CC0 animation library by Quaternius.
hero = "Military_Male_01"
base = f"{RAW}/Avatars/Professions/{hero}"
save(f"{base}/Export/{hero}.fbx", f"{OUT}/{hero}/{hero}.fbx")
for part in ("body", "head", "equipment", "helmet", "combat_knife"):
    colour = "color" if part in ("head", "combat_knife") else "color_acu"
    for t in (f"sm002_{part}_{colour}.tga", f"sm002_{part}_normal.tga"):
        save(f"{base}/Textures/{t}", f"{OUT}/{hero}/{t}")
print("person", hero)
UAL = ("https://raw.githubusercontent.com/TusiimeAllan/3DCharacterController/6564d40c9b7137b7cf7f6330ae55d24d1991c19a"
       "/Packages/com.novark.charactercontroller/Animations/UAL")
for f in ("UAL1_Standard.fbx", "UAL_License.txt"):
    save(f"{UAL}/{f}", f"{OUT}/../ual/{f}")

# The guard (Rocketbox, MIT).
guard = "Security_Male_01"
base = f"{RAW}/Avatars/Professions/{guard}"
save(f"{base}/Export/{guard}.fbx", f"{OUT}/{guard}/{guard}.fbx")
for part in ("body", "head", "equipment"):
    for t in (f"m171_{part}_color.tga", f"m171_{part}_normal.tga"):
        save(f"{base}/Textures/{t}", f"{OUT}/{guard}/{t}")
print("person", guard)

# The gang: men in ordinary clothes (Rocketbox, MIT), and the things they do while hanging about.
for name, code in [("Male_Adult_02", "m003"), ("Male_Adult_05", "m009"), ("Male_Adult_07", "m013"),
                   ("Male_Adult_10", "m024"), ("Male_Adult_14", "m012")]:
    base = f"{RAW}/Avatars/Adults/{name}"
    save(f"{base}/Export/{name}.fbx", f"{OUT}/{name}/{name}.fbx")
    for part in ("body", "head", "opacity"):
        for kind in ("color", "normal"):
            save(f"{base}/Textures/{code}_{part}_{kind}.tga", f"{OUT}/{name}/{code}_{part}_{kind}.tga", part != "opacity")
    print("person", name)
for clip in ("gestic_talk_relaxed_01", "cell_phone_talk_01", "drink_idle", "idle_look_around_01", "idle_waiting_01"):
    save(f"{RAW}/Animations/all_animations_max_motextr_static/m_{clip}.max.fbx", f"{OUT}/anim/m_{clip}.fbx")

# The other heroes the front screen offers.
for name, code in [("Military_Female_01", "sf003"), ("Military_Male_03", "sm004"), ("Military_Female_02", "sf004")]:
    base = f"{RAW}/Avatars/Professions/{name}"
    save(f"{base}/Export/{name}.fbx", f"{OUT}/{name}/{name}.fbx")
    for part in ("body", "head", "equipment", "helmet", "pistol"):
        for kind, suffix in (("color", "color_acu"), ("color", "color"), ("normal", "normal")):
            save(f"{base}/Textures/{code}_{part}_{suffix}.tga", f"{OUT}/{name}/{code}_{part}_{suffix}.tga", False)
    print("person", name)
