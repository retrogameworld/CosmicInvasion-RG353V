What the MARVEL Cosmic Invasion port ships, and under which licence
===================================================================
The port's own files (launcher, setup, patcher, CiHelpers.dll, Steam/EOS stand-ins, dlccheck/): MIT, see LICENSE in the
repository (https://github.com/retrogameworld/CosmicInvasion-RG353V; source in tools/).

Bundled third-party parts:
- libs/libSDL3.so.0              SDL 3.2.8 (zlib licence), ARM build                     SDL3-LICENSE.txt
- libs/libFNA3D.so.0             FNA3D 25.03 (zlib licence), ARM build with the port's    FNA3D-LICENSE.txt
                                 patches (tools/patches)
- libs/libFAudio.so.0            FAudio 25.03 (zlib licence), ARM build                   FAudio-LICENSE.txt
- libs/libtheorafile.so          Theorafile (zlib licence; libogg, libvorbis, libtheora:  Theorafile-LICENSE.txt
                                 BSD), ARM build
- libs/libfmod.so.13,            FMOD Engine 2.02.20 for Linux arm64, by Firelight        FMOD-LICENSE.txt
  libs/libfmodstudio.so.13       Technologies Pty Ltd (FMOD's own licence)
- gamedata/aot/*.dll.so          Mono 6.12 class library images, LLVM-compiled (MIT)      Mono-LICENSE.txt
- install/Mono.Cecil.dll         Mono.Cecil 0.11.6 (MIT)                                  Mono.Cecil-LICENSE.txt
- install/astcenc-neon           astcenc 5.3.0 by Arm (Apache 2.0), ARM build             astcenc-LICENSE.txt
- install/aot/opt, llc           Mono's LLVM (Apache 2.0 with LLVM exceptions)            LLVM-LICENSE.txt
- install/aot/as, ld, lib/       GNU binutils 2.35.2, Debian 11 arm64 build (GPL 3)       binutils-copyright.txt
                                 sources: https://snapshot.debian.org/package/binutils/2.35.2-2/

The game itself (Game.exe, ParisEngine.dll, FNA.dll, its Content and the rest) is not included: it is your own copy.
