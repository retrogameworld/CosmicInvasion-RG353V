// CI-RG353V: 4:3 view in stages. CI_GAMERES="WxH" is used as EngineSettings.GameResolution while the
// base context is a stage (Paris.Engine.Stages.Stage); menus, videos and cutscenes keep the game's 480x270
// (letterboxed 16:9 on 640x480). CI_GAMERES_ALL=1 uses it everywhere (tests).
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace CiHelpers
{
    public static class CiRes
    {
        static bool read, all, menus43, active, paused, cine; static volatile bool pending; static Vector2 res, menuRes;
        static void Read()
        {
            if (read) return;
            read = true;
            var e = Environment.GetEnvironmentVariable("CI_GAMERES");
            if (!string.IsNullOrEmpty(e))
            {
                var p = e.Split('x');
                res = new Vector2(float.Parse(p[0]), float.Parse(p[1]));
                all = Environment.GetEnvironmentVariable("CI_GAMERES_ALL") == "1";
                menus43 = Environment.GetEnvironmentVariable("CI_MENUS43") == "1";
                if (menus43) active = true;
                Console.WriteLine("CI-RG353V: game resolution " + res + (all ? " everywhere" : " in stages"));
                var m = Environment.GetEnvironmentVariable("CI_MENURES");   // e.g. 480x360: menus 4:3 at their 16:9 size
                if (!string.IsNullOrEmpty(m)) { var q = m.Split('x'); menuRes = new Vector2(float.Parse(q[0]), float.Parse(q[1])); }
            }
        }
        // front-end menus on the 4:3 canvas (CI_MENURES), not stages, videos or cutscenes
        public static string Current = "";
        public static bool InStage => active;
        public static bool Paused => paused;
        public static bool MenuResOn { get { Read(); return menuRes.X > 0; } }
        // stages use a view narrower than the game's 480-wide HUD layout (e.g. 360x270)
        public static bool StageNarrow { get { Read(); return res.X > 0 && res.X < 470f && !all; } }
        public static float StageViewWidth { get { Read(); return res.X > 0 ? res.X : 480f; } }
        // HUD menus in stages (pause, options, move list, results): drawn at 3/4 over the normal 4:3 stage view
        // (CiMenu43). CI_PAUSE43=canvas: old way, whole view switched to the 480x360 menu canvas.
        public static readonly bool PauseScaled = Environment.GetEnvironmentVariable("CI_PAUSE43") != "canvas";
        // Front-end menus: "letterbox" (tried 2026-12-15): the game keeps its own 480x270 layout (it centres it on
        // the 4:3 screen through the viewport, 640x360 at y=60) and CiMenu43 fills the bands with the screen's own
        // background art. "canvas" (CI_MENU43=canvas): the older 480x360 canvas with parts moved 45 px down; it broke
        // screens that place parts relative to the screen height (character select: P1 marker, LB/RB row).
        // (Default stays "canvas": the game renders menus into a 480x270 target, so nothing can be drawn into the letterbox
        // bands; CI_MENU43=letterbox = plain 16:9 menus.)
        public static readonly bool Letterbox = Environment.GetEnvironmentVariable("CI_MENU43") == "letterbox";
        public static bool MenuCanvas43 { get { Read(); return menuRes.X > 0 && !cine && (!active ? !Letterbox : (paused && !PauseScaled)) && !all; } }
        public static bool MenuLetterbox43 { get { Read(); return menuRes.X > 0 && Letterbox && !cine && !active && !all; } }
        public static Vector2 GameRes(Vector2 orig)
        {
            Read();
            if (res.X > 0 && (all || (active && (!paused || (PauseScaled && menuRes.X > 0))))) return res;
            if (menuRes.X > 0 && !cine && (active ? paused : !Letterbox)) return menuRes;
            return orig;
        }
        // ContextManager.LoadContext(preload) start (loading thread)
        // CPU boost while the game loads or a HUD menu is open: the launcher's watcher sets full clock while this file
        // exists (the game process cannot change clocks itself)
        static readonly string boostFile = Environment.GetEnvironmentVariable("CI_BOOSTFILE");
        static volatile bool loading; static bool boosted;
        static readonly object boostLock = new object();
        static void UpdateBoost()
        {
            if (string.IsNullOrEmpty(boostFile)) return;
            lock (boostLock)
            {
                bool want = loading || (active && paused);
                if (want == boosted) return;
                boosted = want;
                try { if (want) System.IO.File.WriteAllText(boostFile, "1"); else System.IO.File.Delete(boostFile); } catch { }
            }
        }
        public static void OnContextDone() { loading = false; UpdateBoost(); if (Environment.GetEnvironmentVariable("CI_CTXLOG") == "1") Console.WriteLine("CI-RG353V: LoadContext done on " + System.Threading.Thread.CurrentThread.Name); }
        public static void OnContext(string next, bool add, bool preload)
        {
            Read();
            loading = true; UpdateBoost();
            if (Environment.GetEnvironmentVariable("CI_CTXLOG") == "1") Console.WriteLine("CI-RG353V: LoadContext " + next + (add ? " (add)" : "") + (preload ? " (preload)" : "") + " on " + System.Threading.Thread.CurrentThread.Name);
            if (preload || add || res.X <= 0 || all || menus43 || string.IsNullOrEmpty(next)) return;
            bool stage = next.StartsWith("Paris.Engine.Stages.Stage", StringComparison.Ordinal);
            paused = false;
            if (stage != active) { active = stage; pending = true; Console.WriteLine("CI-RG353V: view " + (stage ? "4:3" : "16:9") + " for " + next.Split(',')[0]); }
        }
        // MainHUD state constructors (step 0): StateIdle = normal play (4:3); StatePaused, StateOptions,
        // StateMoveList, StateWaitForPopup, StateEndResults, StateGameOver = HUD menus laid out for 480 wide (16:9).
        public static void OnHudState(int step, bool idle)
        {
            if (step != 0) return;
            if (idle && paused) { paused = false; pending = true; }
            else if (!idle && !paused) { paused = true; pending = true; }
            UpdateBoost();
        }
        // CI_MENUS43: menus are laid out for a 480-wide screen; on the 360-wide 4:3 view move each top-level
        // element by where it sits: left third stays, middle moves left 60, right third moves left 120.
        static readonly ConditionalWeakTable<object, object> adjusted = new ConditionalWeakTable<object, object>();
        public static void AdjustMenu(object gameMenu)
        {
            Read();
            bool dump = Environment.GetEnvironmentVariable("CI_MENUDUMP") == "1";
            if ((!menus43 && !dump) || gameMenu == null || res.X <= 0 || paused) return;
            if (adjusted.TryGetValue(gameMenu, out _)) return;
            adjusted.Add(gameMenu, null);
            if (!menus43)
            {
                var l2 = gameMenu.GetType().GetProperty("ObjectList")?.GetValue(gameMenu) as IEnumerable;
                Console.WriteLine("CI_MENU === " + gameMenu.GetType().FullName);
                if (l2 != null) Dump(l2, 0);
                return;
            }
            try
            {
                var list = gameMenu.GetType().GetProperty("ObjectList")?.GetValue(gameMenu) as IEnumerable;
                if (list == null) return;
                float full = 480f, d = full - res.X; int n = 0;
                if (Environment.GetEnvironmentVariable("CI_MENUDUMP") == "1") Dump(list, 0);
                foreach (var o in list)
                {
                    var pp = o.GetType().GetProperty("Position", BindingFlags.Public | BindingFlags.Instance);
                    if (pp == null || pp.PropertyType != typeof(Vector3) || !pp.CanWrite) continue;
                    var v = (Vector3)pp.GetValue(o);
                    float dx = v.X < full / 4 ? 0f : v.X < full * 3 / 4 ? -d / 2 : -d;
                    if (dx != 0) { v.X += dx; pp.SetValue(o, v); n++; }
                }
                Console.WriteLine("CI-RG353V: 4:3 menu layout, moved " + n + " elements in " + gameMenu.GetType().Name);
            }
            catch (Exception ex) { Console.WriteLine("CI-RG353V: menu layout failed: " + ex.Message); }
        }
        static void Dump(IEnumerable list, int depth)
        {
            if (depth > 2) return;
            foreach (var o in list)
            {
                var t = o.GetType();
                object P(string n) { try { return t.GetProperty(n, BindingFlags.Public | BindingFlags.Instance)?.GetValue(o); } catch { return null; } }
                object Z() { try { return t.GetMethod("GetVisibilityZone", Type.EmptyTypes)?.Invoke(o, null); } catch { return null; } }
                Console.WriteLine("CI_MENU " + new string(' ', depth * 2) + t.Name + " '" + P("Name") + "' pos=" + P("Position") + " vis=" + P("Visible") + " zone=" + Z());
                if (P("Children") is IEnumerable ch) Dump(ch, depth + 1);
            }
        }
        // main thread, every frame (Paris.Update start)
        static PropertyInfo cmSingleton, cmCurrent;
        static string CurrentContextName()
        {
            try
            {
                if (cmSingleton == null)
                {
                    var t = Type.GetType("Paris.Engine.Context.ContextManager, ParisEngine");
                    cmSingleton = t.GetProperty("Singleton", BindingFlags.Public | BindingFlags.Static);
                    cmCurrent = t.GetProperty("CurrentContext", BindingFlags.Public | BindingFlags.Instance);
                }
                var cm = cmSingleton.GetValue(null);
                var c = cm == null ? null : cmCurrent.GetValue(cm);
                return c == null ? "" : c.GetType().FullName;
            }
            catch { return ""; }
        }
        public static void Apply()
        {
            Read();
            // current screen: always tracked (the LOADING overlay and the menu code use it, also with CI_MENURES=0)
            var n = CurrentContextName();
            if (n != Current)
            {
                Current = n;
                Console.WriteLine("CI-RG353V: screen " + n);
                bool c = n.IndexOf("Video", StringComparison.Ordinal) >= 0 || n.IndexOf("Cutscene", StringComparison.Ordinal) >= 0;
                if (menuRes.X > 0 && c != cine) { cine = c; pending = true; }
            }
            if (!pending) return;
            pending = false;
            try
            {
                var t = Type.GetType("Paris.Engine.Graphics.Renderer, ParisEngine");
                var r = t.GetProperty("Singleton", BindingFlags.Public | BindingFlags.Static).GetValue(null);
                t.GetMethod("SetBackBuffer", Type.EmptyTypes).Invoke(r, null);
                t.GetMethod("SetViewport", Type.EmptyTypes).Invoke(r, null);
            }
            catch (Exception ex) { Console.WriteLine("CI-RG353V: view switch failed: " + ex); }
        }
    }
}
