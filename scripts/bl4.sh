#!/bin/bash
E=/home/ue4/UnrealEngine/Engine
echo "### DetermineBindlessConfiguration"; grep -n "DetermineBindlessConfiguration" -B2 -A45 $E/Source/Runtime/RHI/Private/RHI.cpp | sed -n 1,90p
echo "### BaseLinuxEngine.ini 1-30"; sed -n 1,30p $E/Config/Linux/BaseLinuxEngine.ini
echo "### other ini mentions"; grep -rn "BindlessResources\|rhi.Bindless" $E/Config --include=*.ini | head
