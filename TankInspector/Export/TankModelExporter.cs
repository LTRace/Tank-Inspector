using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using log4net;
using Smellyriver.TankInspector.Graphics;
using Smellyriver.TankInspector.IO;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.Export
{
    /// <summary>
    /// Exports the tank currently shown in the hangar (chassis, hull, turret, gun as separate objects, at their
    /// in-game positions) to a .glb file that Blender imports with File → Import → glTF 2.0.
    /// </summary>
    internal sealed class TankModelExporter
    {
        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

        public sealed class Part
        {
            public string Name;
            public Model Model;
            public double X, Y, Z;     // position relative to the chassis, in game (left-handed) coordinates
        }

        private readonly GlbWriter _writer = new GlbWriter();
        private readonly Dictionary<string, int> _textures = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _materials = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _armorMaterials = new Dictionary<string, int>();
        private IPackageIndexer _packages;

        public int TextureCount => _textures.Count(kv => kv.Value >= 0);

        /// <summary>Builds the .glb. Runs on a worker thread (texture decoding takes a few seconds).</summary>
        public byte[] Export(string tankName, IList<Part> parts, bool includeArmor, IPackageIndexer packages)
        {
            _packages = packages;
            var root = _writer.AddNode(tankName, -1, null, -1);
            foreach (var part in parts)
            {
                if (part?.Model?.Visual == null || part.Model.Primitive == null)
                    continue;
                var mesh = this.AddModel(part.Name, part.Model.Visual, part.Model.Primitive, false);
                if (mesh >= 0)
                    _writer.AddNode(part.Name, mesh, Offset(part), root);
            }

            if (includeArmor)
            {
                var armorRoot = _writer.AddNode(tankName + " armor (collision model)", -1, null, -1);
                foreach (var part in parts)
                {
                    if (part?.Model?.CollisionVisual == null || part.Model.CollisionPrimitive == null)
                        continue;
                    var mesh = this.AddModel(part.Name + " armor", part.Model.CollisionVisual, part.Model.CollisionPrimitive, true);
                    if (mesh >= 0)
                        _writer.AddNode(part.Name + " armor", mesh, Offset(part), armorRoot);
                }
            }

            return _writer.ToGlb();
        }

        // game space is left-handed (x right, y up, z forward); glTF is right-handed: mirror x
        private static float[] Offset(Part p) => new[] { (float)-p.X, (float)p.Y, (float)p.Z };

        private int AddModel(string name, ModelVisual visual, ModelPrimitive primitive, bool armor)
        {
            var primitives = new List<GlbPrimitive>();
            var vertexCache = new Dictionary<string, GlbVertexData>();

            foreach (var renderSet in visual.RenderSets)
            {
                var geometry = renderSet.Geometry;
                if (geometry == null
                    || !primitive.Vertices.TryGetValue(geometry.VerticesName, out var vlist)
                    || !primitive.Indices.TryGetValue(geometry.IndicesName, out var indices)
                    || vlist?.Vertices == null || indices == null)
                    continue;

                if (!vertexCache.TryGetValue(geometry.VerticesName, out var vdata))
                {
                    vdata = ConvertVertices(vlist.Vertices);
                    vertexCache[geometry.VerticesName] = vdata;
                }
                var vertexCount = vdata.VertexCount;

                foreach (var group in geometry.ModelPrimitiveGroups.Values)
                {
                    long start = 0, count = indices.Count / 3;
                    if (group.Sectioned)
                    {
                        start = group.StartIndex;
                        count = group.PrimitiveCount;
                    }
                    if (count <= 0 || start < 0 || start + count * 3 > indices.Count)
                        continue;

                    var tri = new List<uint>((int)count * 3);
                    for (var i = start; i < start + count * 3; i += 3)
                    {
                        int a = indices[(int)i], b = indices[(int)i + 1], c = indices[(int)i + 2];
                        if (a < 0 || b < 0 || c < 0 || a >= vertexCount || b >= vertexCount || c >= vertexCount)
                            continue;
                        tri.Add((uint)a);
                        tri.Add((uint)b);
                        tri.Add((uint)c);
                    }
                    if (tri.Count == 0)
                        continue;

                    // mirroring x (game space is left-handed) reverses the triangles' winding; glTF wants
                    // counter-clockwise fronts that agree with the normals, or renderers like Cycles shade them black
                    if (WindingDisagreesWithNormals(vdata, tri))
                        for (var i = 0; i < tri.Count; i += 3)
                        {
                            var swap = tri[i + 1];
                            tri[i + 1] = tri[i + 2];
                            tri[i + 2] = swap;
                        }

                    primitives.Add(new GlbPrimitive
                    {
                        Vertices = vdata,
                        Indices = tri.ToArray(),
                        Material = armor ? this.GetArmorMaterial(group.Material) : this.GetMaterial(group.Material),
                    });
                }
            }

            return _writer.AddMesh(name, primitives);
        }

        private static bool WindingDisagreesWithNormals(GlbVertexData v, List<uint> tri)
        {
            var p = v.Positions;
            var n = v.Normals;
            if (n == null)
                return false;
            double total = 0;
            for (var i = 0; i < tri.Count; i += 3)
            {
                int a = (int)tri[i] * 3, b = (int)tri[i + 1] * 3, c = (int)tri[i + 2] * 3;
                double ux = p[b] - p[a], uy = p[b + 1] - p[a + 1], uz = p[b + 2] - p[a + 2];
                double vx = p[c] - p[a], vy = p[c + 1] - p[a + 1], vz = p[c + 2] - p[a + 2];
                double fx = uy * vz - uz * vy, fy = uz * vx - ux * vz, fz = ux * vy - uy * vx;
                double nx = n[a] + n[b] + n[c], ny = n[a + 1] + n[b + 1] + n[c + 1], nz = n[a + 2] + n[b + 2] + n[c + 2];
                var len = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                if (len > 1e-12)
                    total += (fx * nx + fy * ny + fz * nz) / len;
            }
            return total < 0;
        }

        private static GlbVertexData ConvertVertices(IList<Vertex> vertices)
        {
            var n = vertices.Count;
            var pos = new float[n * 3];
            var nor = new float[n * 3];
            var uv = new float[n * 2];
            for (var i = 0; i < n; ++i)
            {
                var v = vertices[i];
                pos[i * 3] = (float)-v.Position.X;
                pos[i * 3 + 1] = (float)v.Position.Y;
                pos[i * 3 + 2] = (float)v.Position.Z;

                double nx = -v.Normal.X, ny = v.Normal.Y, nz = v.Normal.Z;
                var len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len > 1e-6 && !double.IsNaN(len))
                {
                    nor[i * 3] = (float)(nx / len);
                    nor[i * 3 + 1] = (float)(ny / len);
                    nor[i * 3 + 2] = (float)(nz / len);
                }
                else
                    nor[i * 3 + 1] = 1f;

                uv[i * 2] = (float)v.TextureCoordinates.X;
                uv[i * 2 + 1] = (float)v.TextureCoordinates.Y;
            }
            return new GlbVertexData { Positions = pos, Normals = nor, TexCoords = uv };
        }

        private int GetMaterial(ModelMaterial material)
        {
            if (material == null)
                return -1;

            string diffuse = null, normal = null, metalGloss = null;
            bool alphaTest = false, doubleSided = false;
            var alphaReference = 128;
            var isPbs = material.Fx == "shaders/std_effects/PBS_tank.fx";
            foreach (var p in material.Propertys)
            {
                if (!string.IsNullOrWhiteSpace(p.Texture))
                {
                    switch (p.Name)
                    {
                        case "diffuseMap": diffuse = p.Texture; break;
                        case "normalMap": normal = p.Texture; break;
                        case "metallicGlossMap": metalGloss = p.Texture; break;
                    }
                }
                else
                {
                    switch (p.Name)
                    {
                        case "alphaTestEnable": if (!isPbs) alphaTest = p.BoolValue; break;
                        case "alphaReference": alphaReference = p.IntValue; break;
                        case "doubleSided": doubleSided = p.BoolValue; break;
                    }
                }
            }

            var key = string.Join("|", material.Identifier, diffuse, normal, metalGloss, alphaTest, alphaReference, doubleSided);
            if (_materials.TryGetValue(key, out var index))
                return index;

            var m = new GlbMaterial
            {
                Name = string.IsNullOrWhiteSpace(material.Identifier) ? "material" : material.Identifier,
                AlphaMask = alphaTest,
                AlphaCutoff = Math.Max(0, Math.Min(255, alphaReference)) / 255f,
                DoubleSided = doubleSided,
                BaseColorTexture = this.GetTexture(diffuse, alphaTest ? GlbTextures.Kind.BaseColorWithAlpha : GlbTextures.Kind.BaseColor),
                NormalTexture = this.GetTexture(normal, GlbTextures.Kind.Normal),
                MetallicRoughnessTexture = this.GetTexture(metalGloss, GlbTextures.Kind.MetallicGloss),
            };
            if (m.BaseColorTexture < 0)
                m.BaseColor = new[] { 0.35f, 0.38f, 0.3f, 1f };
            index = _writer.AddMaterial(m);
            _materials[key] = index;
            return index;
        }

        private int GetArmorMaterial(ModelMaterial material)
        {
            var armor = material?.Armor;
            var value = armor?.Value ?? 0;
            var spaced = armor?.IsSpacingArmor ?? false;
            var key = (spaced ? "spaced " : "") + Math.Round(value) + " mm";
            if (_armorMaterials.TryGetValue(key, out var index))
                return index;

            float[] color;
            if (spaced)
                color = new[] { 0.55f, 0.35f, 0.85f, 1f };
            else
            {
                // green (thin) -> yellow -> red (thick), like the in-app armour view
                var t = (float)Math.Max(0, Math.Min(1, value / 250.0));
                color = t < 0.5f ? new[] { t * 2f, 0.85f, 0.1f, 1f } : new[] { 1f, 0.85f * (1f - (t - 0.5f) * 2f), 0.1f, 1f };
            }
            index = _writer.AddMaterial(new GlbMaterial { Name = "armor " + key, BaseColor = color, Roughness = 0.8f, DoubleSided = true });
            _armorMaterials[key] = index;
            return index;
        }

        private int GetTexture(string path, GlbTextures.Kind kind)
        {
            if (string.IsNullOrWhiteSpace(path))
                return -1;
            var key = kind + ":" + path;
            if (_textures.TryGetValue(key, out var index))
                return index;
            index = -1;
            try
            {
                var resolved = ModelTextureManager.ResolveHdTexture(_packages, path);
                byte[] data;
                using (var stream = ModelTextureManager.OpenTexture(_packages, resolved))
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    data = buffer.ToArray();
                }
                var png = GlbTextures.ToPng(data, kind);
                if (png != null)
                    index = _writer.AddPngTexture(png, Path.GetFileNameWithoutExtension(resolved)
                                                           + (kind == GlbTextures.Kind.MetallicGloss ? " linear" : ""));
                else
                    Log.InfoFormat("export: unsupported texture format {0}", resolved);
            }
            catch (Exception e)
            {
                Log.Info("export: can't read texture " + path, e);
            }
            _textures[key] = index;
            return index;
        }
    }
}
