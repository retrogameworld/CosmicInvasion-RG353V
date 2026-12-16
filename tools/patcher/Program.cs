// CI-RG353V patcher: small, explicit IL patches to the player's own copy of the game's assemblies.
// usage: patcher <gameDir> <outDir> <CiHelpers.dll>    (texture conversion: patcher --textures, see TexConv.cs)
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class P
{
    static bool Skip(string k) => ("," + (Environment.GetEnvironmentVariable("CI_SKIP") ?? "") + ",").Contains("," + k + ",");
    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "--textures") return TexConv.Run(a);
        string game = a[0], outDir = a[1], helpersPath = a[2];
        Directory.CreateDirectory(outDir);
        var res = new DefaultAssemblyResolver();
        res.AddSearchDirectory(game);
        var rp = new ReaderParameters { AssemblyResolver = res, InMemory = true };
        var helpers = AssemblyDefinition.ReadAssembly(helpersPath, rp);
        var ciLock = helpers.MainModule.GetType("CiHelpers.CiLock");
        var enter1 = ciLock.Methods.Single(x => x.Name == "Enter" && x.Parameters.Count == 1);
        var enter2 = ciLock.Methods.Single(x => x.Name == "Enter" && x.Parameters.Count == 2);
        var pumpM = ciLock.Methods.Single(x => x.Name == "Pump");
        var gameResM = helpers.MainModule.GetType("CiHelpers.CiRes").Methods.Single(x => x.Name == "GameRes");

        // Section timers: "Assembly|Type|Method" -> CiProf.SecBegin/SecEnd(id) (CI_FPS only)
        // Section timers were diagnostic only: wrapping many engine methods broke Mono's JIT (device crash
        // at start-up 2026-12-12, Animator2d crash in the rig). Ship none; add entries only for a measured run.
        var secs = (Environment.GetEnvironmentVariable("CI_SECTIMERS") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var secBegin = helpers.MainModule.GetType("CiHelpers.CiProf").Methods.Single(x => x.Name == "SecBegin");
        var secEnd = helpers.MainModule.GetType("CiHelpers.CiProf").Methods.Single(x => x.Name == "SecEnd");
        var secName = helpers.MainModule.GetType("CiHelpers.CiProf").Methods.Single(x => x.Name == "SetName");
        void TimeSections(ModuleDefinition mod, string asmName)
        {
            for (int id = 0; id < secs.Length; id++)
            {
                var parts = secs[id].Split('|');
                if (parts[0] != asmName) continue;
                var t = mod.GetType(parts[1]);
                if (t == null) { Console.WriteLine("  (no type " + parts[1] + ")"); continue; }
                int n = 0;
                foreach (var md in t.Methods.Where(x => x.Name == parts[2] && x.HasBody))
                {
                    var il = md.Body.GetILProcessor();
                    var b = mod.ImportReference(secBegin); var e = mod.ImportReference(secEnd);
                    var f0 = md.Body.Instructions[0];
                    il.InsertBefore(f0, il.Create(OpCodes.Ldc_I4, id)); il.InsertBefore(f0, il.Create(OpCodes.Call, b));
                    foreach (var ret in md.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    {
                        var ld = il.Create(OpCodes.Ldc_I4, id);
                        il.InsertBefore(ret, ld); il.InsertBefore(ret, il.Create(OpCodes.Call, e));
                        foreach (var ins in md.Body.Instructions) if (ins.Operand == ret && ins != ld && ins.Next != ret) { }
                        foreach (var ins in md.Body.Instructions.ToList()) if (ins.Operand == ret && ins.OpCode.FlowControl != FlowControl.Return && ins != ld) ins.Operand = ld;
                        foreach (var h in md.Body.ExceptionHandlers) { if (h.HandlerEnd == ret) h.HandlerEnd = ld; if (h.TryEnd == ret) h.TryEnd = ld; }
                    }
                    n++;
                }
                Console.WriteLine($"  timing {parts[1]}.{parts[2]} ({n} overloads) as {id}");
            }
        }
        // names registered at Paris.Paris..cctor time is awkward: register from Game.exe's Paris.Update start instead
        foreach (var name in new[] { "ParisEngine.dll", "Game.exe" })
        {
            var asm = AssemblyDefinition.ReadAssembly(Path.Combine(game, name), rp);
            var m = asm.MainModule;
            var e1 = m.ImportReference(enter1); var e2 = m.ImportReference(enter2);
            int n = 0;
            foreach (var t in m.GetTypes())
                foreach (var md in t.Methods.Where(x => x.HasBody))
                    foreach (var ins in md.Body.Instructions)
                    {
                        if (ins.OpCode != OpCodes.Call || !(ins.Operand is MethodReference mr)) continue;
                        if (mr.DeclaringType.FullName != "System.Threading.Monitor" || mr.Name != "Enter") continue;
                        if (mr.Parameters.Count == 1) { ins.Operand = e1; n++; }
                        else if (mr.Parameters.Count == 2) { ins.Operand = e2; n++; }
                    }
            Console.WriteLine($"{name}: {n} Monitor.Enter calls -> CiLock.Enter");

            if (name == "Game.exe")
            {
                // Paris.Paris.Update / Draw: CiProf timers (CI_FPS only).
                var prof = helpers.MainModule.GetType("CiHelpers.CiProf");
                var paris = m.GetType("Paris.Paris");
                if (!Skip("prof")) {
                foreach (var pair in new[] { ("Update", "UpdateBegin", "UpdateEnd"), ("Draw", "DrawBegin", "DrawEnd") })
                {
                    var md = paris.Methods.Single(x => x.Name == pair.Item1 && x.Parameters.Count == 1);
                    var il = md.Body.GetILProcessor();
                    var b = m.ImportReference(prof.Methods.Single(x => x.Name == pair.Item2));
                    var e = m.ImportReference(prof.Methods.Single(x => x.Name == pair.Item3));
                    il.InsertBefore(md.Body.Instructions[0], il.Create(OpCodes.Call, b));
                    foreach (var ret in md.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    {
                        var c = il.Create(OpCodes.Call, e);
                        il.InsertBefore(ret, c);
                        // keep branches that targeted the ret landing on the timer call
                        foreach (var ins in md.Body.Instructions)
                            if (ins.Operand == ret && ins != c) ins.Operand = c;
                    }
                }
                Console.WriteLine("patched Paris.Update/Draw (CiProf)");
                }

                // Paris.Draw end: on-screen FPS counter (CiOsd.Draw(this))
                if (!Skip("osd")) {
                    var draw = paris.Methods.Single(x => x.Name == "Draw" && x.Parameters.Count == 1);
                    var osd = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiOsd").Methods.Single(x => x.Name == "Draw"));
                    var dil = draw.Body.GetILProcessor();
                    foreach (var ret in draw.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    {
                        var l0 = dil.Create(OpCodes.Ldarg_0);
                        dil.InsertBefore(ret, l0); dil.InsertBefore(ret, dil.Create(OpCodes.Call, osd));
                        foreach (var ins in draw.Body.Instructions.ToList()) if (ins.Operand == ret && ins.OpCode.FlowControl != FlowControl.Return && ins != l0) ins.Operand = l0;
                    }
                    Console.WriteLine("patched Paris.Draw (FPS counter)");
                }
                // Paris.Render: frame-level Renderer.Begin(clear, pos) / End() -> CiScale.FrameBegin/FrameEnd (frame drawn at 2x
                // into a render target, then filtered onto the screen: even letters instead of uneven 1.33x / 1.78x point scaling)
                if (!Skip("scale")) {
                    var prm = paris.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    var pins = prm.Body.Instructions;
                    var fb = pins.First(i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference mr && mr.Name == "Begin" && mr.DeclaringType.Name == "Renderer" && mr.Parameters.Count == 2);
                    var fe = pins.Last(i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference mr && mr.Name == "End" && mr.DeclaringType.Name == "Renderer" && mr.Parameters.Count == 0);
                    var cs = helpers.MainModule.GetType("CiHelpers.CiScale");
                    fb.OpCode = OpCodes.Call; fb.Operand = m.ImportReference(cs.Methods.Single(x => x.Name == "FrameBegin"));
                    fe.OpCode = OpCodes.Call; fe.Operand = m.ImportReference(cs.Methods.Single(x => x.Name == "FrameEnd"));
                    Console.WriteLine("patched Paris.Render: frame Begin/End -> CiScale (2x frame, filtered)");
                }
                // Paris.Update start: cheat menu input; skip the game's update while the menu is open.
                if (!Skip("poll")) {
                    var upd = paris.Methods.Single(x => x.Name == "Update" && x.Parameters.Count == 1);
                    var poll = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCheats").Methods.Single(x => x.Name == "Poll"));
                    var uil = upd.Body.GetILProcessor(); var f0 = upd.Body.Instructions[0];
                    uil.InsertBefore(f0, uil.Create(OpCodes.Call, poll));
                    uil.InsertBefore(f0, uil.Create(OpCodes.Brfalse, f0));
                    uil.InsertBefore(f0, uil.Create(OpCodes.Ret));
                    Console.WriteLine("patched Paris.Update (cheat menu)");
                }
                // Program.Main start: CiDiag.Init (exception reporting registered before NBug's handler, which blocks)
                if (!Skip("diag")) {
                    var prog = m.GetType("Paris.Program");
                    var mainM = prog.Methods.Single(x => x.Name == "Main");
                    var mil = mainM.Body.GetILProcessor();
                    mil.InsertBefore(mainM.Body.Instructions[0], mil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiDiag").Methods.Single(x => x.Name == "Init"))));
                    Console.WriteLine("patched Program.Main: CiDiag.Init first (exceptions printed before NBug)");
                }

                // Options (main menu and pause menu): hide the PC-only entries (window mode, resolution, VSync) and
                // vibration (rumble is switched off in this port). Options.Show sets vibration's Hidden per controller and
                // then calls selectionControl.RefreshPositioning(); our Hidden = true goes in right before that call.
                if (!Skip("pcopts")) {
                    var optT = m.GetType("Paris.Game.Menu.Options");
                    var show = optT.Methods.Single(x => x.Name == "Show");
                    var setHidden = show.Body.Instructions.Select(x => x.Operand as MethodReference).First(x => x != null && x.Name == "set_Hidden");
                    var refresh = show.Body.Instructions.Last(x => x.Operand is MethodReference r && r.Name == "RefreshPositioning");
                    var refreshStart = refresh.Previous;   // ldarg.2 (selectionControl)
                    var sil = show.Body.GetILProcessor(); int nHid = 0;
                    foreach (var fn in new[] { "_windowMode", "_resolutionScale", "_vsync", "_vibration" })
                    {
                        var fld = optT.Fields.Single(x => x.Name == fn);
                        var first = sil.Create(OpCodes.Ldarg_0);
                        sil.InsertBefore(refreshStart, first);
                        sil.InsertBefore(refreshStart, sil.Create(OpCodes.Ldfld, fld));
                        sil.InsertBefore(refreshStart, sil.Create(OpCodes.Ldc_I4_1));
                        sil.InsertBefore(refreshStart, sil.Create(OpCodes.Callvirt, setHidden));
                        nHid++;
                    }
                    // branches that jumped to the RefreshPositioning call now land on our first instruction
                    var newStart = show.Body.Instructions[show.Body.Instructions.IndexOf(refreshStart) - 4 * nHid];
                    foreach (var ins in show.Body.Instructions)
                        if (ins.Operand == refreshStart && ins.OpCode.FlowControl != FlowControl.Next) ins.Operand = newStart;
                    Console.WriteLine("patched Options.Show: " + nHid + " PC-only/unused entries hidden (window mode, resolution, VSync, vibration)");
                }

                // Online menu ("Y Party Up": create party, invites, join friends, crossplay; needs Steam/Epic online, absent
                // here): MultiplayerDash.Visible always stays false. Its Render and RequestOpen (Y) both need Visible, so the
                // prompt, the online-state icon (top left) and the menu are gone. Menus still set it; the setter ignores it.
                if (!Skip("noonline")) {
                    var mdT = m.GetType("Paris.Game.Menu.MultiplayerDash");
                    var setV = mdT.Methods.Single(x => x.Name == "set_Visible");
                    var ld = setV.Body.Instructions.Single(x => x.OpCode == OpCodes.Ldarg_1);
                    ld.OpCode = OpCodes.Ldc_I4_0;
                    Console.WriteLine("patched MultiplayerDash.Visible: online menu hidden");
                }

                // News : the corner widget (X + icon, top left of the main menu), the X press that opens it
                // and the automatic opening when there is unseen news. News.ShowWidget -> HideWidget; News.AutoOpen setter
                // stores false; MainMenu.Tick's IsJustReleased(MenuActionX) test -> false.
                if (!Skip("nonews")) {
                    var nwT = m.GetType("Paris.Game.Menu.News");
                    var showW = nwT.Methods.Single(x => x.Name == "ShowWidget");
                    var hideW = nwT.Methods.Single(x => x.Name == "HideWidget");
                    var wil = showW.Body.GetILProcessor(); var w0 = showW.Body.Instructions[0];
                    wil.InsertBefore(w0, wil.Create(OpCodes.Ldarg_0));
                    wil.InsertBefore(w0, wil.Create(OpCodes.Call, hideW));
                    wil.InsertBefore(w0, wil.Create(OpCodes.Ret));
                    var setAO = nwT.Methods.Single(x => x.Name == "set_AutoOpen");
                    setAO.Body.Instructions.Single(x => x.OpCode == OpCodes.Ldarg_1).OpCode = OpCodes.Ldc_I4_0;
                    var mmTick = m.GetType("Paris.Game.Menu.MainMenu").Methods.Single(x => x.Name == "Tick" && x.Parameters.Count == 1);
                    var ijr = mmTick.Body.Instructions.Single(x => x.Operand is MethodReference r && r.Name == "IsJustReleased");
                    var ijrM = (MethodReference)ijr.Operand; int pops = ijrM.Parameters.Count + (ijrM.HasThis ? 1 : 0);
                    var til = mmTick.Body.GetILProcessor();
                    ijr.OpCode = OpCodes.Pop; ijr.Operand = null;
                    var after = ijr;
                    for (int k = 1; k < pops; k++) { var p = til.Create(OpCodes.Pop); til.InsertAfter(after, p); after = p; }
                    til.InsertAfter(after, til.Create(OpCodes.Ldc_I4_0));
                    Console.WriteLine("patched News: widget hidden, no auto-open, X on the main menu opens nothing (" + pops + " pops)");
                }

                // Version number at the top right of the main menu : the text set into
                // _versionNumber (ldfld _versionNumber; <value>; set_StringValue) becomes "".
                if (!Skip("noversion")) {
                    int nVer = 0;
                    foreach (var vm in m.GetType("Paris.Game.Menu.MainMenu").Methods.Where(x => x.HasBody))
                    {
                        var vi = vm.Body.Instructions;
                        for (int k = 0; k + 2 < vi.Count; k++)
                            if (vi[k].OpCode == OpCodes.Ldfld && vi[k].Operand is FieldReference vf && vf.Name == "_versionNumber"
                                && vi[k + 2].Operand is MethodReference vs && vs.Name == "set_StringValue")
                            { vi[k + 1].OpCode = OpCodes.Ldstr; vi[k + 1].Operand = ""; nVer++; }
                    }
                    Console.WriteLine("patched MainMenu: version number blank (" + nVer + ")");
                }

                // MainHUD states: HUD menus in the 16:9 view, normal play in 4:3 (CiRes.OnHudState).
                var hud = m.GetType("Paris.Game.HUD.MainHUD");
                var onHud = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiRes").Methods.Single(x => x.Name == "OnHudState"));
                foreach (var st in Skip("hud") ? new string[0] : new[] { "StateIdle", "StatePaused", "StateOptions", "StateMoveList", "StateWaitForPopup", "StateEndResults", "StateGameOver" })
                {
                    var sp = hud.Methods.Single(x => x.Name == st);
                    var pil = sp.Body.GetILProcessor(); var f0 = sp.Body.Instructions[0];
                    pil.InsertBefore(f0, pil.Create(OpCodes.Ldarg_1));
                    pil.InsertBefore(f0, pil.Create(st == "StateIdle" ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0));
                    pil.InsertBefore(f0, pil.Create(OpCodes.Call, onHud));
                }
                Console.WriteLine("patched MainHUD states (HUD menus 16:9)");

                // CameraBlockTrigger: authored 480x270 arenas in the 4:3 view (CiCam; the levels could lock up without it)
                if (!Skip("cam")) {
                    var cam = helpers.MainModule.GetType("CiHelpers.CiCam");
                    MethodReference Cam(string nm) => m.ImportReference(cam.Methods.Single(x => x.Name == nm));
                    var cbt = m.GetType("Paris.Game.Triggers.CameraBlockTrigger");
                    var gz = cbt.Methods.Single(x => x.Name == "get_Zone");
                    var zres = gz.Body.Instructions.Single(x => x.Operand is MethodReference mz && mz.Name == "get_GameResolution");
                    gz.Body.GetILProcessor().InsertAfter(zres, Instruction.Create(OpCodes.Call, Cam("ZoneRes")));
                    var fl = cbt.Methods.Single(x => x.Name == "FindCamBlockZoneLimits"); int nl = 0;
                    foreach (var x in fl.Body.Instructions)
                        if (x.Operand is MethodReference mg && mg.Name == "GetClosestPos" && mg.DeclaringType.Name == "WaypointContainer" && mg.Parameters.Count == 3)
                        { x.OpCode = OpCodes.Call; x.Operand = Cam("LimitPos"); nl++; }
                    var sa = cbt.Methods.Single(x => x.Name == "StateActivating");
                    var mid = sa.Body.Instructions.Single(x => x.OpCode == OpCodes.Ldfld && ((FieldReference)x.Operand).Name == "_midPointRatio");
                    var cmp = mid.Next;
                    if (cmp.OpCode != OpCodes.Bne_Un_S && cmp.OpCode != OpCodes.Bne_Un || nl != 4) throw new Exception("CameraBlockTrigger: unexpected IL " + cmp + " / " + nl);
                    cmp.OpCode = OpCodes.Brfalse;
                    sa.Body.GetILProcessor().InsertAfter(mid, Instruction.Create(OpCodes.Call, Cam("Near")));
                    Console.WriteLine("patched CameraBlockTrigger: authored arenas in the 4:3 view (CiCam)");
                }

                // Hazard.TrySetupWarning: traps without a body outside the (narrower) view crashed (CiCam.WarnOnGround)
                if (!Skip("hazard")) {
                    var ts = m.GetType("Paris.Game.Actor.Hazard").Methods.Single(x => x.Name == "TrySetupWarning");
                    var ti = ts.Body.Instructions; var til = ts.Body.GetILProcessor();
                    var has = ti.Single(x => x.Operand is MethodReference mh && mh.Name == "Contains" && mh.DeclaringType.Name == "Rectangle");
                    var body = (MethodReference)ti.First(x => x.Operand is MethodReference mb && mb.Name == "get_BodyComponent").Operand;
                    var off = has.Next.Next;                       // brfalse off; ldarg.0; ldfld _warning ... : "off" is the branch target
                    if (has.Next.OpCode != OpCodes.Brfalse_S && has.Next.OpCode != OpCodes.Brfalse) throw new Exception("Hazard.TrySetupWarning: unexpected IL " + has.Next);
                    off = (Instruction)has.Next.Operand;
                    var c0 = til.Create(OpCodes.Ldarg_0); var c1 = til.Create(OpCodes.Call, body);
                    var c2 = til.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCam").Methods.Single(x => x.Name == "WarnOnGround")));
                    til.InsertAfter(has, c0); til.InsertAfter(c0, c1); til.InsertAfter(c1, c2);
                    // off-screen branch: no body and no early warning wanted -> no warning (return false)
                    var retFalse = ti[ti.Count - 2];
                    if (retFalse.OpCode != OpCodes.Ldc_I4_0) throw new Exception("Hazard.TrySetupWarning: unexpected end");
                    var g0 = til.Create(OpCodes.Ldarg_0); var g1 = til.Create(OpCodes.Call, body); var g2 = til.Create(OpCodes.Brfalse, retFalse);
                    til.InsertBefore(off, g0); til.InsertBefore(off, g1); til.InsertBefore(off, g2);
                    foreach (var x in ti) if (x.Operand == off && x != g0) x.Operand = g0;
                    foreach (var x in ti) if (x.OpCode == OpCodes.Brfalse_S) x.OpCode = OpCodes.Brfalse;
                    Console.WriteLine("patched Hazard.TrySetupWarning (traps without a body)");
                }

                // MainHUD.Render: the Castle Doom siege / battery gauge parts it draws itself (from the GameMode check to the
                // cheat check) between CiMenu43.HudDirectBegin/End, so they get the same 3/4 fit as their frames.
                // Branches into the block start / to the block end are moved onto the inserted calls.
                if (!Skip("hudfit")) {
                    var hr = hud.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    var ins = hr.Body.Instructions;
                    int ga = -1, gb = -1;
                    for (int i = 0; i + 1 < ins.Count; i++)
                        if (ga < 0 && ins[i].Operand is MethodReference m1 && m1.Name == "get_Singleton" && m1.DeclaringType.Name == "GameInfo"
                            && ins[i + 1].Operand is MethodReference m2 && m2.Name == "get_GameMode") ga = i;
                        else if (ga >= 0 && gb < 0 && ins[i].Operand is MethodReference m3 && m3.Name == "get_Singleton" && m3.DeclaringType.Name == "CheatManager") gb = i;
                    if (ga < 0 || gb < 0) throw new Exception("MainHUD.Render: gauge block not found");
                    var hil = hr.Body.GetILProcessor();
                    var first = ins[ga]; var after = ins[gb];
                    var cb = hil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMenu43").Methods.Single(x => x.Name == "HudDirectBegin")));
                    var ce = hil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMenu43").Methods.Single(x => x.Name == "HudDirectEnd")));
                    hil.InsertBefore(first, cb); hil.InsertBefore(after, ce);
                    foreach (var x in hr.Body.Instructions)
                    {
                        if (x == cb || x == ce) continue;
                        if (x.Operand == first) x.Operand = cb;
                        else if (x.Operand == after) x.Operand = ce;
                        else if (x.Operand is Instruction[] sw) for (int k = 0; k < sw.Length; k++) { if (sw[k] == first) sw[k] = cb; else if (sw[k] == after) sw[k] = ce; }
                    }
                    Console.WriteLine("patched MainHUD.Render: gauge block IL_" + first.Offset.ToString("x4") + "..IL_" + after.Offset.ToString("x4") + " fitted (CiMenu43)");
                }

                // Parts screens draw themselves (not through their menu list) get the same 4:3 placement as the rest:
                // CiMenu43.DirectBegin/End around everything after base MenuContext.Render in these screens, and around
                // MainHUD's _charContainer.Render (join / hero panel in stages).
                if (!Skip("direct")) {
                    var dB = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMenu43").Methods.Single(x => x.Name == "DirectBegin"));
                    var dE = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMenu43").Methods.Single(x => x.Name == "DirectEnd"));
                    foreach (var tn in new[] { "Paris.Game.Menu.CharacterSelect", "Paris.Game.Menu.CorpsFiles", "Paris.Game.Menu.CreditsMenu", "Paris.Game.Menu.News", "Paris.Game.Menu.FilterAgency" })
                    {
                        var rm = m.GetType(tn).Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                        var ril = rm.Body.GetILProcessor();
                        var bc = rm.Body.Instructions.First(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.Name == "Render" && mr.DeclaringType.Name == "MenuContext");
                        ril.InsertAfter(bc, ril.Create(OpCodes.Call, dB));
                        foreach (var r in rm.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                        { r.OpCode = OpCodes.Call; r.Operand = dE; ril.InsertAfter(r, ril.Create(OpCodes.Ret)); }
                    }
                    var hr2 = hud.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    var ins2 = hr2.Body.Instructions;
                    int ci = -1;
                    for (int i = 1; i + 1 < ins2.Count; i++)
                        if (ins2[i].OpCode == OpCodes.Ldfld && ((FieldReference)ins2[i].Operand).Name == "_charContainer"
                            && ins2[i + 1].Operand is MethodReference cr && cr.Name == "Render" && ins2[i - 1].OpCode == OpCodes.Ldarg_0) { ci = i; break; }
                    if (ci < 0) throw new Exception("MainHUD.Render: _charContainer.Render not found");
                    var h2 = hr2.Body.GetILProcessor();
                    var ld = ins2[ci - 1]; var call = ins2[ci + 1];
                    var b2 = h2.Create(OpCodes.Call, dB);
                    h2.InsertBefore(ld, b2); h2.InsertAfter(call, h2.Create(OpCodes.Call, dE));
                    foreach (var x in hr2.Body.Instructions)
                    {
                        if (x == b2) continue;
                        if (x.Operand == ld) x.Operand = b2;
                        else if (x.Operand is Instruction[] sw) for (int k = 0; k < sw.Length; k++) if (sw[k] == ld) sw[k] = b2;
                    }
                    Console.WriteLine("patched direct draws: CharacterSelect/CorpsFiles/CreditsMenu/News/FilterAgency.Render + MainHUD _charContainer (CiMenu43.DirectBegin/End)");
                }
                // Crowd extras: BasicShadowAnimatedGameObject draws (Render override added, RenderShadow prefix) skip hidden ones
                if (!Skip("crowd"))
                {
                    var bs = m.GetType("Paris.Game.Actor.BasicShadowAnimatedGameObject");
                    var hid = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCrowd").Methods.Single(x => x.Name == "Hidden"));
                    int nc = 0;
                    foreach (var mn in new[] { "Render", "RenderShadow", "RenderFlat" })
                    {
                        var own = bs.Methods.SingleOrDefault(x => x.Name == mn && x.Parameters.Count == 0);
                        if (own == null)
                        {
                            // find the inherited virtual and add an override that calls it
                            MethodReference baseM = null; var bt = bs.BaseType;
                            while (bt != null && baseM == null)
                            {
                                var td = bt.Resolve();
                                var bm = td.Methods.SingleOrDefault(x => x.Name == mn && x.Parameters.Count == 0 && x.IsVirtual);
                                if (bm != null) baseM = m.ImportReference(bm); else bt = td.BaseType;
                            }
                            if (baseM == null) continue;
                            own = new MethodDefinition(mn, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig, m.TypeSystem.Void);
                            var oil = own.Body.GetILProcessor();
                            oil.Append(oil.Create(OpCodes.Ldarg_0)); oil.Append(oil.Create(OpCodes.Call, baseM)); oil.Append(oil.Create(OpCodes.Ret));
                            bs.Methods.Add(own);
                        }
                        var cil = own.Body.GetILProcessor(); var c0 = own.Body.Instructions[0];
                        cil.InsertBefore(c0, cil.Create(OpCodes.Ldarg_0)); cil.InsertBefore(c0, cil.Create(OpCodes.Call, hid));
                        cil.InsertBefore(c0, cil.Create(OpCodes.Brfalse, c0)); cil.InsertBefore(c0, cil.Create(OpCodes.Ret));
                        nc++;
                    }
                    Console.WriteLine($"patched BasicShadowAnimatedGameObject: {nc} draw methods skip hidden crowd extras (CiCrowd)");
                }
                // LogoScreen: logo durations (5, 5, 2 s) -> CiMisc.LogoTime (a flash unless CI_LOGOS=1)
                if (!Skip("logos"))
                {
                    var ls = m.GetType("Paris.Game.Menu.LogoScreen");
                    var cctor = ls.Methods.Single(x => x.Name == ".cctor");
                    var lt = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMisc").Methods.Single(x => x.Name == "LogoTime"));
                    var ci = cctor.Body.GetILProcessor(); int nlg = 0;
                    foreach (var ins in cctor.Body.Instructions.ToList())
                        if (ins.OpCode == OpCodes.Newobj && ins.Operand is MethodReference ctor && ctor.DeclaringType.Name == "LogoInfo")
                        {
                            // walk back to the duration argument (5th parameter, a float constant)
                            // find the ldc.r4 that is the duration: the first ldc.r4 after the Vector2 ctor (position)
                            var p = ins; while (p != null && !(p.OpCode == OpCodes.Newobj && ((MethodReference)p.Operand).DeclaringType.Name == "Vector2")) p = p.Previous;
                            var dur = p.Next; if (dur.OpCode != OpCodes.Ldc_R4) throw new Exception("logo duration not found: " + dur);
                            ci.InsertAfter(dur, ci.Create(OpCodes.Call, lt)); nlg++;
                        }
                    Console.WriteLine($"patched LogoScreen: {nlg} logo durations (CiMisc.LogoTime)");
                }
            }
            if (name == "ParisEngine.dll")
            {
                // CiAudio: FMOD setup knobs + DSP report (AudioManager.InternalInitalize)
                if (!Skip("audio"))
                {
                    var am = m.GetType("Paris.Engine.Audio.AudioManager");
                    var ii = am.Methods.Single(x => x.Name == "InternalInitalize");
                    var ca = helpers.MainModule.GetType("CiHelpers.CiAudio");
                    var fStudio = am.Fields.Single(f => f.Name == "_studioSystem");
                    var fCore = am.Fields.Single(f => f.Name == "_coreSystem");
                    var hStudio = m.ImportReference(fStudio.FieldType.Resolve().Fields.Single(f => f.Name == "handle"));
                    var hCore = m.ImportReference(fCore.FieldType.Resolve().Fields.Single(f => f.Name == "handle"));
                    var ail = ii.Body.GetILProcessor(); var ains = ii.Body.Instructions;
                    var gc = ains.First(i => i.Operand is MethodReference mr && mr.Name == "getCoreSystem");
                    var at = gc.Next; if (at.OpCode == OpCodes.Pop) at = at.Next;
                    ail.InsertBefore(at, ail.Create(OpCodes.Ldarg_0));
                    ail.InsertBefore(at, ail.Create(OpCodes.Ldflda, fCore));
                    ail.InsertBefore(at, ail.Create(OpCodes.Ldfld, hCore));
                    ail.InsertBefore(at, ail.Create(OpCodes.Call, m.ImportReference(ca.Methods.Single(x => x.Name == "PreInit"))));
                    var init = ains.First(i => i.Operand is MethodReference mr && mr.Name == "initialize");
                    var flagsArg = init.Previous.Previous; // core flags (before the IntPtr extradriverdata)
                    Console.WriteLine($"  FMOD initialize core flags arg: {flagsArg.OpCode} {flagsArg.Operand}");
                    ail.InsertAfter(flagsArg, ail.Create(OpCodes.Call, m.ImportReference(ca.Methods.Single(x => x.Name == "CoreFlags"))));
                    var last = ains.Last(i => i.OpCode == OpCodes.Ret);
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldarg_0));
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldflda, fStudio));
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldfld, hStudio));
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldarg_0));
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldflda, fCore));
                    ail.InsertBefore(last, ail.Create(OpCodes.Ldfld, hCore));
                    ail.InsertBefore(last, ail.Create(OpCodes.Call, m.ImportReference(ca.Methods.Single(x => x.Name == "PostInit"))));
                    Console.WriteLine("patched AudioManager.InternalInitalize (CiAudio)");
                }

                // Lazy FMOD event instances: SoundEventInstance.Init created one instance per event (thousands; each keeps
                // its DSP group in FMOD's mix graph, ~1 core on the RK3566). Now created on first Play/SetParameter/Volume.
                if (!Skip("lazyfmod"))
                {
                    var se = m.GetType("Paris.Engine.Audio.SoundEventInstance");
                    var init = se.Methods.Single(x => x.Name == "Init");
                    var fInst = se.Fields.Single(f => f.Name == "_instance");
                    var hInst = m.ImportReference(fInst.FieldType.Resolve().Fields.Single(f => f.Name == "handle"));
                    var iins = init.Body.Instructions;
                    var create = iins.Single(i => i.Operand is MethodReference mr && mr.Name == "createInstance");
                    var setUD = iins.Single(i => i.Operand is MethodReference mr && mr.Name == "setUserData");
                    var setCB = iins.Single(i => i.Operand is MethodReference mr && mr.Name == "setCallback");
                    var toPtr = (MethodReference)iins.Single(i => i.Operand is MethodReference mr && mr.Name == "op_Explicit" && mr.DeclaringType.FullName == "System.IntPtr").Operand;
                    var cbFlags = setCB.Previous; // ldc.i4 STOPPED|TIMELINE_MARKER
                    if (cbFlags.OpCode.Code != Code.Ldc_I4 && cbFlags.OpCode.Code != Code.Ldc_I4_S) throw new Exception("setCallback flags: " + cbFlags);
                    int flags = Convert.ToInt32(cbFlags.Operand);
                    var getDesc = se.Methods.Single(x => x.Name == "get_Description");
                    var getMusic = se.Methods.Single(x => x.Name == "get_IsMusic");
                    var fId = se.Fields.Single(f => f.Name == "_soundEventID");
                    var fCb = se.Fields.Single(f => f.Name == "_eventCallback");
                    // new method CiEnsure()
                    var ens = new MethodDefinition("CiEnsure", MethodAttributes.Public | MethodAttributes.HideBySig, m.TypeSystem.Void);
                    var tmp = new VariableDefinition(getDesc.ReturnType); ens.Body.Variables.Add(tmp); ens.Body.InitLocals = true;
                    var e = ens.Body.GetILProcessor(); var end = e.Create(OpCodes.Ret);
                    e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldflda, fInst)); e.Append(e.Create(OpCodes.Ldfld, hInst)); e.Append(e.Create(OpCodes.Brtrue, end));
                    e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Call, getDesc)); e.Append(e.Create(OpCodes.Stloc, tmp));
                    e.Append(e.Create(OpCodes.Ldloca, tmp)); e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldflda, fInst));
                    e.Append(e.Create(OpCodes.Call, (MethodReference)create.Operand)); e.Append(e.Create(OpCodes.Pop));
                    e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Call, getMusic)); e.Append(e.Create(OpCodes.Brtrue, end));
                    e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldflda, fInst)); e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldfld, fId));
                    e.Append(e.Create(OpCodes.Call, toPtr)); e.Append(e.Create(OpCodes.Call, (MethodReference)setUD.Operand)); e.Append(e.Create(OpCodes.Pop));
                    e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldflda, fInst)); e.Append(e.Create(OpCodes.Ldarg_0)); e.Append(e.Create(OpCodes.Ldfld, fCb));
                    e.Append(e.Create(OpCodes.Ldc_I4, flags)); e.Append(e.Create(OpCodes.Call, (MethodReference)setCB.Operand)); e.Append(e.Create(OpCodes.Pop));
                    e.Append(end);
                    se.Methods.Add(ens);
                    // Init: no instance (createInstance -> pop both refs, push RESULT.OK); with CI_FMOD_EAGER=1 CiEnsure() at the end
                    var iil = init.Body.GetILProcessor();
                    iil.InsertBefore(create, iil.Create(OpCodes.Pop)); iil.InsertBefore(create, iil.Create(OpCodes.Pop));
                    create.OpCode = OpCodes.Ldc_I4_0; create.Operand = null;
                    var iret = iins.Last(i => i.OpCode == OpCodes.Ret);
                    var skipE = iil.Create(OpCodes.Nop); iil.InsertBefore(iret, skipE);
                    iil.InsertBefore(skipE, iil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiAudio").Methods.Single(x => x.Name == "get_Eager"))));
                    iil.InsertBefore(skipE, iil.Create(OpCodes.Brfalse, skipE));
                    iil.InsertBefore(skipE, iil.Create(OpCodes.Ldarg_0));
                    iil.InsertBefore(skipE, iil.Create(OpCodes.Call, ens));
                    // first use creates it
                    foreach (var lzName in new[] { "Play", "SetParameter", "set_Volume" })
                    {
                        var mt = se.Methods.Single(x => x.Name == lzName);
                        var mil = mt.Body.GetILProcessor(); var first = mt.Body.Instructions[0];
                        mil.InsertBefore(first, mil.Create(OpCodes.Ldarg_0)); mil.InsertBefore(first, mil.Create(OpCodes.Call, ens));
                    }
                    // not created yet = stopped
                    var gs = se.Methods.Single(x => x.Name == "get_IsStopped");
                    var gil = gs.Body.GetILProcessor(); var g0 = gs.Body.Instructions[0];
                    gil.InsertBefore(g0, gil.Create(OpCodes.Ldarg_0)); gil.InsertBefore(g0, gil.Create(OpCodes.Ldflda, fInst)); gil.InsertBefore(g0, gil.Create(OpCodes.Ldfld, hInst));
                    gil.InsertBefore(g0, gil.Create(OpCodes.Brtrue, g0)); gil.InsertBefore(g0, gil.Create(OpCodes.Ldc_I4_1)); gil.InsertBefore(g0, gil.Create(OpCodes.Ret));
                    Console.WriteLine($"patched SoundEventInstance: lazy FMOD instances (callback flags {flags})");
                }

                // CiFast: LocManager IndexOf -> dictionary index; Helpers.GetType -> cached
                if (!Skip("fast"))
                {
                    var cf = helpers.MainModule.GetType("CiHelpers.CiLoc");
                    var locIx = m.ImportReference(cf.Methods.Single(x => x.Name == "IndexOf"));
                    var lm = m.GetType("Paris.Engine.Localisation.LocManager");
                    int nl2 = 0;
                    foreach (var meth in lm.Methods.Where(x => x.HasBody))
                        foreach (var ins in meth.Body.Instructions)
                            if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) && ins.Operand is MethodReference mr && mr.Name == "IndexOf"
                                && mr.DeclaringType.FullName == "System.Collections.Generic.List`1<System.String>" && mr.Parameters.Count == 1)
                            { ins.OpCode = OpCodes.Call; ins.Operand = locIx; nl2++; }
                    var ct = helpers.MainModule.GetType("CiHelpers.CiTypes");
                    var hp = m.GetType("Paris.Engine.Helper.Helpers");
                    var gt = hp.Methods.Single(x => x.Name == "GetType" && x.IsStatic && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.FullName == "System.String");
                    var proj = hp.Fields.Single(f => f.Name == "PROJECT_NAME");
                    var tl = new VariableDefinition(gt.ReturnType); gt.Body.Variables.Add(tl); gt.Body.InitLocals = true;
                    var tp = gt.Body.GetILProcessor(); var g0 = gt.Body.Instructions[0];
                    foreach (var r in gt.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    {
                        tp.InsertBefore(r, tp.Create(OpCodes.Ldarg_0)); tp.InsertBefore(r, tp.Create(OpCodes.Ldsfld, proj));
                        tp.InsertBefore(r, tp.Create(OpCodes.Call, m.ImportReference(ct.Methods.Single(x => x.Name == "Put"))));
                    }
                    tp.InsertBefore(g0, tp.Create(OpCodes.Ldarg_0)); tp.InsertBefore(g0, tp.Create(OpCodes.Ldsfld, proj)); tp.InsertBefore(g0, tp.Create(OpCodes.Ldloca, tl));
                    tp.InsertBefore(g0, tp.Create(OpCodes.Call, m.ImportReference(ct.Methods.Single(x => x.Name == "TryGet"))));
                    tp.InsertBefore(g0, tp.Create(OpCodes.Brfalse, g0)); tp.InsertBefore(g0, tp.Create(OpCodes.Ldloc, tl)); tp.InsertBefore(g0, tp.Create(OpCodes.Ret));
                    Console.WriteLine($"patched LocManager ({nl2} IndexOf) + Helpers.GetType cache (CiFast)");
                }

                // GameObjectLayer sort tie-break (same Y): name compare culture-aware -> ordinal (Mono's collation is slow;
                // only the order of two objects at exactly the same height can differ)
                if (!Skip("ordinal"))
                {
                    var gol = m.GetType("Paris.Engine.Graphics.Playfield.GameObjectLayer");
                    var ord = m.ImportReference(typeof(string).GetMethod("CompareOrdinal", new[] { typeof(string), typeof(string) }));
                    int no = 0;
                    foreach (var t in new[] { gol }.Concat(gol.NestedTypes))
                        foreach (var meth in t.Methods.Where(x => x.HasBody))
                            foreach (var ins in meth.Body.Instructions)
                                if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) && ins.Operand is MethodReference mr && mr.Name == "CompareTo"
                                    && mr.DeclaringType.FullName == "System.String" && mr.Parameters.Count == 1 && mr.Parameters[0].ParameterType.FullName == "System.String")
                                { ins.OpCode = OpCodes.Call; ins.Operand = ord; no++; }
                    Console.WriteLine($"patched GameObjectLayer: {no} string.CompareTo -> CompareOrdinal");
                }

                // GameMenu.Render: each top-level object drawn through CiMenu43.RenderObject (4:3 front-end menus)
                if (!Skip("menu43"))
                {
                    var gm = m.GetType("Paris.Engine.Menu.GameMenu");
                    var gr = gm.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    var cmt = helpers.MainModule.GetType("CiHelpers.CiMenu43");
                    var mBegin = m.ImportReference(cmt.Methods.Single(x => x.Name == "Begin"));
                    var mEnd = m.ImportReference(cmt.Methods.Single(x => x.Name == "End"));
                    var gil2 = gr.Body.GetILProcessor(); int nr = 0;
                    foreach (var ins in gr.Body.Instructions.ToList())
                        if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) && ins.Operand is MethodReference mr && mr.Name == "Render" && mr.Parameters.Count == 0)
                        {
                            // [obj] dup; Begin; brfalse PLAIN; dup; callvirt Render; End; br NEXT; PLAIN: callvirt Render; NEXT:
                            var plain = gil2.Create(OpCodes.Callvirt, mr); var next = ins.Next;
                            gil2.InsertBefore(ins, gil2.Create(OpCodes.Dup));
                            gil2.InsertBefore(ins, gil2.Create(OpCodes.Call, mBegin));
                            gil2.InsertBefore(ins, gil2.Create(OpCodes.Brfalse, plain));
                            gil2.InsertBefore(ins, gil2.Create(OpCodes.Dup));
                            ins.OpCode = OpCodes.Callvirt;
                            gil2.InsertAfter(ins, gil2.Create(OpCodes.Call, mEnd));
                            var after = ins.Next; // the End call
                            gil2.InsertAfter(after, gil2.Create(OpCodes.Br, next));
                            gil2.InsertAfter(after.Next, plain);
                            nr++;
                        }
                    Console.WriteLine($"patched GameMenu.Render: {nr} object draws -> CiMenu43");
                }

                // CI_LOADLOG: time ContextManager.LoadContent<T>(string, bool, bool) (main-thread loads > 5 ms are printed)
                if (!Skip("loadlog"))
                {
                    var cmL = m.GetType("Paris.Engine.Context.ContextManager");
                    var lcm = cmL.Methods.Single(x => x.Name == "LoadContent" && x.Parameters.Count == 3 && x.HasGenericParameters);
                    var cst = helpers.MainModule.GetType("CiHelpers.CiStats");
                    var lb = m.ImportReference(cst.Methods.Single(x => x.Name == "LoadBegin")); var le = m.ImportReference(cst.Methods.Single(x => x.Name == "LoadEnd"));
                    var tv = new VariableDefinition(m.TypeSystem.Int64); lcm.Body.Variables.Add(tv); lcm.Body.InitLocals = true;
                    var lil2 = lcm.Body.GetILProcessor(); var l0 = lcm.Body.Instructions[0];
                    lil2.InsertBefore(l0, lil2.Create(OpCodes.Call, lb)); lil2.InsertBefore(l0, lil2.Create(OpCodes.Stloc, tv));
                    foreach (var r in lcm.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    {   // keep branch targets: the ret becomes the first instruction of the epilogue
                        r.OpCode = OpCodes.Ldloc; r.Operand = tv;
                        var a1 = lil2.Create(OpCodes.Ldarg_1); var a2 = lil2.Create(OpCodes.Call, le); var a3 = lil2.Create(OpCodes.Ret);
                        lil2.InsertAfter(r, a1); lil2.InsertAfter(a1, a2); lil2.InsertAfter(a2, a3);
                    }
                    Console.WriteLine("patched ContextManager.LoadContent<T> (CI_LOADLOG timing)");
                }

                // CiZip: Ionic.Zlib inflation -> native zlib (start-up time)
                if (!Skip("zip"))
                {
                    var zipOpen = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiZip").Methods.Single(x => x.Name == "Open"));
                    int nz = 0;
                    foreach (var t in m.GetTypes())
                        foreach (var meth in t.Methods.Where(x => x.HasBody))
                            foreach (var ins in meth.Body.Instructions)
                                if (ins.OpCode == OpCodes.Newobj && ins.Operand is MethodReference ctor && ctor.DeclaringType.FullName == "Ionic.Zlib.DeflateStream"
                                    && ctor.Parameters.Count == 2 && ctor.Parameters[0].ParameterType.FullName == "System.IO.Stream")
                                {
                                    var nx = ins.Next;
                                    Console.WriteLine($"  zlib site {t.Name}.{meth.Name}: next {nx?.OpCode} {nx?.Operand}");
                                    ins.OpCode = OpCodes.Call; ins.Operand = zipOpen; nz++;
                                }
                    Console.WriteLine($"patched {nz} Ionic DeflateStream sites (CiZip)");
                }

                // Threading.Run() (main thread, called while it spins on the content lock): pump first.
                var thr = m.GetType("Microsoft.Xna.Framework.Threading");
                var run = thr.Methods.Single(x => x.Name == "Run" && x.Parameters.Count == 0 && x.IsStatic);
                var il = run.Body.GetILProcessor();
                il.InsertBefore(run.Body.Instructions[0], il.Create(OpCodes.Call, m.ImportReference(pumpM)));
                Console.WriteLine("patched Threading.Run");

                // CheatManager.IsActive/GetValue (retail stubs returning false/0) -> CiCheats
                if (!Skip("cheats")) {
                    var chm = m.GetType("Paris.Engine.Menu.CheatManager");
                    foreach (var nm in new[] { "IsActive", "GetValue" })
                    {
                        var md = chm.Methods.Single(x => x.Name == nm && x.Parameters.Count == 1);
                        var target = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCheats").Methods.Single(x => x.Name == nm));
                        md.Body.Instructions.Clear(); md.Body.ExceptionHandlers.Clear(); md.Body.Variables.Clear();
                        var cil = md.Body.GetILProcessor();
                        cil.Append(cil.Create(OpCodes.Ldarg_1)); cil.Append(cil.Create(OpCodes.Call, target)); cil.Append(cil.Create(OpCodes.Ret));
                    }
                    // DoAction(int) (retail: empty) -> CiCheats.DoAction: sends the game's cheat message (auto-kill)
                    var da = chm.Methods.Single(x => x.Name == "DoAction" && x.Parameters.Count == 1);
                    da.Body.Instructions.Clear(); da.Body.ExceptionHandlers.Clear(); da.Body.Variables.Clear();
                    var dil = da.Body.GetILProcessor();
                    dil.Append(dil.Create(OpCodes.Ldarg_1));
                    dil.Append(dil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCheats").Methods.Single(x => x.Name == "DoAction"))));
                    dil.Append(dil.Create(OpCodes.Ret));
                    Console.WriteLine("patched CheatManager.IsActive/GetValue/DoAction (CiCheats)");
                }

                // MenuContext.Tick start: CiRes.AdjustMenu(_menu) (CI_MENUS43, once per menu)
                if (!Skip("menus")) {
                    var mc = m.GetType("Paris.Engine.Menu.MenuContext");
                    var tick = mc.Methods.Single(x => x.Name == "Tick" && x.Parameters.Count == 1);
                    var adj = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiRes").Methods.Single(x => x.Name == "AdjustMenu"));
                    var til = tick.Body.GetILProcessor(); var t0 = tick.Body.Instructions[0];
                    til.InsertBefore(t0, til.Create(OpCodes.Ldarg_0));
                    til.InsertBefore(t0, til.Create(OpCodes.Ldfld, mc.Fields.Single(f => f.Name == "_menu")));
                    til.InsertBefore(t0, til.Create(OpCodes.Call, adj));
                    Console.WriteLine("patched MenuContext.Tick (4:3 menu layout)");
                }

                // CiPerf: shadow target (CI_FLATSHADOWS) and the empty wipe pass (CI_SKIPWIPE)
                if (!Skip("perf"))
                {
                    var perf = helpers.MainModule.GetType("CiHelpers.CiPerf");
                    var rl = m.GetType("Paris.Engine.Graphics.Playfield.RenderList");
                    var getter = rl.Properties.Single(x => x.Name == "ShadowRenderTarget").GetMethod;
                    var sgil = getter.Body.GetILProcessor();
                    foreach (var ret in getter.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                        sgil.InsertBefore(ret, sgil.Create(OpCodes.Call, m.ImportReference(perf.Methods.Single(x => x.Name == "ShadowRT"))));
                    var sc = m.GetType("Paris.Engine.Scene.Scene2d");
                    var render = sc.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    var ins = render.Body.Instructions;
                    int wi = -1;
                    for (int i = 0; i < ins.Count; i++)
                        if (ins[i].OpCode == OpCodes.Ldsfld && ((FieldReference)ins[i].Operand).Name == "_wipeTransitionViews") { wi = i; break; }
                    int start = wi; while (start > 0 && !(ins[start].OpCode.Code.ToString().StartsWith("Ldloc"))) start--;
                    int rw = -1; for (int i = wi; i < ins.Count; i++) if (ins[i].Operand is MethodReference mr2 && mr2.Name == "RenderWipeTransition") { rw = i; break; }
                    int end = -1; for (int i = rw; i < ins.Count; i++) if (ins[i].Operand is MethodReference mr3 && mr3.Name == "End") { end = i; break; }
                    var after = ins[end + 1];
                    var ril = render.Body.GetILProcessor(); var wfirst = ins[start];
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Ldsfld, sc.Fields.Single(f => f.Name == "_wipeTransitionViews")));
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Ldarg_0));
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Ldfld, sc.Fields.Single(f => f.Name == "_currentCameraIndex")));
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Ldelem_Ref));
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Call, m.ImportReference(perf.Methods.Single(x => x.Name == "WipePass"))));
                    ril.InsertBefore(wfirst, ril.Create(OpCodes.Brfalse, after));
                    // CI_SHADOWS=pass: the shadow-layer item's Push/Pop/composite go through CiPerf (no-ops in pass mode)
                    var rlr = rl.Methods.Single(x => x.Name == "Render" && x.Parameters.Count == 0);
                    int sp = 0, spo = 0, scm = 0;
                    foreach (var sins in rlr.Body.Instructions)
                    {
                        if (!(sins.Operand is MethodReference smr) || smr.DeclaringType.Name != "Renderer") continue;
                        if (smr.Name == "Push" && smr.Parameters.Count == 8) { sins.OpCode = OpCodes.Call; sins.Operand = m.ImportReference(perf.Methods.Single(x => x.Name == "ShadowPush")); sp++; }
                        else if (smr.Name == "Pop" && smr.Parameters.Count == 0) { sins.OpCode = OpCodes.Call; sins.Operand = m.ImportReference(perf.Methods.Single(x => x.Name == "ShadowPop")); spo++; }
                        else if (smr.Name == "DrawTexture" && smr.Parameters.Count == 7 && smr.Parameters[0].ParameterType.Name == "Texture2D" && smr.Parameters[5].ParameterType.Name == "Color")
                        { sins.OpCode = OpCodes.Call; sins.Operand = m.ImportReference(perf.Methods.Single(x => x.Name == "ShadowComposite")); scm++; }
                    }
                    if (sp != 1 || spo != 1 || scm != 1) throw new Exception($"RenderList.Render shadow pass: push {sp} pop {spo} composite {scm}");
                    Console.WriteLine($"patched RenderList.ShadowRenderTarget + Scene2d wipe pass (IL {start}..{end}: {ins[start].OpCode} .. {ins[end]})");
                }

                if (!Skip("setbb")) {
                // Renderer.SetBackBuffer(): always size the back buffer to the display (the game's own
                // fullscreen branch). Windowed it picks 480x270 on a 640x480 screen and SDL stretches it
                // to 4:3; with 640x480 the game letterboxes 16:9 itself (viewport 640x360 at y=60).
                var ren = m.GetType("Paris.Engine.Graphics.Renderer");
                var sbb = ren.Methods.Single(x => x.Name == "SetBackBuffer" && x.Parameters.Count == 0);
                var gf = sbb.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "_goingFullscreen");
                var sil = sbb.Body.GetILProcessor();
                sil.InsertBefore(gf, sil.Create(OpCodes.Pop));
                sil.Replace(gf, sil.Create(OpCodes.Ldc_I4_1));
                Console.WriteLine("patched Renderer.SetBackBuffer (display-sized back buffer)");
                }

                if (!Skip("res")) {
                // EngineSettings.get_GameResolution(): CI_GAMERES override (4:3 view).
                var es = m.GetType("Paris.Engine.Data.EngineSettings");
                var gr = es.Properties.Single(x => x.Name == "GameResolution").GetMethod;
                var gil = gr.Body.GetILProcessor();
                foreach (var ret in gr.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                    gil.InsertBefore(ret, gil.Create(OpCodes.Call, m.ImportReference(gameResM)));
                Console.WriteLine("patched EngineSettings.GameResolution (CI_GAMERES)");
                }

                if (!Skip("cam")) {
                // WaypointContainer.Init start: CiCam.ExtendPath(this) (camera path reaches the level's ends in 4:3)
                var wi = m.GetType("Paris.Engine.Gameplay.WaypointContainer").Methods.Single(x => x.Name == "Init" && x.Parameters.Count == 0);
                var wil = wi.Body.GetILProcessor(); var w0 = wi.Body.Instructions[0];
                wil.InsertBefore(w0, wil.Create(OpCodes.Ldarg_0));
                wil.InsertBefore(w0, wil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiCam").Methods.Single(x => x.Name == "ExtendPath"))));
                Console.WriteLine("patched WaypointContainer.Init (CiCam.ExtendPath)");
                }

                if (!Skip("ctx")) {
                // ContextManager.LoadContext(bool preload): tell CiRes which context loads next.
                var cm = m.GetType("Paris.Engine.Context.ContextManager");
                var lc = cm.Methods.Single(x => x.Name == "LoadContext" && x.Parameters.Count == 1);
                var onCtx = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiRes").Methods.Single(x => x.Name == "OnContext"));
                var lil = lc.Body.GetILProcessor(); var first = lc.Body.Instructions[0];
                lil.InsertBefore(first, lil.Create(OpCodes.Ldarg_0));
                lil.InsertBefore(first, lil.Create(OpCodes.Ldfld, cm.Fields.Single(f => f.Name == "_nextContext")));
                lil.InsertBefore(first, lil.Create(OpCodes.Ldarg_0));
                lil.InsertBefore(first, lil.Create(OpCodes.Ldfld, cm.Fields.Single(f => f.Name == "_shouldAdd")));
                lil.InsertBefore(first, lil.Create(OpCodes.Ldarg_1));
                lil.InsertBefore(first, lil.Create(OpCodes.Call, onCtx));
                var onDone = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiRes").Methods.Single(x => x.Name == "OnContextDone"));
                foreach (var r in lc.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
                { r.OpCode = OpCodes.Call; r.Operand = onDone; lil.InsertAfter(r, lil.Create(OpCodes.Ret)); }
                Console.WriteLine("patched ContextManager.LoadContext (CiRes.OnContext)");
                }

                if (!Skip("skipprompt")) {
                // CutsceneContext ctor: _holdToSkip.Offset = CiMenu43.SkipOffset() (prompt off the subtitle line)
                var cc = m.GetType("Paris.Engine.Cutscenes.CutsceneContext");
                var cctor = cc.Methods.Single(x => x.IsConstructor && !x.IsStatic && x.Parameters.Count == 0);
                var hf = cc.Fields.Single(f => f.Name == "_holdToSkip");
                var st = cctor.Body.Instructions.First(i => i.OpCode == OpCodes.Stfld && i.Operand == hf);
                var htc = m.GetType("Paris.Engine.Menu.Control.HoldToSkipControl");
                var setOff = htc.Methods.Single(x => x.Name == "set_Offset");
                var cil = cctor.Body.GetILProcessor();
                var after = st.Next;
                cil.InsertBefore(after, cil.Create(OpCodes.Ldarg_0));
                cil.InsertBefore(after, cil.Create(OpCodes.Ldfld, hf));
                cil.InsertBefore(after, cil.Create(OpCodes.Call, m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiMenu43").Methods.Single(x => x.Name == "SkipOffset"))));
                cil.InsertBefore(after, cil.Create(OpCodes.Callvirt, setOff));
                Console.WriteLine("patched CutsceneContext: hold-to-skip prompt moved (CiMenu43.SkipOffset)");
                }

                if (!Skip("eosnull")) {
                // NetworkManager methods that start with EpicHelper.Interface (null without Epic Online Services in this
                // port): GameInfo.StartCastleDoom -> ChangeLobbyLocked -> SetInvitesAllowed / SetPermissionLevel threw a
                // NullReferenceException, NBug then hung trying to show its window and the process died ~40 s later.
                // Now each such method returns at once without an interface (void: nothing; bool: false).
                var nmT = m.GetType("Paris.Engine.Networking.NetworkManager"); int nEos = 0;
                foreach (var em in nmT.Methods.Where(x => x.HasBody && x.Body.Instructions.Count > 0))
                {
                    var i0 = em.Body.Instructions[0];
                    if (!(i0.OpCode == OpCodes.Call && i0.Operand is MethodReference gi && gi.Name == "get_Interface" && gi.DeclaringType.Name == "EpicHelper")) continue;
                    var rt = em.ReturnType.FullName;
                    if (rt != "System.Void" && rt != "System.Boolean") continue;
                    var eil = em.Body.GetILProcessor();
                    eil.InsertBefore(i0, eil.Create(OpCodes.Call, (MethodReference)i0.Operand));
                    eil.InsertBefore(i0, eil.Create(OpCodes.Brtrue, i0));
                    if (rt == "System.Boolean") eil.InsertBefore(i0, eil.Create(OpCodes.Ldc_I4_0));
                    eil.InsertBefore(i0, eil.Create(OpCodes.Ret));
                    nEos++;
                }
                Console.WriteLine("patched NetworkManager: " + nEos + " EOS methods skip without an interface (Castle Doom start)");
                }

                // Default fight buttons for the RG353V (CiControls): InputActionManager.Load ends with CiControls.OnLoaded(this).
                if (!Skip("controls")) {
                    var iamLoad = m.GetType("Paris.Engine.Input.InputActionManager").Methods.Single(x => x.Name == "Load" && x.Parameters.Count == 1);
                    var onLoaded = m.ImportReference(helpers.MainModule.GetType("CiHelpers.CiControls").Methods.Single(x => x.Name == "OnLoaded"));
                    var lil = iamLoad.Body.GetILProcessor();
                    foreach (var r in iamLoad.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList())
                    {
                        var c0 = lil.Create(OpCodes.Ldarg_0);
                        lil.InsertBefore(r, c0); lil.InsertBefore(r, lil.Create(OpCodes.Call, onLoaded));
                        foreach (var ins in iamLoad.Body.Instructions) if (ins.Operand == r && ins != c0) ins.Operand = c0;
                    }
                    Console.WriteLine("patched InputActionManager.Load: RG353V fight buttons (CiControls)");
                }
            }
            TimeSections(m, name);
            if (name == "Game.exe")
            {
                // register section names at the start of Paris.Update (cheap: guarded by Names[0] != null in practice)
                var paris = m.GetType("Paris.Paris");
                var upd = paris.Methods.Single(x => x.Name == "Update" && x.Parameters.Count == 1);
                var uil = upd.Body.GetILProcessor(); var uf = upd.Body.Instructions[0];
                for (int id = 0; id < secs.Length; id++)
                {
                    var nm = secs[id].Split('|')[2] + "@" + secs[id].Split('|')[1].Split('.').Last();
                    uil.InsertBefore(uf, uil.Create(OpCodes.Ldc_I4, id)); uil.InsertBefore(uf, uil.Create(OpCodes.Ldstr, nm));
                    uil.InsertBefore(uf, uil.Create(OpCodes.Call, m.ImportReference(secName)));
                }
            }
            // fresh module id (MVID) per build: Mono matches precompiled .so images by it, and Cecil keeps the original's,
            // so a stale image of an older patch would be used silently (a JIT test build ran old code, 2026-12-16)
            asm.MainModule.Mvid = Guid.NewGuid();
            asm.Write(Path.Combine(outDir, name));
        }
        {   // FNA.dll: section timers only
            var fna = AssemblyDefinition.ReadAssembly(Path.Combine(game, "FNA.dll"), rp);
            TimeSections(fna.MainModule, "FNA.dll");
            fna.MainModule.Mvid = Guid.NewGuid();
            fna.Write(Path.Combine(outDir, "FNA.dll"));
        }
        File.Copy(helpersPath, Path.Combine(outDir, "CiHelpers.dll"), true);
        return 0;
    }
}
