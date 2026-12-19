#!/bin/bash
F=/home/ue4/UnrealEngine/Engine/Source/Runtime/VulkanRHI/Private/VulkanPipeline.cpp
echo "### 2290-2340"; sed -n 2290,2340p $F
echo "### 1370-1395"; sed -n 1370,1395p $F
echo "### bindless flag"; grep -rnE "bUseBindless|IsBindlessEnabled|BindlessEnabled|HasEXTDescriptorBuffer" /home/ue4/UnrealEngine/Engine/Source/Runtime/VulkanRHI/Private/*.cpp | head -20 | cut -c60-230
