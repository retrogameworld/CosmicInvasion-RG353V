// CI-RG353V: cheats. The retail CheatManager is stubbed out (IsActive always false), but the game still asks
// it; the patcher makes CheatManager.IsActive/GetValue answer from here. Menu: Select+L1 opens/closes
// (the game is paused while it is open), D-pad up/down, A toggles, B closes. Saved to
// $XDG_DATA_HOME/ci-cheats.txt. Cheat 22 (UnlockDLC) is never on: paid DLC stays tied to ownership.
// God mode = invincibility + infinite lives/energy/ammo. Actions (kill all enemies, complete level) run once and
// close the menu. Like the dev build's CheatSelectionItem, toggles and actions send the game's cheat message
// (MessageSystem type 8 + CheatMessageExtraInfo), which Player/MainHUD/GameInfo still handle; CheatManager.DoAction
// (used by auto-kill) is redirected to Send too.
// Stage jumps: "Jump to stage" (left/right picks, A starts it: StageList.SwitchToStage, what the dev
// level select did), "Next part" / "Boss part" (Stage.RequestSceneSwitch to the next / last scene of the stage, the
// way room exits move between parts). Only inside a stage.
using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Paris.Engine.Messaging;
using Paris.Engine.Menu.Control;

namespace CiHelpers
{
    public static class CiCheats
    {
        const int GOD = -1;                                   // pseudo id: the god-mode group
        const int STAGE = -2, NEXTPART = -3, BOSSPART = -4;   // pseudo ids: stage jumps
        static readonly int[] godIds = { 24, 39, 40, 41 };
        static readonly int[] actionIds = { 29, 46 };         // EnemyKillAll, CompleteCurrentLevel: run once
        static readonly (int id, string name)[] items = {
            (GOD, "GOD MODE"), (24, "Invincibility"), (39, "Infinite lives"), (40, "Infinite energy"),
            (41, "Infinite ammo"), (42, "Always parry"), (43, "Always perfect dodge"), (32, "Auto-kill enemies"),
            (29, "Kill all enemies (now)"), (46, "Complete level (now)"),
            (STAGE, "Jump to stage"), (NEXTPART, "Next part of stage (now)"), (BOSSPART, "Last part / boss (now)"),
            (56, "Unlock all characters"), (55, "Unlock all stages"), (66, "Unlock all palettes"),
            (58, "Unlock all Cosmic Matrix"), (59, "Unlock passive abilities"), (78, "Unlock all Reed's Lab"),
            (64, "Infinite cosmic cubes") };
        static readonly bool[] on = new bool[128];
        static bool loaded, swallow; static int sel, showAt, updates; static GamePadState prev;
        public static bool Open { get; private set; }
        static string FilePath => Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? ".", "ci-cheats.txt");

