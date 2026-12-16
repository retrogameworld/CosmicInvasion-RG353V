// CI-RG353V: start-up speed-ups with identical results.
//  CiLoc.IndexOf: LocManager looks every string ID up with List<string>.IndexOf (linear; quadratic while loading all
//    languages). The ID list only ever grows by Add, so a dictionary kept in step gives the same first index.
//  CiTypes: Helpers.GetType(name) resolves type names by reflection (up to 4 Type.GetType tries) every call; cached
//    per (PROJECT_NAME, name), null answers included.
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace CiHelpers
{
    public static class CiLoc
    {
        sealed class Index { public readonly Dictionary<string, int> Map = new Dictionary<string, int>(); public int Built; }
        static readonly ConditionalWeakTable<List<string>, Index> maps = new ConditionalWeakTable<List<string>, Index>();
        static readonly bool off = System.Environment.GetEnvironmentVariable("CI_FASTLOC_OFF") == "1";

        public static int IndexOf(List<string> list, string id)
        {
            if (off || id == null) return list.IndexOf(id);
            lock (list)
            {
                var ix = maps.GetValue(list, _ => new Index());
                if (list.Count < ix.Built) { ix.Map.Clear(); ix.Built = 0; }
                for (int i = ix.Built; i < list.Count; i++) { var k = list[i]; if (k != null && !ix.Map.ContainsKey(k)) ix.Map[k] = i; }
                ix.Built = list.Count;
                return ix.Map.TryGetValue(id, out int r) ? r : -1;
            }
        }
    }

    public static class CiTypes
    {
        static readonly ConcurrentDictionary<string, System.Type> cache = new ConcurrentDictionary<string, System.Type>();
        static readonly bool off = System.Environment.GetEnvironmentVariable("CI_TYPECACHE_OFF") == "1";

        public static bool TryGet(string name, string project, out System.Type t)
        {
            t = null;
            if (off || name == null) return false;
            return cache.TryGetValue(project + "|" + name, out t);
        }

        public static System.Type Put(System.Type t, string name, string project)
        {
            if (!off && name != null) cache[project + "|" + name] = t;
            return t;
        }
    }
}
