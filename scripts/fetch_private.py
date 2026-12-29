"""Fetch the climbing and cover moves from the private asset library (needs ASSETS_TOKEN, read-only).
The files go to a git-ignored folder: they may be built into the game but never committed."""
import io, json, os, subprocess, sys, zipfile

REPO = "richid-stack/Game-Asset"
WANT = {"mixamo-climb-jump.zip": ["Idle_To_Braced_Hang", "Braced_Hang", "Braced_Hang_Shimmy", "Braced_Hang_Shimmy_2", "Braced_Hang_Drop"],
        "mixamo-stealth.zip": ["Braced_Hang_To_Crouch", "Crouch_Look_Around_Corner", "Crouched_Sneaking_Left", "Crouched_Sneaking_Right"],
        "mixamo-firearms.zip": ["Cover_Idle"]}


def get(url, accept):
    # curl does not pass the token on when GitHub redirects to its file store.
    auth = 'header = "Authorization: Bearer %s"\n' % os.environ["ASSETS_TOKEN"]
    return subprocess.run(["curl", "-fsSL", "--retry", "3", "-K", "-", "-H", "Accept: " + accept, url],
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
            if os.path.basename(member).startswith("hf_") and name in left:
                with open(os.path.join(out, name + ".fbx"), "wb") as f:
                    f.write(z.read(member))
                left.discard(name)
    if left:
        sys.exit("missing moves: " + ", ".join(sorted(left)))
    print("private moves ready:", len(os.listdir(out)))


if __name__ == "__main__":
    main(sys.argv[1])