        static void Load()
        {
            if (loaded) return; loaded = true;
            CiDiag.Init();                                  // exception reporting (first game update)
            int.TryParse(Environment.GetEnvironmentVariable("CI_CHEATS_SHOW") ?? "0", out showAt); // tests: open after N updates
            try { foreach (var l in File.ReadAllLines(FilePath)) if (int.TryParse(l.Trim(), out int id) && id >= 0 && id < 128 && id != 22) on[id] = true; }
            catch { }
        }
        static void Save()
        {
            try { File.WriteAllLines(FilePath, items.Where(i => i.id >= 0 && on[i.id]).Select(i => i.id.ToString())); } catch { }
        }
        static bool GodOn => godIds.All(i => on[i]);
        static bool IsOn(int id) => id == GOD ? GodOn : id >= 0 && on[id];
        // the game's own cheat message (what the dev cheat menu sent); handlers: Player, MainHUD, GameInfo...
        public static void Send(int id, int value)
        {
            try { MessageSystem.Singleton?.SendMessage(null, 8, new CheatMessageExtraInfo(id, value), false, false); }
            catch (Exception e) { Console.WriteLine("CI-RG353V: cheat " + id + " message failed: " + e.Message); }
        }
        public static void DoAction(int id) => Send(id, 1);   // CheatManager.DoAction (auto-kill timer in GameInfo)
        static void Set(int id, bool v) { if (on[id] == v) return; on[id] = v; Send(id, v ? 1 : 0); }
        public static void SetCheat(int id, bool v) { Load(); if (id >= 0 && id < 128 && id != 22) Set(id, v); }   // test driver
        // ---- stage jumps ----
        static int stagePick;
        static System.Collections.Generic.List<Paris.Engine.Stages.StageData> Stages()
        {
            var l = new System.Collections.Generic.List<Paris.Engine.Stages.StageData>();
            try { foreach (var d in Paris.Engine.Stages.StageList.Singleton.Items) if (d != null && !d.IsDebugOnly) l.Add(d); } catch { }
            return l;
        }
        static string StageLabel(Paris.Engine.Stages.StageData d)
        {
            string n = null;
            try { n = d.StageName?.GetString(); } catch { }
            if (string.IsNullOrEmpty(n) || n.StartsWith("#")) { try { n = d.LocationName?.GetString(); } catch { } }
            if (string.IsNullOrEmpty(n) || n.StartsWith("#")) n = d.Name ?? d.ID ?? "?";
            n = n.ToUpperInvariant();
            return n.Length > 18 ? n.Substring(0, 18) : n;
        }
        static Paris.Engine.Stages.Stage CurrentStage() => Paris.Engine.Context.ContextManager.Singleton?.CurrentContext as Paris.Engine.Stages.Stage;
        public static bool JumpToStage(int index)
        {
            var l = Stages();
            if (l.Count == 0 || CurrentStage() == null || Paris.Engine.Context.ContextManager.Singleton.Loading) return false;   // while loading, the game ignores the switch but keeps the new stage number
            var d = l[((index % l.Count) + l.Count) % l.Count];
            Console.WriteLine("CI-RG353V: cheat jump to stage " + d.Name + " (" + StageLabel(d) + ")");
            Paris.Engine.Stages.StageList.Singleton.SwitchToStage(d, true, false);
            return true;
        }
        public static bool JumpPart(bool last)
        {
            var st = CurrentStage();
            if (st == null || st.IsSwitchingScene) return false;
            // st.Scenes holds the parts in order (Stage.Init). StageRoom.Scene is not the active scene object, so comparing
            // that never matched and "next part" always went back to part 1.
            var scenes = st.Scenes; int i = scenes.IndexOf(Paris.Engine.Scene.Scene2d.Active);
            if (i < 0 || scenes.Count < 2 || Paris.Engine.Context.ContextManager.Singleton.Loading) return false;
            int t = last ? scenes.Count - 1 : i + 1;
            if (t <= i || t >= scenes.Count) return false;
            string path = null, ent = null;
            foreach (var kv in st.RoomsByPaths)
                if (ReferenceEquals(kv.Value, scenes[t].SceneInfo)) { path = kv.Key; ent = kv.Value.DefaultEntrance?.Name; }
            if (path == null) return false;
            Console.WriteLine("CI-RG353V: cheat jump from part " + (i + 1) + " to part " + (t + 1) + "/" + scenes.Count + ": " + path);
            st.RequestSceneSwitch(path, ent);
            return true;
        }

        static void Activate(int id)
        {
            if (id == STAGE) { try { if (JumpToStage(stagePick)) Open = false; } catch (Exception e) { Console.WriteLine("CI-RG353V: stage jump failed: " + e.Message); } return; }
            if (id == NEXTPART || id == BOSSPART) { try { if (JumpPart(id == BOSSPART)) Open = false; } catch (Exception e) { Console.WriteLine("CI-RG353V: part jump failed: " + e.Message); } return; }
            if (id == GOD) { bool v = !GodOn; foreach (var g in godIds) Set(g, v); }
            else if (actionIds.Contains(id)) { Send(id, 1); Open = false; }
            else Set(id, !on[id]);
            Save();
        }
        public static bool IsActive(int id) { Load(); if (id == 2 && on[24]) return true; return id >= 0 && id < 128 && id != 22 && on[id]; }
        public static int GetValue(int id) => IsActive(id) ? 1 : 0;

