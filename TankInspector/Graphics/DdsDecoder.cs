using System;
using System.Collections.Generic;

namespace Smellyriver.TankInspector.Graphics
{
    /// <summary>
    /// CPU decoder for DDS textures that Direct3D 9 / D3DX9 cannot load: files with a "DX10" header, in particular
    /// BC7 (DXGI 98/99), which World of Tanks uses for newer vehicles (e.g. tier XI). Produces BGRA8 pixels
    /// (Direct3D 9 A8R8G8B8 memory order) for every mip level.
    /// The BC7 partition/anchor/weight tables are the standard ones from the BC7 format specification.
    /// </summary>
    internal static class DdsDecoder
    {
        public sealed class DecodedImage
        {
            public int Width;
            public int Height;
            public List<byte[]> Mips = new List<byte[]>();   // BGRA8, tightly packed rows
        }

        private const int DxgiRgba8 = 28, DxgiRgba8Srgb = 29, DxgiBgra8 = 87, DxgiBgra8Srgb = 91,
                          DxgiBc4 = 80, DxgiBc4Snorm = 81, DxgiBc5 = 83, DxgiBc5Snorm = 84;
        private const int DxgiBc1 = 71, DxgiBc1Srgb = 72, DxgiBc3 = 77, DxgiBc3Srgb = 78, DxgiBc7 = 98, DxgiBc7Srgb = 99;

        /// <summary>True if the data is a DDS file with a DX10 extended header (which D3DX9 can't read).</summary>
        public static bool HasDx10Header(byte[] data)
        {
            return data != null && data.Length >= 148
                   && data[0] == 'D' && data[1] == 'D' && data[2] == 'S' && data[3] == ' '
                   && data[84] == 'D' && data[85] == 'X' && data[86] == '1' && data[87] == '0';
        }

        /// <summary>A legacy (non-DX10) DXT1/DXT3/DXT5 DDS file, ready to be copied into a GPU texture as-is.</summary>
        public sealed class CompressedImage
        {
            public int Width;
            public int Height;
            public int BlockBytes;          // 8 for DXT1, 16 for DXT3/DXT5
            public string FourCC;           // "DXT1", "DXT3" or "DXT5"
            public List<byte[]> Mips = new List<byte[]>();  // block data per level, rows of blocks tightly packed
        }

        /// <summary>
        /// Parses a plain DXT1/3/5 DDS without D3DX. D3DX9 (d3dx9_43.dll) crashes with an access violation on some
        /// newer WoT textures (seen on 3D-style HD textures), which kills the whole process, so these are uploaded
        /// directly instead. Returns false for anything else (the caller then falls back to D3DX).
        /// </summary>
        public static bool TryParseCompressed(byte[] data, out CompressedImage image)
        {
            image = null;
            if (data == null || data.Length < 128 || data[0] != 'D' || data[1] != 'D' || data[2] != 'S' || data[3] != ' ')
                return false;
            if (BitConverter.ToInt32(data, 4) != 124)
                return false;
            var pfFlags = BitConverter.ToInt32(data, 80);
            if ((pfFlags & 0x4) == 0)          // DDPF_FOURCC
                return false;
            var fourCC = System.Text.Encoding.ASCII.GetString(data, 84, 4);
            int blockBytes;
            if (fourCC == "DXT1") blockBytes = 8;
            else if (fourCC == "DXT3" || fourCC == "DXT5") blockBytes = 16;
            else return false;

            var flags = BitConverter.ToInt32(data, 8);
            var height = BitConverter.ToInt32(data, 12);
            var width = BitConverter.ToInt32(data, 16);
            var mipCount = (flags & 0x20000) != 0 ? BitConverter.ToInt32(data, 28) : 1;   // DDSD_MIPMAPCOUNT
            var caps2 = BitConverter.ToInt32(data, 112);
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (width % 4) != 0 || (height % 4) != 0)
                return false;
            if ((caps2 & 0x200) != 0 || (caps2 & 0x200000) != 0)   // cube maps / volume textures: leave to D3DX
                return false;
            mipCount = Math.Max(1, Math.Min(mipCount, 16));

