using System;
using System.Collections.Generic;
using UnityEngine;

namespace Outpost.EditorTools
{
    // Both the view arms and the world body are cut from this same bind-pose surface.
    internal static class ThumbPadBaker
    {
        const float Radius = .022f; // Stops inside the glove, before the cuff seam.
        const float Fullness = .0025f;

        internal static void Refine(Mesh mesh, Transform[] bones, List<int> glove,
            ref Vector3[] vertices, ref BoneWeight[] weights)
        {
            var bind = mesh.bindposes;
            int left = Array.FindIndex(bones, b => b.name == "ThumbFinger1_L");
            int right = Array.FindIndex(bones, b => b.name == "ThumbFinger1_R");
            int leftWrist = Array.IndexOf(bones, bones[left].parent);
            int rightWrist = Array.IndexOf(bones, bones[right].parent);
            int leftCuff = Array.FindIndex(bones, b => b.name == "Cuff_L");
            int rightCuff = Array.FindIndex(bones, b => b.name == "Cuff_R");
            Vector3 l = bind[left].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 r = bind[right].inverse.MultiplyPoint3x4(Vector3.zero);
            var edges = Split(glove, vertices, l, r);
            int originalCount = vertices.Length;
            int count = originalCount + edges.Count;
            Span<float> mix = stackalloc float[bones.Length];
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var uv = mesh.uv;
            Array.Resize(ref vertices, count);
            Array.Resize(ref weights, count);
            Array.Resize(ref normals, count);
            Array.Resize(ref tangents, count);
            Array.Resize(ref uv, count);

            foreach (var edge in edges)
            {
                var (a, b) = edge.Key;
                int m = edge.Value;
                // Cubic midpoint from the two tangent planes, not a flat chord.
                Vector3 d = vertices[b] - vertices[a];
                vertices[m] = (vertices[a] + vertices[b]) * .5f +
                    (Vector3.Project(d, normals[b]) - Vector3.Project(d, normals[a])) * .125f;
                normals[m] = (normals[a] + normals[b]).normalized;
                tangents[m] = (tangents[a] + tangents[b]) * .5f;
                uv[m] = (uv[a] + uv[b]) * .5f;
                mix.Clear();
                Accumulate(mix, weights[a]);
                Accumulate(mix, weights[b]);
                weights[m] = Pack(mix);
            }

            for (int i = 0; i < count; ++i)
            {
                Vector3 offset = vertices[i] - l;
                bool isLeft = offset.sqrMagnitude < Radius * Radius;
                if (!isLeft) offset = vertices[i] - r;
                float falloff = 1f - offset.sqrMagnitude / (Radius * Radius);
                if (falloff <= 0f && i < originalCount) continue;
                Vector3 n = normals[i];
                if (falloff > 0f)
                {
                    int thumb = isLeft ? left : right;
                    int wrist = isLeft ? leftWrist : rightWrist;
                    Vector3 local = bind[thumb].MultiplyVector(offset) * (isLeft ? 1f : -1f);
                    float share = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.018f, .022f, local.x));
                    mix.Clear();
                    Accumulate(mix, weights[i]);
                    float total = mix[wrist] + mix[thumb];
                    mix[thumb] = Mathf.Lerp(mix[thumb], total * share, falloff);
                    mix[wrist] = total - mix[thumb];

                    // Carry the cuff's twist into the outer heel, fading to zero on the palm.
                    // Pack normalizes the sum, so this blends the whole mix toward the cuff.
                    float outer = Mathf.InverseLerp(.016f, -.003f, local.z);
                    float support = .55f * outer * falloff * (1f - share);
                    mix[isLeft ? leftCuff : rightCuff] += support / (1f - support);
                    weights[i] = Pack(mix);
                    // A rounded pad with zero slope at the boundary. Tilt the normal
                    // by the height gradient so the fabric follows the new contour.
                    vertices[i] += n * (Fullness * falloff * falloff);
                    float slope = 4f * Fullness * falloff / (Radius * Radius);
                    normals[i] = (n + Vector3.ProjectOnPlane(offset, n) * slope).normalized;
                }
                Vector3 tangent = Vector3.ProjectOnPlane(tangents[i], normals[i]).normalized;
                tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w);
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uv;
        }

        // Split an edge iff either end is on a pad. Adjacent faces agree on the
        // midpoint, while vertices duplicated for UV islands retain their own UVs.
        static Dictionary<(int, int), int> Split(List<int> faces, Vector3[] vertices, Vector3 left, Vector3 right)
        {
            var edges = new Dictionary<(int, int), int>();
            bool OnPad(int i) => (vertices[i] - left).sqrMagnitude < Radius * Radius ||
                                 (vertices[i] - right).sqrMagnitude < Radius * Radius;
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!edges.TryGetValue(key, out int id)) edges.Add(key, id = vertices.Length + edges.Count);
                return id;
            }
            void Add(int a, int b, int c) { faces.Add(a); faces.Add(b); faces.Add(c); }
            for (int i = 0, end = faces.Count; i < end; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                if (!OnPad(a))
                {
                    if (OnPad(b)) (a, b, c) = (b, c, a);
                    else if (OnPad(c)) (a, b, c) = (c, a, b);
                    else continue;
                }
                int ab = Mid(a, b), ca = Mid(c, a);
                faces[i] = a; faces[i + 1] = ab; faces[i + 2] = ca;
                if (OnPad(b) || OnPad(c))
                {
                    int bc = Mid(b, c);
                    Add(ab, b, bc); Add(ca, bc, c); Add(ab, bc, ca);
                }
                else { Add(ab, b, c); Add(ab, c, ca); }
            }
            return edges;
        }

        // Slots change between rings. Merge by bone, then normalize the strongest four.
        static void Accumulate(Span<float> mix, BoneWeight w)
        {
            mix[w.boneIndex0] += w.weight0; mix[w.boneIndex1] += w.weight1;
            mix[w.boneIndex2] += w.weight2; mix[w.boneIndex3] += w.weight3;
        }

        static BoneWeight Pack(ReadOnlySpan<float> mix)
        {
            BoneWeight w = default;
            for (int i = 0; i < mix.Length; ++i)
                if (mix[i] > w.weight3) WristSkinning.Insert(ref w, i, mix[i]);
            float sum = w.weight0 + w.weight1 + w.weight2 + w.weight3;
            w.weight0 /= sum; w.weight1 /= sum; w.weight2 /= sum; w.weight3 /= sum;
            return w;
        }
    }
}
