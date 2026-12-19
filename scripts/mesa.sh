#!/bin/bash
# Build a recent Mesa (lavapipe software Vulkan) inside the Unreal container, cache it, then run scene.sh with it.
MESA_VER=${MESA_VER:-25.0.7}
M=/work/mesa
mkdir -p $M
echo "### cache dir contents:"; ls -la $M 2>&1 | head; find $M -name 'libvulkan_lvp.so' 2>/dev/null
if [ -f "$M/icd.json" ] && find "$M/prefix" -name 'libvulkan_lvp.so' 2>/dev/null | grep -q .; then
  echo "### Mesa already built (cache hit)"; cat $M/icd.json
  apt-get update -qq >/dev/null 2>&1; DEBIAN_FRONTEND=noninteractive apt-get install -y -qq mesa-vulkan-drivers vulkan-tools libdrm2 libelf1 libzstd1 zlib1g libexpat1 >/dev/null 2>&1
  LIBF=$(find $M/prefix -name libvulkan_lvp.so | head -1); echo "ldd missing:"; ldd "$LIBF" | grep "not found" || echo "(none)"
else
  echo "### building Mesa $MESA_VER"
  apt-get update -qq >/dev/null 2>&1
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq build-essential ninja-build pkg-config bison flex llvm-15-dev libclang-15-dev zlib1g-dev libexpat1-dev libzstd-dev libelf-dev libdrm-dev python3-pip python3-mako python3-yaml wget xz-utils ca-certificates cmake glslang-tools python3-ply libvulkan-dev spirv-tools >/dev/null 2>&1
  pip3 install -q --upgrade meson packaging pyyaml mako 2>&1 | tail -2
  cd /opt && for v in $MESA_VER 24.3.4; do
    wget -q https://archive.mesa3d.org/mesa-$v.tar.xz && { MESA_VER=$v; break; }
  done
  tar xf mesa-$MESA_VER.tar.xz && cd mesa-$MESA_VER
  echo "using mesa $MESA_VER"
  meson setup build --prefix=$M/prefix -Dbuildtype=release -Dgallium-drivers=llvmpipe -Dvulkan-drivers=swrast \
    -Dllvm=enabled -Dshared-llvm=enabled -Dplatforms= -Dglx=disabled -Dgbm=disabled -Degl=disabled -Dgles1=disabled -Dgles2=disabled \
    -Dopengl=false -Dvulkan-layers= -Dtools= -Dvideo-codecs= -Dlibunwind=disabled -Dlmsensors=disabled -Dvalgrind=disabled \
    -Dxmlconfig=disabled -Dllvm-orcjit=false 2>&1 | tail -25
  ninja -C build -j4 2>&1 | tail -5
  ninja -C build install 2>&1 | tail -3
  LIB=$(find $M/prefix -name 'libvulkan_lvp.so' | head -1)
  echo "lvp lib: $LIB"
  [ -n "$LIB" ] && echo "{ \"file_format_version\": \"1.0.0\", \"ICD\": { \"library_path\": \"$LIB\", \"api_version\": \"1.4.0\" } }" > $M/icd.json
  chmod -R a+rX $M
fi
echo "### new lavapipe:"
VK_ICD_FILENAMES=$M/icd.json VK_DRIVER_FILES=$M/icd.json vulkaninfo --summary 2>&1 | grep -E 'deviceName|apiVersion|driverInfo' | head -4
exec bash /work/scripts/${NEXT:-scene.sh}
