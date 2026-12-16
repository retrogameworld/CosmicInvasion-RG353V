// CI-RG353V: 4:3 front-end menus. With CI_MENURES=480x360 the menu canvas is 4:3 at the 16:9 layout's size; parts the
// game laid out in the 480x270 band are drawn 45 px lower (centred); parts already placed against the bottom of the
// taller canvas (prompts, online state: y >= 300) stay. Full-screen backgrounds ("...BG" animations at the left edge)
// are scaled 4/3 around the screen centre so they cover the whole 4:3 screen (their sides are cropped).
// Corps Files / Achievements / How to Play / Thanks for Playing: their "Background" picture (child of a colour box)
// fills the bands as a dimmed zoomed copy, like the "...BG" art elsewhere. Credits: the scrolling CreditGroup is
// not shifted (it scrolls over the whole canvas) and its ~900 text lines outside the screen are hidden while it
// draws (the game drew all of them every frame: ~11 fps).
// In-stage HUD (not paused) on the 360-wide 4:3 view: the HUD layout is fixed for 480 wide, so parts right of x=360
// were lost (cosmic cube icon, GO arrow, boss gauge, dialog box text, siege gauge, perk select, events, 4th player).
// Every HUD part is now drawn at 3/4 (480 -> 360) anchored top / centre / bottom, except the parts that already fit and
// matter most in play (player panels with <= 2 players, buffs, join prompt, challenge popups, boss intro letterbox),
// which keep their full size and place. CI_HUDFIT=0 turns this off. CI_MENULOG=2 logs each screen's object tree once.
// Everything is put back right after the draw, so the game's own layout/animation code never sees the change.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;

namespace CiHelpers
{
    public static class CiMenu43
    {
        public static float Shift = 45f;              // (360 - 270) / 2
        const float K = 4f / 3f, CX = 240f, CY = 180f;
        static readonly Dictionary<Type, PropertyInfo> posP = new Dictionary<Type, PropertyInfo>(), nrP = new Dictionary<Type, PropertyInfo>(),
            scaleP = new Dictionary<Type, PropertyInfo>(), nameP = new Dictionary<Type, PropertyInfo>(), childP = new Dictionary<Type, PropertyInfo>();
        static readonly Dictionary<Type, MethodInfo> renderM = new Dictionary<Type, MethodInfo>();
        static PropertyInfo Prop(Dictionary<Type, PropertyInfo> c, Type t, string n)
        {
            if (!c.TryGetValue(t, out var p)) { p = t.GetProperty(n, BindingFlags.Public | BindingFlags.Instance); c[t] = p; }
            return p;
        }
        struct Saved { public object O; public Vector3 Pos, Rel; public float Scale; public bool HasScale; }
        static readonly List<Saved> bgs = new List<Saved>();
        // screens whose "...BG" parts are plain pictures (safe to scale up); elsewhere BG art carries layout (slot frames)
        static readonly string[] scaleIn = (Environment.GetEnvironmentVariable("CI_MENU_BGSCALE") ?? "Paris.Game.Menu.MainMenu").Split(',');
        // on the main menu these full-screen overlays sit on the scaled background and must scale with it
        static readonly string[] extraScaled = { "AnimatedObjectControl1", "TitleBanner" };
        // in a stage the play HUD keeps its place while a HUD menu (pause, options, move list...) is open
        static readonly string[] stageHud = { "Blizzard", "EventHUD", "EventBuffHUD", "Buffs", "Debuffs", "PlayerPanels", "Panel", "PressToJoin" };
        static readonly bool noFill = Environment.GetEnvironmentVariable("CI_MENU_NOFILL") == "1";
        // screens whose plain "Background" / "BGHowToPlay" pictures also fill the bands
        static readonly string[] bgNameScreens = (Environment.GetEnvironmentVariable("CI_MENU_BGFILL") ??
            "Paris.Game.Menu.CorpsFiles,Paris.Game.Menu.Achievements,Paris.Game.Menu.HowToPlay,Paris.Game.Menu.ThanksForPlaying,Paris.Game.Menu.CastleDoomResultsMenu").Split(',');
        static bool bgNames;
        static readonly bool noCull = Environment.GetEnvironmentVariable("CI_CREDITS_NOCULL") == "1";
        static readonly List<Paris.Engine.Menu.MenuObject> culled = new List<Paris.Engine.Menu.MenuObject>();

