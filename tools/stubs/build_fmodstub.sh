#!/bin/bash
set -e
D=$(cd "$(dirname "$0")" && pwd); W=/root/ci/stubs/fmodstub; mkdir -p $W
X=/opt/x-tools/aarch64-unknown-linux-gnu/bin/aarch64-unknown-linux-gnu-
python3 $D/stubgen.py /root/ci/fmodstudio_syms.txt $D/fmodstudio_overrides.c aarch64 $W/studio.S | cut -c1-60
python3 $D/stubgen.py /root/ci/fmod_syms.txt $D/fmod_overrides.c aarch64 $W/core.S | cut -c1-60
${X}gcc --sysroot=/opt/tl-sysroot -O2 -shared -fPIC -Wl,-soname,libfmod.so.13 -o $W/libfmod.so.13 $D/fmod_overrides.c $W/core.S
${X}gcc --sysroot=/opt/tl-sysroot -O2 -shared -fPIC -Wl,-soname,libfmodstudio.so.13 -o $W/libfmodstudio.so.13 $D/fmodstudio_overrides.c $W/studio.S
ls -la $W/*.so.13
