#!/bin/bash
# Compare what Unreal's Vulkan profiles REQUIRE with what the software Vulkan drivers PROVIDE.
UE=/home/ue4/UnrealEngine
OUT=/work/out; mkdir -p "$OUT"; chmod a+rwx "$OUT"
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools python3 wget ca-certificates >/dev/null 2>&1

HDR=$(find "$UE/Engine/Source/ThirdParty/Vulkan/profiles" -name 'vulkan_profiles_ue.h' | head -1)
CORE=$(find "$UE/Engine/Source/ThirdParty/Vulkan/Include" -name vulkan_core.h | head -1)
echo "header: $HDR  ($(wc -l < "$HDR") lines)"
echo "core:   $CORE"
grep -nE 'namespace VP_UE|define VP_UE_VULKAN_[A-Z0-9_]+_NAME' "$HDR" | head -30

# swiftshader
mkdir -p /opt/chrome && cd /opt/chrome
wget -q -O chrome.deb https://dl.google.com/linux/direct/google-chrome-stable_current_amd64.deb && dpkg -x chrome.deb x
SW=$(find /opt/chrome/x -name 'libvk_swiftshader.so' | head -1)
cat > /opt/chrome/sw.json <<EOF
{ "file_format_version": "1.0.0", "ICD": { "library_path": "$SW", "api_version": "1.3.0" } }
EOF

vulkaninfo > /opt/lavapipe.txt 2>/dev/null
VK_ICD_FILENAMES=/opt/chrome/sw.json vulkaninfo > /opt/swiftshader.txt 2>/dev/null
wc -l /opt/lavapipe.txt /opt/swiftshader.txt

cat > /opt/cmp.py <<'EOF'
import re,sys
hdr=open(sys.argv[1],errors='ignore').read()
core=open(sys.argv[2],errors='ignore').read()
extname=dict(re.findall(r'#define\s+(VK_\w+_EXTENSION_NAME)\s+"([^"]+)"',core))
profiles=re.split(r'(?=namespace\s+VP_UE_VULKAN_)',hdr)
for prof in ['SM5','ES3_1_ANDROID','SM5_ANDROID']:
    body=''.join(p for p in profiles if p.startswith('namespace VP_UE_VULKAN_%s {'%prof) or p.startswith('namespace VP_UE_VULKAN_%s{'%prof))
    if not body:
        print('profile',prof,'not found'); continue
    req_ext={extname.get(m,m) for m in re.findall(r'(VK_\w+_EXTENSION_NAME)',body)}
    req_feat=set(re.findall(r'\b(\w+)\s*=\s*VK_TRUE',body))
    print('\n##### profile',prof,'| required extensions:',len(req_ext),'| required features:',len(req_feat))
    for name in ['lavapipe','swiftshader']:
        txt=open('/opt/%s.txt'%name,errors='ignore').read()
        have_ext=set(re.findall(r'\b(VK_\w+)\s*:\s*extension revision',txt))
        false_feat=set(re.findall(r'^\s+(\w+)\s*=\s*false',txt,re.M))
        true_feat=set(re.findall(r'^\s+(\w+)\s*=\s*true',txt,re.M))
        miss_ext=sorted(e for e in req_ext if e not in have_ext)
        miss_feat=sorted(f for f in req_feat if f in false_feat or f not in true_feat)
        print('--',name,'missing extensions (%d):'%len(miss_ext),miss_ext)
        print('--',name,'missing features (%d):'%len(miss_feat),miss_feat)
EOF
python3 /opt/cmp.py "$HDR" "$CORE"

echo; echo "### why did the kisak PPA not upgrade Mesa?"
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq software-properties-common gnupg >/dev/null 2>&1
add-apt-repository -y ppa:kisak/kisak-mesa 2>&1 | tail -5
apt-get update 2>&1 | grep -iE 'kisak|err|fail' | head -5
apt-cache policy mesa-vulkan-drivers | head -8
