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
