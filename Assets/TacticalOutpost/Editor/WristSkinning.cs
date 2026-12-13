using System;
using UnityEngine;

namespace Outpost.EditorTools
{
    internal static class WristSkinning
    {
        // Retain the source topology, including duplicate vertices along the glove UV seam.
        // Position, not UV or vertex order, determines the weights of each cross-section.
        internal static void Bake(SkinnedMeshRenderer renderer, Mesh mesh, Vector3[] positions, BoneWeight[] weights)
        {
            var bones = renderer.bones;
            var binds = mesh.bindposes;
            int count = binds.Length;
            Array.Resize(ref bones, count + 2);
            Array.Resize(ref binds, count + 2);
            Add("L", count);
            Add("R", count + 1);
            mesh.bindposes = binds;
            mesh.boneWeights = weights;
            renderer.bones = bones;

            void Add(string side, int cuff)
            {
                int wrist = Array.FindIndex(bones, b => b && b.name == "Wrist_" + side);
                int twist = Array.FindIndex(bones, b => b && b.name == "ElbowPart1_" + side);
                int elbow = Array.FindIndex(bones, b => b && b.name == "Elbow_" + side);
                int thumb = Array.FindIndex(bones, b => b && b.name == "ThumbFinger1_" + side);
                var hand = bones[wrist];
                string name = "Cuff_" + side;
                var pivot = hand.parent.Find(name);
                if (!pivot)
                {
                    pivot = new GameObject(name).transform;
                    pivot.SetParent(hand.parent, false);
                }
                pivot.SetLocalPositionAndRotation(hand.localPosition, hand.localRotation);
                bones[cuff] = pivot;
                binds[cuff] = binds[wrist];
                Vector3 origin = binds[wrist].inverse.MultiplyPoint3x4(Vector3.zero);
                Vector3 axis = (binds[elbow].inverse.MultiplyPoint3x4(Vector3.zero) - origin).normalized;
                for (int i = 0; i < weights.Length; ++i)
                {
                    var source = weights[i];
                    if (source.boneIndex0 != wrist && source.boneIndex0 != twist) continue;
                    float distance = Vector3.Dot(positions[i] - origin, axis);
                    if (distance <= -.032f || distance >= .086f) continue;
                    float blend = Mathf.InverseLerp(-.032f, -.006f, distance) * Mathf.InverseLerp(.086f, .046f, distance);
                    float handWeight = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(-.034f, .054f, distance));
                    // The original thumb weights extend onto the forearm. Fade them out
                    // before the cuff, but keep the thumb pad and elbow free to deform.
                    int outer = distance < 0f ? thumb : elbow;
                    float outerWeight = Weight(source, outer) * (1f - blend);
                    float wristWeight = Mathf.Lerp(Weight(source, wrist), handWeight * handWeight, blend);
                    float cuffWeight = 2f * handWeight * (1f - handWeight) * blend;
                    var w = new BoneWeight { boneIndex0 = wrist, weight0 = wristWeight };
                    Insert(ref w, cuff, cuffWeight);
                    Insert(ref w, outer, outerWeight);
                    Insert(ref w, twist, Mathf.Max(0f, 1f - wristWeight - cuffWeight - outerWeight));
                    weights[i] = w;
                }
            }
        }

        static float Weight(BoneWeight w, int bone) => w.boneIndex0 == bone ? w.weight0 :
            w.boneIndex1 == bone ? w.weight1 : w.boneIndex2 == bone ? w.weight2 : w.boneIndex3 == bone ? w.weight3 : 0f;

        // Unity expects influences in descending order, including on two-bone quality tiers.
        static void Insert(ref BoneWeight w, int bone, float weight)
        {
            if (weight > w.weight0) { (bone, w.boneIndex0) = (w.boneIndex0, bone); (weight, w.weight0) = (w.weight0, weight); }
            if (weight > w.weight1) { (bone, w.boneIndex1) = (w.boneIndex1, bone); (weight, w.weight1) = (w.weight1, weight); }
            if (weight > w.weight2) { (bone, w.boneIndex2) = (w.boneIndex2, bone); (weight, w.weight2) = (w.weight2, weight); }
            w.boneIndex3 = bone;
            w.weight3 = weight;
        }
    }
}
