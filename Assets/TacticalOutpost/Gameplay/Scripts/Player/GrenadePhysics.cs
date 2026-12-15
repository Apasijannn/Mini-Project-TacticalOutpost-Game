using System.Collections.Generic;
using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Shared ballistic launch & collision-aware simulation used identically by
    /// both the trajectory preview and the thrown Rigidbody grenade.
    /// </summary>
    public static class GrenadePhysics
    {
        public const float ColliderRadius = 0.048f;
        public const float Mass = 0.42f;
        public const float LinearDamping = 0.12f;
        public const float AngularDamping = 1.6f;
        public const float BaseThrowSpeed = 16.5f;
        public const float NaturalPitchLiftDeg = 6.5f;
        public const float PlayerVelocityWeight = 0.42f;
        public const float MaxInheritedSpeed = 4.5f;
        public const float SimulationStep = 0.02f;
        public const int MaxSimulationSteps = 175; // 3.5 s flight

        static int solidMask = -1;
        static int occluderMask = -1;

        public static int SolidMask
        {
            get
            {
                if (solidMask < 0)
                    solidMask = ~LayerMask.GetMask("Player", "Marker", "Ignore Raycast", "UI");
                return solidMask;
            }
        }

        public static int OccluderMask
        {
            get
            {
                if (occluderMask < 0)
                    occluderMask = ~LayerMask.GetMask("Player", "Enemy", "Marker", "Ignore Raycast", "UI");
                return occluderMask;
            }
        }

        /// <summary>
        /// Computes anti-clipping spawn position and realistic initial throw velocity.
        /// Aiming higher naturally arcs farther via parabola; aiming lower drops closer.
        /// </summary>
        public static void ComputeLaunch(Camera cam, FpsController controller, out Vector3 spawnPos, out Vector3 velocity)
        {
            Transform camT = cam != null ? cam.transform : controller.transform;
            Vector3 eye = camT.position;
            Vector3 fwd = camT.forward;
            Vector3 right = camT.right;
            Vector3 up = camT.up;

            // Ideal right-hand release point in front-right of camera; pull back if blocked by a wall.
            Vector3 desired = eye + right * 0.15f - up * 0.06f + fwd * 0.42f;
            Vector3 toSpawn = desired - eye;
            float spawnDist = toSpawn.magnitude;
            if (spawnDist > 0.001f && Physics.SphereCast(eye, ColliderRadius, toSpawn / spawnDist, out var block,
                    spawnDist, SolidMask, QueryTriggerInteraction.Ignore))
            {
                spawnPos = eye + (toSpawn / spawnDist) * Mathf.Max(0.05f, block.distance - 0.025f);
            }
            else
            {
                spawnPos = desired;
            }

            // Natural slight upward wrist lift when looking horizontally; tapers smoothly near vertical aim.
            float pitchRad = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f));
            float liftDeg = NaturalPitchLiftDeg * Mathf.Cos(pitchRad);
            Vector3 throwDir = Quaternion.AngleAxis(-liftDeg, right) * fwd;

            Vector3 inherited = Vector3.zero;
            if (controller != null)
            {
                inherited = controller.ActualHorizontalVelocity;
                var cc = controller.GetComponent<CharacterController>();
                if (cc != null) inherited.y = Mathf.Clamp(cc.velocity.y, -2.5f, 4.5f);
                inherited = Vector3.ClampMagnitude(inherited * PlayerVelocityWeight, MaxInheritedSpeed);
            }

            velocity = throwDir.normalized * BaseThrowSpeed + inherited;
        }

        /// <summary>
        /// Steps ballistic motion using SphereCast so the preview stops on the first real
        /// collider (wall, elevated prop/cover, ceiling, enemy, or ground) and never passes through geometry.
        /// </summary>
        public static void SimulateUntilFirstImpact(
            Vector3 startPos,
            Vector3 startVel,
            List<Vector3> outPoints,
            out bool hit,
            out Vector3 hitPoint,
            out Vector3 hitNormal)
        {
            outPoints.Clear();
            outPoints.Add(startPos);

            Vector3 pos = startPos;
            Vector3 vel = startVel;
            Vector3 gravity = Physics.gravity;
            float dragFactor = Mathf.Clamp01(1f - LinearDamping * SimulationStep);

            hit = false;
            hitPoint = startPos;
            hitNormal = Vector3.up;

            for (int i = 0; i < MaxSimulationSteps; i++)
            {
                vel += gravity * SimulationStep;
                vel *= dragFactor;
                Vector3 step = vel * SimulationStep;
                float dist = step.magnitude;
                if (dist > 0.0001f && Physics.SphereCast(pos, ColliderRadius, step / dist, out var rh, dist, SolidMask, QueryTriggerInteraction.Ignore))
                {
                    Vector3 centerAtHit = pos + (step / dist) * rh.distance;
                    outPoints.Add(centerAtHit);
                    hit = true;
                    hitPoint = rh.point;
                    hitNormal = rh.normal;
                    return;
                }

                pos += step;
                outPoints.Add(pos);
            }
        }
    }
}
