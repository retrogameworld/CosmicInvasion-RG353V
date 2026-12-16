#!/bin/bash
# LLVM AOT for the RG353V (runs on an x86 Linux PC: PortMaster's aarch64 Mono 6.12 under qemu-user).
# Output: $OUT/<assembly>.so for the game's assemblies (next to them in gamedata/) and
#         $OUT/bcl/<assembly>.so for the runtime's own libraries (launcher: --aot-path=gamedata/aot).
# Never use "full" for an assembly (AOT_FULL): Mono then refuses the image ("unusable: compiled with --aot=full") and JITs it all.
# The images belong to these exact assemblies: rebuild whenever a patched DLL changes.
M=/root/ci/monort/root; SRC=${1:-/root/ci/pkg/cosmicinvasion/gamedata}; OUT=${2:-/root/ci/aotout}
export QEMU_LD_PREFIX=/opt/tl-sysroot LD_LIBRARY_PATH=$M/lib PATH=$M/bin:$PATH  # its own aarch64 as/ld
rm -rf $OUT; mkdir -p $OUT/work $OUT/bcl
cp $SRC/*.dll $SRC/Game.exe $OUT/work/
BCL=$M/lib/mono/4.5
job() { # $1 = assembly path, $2 = output .so
  local log=$OUT/$(basename $1).log
  local extra=""; case " ${AOT_FULL:-} " in *" $(basename $1) "*) extra="full,";; esac   # AOT_FULL="Game.exe ParisEngine.dll": also compile the generic code they use
  ( cd $(dirname $1) && MONO_PATH=$OUT/work nice -n 10 $M/bin/mono --aot=${extra}llvm,llvm-path=$M/bin/,outfile=$2 -O=all $1 > $log 2>&1; echo "$(basename $1) rc=$? $(grep -c 'LLVM failed' $log) llvm-failed" )
}
for a in Game.exe ParisEngine.dll FNA.dll ParisSerializers.dll Newtonsoft.Json.dll NLog.dll Steamworks.NET.dll CiHelpers.dll Ionic.Zlib.dll NVorbis.dll; do
  job $OUT/work/$a $OUT/$a.so &
done
mkdir -p $OUT/bclwork; for b in mscorlib System System.Core System.Xml System.Numerics System.Runtime.Serialization; do cp $BCL/$b.dll $OUT/bclwork/; done
for b in mscorlib System System.Core System.Xml System.Numerics System.Runtime.Serialization; do
  job $OUT/bclwork/$b.dll $OUT/bcl/$b.dll.so &
done
wait
ls -la $OUT/*.so $OUT/bcl/*.so
