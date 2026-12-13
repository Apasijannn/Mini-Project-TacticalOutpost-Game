using System;
using UnityEngine;

namespace Outpost.Player
{
    // Sample only authored tracks, never the camera, player controller or gait Animator.
    internal sealed class MotionSampler
    {
        readonly GameObject target;
        readonly Transform torso, item;

        public struct Pose
        {
            public Vector3 shoulder, torsoEuler, position, euler;
        }

        public MotionSampler(Transform owner)
        {
            Transform root = Child(owner, "Pose Tracks");
            target = root.gameObject;
            item = Child(root, "WeaponMotion");
            torso = Child(root, "TorsoMotion");
        }

        // A world prop cloned from an active player can already contain these tracks.
        internal static Transform Child(Transform parent, string name)
        {
            Transform track = parent.Find(name);
            if (track) return track;
            track = new GameObject(name).transform;
            track.SetParent(parent, false);
            return track;
        }

        public static AnimationClip Load(WeaponKind kind, string name) =>
            Load("Character/Operator/" + kind + name);

        public static AnimationClip Load(string path)
        {
            var clip = Resources.Load<AnimationClip>(path);
            if (!clip) throw new InvalidOperationException("Missing character animation: " + path);
            return clip;
        }

        public void Add(ref Pose pose, AnimationClip clip, float time, float weight = 1f)
        {
            if (weight <= 0f) return;
            clip.SampleAnimation(target, time * clip.length);
            pose.position += item.localPosition * weight;
            pose.euler += Signed(item.localEulerAngles) * weight;
            pose.shoulder += torso.localPosition * weight;
            pose.torsoEuler += Signed(torso.localEulerAngles) * weight;
        }

        static Vector3 Signed(Vector3 euler) => new Vector3(
            Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
    }
}
