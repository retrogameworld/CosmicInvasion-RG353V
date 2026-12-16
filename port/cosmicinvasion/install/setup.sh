#!/bin/bash
# MARVEL Cosmic Invasion port: first-start setup (run by "MARVEL Cosmic Invasion.sh" with PortMaster's Mono on the PATH).
# 1. checks your game copy in gamedata/ (Steam, Linux version: Game.exe, ParisEngine.dll, FNA.dll must be the known
#    version) and keeps the original Game.exe, ParisEngine.dll and FNA.dll in install/original/,
# 2. patches them (ci-patcher.exe: the port's changes, listed in README.md; CiHelpers.dll: the port's own code),
# 3. converts the textures for the handheld's GPU and memory (ASTC 4x4 / 8-bit palette indexes; astcenc), in place,
# 4. re-encodes the intro video to 640x360 (the system's ffmpeg, if it has Theora; otherwise the original stays),
# 5. compiles the game for the handheld with LLVM (install/aot: Mono's LLVM opt/llc, binutils as/ld).
# Done when gamedata/.ci-setup holds install/setup-version; a port version that changes the game's patch runs it again
# (your saves stay).
# Each step leaves its own mark, so a stopped setup goes on where it stopped.
G="$GAMEDIR/gamedata"; I="$GAMEDIR/install"; VER=$(cat "$I/setup-version" 2>/dev/null)   # changes only when the setup's result changes
LOG="$GAMEDIR/setup.log"
say() { echo "$*"; echo "$*" > /dev/tty1 2>/dev/null; }
fail() { say ""; say "Setup stopped: $*"; say "Details: ports/cosmicinvasion/setup.log"; sleep 12; exit 1; }
mark() { echo "$VER" > "$G/.ci-$1"; }
marked() { [ -f "$G/.ci-$1" ]; }

[ -f "$G/.ci-setup" ] && [ "$(cat "$G/.ci-setup")" = "$VER" ] && exit 0

printf "\033c" > /dev/tty1 2>/dev/null
say "MARVEL Cosmic Invasion port $(cat "$GAMEDIR/VERSION" 2>/dev/null): setting up (first start)"
say "This takes about an hour, only once. Keep the handheld plugged in."
say ""
echo "=== setup $VER $(date)" >> "$LOG"

# --- 1. the game copy
for f in Game.exe ParisEngine.dll ParisSerializers.dll Content/Videos/MCI_IntroAnimation.ogv; do
  [ -f "$G/$f" ] || fail "gamedata/$f is missing. Copy everything from your MARVEL Cosmic Invasion folder into ports/cosmicinvasion/gamedata/ (see README)."
done
for f in FNA.dll FNA.dll.config ParisEngine.dll.config; do
  [ -f "$G/$f" ] || fail "gamedata/$f is missing: it comes with the game's Linux files (Steam console: download_depot 2753970 2753972, see README)."
done
# the game's own Mono class libraries and x86 programs: PortMaster's Mono brings its own (moved to install/unused/)
mkdir -p "$I/unused"
for f in mscorlib.dll System.dll System.Core.dll System.Configuration.dll System.Data.dll System.Drawing.dll \
         System.Numerics.dll System.Runtime.Serialization.dll System.Security.dll System.ServiceModel.dll \
         System.Windows.Forms.dll System.Xml.dll System.Xml.Linq.dll Mono.Posix.dll Mono.Security.dll Accessibility.dll \
         monoconfig monomachineconfig Game Game.bin.x86_64 lib64 Launcher.exe; do
  [ -e "$G/$f" ] && mv -f "$G/$f" "$I/unused/" 2>/dev/null
