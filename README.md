# MARVEL Cosmic Invasion for the RG353V (PortMaster port)

**MARVEL Cosmic Invasion** (Tribute Games), the beat 'em up, on the **Anbernic RG353V** and other 64-bit ARM Linux
handhelds, as a **PortMaster port**. It runs the game's own .NET code on PortMaster's Mono, in a 4:3 picture that
fills the handheld's screen, with the handheld's buttons, at about 60 fps.

![MARVEL Cosmic Invasion on the RG353V](images/preview.png)

**No game files are or will be included.** You need your own copy of **MARVEL Cosmic Invasion from Steam**. On the
first start the port checks your copy, patches it, converts its textures for the handheld and compiles it (about an
hour, once). Please support the developers: buy the game on Steam.

## What's new in v1.0.1 (2026-12-17)
- **Your DLC:** an optional check (`ci-dlccheck`, run once on your PC with Steam) tells the port which DLC your Steam
  account owns, and the port unlocks exactly those. See [Your DLC](#your-dlc).
- Coming from v1.0.0: unzip over it; the game is not set up again.

## What the port changes

| | The PC game | This port |
|---|---|---|
| Picture | 16:9 | **4:3 filling the screen**: stages show a 4:3 window of the action that follows the players inside each arena (the HUD fitted to it); menus and screens use the full height with their own art filling the extra space; story cutscenes and videos stay 16:9 |
| Text | | drawn evenly at the handheld's size (no uneven letters); speech bubbles wrap to the narrower view; the cutscene "hold to skip" prompt moved off the subtitles |
| Buttons | Xbox layout | the RG353V's letters: fights **Y** attack, **B** jump, **X** power attack, **A** special, **R1** dodge / block / parry; menus **A** confirm, **B** back (remap in Options > Customize Controls, as in the game) |
| Options | | PC-only settings removed (display mode, resolution, VSync) and vibration (off on the handheld); the Online menu and News (they need Steam/Epic online) are hidden |
| Cheats | | **Select + L1**: God Mode, Always parry / perfect dodge, Auto-kill enemies, Kill all enemies, Complete level, a stage select, next part / boss, and unlocks for characters, stages, palettes, Cosmic Matrix, passive abilities and Reed's Lab (paid DLC is not unlocked) |
| Speed | | fights about 58-60 fps: sound events created when first played (the game made all of them at start: FMOD used a whole CPU core), the game compiled ahead of time with LLVM, a background warm-up against first-use hiccups, textures converted to ASTC / 8-bit (4 GB -> 1 GB), clocks set for the chip (CPU 1.6 GHz in play, full speed while loading) |
| Start | | a "LOADING" screen during the first load, the logos shortened: about 20 s to the intro video |

The game itself is unchanged: its stages, saves, music and sounds. Every change to its code is in
`tools/patcher/Program.cs` (the patch steps, one comment each) and `tools/CiHelpers/` (the port's own code).

**DLC:** the DLC's data is part of the base game's files, and only Steam knows who bought it. So the port unlocks
the DLC you own after an optional one-time check with your own Steam (see [Your DLC](#your-dlc)); without it the
DLC stays locked.

## Requirements
- **MARVEL Cosmic Invasion from Steam** (app 2753970), the current version, **with its Linux files**: `Game.exe`,
  `ParisEngine.dll` and `FNA.dll` must be the versions this port is made for (`cosmicinvasion/install/game.md5`).
  Another version is refused with a message.
- **A 64-bit ARM handheld with PortMaster** and **PortMaster's Mono runtime** (`mono-6.12.0.122-aarch64.squashfs` in
  `PortMaster/libs`; PortMaster installs it with any Mono port, or from its runtime list).
- About **1.5 GB free** in the ports folder (the game about 900 MB, the port 130 MB, the compiled game 40 MB; the
  first start needs some room to work).

| | |
|---|---|
| **Tested** | Anbernic **RG353V**: ArkOS 2.0, PortMaster 2026.11 |
| **Should work** | other RK3566 devices (RG353P/M/VS, RG503) and 64-bit ARM PortMaster systems with 2 GB of memory; the buttons assume the device's own pad has Nintendo-style letters (A right, B bottom) |

## Getting the game files
The port needs the game's files plus its **Linux** files (`FNA.dll`, `FNA.dll.config`, `ParisEngine.dll.config`).

**On Linux or a Steam Deck:** install the game in Steam (it has a Linux version), then
**Library > MARVEL Cosmic Invasion > right click > Manage > Browse local files**. Copy that whole folder.

**On Windows or a Mac:** use the Steam console. Open `steam://open/console` (paste it in a browser's address bar),
go to the **Console** tab and enter, one after the other:
```
download_depot 2753970 2753971
download_depot 2753970 2753972
```
Steam downloads the game's files (the first, the big one) and its Linux files (the second) into
`Steam/steamapps/content/app_2753970/depot_2753971/` and `.../depot_2753972/` (watch the console until each says it
finished). Copy the contents of **both** folders into the port's `gamedata/` folder.

(If you copy your installed Windows folder instead, copy the `depot_2753972` files on top of it: the port needs the
Linux `FNA.dll`.)

## Installing
1. **Download** `CosmicInvasion-RG353V-<version>.zip` from [Releases](../../releases).
2. **Unzip it into your ports folder** (on ArkOS `roms/ports/` or `roms2/ports/`): you get `MARVEL Cosmic Invasion.sh`,
   the `cosmicinvasion` folder, and `images/MARVEL Cosmic Invasion.png` for the Ports menu.
3. **Copy your game files** (see above) into **`ports/cosmicinvasion/gamedata/`**, everything as it is.
4. **Start MARVEL Cosmic Invasion** from Ports. The first start shows the setup on screen: it checks your copy,
   patches it, converts the textures (the longest step), re-encodes the intro video and compiles the game for the
   handheld (about an hour in all; leave it plugged in). Then the game starts. Later starts go straight into the game.
5. **Your DLC** (optional): see [Your DLC](#your-dlc).
6. **The Ports menu picture** is added when you leave the game the first time: EmulationStation restarts once (a few
   seconds) to show it. (Installed through PortMaster, the picture comes from `cosmicinvasion/gameinfo.xml` anyway.)

If something is wrong (no game, another version, the Linux files missing) the screen says so;
`ports/cosmicinvasion/setup.log` has the details. A stopped setup goes on where it stopped at the next start. Your
original `Game.exe`, `ParisEngine.dll` and `FNA.dll` are kept in `cosmicinvasion/install/original/`, and the game's own
copies of the Mono libraries (PortMaster's Mono brings its own) in `cosmicinvasion/install/unused/`. The textures
and the intro video are converted in place: to set the game up again from scratch, copy the game files again. Your
saves are in `cosmicinvasion/savedata/`; a new port version runs the setup again (only the quick steps) and keeps them; a version that doesn't change the game's patch (like v1.0.1) skips the setup.

## Your DLC
MARVEL Cosmic Invasion's DLC (**Cyclops & The Thing**, **The Siege of Castle Doom**) comes inside the base game's
files; Steam decides who may play it. The handheld has no Steam, so the port asks you to check once, on your PC:

1. Copy `cosmicinvasion/dlccheck/ci-dlccheck.exe` (Windows) or `ci-dlccheck-linux` (Linux / Steam Deck) from the zip into
   your **MARVEL Cosmic Invasion game folder on the PC** (the one with `steam_api64.dll`, or `lib64/` on Linux).
2. **Start Steam** and sign in with the account that owns the game, then run the tool there (double-click on Windows;
   on Linux run `./ci-dlccheck-linux` in a terminal in that folder). It asks Steam, the same way the game does, which DLC
   your account owns, and shows the answer. (Windows may warn about an unknown program: More info > Run anyway.)
3. It writes **`ci-dlc.txt`** next to it. Copy that file into **`ports/cosmicinvasion/gamedata/`** on the handheld.

The next start unlocks the DLC Steam listed for your account. No file, or an edited one: the DLC stays locked. The
tool only reads your Steam account's ownership; it sends nothing anywhere. Source: `tools/dlccheck/ci-dlccheck.c`.

## Playing
| | |
|---|---|
| Fights | **Y** attack, **B** jump, **X** power attack, **A** special, **R1** dodge / block / parry, d-pad / left stick move (remap in Options > Customize Controls) |
| Menus | d-pad, **A** confirm, **B** back |
| Pause | **Start** |
| Cheats | **Select + L1** (d-pad, A toggles, B closes) |
| Quit | **Exit** in the main menu |

**Settings for the curious** (in `ports/cosmicinvasion/port.env`, e.g. `export CI_FPS_OSD=1`): `CI_FPS_OSD=1` an FPS
counter, `CI_FIGHTKEYS=0` the game's own default buttons (Xbox layout).

## How it works
MARVEL Cosmic Invasion is an FNA game (.NET Framework, SDL3, FMOD Studio). The port runs it on PortMaster's Mono 6.12
for 64-bit ARM:
- **The patch** (`tools/patcher`, Mono.Cecil): IL changes to `Game.exe`, `ParisEngine.dll` and `FNA.dll` (the 4:3
  view and menus, the camera in the narrower view, the buttons, options, cheats, speed and loading hooks, the online
  parts off) plus `CiHelpers.dll` (the port's own code). The setup applies it on the handheld to your own copy.
- **Textures** (`tools/patcher/TexConv.cs`): the game's 32-bit textures become ASTC 4x4 (astcenc) or, for its
  palette-indexed sprite sheets, 8-bit indexes (lossless), passed to the GPU through the port's FNA3D build.
- **Speed:** the setup compiles the game ahead of time with Mono's LLVM (the tools are in `cosmicinvasion/install/aot`),
  and the runtime's own libraries come LLVM-compiled too (`cosmicinvasion/gamedata/aot`).
- **Native parts:** SDL3, FNA3D (OpenGL ES 3 on the Mali-G52, with the port's patches in `tools/patches`), FAudio and
  Theorafile built for ARM, FMOD Studio 2.02 for ARM Linux, and stand-ins for Steam's and Epic's libraries
  (`tools/stubs`; the game needs neither on the handheld).

## Building from source
`tools/` has the DLC check (`dlccheck/`, plain C: mingw for Windows, gcc for Linux), the patcher (`patcher/`, .NET: `dotnet build -f net472` for the handheld's Mono), the port's code
(`CiHelpers/`, built against your copy of the game: `dotnet build -p:GameDir=<your game folder>`), the stand-ins
(`stubs/`, an aarch64 gcc; the symbol lists come from your copy's `lib64/` libraries), the FNA3D / SDL3 patches
(`patches/`, applied to FNA3D 25.03 and SDL 3.2.8) and the first x86 texture converter and AOT script (`scripts/`).

## Credits
- **MARVEL Cosmic Invasion** by Tribute Games, published by Dotemu: the game. MARVEL and its characters belong to
  Marvel.
- **PortMaster** and its Mono runtime; **FNA, FNA3D, FAudio, Theorafile** by Ethan Lee and contributors (zlib); **SDL**
  (zlib); **FMOD** by Firelight Technologies; **Mono.Cecil** by Jb Evain (MIT); **astcenc** by Arm (Apache 2.0); Mono's
  **LLVM**; **GNU binutils**. Licences: `cosmicinvasion/licenses/`.
- The port: **retrogameworld** (Reddit u/evillurkz).

The port's own files (scripts, patcher, CiHelpers, stand-ins, patches) are MIT (`LICENSE`). The game is Tribute
Games' and Dotemu's; this port contains none of it.
