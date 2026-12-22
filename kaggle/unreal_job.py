"""Runs on a Kaggle T4: fetch Unreal from ghcr.io, build the test scene, render it with NVIDIA Vulkan (SM6).
The workflow fills in TOKEN and PAYLOAD before pushing this as a PRIVATE kernel. Never print TOKEN."""
import base64, io, json, os, shutil, subprocess, tarfile, time, glob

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
sh("cd /tmp && curl -fsSL https://github.com/google/go-containerregistry/releases/latest/download/go-containerregistry_Linux_x86_64.tar.gz | tar xz crane && ./crane version")
rc, _ = sh(f"/tmp/crane auth login ghcr.io -u {USER} --password-stdin", stdin=TOKEN, show=300)
if rc: raise SystemExit("ghcr login failed")
os.makedirs("/tmp/ue", exist_ok=True)
rc, _ = sh(f"/tmp/crane export ghcr.io/epicgames/unreal-engine:{TAG} - | tar -x -C /tmp/ue --strip-components=2 home/ue4/UnrealEngine", timeout=4500)
sh("rm -rf /root/.docker; du -sh /tmp/ue; df -h /tmp | tail -1", timeout=900)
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

def render(name, limit):
    shots = f"{PROJ}/Saved/Screenshots"
    shutil.rmtree(shots, ignore_errors=True)
    log = f"{OUT}/{name}.log"
    cmd = (f"exec {AS} {ED} {PROJ}/Scene.uproject -game -vulkan -sm6 -RenderOffscreen -ForceRes -ResX=1920 -ResY=1080 {FLAGS} "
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
    sh(f"grep -aE 'LogVulkanRHI|Feature ?Level|SM6|Nanite|Lumen|Fatal error|Assertion|Caught signal' {log} | cut -c1-200 | head -40; true", show=4000)
    sh(f"grep -a -A30 -m1 'Fatal error' {log} | cut -c1-200; tail -8 {log} | cut -c1-200", show=4000)

render("unreal_sm6", 5400)
shutil.rmtree(f"{W}/ddc", ignore_errors=True)
say("done")