done
rm -f "$G"/*.dll.so.tmp
mkdir -p "$I/original"
for f in Game.exe ParisEngine.dll FNA.dll; do
  if [ -f "$I/original/$f" ] && cmp -s "$G/$f" "$I/original/$f"; then continue; fi
  SUM=$(md5sum "$G/$f" | cut -d' ' -f1)
  if grep -q "^$SUM  $f\$" "$I/game.md5"; then
    cp "$G/$f" "$I/original/$f"           # a fresh copy of the game: it becomes the original
  elif [ -f "$I/original/$f" ] && [ -f "$G/CiHelpers.dll" ]; then
    :                                      # our patched file from an earlier setup
  else
    [ "$f" = FNA.dll ] && fail "gamedata/FNA.dll is not the Linux version this port needs (md5 $SUM): copy the Linux files on top (Steam console: download_depot 2753970 2753972, see README)."
    fail "gamedata/$f is not the version this port is made for (md5 $SUM). Use the current Steam version."
  fi
done
grep -q " Game.exe\$" "$I/game.md5" && for f in Game.exe ParisEngine.dll FNA.dll; do
  [ -f "$I/original/$f" ] || fail "no original $f (copy the game folder again)."
done

# --- 2. patch
say "1/4 Patching the game..."
rm -rf "$I/tmp"; mkdir -p "$I/tmp/in" "$I/tmp/out"
cp "$G"/*.dll "$I/tmp/in/" 2>/dev/null; cp "$I"/original/* "$I/tmp/in/"; rm -f "$I/tmp/in/CiHelpers.dll"
mono "$I/ci-patcher.exe" "$I/tmp/in" "$I/tmp/out" "$I/CiHelpers.dll" >> "$LOG" 2>&1 || fail "the patch did not apply."
for f in Game.exe ParisEngine.dll FNA.dll; do [ -s "$I/tmp/out/$f" ] || fail "the patch gave no $f."; done
cp "$I/tmp/out/Game.exe" "$I/tmp/out/ParisEngine.dll" "$I/tmp/out/FNA.dll" "$I/CiHelpers.dll" "$G/"
cp "$I/ci-warmup.txt" "$G/"
rm -f "$G"/*.so; rm -f "$G/.ci-aot"

# --- 3. textures (in place; converted files are skipped, so a stopped run goes on)
if ! marked textures; then
  say "2/4 Converting the textures for the handheld (about 20 minutes)..."
  mkdir -p "$I/tmp/tex"
  TMPDIR="$I/tmp/tex" mono "$I/ci-patcher.exe" --textures "$G/Content" "$I/astcenc-neon" 4 "${CI_ASTC_QUALITY:--medium}" 2>&1 \
    | tee -a "$LOG" | while read -r l; do case "$l" in TEX*) n=${l#TEX }; printf "\r    %s   " "$n" > /dev/tty1 2>/dev/null ;; esac; done
  echo > /dev/tty1 2>/dev/null
  tail -3 "$LOG" | grep -q "textures OK" || fail "the texture conversion stopped."
  mark textures
fi

# --- 4. intro video: 1920x1080 60 fps Theora is too heavy for the handheld; 640x360 60 fps Theora q10
V="$G/Content/Videos/MCI_IntroAnimation.ogv"
if ! marked video; then
  if command -v ffmpeg >/dev/null && ffmpeg -hide_banner -encoders 2>/dev/null | grep -q libtheora; then
    say "3/4 Re-encoding the intro video (a few minutes)..."
    ffmpeg -hide_banner -loglevel error -y -i "$V" -vf scale=640:360:flags=lanczos -r 60 -c:v libtheora -q:v 10 -c:a copy "$I/tmp/intro.ogv" >> "$LOG" 2>&1 \
      && [ -s "$I/tmp/intro.ogv" ] && mv -f "$I/tmp/intro.ogv" "$V" || say "    (kept the original video)"
  else
    say "3/4 (no ffmpeg with Theora here: the intro video stays as it is)"
  fi
  mark video
fi

# --- 5. LLVM AOT
say "4/4 Compiling the game for this handheld (about 25 minutes)..."
n=0; LIST="CiHelpers.dll Ionic.Zlib.dll NVorbis.dll NLog.dll Newtonsoft.Json.dll ParisSerializers.dll FNA.dll ParisEngine.dll Game.exe"
for a in $LIST; do
  n=$((n + 1)); say "    $n/9 $a"
  [ -f "$G/$a" ] || continue
  ( cd "$G" && PATH="$I/aot:$PATH" LD_LIBRARY_PATH="$I/aot/lib:$LD_LIBRARY_PATH" MONO_PATH="$G" \
      mono --aot=llvm,llvm-path="$I/aot/",outfile="$G/$a.so" -O=all "$a" >> "$LOG" 2>&1 ) || fail "compiling $a failed."
  [ -s "$G/$a.so" ] || fail "compiling $a gave no image."
done
mark aot
rm -rf "$I/tmp"
echo "$VER" > "$G/.ci-setup"
# the Ports menu picture: added after this first game (see the launcher's end)
[ -f "$GAMEDIR/.menu-entry" ] || touch "$GAMEDIR/.menu-entry-todo"
say ""; say "Done. Starting the game..."; sleep 2
printf "\033c" > /dev/tty1 2>/dev/null
exit 0
