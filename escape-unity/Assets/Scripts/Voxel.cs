using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Escape
{
    /// <summary>
    /// Builds meshes out of coloured cubes. A model is a Dictionary of cell -> colour;
    /// the mesh skips faces hidden between neighbouring cubes and gets one sub-mesh
    /// per colour, so it renders with plain URP/Lit materials (see Materials).
    /// </summary>
    public static class Voxel
    {
        static readonly Vector3Int[] Normals =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up,
            Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        // Corners of each face (unit cube), wound clockwise when seen from outside,
        // which is Unity's front face.
        static readonly Vector3[][] Corners =
        {
            new[] { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
            new[] { new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(0, 1, 0), new Vector3(0, 0, 0) },
            new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0) },
            new[] { new Vector3(0, 0, 1), new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1) },
            new[] { new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1), new Vector3(0, 0, 1) },
            new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) },
        };

        public static void Fill(Dictionary<Vector3Int, Color> v, Vector3Int from, Vector3Int to, Color c)
        {
            for (int x = Mathf.Min(from.x, to.x); x <= Mathf.Max(from.x, to.x); x++)
            for (int y = Mathf.Min(from.y, to.y); y <= Mathf.Max(from.y, to.y); y++)
            for (int z = Mathf.Min(from.z, to.z); z <= Mathf.Max(from.z, to.z); z++)
                v[new Vector3Int(x, y, z)] = c;
        }

        /// <summary>Builds a model centred on X/Z and sitting on y = 0.</summary>
        public static MeshBuilder Build(Dictionary<Vector3Int, Color> voxels, float size) =>
            Build(voxels, size, CentreOf(voxels));

        /// <summary>
        /// The voxel-space point that Build puts at the model's origin: centre of X/Z,
        /// bottom of Y. Build two parts with the same origin and they line up.
        /// </summary>
        public static Vector3 CentreOf(Dictionary<Vector3Int, Color> voxels)
        {
            var lo = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            var hi = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            foreach (var p in voxels.Keys)
            {
                lo = Vector3Int.Min(lo, p);
                hi = Vector3Int.Max(hi, p);
            }
            return new Vector3((lo.x + hi.x + 1) / 2f, lo.y, (lo.z + hi.z + 1) / 2f);
        }

        /// <summary>Builds a model with the given voxel-space point at its origin.</summary>
        public static MeshBuilder Build(Dictionary<Vector3Int, Color> voxels, float size, Vector3 centre)
        {
            var origin = -centre * size;
            var mb = new MeshBuilder();
            foreach (var kv in voxels)
            {
                for (int f = 0; f < 6; f++)
                {
                    if (voxels.ContainsKey(kv.Key + Normals[f]))
                        continue;
                    var q = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                        q[i] = ((Vector3)kv.Key + Corners[f][i]) * size + origin;
                    mb.AddQuad(q, Normals[f], kv.Value);
                }
            }
            return mb;
        }

        /// <summary>Adds a solid box (world units) with all six faces.</summary>
        public static void AddBox(MeshBuilder mb, Bounds box, Color c)
        {
            for (int f = 0; f < 6; f++)
            {
                var q = new Vector3[4];
                for (int i = 0; i < 4; i++)
                    q[i] = box.min + Vector3.Scale(Corners[f][i], box.size);
                mb.AddQuad(q, Normals[f], c);
            }
        }

        /// <summary>Adds one upward-facing rectangle at height y (paint markings, patches).</summary>
        public static void AddTop(MeshBuilder mb, float x0, float z0, float x1, float z1, float y, Color c) =>
            mb.AddQuad(new[] { new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0) },
                Vector3.up, c);
    }

    /// <summary>Accumulates quads grouped by colour and turns them into a Mesh.</summary>
    public class MeshBuilder
    {
        readonly List<Vector3> _verts = new();
        readonly List<Vector3> _normals = new();
        readonly Dictionary<Color, List<int>> _byColor = new();

        public void AddQuad(Vector3[] q, Vector3 normal, Color c)
        {
            if (!_byColor.TryGetValue(c, out var tris))
                _byColor[c] = tris = new List<int>();
            int b = _verts.Count;
            for (int i = 0; i < 4; i++)
            {
                _verts.Add(q[i]);
                _normals.Add(normal);
            }
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
        }

        /// <summary>
        /// The mesh plus one shared material per sub-mesh, in order. materialFor picks
        /// each colour's material (default: plain matte voxel).
        /// </summary>
        public (Mesh mesh, Material[] materials) Commit(string name, System.Func<Color, Material> materialFor = null)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_verts);
            mesh.SetNormals(_normals);
            mesh.subMeshCount = _byColor.Count;
            var mats = new Material[_byColor.Count];
            int i = 0;
            foreach (var kv in _byColor)
            {
                mesh.SetTriangles(kv.Value, i);
                mats[i] = (materialFor ?? Materials.For)(kv.Key);
                i++;
            }
            mesh.RecalculateBounds();
            return (mesh, mats);
        }
    }
}
