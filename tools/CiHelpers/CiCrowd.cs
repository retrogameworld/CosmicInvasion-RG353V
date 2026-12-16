// CI-RG353V: lighter crowd scenes. Cutscene extras ("CS_NPC..." objects, e.g. the ~17 civilians fleeing at the start
// of the Daily Bugle) each need their own draw calls; the RK3566 can't do them all in a 60 fps frame. Half of them are
// not drawn (they still move, so cutscene timing is unchanged). CI_CROWD=all: draw everyone.
// CI_CROWD_HIDE="name,name": which ones to hide (default: the B duplicates and three more).
using System;
using System.Runtime.CompilerServices;

namespace CiHelpers
{
    public static class CiCrowd
    {
        static readonly bool all = Environment.GetEnvironmentVariable("CI_CROWD") == "all";
        static readonly string[] hide = (Environment.GetEnvironmentVariable("CI_CROWD_HIDE")
            ?? "CS_NPCGranny01B,CS_NPCGranny02,CS_NPCKid01B,CS_NPCKid02,CS_NPCKid02B,CS_NPCMan01B,CS_NPCOldman02,CS_NPCWoman02B").Split(',');
        sealed class Flag { public bool Hidden; }
        static readonly ConditionalWeakTable<object, Flag> seen = new ConditionalWeakTable<object, Flag>();

        public static bool Hidden(object o)
        {
            if (all || o == null) return false;
            if (seen.TryGetValue(o, out var f)) return f.Hidden;
            var name = (o as Paris.Engine.GameObject2d)?.Name ?? "";
            f = new Flag { Hidden = name.StartsWith("CS_NPC", StringComparison.Ordinal) && Array.IndexOf(hide, name) >= 0 };
            seen.Add(o, f);
            return f.Hidden;
        }
    }
}
