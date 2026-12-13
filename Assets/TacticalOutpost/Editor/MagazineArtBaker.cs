using System;
using System.Collections.Generic;
using System.IO;
using Outpost.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Outpost.EditorTools
{
    // Select one geometric island, welding coincident UV seams for connectivity only.
    // All vertex data in the output still uses the original split normals and UVs.
    internal static class MagazineArtBaker
    {
        const string Folder = "Assets/TacticalOutpost/Gameplay/Materials/OutpostProps";
        const string Model = "Assets/ThirdParty/Gameplay/ArtStore3D/Insurgent (Urban)/Model/Ak47.fbx";
        static readonly Vector3 Seed = new Vector3(.005f, -.14f, .21f);

        public static void Bake(FpsWeapon weapon)
        {
            if (weapon.kind == WeaponKind.Pistol)
            {
                weapon.magazine = weapon.transform.Find("Model/Magazine_Location");
                if (!weapon.magazine) throw new InvalidOperationException("Missing M1911 magazine art");
                return;
            }
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var model = weapon.transform.Find("Model");
            var filter = model.GetComponent<MeshFilter>();
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(Model);
            if (!source || source.subMeshCount != 1 || !source.name.EndsWith("Ak47_Low_ArtStore3D"))
                throw new InvalidOperationException("Unexpected AK artwork or material layout");
            var vertices = source.vertices;
            var triangles = source.triangles;
            var connected = new Dictionary<Vector3Int,List<int>>();
            var weld = Array.ConvertAll(vertices, p => Vector3Int.RoundToInt(p * 100000f));
            float nearest = .04f * .04f;
            int seed = -1;
            for (int i = 0; i < triangles.Length; i++)
            {
                int vertex = triangles[i];
                var p = weld[vertex];
                if (!connected.TryGetValue(p, out var face)) connected[p] = face = new List<int>();
                face.Add(i / 3);
                float distance = (vertices[vertex] - Seed).sqrMagnitude;
                if (distance < nearest) { nearest = distance; seed = i / 3; }
            }
            if (seed < 0) throw new InvalidOperationException("Missing detachable AK geometry");
            var island = new HashSet<int> {seed};
            var pending = new Stack<int>();
            pending.Push(seed);
            while (pending.Count != 0)
            {
                int start = pending.Pop() * 3;
                for (int i = start; i < start + 3; ++i)
                    foreach (int face in connected[weld[triangles[i]]])
                        if (island.Add(face)) pending.Push(face);
            }
            if (island.Count != 64) throw new InvalidOperationException("AK mesh island changed; inspect the source asset");
            var bounds = new Bounds(vertices[triangles[seed*3]], Vector3.zero);
            var body = new List<int>(); var part = new List<int>();
            for (int i = 0; i < triangles.Length; ++i)
            {
                int vertex = triangles[i];
                if (!island.Contains(i/3)) body.Add(vertex);
                else { part.Add(vertex); bounds.Encapsulate(vertices[vertex]); }
            }
            var root = weapon.transform.Find("Magazine_Art");
            if (!root)
            {
                root = new GameObject("Magazine_Art", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                root.SetParent(weapon.transform, false);
            }
            root.gameObject.layer = model.gameObject.layer;
            root.SetLocalPositionAndRotation(bounds.center, Quaternion.identity);
            var renderer = root.GetComponent<MeshRenderer>();
            EditorUtility.CopySerialized(model.GetComponent<MeshRenderer>(), renderer);
            filter.sharedMesh = Store(source, body, Vector3.zero, "AK47_Body");
            root.GetComponent<MeshFilter>().sharedMesh = Store(source, part, bounds.center, "AK47_Magazine");
            weapon.magazine = root;
            Debug.Log($"[BAKE] AK island: {island.Count} faces; anchor {bounds.center:F4}");
        }

        static Mesh Store(Mesh source, List<int> indices, Vector3 pivot, string name)
        {
            var remap = new Dictionary<int,int>();
            var vertices = source.vertices; var normals = source.normals; var tangents = source.tangents; var uv = source.uv;
            var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var tex = new List<Vector2>();
            for (int i = 0; i < indices.Count; i++)
            {
                int v = indices[i];
                if (!remap.TryGetValue(v, out int mapped))
                {
                    remap[v] = mapped = p.Count;
                    p.Add(vertices[v]-pivot); n.Add(normals[v]); t.Add(tangents[v]); tex.Add(uv[v]);
                }
                indices[i] = mapped;
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(p); mesh.SetNormals(n); mesh.SetTangents(t); mesh.SetUVs(0,tex);
            mesh.SetTriangles(indices,0);
            string path = Folder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing) { AssetDatabase.CreateAsset(mesh,path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
    }
}
