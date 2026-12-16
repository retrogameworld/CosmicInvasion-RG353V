#!/bin/bash
# MARVEL Cosmic Invasion for the RG353V and other 64-bit ARM PortMaster handhelds
# (https://github.com/retrogameworld/CosmicInvasion-RG353V)
# The game's own .NET code (your Steam copy, Linux version, in cosmicinvasion/gamedata/) on PortMaster's ARM Mono,
# patched, converted and LLVM-compiled on the first start (cosmicinvasion/install/setup.sh); ARM builds of
# SDL3/FNA3D/FAudio/Theorafile, Steam/EOS stand-ins, FMOD's own aarch64 libraries.

XDG_DATA_HOME=${XDG_DATA_HOME:-$HOME/.local/share}
if [ -d "/opt/system/Tools/PortMaster/" ]; then
  controlfolder="/opt/system/Tools/PortMaster"
elif [ -d "/opt/tools/PortMaster/" ]; then
  controlfolder="/opt/tools/PortMaster"
elif [ -d "$XDG_DATA_HOME/PortMaster/" ]; then
  controlfolder="$XDG_DATA_HOME/PortMaster"
else
  controlfolder="/roms/ports/PortMaster"
fi
source $controlfolder/control.txt
[ -f "${controlfolder}/mod_${CFW_NAME}.txt" ] && source "${controlfolder}/mod_${CFW_NAME}.txt"
get_controls

GAMEDIR="${CI_GAMEDIR:-/$directory/ports/cosmicinvasion}"   # CI_GAMEDIR: test installs only
cd "$GAMEDIR/gamedata"
if [ "$CI_TS" = 1 ]; then  # test runs: time-stamp every line
  > "$GAMEDIR/log.txt" && exec > >(while IFS= read -r l; do printf '%s %s\n' "$EPOCHREALTIME" "$l"; done | tee "$GAMEDIR/log.txt") 2>&1
else
  > "$GAMEDIR/log.txt" && exec > >(tee "$GAMEDIR/log.txt") 2>&1
fi

# PortMaster's Mono 6.12 runtime (the same one TMNT: Shredder's Revenge uses)
monodir="$HOME/mono"
monofile="$controlfolder/libs/mono-6.12.0.122-aarch64.squashfs"
$ESUDO mkdir -p "$monodir"
# leftovers from a run that did not exit cleanly
for t in $(grep " $monodir/" /proc/mounts | awk '{print $2}'); do $ESUDO umount "$t"; done
$ESUDO umount "$monodir" 2>/dev/null || true
$ESUDO mount "$monofile" "$monodir"
[ -x "$monodir/bin/mono" ] || { echo "PortMaster's Mono runtime is missing: $monofile" | tee /dev/tty1; sleep 10; exit 1; }

# LLVM-compiled images of the runtime's own libraries (gamedata/aot) mounted over PortMaster's plain ones
# for this run only (the squashfs itself is not changed; unmounted at exit).
BOUND=""
for so in $([ "$CI_NOBIND" = 1 ] || ls "$GAMEDIR"/gamedata/aot/*.dll.so 2>/dev/null); do
  [ -f "$so" ] || continue
  n=$(basename "$so"); a=${n%.dll.so}
  if [ "$a" = "mscorlib" ]; then t="$monodir/lib/mono/4.5/$n"; else t=$(ls -d "$monodir"/lib/mono/gac/"$a"/*/"$n" 2>/dev/null | head -1); fi
  [ -n "$t" ] && [ -f "$t" ] && $ESUDO mount --bind "$so" "$t" && BOUND="$BOUND $t"
done

# Saves stay in the port folder: savedata/Tribute Games/MARVELCosmicInvasion
mkdir -p "$GAMEDIR/savedata"
export XDG_DATA_HOME="${CI_SAVEDIR:-$GAMEDIR/savedata}"   # CI_SAVEDIR: test copies only

export MONO_PATH="$GAMEDIR/gamedata"
export LD_LIBRARY_PATH="$GAMEDIR/libs:$monodir/lib:$LD_LIBRARY_PATH"
[ -n "$CI_LIBPRE" ] && export LD_LIBRARY_PATH="$CI_LIBPRE:$LD_LIBRARY_PATH"   # test runs only
export PATH="$monodir/bin:$PATH"
export MONO_IOMAP=all

