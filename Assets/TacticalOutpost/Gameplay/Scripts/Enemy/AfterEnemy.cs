using UnityEngine;

namespace Outpost.Enemy
{
    internal sealed class AfterEnemy
    {
        readonly AfterRig rig;
        readonly Transform root, chest, hips, head;
        readonly CapsuleCollider capsule;
        readonly SphereCollider skull;
        readonly Vector3 initialCenter;
        readonly float initialHeight, walkSpeed, runSpeed;
        readonly int walk, walkEnd, run, runEnd;
        float phase, brake, actionStart, actionRate;
        bool moving, attacking, running;
        internal bool Throws => rig.Throws;

        internal static AfterEnemy Create(EnemyBrain brain, EnemyHealth health)
        {
            string id = brain.config.name.Split(' ')[0].Replace("(Clone)", "");
            if (id == "boss_v1") id = "Boss_Mutant_V1";
            return id switch {
                "Zombie_Walker" => new AfterEnemy(brain, health, id, 2, 13, 39, 98, 147, 186),
                "Zombie_Bloater" => new AfterEnemy(brain, health, id, 6, 17, 50, 83, 160, 182),
                "Zombie_Skinless" => new AfterEnemy(brain, health, id, 3, 8, 46, 95, 129, 175),
                "Zombie_Female" => new AfterEnemy(brain, health, id, 3, 18, 57, 77, 136, 150),
                "Zombie_Ghoul" => new AfterEnemy(brain, health, id, 3, 14, 21, 69, 135, 182),
                "Boss_Mutant_V1" => new AfterEnemy(brain, health, id, 4, 15, 44, 90, 126, 164),
                _ => null
            };
        }

        AfterEnemy(EnemyBrain brain, EnemyHealth health, string id, int pelvis, int ribcage, int w, int we, int r, int re)
        {
            root = brain.transform;
            rig = AfterRig.Bind(id, root, root);
            if (rig == null)
            {
                Debug.LogWarning("Missing After animation for " + id, brain);
                return;
            }
            // Use the same shape throughout locomotion, attack, stagger and death.
            // The adapted boss prefab already carries the wave scale on Model.
            if (id == "Boss_Mutant_V1")
                rig.SetModelRatio(Vector3.one * (rig.Bone(1).localScale.y / 1.35f), true);
            else if (id == "Zombie_Bloater")
                rig.SetModelRatio(new Vector3(.96f, 1.19f, .96f), false);
            else if (id == "Zombie_Ghoul")
                rig.SetModelRatio(Vector3.one * 1.1f, false);
            hips = rig.Bone(pelvis);
            chest = rig.Bone(ribcage);
            head = health.headBone;
            walk = w; walkEnd = we; run = r; runEnd = re;
            walkSpeed = brain.config.walkSpeed;
            runSpeed = brain.config.runSpeed;
            capsule = brain.GetComponent<CapsuleCollider>();
            initialCenter = capsule.center;
            initialHeight = capsule.height;
            if (head)
            {
                skull = brain.gameObject.AddComponent<SphereCollider>();
                skull.radius = .155f * brain.config.visualScale;
                skull.enabled = false;
            }
        }

        internal bool Valid => rig != null;
        internal void Reset()
        {
            rig.Restore();
            capsule.height = initialHeight;
            capsule.center = initialCenter;
            if (skull) skull.enabled = false;
            moving = attacking = false;
            brake = 0;
        }

        internal float Attack(float rate)
        {
            actionStart = Time.time;
            actionRate = rate;
            attacking = true;
            moving = false;
            brake = 0;
            return ((Throws ? 260 : 247) - 219) / (30f * rate);
        }

        internal Vector3 Release => rig.Rock(260);

        internal void Tick(float speed, RockProjectile rock, float dt)
        {
            float frame = 219 + (Time.time - actionStart) * 30 * actionRate;
            if (attacking && (frame >= 309 || (frame >= 267 && speed > .15f))) attacking = false;
            if (attacking)
            {
                rig.Sample(frame, 4, dt);
                if (rock) rock.Follow(rig.Rock(Mathf.Min(260, frame)), Mathf.SmoothStep(0, 1, (frame - 228) / 7));
            }
            else if (speed > .1f)
            {
                if (!moving) phase = 0;
                moving = true;
                brake = 0;
                running = speed > Mathf.Lerp(walkSpeed, runSpeed, running ? .36f : .57f);
                int first = running ? run : walk;
                int count = (running ? runEnd : walkEnd) - first;
                float rate = speed / (Mathf.Max(.01f, root.lossyScale.y * rig.StrideScale) * (running ? runSpeed : walkSpeed));
                phase = Mathf.Repeat(phase + dt * 30 * rate / count, 1);
                rig.Sample(first + phase * count, running ? 2 : 1, dt);
            }
            else
            {
                if (moving) brake = 198;
                moving = false;
                if (brake > 0) brake = Mathf.Min(218, brake + dt * 30);
                rig.Sample(brake > 0 ? brake : 1, 3, dt);
            }
            // Keep the NavMesh footprint stable. Only the damage volumes follow the pose.
            var torso = root.InverseTransformPoint(chest.position);
            var centre = Vector3.Lerp(root.InverseTransformPoint(hips.position), torso, .45f);
            capsule.height = Mathf.Max(2 * capsule.radius, torso.y + capsule.radius * .74f);
            capsule.center = new Vector3(centre.x, capsule.height * .5f, centre.z);
            if (skull)
            {
                skull.center = root.InverseTransformPoint(head.position) + Vector3.up * skull.radius * .62f;
                skull.enabled = true;
            }
        }
    }
}
