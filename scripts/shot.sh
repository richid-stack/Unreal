#!/bin/bash
# Launch with software Vulkan, let the scene run, capture a delayed screenshot, exit on a timer.
UE=/home/ue4/UnrealEngine
ED=$UE/Engine/Binaries/Linux/UnrealEditor
OUT=/work/out; mkdir -p "$OUT"; chmod a+rwx "$OUT"
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools xvfb libvulkan1 wget ca-certificates >/dev/null 2>&1
mkdir -p /opt/chrome && cd /opt/chrome
wget -q -O chrome.deb https://dl.google.com/linux/direct/google-chrome-stable_current_amd64.deb && dpkg -x chrome.deb x
SW=$(find /opt/chrome/x -name 'libvk_swiftshader.so' | head -1)
echo "{ \"file_format_version\": \"1.0.0\", \"ICD\": { \"library_path\": \"$SW\", \"api_version\": \"1.3.0\" } }" > /opt/chrome/sw.json
chmod -R a+rX /opt/chrome

launch() { # NAME TIMEOUT [ENV=val ...] -- args
  local name=$1 to=$2; shift 2
  local envs=(); while [ $# -gt 0 ] && [ "$1" != "--" ]; do envs+=("$1"); shift; done; [ "$1" = "--" ] && shift
  echo; echo "=== $name (timeout ${to}s) ==="
  rm -rf /work/proj/Saved/Screenshots
  local t0=$(date +%s)
  runuser -u ue4 -- env "${envs[@]}" timeout "$to" xvfb-run -a "$ED" /work/proj/Smoke.uproject /Engine/Maps/Templates/Template_Default \
    -game -AllowCPUDevices -RenderOffscreen -ForceRes -ResX=1280 -ResY=720 -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
    -benchmark -fps=10 -seconds=45 \
    -ExecCmds="r.HighResScreenshotDelay 40,HighResShot 1280x720" "$@" > "$OUT/$name.log" 2>&1
  echo "exit code: $? after $(( $(date +%s) - t0 ))s"
  grep -E "Fatal error|Signal|Assertion|Screenshot|HighRes|Captur|\.png|LogVulkanRHI: Error" "$OUT/$name.log" | cut -c1-220 | sort -u | head -15
  find /work/proj/Saved -iname '*.png' 2>/dev/null | while read f; do cp "$f" "$OUT/${name}_$(basename "$f")"; echo "got screenshot: $f"; done
  ls -la "$OUT"/${name}_*.png 2>/dev/null
}

launch 20_swiftshader_sm5 900 VK_ICD_FILENAMES=/opt/chrome/sw.json VK_DRIVER_FILES=/opt/chrome/sw.json -- -vulkan
launch 21_lavapipe_es31 900 -- -vulkan -featurelevelES31
launch 22_lavapipe_sm5 900 -- -vulkan
chmod -R a+rwX "$OUT"
echo "### done"
