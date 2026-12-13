using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Outpost.EditorTools
{
    // Values are relative to the authored rest transforms. Translation in metres, angles in degrees.
    internal sealed class CharacterMotionClip
    {
        internal readonly struct Key
        {
            internal readonly float time;
            internal readonly Vector3 position, euler;
            public Key(float time, Vector3 position, Vector3 euler = default)
            { this.time = time; this.position = position; this.euler = euler; }
        }

        readonly AnimationClip clip;
        readonly float duration;

        internal CharacterMotionClip(string name, float seconds)
        {
            clip = new AnimationClip { name = name, frameRate = 60f };
            duration = seconds;
        }

        public void Track(string path, params Key[] keys)
        {
            var rotations = Array.ConvertAll(keys, k => Quaternion.Euler(k.euler));
            for (int channel = 0; channel < 7; ++channel)
            {
                var curve = new AnimationCurve();
                for (int i = 0; i < keys.Length; ++i)
                {
                    float value = channel < 3 ? keys[i].position[channel] : rotations[i][channel - 3];
                    curve.AddKey(new Keyframe(keys[i].time * duration, value));
                }
                for (int i = 1; i < keys.Length - 1; ++i)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                }
                string property = channel < 3 ? "m_LocalPosition." + "xyz"[channel] : "m_LocalRotation." + "xyzw"[channel - 3];
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
            }
        }

        public void Save(string folder, bool loop)
        {
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            string path = folder + "/" + clip.name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing == null) AssetDatabase.CreateAsset(clip, path);
            else
            {
                EditorUtility.CopySerialized(clip, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(clip);
            }
        }
    }
}
