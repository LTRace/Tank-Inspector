using System;
using System.Globalization;
using System.Linq;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
    /// <summary>
    /// The &lt;camouflage&gt; section of a hull, turret or gun: how big the part's unique (AO) texture is and how many
    /// texels it has per metre. Camouflages with "relative" tiling use this to keep the pattern the same real-world
    /// size on every tank.
    /// </summary>
    [Serializable]
    internal class PartCamouflage : ISectionDeserializable
    {
        /// <summary>Texels per metre (u, v).</summary>
        public double DensityU { get; private set; }
        public double DensityV { get; private set; }

        /// <summary>Size of the part's AO / exclusion texture in texels.</summary>
        public double AoTextureWidth { get; private set; }
        public double AoTextureHeight { get; private set; }

        /// <summary>Old per-part tiling override (u scale, v scale, u offset, v offset), if any.</summary>
        public double[] Tiling { get; private set; }

        public bool HasDensity => DensityU > 0 && DensityV > 0 && AoTextureWidth > 0 && AoTextureHeight > 0;

        public void Deserialize(XmlReader reader)
        {
            SectionDeserializableImpl.Deserialize(this, reader);
        }

        bool ISectionDeserializable.DeserializeSection(string name, XmlReader reader)
        {
            switch (name)
            {
                case "density":
                {
                    var v = ReadNumbers(reader);
                    if (v.Length >= 2) { DensityU = v[0]; DensityV = v[1]; }
                    else if (v.Length == 1) { DensityU = DensityV = v[0]; }
                    return true;
                }
                case "aoTextureSize":
                {
                    var v = ReadNumbers(reader);
                    if (v.Length >= 2) { AoTextureWidth = v[0]; AoTextureHeight = v[1]; }
                    return true;
                }
                case "tiling":
                {
                    var v = ReadNumbers(reader);
                    if (v.Length >= 4)
                        Tiling = v.Take(4).ToArray();
                    return true;
                }
                default:
                    return false;
            }
        }

        bool ISectionDeserializable.IsWrapped => false;

        internal static double[] ReadNumbers(XmlReader reader)
        {
            reader.Read(out string text);
            return ParseNumbers(text);
        }

        internal static double[] ParseNumbers(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new double[0];
            return text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                       .Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0)
                       .ToArray();
        }
    }
}
