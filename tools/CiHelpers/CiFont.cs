// CI-RG353V: tiny 3x5 pixel font for the FPS counter and the cheat menu.
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CiHelpers
{
    public static class CiFont
    {
        public const string Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ :-+/'>.()%!? ";
        // 5 rows of 3 bits per glyph (MSB = left)
        static readonly string[] G = {
            "75557","26227","71747","71717","55711","74717","74757","71111","75757","75717",
            "25755","65656","74447","65556","74647","74644","74557","55755","72227","11157","55655","44447","57755","75555","75557",
            "75744","75573","75655","74717","72222","55557","55552","55775","55255","55222","71247",
            "00000","02020","00700","02720","11244","22000","04210","00002","12221","42124","51245","22202","71202","00000" };
        static Texture2D tex;
        public static Texture2D Tex(GraphicsDevice gd)
        {
            if (tex != null) return tex;
            int w = Chars.Length * 4;
            tex = new Texture2D(gd, w, 6);
            var px = new Color[w * 6];
            for (int g = 0; g < Chars.Length; g++)
                for (int y = 0; y < 5; y++)
                {
                    int bits = G[g][y] - '0';
                    for (int x = 0; x < 3; x++) if ((bits >> (2 - x) & 1) != 0) px[y * w + g * 4 + x] = Color.White;
                }
            for (int x = 0; x < 4; x++) px[5 * w + x] = Color.White; // solid cell for boxes
            tex.SetData(px);
            return tex;
        }
        public static void Box(SpriteBatch sb, GraphicsDevice gd, Rectangle r, Color c) => sb.Draw(Tex(gd), r, new Rectangle(0, 5, 1, 1), c);
        public static int Width(string s, int scale) => s.Length * 4 * scale;
        public static void Text(SpriteBatch sb, GraphicsDevice gd, string s, int x, int y, int scale, Color c, bool shadow = true)
        {
            var t = Tex(gd);
            s = s.ToUpperInvariant();
            for (int i = 0; i < s.Length; i++)
            {
                int g = Chars.IndexOf(s[i]); if (g < 0 || s[i] == ' ') continue;
                var src = new Rectangle(g * 4, 0, 3, 5);
                if (shadow) sb.Draw(t, new Rectangle(x + i * 4 * scale + 1, y + 1, 3 * scale, 5 * scale), src, Color.Black);
                sb.Draw(t, new Rectangle(x + i * 4 * scale, y, 3 * scale, 5 * scale), src, c);
            }
        }
    }
}
