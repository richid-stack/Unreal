#!/bin/bash
# Inside unityci/editor: activate, set up HDRP, render one frame on software Vulkan.
set -u
ED=/opt/unity/Editor
LC=$(find $ED -type f -name Unity.Licensing.Client | head -1)
redact() { sed -uE 's/[A-Z0-9]{2}(-[A-Z0-9]{4}){5}/SERIAL-REDACTED/g; s/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/EMAIL-REDACTED/g; s/Seat ID: .*/Seat ID: REDACTED/'; }
apt-get update -qq >/dev/null 2>&1
apt-get install -y -qq xvfb xauth libvulkan1 mesa-vulkan-drivers vulkan-tools >/dev/null 2>&1 || echo "apt install failed"
apt-get install -y -qq gcc libc6-dev libvulkan-dev >/dev/null 2>&1 || echo "apt dev install failed"
mkdir -p /tmp/vkl && gcc -shared -fPIC -O2 -o /tmp/vkl/libfakegpu.so /work/unity/vklayer/layer.c && cp /work/unity/vklayer/fakegpu.json /tmp/vkl/
export VK_LAYER_PATH=/tmp/vkl VK_INSTANCE_LAYERS=VK_LAYER_fakegpu
vulkaninfo --summary 2>/dev/null | grep deviceType
vulkaninfo --summary 2>/dev/null | grep -E "deviceName|driverInfo|apiVersion"
"$LC" --activate-all --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" --include-personal 2>&1 | redact | tail -6
unset UNITY_EMAIL UNITY_PASSWORD
run() { # name method
  echo "== $1 $(date -u +%T)"
  timeout 3600 xvfb-run -a -s "-screen 0 1280x720x24" $ED/Unity -batchmode -quit -force-vulkan -projectPath /work/unity -executeMethod "$2" -logFile /out/$1.log
  echo "$1 exit: $? $(date -u +%T)"
  grep -aE "SHOT |error CS|Exception|Caught fatal|SIGSEGV|Vulkan.*(fail|rror)|Unsupported|not supported" /out/$1.log | grep -v "^ *at " | awk '!s[$0]++' | redact | head -30
}
run setup Shot.Setup
run render Shot.Render
echo "== graphics init"
grep -a "SHOT " /out/render.log | head -30 | cut -c1-200
grep -aiE "Vulkan PhysicalDevice|Selected|Renderer|Shader.*(not supported|unsupported|error)|Compute|Exception|NullReference|rror:|HDRP|High Definition|requires|Unsupported" /out/render.log | grep -vE "Start importing|^ *at |extensions: name|Loaded instance|All subshaders|cs:[0-9]+" | awk '!s[$0]++' | head -60 | cut -c1-240
echo "== vulkan init"; awk '/Forcing GfxDevice/{f=1} /GLX Extensions|OpenGL Core|Renderer: /{if(f){print;exit}} f' /out/render.log | grep -vE "extensions: name|Loaded (instance|device) function" | head -60 | cut -c1-200
echo "== counts"; grep -ac "All subshaders removed" /out/setup.log /out/render.log
[ -f /out/unity_hdrp.png ] || { echo "== render log tail"; tail -40 /out/render.log | redact | cut -c1-220; }
echo "== licensing client return options"
"$LC" --help 2>&1 | grep -iE "return|deactiv" | redact
"$LC" --return-ulf 2>&1 | redact | tail -2
chmod -R a+rwX /out /work/unity
