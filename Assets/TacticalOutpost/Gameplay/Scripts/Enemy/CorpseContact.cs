using System.Collections.Generic;
using UnityEngine;

namespace Outpost.Enemy
{
    // Sample the underside of the rendered death pose. A standing motor capsule
    // has neither the footprint nor the thickness of a prone character.
    internal sealed class CorpseContact
    {
        const int Solid = (1 << 0) | (1 << 10) | (1 << 11) | (1 << 12) | (1 << 13) | (1 << 15);
        readonly Transform root;
        readonly SkinnedMeshRenderer[] skins;
        readonly Quaternion yaw;
        readonly Mesh baked = new Mesh { name = "Death pose contact" };
        readonly List<Vector3> vertices = new();
        readonly Dictionary<Vector2Int, Vector3> sole = new();
        readonly float groundY, size;
        float nextSample;

        internal CorpseContact(Transform root, float scale)
        {
            this.root = root;
            yaw = root.rotation;
            size = scale;
            groundY = root.position.y;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            baked.MarkDynamic();
        }

        internal void Dispose() => Object.Destroy(baked);

        bool Support(Vector3 point, out RaycastHit hit)
        {
            point.y = groundY + Mathf.Min(1.15f, .85f * size);
            return Physics.Raycast(point, Vector3.down, out hit, 3.5f * size, Solid,
                QueryTriggerInteraction.Ignore) && hit.normal.y > .58f;
        }

        internal void Fit(float age, bool final = false)
        {
            if (!final && Time.time < nextSample) return;
            nextSample = Time.time + (age < 1.6f ? .075f : .16f);
            // Follow sloped road panels without inheriting the side of a barrier.
            if (Support(root.position, out var floor))
            {
                var tilt = Quaternion.FromToRotation(Vector3.up, floor.normal);
                root.rotation = Quaternion.RotateTowards(Quaternion.identity, tilt, 30f) * yaw;
            }

            sole.Clear();
            float cells = 9f / size;
            foreach (var skin in skins)
            {
                if (!skin || !skin.enabled || !skin.sharedMesh) continue;
                skin.BakeMesh(baked);
                baked.GetVertices(vertices);
                // BakeMesh already includes the model scale.
                skin.transform.GetPositionAndRotation(out var origin, out var rotation);
                foreach (var v in vertices)
                {
                    var pt = origin + rotation * v;
                    var key = new Vector2Int(Mathf.FloorToInt(pt.x * cells), Mathf.FloorToInt(pt.z * cells));
                    if (!sole.TryGetValue(key, out var lowest) || pt.y < lowest.y) sole[key] = pt;
                }
            }

            float lift = float.NegativeInfinity;
            foreach (var pt in sole.Values)
                if (Support(pt, out var hit)) lift = Mathf.Max(lift, hit.point.y + .006f - pt.y);
            if (float.IsNegativeInfinity(lift)) return;
            // Do not pull the body down during the airborne part of the death clip.
            if (lift < 0 && age < 1.05f) return;
            if (!final) lift = Mathf.Max(lift, -.075f * size);
            root.position += Vector3.up * lift;
        }
    }
}
