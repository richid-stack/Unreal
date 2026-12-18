#!/bin/bash
# Does Lumen / Nanite do anything on the SM5 path? Renders variants and prints non-CVar log lines about them.
UE=/home/ue4/UnrealEngine
ED=$UE/Engine/Binaries/Linux/UnrealEditor
EDC=$UE/Engine/Binaries/Linux/UnrealEditor-Cmd
OUT=/work/out; PROJ=/work/project; DDC=/work/ddc
mkdir -p "$OUT" "$DDC"; chmod -R a+rwx "$OUT" "$DDC" "$PROJ"
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools xvfb libvulkan1 python3 >/dev/null 2>&1
ENVS=("UE-LocalDataCachePath=$DDC")
if [ -f /work/mesa/icd.json ]; then ENVS+=("VK_ICD_FILENAMES=/work/mesa/icd.json" "VK_DRIVER_FILES=/work/mesa/icd.json"); echo "using custom Mesa"; fi

runuser -u ue4 -- env "${ENVS[@]}" timeout 900 "$EDC" $PROJ/Scene.uproject -run=pythonscript -script=/work/scripts/scene.py -unattended -nullrhi -nosplash -stdout -FullStdOutLogOutput > $OUT/scene_build.log 2>&1
grep -a "SCENE_OK" $OUT/scene_build.log

launch() { # NAME EXECCMDS
  local name=$1 cmds=$2
  echo; echo "=== $name  [$cmds] ==="
  rm -rf $PROJ/Saved/Screenshots; local t0=$(date +%s)
  runuser -u ue4 -- env "${ENVS[@]}" timeout 900 xvfb-run -a "$ED" $PROJ/Scene.uproject \
    -game -vulkan -AllowCPUDevices -RenderOffscreen -ForceRes -ResX=1280 -ResY=720 -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
    -ExecCmds="r.HighResScreenshotDelay 60,$cmds,HighResShot 1280x720" > "$OUT/$name.log" 2>&1 &
  local pid=$!
  while kill -0 $pid 2>/dev/null; do
    if find $PROJ/Saved/Screenshots -name '*.png' 2>/dev/null | grep -q .; then sleep 6; pkill -TERM -f "UnrealEditor $PROJ"; break; fi
    sleep 5
  done
  wait $pid 2>/dev/null
  echo "finished after $(( $(date +%s) - t0 ))s"
  echo "--- lumen/nanite/feature-level lines (not CVar sets):"
  grep -aiE "nanite|lumen|virtual shadow|feature level|shader platform|FeatureLevel|SF_VULKAN" "$OUT/$name.log" | grep -avE "Set CVar|CVar \[\[|deferred - dummy|LogDevObjectVersion|LogPluginManager|Mounting|LogConfig" | awk '!s[$0]++' | cut -c1-200 | head -25
  find $PROJ/Saved -iname '*.png' 2>/dev/null | head -1 | while read f; do cp "$f" "$OUT/$name.png"; echo "got screenshot"; done
}

launch 40_baseline "r.Nanite.Visualize Off"
launch 41_no_gi "ShowFlag.GlobalIllumination 0"
launch 42_nanite_vis "r.Nanite.Visualize Triangles"
chmod -R a+rwX "$OUT" "$DDC"
echo "### done"
