using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ReHand.EditorTools
{
    /// <summary>
    /// Cuts a furniture model into separate meshes. The models are a single mesh, but a drawer front or a handle isn't
    /// joined to the rest, so it can be taken out without changing its shape.
    /// </summary>
    internal static class MeshParts
    {
        // Corners closer than this belong together, in metres.
        private const float Weld = 0.0001f;

        /// <param name="partOf">Gets the bounds of each loose piece, in the mesh's own space, and returns its part's number.</param>
        /// <param name="bounds">The bounds of each part. Zero-sized for an empty part.</param>
        /// <returns>One mesh per part, with the submeshes of the original. Null for an empty part.</returns>
        public static Mesh[] Split(Mesh source, int partCount, Func<Bounds, int> partOf, out Bounds[] bounds)
        {
            Vector3[] vertices = source.vertices;
            int[] piece = FindPieces(source, vertices);

            var pieceBounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < vertices.Length; i++)
            {
                if (pieceBounds.TryGetValue(piece[i], out Bounds b)) b.Encapsulate(vertices[i]);
                else b = new Bounds(vertices[i], Vector3.zero);
                pieceBounds[piece[i]] = b;
            }
            Dictionary<int, int> partOfPiece = pieceBounds.ToDictionary(p => p.Key, p => partOf(p.Value));

            var meshes = new Mesh[partCount];
            bounds = new Bounds[partCount];
            for (int part = 0; part < partCount; part++)
            {
                int[] kept = Enumerable.Range(0, vertices.Length).Where(i => partOfPiece[piece[i]] == part).ToArray();
                if (kept.Length == 0) continue;
                meshes[part] = Extract(source, kept);
                bounds[part] = meshes[part].bounds;
            }
            return meshes;
        }

        /// <summary>Saves the mesh, replacing an earlier version without breaking references to it.</summary>
        public static Mesh Save(Mesh mesh, string path)
        {
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>For every vertex, the number of the loose piece it is in.</summary>
        private static int[] FindPieces(Mesh source, Vector3[] vertices)
        {
            // Hard edges repeat a vertex, so go by position.
            var corners = new Dictionary<Vector3Int, int>();
            var corner = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] / Weld);
                if (!corners.TryGetValue(key, out corner[i])) corners[key] = corner[i] = corners.Count;
            }

            int[] parent = Enumerable.Range(0, corners.Count).ToArray();
            int Root(int c)
            {
                while (parent[c] != c) c = parent[c] = parent[parent[c]];
                return c;
            }
            int[] triangles = source.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                parent[Root(corner[triangles[i]])] = Root(corner[triangles[i + 1]]);
                parent[Root(corner[triangles[i + 1]])] = Root(corner[triangles[i + 2]]);
            }
            return corner.Select(Root).ToArray();
        }

        private static Mesh Extract(Mesh source, int[] kept)
        {
            var newIndex = new Dictionary<int, int>();
            for (int i = 0; i < kept.Length; i++) newIndex[kept[i]] = i;
            T[] Pick<T>(T[] all) => all.Length == 0 ? all : kept.Select(i => all[i]).ToArray();

            var mesh = new Mesh
            {
                vertices = Pick(source.vertices),
                normals = Pick(source.normals),
                tangents = Pick(source.tangents),
                colors = Pick(source.colors),
                uv = Pick(source.uv),
                uv2 = Pick(source.uv2),
                subMeshCount = source.subMeshCount,
            };
            for (int s = 0; s < source.subMeshCount; s++)
                mesh.SetTriangles(source.GetTriangles(s).Where(newIndex.ContainsKey).Select(i => newIndex[i]).ToArray(), s);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