# First start (and after a port update): check your game copy, patch, convert and compile it for the handheld.
# Stops here with a message on screen if the game is missing or another version. Full clock while it works.
if [ ! -f "$GAMEDIR/gamedata/.ci-setup" ] || [ "$(cat "$GAMEDIR/gamedata/.ci-setup")" != "$(cat "$GAMEDIR/install/setup-version")" ]; then
  SGOV=$(cat /sys/devices/system/cpu/cpu0/cpufreq/scaling_governor 2>/dev/null)
  echo performance | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_governor > /dev/null 2>&1
  GAMEDIR="$GAMEDIR" bash "$GAMEDIR/install/setup.sh"; SETUP_RC=$?
  [ -n "$SGOV" ] && echo "$SGOV" | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_governor > /dev/null 2>&1
  if [ $SETUP_RC != 0 ]; then
    for t in $BOUND; do $ESUDO umount "$t"; done; $ESUDO umount "$monodir"; sleep 1; printf "\033c" > /dev/tty1; exit 1
  fi
fi

# Rendering: FNA3D on OpenGL ES 3 (Mali-G52); ASTC/R8 texture carriers for the converted content
export FNA3D_FORCE_DRIVER=OpenGL
export FNA3D_OPENGL_FORCE_ES3=1
[ "$CI_VBO_DISCARD" = 0 ] || export FNA3D_OPENGL_FORCE_VBO_DISCARD=1
[ "$CI_TEXFORMATS_OFF" = 1 ] || export CI_TEXFORMATS=1
[ "$CI_FBOCACHE_OFF" = 1 ] || export CI_FBOCACHE=1
# render savings (CiPerf): shadows drawn directly instead of via an extra target; the empty per-frame wipe pass runs once
export CI_SHADOWS=${CI_SHADOWS:-pass} CI_SKIPWIPE=${CI_SKIPWIPE:-1}
# crowd extras: all drawn (CI_CROWD=thin hides half; it did not change the frame rate)
export CI_CROWD=${CI_CROWD:-all}
# FPS counter, top right: off; CI_FPS_OSD=1 shows it
export CI_FPS_OSD="${CI_FPS_OSD:-0}"
# 4:3: stages use a 360x270 view (fills 640x480); menus, pause, videos and cutscenes stay 16:9 letterboxed
export CI_GAMERES="${CI_GAMERES:-360x270}"
# menus 4:3: a 480x360 canvas (same size as the 16:9 layout), layout centred, backgrounds filling the screen; videos and
# cutscenes stay 16:9. CI_MENURES=0: menus 16:9 as before
[ "$CI_MENURES" = 0 ] && unset CI_MENURES || export CI_MENURES=${CI_MENURES:-480x360}
# Input: SDL gamepad only (the game's own switch to skip Steam Input)
export FNA_NUKE_STEAM_INPUT=1
export SDL_GAMECONTROLLERCONFIG="$sdl_controllerconfig"
# No controller vibration
export CI_NO_RUMBLE=1
# Sound through the system's softvol "default" device (volume keys work)
export AUDIODEV="${AUDIODEV:-default}"
[ -f "$GAMEDIR/port.env" ] && source "$GAMEDIR/port.env"