            var result = new CompressedImage { Width = width, Height = height, BlockBytes = blockBytes, FourCC = fourCC };
            long offset = 128;
            for (var level = 0; level < mipCount; ++level)
            {
                var w = Math.Max(1, width >> level);
                var h = Math.Max(1, height >> level);
                var size = (long)((w + 3) / 4) * ((h + 3) / 4) * blockBytes;
                if (offset + size > data.Length)
                    break;
                var mip = new byte[size];
                Buffer.BlockCopy(data, (int)offset, mip, 0, (int)size);
                result.Mips.Add(mip);
                offset += size;
            }

            if (result.Mips.Count == 0)
                return false;
            image = result;
            return true;
        }

        /// <summary>Decodes the top level of a DXT1/DXT5 image to BGRA8 (used for single-level textures that need mips).</summary>
        public static bool TryDecodeTopLevel(CompressedImage c, out DecodedImage image)
        {
            image = null;
            if (c == null || c.Mips.Count == 0 || (c.FourCC != "DXT1" && c.FourCC != "DXT5"))
                return false;
            int w = c.Width, h = c.Height, bw = (w + 3) / 4, bh = (h + 3) / 4;
            var src = c.Mips[0];
            if (src.Length < (long)bw * bh * c.BlockBytes)
                return false;
            var pixels = new byte[w * h * 4];
            var isDxt1 = c.FourCC == "DXT1";
            System.Threading.Tasks.Parallel.For(0, bh, by =>
            {
                var block = new byte[64];
                for (var bx = 0; bx < bw; ++bx)
                {
                    var o = (by * bw + bx) * c.BlockBytes;
                    if (isDxt1) DecodeBc1Block(src, o, block, 0, true);
                    else DecodeBc3Block(src, o, block);
                    for (var py = 0; py < 4; ++py)
                    {
                        var y = by * 4 + py;
                        if (y >= h) break;
                        for (var px = 0; px < 4; ++px)
                        {
                            var x = bx * 4 + px;
                            if (x >= w) break;
                            Buffer.BlockCopy(block, (py * 4 + px) * 4, pixels, (y * w + x) * 4, 4);
                        }
                    }
                }
            });
            image = new DecodedImage { Width = w, Height = h };
            image.Mips.Add(pixels);
            return true;
        }

        /// <summary>
        /// Adds a full 2x2 box-filtered mip chain to an image that only has its top level (many HD textures ship
        /// without mips; D3DX used to generate them, and without mips the model shimmers when zoomed out).
        /// </summary>
        public static void GenerateMips(DecodedImage image)
        {
            if (image == null || image.Mips.Count != 1)
                return;
            int w = image.Width, h = image.Height;
            var prev = image.Mips[0];
            while (w > 1 || h > 1)
            {
                int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
                var next = new byte[nw * nh * 4];
                var p = prev; int pw = w, ph = h;
                System.Threading.Tasks.Parallel.For(0, nh, y =>
                {
                    int y0 = Math.Min(y * 2, ph - 1), y1 = Math.Min(y * 2 + 1, ph - 1);
                    for (var x = 0; x < nw; ++x)
                    {
                        int x0 = Math.Min(x * 2, pw - 1), x1 = Math.Min(x * 2 + 1, pw - 1);
                        int a = (y0 * pw + x0) * 4, b = (y0 * pw + x1) * 4, c = (y1 * pw + x0) * 4, d = (y1 * pw + x1) * 4;
                        var o = (y * nw + x) * 4;
                        for (var k = 0; k < 4; ++k)
                            next[o + k] = (byte)((p[a + k] + p[b + k] + p[c + k] + p[d + k] + 2) >> 2);
                    }
                });
                image.Mips.Add(next);
                prev = next; w = nw; h = nh;
            }
        }

        public static int GetDxgiFormat(byte[] data)
        {
            return HasDx10Header(data) ? BitConverter.ToInt32(data, 128) : -1;
        }

