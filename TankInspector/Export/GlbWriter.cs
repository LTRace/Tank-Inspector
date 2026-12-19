using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Smellyriver.TankInspector.Export
{
    internal sealed class GlbMaterial
    {
        public string Name;
        public float[] BaseColor = { 1f, 1f, 1f, 1f };
        public int BaseColorTexture = -1;
        public int NormalTexture = -1;
        public int MetallicRoughnessTexture = -1;
        public float Metallic = 0f;
        public float Roughness = 0.7f;
        public bool AlphaMask;
        public float AlphaCutoff = 0.5f;
        public bool DoubleSided;
    }

    internal sealed class GlbVertexData
    {
        public float[] Positions;   // xyz
        public float[] Normals;     // xyz, optional
        public float[] TexCoords;   // uv, optional
        public int VertexCount => Positions.Length / 3;
    }

    internal sealed class GlbPrimitive
    {
        public GlbVertexData Vertices;
        public uint[] Indices;
        public int Material = -1;
    }

    /// <summary>Writes a binary glTF 2.0 (.glb) file: meshes, PBR materials with embedded PNG textures, and a node tree.</summary>
    internal sealed class GlbWriter
    {
        private readonly MemoryStream _bin = new MemoryStream();
        private readonly List<string> _bufferViews = new List<string>();
        private readonly List<string> _accessors = new List<string>();
        private readonly List<string> _images = new List<string>();
        private readonly List<string> _textures = new List<string>();
        private readonly List<string> _materials = new List<string>();
        private readonly List<string> _meshes = new List<string>();
        private readonly List<NodeInfo> _nodes = new List<NodeInfo>();
        private readonly Dictionary<GlbVertexData, string> _vertexAttributes = new Dictionary<GlbVertexData, string>();

        private sealed class NodeInfo
        {
            public string Name;
            public int Mesh = -1;
            public float[] Translation;
            public int Parent = -1;
            public readonly List<int> Children = new List<int>();
        }

        private static string F(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "0" : v.ToString("R", CultureInfo.InvariantCulture);

        private static string Str(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s ?? string.Empty)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.AppendFormat("\\u{0:x4}", (int)c);
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        private int AddBufferView(byte[] data, int? target)
        {
            while (_bin.Length % 4 != 0)
                _bin.WriteByte(0);
            var offset = _bin.Length;
            _bin.Write(data, 0, data.Length);
            var json = "{\"buffer\":0,\"byteOffset\":" + offset + ",\"byteLength\":" + data.Length
                       + (target.HasValue ? ",\"target\":" + target.Value : "") + "}";
            _bufferViews.Add(json);
            return _bufferViews.Count - 1;
        }

        private int AddFloatAccessor(float[] values, int components, string type, bool withBounds)
        {
            var bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            var view = AddBufferView(bytes, 34962);
            var count = values.Length / components;
            var json = new StringBuilder("{\"bufferView\":" + view + ",\"componentType\":5126,\"count\":" + count + ",\"type\":\"" + type + "\"");
            if (withBounds && count > 0)
            {
                var min = new float[components];
                var max = new float[components];
                for (var c = 0; c < components; ++c) { min[c] = float.MaxValue; max[c] = float.MinValue; }
                for (var i = 0; i < values.Length; ++i)
                {
                    var c = i % components;
                    if (values[i] < min[c]) min[c] = values[i];
                    if (values[i] > max[c]) max[c] = values[i];
                }
                json.Append(",\"min\":[").Append(string.Join(",", Array.ConvertAll(min, F))).Append("]");
                json.Append(",\"max\":[").Append(string.Join(",", Array.ConvertAll(max, F))).Append("]");
            }
            json.Append("}");
            _accessors.Add(json.ToString());
            return _accessors.Count - 1;
        }

        private int AddIndexAccessor(uint[] indices)
        {
            var bytes = new byte[indices.Length * 4];
            Buffer.BlockCopy(indices, 0, bytes, 0, bytes.Length);
            var view = AddBufferView(bytes, 34963);
            _accessors.Add("{\"bufferView\":" + view + ",\"componentType\":5125,\"count\":" + indices.Length + ",\"type\":\"SCALAR\"}");
            return _accessors.Count - 1;
        }

        /// <summary>Adds an embedded PNG image and a texture using it; returns the texture index.</summary>
        public int AddPngTexture(byte[] png, string name)
        {
            var view = AddBufferView(png, null);
            _images.Add("{\"bufferView\":" + view + ",\"mimeType\":\"image/png\",\"name\":" + Str(name) + "}");
            _textures.Add("{\"sampler\":0,\"source\":" + (_images.Count - 1) + "}");
            return _textures.Count - 1;
        }

        public int AddMaterial(GlbMaterial m)
        {
            var sb = new StringBuilder("{\"name\":" + Str(m.Name) + ",\"pbrMetallicRoughness\":{");
            sb.Append("\"baseColorFactor\":[").Append(string.Join(",", Array.ConvertAll(m.BaseColor, F))).Append("]");
            if (m.BaseColorTexture >= 0)
                sb.Append(",\"baseColorTexture\":{\"index\":").Append(m.BaseColorTexture).Append("}");
            if (m.MetallicRoughnessTexture >= 0)
            {
                sb.Append(",\"metallicRoughnessTexture\":{\"index\":").Append(m.MetallicRoughnessTexture).Append("}");
                sb.Append(",\"metallicFactor\":1,\"roughnessFactor\":1");
            }
            else
                sb.Append(",\"metallicFactor\":").Append(F(m.Metallic)).Append(",\"roughnessFactor\":").Append(F(m.Roughness));
            sb.Append("}");
            if (m.NormalTexture >= 0)
                sb.Append(",\"normalTexture\":{\"index\":").Append(m.NormalTexture).Append("}");
            if (m.AlphaMask)
                sb.Append(",\"alphaMode\":\"MASK\",\"alphaCutoff\":").Append(F(m.AlphaCutoff));
            if (m.DoubleSided)
                sb.Append(",\"doubleSided\":true");
            sb.Append("}");
            _materials.Add(sb.ToString());
            return _materials.Count - 1;
        }

        private string GetAttributes(GlbVertexData v)
        {
            if (_vertexAttributes.TryGetValue(v, out var cached))
                return cached;
            var sb = new StringBuilder("{\"POSITION\":" + AddFloatAccessor(v.Positions, 3, "VEC3", true));
            if (v.Normals != null && v.Normals.Length == v.Positions.Length)
                sb.Append(",\"NORMAL\":").Append(AddFloatAccessor(v.Normals, 3, "VEC3", false));
            if (v.TexCoords != null && v.TexCoords.Length / 2 == v.VertexCount)
                sb.Append(",\"TEXCOORD_0\":").Append(AddFloatAccessor(v.TexCoords, 2, "VEC2", false));
            sb.Append("}");
            var result = sb.ToString();
            _vertexAttributes[v] = result;
            return result;
        }

        /// <summary>Adds a mesh; returns its index, or -1 if it has no triangles.</summary>
        public int AddMesh(string name, IList<GlbPrimitive> primitives)
        {
            var parts = new List<string>();
            foreach (var p in primitives)
            {
                if (p.Indices == null || p.Indices.Length < 3 || p.Vertices == null || p.Vertices.VertexCount == 0)
                    continue;
                var sb = new StringBuilder("{\"attributes\":" + GetAttributes(p.Vertices) + ",\"indices\":" + AddIndexAccessor(p.Indices) + ",\"mode\":4");
                if (p.Material >= 0)
                    sb.Append(",\"material\":").Append(p.Material);
                sb.Append("}");
                parts.Add(sb.ToString());
            }
            if (parts.Count == 0)
                return -1;
            _meshes.Add("{\"name\":" + Str(name) + ",\"primitives\":[" + string.Join(",", parts) + "]}");
            return _meshes.Count - 1;
        }

        public int AddNode(string name, int mesh, float[] translation, int parent)
        {
            var node = new NodeInfo { Name = name, Mesh = mesh, Translation = translation, Parent = parent };
            _nodes.Add(node);
            var index = _nodes.Count - 1;
            if (parent >= 0)
                _nodes[parent].Children.Add(index);
            return index;
        }

        public byte[] ToGlb()
        {
            var json = new StringBuilder();
            json.Append("{\"asset\":{\"version\":\"2.0\",\"generator\":\"Tank Inspector\"}");
            var roots = new List<int>();
            for (var i = 0; i < _nodes.Count; ++i)
                if (_nodes[i].Parent < 0)
                    roots.Add(i);
            json.Append(",\"scene\":0,\"scenes\":[{\"nodes\":[").Append(string.Join(",", roots)).Append("]}]");

            var nodes = new List<string>();
            foreach (var n in _nodes)
            {
                var sb = new StringBuilder("{\"name\":" + Str(n.Name));
                if (n.Mesh >= 0) sb.Append(",\"mesh\":").Append(n.Mesh);
                if (n.Translation != null) sb.Append(",\"translation\":[").Append(string.Join(",", Array.ConvertAll(n.Translation, F))).Append("]");
                if (n.Children.Count > 0) sb.Append(",\"children\":[").Append(string.Join(",", n.Children)).Append("]");
                sb.Append("}");
                nodes.Add(sb.ToString());
            }
            json.Append(",\"nodes\":[").Append(string.Join(",", nodes)).Append("]");
            if (_meshes.Count > 0) json.Append(",\"meshes\":[").Append(string.Join(",", _meshes)).Append("]");
            if (_materials.Count > 0) json.Append(",\"materials\":[").Append(string.Join(",", _materials)).Append("]");
            if (_textures.Count > 0)
            {
                json.Append(",\"samplers\":[{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":10497,\"wrapT\":10497}]");
                json.Append(",\"textures\":[").Append(string.Join(",", _textures)).Append("]");
                json.Append(",\"images\":[").Append(string.Join(",", _images)).Append("]");
            }
            if (_accessors.Count > 0) json.Append(",\"accessors\":[").Append(string.Join(",", _accessors)).Append("]");
            if (_bufferViews.Count > 0) json.Append(",\"bufferViews\":[").Append(string.Join(",", _bufferViews)).Append("]");
            while (_bin.Length % 4 != 0)
                _bin.WriteByte(0);
            json.Append(",\"buffers\":[{\"byteLength\":").Append(_bin.Length).Append("}]}");

            var jsonBytes = new List<byte>(Encoding.UTF8.GetBytes(json.ToString()));
            while (jsonBytes.Count % 4 != 0)
                jsonBytes.Add(0x20);
            var binBytes = _bin.ToArray();

            using (var output = new MemoryStream())
            using (var w = new BinaryWriter(output))
            {
                var total = 12 + 8 + jsonBytes.Count + (binBytes.Length > 0 ? 8 + binBytes.Length : 0);
                w.Write(0x46546C67u);   // "glTF"
                w.Write(2u);
                w.Write((uint)total);
                w.Write((uint)jsonBytes.Count);
                w.Write(0x4E4F534Au);   // "JSON"
                w.Write(jsonBytes.ToArray());
                if (binBytes.Length > 0)
                {
                    w.Write((uint)binBytes.Length);
                    w.Write(0x004E4942u);   // "BIN\0"
                    w.Write(binBytes);
                }
                w.Flush();
                return output.ToArray();
            }
        }
    }
}
