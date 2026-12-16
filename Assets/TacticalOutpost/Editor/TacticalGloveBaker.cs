using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Outpost.EditorTools
{
    public static class TacticalGloveBaker
    {
        const string MaterialPath = "Assets/TacticalOutpost/Gameplay/Materials/Gloves/FieldGlove.mat";
        internal const string TemplatePath = "Assets/TacticalOutpost/Editor/CombatGlove.asset";

        // CombatGlove is skinned in left-wrist space. The two renderers use different
        // bone orders, so resolve the template's palette for each renderer and side.
        static readonly string[] Palette =
        {
            "Wrist", "Cuff", "ElbowPart1",
            "PinkyFinger1", "PinkyFinger2", "PinkyFinger3",
            "RingFinger1", "RingFinger2", "RingFinger3",
            "MiddleFinger1", "MiddleFinger2", "MiddleFinger3",
            "IndexFinger1", "IndexFinger2", "IndexFinger3",
            "ThumbFinger1", "ThumbFinger2", "ThumbFinger3"
        };

        public static Material Bake(SkinnedMeshRenderer skin, out bool[] covered)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!material) throw new InvalidOperationException("Missing glove material at " + MaterialPath);
            var bones = skin.bones;
            var uv = skin.sharedMesh.uv;
            var weights = skin.sharedMesh.boneWeights;
            covered = new bool[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                string name = bones[weights[i].boneIndex0].name;
                // The source UV islands split at the cuff. Keep the sleeve ring intact.
                covered[i] = uv[i].x < .6f && (name.StartsWith("Wrist") ||
                    name.Contains("Finger") || name.StartsWith("Elbow"));
            }
            return material;
        }

        internal static void Fit(SkinnedMeshRenderer renderer)
        {
            var glove = AssetDatabase.LoadAssetAtPath<Mesh>(TemplatePath);
            if (!glove) throw new InvalidOperationException("Missing fitted glove at " + TemplatePath);
            var mesh = renderer.sharedMesh;
            var bones = renderer.bones;
            var binds = mesh.bindposes;
            var skin = mesh.GetTriangles(0);
            // Reference surface: the bare Insurgent hand plus the forearm skin under the glove cuff (already spread over
            // wrist, cuff and twist bones), so the long cuff bends like the forearm instead of riding rigidly on the palm.
            var bareWeights = mesh.boneWeights;
            var reference = new List<int>(mesh.GetTriangles(1));
            for (int k = 0; k < skin.Length; k += 3)
            {
                string bn = bones[bareWeights[skin[k]].boneIndex0].name;
                if (bn.StartsWith("Wrist_") || bn.StartsWith("Cuff_") || bn.StartsWith("Elbow")) { reference.Add(skin[k]); reference.Add(skin[k + 1]); reference.Add(skin[k + 2]); }
            }
            var bareHand = reference.ToArray();
            var bareGroup = new string[bareHand.Length / 3];
            for (int k = 0; k < bareHand.Length; k += 3)
            {
                string bn = bones[bareWeights[bareHand[k]].boneIndex0].name;
                bareGroup[k / 3] = bn.Substring(bn.Length - 1) + Group(bn);
            }
            var hands = new List<int>();
            var ids = new Dictionary<int, int>();
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var texcoords = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var vertices = mesh.vertices;
            var ns = mesh.normals;
            var ts = mesh.tangents;
            var uv = mesh.uv;
            var ws = mesh.boneWeights;
            // Strip the original fingers completely, including unused vertices.
            for (int i = 0; i < skin.Length; ++i)
            {
                int index = skin[i];
                if (!ids.TryGetValue(index, out int id))
                {
                    ids[index] = id = positions.Count;
                    positions.Add(vertices[index]);
                    normals.Add(ns[index]);
                    tangents.Add(ts[index]);
                    texcoords.Add(uv[index]);
                    weights.Add(ws[index]);
                }
                skin[i] = id;
            }

            var handVertices = vertices; var handWeights = ws;
            vertices = glove.vertices;
            ns = glove.normals;
            ts = glove.tangents;
            uv = glove.uv;
            ws = glove.boneWeights;
            var indices = glove.triangles;
            Append("L", 1);
            Append("R", -1);

            mesh.Clear(false);
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, texcoords);
            mesh.bindposes = binds;
            mesh.boneWeights = weights.ToArray();
            mesh.subMeshCount = 2;
            mesh.SetTriangles(skin, 0);
            mesh.SetTriangles(hands, 1);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);

            void Append(string side, int sign)
            {
                var map = Array.ConvertAll(Palette, name =>
                {
                    string key = name + "_" + side;
                    int id = Array.FindIndex(bones, bone => bone && bone.name == key);
                    if (id < 0) throw new InvalidOperationException("Missing glove joint " + key);
                    return id;
                });
                // All three local wrist axes are reversed on the mirrored arm.
                var wrist = binds[map[0]].inverse;
                int start = positions.Count;
                for (int i = 0; i < vertices.Length; ++i)
                {
                    positions.Add(wrist.MultiplyPoint3x4(vertices[i] * sign));
                    normals.Add(wrist.MultiplyVector(ns[i] * sign).normalized);
                    Vector3 tangent = wrist.MultiplyVector((Vector3)ts[i] * sign).normalized;
                    tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, ts[i].w * sign));
                    texcoords.Add(uv[i]);
                    weights.Add(Transfer(positions[positions.Count - 1], Group(Palette[ws[i].boneIndex0]), side));
                }
                SmoothWebs(start);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    hands.Add(start + indices[i]);
                    hands.Add(start + indices[i + (sign > 0 ? 1 : 2)]);
                    hands.Add(start + indices[i + (sign > 0 ? 2 : 1)]);
                }
            }

            // Where two fingers meet, the glove has a web the bare hand does not: one finger straight and the next one
            // curled tears that web apart. Blend weights across the web (and two rings around it) so it stretches evenly.
            void SmoothWebs(int start)
            {
                int n = vertices.Length;
                var weld = new int[n]; var seen = new Dictionary<Vector3, int>();
                for (int i = 0; i < n; i++) { if (!seen.TryGetValue(vertices[i], out int w)) seen[vertices[i]] = w = i; weld[i] = w; }
                var next = new List<int>[n];
                for (int i = 0; i < n; i++) next[i] = new List<int>();
                for (int i = 0; i < indices.Length; i += 3)
                    for (int e = 0; e < 3; e++) { int x = weld[indices[i + e]], y = weld[indices[i + (e + 1) % 3]]; if (x != y) { next[x].Add(y); next[y].Add(x); } }
                string Finger(int i) { var w = weights[start + i]; string g = Group(bones[w.boneIndex0].name); return g; }
                var zone = new bool[n];
                for (int i = 0; i < n; i++) if (weld[i] == i && Finger(i) != "Palm") foreach (int j in next[i]) if (Finger(j) != "Palm" && Finger(j) != Finger(i)) zone[i] = true;
                for (int ring = 0; ring < 2; ring++) { var grow = (bool[])zone.Clone(); for (int i = 0; i < n; i++) if (zone[i]) foreach (int j in next[i]) grow[j] = true; zone = grow; }
                var mix = new Dictionary<int, float>[n];
                for (int i = 0; i < n; i++) if (weld[i] == i) { var w = weights[start + i]; var d = new Dictionary<int, float>(); void P(int b, float x) { if (x > 0) d[b] = (d.TryGetValue(b, out var o) ? o : 0) + x; } P(w.boneIndex0, w.weight0); P(w.boneIndex1, w.weight1); P(w.boneIndex2, w.weight2); P(w.boneIndex3, w.weight3); mix[i] = d; }
                for (int it = 0; it < 8; it++)
                {
                    var nextMix = (Dictionary<int, float>[])mix.Clone();
                    for (int i = 0; i < n; i++)
                    {
                        if (!zone[i] || weld[i] != i || next[i].Count == 0) continue;
                        var d = new Dictionary<int, float>();
                        foreach (var kv in mix[i]) d[kv.Key] = kv.Value * .5f;
                        float share = .5f / next[i].Count;
                        foreach (int j in next[i]) foreach (var kv in mix[j]) d[kv.Key] = (d.TryGetValue(kv.Key, out var o) ? o : 0) + kv.Value * share;
                        nextMix[i] = d;
                    }
                    mix = nextMix;
                }
                for (int i = 0; i < n; i++)
                {
                    if (!zone[weld[i]]) continue;
                    var top = new List<KeyValuePair<int, float>>(mix[weld[i]]); top.Sort((x, y) => y.Value.CompareTo(x.Value));
                    while (top.Count < 4) top.Add(new KeyValuePair<int, float>(top[0].Key, 0));
                    float total = top[0].Value + top[1].Value + top[2].Value + top[3].Value;
                    weights[start + i] = new BoneWeight
                    {
                        boneIndex0 = top[0].Key, weight0 = top[0].Value / total, boneIndex1 = top[1].Key, weight1 = top[1].Value / total,
                        boneIndex2 = top[2].Key, weight2 = top[2].Value / total, boneIndex3 = top[3].Key, weight3 = top[3].Value / total
                    };
                }
            }

            // Weights of the closest point on the bare hand surface, searched only on the same finger (or the palm),
            // so the glove bends exactly like the hand the poses were authored for, cuff and wrist twist included.
            BoneWeight Transfer(Vector3 p, string group, string side)
            {
                float best = float.MaxValue; int ta = 0, tb = 0, tc = 0; Vector3 bary = Vector3.zero;
                for (int k = 0; k < bareHand.Length; k += 3)
                {
                    int a = bareHand[k], b = bareHand[k + 1], c = bareHand[k + 2];
                    string g = bareGroup[k / 3];
                    if (g[0] != side[0]) continue;
                    g = g.Substring(1);
                    if (g != group && group != "Palm" && g != "Palm") continue;
                    var q = Closest(p, handVertices[a], handVertices[b], handVertices[c], out var uvw);
                    float d = (q - p).sqrMagnitude;
                    if (group != "Palm" && g != group) d *= 4;                    // a finger may borrow palm weights only near its base
                    if (d < best) { best = d; ta = a; tb = b; tc = c; bary = uvw; }
                }
                if (best == float.MaxValue) throw new InvalidOperationException("No bare hand surface for glove group " + group + "_" + side);
                var sum = new Dictionary<int, float>();
                void Add(BoneWeight w, float f)
                {
                    void One(int i, float x) { if (x <= 0) return; sum[i] = (sum.TryGetValue(i, out var o) ? o : 0) + x * f; }
                    One(w.boneIndex0, w.weight0); One(w.boneIndex1, w.weight1); One(w.boneIndex2, w.weight2); One(w.boneIndex3, w.weight3);
                }
                Add(handWeights[ta], bary.x); Add(handWeights[tb], bary.y); Add(handWeights[tc], bary.z);
                var top = new List<KeyValuePair<int, float>>(sum); top.Sort((x, y) => y.Value.CompareTo(x.Value));
                while (top.Count < 4) top.Add(new KeyValuePair<int, float>(top[0].Key, 0));
                float total = top[0].Value + top[1].Value + top[2].Value + top[3].Value;
                return new BoneWeight
                {
                    boneIndex0 = top[0].Key, weight0 = top[0].Value / total, boneIndex1 = top[1].Key, weight1 = top[1].Value / total,
                    boneIndex2 = top[2].Key, weight2 = top[2].Value / total, boneIndex3 = top[3].Key, weight3 = top[3].Value / total
                };
            }
        }

        static string Group(string bone)
        {
            int f = bone.IndexOf("Finger", StringComparison.Ordinal);
            return f > 0 ? bone.Substring(0, f) : "Palm";
        }

        // Closest point on triangle abc (Ericson, Real-Time Collision Detection 5.1.5), with its barycentric weights.
        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 uvw)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) { uvw = new Vector3(1, 0, 0); return a; }
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) { uvw = new Vector3(0, 1, 0); return b; }
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) { float v = d1 / (d1 - d3); uvw = new Vector3(1 - v, v, 0); return a + v * ab; }
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) { uvw = new Vector3(0, 0, 1); return c; }
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) { float w = d2 / (d2 - d6); uvw = new Vector3(1 - w, 0, w); return a + w * ac; }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { float w = (d4 - d3) / ((d4 - d3) + (d5 - d6)); uvw = new Vector3(0, 1 - w, w); return b + w * (c - b); }
            float denom = 1 / (va + vb + vc); float vv = vb * denom, ww = vc * denom;
            uvw = new Vector3(1 - vv - ww, vv, ww); return a + ab * vv + ac * ww;
        }
    }
}
