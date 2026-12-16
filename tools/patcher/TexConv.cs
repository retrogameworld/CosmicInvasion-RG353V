// CI-RG353V texture converter (C# port of scripts/convert_textures.py, so the setup can run it on the handheld with
// PortMaster's Mono; the only tool it needs is astcenc).
// Rewrites the game's Color (32-bit) .zxnb textures, in place, into the carriers our FNA3D build reads with
// CI_TEXFORMATS=1 (patches/fna3d_ci_formats.py):
//   - palette-indexed sprite sheets (a .zpbn next to them names a ...Palette): only the red channel (the palette index),
//     1 byte per pixel, rows padded to 4, labelled Dxt3. Lossless.
//   - everything else: ASTC 4x4 blocks, labelled Dxt5 (astcenc; Content/Fonts with CI_FONT_QUALITY, default -thorough).
// Tiny textures (< 64x64) and anything already converted stay as they are, so a stopped run can simply run again.
// usage: ci-patcher.exe --textures <ContentDir> <astcenc> [jobs] [quality]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

static class TexConv
{
    const int COLOR = 0, DXT3 = 5, DXT5 = 6;

    static int V7(byte[] x, ref int k)
    {
        int r = 0, s = 0;
        while (true) { int b = x[k++]; r |= (b & 0x7f) << s; s += 7; if (b < 0x80) return r; }
    }

    class Tex { public int Head, Fmt, W, H; public List<byte[]> Levels = new List<byte[]>(); public byte[] Tail; }

    static Tex Parse(byte[] x)
    {
        int k = 10;
        int n = V7(x, ref k);
        for (int i = 0; i < n; i++) { int l = V7(x, ref k); k += l + 4; }
        V7(x, ref k); V7(x, ref k);
        var t = new Tex { Head = k };
        t.Fmt = BitConverter.ToInt32(x, k); t.W = BitConverter.ToInt32(x, k + 4); t.H = BitConverter.ToInt32(x, k + 8);
        int lv = BitConverter.ToInt32(x, k + 12); k += 16;
        for (int i = 0; i < lv; i++)
        {
            int sz = BitConverter.ToInt32(x, k); k += 4;
            if (k + sz > x.Length) throw new Exception("level " + i + " runs past the end");
            var d = new byte[sz]; Buffer.BlockCopy(x, k, d, 0, sz); t.Levels.Add(d); k += sz;
        }
        t.Tail = new byte[x.Length - k]; Buffer.BlockCopy(x, k, t.Tail, 0, t.Tail.Length);
        return t;
    }

    static byte[] Build(byte[] x, Tex t, int fmt, List<byte[]> levels)
    {
        var ms = new MemoryStream();
        ms.Write(x, 0, t.Head);
        var w = new BinaryWriter(ms);
        w.Write(fmt); w.Write(t.W); w.Write(t.H); w.Write(levels.Count);
        foreach (var d in levels) { w.Write(d.Length); w.Write(d); }
        w.Write(t.Tail); w.Flush();
        var body = ms.ToArray();
        BitConverter.GetBytes((uint)body.Length).CopyTo(body, 6);
        var o = new MemoryStream();
        using (var z = new DeflateStream(o, CompressionLevel.Optimal, true)) z.Write(body, 0, body.Length);
        return o.ToArray();
    }

    static byte[] Inflate(byte[] c)
    {
        using (var z = new DeflateStream(new MemoryStream(c), CompressionMode.Decompress))
        using (var o = new MemoryStream()) { z.CopyTo(o); return o.ToArray(); }
    }