        public static bool TryDecode(byte[] data, out DecodedImage image)
        {
            image = null;
            if (!HasDx10Header(data))
                return false;

            var height = BitConverter.ToInt32(data, 12);
            var width = BitConverter.ToInt32(data, 16);
            var mipCount = Math.Max(1, BitConverter.ToInt32(data, 28));
            var dxgi = BitConverter.ToInt32(data, 128);
            var arraySize = BitConverter.ToInt32(data, 140);
            // texture arrays (e.g. the shared Detail_T2DA detail map): slice 0 comes first, so decoding
            // just the first slice's mip chain gives a usable 2D texture
            if (width <= 0 || height <= 0)
                return false;

            int blockBytes;
            Action<byte[], int, byte[], int, int> decodeBlock;   // src, srcOffset, dst(4x4 BGRA = 64 bytes), unused, unused
            switch (dxgi)
            {
                case DxgiBc7:
                case DxgiBc7Srgb:
                    blockBytes = 16;
                    decodeBlock = (s, o, d, a, b) => DecodeBc7Block(s, o, d);
                    break;
                case DxgiBc1:
                case DxgiBc1Srgb:
                    blockBytes = 8;
                    decodeBlock = (s, o, d, a, b) => DecodeBc1Block(s, o, d, 0, true);
                    break;
                case DxgiBc3:
                case DxgiBc3Srgb:
                    blockBytes = 16;
                    decodeBlock = (s, o, d, a, b) => DecodeBc3Block(s, o, d);
                    break;
                case DxgiBc4:
                    blockBytes = 8;
                    decodeBlock = (s, o, d, a, b) => DecodeBc4Block(s, o, d);
                    break;
                case DxgiBc5:
                    blockBytes = 16;
                    decodeBlock = (s, o, d, a, b) => DecodeBc5Block(s, o, d);
                    break;
                case DxgiRgba8:
                case DxgiRgba8Srgb:
                case DxgiBgra8:
                case DxgiBgra8Srgb:
                    return TryDecodeUncompressed(data, width, height, mipCount, dxgi == DxgiRgba8 || dxgi == DxgiRgba8Srgb, out image);
                default:
                    return false;
            }

            var result = new DecodedImage { Width = width, Height = height };
            var offset = 148;
            for (var level = 0; level < mipCount; ++level)
            {
                var w = Math.Max(1, width >> level);
                var h = Math.Max(1, height >> level);
                var bw = (w + 3) / 4;
                var bh = (h + 3) / 4;
                if (offset + bw * bh * blockBytes > data.Length)
                    break;

                var pixels = new byte[w * h * 4];
                var levelOffset = offset;
                // block rows are independent: decode them in parallel (HD textures are up to 4096x4096)
                System.Threading.Tasks.Parallel.For(0, bh, by =>
                {
                    var block = new byte[64];
                    var rowOffset = levelOffset + by * bw * blockBytes;
                    for (var bx = 0; bx < bw; ++bx)
                    {
                        decodeBlock(data, rowOffset + bx * blockBytes, block, 0, 0);
                        for (var py = 0; py < 4; ++py)
                        {
                            var y = by * 4 + py;
                            if (y >= h) break;
                            for (var px = 0; px < 4; ++px)
                            {
                                var x = bx * 4 + px;
                                if (x >= w) break;
                                Buffer.BlockCopy(block, (py * 4 + px) * 4, pixels, (y * w + x) * 4, 4);
                            }
                        }
                    }
                });
                offset = levelOffset + bw * bh * blockBytes;
                result.Mips.Add(pixels);
            }

            if (result.Mips.Count == 0)
                return false;
            image = result;
            return true;
        }

        private static bool TryDecodeUncompressed(byte[] data, int width, int height, int mipCount, bool rgbaOrder, out DecodedImage image)
        {
            image = new DecodedImage { Width = width, Height = height };
            var offset = 148;
            for (var level = 0; level < mipCount; ++level)
            {
                var w = Math.Max(1, width >> level);
                var h = Math.Max(1, height >> level);
                var size = w * h * 4;
                if (offset + size > data.Length)
                    break;
                var pixels = new byte[size];
                Buffer.BlockCopy(data, offset, pixels, 0, size);
                if (rgbaOrder)
                    for (var i = 0; i < size; i += 4) { var t = pixels[i]; pixels[i] = pixels[i + 2]; pixels[i + 2] = t; }
                image.Mips.Add(pixels);
                offset += size;
            }
            return image.Mips.Count > 0;
        }

        // ---------------------------------------------------------------- BC4 / BC5

