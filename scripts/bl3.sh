#!/bin/bash
D=/home/ue4/UnrealEngine/Engine/Source/Runtime/VulkanRHI/Private
echo "### DescriptorSets.cpp 195-260"; sed -n 195,260p $D/VulkanDescriptorSets.cpp
echo "### GetPipelineLayout / bindless layout creation"
grep -nE "bBindless|UsesBindless|PipelineLayout *=|vkCreatePipelineLayout|CreatePipelineLayout" $D/VulkanDescriptorSets.cpp | head -30 | cut -c1-200
echo "### config cvars for bindless"
grep -rnE "Bindless" /home/ue4/UnrealEngine/Engine/Config/BaseEngine.ini /home/ue4/UnrealEngine/Engine/Config/Linux/*.ini 2>/dev/null | head -10
grep -rnE "BindlessResource|Bindless\.Resource" /home/ue4/UnrealEngine/Engine/Source/Runtime/RHI/Private/*.cpp /home/ue4/UnrealEngine/Engine/Source/Runtime/RHI/Public/*.h 2>/dev/null | head -8 | cut -c40-220
