// CI-RG353V: with CI_FPS set, times Paris.Update / Paris.Draw on the main thread and prints
// "CI_PROF update x ms draw y ms (avg per frame)" every 2 s.
using System;
using System.Diagnostics;

namespace CiHelpers
{
    public static class CiProf
    {
        static readonly bool on = Environment.GetEnvironmentVariable("CI_FPS") != null;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static long uStart, dStart, uSum, dSum, last; static int frames;
        // per-frame (draw to draw) data for hitch lines
        static long fU, prevEnd; static int fUpd, updates, hitches, g0, g1;
        public static void SetName(int id, string n) { Names[id] = n; }
        public static void UpdateBegin() { CiRes.Apply(); if (on) uStart = clock.ElapsedTicks; }
        public static void UpdateEnd() { if (on) { long d = clock.ElapsedTicks - uStart; uSum += d; fU += d; fUpd++; updates++; } }
        public static void DrawBegin() { if (on) dStart = clock.ElapsedTicks; }
        // Section timers (inclusive, outermost call only): ids given by the patcher (CI_PROF2 line).
        public static string[] Names = new string[32];
        static readonly long[] secStart = new long[32], secSum = new long[32]; static readonly int[] depth = new int[32];
        public static void SecBegin(int id) { if (on && depth[id]++ == 0) secStart[id] = clock.ElapsedTicks; }
        static readonly long[] fsec = new long[32];
        public static void SecEnd(int id) { if (on && --depth[id] == 0) { long d = clock.ElapsedTicks - secStart[id]; secSum[id] += d; fsec[id] += d; } }
        static bool warmStarted;
        public static void DrawEnd()
        {
            if (!warmStarted) { warmStarted = true; CiWarm.Start(); }
            CiStats.MaybeDump(); CiStats.CamLog();
            if (!on) return;
            long now = clock.ElapsedTicks; dSum += now - dStart; frames++;
            double ms = 1000.0 / Stopwatch.Frequency;
            int c0 = GC.CollectionCount(0), c1 = GC.CollectionCount(1);
            if (prevEnd != 0 && (now - prevEnd) * ms > 30 && hitches < 6)
            {
                hitches++;
                var sb2 = new System.Text.StringBuilder();
                for (int i = 0; i < 32; i++) if (Names[i] != null && fsec[i] * ms > 8) sb2.AppendFormat(" {0}={1:F0}", Names[i], fsec[i] * ms);
                Console.WriteLine("CI_HITCH frame {0:F0} ms: {1} updates {2:F1} ms, draw {3:F1} ms, other {4:F1} ms, gc0 +{5} gc1 +{6}{7}",
                    (now - prevEnd) * ms, fUpd, fU * ms, (now - dStart) * ms, (now - prevEnd - fU - (now - dStart)) * ms, c0 - g0, c1 - g1, sb2.Length > 0 ? " |" + sb2 : "");
            }
            prevEnd = now; fU = 0; fUpd = 0; g0 = c0; g1 = c1;
            Array.Clear(fsec, 0, fsec.Length);
            if (now - last >= 2 * Stopwatch.Frequency)
            {
                double f = 1000.0 / Stopwatch.Frequency / Math.Max(frames, 1);
                Console.WriteLine("CI_PROF update {0:F1} ms draw {1:F1} ms ({2} frames, {5} updates, gc0 {3} gc1 {4}, t {6:F0} s)",
                    uSum * f, dSum * f, frames, GC.CollectionCount(0), GC.CollectionCount(1), updates, now * ms / 1000);
                updates = 0; hitches = 0;
                var sb = new System.Text.StringBuilder("CI_PROF2");
                for (int i = 0; i < 32; i++) if (Names[i] != null) { sb.AppendFormat(" {0}={1:F1}", Names[i], secSum[i] * f); secSum[i] = 0; }
                if (sb.Length > 8) Console.WriteLine(sb.ToString());
                if (Environment.GetEnvironmentVariable("CI_OBJSTATS") == "1") Console.WriteLine(CiStats.Layers());
                uSum = dSum = 0; frames = 0; last = now;
            }
        }
    }
}
