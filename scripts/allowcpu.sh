#!/bin/bash
# Same as before, but with -AllowCPUDevices so Unreal accepts the software Vulkan device.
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
  local t0=$(date +%s)
  runuser -u ue4 -- env "${envs[@]}" timeout "$to" xvfb-run -a "$ED" /work/proj/Smoke.uproject /Engine/Maps/Templates/Template_Default \
    -game -AllowCPUDevices -RenderOffscreen -ForceRes -ResX=1280 -ResY=720 -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
    -ExecCmds="HighResShot 1280x720 filename=/work/out/$name.png,quit" "$@" > "$OUT/$name.log" 2>&1
  echo "exit code: $? after $(( $(date +%s) - t0 ))s"
  grep -E "Vulkan Driver|Message dialog|Fatal error|Assertion failed|LogVulkanRHI: (Warning|Error)|LogRHI: (Display|Warning|Error)|Screenshot|HighRes|Shader.*(compil|error)|LogShaderCompilers: .*(Error|Warning)|Crash|Signal" "$OUT/$name.log" | cut -c1-230 | head -30
  echo "--- last 15 log lines"; tail -15 "$OUT/$name.log" | cut -c1-230
  ls -la "$OUT"/$name*.png 2>/dev/null
  find "$UE" -name "*.png" -newer "$OUT/$name.log" -path "*Screenshots*" 2>/dev/null | head -3
  find /work/proj -name "*.png" 2>/dev/null | head -5
}

launch 10_lavapipe_sm5 1200 -- -vulkan
launch 11_swiftshader_sm5 600 VK_ICD_FILENAMES=/opt/chrome/sw.json VK_DRIVER_FILES=/opt/chrome/sw.json -- -vulkan
launch 12_lavapipe_es31 600 -- -vulkan -featurelevelES31
chmod -R a+rwX "$OUT"
echo "### done"