        private static void DecodeAlphaBlock(byte[] s, int o, int[] outValues)
        {
            int a0 = s[o], a1 = s[o + 1];
            var values = new int[8];
            values[0] = a0;
            values[1] = a1;
            if (a0 > a1)
                for (var i = 1; i < 7; ++i) values[i + 1] = ((7 - i) * a0 + i * a1) / 7;
            else
            {
                for (var i = 1; i < 5; ++i) values[i + 1] = ((5 - i) * a0 + i * a1) / 5;
                values[6] = 0;
                values[7] = 255;
            }
            ulong bits = 0;
            for (var i = 0; i < 6; ++i) bits |= (ulong)s[o + 2 + i] << (8 * i);
            for (var i = 0; i < 16; ++i)
                outValues[i] = values[(int)((bits >> (3 * i)) & 7)];
        }

        private static void DecodeBc4Block(byte[] s, int o, byte[] d)
        {
            var r = new int[16];
            DecodeAlphaBlock(s, o, r);
            for (var i = 0; i < 16; ++i)
            {
                d[i * 4 + 0] = d[i * 4 + 1] = d[i * 4 + 2] = (byte)r[i];
                d[i * 4 + 3] = 255;
            }
        }

        private static void DecodeBc5Block(byte[] s, int o, byte[] d)
        {
            var r = new int[16];
            var g = new int[16];
            DecodeAlphaBlock(s, o, r);
            DecodeAlphaBlock(s, o + 8, g);
            for (var i = 0; i < 16; ++i)
            {
                d[i * 4 + 0] = 0;
                d[i * 4 + 1] = (byte)g[i];
                d[i * 4 + 2] = (byte)r[i];
                d[i * 4 + 3] = 255;
            }
        }

        // ---------------------------------------------------------------- BC1 / BC3

        private static void DecodeBc1Block(byte[] s, int o, byte[] d, int dummy, bool allowTransparent)
        {
            int c0 = s[o] | (s[o + 1] << 8), c1 = s[o + 2] | (s[o + 3] << 8);
            var colors = new int[4, 4];
            Expand565(c0, colors, 0);
            Expand565(c1, colors, 1);
            for (var c = 0; c < 3; ++c)
            {
                if (c0 > c1 || !allowTransparent)
                {
                    colors[2, c] = (2 * colors[0, c] + colors[1, c]) / 3;
                    colors[3, c] = (colors[0, c] + 2 * colors[1, c]) / 3;
                }
                else
                {
                    colors[2, c] = (colors[0, c] + colors[1, c]) / 2;
                    colors[3, c] = 0;
                }
            }
            colors[0, 3] = colors[1, 3] = colors[2, 3] = 255;
            colors[3, 3] = (c0 > c1 || !allowTransparent) ? 255 : 0;

            var bits = (uint)(s[o + 4] | (s[o + 5] << 8) | (s[o + 6] << 16) | (s[o + 7] << 24));
            for (var i = 0; i < 16; ++i)
            {
                var idx = (int)((bits >> (2 * i)) & 3);
                d[i * 4 + 0] = (byte)colors[idx, 2];   // B
                d[i * 4 + 1] = (byte)colors[idx, 1];   // G
                d[i * 4 + 2] = (byte)colors[idx, 0];   // R
                d[i * 4 + 3] = (byte)colors[idx, 3];   // A
            }
        }

