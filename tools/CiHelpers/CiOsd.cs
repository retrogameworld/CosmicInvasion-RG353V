// CI-RG353V: on-screen overlays drawn at the end of Paris.Draw into the back buffer:
// FPS counter top right (CI_FPS_OSD=1), the cheat menu (CiCheats) and "LOADING..." in the middle of a black screen
// from the first game update (the game then blocks ~13 s loading everything) until the intro video starts
// (CI_LOADING=0 turns it off).
using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CiHelpers
{
    public static class CiOsd
    {
        static readonly bool fpsOn = Environment.GetEnvironmentVariable("CI_FPS_OSD") == "1";
        static SpriteBatch sb;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static long last; static int frames; static int shown = -1;
        static readonly bool loadingOn = Environment.GetEnvironmentVariable("CI_LOADING") != "0";
        static bool videoSeen;
        static bool LoadingPhase()
        {
            if (!loadingOn || videoSeen) return false;
            var c = CiRes.Current ?? "";
            if (c.IndexOf("Video", StringComparison.Ordinal) >= 0 || c.IndexOf("Cutscene", StringComparison.Ordinal) >= 0 || c.IndexOf("MainMenu", StringComparison.Ordinal) >= 0)
            { videoSeen = true; return false; }
            return true;
        }
        static void DrawLoading(GraphicsDevice gd, int w, int h)
        {
            CiFont.Box(sb, gd, new Rectangle(0, 0, w, h), Color.Black);
            int dots = (int)(clock.ElapsedMilliseconds / 400 % 4);
            const string word = "LOADING";
            int sc = 4, tw = CiFont.Width(word, sc) - sc;   // the word itself is centred (glyphs 3 px + 1 gap, no gap after the last)
            CiFont.Text(sb, gd, word + new string('.', dots), (w - tw) / 2, (h - 5 * sc) / 2, sc, Color.White);   // dots grow to the right
        }
        // first game update, before the long load: put one LOADING frame on the screen (it stays there while the game loads)
        public static void LoadingFrame()
        {
            try
            {
                if (!LoadingPhase()) return;
                var gd = Paris.Engine.Graphics.Renderer.Singleton?.GraphicsDevice;
                if (gd == null) return;
                if (sb == null) sb = new SpriteBatch(gd);
                var pp = gd.PresentationParameters;
                // several frames: the display has more than one buffer and the window may still be mapping (one frame was not seen)
                for (int i = 0; i < 4; i++)
                {
                    gd.SetRenderTarget(null);
                    gd.Viewport = new Viewport(0, 0, pp.BackBufferWidth, pp.BackBufferHeight);
                    gd.Clear(Color.Black);
                    sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                    DrawLoading(gd, pp.BackBufferWidth, pp.BackBufferHeight);
                    sb.End();
                    gd.Present();
                    Microsoft.Xna.Framework.Input.Keyboard.GetState();   // lets SDL pump window events between frames
                    System.Threading.Thread.Sleep(20);
                }
                Console.WriteLine("CI-RG353V: loading screen shown");
            }
            catch (Exception e) { Console.WriteLine("CI-RG353V: loading screen failed: " + e.Message); }
        }

        public static void Draw(Game game)
        {
            frames++;
            long now = clock.ElapsedTicks;
            if (now - last >= Stopwatch.Frequency / 2)
            {
                shown = (int)Math.Round(frames * (double)Stopwatch.Frequency / (now - last));
                frames = 0; last = now;
            }
            bool menu = CiCheats.Open, loading = LoadingPhase();
            if (!(fpsOn && shown >= 0) && !menu && !loading) return;
            var gd = game.GraphicsDevice;
            if (sb == null) sb = new SpriteBatch(gd);
            var oldVp = gd.Viewport;
            var pp = gd.PresentationParameters;
            gd.SetRenderTarget(null);
            gd.Viewport = new Viewport(0, 0, pp.BackBufferWidth, pp.BackBufferHeight);
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            if (loading) DrawLoading(gd, pp.BackBufferWidth, pp.BackBufferHeight);
            if (menu) CiCheats.DrawMenu(sb, gd, pp.BackBufferWidth, pp.BackBufferHeight);
            if (fpsOn && shown >= 0)
            {
                string text = shown + " FPS";
                Color c = shown >= 55 ? new Color(80, 255, 80) : shown >= 30 ? new Color(255, 220, 60) : new Color(255, 70, 70);
                int w = CiFont.Width(text, 2);
                CiFont.Text(sb, gd, text, pp.BackBufferWidth - w - 4, 4, 2, c);
            }
            sb.End();
            gd.Viewport = oldVp;
        }
    }
}
