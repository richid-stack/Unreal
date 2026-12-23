"""Runs on a Kaggle T4: fetch Unreal from ghcr.io, build the test scene, render it with NVIDIA Vulkan (SM6).
The workflow fills in TOKEN and PAYLOAD before pushing this as a PRIVATE kernel. Never print TOKEN."""
import base64, io, json, os, shutil, subprocess, tarfile, time, glob, urllib.request

TOKEN = "__TOKEN__"
USER = "__GHUSER__"
PAYLOAD = "__PAYLOAD__"
TAG = "dev-slim-5.6.1"
OUT, W = "/kaggle/working", "/tmp/w"
UE = "/tmp/ue/UnrealEngine"
NV = "/usr/local/nvidia/lib64"
os.makedirs(OUT, exist_ok=True); os.makedirs(W, exist_ok=True)
T0 = time.time()

def say(*a):
    line = f"[{int(time.time()-T0)}s] " + " ".join(str(x) for x in a)
    print(line, flush=True)
    open(f"{OUT}/report.txt", "a").write(line + "\n")

def sh(cmd, timeout=900, stdin=None, show=2500):
    try:
        p = subprocess.run(["bash", "-o", "pipefail", "-c", cmd], input=stdin, capture_output=True, text=True, errors="replace", timeout=timeout)
        rc, out = p.returncode, p.stdout + p.stderr
    except subprocess.TimeoutExpired:
        rc, out = 124, "timed out"
    out = out.replace(TOKEN, "***")
    say(f"$ {cmd[:160]} -> exit {rc}")
    if show and out.strip():
        say(out[-show:])
    return rc, out

tarfile.open(fileobj=io.BytesIO(base64.b64decode(PAYLOAD)), mode="r:gz").extractall(W)

sh("nvidia-smi -L; df -h /tmp | tail -1")
sh("apt-get update -qq >/dev/null 2>&1; apt-get install -y -qq libvulkan1 vulkan-tools libx11-6 libxext6 libegl1 libgl1 xvfb >/dev/null 2>&1; echo $?")
REG = "https://ghcr.io"
REPO = "epicgames/unreal-engine"

def bearer():
    basic = base64.b64encode(f"{USER}:{TOKEN}".encode()).decode()
    req = urllib.request.Request(f"{REG}/token?service=ghcr.io&scope=repository:{REPO}:pull", headers={"Authorization": "Basic " + basic})
    return json.load(urllib.request.urlopen(req, timeout=60))["token"]

def manifest(ref):
    accept = ",".join(["application/vnd.oci.image.index.v1+json", "application/vnd.oci.image.manifest.v1+json",
                       "application/vnd.docker.distribution.manifest.list.v2+json", "application/vnd.docker.distribution.manifest.v2+json"])
    req = urllib.request.Request(f"{REG}/v2/{REPO}/manifests/{ref}", headers={"Authorization": "Bearer " + bearer(), "Accept": accept})
    return json.load(urllib.request.urlopen(req, timeout=60))

def fetch(layer):
    """Download one layer, resuming after dropped connections, and verify its checksum."""
    path = "/tmp/layer.bin"
    if os.path.exists(path): os.remove(path)
    for attempt in range(1, 31):
        with open("/tmp/hdr", "w") as h: h.write("Authorization: Bearer " + bearer() + "\n")
        p = subprocess.run(["curl", "-sS", "-fL", "--http1.1", "-C", "-", "--speed-limit", "100000", "--speed-time", "60",
                            "-H", "@/tmp/hdr", "-o", path, f"{REG}/v2/{REPO}/blobs/{layer['digest']}"], capture_output=True, text=True)
        size = os.path.getsize(path) if os.path.exists(path) else 0
        if size >= layer["size"]: break
        say(f"retry {attempt} at {size >> 20} MB: {p.stderr.strip()[-150:]}")
        time.sleep(min(5 * attempt, 30))
    rc, out = sh(f"sha256sum {path}", show=0)
    if out.split()[0] != layer["digest"].split(":")[1]: raise SystemExit("layer download failed")
    return path

m = manifest(TAG)
if "manifests" in m:
    m = manifest(next(x["digest"] for x in m["manifests"] if x.get("platform", {}).get("architecture") == "amd64"))
say(len(m["layers"]), "layers,", sum(l["size"] for l in m["layers"]) >> 30, "GB compressed")
os.makedirs("/tmp/ue/UnrealEngine", exist_ok=True)
rc = 0
for i, layer in enumerate(m["layers"]):
    say(f"layer {i+1}/{len(m['layers'])}: {layer['size'] >> 20} MB")
    path = fetch(layer)
    r, out = sh(f"tar -xf {path} -C /tmp/ue/UnrealEngine --strip-components=3 --wildcards 'home/ue4/UnrealEngine/*'", timeout=3600, show=0)
    if r and "home/ue4/UnrealEngine/*: Not found in archive" not in out:
        rc = r; say(out[-800:]); break
    os.remove(path)
