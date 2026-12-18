#!/bin/bash
UE=/home/ue4/UnrealEngine
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools wget ca-certificates >/dev/null 2>&1
HDR=$(find "$UE/Engine/Source/ThirdParty/Vulkan/profiles" -name 'vulkan_profiles_ue.h' | head -1)
echo "##### SM5 block (lines 969-1132)"; sed -n '969,1132p' "$HDR" | sed 's/^[ \t]*//' | grep -v '^$'
echo "##### SM5 block 2 (lines 2783-2851)"; sed -n '2783,2851p' "$HDR" | sed 's/^[ \t]*//' | grep -v '^$'
mkdir -p /opt/chrome && cd /opt/chrome
wget -q -O chrome.deb https://dl.google.com/linux/direct/google-chrome-stable_current_amd64.deb && dpkg -x chrome.deb x
SW=$(find /opt/chrome/x -name 'libvk_swiftshader.so' | head -1)
echo "{ \"file_format_version\": \"1.0.0\", \"ICD\": { \"library_path\": \"$SW\", \"api_version\": \"1.3.0\" } }" > /opt/chrome/sw.json
for d in lavapipe swiftshader; do
  if [ $d = swiftshader ]; then export VK_ICD_FILENAMES=/opt/chrome/sw.json; fi
  echo "##### $d: features = false"
  vulkaninfo 2>/dev/null | grep -E '^\s+\w+\s+= (false|0)$' | sed 's/^[ \t]*//;s/ *= */=/' | sort -u | tr '\n' ' '
  echo; echo "##### $d: extensions"
  vulkaninfo 2>/dev/null | grep -oE 'VK_[A-Za-z0-9_]+ *: extension revision' | sed 's/ *: .*//' | sort -u | tr '\n' ' '
  echo
done
