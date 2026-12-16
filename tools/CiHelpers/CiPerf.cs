// CI-RG353V: render-target savings for the Mali (each switch costs ~0.5 ms of CPU in the driver).
//  CI_FLATSHADOWS=1: RenderList.ShadowRenderTarget reads as null, so shadows are drawn directly (the game's own
//                    path without a shadow target) instead of into a target that is then blended at 75%.
//  CI_SKIPWIPE=1:    Scene2d's per-frame "wipe transition" pass only draws the HUD's RenderSecondaryView, which
//                    is empty in this game: run it once per target (to clear it), then skip it.
using System;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CiHelpers
{
    public static class CiPerf
    {
        // CI_SHADOWS: pass = the game's own single shadow pass (all shadows before the objects), drawn straight into the
        // world image (no extra render target, and characters' palette batches stay back to back); flat = each shadow
        // right before its object; rt = original (shadow target blended at 75%). Default from CI_FLATSHADOWS: flat.
        static readonly string mode = Environment.GetEnvironmentVariable("CI_SHADOWS") ?? (Environment.GetEnvironmentVariable("CI_FLATSHADOWS") == "1" ? "flat" : "rt");
        static readonly bool flat = mode == "flat", pass = mode == "pass";
        public static void ShadowPush(Paris.Engine.Graphics.Renderer r, bool clear, Vector2 pos, Viewport vp, float scale, bool depth, RenderTarget2D target, Matrix? proj, Effect effect)
        { if (!pass) r.Push(clear, pos, vp, scale, depth, target, proj, effect); }
        public static void ShadowPop(Paris.Engine.Graphics.Renderer r) { if (!pass) r.Pop(); }
        public static void ShadowComposite(Paris.Engine.Graphics.Renderer r, Texture2D tex, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col, float prio)
        { if (!pass) r.DrawTexture(tex, a, b, c, d, col, prio); }
        static readonly bool skipWipe = Environment.GetEnvironmentVariable("CI_SKIPWIPE") == "1";
        static readonly ConditionalWeakTable<object, object> wiped = new ConditionalWeakTable<object, object>();
        public static RenderTarget2D ShadowRT(RenderTarget2D rt) => flat ? null : rt;
        public static bool WipePass(object rt)
        {
            if (!skipWipe || rt == null) return true;
            if (wiped.TryGetValue(rt, out _)) return false;
            wiped.Add(rt, null);
            return true;
        }
    }
}
