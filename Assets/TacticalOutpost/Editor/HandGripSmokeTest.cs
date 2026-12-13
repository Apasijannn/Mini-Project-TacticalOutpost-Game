using System;
using Outpost.Player;
using UnityEditor;
using UnityEngine;

namespace Outpost.EditorTools
{
    /// <summary>Exercise the real player prefab in an isolated preview scene, without saving captures.</summary>
    public static class HandGripSmokeTest
    {
        const string Menu = "Tactical Outpost/Character/Verify Hand Grips";
        const float MaxDrift = 0.002f;
        const float MaxRollStep = 10f;

        [MenuItem(Menu, true)]
        static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Menu)]
        public static void Run()
        {
            using var stage = CharacterTurntableCapture.TurntableStage.Create();
            var body = stage.body;
            int limit = Mathf.RoundToInt(body.controller.maxPitch);
            for (int i = 0; i < stage.weapons.Count; ++i)
            {
                stage.ApplyPose(i, false);
                var weapon = stage.weapons[i];
                var left = new Hand(body.body, "L", weapon.gripLeft);
                var right = new Hand(body.body, "R", weapon.gripRight);
                var viewLeft = new Hand(body.viewArms, "L", weapon.gripLeft);
                var viewRight = new Hand(body.viewArms, "R", weapon.gripRight);
                if (body.viewArms.parent != body.cameraTransform || body.viewArms.IsChildOf(body.body))
                    throw new InvalidOperationException("View arms must use independent camera-space chains.");
                float drift = 0f, roll = 0f;
                for (int ads = 0; ads <= 1; ++ads)
                {
                    if (ads == 1) stage.ApplyPose(i, true);
                    for (int pitch = -limit; pitch <= limit; ++pitch)
                    {
                        body.cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                        body.Pose(0f);
                        left.Sample(pitch == -limit, ref drift, ref roll);
                        right.Sample(pitch == -limit, ref drift, ref roll);
                        viewLeft.Sample(pitch == -limit, ref drift, ref roll);
                        viewRight.Sample(pitch == -limit, ref drift, ref roll);
                        if (!(drift <= MaxDrift && roll <= MaxRollStep))
                            throw new InvalidOperationException($"{weapon.displayName} ADS={ads} pitch={pitch}: " +
                                $"hand drift {drift * 1000:F3} mm, forearm roll step {roll:F1} degrees");
                    }
                }
                Debug.Log($"[GRIP] {weapon.displayName} camera + world hip/ADS: peak wrist/fingertip drift {drift * 1000:F3} mm, " +
                    $"peak forearm roll step {roll:F1} degrees");
            }
        }

        sealed class Hand
        {
            readonly Transform grip, twist;
            readonly Transform[] joints;
            readonly Vector3[] neutral;
            Quaternion lastRoll;

            public Hand(Transform body, string side, Transform grip)
            {
                this.grip = grip;
                twist = InsurgentRig.FindDeep(body, "ElbowPart1_" + side);
                string[] names = { "Wrist", "IndexFinger4", "MiddleFinger4", "RingFinger4", "PinkyFinger4", "ThumbFinger4" };
                joints = new Transform[names.Length];
                neutral = new Vector3[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    joints[i] = InsurgentRig.FindDeep(body, names[i] + "_" + side);
                    neutral[i] = grip.InverseTransformPoint(joints[i].position);
                }
            }

            public void Sample(bool first, ref float drift, ref float roll)
            {
                // A planted hand can still hide an inverted forearm: check both independently.
                if (!first) roll = Mathf.Max(roll, Quaternion.Angle(lastRoll, twist.localRotation));
                lastRoll = twist.localRotation;
                for (int i = 0; i < joints.Length; ++i)
                    drift = Mathf.Max(drift, Vector3.Distance(neutral[i], grip.InverseTransformPoint(joints[i].position)));
            }
        }
    }
}
