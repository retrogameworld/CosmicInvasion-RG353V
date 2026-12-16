// CI-RG353V: camera in 4:3 stages. The levels are authored for the game's 480x270 view: the camera path starts 240 px from
// the left end, and a CameraBlockTrigger without its own zone uses "the game resolution" as its arena. With our 360 px
// view that arena became 360 wide: its centre (left + 180) lay before the path start (left + 240),
// WaypointContainer.GetClosestPos found nothing (float.MinValue), the "camera has arrived" test never passed and the
// waves / boss never started: Stage08 part 3 (Venom) and the first screen of Stage09 could not be finished (2026-12-15).
// Now: arenas keep the authored 480x270 (ZoneRes), the 360 view pans inside them (the limits use the real view size),
// the path is extended by half the width difference at both ends so the outer 60 px can be reached, and the arrival test
// has a tolerance. CI_CAMFIX=0 = off.
using System;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Paris.Engine.Gameplay;

namespace CiHelpers
{
    public static class CiCam
    {
        static readonly bool off = Environment.GetEnvironmentVariable("CI_CAMFIX") == "0";
        static bool On => !off && CiRes.StageNarrow;
        static readonly ConditionalWeakTable<WaypointInfo, object> added = new ConditionalWeakTable<WaypointInfo, object>();   // our own points

        // Hazard.TrySetupWarning, "is the trap on screen": a fixed trap (no physics body) is always inside the authored view,
        // but can be outside ours; the off-screen branch then read the missing body -> NullReferenceException, game gone
        // (Stage11 part 3, 2026-12-15). Such a trap gets the on-ground warning it was made for.
        public static bool WarnOnGround(bool inView, object body) => inView || body == null;

        // CameraBlockTrigger.get_Zone, default arena size
        public static Vector2 ZoneRes(Vector2 v) => On ? new Vector2(480f, 270f) : v;

        // CameraBlockTrigger.StateActivating: camera.PathPosRatio == _midPointRatio
        public static bool Near(float path, float mid) => path == mid || (On && mid >= 0f && Math.Abs(path - mid) < 0.0005f);

        // CameraBlockTrigger.FindCamBlockZoneLimits: GetClosestPos; a point past the path's ends (or in the gap at a corner)
        // gives float.MinValue: take the nearest point of the path instead
        public static Vector2 LimitPos(WaypointContainer w, Vector2 pos, bool flat, out float ratio)
        {
            var r = w.GetClosestPos(pos, flat, out ratio);
            if (On && ratio == float.MinValue) r = w.GetClosestPos(pos, true, out ratio);
            return r;
        }

        // WaypointContainer.Init start. Init can run again on the same object, with the same list (leave it) or with a list
        // the game has read again from the level file (extend it again): recognised by our own points.
        public static void ExtendPath(WaypointContainer w)
        {
            if (!On || w?.Waypoints == null || w.Waypoints.Count < 2) return;
            float ext = (480f - CiRes.StageViewWidth) / 2f;
            var p = w.Waypoints; int n = p.Count;
            if (added.TryGetValue(p[0], out _) || added.TryGetValue(p[n - 1], out _)) return;
            float a = Side(p[0].Position, p[1].Position), b = Side(p[n - 2].Position, p[n - 1].Position);
            var first = p[0]; var last = p[n - 1];
            if (a != 0f) p.Insert(0, Point(first.Position - new Vector2(a * ext, 0f), first.Tolerance));
            if (b != 0f) p.Add(Point(last.Position + new Vector2(b * ext, 0f), last.Tolerance));
        }
        static WaypointInfo Point(Vector2 pos, float tolerance)
        {
            var i = new WaypointInfo { Position = pos, Tolerance = tolerance };
            added.Add(i, null);
            return i;
        }
        // walking direction of an end segment: -1/+1, 0 = (nearly) vertical, where the view height is the authored one
        static float Side(Vector2 from, Vector2 to)
        {
            var d = to - from;
            return Math.Abs(d.X) < 1f || Math.Abs(d.X) < Math.Abs(d.Y) * 0.5f ? 0f : Math.Sign(d.X);
        }
    }
}