    // .zpbn files that name a ...Palette: the ...Texture paths they name (next to the .zpbn) are palette-indexed sheets
    static HashSet<string> PalettedSet(string src)
    {
        var pal = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in Directory.EnumerateFiles(src, "*.zpbn", SearchOption.AllDirectories))
        {
            byte[] x;
            try { x = Inflate(File.ReadAllBytes(f)); } catch { continue; }
            var strs = new HashSet<string>();
            int st = -1;
            for (int i = 0; i <= x.Length; i++)
            {
                bool pr = i < x.Length && x[i] >= 0x20 && x[i] <= 0x7e;
                if (pr && st < 0) st = i;
                if (!pr && st >= 0) { if (i - st >= 4) strs.Add(Encoding.ASCII.GetString(x, st, i - st)); st = -1; }
            }
            if (!strs.Any(s => s.EndsWith("Palette"))) continue;
            var dir = Path.GetDirectoryName(f);
            foreach (var s in strs)
                if (s.Contains("Texture") && !s.Contains("Palette"))
                {
                    var p = Path.GetFullPath(Path.Combine(dir, s.Replace('\\', '/') + ".zxnb"));
                    if (File.Exists(p)) pal.Add(p);
                }
        }
        return pal;
    }

    static byte[] R8(byte[] rgba, int w, int h)
    {
        int pw = (w + 3) & ~3, ph = (h + 3) & ~3;
        var o = new byte[pw * ph];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[y * pw + x] = rgba[(y * w + x) * 4];
        return o;
    }

    static string Astcenc;
    static readonly SemaphoreSlim BigGate = new SemaphoreSlim(1);   // one large texture (> 4 Mpixel) at a time: RAM
    static byte[] Astc(byte[] rgba, int w, int h, string preset, string tmp, int threads)
    {
        // 32-bit TGA, top-left origin (descriptor 0x28), BGRA order
        string ti = Path.Combine(tmp, "i.tga"), to = Path.Combine(tmp, "o.astc");
        using (var f = new BinaryWriter(File.Create(ti)))
        {
            f.Write(new byte[] { 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            f.Write((ushort)w); f.Write((ushort)h); f.Write((byte)32); f.Write((byte)0x28);
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = rgba[i * 4 + 2]; px[i * 4 + 1] = rgba[i * 4 + 1]; px[i * 4 + 2] = rgba[i * 4]; px[i * 4 + 3] = rgba[i * 4 + 3]; }
            f.Write(px);
        }
        File.Delete(to);
        var psi = new ProcessStartInfo(Astcenc, "-cl \"" + ti + "\" \"" + to + "\" 4x4 " + preset + " -j " + threads + " -silent") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(psi))
        {
            string err = p.StandardError.ReadToEnd(); p.StandardOutput.ReadToEnd(); p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception("astcenc " + p.ExitCode + " " + err.Trim());
        }
        var a = File.ReadAllBytes(to);
        int want = ((w + 3) / 4) * ((h + 3) / 4) * 16;
        if (a.Length - 16 != want) throw new Exception("astc size " + (a.Length - 16) + " != " + want);
        var d = new byte[want]; Buffer.BlockCopy(a, 16, d, 0, want);
        return d;
    }

    public static int Run(string[] a)
    {
        string src = Path.GetFullPath(a[1]); Astcenc = a[2];
        int jobs = a.Length > 3 ? int.Parse(a[3]) : Environment.ProcessorCount;
        string quality = a.Length > 4 ? a[4] : "-medium";
        string fontQuality = Environment.GetEnvironmentVariable("CI_FONT_QUALITY") ?? "-thorough";
        var pal = PalettedSet(src);
        var files = Directory.EnumerateFiles(src, "*.zxnb", SearchOption.AllDirectories).Select(Path.GetFullPath)
                    .OrderByDescending(f => new FileInfo(f).Length).ToList();
        Console.WriteLine(files.Count + " textures, " + files.Count(pal.Contains) + " paletted");
        int next = -1, done = 0, nR8 = 0, nAstc = 0, nKeep = 0, nErr = 0;
        long inB = 0, outB = 0;
        var lk = new object();
        var sw = Stopwatch.StartNew();
        var threads = new List<Thread>();
        for (int j = 0; j < jobs; j++)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "ci-texconv-" + Process.GetCurrentProcess().Id + "-" + j);
            Directory.CreateDirectory(tmp);
            var th = new Thread(() =>
            {
                int i;
                while ((i = Interlocked.Increment(ref next)) < files.Count)
                {
                    string path = files[i], rel = path.Substring(src.Length).TrimStart('/');
                    string kind; long a0 = 0, b0 = 0;
                    try
                    {
                        var x = Inflate(File.ReadAllBytes(path));
                        var t = Parse(x);
                        bool isPal = pal.Contains(path);
                        bool big = (long)t.W * t.H > 4 << 20;
                        if (t.Fmt != COLOR || t.W * t.H < 64 * 64) kind = "keep";
                        else
                        {
                            if (big) BigGate.Wait();
                            try {
                            var nl = new List<byte[]>();
                            for (int l = 0; l < t.Levels.Count; l++)
                            {
                                int lw = Math.Max(t.W >> l, 1), lh = Math.Max(t.H >> l, 1);
                                nl.Add(isPal ? R8(t.Levels[l], lw, lh) : Astc(t.Levels[l], lw, lh, rel.StartsWith("Fonts") ? fontQuality : quality, tmp, big ? jobs : 1));
                            }
                            var data = Build(x, t, isPal ? DXT3 : DXT5, nl);
                            File.WriteAllBytes(path + ".new", data);
                            File.Delete(path); File.Move(path + ".new", path);   // replaced only once the new file is complete
                            kind = isPal ? "r8" : "astc"; a0 = t.Levels.Sum(d => (long)d.Length); b0 = nl.Sum(d => (long)d.Length);
                            } finally { if (big) BigGate.Release(); }
                        }
                    }
                    catch (Exception e) { kind = "error"; Console.WriteLine("  kept " + rel + ": " + e.Message); }
                    lock (lk)
                    {
                        done++; inB += a0; outB += b0;
                        if (kind == "r8") nR8++; else if (kind == "astc") nAstc++; else if (kind == "keep") nKeep++; else nErr++;
                        if (done % 25 == 0 || done == files.Count)
                            Console.WriteLine("TEX " + done + "/" + files.Count + " " + (int)sw.Elapsed.TotalSeconds + "s");
                    }
                }
                try { Directory.Delete(tmp, true); } catch { }
            });
            th.Start(); threads.Add(th);
        }
        foreach (var th in threads) th.Join();
        Console.WriteLine("textures: " + nAstc + " astc, " + nR8 + " r8, " + nKeep + " kept, " + nErr + " errors; " + (inB >> 20) + " MB -> " + (outB >> 20) + " MB in " + (int)sw.Elapsed.TotalSeconds + " s");
        Console.WriteLine("textures OK");
        return 0;
    }
}