os.remove("/tmp/hdr")
sh("du -sh /tmp/ue; df -h /tmp | tail -1", timeout=900)
ED = f"{UE}/Engine/Binaries/Linux/UnrealEditor"
if rc or not os.path.exists(ED): raise SystemExit("engine download failed")

# Unreal refuses to run as root.
sh("id ue4 >/dev/null 2>&1 || useradd -m ue4")
sh(f"chown -R ue4 /tmp/ue {W}", timeout=1200)
json.dump({"file_format_version": "1.0.0", "ICD": {"library_path": f"{NV}/libEGL_nvidia.so.0", "api_version": "1.3.0"}}, open("/tmp/nv.json", "w"))
os.chmod("/tmp/nv.json", 0o644)
os.makedirs(f"{W}/ddc", exist_ok=True); shutil.chown(f"{W}/ddc", "ue4")
ENV = (f"env HOME=/home/ue4 XDG_RUNTIME_DIR=/tmp LD_LIBRARY_PATH={NV} VK_ICD_FILENAMES=/tmp/nv.json "
       f"VK_DRIVER_FILES=/tmp/nv.json UE-LocalDataCachePath={W}/ddc")
AS = f"runuser -u ue4 -- {ENV}"
sh(f"{AS} vulkaninfo --summary 2>&1 | grep -E 'deviceName|apiVersion' | head -4")
sh(f"LD_LIBRARY_PATH={NV} ldd {ED} | grep 'not found' | head; true")
PROJ = f"{W}/project"
FLAGS = "-unattended -nosplash -NoSound -stdout -FullStdOutLogOutput"

sh(f"{AS} {ED}-Cmd {PROJ}/Scene.uproject -run=pythonscript -script={W}/scripts/scene.py -nullrhi {FLAGS} > {OUT}/scene_build.log 2>&1", timeout=2400)
sh(f"grep -E 'SCENE:|Traceback|LogPython: Error|Fatal' {OUT}/scene_build.log | cut -c1-220 | tail -25; true")

def render(name, limit, extra=""):
    shots = f"{PROJ}/Saved/Screenshots"
    shutil.rmtree(shots, ignore_errors=True)
    log = f"{OUT}/{name}.log"
    cmd = (f"exec {AS} {ED} {PROJ}/Scene.uproject -game -vulkan -sm6 -RenderOffscreen {extra} -ForceRes -ResX=1920 -ResY=1080 {FLAGS} "
           f"-ExecCmds='r.HighResScreenshotDelay 300,HighResShot 1920x1080' > {log} 2>&1")
    p = subprocess.Popen(["bash", "-c", cmd]); start = time.time(); beat = 0
    while p.poll() is None and time.time() - start < limit:
        if glob.glob(f"{shots}/**/*.png", recursive=True):
            time.sleep(20); break
        time.sleep(10); beat += 1
        if beat % 30 == 0: say("rendering...", os.path.getsize(log), "bytes of log")
    sh("pkill -TERM -u ue4; sleep 10; pkill -KILL -u ue4; true", show=0)
    got = glob.glob(f"{shots}/**/*.png", recursive=True)
    if got: shutil.copy(got[0], f"{OUT}/{name}.png")
    say(name, "screenshot" if got else "NO screenshot", f"after {int(time.time()-start)}s")
    sh(f"grep -a -B1 -A14 -m1 'Active GPU breadcrumbs' {log} | cut -c1-160; true", show=2000)
    sh(f"grep -aE 'LogVulkanRHI|Feature ?Level|SM6|Nanite|Lumen|Fatal error|Assertion|Caught signal' {log} | cut -c1-200 | head -40; true", show=4000)
    sh(f"grep -a -A30 -m1 'Fatal error' {log} | cut -c1-200; tail -8 {log} | cut -c1-200", show=4000)
    return bool(got)

# Three experiments against the VK_ERROR_DEVICE_LOST crash, in one session so the download and shaders are reused.
# Every one runs, so we learn which setting matters.
NOASYNC = "r.RDG.AsyncCompute=0,r.Vulkan.AllowAsyncCompute=0"
render("sm6_noasync", 2700, f"-dpcvars={NOASYNC}")                      # Nanite + Lumen, no async compute
render("sm6_nonanite", 2400, f"-dpcvars={NOASYNC},r.Nanite=0")          # Lumen without Nanite
os.makedirs(f"{PROJ}/Config/Linux", exist_ok=True)
open(f"{PROJ}/Config/Linux/LinuxEngine.ini", "w").write("[SF_VULKAN_SM6]\nBindlessResources=Disabled\nBindlessSamplers=Disabled\n")
sh(f"chown -R ue4 {PROJ}/Config")
render("sm6_nobindless", 2400, f"-dpcvars={NOASYNC}")                   # Nanite + Lumen, no bindless
shutil.rmtree(f"{W}/ddc", ignore_errors=True)
say("done")
