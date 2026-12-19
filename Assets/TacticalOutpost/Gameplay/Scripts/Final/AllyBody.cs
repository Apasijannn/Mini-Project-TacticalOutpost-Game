using System.Collections.Generic;
using UnityEngine;
using Outpost.Player;

namespace Outpost.Final
{
    /// <summary>
    /// Visual NPC sekutu dari aset yang sudah ada: clone model Insurgent milik player (FpsBody.body) dan view model AK-47 player.
    /// Memakai solver IK anatomi yang sama dengan FpsBody (InsurgentRig): blading bahu, siku keluar alami,
    /// twist lengan bawah (ElbowPart1), telapak 3D menempel grip/handguard, jari & ibu jari, serta ayunan kaki.
    /// </summary>
    [DefaultExecutionOrder(600)]
    public sealed class AllyBody : MonoBehaviour
    {
        public Transform body, aim, gripRight, gripLeft, muzzle;
        public ParticleSystem muzzleFlash;
        public Light muzzleLight;
        public LineRenderer tracer;
        public bool down;
        internal Vector3 Velocity;
        internal Vector3? RepairPoint;
        internal float ReloadProgress;

        readonly InsurgentRig rig = new InsurgentRig();
        ViperMotion motion;
        ReloadMotion reloadMotion;
        Transform rifle;
        Vector3 riflePosition, lastRepairPoint;
        Quaternion rifleRotation;
        float phase, motionPhase, amp, flashEnd, tracerEnd, repairWeight, fallWeight, recoil;
        bool ready, targeting;
        float sinceShot = 999;
        AfterOperator after;
        internal bool Rising => after != null && after.Rising;
        internal void ReactToHit() => after?.Hit();

        /// <summary>Bangun visual dari player. Mengembalikan false bila model player tidak ditemukan.</summary>
        public bool Build(PlayerHealth player, Color armband)
        {
            var src = player != null ? player.GetComponentInChildren<FpsBody>(true) : null;
            var manager = player != null ? player.GetComponentInChildren<WeaponManager>(true) : null;
            FpsWeapon rifle = null;
            if (manager != null && manager.weapons != null)
                foreach (var w in manager.weapons) if (w != null && w.kind == WeaponKind.Rifle) { rifle = w; break; }
            if (src == null || src.body == null || rifle == null) return false;

            // Kembalikan badan player ke rest pose sesaat sebelum clone agar AllyBody menangkap rest pose murni.
            src.ResetToRestPose();
            // clone di bawah holder non-aktif supaya Awake/OnEnable script player tidak jalan
            var holder = new GameObject("clone holder"); holder.SetActive(false);
            body = Instantiate(src.body.gameObject, holder.transform).transform;
            var gun = Instantiate(rifle.gameObject, holder.transform).transform;
            var cloneMagazine = gun.GetComponent<FpsWeapon>().magazine;
            rifle.ReloadPose?.CopyRestTo(cloneMagazine);
            reloadMotion = new ReloadMotion(gun, cloneMagazine, WeaponKind.Rifle);
            src.Pose(0f);
            Strip(body.gameObject); Strip(gun.gameObject);

            // pastikan skala lengan clone bersih (1.0) kalau FpsBody sumber sempat ter-scale
            foreach (var s in new[] { "L", "R" })
            {
                var sh = InsurgentRig.FindDeep(body, "Shoulder_" + s);
                var wr = InsurgentRig.FindDeep(body, "Wrist_" + s);
                if (sh != null) sh.localScale = Vector3.one;
                if (wr != null) wr.localScale = Vector3.one;
            }

            // geometri sama dengan player: kamera di eyeHeight, badan di bodyOffset, senjata di posisi hip relatif kamera
            aim = new GameObject("Aim").transform;
            aim.SetParent(transform, false); aim.localPosition = new Vector3(0f, src.eyeHeight, -src.bodyOffset.z);
            body.SetParent(transform, false); body.localPosition = Vector3.zero; body.localRotation = Quaternion.identity;
            gun.SetParent(aim, false);
            this.rifle = gun;
            riflePosition = rifle.hipPosition;
            rifleRotation = Quaternion.Euler(rifle.hipEuler);
            gun.SetLocalPositionAndRotation(riflePosition, rifleRotation);
            body.gameObject.SetActive(true);
            gun.gameObject.SetActive(true);

            gripRight = Map(rifle.transform, rifle.gripRight, gun);
            gripLeft = Map(rifle.transform, rifle.gripLeft, gun);
            muzzle = Map(rifle.transform, rifle.muzzle, gun) ?? gun;
            muzzleFlash = rifle.muzzleFlash != null ? Map(rifle.transform, rifle.muzzleFlash.transform, gun)?.GetComponent<ParticleSystem>() : null;
            muzzleLight = rifle.muzzleLight != null ? Map(rifle.transform, rifle.muzzleLight.transform, gun)?.GetComponent<Light>() : null;
            tracer = rifle.tracer != null ? Map(rifle.transform, rifle.tracer.transform, gun)?.GetComponent<LineRenderer>() : null;
            if (tracer != null) { tracer.useWorldSpace = true; tracer.enabled = false; }
            if (muzzleLight != null) muzzleLight.enabled = false;
            if (Application.isPlaying) Destroy(holder); else DestroyImmediate(holder);

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true;
                r.gameObject.layer = 0;
            }
            // pita lengan berwarna supaya sekutu mudah dibedakan dari zombie
            var mpb = new MaterialPropertyBlock();
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = true;
                r.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", Color.Lerp(Color.white, armband, 0.25f)); r.SetPropertyBlock(mpb);
            }

