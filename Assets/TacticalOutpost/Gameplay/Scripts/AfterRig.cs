using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Outpost
{
    // Blender's one-based frame numbers. Each take is shared by every instance of that rig.
    internal sealed class AfterRig
    {
        struct Pose
        {
            public Vector3 p;
            public Quaternion q;
            public static Pose Mix(Pose a, Pose b, float t) => new Pose {
                p = Vector3.LerpUnclamped(a.p, b.p, t), q = Quaternion.SlerpUnclamped(a.q, b.q, t)
            };
        }

        sealed class Track
        {
            public int index, group;
            public string path;
            public Pose[] keys;
            public Pose At(float frame)
            {
                if (keys.Length == 1) return keys[0];
                float f = Mathf.Clamp(frame - 1, 0, keys.Length - 1);
                int i = (int)f;
                return f == i ? keys[i] : Pose.Mix(keys[i], keys[i + 1], f - i);
            }
        }

        sealed class Take
        {
            public Track[] tracks;
            public Vector3[] rock;
            static Vector3 ReadVector(BinaryReader b) => new Vector3(b.ReadSingle(), b.ReadSingle(), b.ReadSingle());

            public Take(TextAsset data)
            {
                using var b = new BinaryReader(new MemoryStream(data.bytes));
                if (b.ReadInt32() != 1) throw new InvalidDataException(data.name);
                int frames = b.ReadInt32();
                tracks = new Track[b.ReadInt32()];
                for (int i = 0; i < tracks.Length; i++)
                {
                    var t = tracks[i] = new Track { index = b.ReadInt32(), group = b.ReadInt32() };
                    t.path = System.Text.Encoding.UTF8.GetString(b.ReadBytes(b.ReadInt32()));
                    t.keys = new Pose[b.ReadBoolean() ? 1 : frames];
                    for (int j = 0; j < t.keys.Length; j++)
                    {
                        t.keys[j].p = ReadVector(b);
                        t.keys[j].q = new Quaternion(b.ReadSingle(), b.ReadSingle(), b.ReadSingle(), b.ReadSingle());
                    }
                }
                if (b.BaseStream.Position < b.BaseStream.Length)
                {
                    rock = new Vector3[frames];
                    for (int i = 0; i < frames; i++) rock[i] = ReadVector(b);
                }
            }
        }

        static readonly Dictionary<string, Take> cache = new();
        readonly Take take;
        readonly Transform[] targets;
        readonly Pose[] rest, previous, start;
        readonly Transform root;
        int state = -1;
        float blend;
        internal bool Throws => take.rock != null;
        internal Transform Bone(int id)
        {
            for (int i = 0; i < targets.Length; i++)
                if (take.tracks[i].index == id) return targets[i];
            return null;
        }

        internal static AfterRig Bind(string id, Transform root, Transform model, Transform rifle = null, Transform frag = null)
        {
            if (!cache.TryGetValue(id, out var take))
            {
                var data = Resources.Load<TextAsset>("After/" + id);
                if (!data) return null;
                cache.Add(id, take = new Take(data));
            }
            var targets = new Transform[take.tracks.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                var t = take.tracks[i];
                var parent = t.group == 0 ? model : t.group == 1 ? rifle : frag;
                if (!parent) continue; // First-person weapons have independent camera-space rigs.
                targets[i] = t.path.Length == 0 ? parent : parent.Find(t.path);
                if (!targets[i])
                {
                    Debug.LogError($"After {id}: missing {t.path}", model);
                    return null;
                }
            }
            var rig = new AfterRig(root, take, targets);
            if (id == "Zombie_Bloater") rig.PrepareBloater();
            return rig;
        }

        // The Bloater prefab stretches Model by (1.25, .97, 1.25). Keeping this
        // above rotating joints shears the limbs. Bake that stretch into skin
        // space once per LOD, preserving the original assets for legacy clips.
        static readonly Dictionary<Mesh, Mesh> normalized = new();
        SkinnedMeshRenderer[] skins;
        Mesh[] original;
        Vector3 stretch;
        Vector3 modelRatio = Vector3.one;
        internal float StrideScale => modelRatio.z;

        internal void SetModelRatio(Vector3 ratio, bool prefabScaled)
        {
            modelRatio = ratio;
            if (prefabScaled) return;
            var model = Bone(1);
            model.localScale = Vector3.Scale(model.localScale, ratio);
            rest[0].p = Vector3.Scale(rest[0].p, ratio);
        }

        void PrepareBloater()
        {
            var model = Bone(1);
            stretch = model.localScale;
            skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            original = new Mesh[skins.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                var src = original[i] = skins[i].sharedMesh;
                if (normalized.TryGetValue(src, out var cached) && cached) continue;
                var mesh = Object.Instantiate(src);
                var binds = mesh.bindposes;
                var toRoot = root.worldToLocalMatrix * skins[i].localToWorldMatrix;
                for (int j = 0; j < binds.Length; j++)
                {
                    var bind = toRoot * binds[j].inverse;
                    var uniform = Matrix4x4.Scale(stretch).inverse * bind;
                    uniform.SetColumn(3, bind.GetColumn(3));
                    binds[j] = uniform.inverse * toRoot;
                }
                mesh.bindposes = binds;
                normalized[src] = mesh;
            }
        }

        void SetSkin(bool baked)
        {
            if (skins == null) return;
            Bone(1).localScale = baked ? modelRatio : Vector3.Scale(stretch, modelRatio);
            for (int i = 0; i < skins.Length; i++)
                skins[i].sharedMesh = baked ? normalized[original[i]] : original[i];
        }

        AfterRig(Transform root, Take take, Transform[] targets)
        {
            this.root = root;
            this.take = take;
            this.targets = targets;
            rest = new Pose[targets.Length];
            start = new Pose[targets.Length];
            previous = new Pose[targets.Length];
            for (int i = 0; i < targets.Length; i++)
                if (targets[i]) targets[i].GetLocalPositionAndRotation(out rest[i].p, out rest[i].q);
        }

        internal void Restore()
        {
            if (state < 0) return;
            SetSkin(false);
            for (int i = 0; i < targets.Length; i++)
                if (targets[i]) targets[i].SetLocalPositionAndRotation(rest[i].p, rest[i].q);
            state = -1;
        }

        internal Vector3 Rock(float frame)
        {
            var f = Mathf.Clamp(frame - 1, 0, take.rock.Length - 1);
            int i = (int)f;
            return root.TransformPoint(Vector3.Scale(modelRatio, Vector3.Lerp(take.rock[i], take.rock[Mathf.CeilToInt(f)], f - i)));
        }

        // A separate upper layer lets the operator reload or aim while the feet keep stepping.
        internal void Sample(float frame, int mode = 0, float dt = 0, float upper = 0, float layer = 0,
            float lift = 0, Quaternion? aim = null)
        {
            bool fresh = state < 0;
            if (state != mode)
            {
                if (state < 0) SetSkin(true);
                blend = state < 0 ? 1 : 0;
                state = mode;
                System.Array.Copy(previous, start, previous.Length);
            }
            blend = Mathf.Min(1, blend + dt * 8);
            float weight = Mathf.SmoothStep(0, 1, blend);
            for (int i = 0; i < targets.Length; i++)
            {
                Transform t = targets[i];
                if (!t) continue;
                var track = take.tracks[i];
                // Nothing else writes the zombie hierarchy until Restore().
                if (!fresh && track.keys.Length == 1 && take.tracks[0].index == 1) continue;
                var pose = track.At(frame);
                if (i == 0 && track.index == 1) pose.p = Vector3.Scale(pose.p, modelRatio);
                if (layer > 0 && track.index >= 17)
                    pose = Pose.Mix(pose, track.At(upper), layer);
                if (track.index == 0 || track.index == 89 || track.index == 105) pose.p.y -= lift;
                if (blend < 1) pose = Pose.Mix(start[i], pose, weight);
                previous[i] = pose;
                if (track.group != 0 && track.path.Length == 0)
                    t.SetPositionAndRotation(root.TransformPoint(pose.p), root.rotation * pose.q);
                else t.SetLocalPositionAndRotation(pose.p, pose.q);
            }
            if (aim.HasValue)
            {
                var spine = Bone(17);
                var gun = Bone(89);
                var delta = root.rotation * aim.Value * Quaternion.Inverse(root.rotation);
                spine.rotation = delta * spine.rotation;
                if (gun) gun.SetPositionAndRotation(spine.position + delta * (gun.position - spine.position), delta * gun.rotation);
            }
        }
    }
}