        private static void Expand565(int c, int[,] colors, int i)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            colors[i, 0] = (r << 3) | (r >> 2);
            colors[i, 1] = (g << 2) | (g >> 4);
            colors[i, 2] = (b << 3) | (b >> 2);
        }

        private static void DecodeBc3Block(byte[] s, int o, byte[] d)
        {
            DecodeBc1Block(s, o + 8, d, 0, false);
            int a0 = s[o], a1 = s[o + 1];
            var alphas = new int[8];
            alphas[0] = a0;
            alphas[1] = a1;
            if (a0 > a1)
                for (var i = 1; i < 7; ++i) alphas[i + 1] = ((7 - i) * a0 + i * a1) / 7;
            else
            {
                for (var i = 1; i < 5; ++i) alphas[i + 1] = ((5 - i) * a0 + i * a1) / 5;
                alphas[6] = 0;
                alphas[7] = 255;
            }
            ulong bits = 0;
            for (var i = 0; i < 6; ++i) bits |= (ulong)s[o + 2 + i] << (8 * i);
            for (var i = 0; i < 16; ++i)
                d[i * 4 + 3] = (byte)alphas[(int)((bits >> (3 * i)) & 7)];
        }

        // ---------------------------------------------------------------- BC7

        // per mode: subsets, partition bits, rotation bits, index-selection bits, color bits, alpha bits,
        // endpoint p-bits, shared p-bits, index bits, secondary index bits
        private static readonly int[,] Bc7Modes =
        {
            { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 },
            { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
            { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 },
            { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
            { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 },
            { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
            { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 },
            { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
        };

        private static readonly ushort[] Partition2 =
        {
            0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec,
            0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000, 0xf710, 0x008e, 0x7100, 0x08ce,
            0x008c, 0x7310, 0x3100, 0x8cce, 0x088c, 0x3110, 0x6666, 0x366c, 0x17e8, 0x0ff0,
            0x718e, 0x399c, 0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a,
            0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x0660, 0x0272, 0x04e4,
            0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718,
            0xccf0, 0x0fcc, 0x7744, 0xee22
        };

        private static readonly uint[] Partition3 =
        {
            0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0,
            0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500, 0x90909090, 0x94949494, 0xa4a4a4a4,
            0xa9a59450, 0x2a0a4250, 0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454,
            0x6a6a4040, 0xa4a45000, 0x1a1a0500, 0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400,
            0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200, 0xa9a58000, 0x5090a0a8, 0xa8a09050,
            0x24242424, 0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444,
            0x66660000, 0xa5a0a5a0, 0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600, 0xaa444444,
            0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414, 0x96960000,
            0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000, 0x40804080, 0xa9a8a9a8, 0xaaaaaa44,
            0x2a4a5254
        };

        private static readonly byte[] Anchor2 =
        {
            15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8,
            2, 2, 8, 8, 2, 2, 15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8,
            15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15
        };

        private static readonly byte[] Anchor3A =
        {
            3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8,
            8, 6, 8, 5, 15, 15, 8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5,
            5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3
        };

        private static readonly byte[] Anchor3B =
        {
            15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15,
            6, 10, 15, 15, 10, 8, 15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15,
            15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8
        };

        private static readonly byte[] Weights2 = { 0, 21, 43, 64 };
        private static readonly byte[] Weights3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
        private static readonly byte[] Weights4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        private struct BitReader
        {
            private ulong _lo, _hi;
            private int _pos;

            public BitReader(byte[] s, int o)
            {
                _lo = BitConverter.ToUInt64(s, o);
                _hi = BitConverter.ToUInt64(s, o + 8);
                _pos = 0;
            }

            public int Read(int count)
            {
                var value = 0;
                for (var i = 0; i < count; ++i, ++_pos)
                {
                    var bit = _pos < 64 ? (_lo >> _pos) & 1 : (_hi >> (_pos - 64)) & 1;
                    value |= (int)bit << i;
                }
                return value;
            }
        }

        private static byte[] WeightsFor(int bits)
        {
            return bits == 2 ? Weights2 : bits == 3 ? Weights3 : Weights4;
        }

        private static int SubsetOf(int subsets, int partition, int pixel)
        {
            if (subsets == 2)
                return (Partition2[partition] >> pixel) & 1;
            if (subsets == 3)
                return (int)((Partition3[partition] >> (2 * pixel)) & 3);
            return 0;
        }

        private static bool IsAnchor(int subsets, int partition, int pixel)
        {
            if (pixel == 0)
                return true;
            if (subsets == 2)
                return pixel == Anchor2[partition];
            if (subsets == 3)
                return pixel == Anchor3A[partition] || pixel == Anchor3B[partition];
            return false;
        }

        private static int Unquantize(int value, int bits)
        {
            if (bits >= 8)
                return value & 0xff;
            value <<= 8 - bits;
            return value | (value >> bits);
        }

        private static void DecodeBc7Block(byte[] s, int o, byte[] d)
        {
            var reader = new BitReader(s, o);

            var mode = 0;
            while (mode < 8 && reader.Read(1) == 0)
                ++mode;
            if (mode == 8)
            {
                Array.Clear(d, 0, 64);   // reserved mode: transparent black
                return;
            }

            int subsets = Bc7Modes[mode, 0], pb = Bc7Modes[mode, 1], rb = Bc7Modes[mode, 2], isb = Bc7Modes[mode, 3];
            int cb = Bc7Modes[mode, 4], ab = Bc7Modes[mode, 5], epb = Bc7Modes[mode, 6], spb = Bc7Modes[mode, 7];
            int ib = Bc7Modes[mode, 8], ib2 = Bc7Modes[mode, 9];

            var partition = reader.Read(pb);
            var rotation = reader.Read(rb);
            var indexSelection = reader.Read(isb);

            var endpointCount = subsets * 2;
            var endpoints = new int[endpointCount, 4];
            for (var c = 0; c < 3; ++c)
                for (var e = 0; e < endpointCount; ++e)
                    endpoints[e, c] = reader.Read(cb);
            if (ab > 0)
                for (var e = 0; e < endpointCount; ++e)
                    endpoints[e, 3] = reader.Read(ab);

            var colorBits = cb;
            var alphaBits = ab;
            if (epb > 0)
            {
                for (var e = 0; e < endpointCount; ++e)
                {
                    var p = reader.Read(1);
                    for (var c = 0; c < (ab > 0 ? 4 : 3); ++c)
                        endpoints[e, c] = (endpoints[e, c] << 1) | p;
                }
                ++colorBits;
                if (ab > 0) ++alphaBits;
            }
            if (spb > 0)
            {
                for (var sub = 0; sub < subsets; ++sub)
                {
                    var p = reader.Read(1);
                    for (var e = sub * 2; e < sub * 2 + 2; ++e)
                        for (var c = 0; c < (ab > 0 ? 4 : 3); ++c)
                            endpoints[e, c] = (endpoints[e, c] << 1) | p;
                }
                ++colorBits;
                if (ab > 0) ++alphaBits;
            }

            for (var e = 0; e < endpointCount; ++e)
            {
                for (var c = 0; c < 3; ++c)
                    endpoints[e, c] = Unquantize(endpoints[e, c], colorBits);
                endpoints[e, 3] = ab > 0 ? Unquantize(endpoints[e, 3], alphaBits) : 255;
            }

            var primary = new int[16];
            for (var i = 0; i < 16; ++i)
                primary[i] = reader.Read(IsAnchor(subsets, partition, i) ? ib - 1 : ib);

            var secondary = new int[16];
            if (ib2 > 0)
                for (var i = 0; i < 16; ++i)
                    secondary[i] = reader.Read(i == 0 ? ib2 - 1 : ib2);

            for (var i = 0; i < 16; ++i)
            {
                var sub = SubsetOf(subsets, partition, i);
                int e0 = sub * 2, e1 = sub * 2 + 1;

                int colorIndex, alphaIndex;
                byte[] colorWeights, alphaWeights;
                if (ib2 == 0)
                {
                    colorIndex = alphaIndex = primary[i];
                    colorWeights = alphaWeights = WeightsFor(ib);
                }
                else if (indexSelection == 0)
                {
                    colorIndex = primary[i]; colorWeights = WeightsFor(ib);
                    alphaIndex = secondary[i]; alphaWeights = WeightsFor(ib2);
                }
                else
                {
                    colorIndex = secondary[i]; colorWeights = WeightsFor(ib2);
                    alphaIndex = primary[i]; alphaWeights = WeightsFor(ib);
                }

                var rgba = new int[4];
                var cw = colorWeights[colorIndex];
                for (var c = 0; c < 3; ++c)
                    rgba[c] = ((64 - cw) * endpoints[e0, c] + cw * endpoints[e1, c] + 32) >> 6;
                var aw = alphaWeights[alphaIndex];
                rgba[3] = ((64 - aw) * endpoints[e0, 3] + aw * endpoints[e1, 3] + 32) >> 6;

                if (rotation > 0)
                {
                    var t = rgba[3];
                    rgba[3] = rgba[rotation - 1];
                    rgba[rotation - 1] = t;
                }

                d[i * 4 + 0] = (byte)rgba[2];   // B
                d[i * 4 + 1] = (byte)rgba[1];   // G
                d[i * 4 + 2] = (byte)rgba[0];   // R
                d[i * 4 + 3] = (byte)rgba[3];   // A
            }
        }
    }
}
