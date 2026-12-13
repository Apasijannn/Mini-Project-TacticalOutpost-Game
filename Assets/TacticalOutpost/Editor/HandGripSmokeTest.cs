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
                Transform Joint(string name) => InsurgentRig.FindDeep(body, name + "_" + side);
                var thumbTip = Joint("ThumbFinger4");
                CheckThumbArc(thumbTip);
                joints = new[] { Joint("Wrist"), Joint("IndexFinger4"), Joint("MiddleFinger4"),
                    Joint("RingFinger4"), Joint("PinkyFinger4"), thumbTip };
                neutral = new Vector3[joints.Length];
                for (int i = 0; i < joints.Length; i++)
                    neutral[i] = grip.InverseTransformPoint(joints[i].position);
            }

            // A stable fingertip can still hide an S-shaped thumb. Check the posed
            // bones, not Euler signs, so this works on either mirrored hand.
            static void CheckThumbArc(Transform tip)
            {
                var distal = tip.parent;
                var middle = distal.parent;
                Vector3 a = middle.position - middle.parent.position;
                Vector3 b = distal.position - middle.position;
                Vector3 c = tip.position - distal.position;
                // Nearly straight joints have no reliable bend plane.
                if (Vector3.Angle(a, b) > 5f && Vector3.Angle(b, c) > 5f &&
                    Vector3.Dot(Vector3.Cross(a, b), Vector3.Cross(b, c)) < 0f)
                    throw new InvalidOperationException($"{tip.name}: thumb tip bends against the middle joint.");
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
