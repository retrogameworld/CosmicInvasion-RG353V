// CI-RG353V: even scaling. The game draws every sprite / glyph straight onto the 640x480 screen at 1.33x (menus,
// cutscenes) or 1.78x (stages) with point sampling, so pixel-font letters came out uneven ("r" like "n"), and HUD text
// drawn at 3/4 (CiMenu43 HUD fit) lost whole pixel rows. Now Paris.Render's frame-level Renderer.Begin/End are
// replaced: the frame is drawn at exactly 2x the game resolution into a render target (every pixel 2x2, 3/4 text 1.5x,
// no rows lost), then that picture is drawn onto the screen with linear filtering, letterboxed to its aspect.
// Any render-target route costs fps in fights (JIT build: direct 57.5, 1x + sharp bilinear 53, 2x 54), so stages in
// play keep the game's direct drawing (the speech bubble is full size now and readable that way). Paused stages
// (HUD menus at 3/4) draw at 2x; menus and cutscenes draw at 1x, doubled with point sampling (even pixels) and
// filtered onto the screen ("sharp bilinear").
// CI_SCALE=0 = the game's own direct drawing; CI_SCALE_N=1|2 forces the drawing scale.
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Paris.Engine.Graphics;

namespace CiHelpers
{
    public static class CiScale
    {
        static readonly bool on = Environment.GetEnvironmentVariable("CI_SCALE") != "0";
        static readonly int forcedN = int.TryParse(Environment.GetEnvironmentVariable("CI_SCALE_N"), out var n) && n > 0 ? n : 0;
        static RenderTarget2D rt1, rt2; static SpriteBatch sb; static bool active; static bool logged; static int N;
        // colour only: screens that fade to a transparent clear colour (Filter Agency) must not carry alpha 0 onto the
        // screen, where the display shows the layer underneath (EmulationStation's last picture) through it
        static readonly BlendState rgbOnly = new BlendState { ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.Zero, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.Zero, ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue };
        static RenderTarget2D Ensure(ref RenderTarget2D t, GraphicsDevice gd, int w, int h)
        {
            if (t == null || t.Width != w || t.Height != h)
            {
                t?.Dispose();
                t = new RenderTarget2D(gd, w, h, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
                Console.WriteLine("CI-RG353V: render target " + w + "x" + h);
            }
            return t;
        }

        // replaces Renderer.Begin(clear, pos) at the start of Paris.Render
        public static void FrameBegin(Renderer r, bool clear, Vector2 pos)
        {
            active = false;
            try
            {
                var gd = r?.GraphicsDevice;
                if (!on || gd == null || (CiRes.InStage && !CiRes.Paused && forcedN == 0)) { r.Begin(clear, pos); return; }
                var res = Paris.Engine.Data.EngineSettings.Singleton.GameResolution;
                N = forcedN > 0 ? forcedN : (CiRes.InStage && CiRes.Paused ? 2 : 1);
                int w = (int)res.X * N, h = (int)res.Y * N;
                var t = N == 1 ? Ensure(ref rt1, gd, w, h) : Ensure(ref rt2, gd, w, h);
                var vp = new Viewport(0, 0, w, h);
                r.SetRenderTarget(t, r.GetViewportProjection(vp));
                r.Begin(true, pos, vp, N, false);
                active = true;
            }
            catch (Exception e)
            {
                if (!logged) { logged = true; Console.WriteLine("CI-RG353V: scaled frame failed: " + e); }
                try { r.SetRenderTarget(null, null); } catch { }
                r.Begin(clear, pos);
            }
        }

        // replaces Renderer.End() at the end of Paris.Render
        public static void FrameEnd(Renderer r)
        {
            r.End();
            if (!active) return;
            active = false;
            var gd = r.GraphicsDevice;
            if (sb == null) sb = new SpriteBatch(gd);
            var src = N == 1 ? rt1 : rt2;
            if (N == 1)
            {
                // 1x frame -> 2x with point sampling (every pixel 2x2), then the filtered draw below
                var d = Ensure(ref rt2, gd, rt1.Width * 2, rt1.Height * 2);
                r.SetRenderTarget(d, null);
                gd.Viewport = new Viewport(0, 0, d.Width, d.Height);
                sb.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                sb.Draw(rt1, new Rectangle(0, 0, d.Width, d.Height), Color.White);
                sb.End();
                src = d;
            }
            r.SetRenderTarget(null, null);
            var pp = gd.PresentationParameters;
            int bw = pp.BackBufferWidth, bh = pp.BackBufferHeight;
            gd.Viewport = new Viewport(0, 0, bw, bh);
            gd.Clear(Color.Black);
            float s = Math.Min(bw / (float)src.Width, bh / (float)src.Height);
            int dw = (int)Math.Round(src.Width * s), dh = (int)Math.Round(src.Height * s);
            sb.Begin(SpriteSortMode.Immediate, rgbOnly, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            sb.Draw(src, new Rectangle((bw - dw) / 2, (bh - dh) / 2, dw, dh), Color.White);
            sb.End();
            r.SetViewport();   // the game's own (letterboxed) viewport again for anything drawn after the frame
        }
    }
}
