# Changelog

## v1.0.1 (2026-12-17)
- Your DLC: `cosmicinvasion/dlccheck/ci-dlccheck.exe` / `ci-dlccheck-linux`, run once on your PC with Steam, writes
  `ci-dlc.txt` with the DLC your Steam account owns; copied into `gamedata/`, the port unlocks those (Cyclops & The
  Thing, The Siege of Castle Doom). Without it the DLC stays locked.
- Updating from v1.0.0 keeps your set-up game (the setup only runs again when the game's patch changes).

## v1.0.0 (2026-12-17)
- First release: MARVEL Cosmic Invasion (Steam, with its Linux files) on the RG353V (ArkOS 2.0, PortMaster 2026.11),
  set up on the handheld from the player's own copy (check, patch, texture conversion, intro video, LLVM compile on the
  first start).
- 4:3 picture filling the screen: stages in a 4:3 window inside each arena, menus and screens on the full height with
  their own art in the extra space, cutscenes and videos 16:9; even text; the HUD fitted.
- RG353V buttons (fights Y attack / B jump / X power attack / A special / R1 dodge, menus A / B).
- PC-only options, vibration, the Online menu and News removed; cheats menu (Select + L1).
- Fights about 58-60 fps, about 20 s to the intro video; paid DLC stays locked.