# Clocks (as the Blasphemous port): GPU and memory at full speed, CPU on demand up to CI_CPU_MAX, restored at exit.
GOV=$(cat /sys/devices/system/cpu/cpu0/cpufreq/scaling_governor 2>/dev/null)
# restore the CPU cap to the hardware maximum: on this kernel scaling_max_freq reads the heat-lowered limit
OLDMAX=$(cat /sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq 2>/dev/null)
GPUDIR=/sys/devices/platform/fde60000.gpu/devfreq/fde60000.gpu
GPUGOV=$GPUDIR/governor
DMCGOV=/sys/devices/platform/dmc/devfreq/dmc/governor
OLDGPU=$(cat $GPUGOV 2>/dev/null); OLDDMC=$(cat $DMCGOV 2>/dev/null)
restore_clocks() {
  kill $BOOSTPID 2>/dev/null; rm -f "$CI_BOOSTFILE"
  # the system defaults (shared device: never leave another port's leftover settings behind)
  echo simple_ondemand | $ESUDO tee $GPUGOV > /dev/null 2>&1
  awk '{print $1}' $GPUDIR/available_frequencies 2>/dev/null | $ESUDO tee $GPUDIR/max_freq > /dev/null 2>&1
  echo dmc_ondemand | $ESUDO tee $DMCGOV > /dev/null 2>&1
  [ -n "$GOV" ] && echo "$GOV" | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_governor > /dev/null 2>&1
  [ -n "$OLDMAX" ] && echo "$OLDMAX" | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_max_freq > /dev/null 2>&1
}
echo ${CI_GPU_GOV:-performance} | $ESUDO tee $GPUGOV > /dev/null 2>&1
# GPU capped at 400 MHz: plenty for 640x480, and the cooler chip keeps the CPU at 1.8 GHz (steady 60). CI_GPU_MAX=0: no cap
[ "${CI_GPU_MAX:-400000000}" != 0 ] && echo ${CI_GPU_MAX:-400000000} | $ESUDO tee $GPUDIR/max_freq > /dev/null 2>&1
echo ${CI_DMC_GOV:-performance} | $ESUDO tee $DMCGOV > /dev/null 2>&1
echo ${CI_CPU_GOV:-performance} | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_governor > /dev/null 2>&1   # fixed clock: ondemand dipped to 1.1-1.4 GHz mid-fight
# CPU: full clock while loading (first CI_BOOT_SECS s), then capped at 1.6 GHz for play: same frame times as 1.8 GHz
# here (memory-bound) but cooler, so the chip doesn't throttle mid-fight.
echo ${CI_CPU_BOOT:-$OLDMAX} | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_max_freq > /dev/null 2>&1
# ...and full clock again whenever the game loads or a pause/HUD menu is open (it creates $CI_BOOSTFILE then)
export CI_BOOSTFILE=/dev/shm/ci-boost-$$
( T0=$(date +%s); cur=""
  while true; do
    if [ -f "$CI_BOOSTFILE" ] || [ $(( $(date +%s) - T0 )) -lt ${CI_BOOT_SECS:-40} ]; then want=${CI_CPU_BOOT:-$OLDMAX}; else want=${CI_CPU_MAX:-1608000}; fi
    [ "$want" != "$cur" ] && { echo $want | $ESUDO tee /sys/devices/system/cpu/cpu*/cpufreq/scaling_max_freq > /dev/null 2>&1; cur=$want; }
    sleep 0.25
  done ) &
BOOSTPID=$!

# bigger stack for the main thread (and as default for new threads): CI_STACK_KB
ulimit -s ${CI_STACK_KB:-8192} 2>/dev/null

$GPTOKEYB "mono" &
# Mono: LLVM-precompiled game assemblies sit next to them (*.dll.so, *.exe.so); the runtime's own
# libraries' images are in gamedata/aot. Larger nursery + concurrent major GC against frame hitches.
export MONO_GC_PARAMS="${MONO_GC_PARAMS:-nursery-size=32m,major=marksweep-conc}"
AOTPATH="--aot-path=$GAMEDIR/gamedata/aot"; [ "$CI_NOAOTPATH" = 1 ] && AOTPATH=""
$TASKSET mono --ffast-math -O=all $AOTPATH Game.exe

restore_clocks
$ESUDO kill -9 $(pidof gptokeyb) 2>/dev/null
for t in $BOUND; do $ESUDO umount "$t"; done
$ESUDO umount "$monodir"
$ESUDO systemctl restart oga_events &
printf "\033c" > /dev/tty1

# Once, after the first game: the Ports menu entry with its picture (images/MARVEL Cosmic Invasion.png) in the
# ports folder's gamelist.xml. EmulationStation keeps its list in memory and writes it when it stops, so the entry
# is written while ES is stopped and ES is started again (a few seconds), in a job of its own outside this script.
if [ -f "$GAMEDIR/.menu-entry-todo" ] && [ -z "$CI_GAMEDIR" ]; then
  rm -f "$GAMEDIR/.menu-entry-todo"
  if command -v systemd-run >/dev/null && command -v python3 >/dev/null && systemctl cat emulationstation >/dev/null 2>&1; then
    $ESUDO systemd-run --no-block --unit=ci-menu-entry bash "$GAMEDIR/install/menu-entry.sh" "$GAMEDIR" > /dev/null 2>&1
  fi
fi
