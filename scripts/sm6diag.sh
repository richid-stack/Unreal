#!/bin/bash
# Why does Unreal reject SM6 on the new lavapipe? Read UE's log, then run UE's own profile check with debug messages.
UE=/home/ue4/UnrealEngine
ED=$UE/Engine/Binaries/Linux/UnrealEditor
OUT=/work/out; PROJ=/work/project; M=/work/mesa
mkdir -p $OUT; chmod -R a+rwx $OUT $PROJ
apt-get update -qq >/dev/null 2>&1
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools xvfb libvulkan1 libvulkan-dev g++ libdrm2 libelf1 >/dev/null 2>&1
export VK_ICD_FILENAMES=$M/icd.json VK_DRIVER_FILES=$M/icd.json
echo "### launching UE with -sm6 only (log tail)"
runuser -u ue4 -- env VK_ICD_FILENAMES=$M/icd.json VK_DRIVER_FILES=$M/icd.json timeout 120 xvfb-run -a "$ED" $PROJ/Scene.uproject /Engine/Maps/Entry \
  -game -vulkan -sm6 -AllowCPUDevices -RenderOffscreen -NoSound -nosplash -unattended -stdout -FullStdOutLogOutput \
  -LogCmds="LogVulkanRHI Verbose, LogRHI Verbose" > $OUT/sm6.log 2>&1
grep -aE "Vulkan|RHI|SM6|SM5|profile|Profile|criteria|extension|Skipping|Using|Selected|device" $OUT/sm6.log | grep -avE "Set CVar|LogConfig|LogPluginManager|LogTargetPlatformManager" | awk '!s[$0]++' | head -60 | cut -c1-240

HDR=$(find $UE/Engine/Source/ThirdParty/Vulkan/profiles -name vulkan_profiles_ue.h | head -1)
INC=$(dirname $(find $UE/Engine/Source/ThirdParty/Vulkan/Include -name vulkan_core.h | head -1))
echo; echo "### profiles header debug hooks:"; grep -n "VP_DEBUG\|VP_USE_OBJECT\|define VP_UE_VULKAN_SM6" $HDR | head -12
cat > /tmp/t.cpp <<CPP
#include <cstdio>
#include <vector>
#define VP_DEBUG_MESSAGE_CALLBACK(msg) fprintf(stderr, "VP: %s\n", msg)
#include <vulkan/vulkan.h>
#include "$HDR"
int main(){
  VkInstanceCreateInfo ci{VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO};
  VkApplicationInfo ai{VK_STRUCTURE_TYPE_APPLICATION_INFO}; ai.apiVersion=VK_API_VERSION_1_3; ci.pApplicationInfo=&ai;
  VkInstance inst; if(vkCreateInstance(&ci,nullptr,&inst)!=VK_SUCCESS){puts("no instance");return 1;}
  uint32_t n=0; vkEnumeratePhysicalDevices(inst,&n,nullptr); std::vector<VkPhysicalDevice> d(n); vkEnumeratePhysicalDevices(inst,&n,d.data());
  printf("devices: %u\n",n);
  VpProfileProperties profs[3]={{VP_UE_VULKAN_SM5_NAME,VP_UE_VULKAN_SM5_SPEC_VERSION},{VP_UE_VULKAN_SM6_NAME,VP_UE_VULKAN_SM6_SPEC_VERSION},{VP_UE_VULKAN_SM6_RT_NAME,VP_UE_VULKAN_SM6_RT_SPEC_VERSION}};
  for(auto p:d) for(auto&pr:profs){ VkBool32 ok=VK_FALSE; VkResult r=vpGetPhysicalDeviceProfileSupport(inst,p,&pr,&ok); printf("%s -> result %d supported %d\n",pr.profileName,(int)r,(int)ok);}
  return 0;}
CPP
echo; echo "### compile and run profile check"
g++ -std=c++17 -I"$INC" /tmp/t.cpp -o /tmp/t -lvulkan 2>&1 | head -15
/tmp/t 2>&1 | head -40