        static bool scaling;
        static readonly bool log = Environment.GetEnvironmentVariable("CI_MENULOG") == "1";
        static readonly HashSet<string> logged = new HashSet<string>();
        static readonly Dictionary<Type, PropertyInfo> animP = new Dictionary<Type, PropertyInfo>(), colP = new Dictionary<Type, PropertyInfo>(), visP = new Dictionary<Type, PropertyInfo>();
        static void FindBGs(object o, int depth)
        {
            if (depth > 3 || o == null) return;
            var t = o.GetType();
            var name = Prop(nameP, t, "Name")?.GetValue(o) as string;
            var sp = Prop(scaleP, t, "Scale");
            if (name != null && (name.EndsWith("BG", StringComparison.Ordinal) || name.EndsWith("Bg", StringComparison.Ordinal)
                || (scaling && Array.IndexOf(extraScaled, name) >= 0) || (bgNames && (name == "Background" || name == "BGHowToPlay"))))
            {
                var p = Prop(posP, t, "Position")?.GetValue(o) is Vector3 pv ? pv : Vector3.Zero;
                if (sp != null && sp.PropertyType == typeof(float))
                { if (p.X <= 0f) { bgs.Add(new Saved { O = o, Pos = p, Rel = RelPos(o, p), Scale = (float)sp.GetValue(o), HasScale = true }); return; } }
                else if (p.X <= 0f && Prop(childP, t, "Children")?.GetValue(o) is IEnumerable gch)
                { foreach (var c in gch) AddBgParts(c, depth + 1); return; }   // a BG group (Hero Lab): every picture in it
            }
            if (Prop(childP, t, "Children")?.GetValue(o) is IEnumerable ch) foreach (var c in ch) FindBGs(c, depth + 1);
        }
        static Vector3 RelPos(object o, Vector3 abs) => Prop(nrP, o.GetType(), "NonRecursivePosition")?.GetValue(o) is Vector3 r ? r : abs;
        static void AddBgParts(object o, int depth)
        {
            if (depth > 5 || o == null) return;
            var t = o.GetType(); var sp = Prop(scaleP, t, "Scale");
            if (sp != null && sp.PropertyType == typeof(float))
            { var p = Prop(posP, t, "Position")?.GetValue(o) is Vector3 pv ? pv : Vector3.Zero; bgs.Add(new Saved { O = o, Pos = p, Rel = RelPos(o, p), Scale = (float)sp.GetValue(o), HasScale = true }); return; }
            if (Prop(childP, t, "Children")?.GetValue(o) is IEnumerable ch) foreach (var c in ch) AddBgParts(c, depth + 1);
        }

        static void DrawFill(Saved b) => DrawFill(b, CY, true);
        static void DrawFill(Saved b, float cy, bool dim)
        {
            var bt = b.O.GetType();
            if (Prop(visP, bt, "Visible")?.GetValue(b.O) is bool v && !v) return;
            var np = Prop(nrP, bt, "NonRecursivePosition") ?? Prop(posP, bt, "Position");
            var cur = (Vector3)np.GetValue(b.O);
            var an = Prop(animP, bt, "Animator")?.GetValue(b.O);
            var cp = an == null ? null : Prop(colP, an.GetType(), "AnimColor");
            object col = cp?.GetValue(an);
            try
            {
                var abs = Prop(posP, bt, "Position")?.GetValue(b.O) is Vector3 av ? av : cur;
                np.SetValue(b.O, new Vector3(cur.X + (abs.X - CX) * (K - 1f), cur.Y + (abs.Y - cy) * (K - 1f), cur.Z));
                Prop(scaleP, bt, "Scale").SetValue(b.O, b.Scale * K);
                if (dim && cp != null && cp.CanWrite) cp.SetValue(an, new Color(100, 100, 110, 255));
                if (!renderM.TryGetValue(bt, out var rm)) { rm = bt.GetMethod("Render", Type.EmptyTypes); renderM[bt] = rm; }
                rm.Invoke(b.O, null);
            }
            finally
            {
                if (cp != null && cp.CanWrite) cp.SetValue(an, col);
                Prop(scaleP, bt, "Scale").SetValue(b.O, b.Scale);
                np.SetValue(b.O, cur);
            }
        }

