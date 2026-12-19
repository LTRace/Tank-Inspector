using System;
using System.IO;
using System.IO.Compression;

namespace Smellyriver.TankInspector.Export
{
    /// <summary>Minimal PNG writer (8-bit RGBA or RGB, no filtering), so the exporter needs no imaging library.</summary>
    internal static class PngEncoder
    {
        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; ++n)
            {
                var c = n;
                for (var k = 0; k < 8; ++k)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        /// <summary>Encodes BGRA8 pixels (as DdsDecoder produces them). With <paramref name="keepAlpha"/> false the alpha channel is dropped.</summary>
        public static byte[] EncodeBgra(byte[] bgra, int width, int height, bool keepAlpha)
        {
            var channels = keepAlpha ? 4 : 3;
            var rowBytes = width * channels + 1;
            var raw = new byte[(long)rowBytes * height];
            for (var y = 0; y < height; ++y)
            {
                var o = y * rowBytes;
                raw[o++] = 0;   // filter: none
                var s = y * width * 4;
                for (var x = 0; x < width; ++x, s += 4)
                {
                    raw[o++] = bgra[s + 2];
                    raw[o++] = bgra[s + 1];
                    raw[o++] = bgra[s];
                    if (keepAlpha)
                        raw[o++] = bgra[s + 3];
                }
            }

            using (var output = new MemoryStream())
            {
                output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);

                var header = new byte[13];
                WriteBigEndian(header, 0, (uint)width);
                WriteBigEndian(header, 4, (uint)height);
                header[8] = 8;                          // bit depth
                header[9] = (byte)(keepAlpha ? 6 : 2);  // colour type: RGBA / RGB
                WriteChunk(output, "IHDR", header);

                byte[] compressed;
                using (var z = new MemoryStream())
                {
                    z.WriteByte(0x78);
                    z.WriteByte(0x01);
                    using (var deflate = new DeflateStream(z, CompressionLevel.Fastest, true))
                        deflate.Write(raw, 0, raw.Length);
                    var adler = Adler32(raw);
                    var tail = new byte[4];
                    WriteBigEndian(tail, 0, adler);
                    z.Write(tail, 0, 4);
                    compressed = z.ToArray();
                }
                WriteChunk(output, "IDAT", compressed);
                WriteChunk(output, "IEND", new byte[0]);
                return output.ToArray();
            }
        }

        private static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            var i = 0;
            while (i < data.Length)
            {
                var n = Math.Min(5552, data.Length - i);
                for (var k = 0; k < n; ++k)
                {
                    a += data[i++];
                    b += a;
                }
                a %= 65521;
                b %= 65521;
            }
            return (b << 16) | a;
        }

        private static void WriteChunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4];
            WriteBigEndian(len, 0, (uint)data.Length);
            s.Write(len, 0, 4);
            var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(typeBytes, 0, 4);
            s.Write(data, 0, data.Length);
            var crc = 0xFFFFFFFFu;
            foreach (var t in typeBytes)
                crc = CrcTable[(crc ^ t) & 0xFF] ^ (crc >> 8);
            foreach (var t in data)
                crc = CrcTable[(crc ^ t) & 0xFF] ^ (crc >> 8);
            var c = new byte[4];
            WriteBigEndian(c, 0, crc ^ 0xFFFFFFFFu);
            s.Write(c, 0, 4);
        }

        private static void WriteBigEndian(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24);
            b[o + 1] = (byte)(v >> 16);
            b[o + 2] = (byte)(v >> 8);
            b[o + 3] = (byte)v;
        }
    }
}
