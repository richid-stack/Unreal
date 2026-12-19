#!/bin/bash
V=/home/ue4/UnrealEngine/Engine/Source/Runtime/VulkanRHI
echo "### descriptor buffer / bindless usage in VulkanRHI"
grep -rnE "DESCRIPTOR_BUFFER_BIT|DescriptorBuffer|bUseDescriptorBuffer|BindlessResources|Bindless.*Mode" $V 2>/dev/null | grep -v "^.*//" | head -40 | cut -c1-220
echo "### CVars"
grep -rnE "TEXT\(\"r\.(Vulkan\.)?Bindless[^\"]*\"" /home/ue4/UnrealEngine/Engine/Source/Runtime 2>/dev/null | head -12 | cut -c1-240
echo "### where layout set to null for compute"
grep -rnE "VK_NULL_HANDLE" $V/Private/VulkanPipeline.cpp 2>/dev/null | head -20 | cut -c1-200
grep -rnE "Layout *= *VK_NULL_HANDLE|\.layout *= *VK_NULL_HANDLE|bindless.*layout" -i $V/Private/*.cpp 2>/dev/null | head -20 | cut -c1-220
