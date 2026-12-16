// CI-RG353V: diagnostics. Unhandled exceptions are printed with their stack trace before anything else (the game's
// NBug handler tries a WinForms window, which hangs on the device - the Castle Doom start froze and crashed without a
// word). CI_FIRSTCHANCE=1 also prints each distinct first-chance exception (type + message + top frames, once each).
using System;
using System.Collections.Generic;

namespace CiHelpers
{
    public static class CiDiag
    {
        static bool done;
        static readonly HashSet<string> seen = new HashSet<string>();
        public static void Init()
        {
            if (done) return; done = true;
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try { Console.WriteLine("CI-RG353V: UNHANDLED " + e.ExceptionObject + " (terminating " + e.IsTerminating + ")"); Console.Out.Flush(); } catch { }
            };
            if (Environment.GetEnvironmentVariable("CI_FIRSTCHANCE") == "1")
                AppDomain.CurrentDomain.FirstChanceException += (s, e) =>
                {
                    try
                    {
                        var ex = e.Exception; var st = ex.StackTrace ?? "";
                        var key = ex.GetType().FullName + "|" + ex.Message;
                        lock (seen) { if (!seen.Add(key) || seen.Count > 300) return; }
                        var lines = st.Split('\n'); var top = string.Join(" <- ", lines, 0, Math.Min(4, lines.Length)).Replace("\r", "");
                        Console.WriteLine("CI-RG353V: first-chance " + key + " @ " + top);
                    }
                    catch { }
                };
            Console.WriteLine("CI-RG353V: exception reporting on");
        }
    }
}
