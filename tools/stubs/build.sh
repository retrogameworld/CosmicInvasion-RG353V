#!/bin/bash
# Builds the Steam and EOS stand-ins for aarch64 (RG353V) and x86_64 (PC test rig).
set -e
D=$(cd "$(dirname "$0")" && pwd); W=/root/ci/stubs; mkdir -p $W/arm $W/x64
X=/opt/x-tools/aarch64-unknown-linux-gnu/bin/aarch64-unknown-linux-gnu-
for lib in steam eos; do
  syms=/root/ci/${lib}_syms.txt; ov=$D/${lib}_overrides.c
  [ $lib = steam ] && so=libsteam_api.so || so=libEOSSDK-Linux-Shipping.so
  python3 $D/stubgen.py $syms $ov aarch64 $W/arm/$lib.S
  python3 $D/stubgen.py $syms $ov x86_64 $W/x64/$lib.S >/dev/null
  ${X}gcc --sysroot=/opt/tl-sysroot -O2 -shared -fPIC -Wl,-soname,$so -o $W/arm/$so $ov $W/arm/$lib.S
  # public release: base game only (no DLC unlocked by the port)
  mkdir -p $W/release; ${X}gcc --sysroot=/opt/tl-sysroot -O2 -shared -fPIC -DCI_RELEASE -Wl,-soname,$so -o $W/release/$so $ov $W/arm/$lib.S
  gcc -O2 -shared -fPIC -Wl,-soname,$so -o $W/x64/$so $ov $W/x64/$lib.S
done
ls -la $W/arm $W/x64 | grep "\.so"
