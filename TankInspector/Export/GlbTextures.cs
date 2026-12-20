using System;
using Smellyriver.TankInspector.Graphics;

namespace Smellyriver.TankInspector.Export
{
    /// <summary>Converts WoT DDS textures to the PNG layouts glTF expects.</summary>
    internal static class GlbTextures
    {
        public enum Kind
        {
            BaseColor,
            BaseColorWithAlpha,
            Normal,
            MetallicGloss,
        }

        /// <summary>Decodes the top mip level of a DDS file to BGRA8. Returns false for formats the decoder doesn't know.</summary>
        public static bool TryDecode(byte[] dds, out int width, out int height, out byte[] bgra, out bool isBc1)
        {
            width = height = 0;
            bgra = null;
            isBc1 = false;
            try
            {
                if (DdsDecoder.HasDx10Header(dds))
                {
                    var format = DdsDecoder.GetDxgiFormat(dds);
                    isBc1 = format == 71 || format == 72;
                    if (!DdsDecoder.TryDecode(dds, out DdsDecoder.DecodedImage image) || image.Mips.Count == 0)
                        return false;
                    width = image.Width;
                    height = image.Height;
                    bgra = image.Mips[0];
                    return true;
                }
                if (DdsDecoder.TryParseCompressed(dds, out DdsDecoder.CompressedImage compressed))
                {
                    isBc1 = compressed.FourCC == "DXT1";
                    if (!DdsDecoder.TryDecodeTopLevel(compressed, out DdsDecoder.DecodedImage image))
                        return false;
                    width = image.Width;
                    height = image.Height;
                    bgra = image.Mips[0];
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        public static byte[] ToPng(byte[] dds, Kind kind)
        {
            if (!TryDecode(dds, out var w, out var h, out var px, out var isBc1))
                return null;
            var p = (byte[])px.Clone();
            switch (kind)
            {
                case Kind.Normal:
                    for (var i = 0; i < p.Length; i += 4)
                    {
                        double nx, ny;
                        if (isBc1)
                        {
                            nx = p[i + 2] / 127.5 - 1.0;
                            ny = p[i + 1] / 127.5 - 1.0;
                        }
                        else
                        {
                            // WoT packs tangent-space normals as x = alpha, y = green
                            nx = p[i + 3] / 127.5 - 1.0;
                            ny = p[i + 1] / 127.5 - 1.0;
                        }
                        ny = -ny;   // DirectX (Y down) -> glTF/OpenGL (Y up)
                        var nz = Math.Sqrt(Math.Max(0.0, 1.0 - nx * nx - ny * ny));
                        p[i + 2] = ToByte(nx);
                        p[i + 1] = ToByte(ny);
                        p[i] = ToByte(nz);
                        p[i + 3] = 255;
                    }
                    return PngEncoder.EncodeBgra(p, w, h, false);
                case Kind.MetallicGloss:
                    // WoT: R = gloss, G = metallic. glTF: G = roughness, B = metallic
                    for (var i = 0; i < p.Length; i += 4)
                    {
                        var gloss = p[i + 2];
                        var metal = SrgbToLinear[p[i + 1]];   // stored with the sRGB curve: 60 on painted armour is ~0.05
                        p[i] = metal;
                        p[i + 1] = (byte)(255 - gloss);
                        p[i + 2] = 255;
                        p[i + 3] = 255;
                    }
                    return PngEncoder.EncodeBgra(p, w, h, false);
                case Kind.BaseColorWithAlpha:
                    return PngEncoder.EncodeBgra(p, w, h, true);
                default:
                    return PngEncoder.EncodeBgra(p, w, h, false);
            }
        }

        private static readonly byte[] SrgbToLinear = BuildSrgbToLinear();

        private static byte[] BuildSrgbToLinear()
        {
            var table = new byte[256];
            for (var i = 0; i < 256; ++i)
            {
                var c = i / 255.0;
                var l = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
                table[i] = (byte)Math.Round(l * 255.0);
            }
            return table;
        }

        private static byte ToByte(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round((v + 1.0) * 127.5)));
    }
}
