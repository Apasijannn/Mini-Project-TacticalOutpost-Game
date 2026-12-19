using UnityEngine;

namespace Outpost.Player
{
    // Select one-based Blender frames from actual motor velocity and gameplay events.
    internal sealed class AfterOperator
    {
        enum Action { Ready, Walk, Run, Sprint, Brake, Left, Right, Back, Aim, Reload, Crouch,
            Jump, Land, Grenade, Turn, Repair, Hit, Down, Revive }
        readonly AfterRig rig;
        readonly Transform root;
        readonly bool viper;
        readonly CapsuleCollider capsule;
        Action last;
        float phase, idle, brake, airborne, landing, repair, hurt, fall, turn, lastYaw;
        bool moving, wasDown;

        internal AfterOperator(AfterRig rig, Transform root, bool viper)
        {
            this.rig = rig;
            this.root = root;
            this.viper = viper;
            if (viper) capsule = root.GetComponent<CapsuleCollider>();
            lastYaw = root.eulerAngles.y;
        }

        internal bool Rising => !wasDown && fall > 0 && fall < 711;
        internal void Hit() => hurt = 561;
        internal void Restore() => rig.Restore();

        float Cycle(int first, int length, float speed, float reference, float dt)
        {
            phase = Mathf.Repeat(phase + dt * 30 * speed / (reference * length), 1);
            return first + phase * length;
        }

        float Locomotion(float dt, Vector3 velocity, bool crouch, bool sprint, out Action action)
        {
            var local = root.InverseTransformDirection(velocity);
            float speed = velocity.magnitude;
            if (speed < .12f)
            {
                if (moving) { brake = 201; idle = 0; }
                moving = false;
                if (crouch) { action = Action.Crouch; return 465; }
                if (brake > 0 && brake < 218)
                {
                    action = Action.Brake;
                    return brake = Mathf.Min(218, brake + dt * 30);
                }
                action = Action.Ready;
                idle += dt * 30;
                return 1 + Mathf.PingPong(idle, 23);
            }

            if (!moving) phase = 0;
            moving = true;
            if (crouch)
            {
                action = Action.Crouch;
                return Cycle(460, 20, Mathf.Min(speed, 2.3f), 1.35f, dt);
            }
            if (Mathf.Abs(local.x) > Mathf.Abs(local.z))
            {
                action = local.x < 0 ? Action.Left : Action.Right;
                return Cycle(local.x < 0 ? 233 : 275, 14, Mathf.Min(speed, 2.75f), 1.45f, dt);
            }
            if (local.z < 0)
            {
                action = Action.Back;
                return Cycle(314, 20, Mathf.Min(speed, 2.8f), 1.42f, dt);
            }
            if (sprint || (viper && speed >= 4.1f))
            {
                action = Action.Sprint;
                return viper ? Cycle(160, 18, speed, 4.2f, dt) : Cycle(162, 16, speed, 6.6f, dt);
            }
            if (speed > (last == Action.Run ? 2.4f : 2.85f))
            {
                action = Action.Run;
                return Cycle(110, 18, speed, 4.2f, dt);
            }
            action = Action.Walk;
            return Cycle(49, 26, speed, 1.65f, dt);
        }

        internal void Tick(float dt, Vector3 velocity, float ads, float sinceShot, float reload,
            bool crouch = false, bool sprint = false, bool grounded = true, float grenade = 0,
            bool down = false, bool work = false, Quaternion? aim = null)
        {
            float step = 30 * dt;
            float frame = Locomotion(dt, velocity, crouch, sprint, out Action action);
            float upper = 0, weight = 0, lift = 0;
            float yaw = root.eulerAngles.y;
            float change = Mathf.DeltaAngle(lastYaw, yaw);
            lastYaw = yaw;
            if (viper)
            {
                if (down && !wasDown) { fall = 621; hurt = repair = turn = 0; }
                if (!down && wasDown) fall = 678;
                wasDown = down;
                if (fall > 0)
                {
                    fall = down ? Mathf.Min(677, fall + step) : fall + step;
                    if (fall < 750)
                    {
                        action = down ? Action.Down : Action.Revive;
                        rig.Sample(fall, (int)action, dt);
                        FitCapsule();
                        last = action;
                        return;
                    }
                    fall = 0;
                }
                if (work && repair == 0) repair = 506;
                if (!work && repair > 0 && repair < 547) repair = 547;
                if (repair > 0)
                {
                    repair += step;
                    if (work && repair > 547) repair -= 24;
                    if (repair >= 561) repair = 0;
                }
                if (hurt > 0 && ((hurt += step) >= 621 || reload > 0 || sinceShot < .2f)) hurt = 0;
                if (turn == 0 && !moving && Mathf.Abs(change) > 80 * dt)
                    turn = change < 0 ? 446 : 479;
                if (moving || repair > 0 || hurt > 0) turn = 0;
                if (turn > 0)
                {
                    action = Action.Turn;
                    frame = turn;
                    turn += step;
                    if ((frame < 479 && turn >= 475) || turn >= 505) turn = 0;
                }
            }
            else if (!grounded)
            {
                action = Action.Jump;
                landing = 541;
                airborne = Mathf.Min(540, (airborne == 0 ? 506 : airborne) + step * 1.55f);
                frame = airborne;
                // The motor already supplies the vertical arc.
                float u = Mathf.Clamp01((frame - 519) / 22);
                lift = .385f * 4 * u * (1 - u);
            }
            else if (landing > 0)
            {
                airborne = 0;
                action = Action.Land;
                frame = landing;
                if ((landing += step * 1.6f) >= 564) landing = 0;
            }

            Action overlay = action;
            if (repair > 0) { upper = repair; overlay = Action.Repair; }
            else if (hurt > 0) { upper = hurt; overlay = Action.Hit; }
            else if (grenade > 0) { upper = grenade; overlay = Action.Grenade; }
            else if (reload > 0) { upper = 381 + 64 * reload; overlay = Action.Reload; }
            else if (ads > .01f || sinceShot < .2f)
            {
                upper = sinceShot < .2f ? 357 + sinceShot * 30 : Mathf.Lerp(347, 356, ads);
                overlay = Action.Aim;
            }
            if (upper > 0)
            {
                if (action == Action.Ready || overlay == Action.Repair || (overlay == Action.Hit && !moving))
                    frame = upper;
                else weight = 1;
                action = overlay;
            }
            if (action != Action.Aim) aim = null;
            // A held stance must not keep replaying brake after leaving crouch.
            if (crouch) brake = 0;
            rig.Sample(frame, (int)action, dt, upper, weight, lift, aim);
            if (viper) FitCapsule();
            last = action;
        }

        void FitCapsule()
        {
            if (!capsule) return;
            var head = root.InverseTransformPoint(rig.Bone(21).position);
            var hips = root.InverseTransformPoint(rig.Bone(2).position);
            if (head.y < .68f && fall > 0)
            {
                var heel = root.InverseTransformPoint((rig.Bone(7).position + rig.Bone(14).position) * .5f);
                capsule.direction = 2;
                capsule.radius = .245f;
                capsule.height = Mathf.Abs(head.z - heel.z) + .34f;
                var centre = (head + heel) * .5f;
                centre.y = Mathf.Max(capsule.radius, hips.y);
                capsule.center = centre;
            }
            else
            {
                capsule.direction = 1;
                capsule.radius = .30f;
                capsule.height = Mathf.Max(.6f, head.y + .18f);
                var centre = Vector3.Lerp(hips, head, .45f);
                centre.y = capsule.height * .5f;
                capsule.center = centre;
            }
        }
    }
}
