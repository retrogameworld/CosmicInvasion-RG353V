// CI-RG353V: CI_FPS diagnostics: objects per playfield layer (all / active / initialized).
using System;
using System.Reflection;
using System.Text;

namespace CiHelpers
{
    public static class CiStats
    {
        // CI_OBJDUMP=N: once, N seconds after a stage starts, list active objects (type | name | template) with counts
        static long dumpAt; static bool dumped;
        public static void MaybeDump()
        {
            var e = Environment.GetEnvironmentVariable("CI_OBJDUMP");
            if (dumped || string.IsNullOrEmpty(e) || !CiRes.InStage) { if (!CiRes.InStage) dumpAt = 0; return; }
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (dumpAt == 0) { dumpAt = now + (long)(double.Parse(e) * System.Diagnostics.Stopwatch.Frequency); return; }
            if (now < dumpAt) return;
            dumped = true;
            try
            {
                var sc = Paris.Engine.Scene.Scene2d.Active;
                var counts = new System.Collections.Generic.Dictionary<string, int>();
                foreach (var d in sc.GameObject2dList)
                {
                    var g = d.GameObject; if (g == null || !g.Active) continue;
                    string k = g.GetType().Name + " | " + g.Name + " | " + d.GameObjectTemplate + " | vis " + g.IsVisibleOnScreen;
                    counts.TryGetValue(k, out int c); counts[k] = c + 1;
                }
                foreach (var kv in counts) Console.WriteLine("CI_OBJ " + kv.Value + " x " + kv.Key);
            }
            catch (Exception ex) { Console.WriteLine("CI_OBJ error " + ex.Message); }
        }

        // CI_LOADLOG=1: content loads on the main (GL) thread taking > 5 ms, with their path
        static readonly bool loadLog = Environment.GetEnvironmentVariable("CI_LOADLOG") == "1";
        public static long LoadBegin() => loadLog ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        public static void LoadEnd(long t0, string path)
        {
            if (!loadLog || t0 == 0) return;
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (ms > 5 && Paris.Engine.Context.ContextManager.Singleton != null && Paris.Engine.Context.ContextManager.Singleton.IsInMainThread)
                Console.WriteLine("CI_LOAD main {0:F0} ms {1}", ms, path);
        }

        // CI_CAMLOG=1: once a second in stages, the camera's view (position, size, zoom), its arena (zone, path limits, ratio)
        // and the camera targets' positions
        static int camFrames;
        public static void CamLog()
        {
            if (Environment.GetEnvironmentVariable("CI_CAMLOG") != "1" || Paris.Engine.Scene.Scene2d.Active == null) return;
            if (++camFrames % 60 != 0) return;
            try
            {
                var cam = Paris.Engine.Scene.Scene2d.Active?.CurrentCamera; if (cam == null) return;
                const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object P(object o, string n) { for (var t = o?.GetType(); t != null; t = t.BaseType) { var pi = t.GetProperty(n, f | BindingFlags.DeclaredOnly); if (pi != null) return pi.GetValue(o); var fi = t.GetField(n, f | BindingFlags.DeclaredOnly); if (fi != null) return fi.GetValue(o); } return null; }
                var sb = new StringBuilder("CI_CAM pos " + cam.Position2D + " size " + P(cam, "Size") + " zoom " + P(cam, "Zoom") + " ratio " + P(cam, "PathPosRatio"));
                var blk = P(cam, "CameraBlock");
                if (blk != null) sb.Append(" | block " + P(blk, "Name") + " zone " + P(blk, "ZoneAtWorldPos") + " min " + P(blk, "PathMin") + " max " + P(blk, "PathMax"));
                if (P(cam, "Targets") is System.Collections.IEnumerable ts) { sb.Append(" | targets"); foreach (var t in ts) if (t is Paris.Engine.GameObject2d g) sb.Append(" " + g.Name + "@" + g.Position2D); }
                Console.WriteLine(sb.ToString());
            }
            catch (Exception e) { Console.WriteLine("CI_CAM error " + e.Message); }
        }

        public static string Layers()
        {
            try
            {
                var sc = Paris.Engine.Scene.Scene2d.Active;
                if (sc == null || sc.Playfield == null) return "";
                var sb = new StringBuilder("CI_OBJS");
                foreach (var l in sc.Playfield.LayerList)
                {
                    if (!(l is Paris.Engine.Graphics.Playfield.GameObjectLayer g) || g.GameObject2dList == null) continue;
                    int all = g.GameObject2dList.Count, act = 0, ini = 0;
                    foreach (var d in g.GameObject2dList) { if (d.GameObject.Active) act++; if (d.GameObject.Initialized) ini++; }
                    sb.AppendFormat(" {0}:{1}/{2}/{3}", g.Name, all, act, ini);
                }
                return sb.ToString();
            }
            catch (Exception e) { return "CI_OBJS error " + e.Message; }
        }
    }
}