        // Paris.Update start: returns true while the menu is open (the game's update is skipped = paused).
        public static bool Poll()
        {
            Load();
            updates++;
            if (updates == 1) CiOsd.LoadingFrame();         // LOADING... before the game's long first update
            CiTest.Tick();                                  // test-only screen driver (CI_TEST)
            if (updates < 600) return false;               // let the game initialise first (~10 s)
            if (showAt > 0 && updates == showAt) Open = true;
            GamePadState s;
            try { s = GamePad.GetState(PlayerIndex.One); } catch { return Open; }
            bool Pressed(Buttons b) => s.IsButtonDown(b) && !prev.IsButtonDown(b);
            if ((Pressed(Buttons.LeftShoulder) && s.IsButtonDown(Buttons.Back)) || (Pressed(Buttons.Back) && s.IsButtonDown(Buttons.LeftShoulder)))
            { Open = !Open; if (!Open) Save(); }
            else if (Open)
            {
                if (Pressed(Buttons.DPadDown)) sel = (sel + 1) % items.Length;
                if (Pressed(Buttons.DPadUp)) sel = (sel + items.Length - 1) % items.Length;
                if (items[sel].id == STAGE && Pressed(Buttons.DPadLeft)) stagePick--;
                if (items[sel].id == STAGE && Pressed(Buttons.DPadRight)) stagePick++;
                if (Pressed(Buttons.A)) Activate(items[sel].id);
                if (Pressed(Buttons.B)) { Open = false; Save(); }
            }
            prev = s;
            if (Open) { swallow = true; return true; }
            // after closing, keep the game from seeing the buttons used in the menu until they are released
            if (swallow)
            {
                if (s.IsButtonDown(Buttons.A) || s.IsButtonDown(Buttons.B) || s.IsButtonDown(Buttons.Back) || s.IsButtonDown(Buttons.LeftShoulder)
                    || s.IsButtonDown(Buttons.DPadUp) || s.IsButtonDown(Buttons.DPadDown)) return true;
                swallow = false;
            }
            return false;
        }

        public static void DrawMenu(SpriteBatch sb, GraphicsDevice gd, int w, int h)
        {
            const int sc = 2, lh = 16;
            int bw = 330, bh = 46 + items.Length * lh;
            int x = (w - bw) / 2, y = (h - bh) / 2;
            CiFont.Box(sb, gd, new Rectangle(0, 0, w, h), new Color(0, 0, 0, 140));
            CiFont.Box(sb, gd, new Rectangle(x, y, bw, bh), new Color(20, 20, 40, 235));
            CiFont.Text(sb, gd, "CHEATS", x + 10, y + 8, sc, new Color(255, 220, 60));
            for (int i = 0; i < items.Length; i++)
            {
                int yy = y + 30 + i * lh;
                if (i == sel) CiFont.Box(sb, gd, new Rectangle(x + 4, yy - 3, bw - 8, lh), new Color(200, 40, 40, 200));
                int id = items[i].id;
                if (id == STAGE)
                {
                    var l = Stages(); string nm = l.Count == 0 ? "-" : StageLabel(l[((stagePick % l.Count) + l.Count) % l.Count]);
                    CiFont.Text(sb, gd, "Stage: < " + nm + " >", x + 10, yy, sc, Color.White);
                    CiFont.Text(sb, gd, "GO", x + bw - 10 - CiFont.Width("GO", sc), yy, sc, new Color(255, 220, 60));
                    continue;
                }
                CiFont.Text(sb, gd, items[i].name, x + 10, yy, sc, Color.White);
                bool act = actionIds.Contains(id) || id == NEXTPART || id == BOSSPART, ison = !act && IsOn(id);
                string st = act ? "GO" : ison ? "ON" : "OFF";
                CiFont.Text(sb, gd, st, x + bw - 10 - CiFont.Width(st, sc), yy, sc, act ? new Color(255, 220, 60) : ison ? new Color(80, 255, 80) : new Color(170, 170, 170));
            }
            CiFont.Text(sb, gd, "A TOGGLE/GO  LEFT/RIGHT STAGE  B CLOSE", x + 10, y + bh - 12, 1, new Color(200, 200, 200), false);
        }
    }
}
