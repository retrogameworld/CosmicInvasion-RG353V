// CI-RG353V: FMOD cost on the RK3566. The game's FMOD mixer takes ~1 core (heat -> CPU throttling).
// Patched into AudioManager.InternalInitalize:
//   PreInit(core)  before Studio initialize: CI_FMOD_RATE (software sample rate, the device mixes at 44100),
//                  CI_FMOD_CH (max real voices), CI_FMOD_BUF=len,num (DSP buffer).
//   PostInit(studio, core) at the end: with CI_FMOD_INFO=1 lists every bus's DSP chain and prints FMOD's CPU use
//                  every 10 s; CI_FMOD_BYPASS=type,type,... bypasses those FMOD_DSP_TYPE numbers on all buses.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace CiHelpers
{
    public static class CiAudio
    {
        const string Core = "libfmod.so.13", Studio = "libfmodstudio.so.13";
        [DllImport(Core)] static extern int FMOD_System_SetSoftwareFormat(IntPtr s, int rate, int speakermode, int numraw);
        [DllImport(Core)] static extern int FMOD_System_GetSoftwareFormat(IntPtr s, out int rate, out int speakermode, out int numraw);
        [DllImport(Core)] static extern int FMOD_System_SetSoftwareChannels(IntPtr s, int n);
        [DllImport(Core)] static extern int FMOD_System_SetDSPBufferSize(IntPtr s, uint len, int num);
        [DllImport(Core)] static extern int FMOD_System_GetDSPBufferSize(IntPtr s, out uint len, out int num);
        [DllImport(Core)] static extern int FMOD_System_GetOutput(IntPtr s, out int output);
        [DllImport(Core)] static extern int FMOD_System_GetCPUUsage(IntPtr s, out CpuUsage u);
        [DllImport(Core)] static extern int FMOD_System_GetChannelsPlaying(IntPtr s, out int channels, out int realchannels);
        [DllImport(Core)] static extern int FMOD_System_GetMasterChannelGroup(IntPtr s, out IntPtr cg);
        [DllImport(Core)] static extern int FMOD_ChannelGroup_GetNumDSPs(IntPtr cg, out int n);
        [DllImport(Core)] static extern int FMOD_ChannelGroup_GetDSP(IntPtr cg, int i, out IntPtr dsp);
        [DllImport(Core)] static extern int FMOD_DSP_GetType(IntPtr dsp, out int type);
        [DllImport(Core)] static extern int FMOD_DSP_GetBypass(IntPtr dsp, out int bypass);
        [DllImport(Core)] static extern int FMOD_DSP_SetBypass(IntPtr dsp, int bypass);
        [DllImport(Core)] static extern int FMOD_DSP_GetActive(IntPtr dsp, out int active);
        [DllImport(Core)] static extern int FMOD_ChannelGroup_GetNumGroups(IntPtr cg, out int n);
        [DllImport(Core)] static extern int FMOD_ChannelGroup_GetGroup(IntPtr cg, int i, out IntPtr g);
        [DllImport(Core)] static extern int FMOD_ChannelGroup_GetName(IntPtr cg, byte[] name, int len);
        [DllImport(Core)] static extern int FMOD_DSP_GetCPUUsage(IntPtr dsp, out uint exclusive, out uint inclusive);
        [DllImport(Studio)] static extern int FMOD_Studio_System_GetBankCount(IntPtr s, out int n);
        [DllImport(Studio)] static extern int FMOD_Studio_System_GetBankList(IntPtr s, IntPtr[] a, int cap, out int n);
        [DllImport(Studio)] static extern int FMOD_Studio_Bank_GetBusCount(IntPtr b, out int n);
        [DllImport(Studio)] static extern int FMOD_Studio_Bank_GetBusList(IntPtr b, IntPtr[] a, int cap, out int n);
        [DllImport(Studio)] static extern int FMOD_Studio_Bus_GetPath(IntPtr bus, byte[] path, int size, out int got);
        [DllImport(Studio)] static extern int FMOD_Studio_Bus_LockChannelGroup(IntPtr bus);
        [DllImport(Studio)] static extern int FMOD_Studio_Bus_GetChannelGroup(IntPtr bus, out IntPtr cg);

        [StructLayout(LayoutKind.Sequential)]
        struct CpuUsage { public float dsp, stream, geometry, update, convolution1, convolution2; }

        static string Env(string n) => Environment.GetEnvironmentVariable(n);
        // CI_FMOD_EAGER=1: create every event instance at bank load, as the game does (thousands of idle DSP groups)
        public static bool Eager => Env("CI_FMOD_EAGER") == "1";

        // core init flags: + FMOD_INIT_PROFILE_ENABLE when CI_FMOD_INFO=1 (per-DSP CPU figures)
        public static int CoreFlags(int f) => Env("CI_FMOD_INFO") == "1" ? f | 0x00010000 : f;

        struct Dsp { public string where; public int type; public IntPtr dsp; }
        static void Walk(IntPtr cg, string path, List<Dsp> list, int depth)
        {
            var nb = new byte[128]; FMOD_ChannelGroup_GetName(cg, nb, nb.Length);
            int z = Array.IndexOf(nb, (byte)0); string name = Encoding.UTF8.GetString(nb, 0, z < 0 ? nb.Length : z);
            string here = path + "/" + name;
            FMOD_ChannelGroup_GetNumDSPs(cg, out int nd);
            for (int d = 0; d < nd; d++)
            {
                FMOD_ChannelGroup_GetDSP(cg, d, out IntPtr dsp); FMOD_DSP_GetType(dsp, out int type);
                list.Add(new Dsp { where = here + "#" + d, type = type, dsp = dsp });
            }
            if (depth > 12) return;
            FMOD_ChannelGroup_GetNumGroups(cg, out int ng);
            for (int g = 0; g < ng; g++) { FMOD_ChannelGroup_GetGroup(cg, g, out IntPtr child); Walk(child, here, list, depth + 1); }
        }

        public static void PreInit(IntPtr core)
        {
            try
            {
                if (int.TryParse(Env("CI_FMOD_RATE"), out int rate)) Console.WriteLine("CI-FMOD rate {0}: {1}", rate, FMOD_System_SetSoftwareFormat(core, rate, 0, 0));
                if (int.TryParse(Env("CI_FMOD_CH"), out int ch)) Console.WriteLine("CI-FMOD channels {0}: {1}", ch, FMOD_System_SetSoftwareChannels(core, ch));
                var b = (Env("CI_FMOD_BUF") ?? "").Split(',');
                if (b.Length == 2 && uint.TryParse(b[0], out uint len) && int.TryParse(b[1], out int num))
                    Console.WriteLine("CI-FMOD dsp buffer {0}x{1}: {2}", len, num, FMOD_System_SetDSPBufferSize(core, len, num));
            }
            catch (Exception e) { Console.WriteLine("CI-FMOD PreInit: " + e.Message); }
        }

        public static void PostInit(IntPtr studio, IntPtr core)
        {
            bool info = Env("CI_FMOD_INFO") == "1";
            var bypass = new HashSet<int>();
            foreach (var t in (Env("CI_FMOD_BYPASS") ?? "").Split(',')) if (int.TryParse(t, out int v)) bypass.Add(v);
            if (!info && bypass.Count == 0) return;
            var th = new Thread(() => Watch(studio, core, info, bypass)) { IsBackground = true, Name = "CI-FMOD" };
            th.Start();
        }

        static void Watch(IntPtr studio, IntPtr core, bool info, HashSet<int> bypass)
        {
            try
            {
                FMOD_System_GetSoftwareFormat(core, out int rate, out int sm, out _);
                FMOD_System_GetDSPBufferSize(core, out uint len, out int num);
                FMOD_System_GetOutput(core, out int output);
                Console.WriteLine("CI-FMOD output {0}, rate {1}, speakermode {2}, buffer {3}x{4}", output, rate, sm, len, num);
                Thread.Sleep(3000);
                var seenBypass = new HashSet<IntPtr>();
                bool first = true;
                while (true)
                {
                    FMOD_System_GetMasterChannelGroup(core, out IntPtr master);
                    var list = new List<Dsp>(); Walk(master, "", list, 0);
                    int changed = 0;
                    foreach (var d in list)
                        if (bypass.Contains(d.type) && seenBypass.Add(d.dsp)) { FMOD_DSP_SetBypass(d.dsp, 1); changed++; }
                    if (changed > 0) Console.WriteLine("CI-FMOD bypassed {0} more DSPs of types {1}", changed, string.Join(",", bypass));
                    if (info)
                    {
                        var counts = new Dictionary<int, int>(); foreach (var d in list) { counts.TryGetValue(d.type, out int c); counts[d.type] = c + 1; }
                        var sb = new StringBuilder(); foreach (var kv in counts) sb.AppendFormat(" t{0}x{1}", kv.Key, kv.Value);
                        Console.WriteLine("CI-FMOD graph {0} DSPs:{1}", list.Count, sb);
                        var cost = new List<KeyValuePair<uint, string>>();
                        foreach (var d in list) { FMOD_DSP_GetCPUUsage(d.dsp, out uint ex, out uint inc); FMOD_DSP_GetActive(d.dsp, out int act); FMOD_DSP_GetBypass(d.dsp, out int byp); cost.Add(new KeyValuePair<uint, string>(ex, string.Format("{0} t{1}{2}{3} ex {4} in {5}", d.where, d.type, act != 0 ? "" : " off", byp != 0 ? " byp" : "", ex, inc))); }
                        cost.Sort((x, y) => y.Key.CompareTo(x.Key));
                        for (int i = 0; i < Math.Min(first ? 40 : 10, cost.Count); i++) Console.WriteLine("CI-FMOD dsp " + cost[i].Value);
                        first = false;
                        FMOD_System_GetCPUUsage(core, out CpuUsage u);
                        FMOD_System_GetChannelsPlaying(core, out int chs, out int real);
                        Console.WriteLine("CI-FMOD cpu dsp {0:F1}% stream {1:F1}% update {2:F1}% conv {3:F1}/{4:F1}%, channels {5} (real {6})",
                            u.dsp, u.stream, u.update, u.convolution1, u.convolution2, chs, real);
                    }
                    else if (bypass.Count == 0) break;
                    Thread.Sleep(10000);
                }
            }
            catch (Exception e) { Console.WriteLine("CI-FMOD watch: " + e.Message); }
        }
    }
}
