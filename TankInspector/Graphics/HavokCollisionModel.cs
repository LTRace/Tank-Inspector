using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace Smellyriver.TankInspector.Graphics
{
    /// <summary>
    /// Builds Tank Inspector's collision (armour) model from a World of Tanks collision_client/*.havok file.
    ///
    /// Since the BigWorld collision .visual/.primitives files were removed from the client, each part's armour
    /// lives in a Havok tagfile: the "Collision Physics Data" physics system holds one body per armour group
    /// (named "s_armor_7", "s_gun", "s_leftTrack", ...), and each body's shape is an hknpCompressedMeshShape
    /// whose hkcdStaticMeshTree stores quads/triangles with quantized vertices. The result is a ModelVisual with
    /// one primitive group per armour group (material identifier "armor_7", "gun", ... = the vehicle XML keys)
    /// and a ModelPrimitive with flat-shaded triangles, so armour colouring, hit testing and the thickness
    /// readout work exactly as with the old collision models.
    /// </summary>
    internal static class HavokCollisionModel
    {
        private const string VerticesName = "vertices";
        private const string IndicesName = "indices";

        public static void Build(byte[] havokData, out ModelVisual visual, out ModelPrimitive primitive)
        {
            var tagfile = new HavokTagfile(havokData);

            var bodies = FindCollisionBodies(tagfile);
            if (bodies == null)
                throw new InvalidOperationException("no 'Collision Physics Data' in Havok collision file");

            var materialKinds = ReadMaterialKinds(tagfile);

            var vertices = new List<Vertex>();
            var indices = new List<int>();
            var geometry = new Geometry { VerticesName = VerticesName, IndicesName = IndicesName, StreamName = "" };

            var groupId = 0;
            foreach (var bodyObject in bodies)
            {
                if (!(bodyObject is Dictionary<string, object> body))
                    continue;
                var bodyName = body["name"] as string ?? "";
                var groupName = bodyName.StartsWith("s_", StringComparison.Ordinal) ? bodyName.Substring(2) : bodyName;

                var triangles = new List<Point3D[]>();
                var shape = tagfile.DerefSingle(body["shape"]);
                if (shape != null && shape.ContainsKey("data"))
                    ReadCompressedMesh(tagfile, shape, triangles);
                if (triangles.Count == 0)
                    continue;

                ApplyBodyTransform(body, triangles);

                var startIndex = indices.Count;
                var startVertex = vertices.Count;
                foreach (var triangle in triangles)
                {
                    var normal = Vector3D.CrossProduct(triangle[1] - triangle[0], triangle[2] - triangle[0]);
                    if (normal.LengthSquared > 0)
                        normal.Normalize();
                    for (var i = 0; i < 3; ++i)
                    {
                        indices.Add(vertices.Count);
                        vertices.Add(new Vertex { Position = triangle[i], Normal = normal });
                    }
                }

                var material = new ModelMaterial { Identifier = groupName, Fx = "" };
                if (materialKinds.TryGetValue(groupName, out int kind))
                    material.MaterialKind = kind;

                geometry.AddPrimitiveGroup(new ModelPrimitiveGroup
                {
                    Id = groupId++,
                    Material = material,
                    StartIndex = (uint)startIndex,
                    PrimitiveCount = (uint)triangles.Count,
                    EndIndex = (uint)(startIndex + triangles.Count),
                    StartVertex = (uint)startVertex,
                    VerticesCount = (uint)(vertices.Count - startVertex),
                    EndVertex = (uint)vertices.Count,
                    Sectioned = true
                });
            }

            visual = ModelVisual.Create();
            var renderSet = new ModelRenderSet { Geometry = geometry, Visual = visual };
            visual.RenderSets.Add(renderSet);

            primitive = ModelPrimitive.Create();
            primitive.Vertices.Add(VerticesName, new ModelPrimitive.VerticesList
            {
                Vertices = vertices,
                Format = ModelPrimitive.VertexFormat.Xyznuv,
                RecalculateNormals = true
            });
            primitive.Indices.Add(IndicesName, indices);
        }

        private static List<object> FindCollisionBodies(HavokTagfile tagfile)
        {
            for (var i = 1; i < tagfile.ItemCount; ++i)
            {
                if (tagfile.ItemTypeName(i) != "hkMemoryResourceHandle")
                    continue;
                var handles = tagfile.ReadItem(i);
                if (handles == null)
                    continue;
                foreach (var handleObject in handles)
                {
                    if (handleObject is Dictionary<string, object> handle && handle["name"] as string == "Collision Physics Data")
                    {
                        var system = tagfile.DerefSingle(handle["variant"]);
                        if (system != null)
                            return tagfile.Deref(system["bodyCinfos"]);
                    }
                }
            }
            return null;
        }

        private static Dictionary<string, int> ReadMaterialKinds(HavokTagfile tagfile)
        {
            var result = new Dictionary<string, int>();
            for (var i = 1; i < tagfile.ItemCount; ++i)
            {
                if (tagfile.ItemTypeName(i) != "HKBodyFlagsData::Info")
                    continue;
                foreach (var infoObject in tagfile.ReadItem(i) ?? new List<object>())
                    if (infoObject is Dictionary<string, object> info && info["name"] is string name)
                        result[name] = (int)Convert.ToInt64(info["normalMatKind"]);
            }
            return result;
        }

        private static void ApplyBodyTransform(Dictionary<string, object> body, List<Point3D[]> triangles)
        {
            // bodies in WoT collision files sit at the part origin, but honour the transform if one is set
            var position = AsVector(body["position"]);
            var orientation = body["orientation"] as object[];
            var q = orientation != null && orientation.Length == 4
                ? new Quaternion(ToDouble(orientation[0]), ToDouble(orientation[1]), ToDouble(orientation[2]), ToDouble(orientation[3]))
                : Quaternion.Identity;
            if (q.IsIdentity && position.LengthSquared == 0)
                return;
            var matrix = Matrix3D.Identity;
            if (!q.IsIdentity && q.IsNormalized)
                matrix.Rotate(q);
            matrix.Translate(position);
            foreach (var triangle in triangles)
                for (var i = 0; i < 3; ++i)
                    triangle[i] = matrix.Transform(triangle[i]);
        }

        private static void ReadCompressedMesh(HavokTagfile tagfile, Dictionary<string, object> shape, List<Point3D[]> triangles)
        {
            var data = tagfile.DerefSingle(shape["data"]);
            if (data == null)
                return;
            var tree = (Dictionary<string, object>)data["meshTree"];
            var domain = (Dictionary<string, object>)tree["domain"];
            var domainMin = AsVector((object[])domain["min"]);
            var domainMax = AsVector((object[])domain["max"]);

            var sections = tagfile.Deref(tree["sections"]) ?? new List<object>();
            var primitives = tagfile.Deref(tree["primitives"]) ?? new List<object>();
            var sharedIndex = tagfile.Deref(tree["sharedVerticesIndex"]) ?? new List<object>();
            var shared = tagfile.Deref(tree["sharedVertices"]) ?? new List<object>();
            var packed = tagfile.Deref(tree["packedVertices"]) ?? new List<object>();

            // shared vertices: 21/21/22-bit quantization of the whole mesh's domain
            var sharedScale = new Vector3D(
                (domainMax.X - domainMin.X) / 0x1FFFFF,
                (domainMax.Y - domainMin.Y) / 0x1FFFFF,
                (domainMax.Z - domainMin.Z) / 0x3FFFFF);

            foreach (var sectionObject in sections)
            {
                var section = (Dictionary<string, object>)sectionObject;
                var codec = (object[])section["codecParms"];
                var firstPacked = (int)Convert.ToInt64(section["firstPackedVertexIndex"]);
                var firstShared = (int)Convert.ToInt64(section["firstSharedVertexIndex"]);
                var numPacked = (int)Convert.ToInt64(section["numPackedVertices"]);
                var firstPrimitive = (int)Convert.ToInt64(section["firstPrimitiveIndex"]);
                var numPrimitives = (int)Convert.ToInt64(section["numPrimitives"]);

                Point3D GetVertex(int index)
                {
                    if (index < numPacked)
                    {
                        // packed vertices: 11/11/10-bit quantization with the section's offset and scale
                        var v = (ulong)Convert.ToInt64(packed[firstPacked + index]) & 0xFFFFFFFF;
                        return new Point3D(
                            ToDouble(codec[0]) + (v & 0x7FF) * ToDouble(codec[3]),
                            ToDouble(codec[1]) + ((v >> 11) & 0x7FF) * ToDouble(codec[4]),
                            ToDouble(codec[2]) + ((v >> 22) & 0x3FF) * ToDouble(codec[5]));
                    }
                    var sharedPosition = (int)Convert.ToInt64(sharedIndex[firstShared + index - numPacked]);
                    var s = unchecked((ulong)Convert.ToInt64(shared[sharedPosition]));
                    return new Point3D(
                        domainMin.X + (s & 0x1FFFFF) * sharedScale.X,
                        domainMin.Y + ((s >> 21) & 0x1FFFFF) * sharedScale.Y,
                        domainMin.Z + ((s >> 42) & 0x3FFFFF) * sharedScale.Z);
                }

                for (var p = firstPrimitive; p < firstPrimitive + numPrimitives && p < primitives.Count; ++p)
                {
                    var primitiveIndices = (object[])((Dictionary<string, object>)primitives[p])["indices"];
                    int a = (int)Convert.ToInt64(primitiveIndices[0]), b = (int)Convert.ToInt64(primitiveIndices[1]);
                    int c = (int)Convert.ToInt64(primitiveIndices[2]), d = (int)Convert.ToInt64(primitiveIndices[3]);
                    var va = GetVertex(a);
                    var vc = GetVertex(c);
                    triangles.Add(new[] { va, GetVertex(b), vc });
                    if (c != d)   // quads are stored as (a, b, c, d); triangles repeat the last index
                        triangles.Add(new[] { va, vc, GetVertex(d) });
                }
            }
        }

        private static double ToDouble(object value) => Convert.ToDouble(value);

        private static Vector3D AsVector(object value)
        {
            var array = value as object[];
            if (array == null || array.Length < 3)
                return new Vector3D();
            return new Vector3D(ToDouble(array[0]), ToDouble(array[1]), ToDouble(array[2]));
        }
    }
}
