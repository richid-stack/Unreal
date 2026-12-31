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
  timeout 6000 xvfb-run -a -s "-screen 0 1280x720x24" $ED/Unity -batchmode -quit -force-vulkan ${TARGET:+-buildTarget $TARGET} -projectPath /work/${PROJECT:-unity} -executeMethod "$2" -logFile /out/$1.log
  echo "$1 exit: $? $(date -u +%T)"
  grep -aE "SHOT |Shader error|error CS|Exception|Caught fatal|SIGSEGV|Vulkan.*(fail|rror)|Unsupported|not supported" /out/$1.log | grep -v "^ *at " | awk '!s[$0]++' | redact | head -90
  grep -aE "^LEG " /out/$1.log | awk '!s[$0]++'
}
run setup ${SETUP:-Shot.Setup}
run render ${METHOD:-Street.Render}
echo "== setting logs"; grep -a "SHOT setting" /out/setup.log | head
F=$(find /work/${PROJECT:-unity}/Library/PackageCache -name SurfaceCacheGIRendererFeature.cs 2>/dev/null | head -1); [ -n "$F" ] && grep -a -A18 "bool CheckMeshBufferTargetStatus" "$F" | sed 's/^/SRC /'
echo "== surface cache messages"; grep -aiE "surface ?cache" /out/render.log | grep -vE "SHOT|^ *at |Start importing" | awk '!s[$0]++' | head -20 | cut -c1-250
ls /out/*.png >/dev/null 2>&1 || { echo "== render log tail"; tail -40 /out/render.log | redact | cut -c1-220; }
echo "== licensing client return options"
"$LC" --help 2>&1 | grep -iE "return|deactiv" | redact
"$LC" --return-ulf 2>&1 | redact | tail -2
chmod -R a+rwX /out /work/${PROJECT:-unity}
