using System;
using System.Collections.Generic;
using System.IO;
using Outpost.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Outpost.EditorTools
{
    // Build from the imported bind poses, never from a character already in a gameplay pose.
    public static class FirstPersonRigBaker
    {
        const string Folder = "Assets/TacticalOutpost/Gameplay/Materials/Operator";
        const string Arms = "FirstPersonArms";
        const string Feet = "FirstPersonLegs";

        [MenuItem("Tactical Outpost/Character/Bake Player Visuals")]
        public static void Bake()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            const string path = CharacterTurntableCapture.FallbackPlayerPrefab;
            var player = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var fps = player.GetComponentInChildren<FpsBody>(true);
                var skin = Array.Find(fps.body.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "Body");
                var operatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/ThirdParty/Gameplay/ArtStore3D/Insurgent (Urban)/Prefab/InsurgentUrban.prefab");
                var imported = Array.Find(operatorPrefab.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "Body");
                var mesh = imported.sharedMesh;
                var bones = skin.bones;
                var weights = mesh.boneWeights;
                var positions = mesh.vertices;
                var triangles = mesh.triangles;
                var gloves = TacticalGloveBaker.Bake(imported, out var coveredVertices);
                Material[] surfaces = { ForearmDetailBaker.Bake(imported, weights, triangles), gloves };
                var bare = new List<int>();
                var covered = new List<int>();
                var arms = new List<int>();
                var legs = new List<int>();
                bool[] arm = new bool[bones.Length], leg = new bool[bones.Length];
                for (int i = 0; i < bones.Length; ++i)
                {
                    string n = bones[i].name;
                    arm[i] = n.StartsWith("Wrist") || n.Contains("Finger") || n.StartsWith("Elbow") || n.StartsWith("Shoulder");
                    leg[i] = VisibleTorso(n);
                }
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                    int x = weights[a].boneIndex0, y = weights[b].boneIndex0, z = weights[c].boneIndex0;
                    bool glove = coveredVertices[a] && coveredVertices[b] && coveredVertices[c];
                    Add(glove ? covered : bare, a, b, c);
                    if (!glove && arm[x] && arm[y] && arm[z]) Add(arms, a, b, c);
                    if (leg[x] && leg[y] && leg[z]) Add(legs, a, b, c);
                }
                if (covered.Count == 0 || arms.Count == 0 || legs.Count == 0)
                    throw new InvalidOperationException("Insurgent skin or bone names changed.");

                var world = Object.Instantiate(mesh);
                WristSkinning.Bake(skin, world, positions, weights);
                bones = skin.bones;
                world.boneWeights = weights;
                world.subMeshCount = 2;
                world.SetTriangles(bare, 0);
                world.SetTriangles(covered, 1);
                skin.sharedMesh = Store(world, "WorldBody");
                skin.sharedMaterials = surfaces;
                skin.shadowCastingMode = ShadowCastingMode.ShadowsOnly;

                // The camera rig has its own two bone chains, no head, animator, AI or leg bones.
                var template = new GameObject(Arms);
                try
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(template, player.scene);
                    var left = InsurgentRig.FindDeep(fps.body, "Scapula_L");
                    var right = InsurgentRig.FindDeep(fps.body, "Scapula_R");
                    var pivot = (left.position + right.position) * 0.5f;
                    foreach (Transform source in new[] {left, right})
                    {
                        Transform copy = Object.Instantiate(source, template.transform, false);
                        copy.name = source.name;
                        copy.localPosition = fps.body.InverseTransformDirection(source.position - pivot);
                        copy.localRotation = Quaternion.Inverse(fps.body.rotation) * source.rotation;
                    }
                    var sleeve = template.AddComponent<SkinnedMeshRenderer>();
                    var remap = Array.ConvertAll(bones, b => InsurgentRig.FindDeep(template.transform, b.name));
                    Subset(skin.sharedMesh, positions, weights, remap, sleeve, Arms, arms, covered);
                    TacticalGloveBaker.Fit(skin);
                    TacticalGloveBaker.Fit(sleeve);
                    sleeve.sharedMaterials = surfaces;
                    sleeve.rootBone = template.transform;
                    sleeve.localBounds = new Bounds(Vector3.forward * 0.25f, Vector3.one * 2f);
                    foreach (var t in template.GetComponentsInChildren<Transform>()) t.gameObject.layer = fps.gameObject.layer;
                    var prefab = PrefabUtility.SaveAsPrefabAsset(template, Folder + "/" + Arms + ".prefab");
                    var instance = fps.cameraTransform.Find(Arms);
                    if (!instance) instance = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, fps.cameraTransform)).transform;
                    fps.viewArms = instance;
                }
                finally { Object.DestroyImmediate(template); }

                var feet = player.transform.Find(Feet);
                if (!feet)
                {
                    feet = new GameObject(Feet, typeof(SkinnedMeshRenderer)).transform;
                    feet.SetParent(player.transform, false);
                    feet.gameObject.layer = fps.gameObject.layer;
                }
                fps.viewLegs = feet.GetComponent<SkinnedMeshRenderer>();
                Subset(mesh, positions, weights, bones, fps.viewLegs, Feet, legs);
                fps.viewLegs.rootBone = skin.rootBone;
                fps.viewLegs.localBounds = skin.localBounds;
                fps.viewLegs.sharedMaterial = imported.sharedMaterial;

                foreach (var w in player.GetComponentsInChildren<FpsWeapon>(true)) MagazineArtBaker.Bake(w);
                PrefabUtility.SaveAsPrefabAsset(player, path, out bool saved);
                if (!saved) throw new InvalidOperationException("Failed to save player visuals");
                AssetDatabase.SaveAssets();
                Debug.Log($"[BAKE] Arms {arms.Count / 3}, gloves {skin.sharedMesh.GetIndexCount(1) / 3}, legs {legs.Count / 3} triangles");
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
        }

        // Keep the shirt and trousers connected. Only the head and arms use other render paths.
        static bool VisibleTorso(string n) => n.StartsWith("Hip") || n.StartsWith("Knee") ||
            n.StartsWith("Ankle") || n.StartsWith("Toes") || n == "Root_M" ||
            n.StartsWith("Spine") || n == "Chest_M";

        [MenuItem("Tactical Outpost/Character/Bake First Person Torso")]
        public static void BakeTorso()
        {
            const string path = CharacterTurntableCapture.FallbackPlayerPrefab;
            var player = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var fps = player.GetComponentInChildren<FpsBody>(true);
                var skin = Array.Find(fps.body.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "Body");
                var mesh = skin.sharedMesh;
                var weights = mesh.boneWeights;
                var bones = skin.bones;
                var visible = Array.ConvertAll(bones, b => VisibleTorso(b.name));
                var triangles = mesh.triangles;
                var torso = new List<int>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                    if (visible[weights[a].boneIndex0] && visible[weights[b].boneIndex0] && visible[weights[c].boneIndex0])
                        Add(torso, a, b, c);
                }
                Subset(mesh, mesh.vertices, weights, bones, fps.viewLegs, Feet, torso);
                PrefabUtility.SaveAsPrefabAsset(player, path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save torso");
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
        }

        static void Add(List<int> indices, int a, int b, int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        // Compact both vertex and bone buffers. At the sleeve cut discard residual chest
        // weights and renormalize, rather than connecting the view rig to the world spine.
        static void Subset(Mesh source, Vector3[] vertices, BoneWeight[] weights, Transform[] boneMap,
            SkinnedMeshRenderer renderer, string name, params List<int>[] parts)
        {
            var ids = new Dictionary<int,int>();
            var boneIds = new Dictionary<int,int>();
            var normals = source.normals; var tangents = source.tangents; var uv = source.uv;
            var positions = new List<Vector3>(); var ns = new List<Vector3>();
            var ts = new List<Vector4>(); var tex = new List<Vector2>(); var ws = new List<BoneWeight>();
            var binds = source.bindposes; var bp = new List<Matrix4x4>(); var bones = new List<Transform>();
            int Map(int index, ref float weight)
            {
                if (weight == 0f || !boneMap[index]) { weight = 0; return 0; }
                if (boneIds.TryGetValue(index, out int found)) return found;
                boneIds[index] = bones.Count; bones.Add(boneMap[index]); bp.Add(binds[index]);
                return bones.Count - 1;
            }
            foreach (var triangles in parts)
            for (int k = 0; k < triangles.Count; k++)
            {
                int index = triangles[k];
                if (!ids.TryGetValue(index, out int id))
                {
                    ids[index] = id = positions.Count;
                    positions.Add(vertices[index]); ns.Add(normals[index]); ts.Add(tangents[index]); tex.Add(uv[index]);
                    var w = weights[index];
                    float a=w.weight0, b=w.weight1, c=w.weight2, d=w.weight3;
                    w.boneIndex0 = Map(w.boneIndex0, ref a); w.boneIndex1 = Map(w.boneIndex1, ref b);
                    w.boneIndex2 = Map(w.boneIndex2, ref c); w.boneIndex3 = Map(w.boneIndex3, ref d);
                    float sum = a + b + c + d;
                    if (sum == 0) throw new InvalidOperationException("No skin weights on " + name + " vertex " + index);
                    w.weight0 = a/sum; w.weight1 = b/sum; w.weight2 = c/sum; w.weight3 = d/sum;
                    ws.Add(w);
                }
                triangles[k] = id;
            }
            var mesh = new Mesh();
            mesh.SetVertices(positions); mesh.SetNormals(ns); mesh.SetTangents(ts); mesh.SetUVs(0, tex);
            mesh.bindposes = bp.ToArray(); mesh.boneWeights = ws.ToArray(); mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
            renderer.sharedMesh = Store(mesh, name);
            renderer.bones = bones.ToArray();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.updateWhenOffscreen = true;
        }

        static Mesh Store(Mesh mesh, string name)
        {
            string path = Folder + "/" + name + ".asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // CopySerialized alone can leave an already rendered skinned mesh
            // using its previous vertex buffer until the next editor session.
            if (existing.vertexCount != mesh.vertexCount) existing.Clear(keepVertexLayout: false);
            EditorUtility.CopySerialized(mesh, existing);
            existing.UploadMeshData(markNoLongerReadable: false);
            Object.DestroyImmediate(mesh);
            return existing;
        }
    }
}
