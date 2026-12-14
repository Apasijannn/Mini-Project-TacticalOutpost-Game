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
        const float MaxElbowStep = .05f;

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
                if (weapon.kind == WeaponKind.Rifle)
                    CheckInspect(stage, i, left, viewLeft);
            }
        }

        // A locked grip can still fold the wrist when the hands cross the chest.
        static void CheckInspect(CharacterTurntableCapture.TurntableStage stage, int index, Hand world, Hand view)
        {
            stage.ApplyPose(index, false);
            world.CheckSupportShape();
            view.CheckSupportShape();
            var weapon = stage.weapons[index];
            var clip = Resources.Load<AnimationClip>("Character/Operator/RifleInspect");
            if (!clip) throw new InvalidOperationException("Missing rifle inspect animation.");

            var tracks = new GameObject("Inspect Preview");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(tracks, stage.scene);
            var motion = new GameObject("WeaponMotion").transform;
            motion.SetParent(tracks.transform, false);
            float peak = 0f, thumbPeak = 0f, drift = 0f, roll = 0f;
            for (int frame = 0; frame <= 100; frame++)
            {
                clip.SampleAnimation(tracks, clip.length * (frame / 100f));
                weapon.transform.SetLocalPositionAndRotation(weapon.hipPosition + motion.localPosition,
                    motion.localRotation * Quaternion.Euler(weapon.hipEuler));
                stage.body.Pose(0f);
                world.Sample(frame == 0, ref drift, ref roll);
                view.Sample(frame == 0, ref drift, ref roll);
                peak = Mathf.Max(peak, Mathf.Max(world.WristBend, view.WristBend));
                thumbPeak = Mathf.Max(thumbPeak, view.ProjectedThumbBend(stage.body.cameraTransform));
                if (!(peak <= 45f && thumbPeak <= 40f && drift <= MaxDrift && roll <= MaxRollStep))
                    throw new InvalidOperationException($"Inspect {frame}%: wrist bend {peak:F1} degrees, " +
                        $"visible thumb bend {thumbPeak:F1} degrees, drift {drift * 1000:F3} mm, roll step {roll:F1} degrees");
            }
            Debug.Log($"[GRIP] Inspect camera + world: peak support wrist bend {peak:F1} degrees, " +
                $"peak projected thumb bend {thumbPeak:F1} degrees");
        }

        sealed class Hand
        {
            readonly Transform grip, twist, elbow, wrist, knuckle;
            readonly Transform[] joints;
            readonly Vector3[] neutral;
            Quaternion lastRoll;
            Vector3 lastElbow;

            public float WristBend => Vector3.Angle(wrist.position - elbow.position, knuckle.position - wrist.position);

            public Hand(Transform body, string side, Transform grip)
            {
                this.grip = grip;
                Transform Joint(string name) => InsurgentRig.FindDeep(body, name + "_" + side);
                twist = Joint("ElbowPart1");
                elbow = Joint("Elbow");
                wrist = Joint("Wrist");
                knuckle = Joint("MiddleFinger1");
                var thumbTip = Joint("ThumbFinger4");
                CheckArc(thumbTip);
                joints = new[] { wrist, Joint("IndexFinger4"), Joint("MiddleFinger4"),
                    Joint("RingFinger4"), Joint("PinkyFinger4"), thumbTip };
                neutral = new Vector3[joints.Length];
                for (int i = 0; i < joints.Length; i++)
                    neutral[i] = grip.InverseTransformPoint(joints[i].position);
            }

            public void CheckSupportShape()
            {
                for (int i = 1; i < joints.Length - 1; ++i)
                    CheckArc(joints[i], requireCurl: true);

                var tip = joints[joints.Length - 1];
                var distal = tip.parent;
                var thumbMiddle = distal.parent;
                var thumbBase = thumbMiddle.parent;
                // Test the bend relative to a straight continuation, not just the tip position.
                Vector3 curl = Vector3.ProjectOnPlane(tip.position - distal.position, distal.position - thumbMiddle.position);
                if (Vector3.Dot(curl, grip.right) <= 0f)
                    throw new InvalidOperationException("Left thumb tip must curl inward toward the rifle.");
                float bend = Vector3.Angle(thumbBase.position - wrist.position, thumbMiddle.position - thumbBase.position);
                if (bend > 45f)
                    throw new InvalidOperationException($"Support thumb folds {bend:F1} degrees at the wrist.");
            }

            // Foreshortening can turn a valid 3D curl into a sharp corner in the FPS view.
            public float ProjectedThumbBend(Transform camera)
            {
                Vector2 Project(Transform joint)
                {
                    Vector3 p = camera.InverseTransformPoint(joint.position);
                    return new Vector2(p.x, p.y) / p.z;
                }

                var tip = joints[joints.Length - 1];
                Vector2 distal = Project(tip.parent);
                Vector2 middle = Project(tip.parent.parent);
                Vector2 segment = distal - middle;
                return Mathf.Max(Vector2.Angle(middle - Project(tip.parent.parent.parent), segment),
                    Vector2.Angle(segment, Project(tip) - distal));
            }

            // A stable tip can hide a straight finger or an S-bend. Measure the
            // actual chain rather than assuming a finger length or Euler sign.
            static void CheckArc(Transform tip, bool requireCurl = false)
            {
                var distal = tip.parent;
                var middle = distal.parent;
                Vector3 a = middle.position - middle.parent.position;
                Vector3 b = distal.position - middle.position;
                Vector3 c = tip.position - distal.position;
                if (requireCurl && Vector3.Distance(middle.parent.position, tip.position) > .95f * (a.magnitude + b.magnitude + c.magnitude))
                    throw new InvalidOperationException($"{tip.name}: support finger is fully extended.");
                // Nearly straight joints have no reliable bend plane.
                if (Vector3.Angle(a, b) > 5f && Vector3.Angle(b, c) > 5f &&
                    Vector3.Dot(Vector3.Cross(a, b), Vector3.Cross(b, c)) < 0f)
                    throw new InvalidOperationException($"{tip.name}: tip bends against the middle joint.");
            }

            public void Sample(bool first, ref float drift, ref float roll)
            {
                // The elbow can flip to the other side of the IK plane even with a locked wrist.
                if (!first)
                {
                    float step = Vector3.Distance(lastElbow, elbow.position);
                    if (step > MaxElbowStep)
                        throw new InvalidOperationException($"{elbow.name} jumped {step * 1000:F1} mm in a single sample.");
                    roll = Mathf.Max(roll, Quaternion.Angle(lastRoll, twist.localRotation));
                }
                lastElbow = elbow.position;
                lastRoll = twist.localRotation;
                for (int i = 0; i < joints.Length; ++i)
                    drift = Mathf.Max(drift, Vector3.Distance(neutral[i], grip.InverseTransformPoint(joints[i].position)));
            }
        }
    }
}
