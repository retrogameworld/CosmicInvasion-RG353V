// CI-RG353V: test-only screen driver (does nothing unless CI_TEST is set). Steps separated by ';':
//   WHEN:ACTION   WHEN = menu (first frame of a MainMenu), stage (first frame of a Stage), +N (N s after the
//   previous step); ACTION = goto:<type, e.g. Paris.Game.Menu.CreditsMenu> | cheat:<GameCheats id>[:value] | rift:<n> | mark
//   | scene:<content path of a level scene> | bubble:<speaker>:<loc id> (shows the in-stage dialog box, e.g. bubble:Cyclops:mnuControlsReassign)
// Example: CI_TEST="menu:mark;+5:goto:Paris.Game.Menu.CreditsMenu;+15:goto:Paris.Game.Menu.CorpsFiles"
// Each step prints "CI-RG353V: test step N ..." so scripts can time screenshots. Called once per game update.
using System;
using Microsoft.Xna.Framework;
using Paris.Engine.Context;

namespace CiHelpers
{
    public static class CiTest
    {
        static string[] steps; static bool init; static int idx, waitUpdates = -1;

        // test runs: one line whenever the active part of a stage changes
        static object lastScene; static int sameScene; static readonly System.Collections.Generic.HashSet<int> dumped = new System.Collections.Generic.HashSet<int>();
        // camera path ends, room exits (x range) and camera lock zones of a part: can the 4:3 view reach everything?
        static void DumpRoom(Paris.Engine.Scene.Scene2d sc)
        {
            string path = "no path", exits = ""; int locks = 0, ownZone = 0; bool seq = false;
            foreach (var d in sc.GameObject2dList)
            {
                var o = d.GameObject; if (o == null) continue; var n = o.GetType().Name;
                if (o is Paris.Engine.Gameplay.WaypointContainer w && w.Waypoints.Count > 0) path = "path " + w.Waypoints.Count + " pts " + w.Waypoints[0].Position + " .. " + w.Waypoints[w.Waypoints.Count - 1].Position;
                else if (o is Paris.Engine.Stages.RoomExit x) { var z = x.ZoneAtWorldPos; exits += " exit " + z.Left + ".." + z.Right + " y " + z.Top + ".." + z.Bottom; }
                else if (n == "CameraBlockTrigger") { locks++; if (!((Rectangle)o.GetType().GetProperty("InstanceZone").GetValue(o)).IsEmpty) ownZone++; }
                else if (n == "CameraBlockSequencer") seq = true;
            }
            Console.WriteLine("CI-RG353V: roominfo " + sc.Name + ": " + path + "," + exits + ", locks " + locks + " (own zone " + ownZone + ")" + (seq ? ", sequencer" : ""));
        }
        static void LogRoom()
        {
            var act = Paris.Engine.Scene.Scene2d.Active;
            if (act != null && ReferenceEquals(act, lastScene) && ++sameScene == 120 && dumped.Add(act.GetHashCode())) { try { DumpRoom(act); } catch (Exception e) { Console.WriteLine("CI-RG353V: room dump: " + e.Message); } }
            if (act == null || ReferenceEquals(act, lastScene)) return; lastScene = act; sameScene = 0;
            try
            {
                var ctx = ContextManager.Singleton?.CurrentContext; var st = ctx as Paris.Engine.Stages.Stage;
                if (st != null) Console.WriteLine("CI-RG353V: room " + st.Data?.Name + " part " + (st.Scenes.IndexOf(act) + 1) + "/" + st.Scenes.Count);
                else Console.WriteLine("CI-RG353V: room change in " + ctx?.GetType().FullName + ": " + act.Name);
            }
            catch (Exception e) { Console.WriteLine("CI-RG353V: room log: " + e.Message); }
        }

