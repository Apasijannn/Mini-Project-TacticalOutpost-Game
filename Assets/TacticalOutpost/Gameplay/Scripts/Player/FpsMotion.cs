using UnityEngine;

namespace Outpost.Player
{
    internal sealed class FpsMotion
    {
        readonly MotionSampler sampler;
        readonly AnimationClip idle, walk, sprint, jump, land, aim, equip, holster, inspect;
        float gait, moving, running, airborne, airTime, landingTime, inspectTime, inspectWeight;
        bool wasGrounded;
        public bool Inspecting { get; private set; }
        public float HolsterDuration => holster.length;
        public Vector3 ShoulderOffset { get; private set; }

        public FpsMotion(Transform owner, WeaponKind kind)
        {
            sampler = new MotionSampler(owner);
            idle = MotionSampler.Load(kind, "Idle");
            walk = MotionSampler.Load(kind, "Walk");
            sprint = MotionSampler.Load(kind, "Sprint");
            jump = MotionSampler.Load(kind, "Jump");
            land = MotionSampler.Load(kind, "Land");
            aim = MotionSampler.Load(kind, "Aim");
            equip = MotionSampler.Load(kind, "Equip");
            holster = MotionSampler.Load(kind, "Holster");
            inspect = MotionSampler.Load(kind, "Inspect");
        }

        public void Reset()
        {
            moving = running = airborne = airTime = inspectWeight = 0f;
            wasGrounded = true;
            landingTime = land.length;
            Inspecting = false;
        }

        public void Inspect()
        {
            if (Inspecting) return;
            inspectTime = 0f;
            inspectWeight = 1f;
            Inspecting = true;
        }

        public void CancelInspect() => Inspecting = false;

        public void Sample(FpsController controller, float dt, float ads, float draw, float stow,
            bool reloading, ref Vector3 position, ref Quaternion rotation)
        {
            bool grounded = controller == null || controller.IsGrounded;
            float speed = controller ? controller.ActualHorizontalVelocity.magnitude : 0f;
            bool sprinting = controller && controller.IsSprinting && grounded;
            moving = Mathf.MoveTowards(moving, Mathf.Clamp01(speed / 4.2f), dt * 7f);
            running = Mathf.MoveTowards(running, sprinting && !reloading ? 1f : 0f, dt * 6f);
            gait = Mathf.Repeat(gait + speed * dt * 0.245f, 1f);
            airborne = Mathf.MoveTowards(airborne, grounded ? 0f : 1f, dt * 9f);
            if (!grounded) airTime += dt;
            else if (!wasGrounded)
            {
                if (airTime > 0.11f) landingTime = 0f;
                airTime = 0f;
            }
            wasGrounded = grounded;
            if (Inspecting)
            {
                inspectTime += dt;
                if (inspectTime >= inspect.length || sprinting || !grounded || reloading || stow > 0f) CancelInspect();
            }
            if (!Inspecting) inspectWeight = Mathf.MoveTowards(inspectWeight, 0f, dt * 9f);

            MotionSampler.Pose pose = default;
            float free = (1f - ads) * (1f - stow) * draw * (1f - inspectWeight);
            if (controller && !controller.headBob) free *= .3f;
            float stride = free * (1f - airborne) * moving * (reloading ? 0.24f : 1f);
            sampler.Add(ref pose, idle, Mathf.Repeat(Time.time / idle.length, 1f), free * (1f - moving));
            sampler.Add(ref pose, walk, gait, stride * (1f - running));
            sampler.Add(ref pose, sprint, gait, stride * running);
            sampler.Add(ref pose, jump, Mathf.Clamp01(airTime / jump.length), free * airborne);
            if (landingTime < land.length)
            {
                sampler.Add(ref pose, land, landingTime / land.length, free);
                landingTime += dt;
            }
            if (ads > 0f) sampler.Add(ref pose, aim, ads);
            if (draw < 1f) sampler.Add(ref pose, equip, draw, 1f - stow);
            sampler.Add(ref pose, holster, stow, stow > 0f ? 1f : 0f);
            sampler.Add(ref pose, inspect, Mathf.Min(1f, inspectTime / inspect.length), inspectWeight);
            ShoulderOffset = pose.shoulder;
            position += pose.position;
            rotation = Quaternion.Euler(pose.euler) * rotation;
        }
    }
}