            ready = rig.Init(transform, body, 1.0f);
            if (ready)
            {
                var take = AfterRig.Bind("Viper", transform, body, gun);
                if (take != null) after = new AfterOperator(take, transform, true);
                else
                {
                    motion = new ViperMotion(transform);
                    rig.EnableLocomotion();
                }
                PoseNow(0f);
            }
            return ready;
        }

        static void Strip(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Animator>(true)) DestroyImmediate(c);
        }

        static Transform Map(Transform srcRoot, Transform srcChild, Transform dstRoot)
        {
            if (srcChild == null) return null;
            if (srcChild == srcRoot) return dstRoot;
            var path = new List<string>();
            for (var t = srcChild; t != null && t != srcRoot; t = t.parent) path.Insert(0, t.name);
            return dstRoot.Find(string.Join("/", path.ToArray()));
        }

        /// <summary>Arahkan senjata ke titik dunia (pitch dibatasi).</summary>
        public void AimAt(Vector3 point)
        {
            if (aim == null) return;
            targeting = true;
            Vector3 d = point - aim.position;
            Vector3 local = transform.InverseTransformDirection(d);
            float pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -35f, 35f);
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -25f, 25f);
            aim.localRotation = Quaternion.Slerp(aim.localRotation, Quaternion.Euler(pitch, yaw, 0f), 0.35f);
        }

        public void RelaxAim() { targeting = false; if (aim != null) aim.localRotation = Quaternion.Slerp(aim.localRotation, Quaternion.Euler(12f, 0f, 0f), 0.1f); }

        public void Flash(Vector3 end)
        {
            recoil = 1f;
            sinceShot = 0;
            if (muzzleFlash != null) muzzleFlash.Play(true);
            if (muzzleLight != null) { muzzleLight.enabled = true; flashEnd = Time.time + 0.05f; }
            if (tracer != null && muzzle != null) { tracer.enabled = true; tracer.SetPosition(0, muzzle.position); tracer.SetPosition(1, end); tracerEnd = Time.time + 0.05f; }
        }

        /// <summary>Hitung ulang pose secara sinkron (dipakai LateUpdate dan pratinjau Editor).</summary>
        public void PoseNow(float dt)
        {
            if (!ready) return;
            if (after != null)
            {
                bool showRifle = down || !RepairPoint.HasValue;
                if (rifle.gameObject.activeSelf != showRifle) rifle.gameObject.SetActive(showRifle);
                after.Tick(dt, Velocity, targeting ? 1 : 0, sinceShot, ReloadProgress, down: down,
                    work: RepairPoint.HasValue, aim: targeting ? aim.localRotation : null);
                sinceShot += dt;
                return;
            }
            float speed = Velocity.magnitude;
            amp = dt > 0f ? Mathf.MoveTowards(amp, Mathf.Clamp01(speed / 4.2f), dt * 7f) : 0f;
            phase += speed * dt * 1.55f;
            motionPhase += dt * 1.25f;
            if (phase > 628f) phase -= 628f;
            if (motionPhase > 628f) motionPhase -= 628f;
            float idleWeight = Mathf.Clamp01(1f - amp * 1.4f);

            float blend = dt > 0f ? 1f - Mathf.Exp(-9f * dt) : 1f;
            repairWeight = Mathf.MoveTowards(repairWeight, RepairPoint.HasValue && !down ? 1f : 0f, dt * 5f);
            fallWeight = Mathf.MoveTowards(fallWeight, down ? 1f : 0f, dt * (down ? 2.1f : 3.2f));
            if (RepairPoint.HasValue) lastRepairPoint = RepairPoint.Value;
            recoil = Mathf.MoveTowards(recoil, 0f, dt / 0.18f);
            float fall = Mathf.SmoothStep(0f, 1f, fallWeight);
            // Lay VIPER flat onto the asphalt (-90 deg pitch + subtle organic roll) instead of hovering at -80 deg.
            body.localRotation = Quaternion.Euler(-90f * fall, 0f, 3.5f * fall);

            rig.ResetUpperBody();
            Vector3 facing = aim.localRotation * Vector3.forward;
            float aimPitch = Mathf.Asin(Mathf.Clamp(-facing.y, -1f, 1f)) * Mathf.Rad2Deg;
            float aimYaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            float aimWeight = (1f - repairWeight) * (1f - fall);
            var motionPose = motion.Sample(phase, motionPhase, amp, recoil, repairWeight, fall);
            // Share the turn with the torso so the far hand can stay on its anchor.
            rig.ViewTilt = aimPitch / 85f * aimWeight;
            rig.ApplyTorsoStance(22f * (1f - fall) + aimYaw * 0.65f * aimWeight + motionPose.torsoEuler.y * (1f - fall),
                (aimPitch * 0.18f + 16f + 7f * repairWeight) * (1f - fall) + motionPose.torsoEuler.x * (1f - fall),
                motionPose.torsoEuler.z * (1f - fall));
            Vector3 headDelta = rig.HeadLeanDeltaInBody();
            Vector3 targetPos = new Vector3(0f, -0.052f * idleWeight - headDelta.y * 0.5f - 0.13f * repairWeight, -headDelta.z);
            // Center torso near agent origin and seat back & heels flush on the asphalt.
            Vector3 groundOffset = new Vector3(0f, 0.125f * fall, 0.78f * fall);
            body.localPosition = Vector3.Lerp(body.localPosition, targetPos * (1f - fall) + groundOffset + motionPose.shoulder * (1f - fall), blend);

            Vector3 held = aim.TransformPoint(riflePosition + new Vector3(0f, -0.12f * repairWeight, 0f) + motionPose.position * (1f - fall));
            Quaternion heldRotation = aim.rotation * rifleRotation * Quaternion.Euler(18f * repairWeight, 0f, 0f)
                * Quaternion.Euler(motionPose.euler * (1f - fall));
            if (fall > 0f)
            {
                // Drop the rifle flat onto the asphalt beside VIPER's right side instead of holding it upright in the air.
                float dropT = Mathf.Clamp01(Mathf.Pow(Mathf.InverseLerp(0.08f, 0.82f, fall), 1.55f));
                Vector3 droppedPos = transform.TransformPoint(new Vector3(0.52f, 0.055f, -0.18f));
                Quaternion droppedRot = transform.rotation * Quaternion.Euler(0f, 22f, 88f);
                held = Vector3.Lerp(held, droppedPos, dropT);
                heldRotation = Quaternion.Slerp(heldRotation, droppedRot, dropT);
            }
            reloadMotion.Sample(ReloadProgress, (1f - repairWeight) * (1f - fall), ref held, ref heldRotation);
            rifle.SetPositionAndRotation(held, heldRotation);
            rig.SolveRightArm(gripRight, HandGripPose.RifleRight, aim.TransformPoint(new Vector3(0.2f, -0.28f, 0.34f)));
            Vector3 work = lastRepairPoint;
            if (repairWeight > 0f)
            {
                float pulse = Mathf.Sin(Time.time * 11f);
                work += transform.right * (pulse * 0.045f) + transform.up * (pulse * 0.030f);
            }
            reloadMotion.PoseLeft(rig, gripLeft, aim.TransformPoint(new Vector3(0.05f, -0.2f, 0.55f)),
                work, repairWeight * (1f - fall));
            rig.PoseLegs(phase, amp, 0f, false, Velocity, dt > 0f, 0f);
            if (fall > 0.001f) rig.PoseDowned(fall);
        }

        void Update()
        {
            if (after == null) rig.DriveLocomotion(Velocity, !down && !RepairPoint.HasValue, Time.deltaTime);
        }

        void LateUpdate()
        {
            if (muzzleLight != null && muzzleLight.enabled && Time.time > flashEnd) muzzleLight.enabled = false;
            if (tracer != null && tracer.enabled && Time.time > tracerEnd) tracer.enabled = false;
            if (Time.deltaTime <= 0f) return;
            PoseNow(Time.deltaTime);
        }

        /// <summary>Jarak bahu → grip dibanding panjang lengan (untuk cek di log).</summary>
        public string ReachReport() { return rig.ReachReport(gripLeft, gripRight); }
    }
}