        public static void Tick()
        {
            if (!init) { init = true; var e = Environment.GetEnvironmentVariable("CI_TEST"); if (!string.IsNullOrEmpty(e)) steps = e.Split(';'); }
            if (steps == null) return;
            LogRoom();
            if (idx >= steps.Length) return;
            string s = steps[idx]; int c = s.IndexOf(':'); string when = c < 0 ? s : s.Substring(0, c), act = c < 0 ? "mark" : s.Substring(c + 1);
            string cur = null;
            try { cur = ContextManager.Singleton?.CurrentContext?.GetType().FullName; } catch { }
            if (when.StartsWith("+"))
            {
                if (waitUpdates < 0) waitUpdates = (int)(float.Parse(when.Substring(1), System.Globalization.CultureInfo.InvariantCulture) * 60);
                if (--waitUpdates > 0) return;
            }
            else if (when == "menu") { if (cur != "Paris.Game.Menu.MainMenu") return; }
            else if (when == "stage") { if (cur != "Paris.Engine.Stages.Stage" || ContextManager.Singleton.Loading) return; }
            waitUpdates = -1; idx++;
            Console.WriteLine("CI-RG353V: test step " + idx + " " + act + " (screen " + cur + ")");
            try
            {
                if (act.StartsWith("goto:"))
                {
                    var t = Type.GetType(act.Substring(5) + ", Game") ?? Type.GetType(act.Substring(5) + ", ParisEngine");
                    if (t == null) Console.WriteLine("CI-RG353V: test: no type " + act);
                    else ContextManager.Singleton.SwitchToContext(t.AssemblyQualifiedName, 0.25f, Color.Black, false, true);
                }
                else if (act.StartsWith("cheat:")) { var q = act.Split(':'); CiCheats.Send(int.Parse(q[1]), q.Length > 2 ? int.Parse(q[2]) : 1); }   // cheat:ID or cheat:ID:VALUE
                else if (act.StartsWith("rift:"))   // Castle Doom rift by list index (only once a Castle Doom run is on)
                {
                    const System.Reflection.BindingFlags pub = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
                    var lt = Type.GetType("Paris.Game.System.CastleDoomRiftList, Game");
                    var items = (System.Collections.IList)lt.GetProperty("Items", pub | System.Reflection.BindingFlags.DeclaredOnly).GetValue(lt.GetProperty("Singleton", pub | System.Reflection.BindingFlags.DeclaredOnly).GetValue(null));
                    for (int i = 0; i < items.Count; i++) { var rt = items[i].GetType(); Console.WriteLine("CI-RG353V: rift list " + i + ": " + rt.GetProperty("Name").GetValue(items[i]) + ", next " + rt.GetProperty("NextRift").GetValue(items[i]) + ", final boss " + rt.GetProperty("HasFinalBoss").GetValue(items[i])); }
                    var r = items[int.Parse(act.Substring(5))];
                    Console.WriteLine("CI-RG353V: jump to rift " + r.GetType().GetProperty("Name").GetValue(r));
                    Type.GetType("Paris.Game.System.CastleDoomManager, Game").GetMethod("TravelToRift", pub).Invoke(null, new[] { r });
                }
                else if (act.StartsWith("set:")) { var q = act.Split(':'); CiCheats.SetCheat(int.Parse(q[1]), q[2] == "1"); }   // set:32:0 = auto-kill off
                else if (act.StartsWith("stagego:")) { if (!CiCheats.JumpToStage(int.Parse(act.Substring(8)))) Console.WriteLine("CI-RG353V: test: stage jump refused"); }
                else if (act == "part:next" || act == "part:last") CiCheats.JumpPart(act == "part:last");
                else if (act.StartsWith("scene:"))   // a level scene by content path, like the dev level select (e.g. Level/Scene2d/Level03/Level03_part03)
                    ContextManager.Singleton.SwitchToContext(act.Substring(6), 0.25f, Color.Black, false, true);
                else if (act.StartsWith("bubble:"))
                {
                    var p = act.Split(':');
                    var hud = Paris.Engine.Scene.Scene2d.Active?.HUD;
                    var f = hud?.GetType().GetField("_dialogBubble", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var db = f?.GetValue(hud);
                    var sm = db?.GetType().GetMethod("ShowDialogBubble", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                        null, new[] { typeof(string), typeof(Paris.Engine.Localisation.LocID), typeof(string), typeof(float) }, null);
                    if (sm == null) Console.WriteLine("CI-RG353V: test: no dialog bubble");
                    else sm.Invoke(db, new object[] { p[1], new Paris.Engine.Localisation.LocID(p[2]), null, 6f });
                }
            }
            catch (Exception ex) { Console.WriteLine("CI-RG353V: test step failed: " + ex); }
        }
    }
}
