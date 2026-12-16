// CI-RG353V: the game inflates its content with Ionic.Zlib (managed C#), which dominates start-up on the RK3566.
// The patcher sends every "new Ionic.Zlib.DeflateStream(s, mode)" here: for decompression we return Mono's
// System.IO.Compression.DeflateStream (native zlib, same raw-deflate format) behind a 64 KB buffer, so the
// game's many small BinaryReader reads don't each cross into native code. CI_ZLIB_OFF=1: original Ionic stream.
using System;
using System.IO;

namespace CiHelpers
{
    public static class CiZip
    {
        static readonly bool off = Environment.GetEnvironmentVariable("CI_ZLIB_OFF") == "1";
        static bool told;

        public static Stream Open(Stream s, Ionic.Zlib.CompressionMode mode)
        {
            if (off || mode != Ionic.Zlib.CompressionMode.Decompress)
                return new Ionic.Zlib.DeflateStream(s, mode);
            if (!told) { told = true; Console.WriteLine("CI-RG353V: content inflated with native zlib"); }
            return new BufferedStream(new System.IO.Compression.DeflateStream(s, System.IO.Compression.CompressionMode.Decompress), 65536);
        }
    }
}
