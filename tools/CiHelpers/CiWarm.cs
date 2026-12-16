// CI-RG353V: warm-up of methods the AOT images don't contain (mostly generic collections over the game's own value
// types). Without it Mono compiles them the first time a scene uses them - in the middle of gameplay (e.g. ~180 at
// the start of the Daily Bugle, right in its crowd scene). gamedata/ci-warmup.txt lists them in Mono's own notation
// (from MONO_LOG_MASK=aot "AOT NOT FOUND" lines); a low-priority thread started with the game resolves each one by
// reflection and forces compilation (RuntimeMethodHandle.GetFunctionPointer). Nothing is executed. CI_WARMUP=0: off.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace CiHelpers
{
    public static class CiWarm
    {
        static int started;

        public static void Start()
        {
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            if (Environment.GetEnvironmentVariable("CI_WARMUP") == "0") return;
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ci-warmup.txt");
            if (!File.Exists(path)) return;
            var t = new Thread(() => Run(path)) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "CI-warmup" };
            t.Start();
        }

        static void Run(string path)
        {
            Thread.Sleep(int.TryParse(Environment.GetEnvironmentVariable("CI_WARMUP_DELAY_MS"), out int d) ? d : 3000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int ok = 0, miss = 0;
            foreach (var line in File.ReadAllLines(path))
            {
                try { if (Warm(line.Trim())) ok++; else miss++; }
                catch { miss++; }
            }
            Console.WriteLine("CI-RG353V: warm-up compiled {0} methods ({1} not resolved) in {2:F1} s", ok, miss, sw.Elapsed.TotalSeconds);
            // then resolve every method of the game's own assemblies (links AOT code and sets up classes now instead of
            // the first time an enemy/effect appears mid-fight). CI_WARMUP_ALL=0: skip.
            if (Environment.GetEnvironmentVariable("CI_WARMUP_ALL") == "0") return;
            sw.Restart(); int n = 0, bad = 0;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var an = asm.GetName().Name;
                if (an != "Game" && an != "ParisEngine" && an != "ParisSerializers") continue;
                Type[] types;
                try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(x => x != null).ToArray(); }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    MethodBase[] ms;
                    try { ms = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Cast<MethodBase>()
                              .Concat(t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)).ToArray(); }
                    catch { continue; }
                    foreach (var m in ms)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0) continue;
                        if ((m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                        try { m.MethodHandle.GetFunctionPointer(); n++; } catch { bad++; }
                    }
                }
            }
            Console.WriteLine("CI-RG353V: warm-up resolved {0} game methods ({1} failed) in {2:F1} s", n, bad, sw.Elapsed.TotalSeconds);
        }

        // "Ns.Type`1<Arg>/Nested:Method<GArg> (params)"
        static bool Warm(string s)
        {
            if (s.Length == 0 || s.StartsWith("(")) return false;
            int paren = s.IndexOf(" (", StringComparison.Ordinal);
            string head = paren > 0 ? s.Substring(0, paren) : s;
            int nparams = -1;
            if (paren > 0)
            {
                var plist = s.Substring(paren + 2).TrimEnd(')', '.');
                nparams = plist.Length == 0 ? 0 : SplitTop(plist).Count;
            }
            int colon = LastTopColon(head);
            if (colon < 0) return false;
            var type = ParseType(head.Substring(0, colon));
            if (type == null || type.ContainsGenericParameters) return false;
            string mname = head.Substring(colon + 1);
            Type[] margs = null;
            int lt = mname.IndexOf('<');
            if (lt > 0 && mname.EndsWith(">"))
            {
                var parts = SplitTop(mname.Substring(lt + 1, mname.Length - lt - 2));
                margs = parts.Select(ParseType).ToArray();
                if (margs.Any(x => x == null)) return false;
                mname = mname.Substring(0, lt);
            }
            if (mname == ".cctor") return false;
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            bool any = false;
            if (mname == ".ctor")
            {
                foreach (var c in type.GetConstructors(all))
                    if (nparams < 0 || c.GetParameters().Length == nparams) { c.MethodHandle.GetFunctionPointer(); any = true; }
                return any;
            }
            foreach (var m in type.GetMethods(all))
            {
                if (m.Name != mname || (nparams >= 0 && m.GetParameters().Length != nparams) || m.IsAbstract) continue;
                var mm = m;
                if (m.IsGenericMethodDefinition)
                {
                    if (margs == null || m.GetGenericArguments().Length != margs.Length) continue;
                    try { mm = m.MakeGenericMethod(margs); } catch { continue; }
                }
                else if (margs != null) continue;
                mm.MethodHandle.GetFunctionPointer(); any = true;
            }
            return any;
        }

        static int LastTopColon(string s)
        {
            int depth = 0;
            for (int i = s.Length - 1; i >= 0; i--)
            {
                char c = s[i];
                if (c == '>') depth++; else if (c == '<') depth--;
                else if (c == ':' && depth == 0) return i;
            }
            return -1;
        }

        static List<string> SplitTop(string s)
        {
            var r = new List<string>(); int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<' || c == '[') depth++; else if (c == '>' || c == ']') depth--;
                else if (c == ',' && depth == 0) { r.Add(s.Substring(start, i - start).Trim()); start = i + 1; }
            }
            r.Add(s.Substring(start).Trim());
            return r;
        }

        static readonly Dictionary<string, Type> prim = new Dictionary<string, Type> {
            {"int",typeof(int)},{"uint",typeof(uint)},{"long",typeof(long)},{"ulong",typeof(ulong)},{"short",typeof(short)},
            {"ushort",typeof(ushort)},{"uint16",typeof(ushort)},{"int16",typeof(short)},{"byte",typeof(byte)},{"sbyte",typeof(sbyte)},
            {"single",typeof(float)},{"double",typeof(double)},{"bool",typeof(bool)},{"char",typeof(char)},{"string",typeof(string)},
            {"object",typeof(object)},{"intptr",typeof(IntPtr)},{"uintptr",typeof(UIntPtr)},{"void",typeof(void)}};
        static readonly Dictionary<string, Type> cache = new Dictionary<string, Type>();

        // "Ns.Outer`1<A>/Inner`1<B>" (Mono notation; generic args of the whole nested chain follow the type they belong to)
        static Type ParseType(string s)
        {
            s = s.Trim();
            if (cache.TryGetValue(s, out var hit)) return hit;
            Type r = null;
            try
            {
                if (prim.TryGetValue(s, out var p)) r = p;
                else if (s.EndsWith("[]")) { var e = ParseType(s.Substring(0, s.Length - 2)); r = e?.MakeArrayType(); }
                else
                {
                    // split into segments at top-level '/'
                    var segs = new List<string>(); int depth = 0, start = 0;
                    for (int i = 0; i < s.Length; i++)
                    {
                        char c = s[i];
                        if (c == '<') depth++; else if (c == '>') depth--;
                        else if (c == '/' && depth == 0) { segs.Add(s.Substring(start, i - start)); start = i + 1; }
                    }
                    segs.Add(s.Substring(start));
                    var names = new List<string>(); var args = new List<Type>();
                    foreach (var seg in segs)
                    {
                        int lt = seg.IndexOf('<');
                        // compiler-generated names like "<GetEnumerator>c__Iterator0<T>" start with '<'
                        if (lt == 0) { int close = seg.IndexOf('>'); lt = seg.IndexOf('<', close + 1); }
                        if (lt > 0 && seg.EndsWith(">"))
                        {
                            names.Add(seg.Substring(0, lt));
                            foreach (var a in SplitTop(seg.Substring(lt + 1, seg.Length - lt - 2))) { var at = ParseType(a); if (at == null) return Put(s, null); args.Add(at); }
                        }
                        else names.Add(seg);
                    }
                    var full = string.Join("+", names);
                    Type def = null;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) { def = asm.GetType(full, false); if (def != null) break; }
                    if (def == null) return Put(s, null);
                    r = args.Count > 0 ? def.MakeGenericType(args.ToArray()) : def;
                }
            }
            catch { r = null; }
            return Put(s, r);
        }
        static Type Put(string k, Type t) { cache[k] = t; return t; }
    }
}
