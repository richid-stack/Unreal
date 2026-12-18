#!/bin/bash
# Runs inside the Epic Unreal container as root. Tries several ways to get Unreal to render without a GPU.
# Every strategy is independent: a failure never stops the next one. Results go to /work/out.

OUT=/work/out
UE=/home/ue4/UnrealEngine
ED=$UE/Engine/Binaries/Linux/UnrealEditor
mkdir -p "$OUT"; chmod a+rwx "$OUT"
S="$OUT/summary.txt"; : > "$S"

say() { echo "$@" | tee -a "$S"; }

say "### setup"
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools xvfb libvulkan1 binutils wget ca-certificates software-properties-common gnupg >/dev/null 2>&1
say "mesa: $(dpkg -s mesa-vulkan-drivers 2>/dev/null | grep ^Version)"

say "### gather: vulkan profile files and cvar names"
find "$UE" \( -iname '*VP_UE*' -o -iname '*vulkan*profile*' \) 2>/dev/null | head -20 | tee -a "$S"
LIB=$(find "$UE/Engine/Binaries/Linux" -name 'libUnrealEditor-VulkanRHI.so' | head -1)
say "VulkanRHI lib: $LIB"
[ -n "$LIB" ] && strings -n 6 "$LIB" | grep -iE 'r\.Vulkan\.[A-Za-z0-9.]*(Profile|Skip|Force|Ignore|Software|Required)|VP_UE_|SkipProfile|IgnoreProfile' | sort -u | head -40 | tee -a "$S"

say "### gather: lavapipe features that matter for SM5"
vulkaninfo 2>/dev/null | grep -E 'apiVersion|deviceName|geometryShader|tessellationShader|shaderStorageImageExtendedFormats|fragmentStoresAndAtomics|vertexPipelineStoresAndAtomics|shaderFloat64|shaderInt64|multiViewport|depthClamp|samplerAnisotropy|textureCompressionBC|independentBlend|dualSrcBlend|imageCubeArray' | sort -u | tee -a "$S"

launch() { # launch NAME [env VAR=val ...] -- [extra UE args]
  local name=$1; shift
  local envs=()
  while [ $# -gt 0 ] && [ "$1" != "--" ]; do envs+=("$1"); shift; done
  [ "$1" = "--" ] && shift
  say ""; say "=== $name ==="
  runuser -u ue4 -- env "${envs[@]}" timeout 240 xvfb-run -a "$ED" /work/proj/Smoke.uproject /Engine/Maps/Templates/Template_Default \
    -game -RenderOffscreen -ForceRes -ResX=1280 -ResY=720 -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
    -ExecCmds="HighResShot 1280x720 filename=/work/out/$name.png,quit" "$@" > "$OUT/$name.log" 2>&1
  say "exit code: $?"
  grep -E "Vulkan Driver|Message dialog|Fatal error|Assertion failed|LogVulkanRHI: (Warning|Error)|LogRHI: (Display|Warning|Error): (Skipping|Using|Selected)|Found device|Profile check|criteria|missing|not supported" "$OUT/$name.log" | cut -c1-220 | head -25 | tee -a "$S"
  ls -la "$OUT"/$name*.png 2>/dev/null | tee -a "$S"
}

# 1. Baseline lavapipe, verbose, to see exactly what fails the SM5 check
launch 01_lavapipe_verbose -- -vulkan -LogCmds="LogVulkanRHI Verbose, LogRHI Verbose"

# 2. Mobile (ES3.1) feature level on Vulkan
launch 02_es31 -- -vulkan -featurelevelES31

# 3. Google SwiftShader (the software Vulkan used by Chrome)
say ""; say "### fetching SwiftShader from Chrome"
mkdir -p /opt/chrome && cd /opt/chrome
wget -q -O chrome.deb https://dl.google.com/linux/direct/google-chrome-stable_current_amd64.deb && dpkg -x chrome.deb x
SW=$(find /opt/chrome/x -name 'libvk_swiftshader.so' | head -1)
say "swiftshader: $SW"
if [ -n "$SW" ]; then
  D=$(dirname "$SW")
  cat > /opt/chrome/swiftshader_icd.json <<EOF
{ "file_format_version": "1.0.0", "ICD": { "library_path": "$SW", "api_version": "1.3.0" } }
EOF
  chmod -R a+rX /opt/chrome
  VK_ICD_FILENAMES=/opt/chrome/swiftshader_icd.json vulkaninfo --summary 2>&1 | grep -E 'deviceName|apiVersion|driverName' | tee -a "$S"
  launch 03_swiftshader VK_ICD_FILENAMES=/opt/chrome/swiftshader_icd.json VK_DRIVER_FILES=/opt/chrome/swiftshader_icd.json -- -vulkan
  launch 04_swiftshader_es31 VK_ICD_FILENAMES=/opt/chrome/swiftshader_icd.json VK_DRIVER_FILES=/opt/chrome/swiftshader_icd.json -- -vulkan -featurelevelES31
fi

# 4. Newest Mesa lavapipe from the kisak PPA
say ""; say "### upgrading Mesa (kisak PPA)"
add-apt-repository -y ppa:kisak/kisak-mesa >/dev/null 2>&1
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --only-upgrade mesa-vulkan-drivers libvulkan1 >/dev/null 2>&1
say "mesa now: $(dpkg -s mesa-vulkan-drivers 2>/dev/null | grep ^Version)"
vulkaninfo --summary 2>&1 | grep -E 'deviceName|apiVersion|driverInfo' | tee -a "$S"
launch 05_mesa_new -- -vulkan
launch 06_mesa_new_es31 -- -vulkan -featurelevelES31

# 5. OpenGL, just to see whether this build still supports it
launch 07_opengl -- -opengl4

say ""; say "### done"
chmod -R a+rwX "$OUT"
