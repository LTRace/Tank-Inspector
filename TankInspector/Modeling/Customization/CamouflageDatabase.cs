using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Smellyriver.TankInspector.IO;
using Smellyriver.TankInspector.IO.XmlDecoding;

namespace Smellyriver.TankInspector.Modeling
{
    /// <summary>How a camouflage pattern is sized on a tank (customization &lt;tilingSettings&gt;).</summary>
    internal enum CamouflageTilingType
    {
        /// <summary>No settings: per-vehicle &lt;tiling&gt; table only.</summary>
        Legacy,
        /// <summary>Pattern size in metres, converted with each part's texel density.</summary>
        Relative,
        /// <summary>Same as relative (the factor already holds the size).</summary>
        RelativeWithFactor,
        /// <summary>The factor is the UV tiling itself.</summary>
        Absolute,
    }

    /// <summary>One 2D camouflage from scripts/item_defs/customization/camouflages.</summary>
    internal class CamouflageItem
    {
        public int Id { get; set; }
        public string Texture { get; set; }
        public string UserString { get; set; }
        public string Season { get; set; }
        public bool Historical { get; set; }

        /// <summary>Each palette is 4 colours (r, g, b, a in 0..255) for the pattern's 4 channels.</summary>
        public List<byte[][]> Palettes { get; } = new List<byte[][]>();

        public double[] Scales { get; set; }
        public Dictionary<string, double[]> Tiling { get; } = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);

        public CamouflageTilingType TilingType { get; set; } = CamouflageTilingType.Legacy;
        public double[] TilingFactor { get; set; }
        public double[] TilingOffset { get; set; }

        /// <summary>Pattern rotation per part in radians (HULL, TURRET, GUN).</summary>
        public Dictionary<string, double> Rotation { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public string GlossMetallicMap { get; set; }
        public string NormalMap { get; set; }

        internal CustomizationFilter Filter { get; set; }

        /// <summary>
        /// UV tiling (u scale, v scale, u offset, v offset) for one part, or null if the camouflage has no size for it.
        /// </summary>
        public double[] GetTiling(Tank tank, PartCamouflage part)
        {
            switch (this.TilingType)
            {
                case CamouflageTilingType.Relative:
                case CamouflageTilingType.RelativeWithFactor:
                    if (part != null && part.HasDensity && this.TilingFactor != null && this.TilingFactor.Length >= 2
                        && this.TilingFactor[0] > 0 && this.TilingFactor[1] > 0)
                    {
                        // the part's UV square is aoTextureSize/density metres wide; the factor is the pattern size in metres
                        var u = part.AoTextureWidth / part.DensityU / this.TilingFactor[0];
                        var v = part.AoTextureHeight / part.DensityV / this.TilingFactor[1];
                        return new[] { u, v, this.OffsetU, this.OffsetV };
                    }
                    break;

                case CamouflageTilingType.Absolute:
                    if (this.TilingFactor != null && this.TilingFactor.Length >= 2)
                        return new[] { this.TilingFactor[0], this.TilingFactor[1], this.OffsetU, this.OffsetV };
                    break;
            }

            // old style: one tiling per vehicle, the gun may have its own
            if (part?.Tiling != null && this.TilingType == CamouflageTilingType.Legacy)
                return part.Tiling;
            if (tank != null && this.Tiling.TryGetValue(tank.Key, out var tiling) && tiling.Length >= 4)
                return tiling;
            return null;
        }

        private double OffsetU => this.TilingOffset != null && this.TilingOffset.Length >= 1 ? this.TilingOffset[0] : 0;
        private double OffsetV => this.TilingOffset != null && this.TilingOffset.Length >= 2 ? this.TilingOffset[1] : 0;
    }

