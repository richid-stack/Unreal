#!/bin/bash
# Build a scene with Python, check SM6 feasibility, render it with software Vulkan, capture a screenshot, print crash stack.
UE=/home/ue4/UnrealEngine
ED=$UE/Engine/Binaries/Linux/UnrealEditor
EDC=$UE/Engine/Binaries/Linux/UnrealEditor-Cmd
OUT=/work/out; PROJ=/work/project; DDC=/work/ddc
mkdir -p "$OUT" "$DDC"; chmod -R a+rwx "$OUT" "$DDC" "$PROJ"
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools xvfb libvulkan1 python3 wget ca-certificates >/dev/null 2>&1
ENVS=("UE-LocalDataCachePath=$DDC")
if [ -f /work/mesa/icd.json ]; then
  echo "using custom Mesa ICD"; ENVS+=("VK_ICD_FILENAMES=/work/mesa/icd.json" "VK_DRIVER_FILES=/work/mesa/icd.json")
fi

echo "##### SM6 feasibility: required by profile vs lavapipe"
HDR=$(find "$UE/Engine/Source/ThirdParty/Vulkan/profiles" -name 'vulkan_profiles_ue.h' | head -1)
CORE=$(find "$UE/Engine/Source/ThirdParty/Vulkan/Include" -name vulkan_core.h | head -1)
env "${ENVS[@]}" vulkaninfo > /opt/lavapipe.txt 2>/dev/null
python3 - "$HDR" "$CORE" <<'PY'
import re,sys
hdr=open(sys.argv[1],errors='ignore').read(); core=open(sys.argv[2],errors='ignore').read()
extname=dict(re.findall(r'#define\s+(VK_\w+_EXTENSION_NAME)\s+"([^"]+)"',core))
txt=open('/opt/lavapipe.txt',errors='ignore').read()
have_ext=set(re.findall(r'\b(VK_\w+)\s*:\s*extension revision',txt))
true_feat=set(re.findall(r'^\s+(\w+)\s*=\s*true',txt,re.M))
for prof in ['SM5','SM6','SM6_RT']:
    m=re.search(r'namespace VP_UE_VULKAN_%s \{(.*?)\n\} // namespace VP_UE_VULKAN_%s'%(prof,prof),hdr,re.S)
    if not m: print(prof,'not found'); continue
    body=m.group(1)
    req_ext={extname.get(x,x) for x in re.findall(r'(VK_\w+_EXTENSION_NAME)',body)}
    req_feat=set(re.findall(r'\b(\w+)\s*=\s*VK_TRUE',body))
    req_feat.discard('')
    print('%s: needs %d extensions, %d features'%(prof,len(req_ext),len(req_feat)))
    print('   missing extensions:',sorted(e for e in req_ext if e not in have_ext))
    print('   missing features  :',sorted(f for f in req_feat if f not in true_feat))
PY

echo; echo "##### building scene with Python"
runuser -u ue4 -- env "${ENVS[@]}" timeout 900 "$EDC" $PROJ/Scene.uproject -run=pythonscript -script=/work/scripts/scene.py -unattended -nullrhi -nosplash -stdout -FullStdOutLogOutput > $OUT/scene_build.log 2>&1
echo "build exit: $?"
grep -E "SCENE:|Error|Traceback|AttributeError|NameError|TypeError|Exception" $OUT/scene_build.log | cut -c1-240 | head -40
ls -la $PROJ/Content $PROJ/Content/Maps 2>/dev/null

launch() { # NAME TIMEOUT -- extra args
  local name=$1 to=$2; shift 3
  echo; echo "=== $name ==="
  rm -rf $PROJ/Saved/Screenshots; local t0=$(date +%s)
  runuser -u ue4 -- env "${ENVS[@]}" timeout "$to" xvfb-run -a "$ED" $PROJ/Scene.uproject \
    -game -vulkan -AllowCPUDevices -RenderOffscreen -ForceRes -ResX=1280 -ResY=720 -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
    -ExecCmds="r.HighResScreenshotDelay 300,HighResShot 1280x720" "$@" > "$OUT/$name.log" 2>&1 &
  local pid=$!
  while kill -0 $pid 2>/dev/null; do
    if find $PROJ/Saved/Screenshots -name '*.png' 2>/dev/null | grep -q .; then sleep 8; pkill -TERM -f "UnrealEditor $PROJ" ; break; fi
    sleep 5
  done
  wait $pid 2>/dev/null
  echo "finished after $(( $(date +%s) - t0 ))s"
  grep -E "Skipping SF_|Using SF_|Selected|Lumen|Nanite|Shader Model|FeatureLevel|RHI.*(Display|Warning)" "$OUT/$name.log" | cut -c1-200 | sort -u | head -15
  echo "--- crash block"; grep -anE "Unhandled Exception|Caught signal|SIGSEGV|Assertion failed" "$OUT/$name.log" | head -3; L=$(grep -anE "Unhandled Exception|Caught signal|SIGSEGV" "$OUT/$name.log" | head -1 | cut -d: -f1); [ -n "$L" ] && sed -n "$((L-3)),$((L+40))p" "$OUT/$name.log" | cut -c1-220; echo "--- last timestamps"; grep -aoE "^\[2026[^]]*\]" "$OUT/$name.log" | tail -1; echo "--- ShaderCompileWorker count"; ls /tmp 2>/dev/null | head -0
  echo "--- shader compile tail"; grep -aE "LogShaderCompilers|ShaderCompilingManager|shaders? (left|remaining)" "$OUT/$name.log" | tail -4 | cut -c1-200
  echo "--- fatal error context"; grep -n -A45 "Fatal error" "$OUT/$name.log" | cut -c1-200 | head -60
  echo "--- lvp debug (distinct compute pipeline layouts)"; [ -f /tmp/lvpdbg.txt ] && (sed "s/handle=0x[0-9a-f]*//; s/layout=0x[0-9a-f]*/layout=PTR/" /tmp/lvpdbg.txt | sort | uniq -c | sort -rn | head -15; echo total: $(wc -l < /tmp/lvpdbg.txt); tail -3 /tmp/lvpdbg.txt) || echo "no lvpdbg file"
  find $PROJ/Saved -iname '*.png' 2>/dev/null | while read f; do cp "$f" "$OUT/${name}.png"; echo "got screenshot"; done
}

launch 30_scene_sm6 3000 -- -sm6
chmod -R a+rwX "$OUT" "$DDC"
echo "### done"