        // GameMenu.Render calls: if (CiMenu43.Begin(o)) { o.Render(); CiMenu43.End(o); } else o.Render();
        // Begin returns false (no work at all) unless a 4:3 menu canvas is active and o is moved for this draw.
        struct Frame { public object O; public PropertyInfo Pp; public Vector3 Pos; public List<Saved> Bgs; public bool Scaled, Cull, Hud, Keep, Canvas; public List<object> Hidden; }
        static int canvasDepth;
        // letterboxed menus: draw through the whole screen (viewport = back buffer) with the game's own scale; game
        // y maps to the same place as in the letterbox (+45 game px = the 60 screen px band)
        static bool PushBand()
        {
            var r = Paris.Engine.Graphics.Renderer.Singleton;
            var gd = r?.GraphicsDevice;
            if (gd == null) return false;
            var pp = gd.PresentationParameters;
            float band = (pp.BackBufferHeight / r.CurrentScale - 270f) / 2f;
            if (log && logged.Add("BAND|" + CiRes.Current)) Console.WriteLine("CI_BAND " + CiRes.Current + " bb=" + pp.BackBufferWidth + "x" + pp.BackBufferHeight + " scale=" + r.CurrentScale + " pos=" + r.CurrentPos + " vp=" + r.CurrentViewport.Bounds + " band=" + band);
            if (band < 1f) return false;
            r.Push(false, r.CurrentPos + new Vector2(0, band), new Microsoft.Xna.Framework.Graphics.Viewport(0, 0, pp.BackBufferWidth, pp.BackBufferHeight), r.CurrentScale, false);
            return true;
        }
        static readonly bool hudFit = Environment.GetEnvironmentVariable("CI_HUDFIT") != "0";
        // DialogMenu holds the speech bubble: kept at full size (its outlined font was unreadable at 3/4); its text box is
        // narrowed to the 360-wide view instead so long lines wrap (FitBubble)
        static readonly string[] hudKeep = { "Blizzard", "Buffs", "Debuffs", "Panel", "PressToJoin", "ChallengeUpdateGroup", "BossIntro", "EventBuffHUD", "DialogMenu", "DialogBubbleHUD" };
        static readonly string[] hudBottom = { "BossHUD1" };
        static readonly string[] hudTop = { "UnpausedGroup", "PlayerPanels" };
        static int hudDepth; static bool hudDirect;
        static bool HudFitOn => hudFit && CiRes.InStage && !CiRes.Paused && CiRes.StageNarrow;
        static bool PushScaledAt(float yOff)
        {
            var r = Paris.Engine.Graphics.Renderer.Singleton;
            if (r == null) return false;
            r.Push(false, r.CurrentPos + new Vector2(0, yOff), r.CurrentViewport, r.CurrentScale * 0.75f, false);
            return true;
        }
        // speech bubble text (SpeechBubble layout: text at x=68) wraps inside the stage view instead of running past x=360
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> fitted = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
        static void FitBubble(Paris.Engine.Menu.MenuObject hudGroup)
        {
            try
            {
                if (hudGroup.Children == null) return;
                float viewW = CiRes.StageViewWidth;
                foreach (var c in hudGroup.Children)
                    if (c is Paris.Engine.Menu.Control.DialogControl dc && !fitted.TryGetValue(dc, out _))
                    {
                        fitted.Add(dc, null);
                        var bs = dc.BoxSize; float maxW = viewW - dc.Position.X - 6f;
                        if (bs.X > maxW && maxW > 100f)
                        {
                            dc.BoxSize = new Vector2(maxW, bs.Y);
                            Console.WriteLine("CI-RG353V: speech bubble text box " + bs + " -> " + dc.BoxSize);
                        }
                    }
            }
            catch (Exception e) { Console.WriteLine("CI-RG353V: speech bubble fit failed: " + e.Message); }
        }
        // cutscene "HOLD (button) TO SKIP" (HoldToSkipControl, drawn at 452,254 + Offset): it sat on the subtitle line and
        // covered its end; moved into the empty strip above the cutscene picture (CI_SKIP_Y = y offset, default -236)
        public static Vector2 SkipOffset() => new Vector2(0f, float.TryParse(Environment.GetEnvironmentVariable("CI_SKIP_Y"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) ? y : -236f);
        static bool ManyPlayers(object o)
        {
            if (!(o is Paris.Engine.GameObject2d g) || g.Children == null) return false;
            foreach (var c in g.Children)
                if (c is Paris.Engine.Menu.MenuObject mo && mo.Visible && (mo.Name == "Panel2" || mo.Name == "Panel3")) return true;
            return false;
        }
        // MainHUD.Render: around the Castle Doom siege / battery gauge parts it draws itself (same 3/4 fit as their frames)
        static readonly Dictionary<string, int> fitCount = new Dictionary<string, int>();
        static readonly System.Diagnostics.Stopwatch fitClock = System.Diagnostics.Stopwatch.StartNew();
        static void Count(string n)
        {
            n = n ?? "?"; fitCount.TryGetValue(n, out int c); fitCount[n] = c + 1;
            if (fitClock.ElapsedMilliseconds > 10000)
            {
                fitClock.Restart(); var sbd = new System.Text.StringBuilder("CI_FITCOUNT");
                foreach (var kv in fitCount) sbd.Append(' ').Append(kv.Key).Append('=').Append(kv.Value);
                Console.WriteLine(sbd.ToString()); fitCount.Clear();
            }
        }
        // does this HUD part draw anything this frame? (visible leaf somewhere inside; sub-menus through their object list)
        static bool HasVisible(object o, int depth)
        {
            if (!(o is Paris.Engine.Menu.MenuObject mo)) return true;
            if (!mo.Visible) return false;
            if (depth > 4) return true;
            if (o is Paris.Engine.Menu.Control.SubMenuControl sm)
            {
                var ol = sm.Menu?.ObjectList;
                if (ol == null) return true;
                foreach (var c in ol) if (HasVisible(c, depth + 1)) return true;
                return false;
            }
            var ch = mo.Children;
            if (ch == null || ch.Count == 0) return true;
            foreach (var c in ch) if (HasVisible(c, depth + 1)) return true;
            return false;
        }
        // Castle Doom only (GameInfo.GameMode), read through reflection (Game.exe is not referenced here)
        static PropertyInfo giSingleton, giMode;
        static bool CastleDoom()
        {
            try
            {
                if (giSingleton == null)
                {
                    var t = Type.GetType("Paris.Game.GameInfo, Game");
                    giSingleton = t?.GetProperty("Singleton", BindingFlags.Public | BindingFlags.Static);
                    giMode = t?.GetProperty("GameMode", BindingFlags.Public | BindingFlags.Instance);
                }
                var gi = giSingleton?.GetValue(null);
                var m = gi == null ? null : giMode?.GetValue(gi);
                return m != null && m.ToString().IndexOf("CastleDoom", StringComparison.Ordinal) >= 0;
            }
            catch { return false; }
        }
        public static void HudDirectBegin() { if (HudFitOn && hudDepth == 0 && scaledDepth == 0 && CastleDoom() && PushScaledAt(45f)) { if (log) Count("(gauges)"); hudDirect = true; hudDepth++; } }
        public static void HudDirectEnd() { if (hudDirect) { hudDirect = false; hudDepth--; PopScaled(); } }
        // Parts a screen draws itself, outside its menu list (patcher wraps them): CharacterSelect's hero grid / player
        // panels, CorpsFiles' music player, Credits, News list, FilterAgency elements, MainHUD's join panel. On the 4:3
        // menu canvas they move down with everything else (they stayed put: the P1 marker and LB/RB row no longer
        // matched the grid); in stages they get the HUD fit.
        static readonly Stack<int> direct = new Stack<int>();
        static int directCanvas;
        public static void DirectBegin()
        {
            int k = 0;
            var r = Paris.Engine.Graphics.Renderer.Singleton;
            if (r != null && CiRes.MenuCanvas43 && !CiRes.InStage && directCanvas == 0 && canvasDepth == 0)
            { r.Push(false, r.CurrentPos + new Vector2(0, Shift), r.CurrentViewport, r.CurrentScale, false); directCanvas++; k = 1; }
            // in stages the join panel (MainHUD._charContainer) is left as drawn: fitting it broke the batch every frame
            direct.Push(k);
        }
        public static void DirectEnd()
        {
            if (direct.Count == 0) return;
            int k = direct.Pop();
            if (k == 1) { directCanvas--; PopScaled(); }
            else if (k == 2) { hudDepth--; PopScaled(); }
        }
        static readonly bool logTree = Environment.GetEnvironmentVariable("CI_MENULOG") == "2";
        static void LogTree(object o, int depth, string screen)
        {
            if (depth > 4 || o == null) return;
            var t = o.GetType();
            string nm = Prop(nameP, t, "Name")?.GetValue(o) as string;
            object pos = Prop(posP, t, "Position")?.GetValue(o), sc = Prop(scaleP, t, "Scale")?.GetValue(o);
            string extra = o is Paris.Engine.Menu.Control.ColoredBoxControl cb ? " box=" + cb.Dimensions + " col=" + cb.Color : "";
            if (depth > 0 && nm == null && t.Name == "MenuTextControl") return;   // credits: hundreds of lines
            object vis = Prop(visP, t, "Visible")?.GetValue(o);
            Console.WriteLine("CI_MENUTREE " + screen + " " + new string('.', depth) + nm + "|" + t.Name + " pos=" + pos + " scale=" + sc + " vis=" + vis + extra);
            if (Prop(childP, t, "Children")?.GetValue(o) is IEnumerable ch) foreach (var c in ch) LogTree(c, depth + 1, screen);
        }
        static readonly Stack<Frame> frames = new Stack<Frame>();
        // stage HUD menus: Renderer.Push(pos + (0,45), scale * 3/4) around the part, Pop after (screen = scale*(v + pos))
        // direct calls into the engine's renderer (no reflection: struct arguments through reflection crashed AOT code)
        static int scaledDepth;
        static bool PushScaled()
        {
            var r = Paris.Engine.Graphics.Renderer.Singleton;
            if (r == null) return false;
            r.Push(false, r.CurrentPos + new Vector2(0, Shift), r.CurrentViewport, r.CurrentScale * 0.75f, false);
            return true;
        }
        static void PopScaled() { Paris.Engine.Graphics.Renderer.Singleton?.Pop(); }

        public static bool Begin(object o)
        {
            if (logTree && CiRes.InStage)
            {
                var key = "S|" + CiRes.Paused + "|" + (Prop(nameP, o.GetType(), "Name")?.GetValue(o) as string) + "|" + o.GetType().Name;
                if (logged.Add(key)) LogTree(o, 0, CiRes.Paused ? "STAGE-PAUSED" : "STAGE");
            }
            if (HudFitOn)
            {
                if (o is Paris.Engine.Menu.MenuObject bo && bo.Name == "DialogBubbleHUD") FitBubble(bo);
                if (hudDepth > 0 || scaledDepth > 0) return false;   // parts inside a fitted / kept part
                var hn = Prop(nameP, o.GetType(), "Name")?.GetValue(o) as string;
                if (Array.IndexOf(hudKeep, hn) >= 0 || (hn == "PlayerPanels" && !ManyPlayers(o)))
                { hudDepth++; frames.Push(new Frame { O = o, Keep = true }); return true; }
                float py = (Prop(posP, o.GetType(), "Position")?.GetValue(o) is Vector3 hp) ? hp.Y : 0f;
                float off = Array.IndexOf(hudBottom, hn) >= 0 || (py >= 180f && py < 270f) ? 90f : Array.IndexOf(hudTop, hn) >= 0 ? 0f : 45f;
                if (hn == "BossHUD1") off = 68f;   // boss gauge (HP at y 264, ~14 px tall) ran past the bottom edge: lifted ~15 screen px
                if (log && logged.Add("F|" + hn + "|" + o.GetType().Name)) Console.WriteLine("CI_HUDFIT " + hn + "|" + o.GetType().Name + " y=" + py + " off=" + off);
                if (!HasVisible(o, 0)) return false;   // nothing to draw: no batch break (each costs draw calls in fights)
                if (log) Count(hn);
                if (!PushScaledAt(off)) return false;
                hudDepth++; frames.Push(new Frame { O = o, Scaled = true, Hud = true });
                return true;
            }
            if (CiRes.InStage && CiRes.Paused && CiRes.PauseScaled && CiRes.MenuResOn)
            {
                if (scaledDepth > 0) return false;   // nested menus are already inside the scaled draw
                var tn = o.GetType();
                if (Array.IndexOf(stageHud, Prop(nameP, tn, "Name")?.GetValue(o) as string) >= 0) return false;
                if (!PushScaled()) return false;
                scaledDepth++;
                frames.Push(new Frame { O = o, Scaled = true });
                return true;
            }
            // credits: hide the lines outside the screen while the group draws (both 16:9 and 4:3 menus)
            if (!noCull && o is Paris.Engine.Menu.Control.GroupControl gc && CiRes.Current == "Paris.Game.Menu.CreditsMenu" && gc.Children != null && gc.Children.Count > 40)
            {
                culled.Clear();
                foreach (var c in gc.Children)
                    if (c is Paris.Engine.Menu.MenuObject mo && mo.Visible) { float y = mo.Position.Y; if (y < -40f || y > 400f) { mo.Visible = false; culled.Add(mo); } }
                frames.Push(new Frame { O = o, Cull = true });
                return true;
            }
            if (CiRes.MenuLetterbox43)
            {
                scaling = Array.IndexOf(scaleIn, CiRes.Current) >= 0;
                bgNames = !scaling && Array.IndexOf(bgNameScreens, CiRes.Current) >= 0;
                bgs.Clear(); FindBGs(o, 0);
                if (log && bgs.Count > 0 && logged.Add("LB|" + CiRes.Current + "|" + (Prop(nameP, o.GetType(), "Name")?.GetValue(o) as string)))
                    Console.WriteLine("CI_LBFILL " + CiRes.Current + " " + (Prop(nameP, o.GetType(), "Name")?.GetValue(o) as string) + " bgs=" + bgs.Count);
                if (bgs.Count == 0 || (noFill && !scaling)) return false;
                var vis = new List<Saved>();
                foreach (var b in bgs) if (!(Prop(visP, b.O.GetType(), "Visible")?.GetValue(b.O) is bool bv) || bv) vis.Add(b);
                if (vis.Count == 0 || !PushBand()) return false;
                try { foreach (var b in vis) DrawFill(b, 135f, !scaling); }   // main menu: full-screen art; elsewhere dimmed fill
                finally { PopScaled(); }
                if (!scaling) return false;
                // main menu: the zoomed art replaces the original for this draw (same picture, no seam at the bands)
                var hidden = new List<object>();
                foreach (var b in vis) { Prop(visP, b.O.GetType(), "Visible")?.SetValue(b.O, false); hidden.Add(b.O); }
                frames.Push(new Frame { O = o, Hidden = hidden });
                return true;
            }
            if (!CiRes.MenuCanvas43) return false;
            if (directCanvas > 0 || canvasDepth > 0) return false;   // inside a part that is already moved (sub-menus, direct draws)
            var t = o.GetType();
            var pp = Prop(posP, t, "Position");
            var pos = (Vector3)pp.GetValue(o);
            if (log) { var nm = CiRes.Current + "|" + (Prop(nameP, t, "Name")?.GetValue(o) as string) + "|" + t.Name; if (logged.Add(nm)) Console.WriteLine("CI_MENUOBJ " + nm + " pos=" + pos); }
            if (pos.Y >= 300f || (CiRes.InStage && Array.IndexOf(stageHud, Prop(nameP, t, "Name")?.GetValue(o) as string) >= 0)) return false;
            if (logTree) { var key = "T|" + CiRes.Current + "|" + (Prop(nameP, t, "Name")?.GetValue(o) as string); if (logged.Add(key)) LogTree(o, 0, CiRes.Current); }
            // move the drawing, not the data: one renderer offset of 45 px around the whole part (positions untouched).
            // Moving positions broke parts with their own absolute positions (character select grid stayed) and parts in
            // sub-menus (moved twice), so the P1 marker / LB-RB row no longer matched the grid.
            var rr = Paris.Engine.Graphics.Renderer.Singleton;
            if (rr == null) return false;
            rr.Push(false, rr.CurrentPos + new Vector2(0, Shift), rr.CurrentViewport, rr.CurrentScale, false);
            canvasDepth++;
            const float cy0 = CY - 45f;   // screen centre in the part's own (unmoved) coordinates
            scaling = Array.IndexOf(scaleIn, CiRes.Current) >= 0;
            bgNames = !scaling && Array.IndexOf(bgNameScreens, CiRes.Current) >= 0;
            bgs.Clear(); FindBGs(o, 0);
            if (log && bgs.Count > 0 && logged.Add("FILL|" + CiRes.Current + "|" + (Prop(nameP, t, "Name")?.GetValue(o) as string)))
                Console.WriteLine("CI_FILL " + CiRes.Current + " " + (Prop(nameP, t, "Name")?.GetValue(o) as string) + " bgs=" + bgs.Count + " scaling=" + scaling);
            if (!scaling)
            {
                if (!noFill) foreach (var b in bgs) DrawFill(b, cy0, true);
                bgs.Clear();
            }
            foreach (var b in bgs)
            {
                var bt = b.O.GetType();
                var np = Prop(nrP, bt, "NonRecursivePosition") ?? Prop(posP, bt, "Position");
                var cur = (Vector3)np.GetValue(b.O);
                var abs = b.Pos;
                np.SetValue(b.O, new Vector3(cur.X + (abs.X - CX) * (K - 1f), cur.Y + (abs.Y - cy0) * (K - 1f), cur.Z));
                Prop(scaleP, bt, "Scale").SetValue(b.O, b.Scale * K);
            }
            frames.Push(new Frame { O = o, Bgs = new List<Saved>(bgs), Canvas = true });
            return true;
        }

        public static void End(object o)
        {
            if (frames.Count == 0) return;
            var f = frames.Pop();
            if (f.Hidden != null) { foreach (var h in f.Hidden) Prop(visP, h.GetType(), "Visible")?.SetValue(h, true); return; }
            if (f.Keep) { hudDepth--; return; }
            if (f.Hud) { hudDepth--; PopScaled(); return; }
            if (f.Scaled) { scaledDepth--; PopScaled(); return; }
            if (f.Cull) { foreach (var mo in culled) mo.Visible = true; culled.Clear(); return; }
            foreach (var b in f.Bgs)
            {
                var bt = b.O.GetType();
                Prop(scaleP, bt, "Scale").SetValue(b.O, b.Scale);
                var np = Prop(nrP, bt, "NonRecursivePosition") ?? Prop(posP, bt, "Position");
                np.SetValue(b.O, b.Rel);
            }
            if (f.Canvas) { canvasDepth--; PopScaled(); }
            else f.Pp?.SetValue(f.O, f.Pos);
        }
    }
}