    /// <summary>The &lt;vehicleFilter&gt; of a customization item group.</summary>
    internal class CustomizationFilter
    {
        internal class Node
        {
            public HashSet<string> Nations { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Vehicles { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Tags { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<int> Levels { get; } = new HashSet<int>();

            public bool IsEmpty => Nations.Count == 0 && Vehicles.Count == 0 && Tags.Count == 0 && Levels.Count == 0;

            public bool Matches(Tank tank)
            {
                if (Nations.Count > 0 && !Nations.Contains(tank.Nation.Key))
                    return false;
                if (Vehicles.Count > 0 && !Vehicles.Contains(tank.Key))
                    return false;
                if (Tags.Count > 0 && (tank.Tags == null || !tank.Tags.Any(t => Tags.Contains(t))))
                    return false;
                if (Levels.Count > 0 && !Levels.Contains(tank.Tier))
                    return false;
                return true;
            }
        }

        public List<Node> Include { get; } = new List<Node>();
        public List<Node> Exclude { get; } = new List<Node>();

        public bool Allows(Tank tank)
        {
            var includes = Include.Where(n => !n.IsEmpty).ToList();
            if (includes.Count > 0 && !includes.Any(n => n.Matches(tank)))
                return false;
            return !Exclude.Where(n => !n.IsEmpty).Any(n => n.Matches(tank));
        }
    }

    /// <summary>All 2D camouflages of the client, loaded once on first use.</summary>
    internal class CamouflageDatabase
    {
        private const string ScriptsPackageFile = @"res\packages\scripts.pkg";
        private const string CamouflageFolder = "scripts/item_defs/customization/camouflages/";

        private static readonly log4net.ILog Log = SafeLog.GetLogger("CamouflageDatabase");

        public List<CamouflageItem> Items { get; } = new List<CamouflageItem>();

        public static CamouflageDatabase Load(string rootPath)
        {
            var result = new CamouflageDatabase();
            try
            {
                var package = Path.Combine(rootPath, ScriptsPackageFile);
                var files = PackageStream.GetFileEntries(package)
                    .Where(e => e.StartsWith(CamouflageFolder, StringComparison.OrdinalIgnoreCase)
                                && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    .Where(e =>
                    {
                        var name = Path.GetFileNameWithoutExtension(e);
                        // list.xml repeats everything; *_CN files are for the Chinese client only
                        return !name.Equals("list", StringComparison.OrdinalIgnoreCase)
                               && !name.EndsWith("_CN", StringComparison.Ordinal);
                    })
                    .ToList();

                var seen = new HashSet<int>();
                foreach (var file in files)
                {
                    try
                    {
                        string xml;
                        using (var stream = new PackageStream(package, file))
                            xml = XmlDecoder.Decode(stream);
                        var root = XDocument.Parse(xml).Root;
                        if (root == null)
                            continue;
                        foreach (var group in root.Elements("itemGroup"))
                            result.ReadGroup(group, seen);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn($"could not read camouflage file {file}", ex);
                    }
                }
                Log.InfoFormat("loaded {0} camouflages", result.Items.Count);
            }
            catch (Exception ex)
            {
                Log.Error("could not load camouflages", ex);
            }
            return result;
        }

        private void ReadGroup(XElement group, HashSet<int> seen)
        {
            var filter = ReadFilter(group.Element("vehicleFilter"));
            var season = Text(group.Element("season"));
            var historical = Text(group.Element("historical")) == "1";

            foreach (var camo in group.Elements("camouflage"))
            {
                var item = new CamouflageItem
                {
                    Season = Text(camo.Element("season")) ?? season,
                    Historical = historical,
                    Filter = filter,
                };

                if (!int.TryParse(Text(camo.Element("id")), out var id) || !seen.Add(id))
                    continue;
                item.Id = id;
                item.Texture = Text(camo.Element("texture"));
                if (string.IsNullOrEmpty(item.Texture))
                    continue;
                item.UserString = Text(camo.Element("userString"));
                item.Scales = PartCamouflage.ParseNumbers(Text(camo.Element("scales")));

                var palettes = camo.Element("palettes");
                if (palettes != null)
                {
                    foreach (var palette in palettes.Elements("palette"))
                    {
                        var colours = new byte[4][];
                        for (var i = 0; i < 4; ++i)
                        {
                            var v = PartCamouflage.ParseNumbers(Text(palette.Element("c" + i)));
                            colours[i] = new byte[4];
                            for (var k = 0; k < 4 && k < v.Length; ++k)
                                colours[i][k] = (byte)Math.Max(0, Math.Min(255, v[k]));
                        }
                        item.Palettes.Add(colours);
                    }
                }
                if (item.Palettes.Count == 0)
                    continue;

                var tiling = camo.Element("tiling");
                if (tiling != null)
                    foreach (var vehicle in tiling.Elements())
                        item.Tiling[vehicle.Name.LocalName] = PartCamouflage.ParseNumbers(vehicle.Value);

                var settings = camo.Element("tilingSettings");
                if (settings != null)
                {
                    switch ((Text(settings.Element("type")) ?? string.Empty).ToLowerInvariant())
                    {
                        case "relative":
                            item.TilingType = CamouflageTilingType.Relative;
                            break;
                        case "relativewithfactor":
                            item.TilingType = CamouflageTilingType.RelativeWithFactor;
                            break;
                        case "absolute":
                            item.TilingType = CamouflageTilingType.Absolute;
                            break;
                    }
                    item.TilingFactor = PartCamouflage.ParseNumbers(Text(settings.Element("factor")));
                    item.TilingOffset = PartCamouflage.ParseNumbers(Text(settings.Element("offset")));
                }

                var rotation = camo.Element("rotation");
                if (rotation != null)
                    foreach (var part in rotation.Elements())
                        if (double.TryParse(Text(part), System.Globalization.NumberStyles.Float,
                                            System.Globalization.CultureInfo.InvariantCulture, out var angle))
                            item.Rotation[part.Name.LocalName] = angle;

                item.GlossMetallicMap = Text(camo.Element("glossMetallicMap"));
                item.NormalMap = Text(camo.Element("normal")?.Element("normalMap"));

                this.Items.Add(item);
            }
        }

        private static CustomizationFilter ReadFilter(XElement element)
        {
            var filter = new CustomizationFilter();
            if (element == null)
                return filter;

            foreach (var node in element.Elements())
            {
                var parsed = new CustomizationFilter.Node();
                foreach (var word in Words(node.Element("nations")))
                    parsed.Nations.Add(word);
                foreach (var word in Words(node.Element("vehicles")))
                    parsed.Vehicles.Add(word.Contains(":") ? word.Substring(word.IndexOf(':') + 1) : word);
                foreach (var word in Words(node.Element("tags")))
                    parsed.Tags.Add(word);
                foreach (var word in Words(node.Element("levels")))
                    if (int.TryParse(word, out var level))
                        parsed.Levels.Add(level);

                if (node.Name.LocalName == "include")
                    filter.Include.Add(parsed);
                else if (node.Name.LocalName == "exclude")
                    filter.Exclude.Add(parsed);
            }
            return filter;
        }

        private static IEnumerable<string> Words(XElement element)
        {
            var text = Text(element);
            return string.IsNullOrEmpty(text)
                ? Enumerable.Empty<string>()
                : text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static string Text(XElement element)
        {
            var value = element?.Value?.Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }

        /// <summary>Camouflages the game lets this tank use (nation, tags and tier filters), with a size for its hull.</summary>
        public List<CamouflageItem> GetAvailable(Tank tank)
        {
            if (tank == null)
                return new List<CamouflageItem>();
            var hull = tank.Hull?.Camouflage;
            return this.Items.Where(i => i.Filter.Allows(tank) && i.GetTiling(tank, hull) != null).ToList();
        }
    }
}
