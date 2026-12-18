#!/bin/bash
UE=/home/ue4/UnrealEngine
V=$UE/Engine/Source/Runtime/VulkanRHI
echo "### files"; ls $V/Private | head -80; ls $UE/Engine/Source/Runtime/VulkanRHI/Private/Linux 2>/dev/null
echo "### grep criteria"
grep -rn "meet all the criteria" $V 2>/dev/null | head
F=$(grep -rln "meet all the criteria" $V 2>/dev/null | head -1)
echo "FILE: $F"
if [ -n "$F" ]; then
  L=$(grep -n "meet all the criteria" "$F" | head -1 | cut -d: -f1)
  S=$((L-170)); [ $S -lt 1 ] && S=1
  echo "### lines $S-$((L+25))"
  sed -n "${S},$((L+25))p" "$F"
fi
echo "### CPU / software device handling"
grep -rnE "DEVICE_TYPE_CPU|AllowSoftware|bAllowCPU|lavapipe|llvmpipe|SkipProfile|IgnoreProfile" $V 2>/dev/null | head -30
echo "### can UBT rebuild VulkanRHI?"
ls $UE/Engine/Build 2>/dev/null | head; ls $UE/Engine/Binaries/DotNET/UnrealBuildTool 2>/dev/null | head -5
ls $V/*.Build.cs 2>/dev/null; cat $UE/Engine/Build/InstalledBuild.txt 2>/dev/null | head -3
