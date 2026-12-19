using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Outpost.Audio;

namespace Outpost.Player
{
    /// <summary>
    /// Slot 3 MK2 Frag Grenade equipment:
    /// - Press 3 to equip (holsters current firearm cleanly).
    /// - Hold LMB: left hand grabs & pulls the pin/ring, right hand winds up, thin collision-aware trajectory preview appears.
    /// - Press RMB while holding LMB: cancels throw cleanly (reinserts pin, hides preview, keeps grenade).
    /// - Release LMB: fast overhand whip throw spawns real Rigidbody FragGrenadeProjectile, then auto-returns to firearm.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public sealed class FpsGrenade : MonoBehaviour
    {
        public enum State
        {
            Stowed,
            Equipping,
            Ready,
            PullingPin,
            Aiming,
            Canceling,
            Throwing,
            FollowThrough,
        }

        [Header("Identity & Inventory")]
        public string displayName = "MK2 FRAG";
        public Sprite icon;
        public int startCount = 3;
        public int maxCount = 4;
        public int countPerAmmoPickup = 1;

        [Header("References")]
        public FpsController controller;
        public WeaponManager manager;
        public Transform weaponsParent;
        public GameObject viewModelPrefab;
        public GameObject projectilePrefab;
        public AudioClip blastSound;

        const float EquipDuration = 0.24f;
        const float PullPinDuration = 0.34f;
        const float WindupBlendDuration = 0.22f;
        const float QuickWindupMinDuration = 0.14f;
        const float CancelDuration = 0.24f;
        const float WhipDuration = 0.155f;
        const float FollowThroughDuration = 0.28f;

        public int Count { get; private set; }
        public int MaxCount => maxCount;
        public bool NeedsAmmo => Count < maxCount;
        public State CurrentState => state;
        internal float AfterFrame => state switch
        {
            State.Equipping => Mathf.Lerp(565, 575, stateTimer / EquipDuration),
            State.Ready => Mathf.Lerp(575, 589, stateTimer * 30 / 14),
            State.PullingPin => Mathf.Lerp(589, 601, stateTimer / PullPinDuration),
            State.Aiming => Mathf.Lerp(601, 618, aimBlend),
            State.Canceling => Mathf.Lerp(589, 601, pinPull),
            State.Throwing => Mathf.Lerp(618, 623, stateTimer / WhipDuration),
            State.FollowThrough => Mathf.Lerp(623, 641, stateTimer / FollowThroughDuration),
            _ => 0
        };
        public bool IsActive => state != State.Stowed;
        public bool IsAiming => state == State.PullingPin || state == State.Aiming;
        public bool IsBusyThrowing => state == State.Throwing || state == State.FollowThrough;
        public bool CanSwitchAway => state != State.Throwing && state != State.FollowThrough;

        internal Transform GripRight => gripRight;
        internal Transform GripLeft => gripLeft;
        internal float RightRelease { get; private set; }
        internal float LeftRelease { get; private set; }
        internal bool UseOverhandPose { get; private set; }
        internal bool UsePinPinchPose { get; private set; }
        internal Vector3 ShoulderOffset { get; private set; }
        internal float ChestTwist { get; private set; }
        internal GrenadeTrajectoryPreview Preview => preview;
        internal FragGrenadeProjectile LastThrown { get; private set; }

        public event Action<int> OnCountChanged;
        public event Action<FragGrenadeProjectile> OnThrown;

        State state = State.Stowed;
        float stateTimer;
        float aimBlend;
        float pinPull;
        float walkBob;
        float nextEmptyToast = -10f;
        bool pinPulledAudio;
        bool releaseQueued;
        bool waitLmbReleaseAfterCancel;
        bool holdAimForTest;
        bool inited;

        Transform holder;
        Transform visualRoot;
        Transform pinNode;
        Transform ringNode;
        Transform gripRight;
        Transform gripLeft;
        Vector3 pinRestPos;
        Vector3 ringRestPos;
        Vector3 whipStartPos;
        Quaternion whipStartRot;
        Vector3 whipLeftStartPos;
        Quaternion whipLeftStartRot;
        Vector3 whipShoulderStart;
        float whipTwistStart;

        AudioSource foleySrc;
        GrenadeTrajectoryPreview preview;

        void Awake()
        {
            EnsureInit();
        }

        void OnDestroy()
        {
            preview?.Dispose();
        }

        void EnsureInit()
        {
            if (inited) return;
            inited = true;

            if (controller == null) controller = GetComponentInParent<FpsController>();
            if (manager == null) manager = GetComponentInChildren<WeaponManager>(true);
            if (manager == null) manager = GetComponentInParent<WeaponManager>();
            if (weaponsParent == null)
            {
                if (manager != null) weaponsParent = manager.transform;
                else if (controller != null && controller.playerCamera != null) weaponsParent = controller.playerCamera.transform;
                else weaponsParent = transform;
            }
            if (icon == null) icon = Resources.Load<Sprite>("Final/GrenadeIcon");
            if (viewModelPrefab == null) viewModelPrefab = Resources.Load<GameObject>("Final/FragGrenadeView");
            if (projectilePrefab == null) projectilePrefab = Resources.Load<GameObject>("Final/FragGrenadeProjectile");

            Count = Mathf.Clamp(startCount, 0, maxCount);

            foleySrc = gameObject.AddComponent<AudioSource>();
            foleySrc.playOnAwake = false;
            foleySrc.loop = false;
            foleySrc.spatialBlend = 0f;

            BuildViewRig();
            preview = new GrenadeTrajectoryPreview(transform);
            SetHeldVisible(false);
        }

        void BuildViewRig()
        {
            var holderGo = new GameObject("GrenadeViewHolder");
            holder = holderGo.transform;
            holder.SetParent(weaponsParent, false);

            var gR = new GameObject("GripR");
            gripRight = gR.transform;
            gripRight.SetParent(holder, false);
            gripRight.localPosition = Vector3.zero;
            gripRight.localRotation = Quaternion.identity;

            var gL = new GameObject("GrenadeGripL");
            gripLeft = gL.transform;
            gripLeft.SetParent(weaponsParent, false);

            if (viewModelPrefab != null)
            {
                var inst = Instantiate(viewModelPrefab, holder);
                inst.name = "MK2ViewModel";
                visualRoot = inst.transform;
                // Center body vertically around holder origin; rotate 180° Y so pull-ring faces left (-X)
                // toward the left hand and the safety spoon sits neatly in the right palm.
                visualRoot.localPosition = new Vector3(0f, -0.055f, 0f);
                visualRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
                visualRoot.localScale = Vector3.one;

                foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in inst.GetComponentsInChildren<Rigidbody>(true)) Destroy(r);
                foreach (var tr in inst.GetComponentsInChildren<Transform>(true))
                    tr.gameObject.layer = weaponsParent.gameObject.layer;

                pinNode = InsurgentRig.FindDeep(visualRoot, "WPN_MK2Grenade_pin");
                ringNode = InsurgentRig.FindDeep(visualRoot, "WPN_MK2Grenade_ring");
                if (pinNode != null) pinRestPos = pinNode.localPosition;
                if (ringNode != null) ringRestPos = ringNode.localPosition;
            }
        }

        public int AddGrenades(int amount)
        {
            EnsureInit();
            if (amount <= 0) return 0;
            int before = Count;
            Count = Mathf.Min(maxCount, Count + amount);
            int added = Count - before;
            if (added > 0) OnCountChanged?.Invoke(Count);
            return added;
        }

        public void Refill()
        {
            EnsureInit();
            if (Count == maxCount) return;
            Count = maxCount;
            OnCountChanged?.Invoke(Count);
        }

        internal bool TryEquip()
        {
            EnsureInit();
            if (IsActive) return true;
            if (Count <= 0)
            {
                if (Time.time >= nextEmptyToast)
                {
                    nextEmptyToast = Time.time + 1.5f;
                    HudEvents.ShowToast("NO GRENADES LEFT", new Color(1f, 0.45f, 0.32f));
                }
                return false;
            }

            state = State.Equipping;
            stateTimer = 0f;
            aimBlend = 0f;
            pinPull = 0f;
            pinPulledAudio = false;
            releaseQueued = false;
            waitLmbReleaseAfterCancel = Mouse.current != null && Mouse.current.leftButton.isPressed;
            ResetPinVisuals(true);
            SetHeldVisible(true);
            OutpostAudio.Switch();
            UpdatePose(0f);
            return true;
        }

        public void ForceStow()
        {
            if (state == State.Stowed) return;
            state = State.Stowed;
            stateTimer = 0f;
            aimBlend = 0f;
            pinPull = 0f;
            releaseQueued = false;
            waitLmbReleaseAfterCancel = false;
            holdAimForTest = false;
            RightRelease = 0f;
            LeftRelease = 0f;
            UseOverhandPose = false;
            UsePinPinchPose = false;
            ShoulderOffset = Vector3.zero;
            ChestTwist = 0f;
            preview?.Hide();
            ResetPinVisuals(true);
            SetHeldVisible(false);
        }

        void Update()
        {
            if (!IsActive || Time.deltaTime <= 0f) return;

            bool inputAllowed = controller != null && controller.InputEnabled;
            bool active = inputAllowed && Cursor.lockState == CursorLockMode.Locked;
            var mouse = active ? Mouse.current : null;
            bool lmbHeld = holdAimForTest || (mouse != null && mouse.leftButton.isPressed);
            bool rmbPressed = mouse != null && mouse.rightButton.wasPressedThisFrame;

            if (!inputAllowed && !holdAimForTest && (state == State.PullingPin || state == State.Aiming))
            {
                BeginCancel();
            }

            if (waitLmbReleaseAfterCancel && !lmbHeld) waitLmbReleaseAfterCancel = false;

            float dt = Time.deltaTime;
            stateTimer += dt;

            switch (state)
            {
                case State.Equipping:
                    if (stateTimer >= EquipDuration)
                    {
                        state = State.Ready;
                        stateTimer = 0f;
                    }
                    break;

                case State.Ready:
                    if (active && lmbHeld && !waitLmbReleaseAfterCancel && Count > 0)
                    {
                        BeginPullPin();
                    }
                    break;

                case State.PullingPin:
                    if (rmbPressed)
                    {
                        BeginCancel();
                        break;
                    }
                    if (!lmbHeld) releaseQueued = true;

                    float pullT = Mathf.Clamp01(stateTimer / PullPinDuration);
                    if (pullT >= 0.08f && !pinPulledAudio)
                    {
                        pinPulledAudio = true;
                        PlayFoley(GrenadeAudio.PinPull, 0.90f);
                    }
                    // Two-stage realistic pin pull: brief tension resistance (0.32..0.54) then crisp metallic yank (0.54..0.95).
                    if (pullT < 0.54f)
                        pinPull = Mathf.SmoothStep(0f, 0.18f, Mathf.InverseLerp(0.32f, 0.54f, pullT));
                    else
                        pinPull = Mathf.Lerp(0.18f, 1f, Smooth(Mathf.InverseLerp(0.54f, 0.94f, pullT)));

                    if (stateTimer >= PullPinDuration)
                    {
                        pinPull = 1f;
                        SetPinObjectsVisible(false);
                        // Always enter Aiming so even a quick click completes a readable overhand wind-up before whipping.
                        state = State.Aiming;
                        stateTimer = 0f;
                        aimBlend = 0f;
                    }
                    break;

                case State.Aiming:
                    if (rmbPressed)
                    {
                        BeginCancel();
                        break;
                    }
                    float windupDur = releaseQueued ? QuickWindupMinDuration : WindupBlendDuration;
                    aimBlend = Mathf.MoveTowards(aimBlend, 1f, dt / windupDur);
                    if (!lmbHeld) releaseQueued = true;
                    if (releaseQueued && aimBlend >= 0.92f)
                    {
                        BeginThrowWhip();
                    }
                    break;

                case State.Canceling:
                    pinPull = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(stateTimer / CancelDuration));
                    aimBlend = Mathf.MoveTowards(aimBlend, 0f, dt / CancelDuration);
                    if (stateTimer >= CancelDuration)
                    {
                        pinPull = 0f;
                        aimBlend = 0f;
                        ResetPinVisuals(true);
                        state = State.Ready;
                        stateTimer = 0f;
                    }
                    break;

                case State.Throwing:
                    if (stateTimer >= WhipDuration)
                    {
                        ReleaseProjectile();
                        state = State.FollowThrough;
                        stateTimer = 0f;
                    }
                    break;

                case State.FollowThrough:
                    if (stateTimer >= FollowThroughDuration)
                    {
                        ForceStow();
                        manager?.ReturnFromGrenade();
                        return;
                    }
                    break;
            }

            UpdatePose(dt);
            UpdateTrajectoryPreview();
        }

        void BeginPullPin()
        {
            state = State.PullingPin;
            stateTimer = 0f;
            pinPull = 0f;
            aimBlend = 0f;
            pinPulledAudio = false;
            releaseQueued = false;
            ResetPinVisuals(true);
        }

        void BeginCancel()
        {
            state = State.Canceling;
            stateTimer = 0f;
            releaseQueued = false;
            waitLmbReleaseAfterCancel = true;
            preview?.Hide();
            SetPinObjectsVisible(true);
            PlayFoley(GrenadeAudio.PinCancel, 0.42f);
        }

        void BeginThrowWhip()
        {
            preview?.Hide();
            whipStartPos = holder.localPosition;
            whipStartRot = holder.localRotation;
            whipLeftStartPos = gripLeft.localPosition;
            whipLeftStartRot = gripLeft.localRotation;
            whipShoulderStart = ShoulderOffset;
            whipTwistStart = ChestTwist;
            state = State.Throwing;
            stateTimer = 0f;
            releaseQueued = false;
        }

        void ReleaseProjectile()
        {
            if (Count <= 0) return;
            Count--;
            OnCountChanged?.Invoke(Count);

            SetHeldVisible(false);
            if (controller != null) controller.AddThrowImpulse(1.7f, -2.2f);

            Camera cam = controller != null ? controller.playerCamera : Camera.main;
            GrenadePhysics.ComputeLaunch(cam, controller, out Vector3 spawnPos, out Vector3 launchVel);

            Quaternion spawnRot = visualRoot != null ? visualRoot.rotation : (cam != null ? cam.transform.rotation : transform.rotation);
            GameObject go;
            if (projectilePrefab != null)
            {
                go = Instantiate(projectilePrefab, spawnPos, spawnRot);
            }
            else if (viewModelPrefab != null)
            {
                go = new GameObject("MK2 Frag Grenade");
                go.transform.SetPositionAndRotation(spawnPos, spawnRot);
                var mesh = Instantiate(viewModelPrefab, go.transform);
                mesh.transform.localPosition = Vector3.zero;
                mesh.transform.localRotation = Quaternion.identity;
                var pin = InsurgentRig.FindDeep(mesh.transform, "WPN_MK2Grenade_pin");
                var ring = InsurgentRig.FindDeep(mesh.transform, "WPN_MK2Grenade_ring");
                if (pin != null) pin.gameObject.SetActive(false);
                if (ring != null) ring.gameObject.SetActive(false);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "MK2 Frag Grenade";
                go.transform.SetPositionAndRotation(spawnPos, spawnRot);
                go.transform.localScale = Vector3.one * (GrenadePhysics.ColliderRadius * 2f);
            }

            var proj = go.GetComponent<FragGrenadeProjectile>();
            if (proj == null) proj = go.AddComponent<FragGrenadeProjectile>();

            Vector3 camRight = cam != null ? cam.transform.right : transform.right;
            Vector3 spin = camRight * UnityEngine.Random.Range(9.5f, 13.5f) + UnityEngine.Random.insideUnitSphere * 2.2f;
            Collider playerCol = controller != null ? controller.GetComponent<Collider>() : null;
            proj.Launch(launchVel, spin, playerCol, blastSound);

            LastThrown = proj;
            OnThrown?.Invoke(proj);
        }

        void UpdateTrajectoryPreview()
        {
            if (preview == null) return;
            if (state == State.Aiming || (state == State.PullingPin && stateTimer >= PullPinDuration * 0.45f))
            {
                Camera cam = controller != null ? controller.playerCamera : Camera.main;
                preview.UpdatePreview(cam, controller);
            }
            else
            {
                preview.Hide();
            }
        }

        void UpdatePose(float dt)
        {
            if (holder == null || gripLeft == null) return;

            float speed = controller != null ? controller.ActualHorizontalVelocity.magnitude : 0f;
            bool grounded = controller == null || controller.IsGrounded;
            bool sprinting = controller != null && controller.IsSprinting && grounded;
            float bobScale = controller != null && !controller.headBob ? 0.3f : 1f;
            walkBob += (grounded ? Mathf.Clamp(speed, 0f, 7f) : 0f) * dt * 1.9f;

            Vector3 sway = new Vector3(
                Mathf.Cos(walkBob) * 0.008f * Mathf.Clamp01(speed / 4f),
                Mathf.Sin(walkBob * 2f) * 0.006f * Mathf.Clamp01(speed / 4f) + Mathf.Sin(Time.time * 1.9f) * 0.003f,
                0f) * bobScale;

            // Ready: grenade held cleanly in lower-right; left hand stays tucked naturally below frame (no stray claw).
            Vector3 readyPos = new Vector3(0.145f, -0.142f, 0.345f) + sway + (sprinting ? new Vector3(-0.022f, -0.028f, -0.018f) : Vector3.zero);
            Quaternion readyRot = Quaternion.Euler(sprinting ? new Vector3(16f, -24f, 14f) : new Vector3(6f, -18f, 12f));
            Vector3 tuckedLeft = new Vector3(-0.30f, -0.39f, 0.14f);
            Quaternion tuckedLeftRot = Quaternion.Euler(18f, 22f, -16f);

            // Pin-pull anchor: grenade angled slightly inward so ring faces left clearly without wrists colliding.
            Vector3 pullPos = new Vector3(0.098f, -0.132f, 0.328f) + sway * 0.30f;
            Quaternion pullRot = Quaternion.Euler(10f, -24f, 16f);
            Quaternion pinchLeftRot = Quaternion.Euler(4f, 24f, -16f);

            // Overhand wind-up: right arm cocks back-high-right comfortably inside arm reach; left hand low-left counterbalance fist.
            float pitchNorm = controller != null ? Mathf.Clamp(-controller.Pitch / 85f, -1f, 1f) : 0f;
            Vector3 liveTension = new Vector3(Mathf.Sin(Time.time * 3.1f) * 0.0025f, Mathf.Cos(Time.time * 2.4f) * 0.0022f, 0f) * bobScale;
            Vector3 windupPos = new Vector3(0.245f, -0.025f + pitchNorm * 0.030f, 0.205f) + sway * 0.22f + liveTension;
            Quaternion windupRot = Quaternion.Euler(-16f - pitchNorm * 8f, -14f, -8f);
            Vector3 windupLeft = new Vector3(-0.190f, -0.180f + pitchNorm * 0.022f, 0.325f) + sway * 0.22f;
            Quaternion windupLeftRot = Quaternion.Euler(6f, 28f, -12f);

            Vector3 rPos = readyPos;
            Quaternion rRot = readyRot;
            Vector3 lPos = tuckedLeft;
            Quaternion lRot = tuckedLeftRot;
            RightRelease = 0f;
            LeftRelease = 0f;
            UseOverhandPose = false;
            UsePinPinchPose = false;
            ShoulderOffset = Vector3.zero;
            ChestTwist = 0f;

            switch (state)
            {
                case State.Equipping:
                {
                    float raw = Mathf.Clamp01(stateTimer / EquipDuration);
                    // Crisp ease-out with slight physical settle overshoot.
                    float t = EaseOutBack(raw, 0.45f);
                    rPos = Vector3.LerpUnclamped(new Vector3(0.25f, -0.39f, 0.21f), readyPos, t);
                    rRot = Quaternion.SlerpUnclamped(Quaternion.Euler(28f, -6f, -12f), readyRot, Mathf.Clamp01(t));
                    lPos = tuckedLeft;
                    lRot = tuckedLeftRot;
                    break;
                }
                case State.Ready:
                    break;

                case State.PullingPin:
                {
                    float t = Mathf.Clamp01(stateTimer / PullPinDuration);
                    float bring = Smooth(Mathf.InverseLerp(0f, 0.32f, t));
                    float tugKick = Mathf.Sin(Mathf.InverseLerp(0.52f, 0.92f, t) * Mathf.PI);
                    // Subtle right-hand counter-kick as left hand yanks the cotter pin free.
                    rPos = Vector3.Lerp(readyPos, pullPos, bring) + new Vector3(0.014f * tugKick, 0.003f * tugKick, 0f);
                    rRot = Quaternion.Slerp(readyRot, pullRot, bring) * Quaternion.Euler(0f, 0f, -4f * tugKick);

                    ApplyPinOffset(pinPull);
                    // GetRingLocalInWeapons already tracks the sliding ringNode so left fingertips stay locked on the ring.
                    Vector3 ringInWeapons = GetRingLocalInWeapons(rPos, rRot);
                    lPos = Vector3.Lerp(tuckedLeft, ringInWeapons, bring);
                    lRot = Quaternion.Slerp(tuckedLeftRot, pinchLeftRot * Quaternion.Euler(4f * pinPull, 6f * pinPull, -6f * pinPull), bring);
                    UsePinPinchPose = true;
                    ShoulderOffset = new Vector3(0f, 0f, 0.008f * bring);
                    ChestTwist = -4f * bring;
                    break;
                }
                case State.Aiming:
                {
                    float b = Smooth(aimBlend);
                    rPos = Vector3.Lerp(pullPos, windupPos, b);
                    rRot = Quaternion.Slerp(pullRot, windupRot, b);
                    Vector3 pullEndLeft = GetRingLocalInWeapons(pullPos, pullRot);
                    lPos = Vector3.Lerp(pullEndLeft, windupLeft, b);
                    lRot = Quaternion.Slerp(pinchLeftRot * Quaternion.Euler(4f, 6f, -6f), windupLeftRot, b);
                    UseOverhandPose = b > 0.35f;
                    UsePinPinchPose = b < 0.35f;
                    ShoulderOffset = Vector3.Lerp(new Vector3(0f, 0f, 0.008f), new Vector3(0.018f, 0.006f, -0.018f), b);
                    ChestTwist = Mathf.Lerp(-4f, 15f, b);
                    break;
                }
                case State.Canceling:
                {
                    float t = Mathf.Clamp01(stateTimer / CancelDuration);
                    ApplyPinOffset(pinPull);
                    float toReady = Smooth(Mathf.InverseLerp(0.35f, 1f, t));
                    rPos = Vector3.Lerp(Vector3.Lerp(pullPos, windupPos, aimBlend), readyPos, toReady);
                    rRot = Quaternion.Slerp(Quaternion.Slerp(pullRot, windupRot, aimBlend), readyRot, toReady);
                    Vector3 ringInWeapons = GetRingLocalInWeapons(rPos, rRot);
                    lPos = Vector3.Lerp(ringInWeapons, tuckedLeft, toReady);
                    lRot = Quaternion.Slerp(pinchLeftRot, tuckedLeftRot, toReady);
                    UsePinPinchPose = toReady < 0.75f;
                    ChestTwist = Mathf.Lerp(14f * aimBlend, 0f, toReady);
                    break;
                }
                case State.Throwing:
                {
                    float raw = Mathf.Clamp01(stateTimer / WhipDuration);
                    // Explosive ease-in overhand whip acceleration kept strictly within arm IK reach (~0.51m)
                    // so the MK2 stays glued inside the fingers and the shoulder never intrudes on the lens.
                    float whip = Mathf.Pow(raw, 2.10f);
                    Vector3 apexPos = new Vector3(0.180f, 0.045f + pitchNorm * 0.025f, 0.292f);
                    Vector3 releasePos = new Vector3(0.088f, -0.058f + pitchNorm * 0.018f, 0.335f);
                    rPos = QuadraticBezier(whipStartPos, apexPos, releasePos, whip);

                    // Natural wrist lag through the apex then crisp forward release flick.
                    Quaternion apexRot = Quaternion.Euler(-8f, -16f, -2f);
                    Quaternion releaseRot = Quaternion.Euler(24f, -18f, 12f);
                    rRot = whip < 0.45f
                        ? Quaternion.Slerp(whipStartRot, apexRot, whip / 0.45f)
                        : Quaternion.Slerp(apexRot, releaseRot, (whip - 0.45f) / 0.55f);

                    // Left arm pulls back & down smoothly as athletic counterbalance.
                    lPos = Vector3.Lerp(whipLeftStartPos, new Vector3(-0.30f, -0.32f, 0.08f), Smooth(raw));
                    lRot = Quaternion.Slerp(whipLeftStartRot, Quaternion.Euler(22f, 12f, -24f), Smooth(raw));

                    // Fingers open smoothly only in the final snap right as projectile leaves hand.
                    RightRelease = Mathf.Lerp(0f, 0.38f, Mathf.InverseLerp(0.75f, 1f, whip));
                    LeftRelease = 0f;
                    UseOverhandPose = true;
                    ShoulderOffset = Vector3.Lerp(whipShoulderStart, new Vector3(-0.014f, -0.010f, 0.012f), whip);
                    ChestTwist = Mathf.Lerp(whipTwistStart, -14f, whip);
                    break;
                }
                case State.FollowThrough:
                {
                    float t = Mathf.Clamp01(stateTimer / FollowThroughDuration);
                    float arc = EaseOutCubic(Mathf.InverseLerp(0f, 0.55f, t));
                    float drop = Smooth(Mathf.InverseLerp(0.45f, 1f, t));
                    Vector3 releasePos = new Vector3(0.088f, -0.058f + pitchNorm * 0.018f, 0.335f);
                    Vector3 crossBody = new Vector3(-0.042f, -0.195f, 0.285f);
                    Vector3 stowPos = new Vector3(0.02f, -0.39f, 0.19f);
                    rPos = Vector3.Lerp(Vector3.Lerp(releasePos, crossBody, arc), stowPos, drop);
                    rRot = Quaternion.Slerp(Quaternion.Euler(24f, -18f, 12f), Quaternion.Euler(46f, -10f, 24f), arc);

                    lPos = Vector3.Lerp(new Vector3(-0.30f, -0.32f, 0.08f), tuckedLeft, drop);
                    lRot = Quaternion.Slerp(Quaternion.Euler(22f, 12f, -24f), tuckedLeftRot, drop);

                    // Relaxed open-cup follow-through (never flat T-pose starfish).
                    RightRelease = Mathf.Lerp(0.38f, 0.24f, arc);
                    LeftRelease = 0f;
                    UseOverhandPose = false;
                    ShoulderOffset = Vector3.Lerp(new Vector3(-0.014f, -0.010f, 0.012f), Vector3.zero, Smooth(t));
                    ChestTwist = Mathf.Lerp(-14f, 0f, Smooth(t));
                    break;
                }
            }

            holder.SetLocalPositionAndRotation(rPos, rRot);
            gripLeft.SetLocalPositionAndRotation(lPos, lRot);
        }

        Vector3 GetRingLocalInWeapons(Vector3 holderPos, Quaternion holderRot)
        {
            // Pin & ring sit on +X of visualRoot, which is rotated 180° Y -> -X in holder space.
            Vector3 localInVisual = (ringNode != null ? ringNode.localPosition : new Vector3(0.015f, 0.086f, 0.020f));
            Vector3 inHolder = new Vector3(0f, -0.055f, 0f) + Quaternion.Euler(0f, 180f, 0f) * localInVisual;
            // Offset cleanly left (-X) so left index fingertip touches the pull-ring with zero right-hand overlap.
            return holderPos + holderRot * inHolder + new Vector3(-0.034f, -0.006f, -0.004f);
        }

        static Vector3 QuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return u * u * p0 + 2f * u * t * p1 + t * t * p2;
        }

        static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        static float EaseOutBack(float t, float overshoot)
        {
            t = Mathf.Clamp01(t);
            float inv = t - 1f;
            return 1f + (overshoot + 1f) * inv * inv * inv + overshoot * inv * inv;
        }

        void ApplyPinOffset(float amount)
        {
            // Pull straight out along +X in FBX local (= -X left in camera view).
            Vector3 offset = new Vector3(0.095f * amount, 0.006f * amount, 0f);
            if (pinNode != null) pinNode.localPosition = pinRestPos + offset;
            if (ringNode != null) ringNode.localPosition = ringRestPos + offset;
        }

        void ResetPinVisuals(bool visible)
        {
            SetPinObjectsVisible(visible);
            if (pinNode != null) pinNode.localPosition = pinRestPos;
            if (ringNode != null) ringNode.localPosition = ringRestPos;
        }

        void SetPinObjectsVisible(bool visible)
        {
            if (pinNode != null) pinNode.gameObject.SetActive(visible);
            if (ringNode != null) ringNode.gameObject.SetActive(visible);
        }

        void SetHeldVisible(bool visible)
        {
            if (holder != null) holder.gameObject.SetActive(state != State.Stowed || visible);
            if (visualRoot != null) visualRoot.gameObject.SetActive(visible);
        }

        void PlayFoley(AudioClip clip, float volume)
        {
            if (clip != null && foleySrc != null)
            {
                foleySrc.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
                foleySrc.PlayOneShot(clip, volume);
            }
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        // Helpers used by automated Unity Play Mode verification.
        internal void BeginAimDirect()
        {
            holdAimForTest = true;
            state = State.Aiming;
            stateTimer = 0f;
            aimBlend = 1f;
            pinPull = 1f;
            SetPinObjectsVisible(false);
            UpdatePose(0f);
            UpdateTrajectoryPreview();
        }

        internal void BeginPinPullDirect(float progress = 0.72f)
        {
            if (!IsActive) TryEquip();
            holdAimForTest = true;
            state = State.PullingPin;
            stateTimer = PullPinDuration * Mathf.Clamp01(progress);
            pinPull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.34f, 0.96f, progress));
            ResetPinVisuals(true);
            UpdatePose(0f);
            UpdateTrajectoryPreview();
        }

        internal void SetThrowProgressDirect(float progress)
        {
            if (!IsActive) TryEquip();
            BeginAimDirect();
            BeginThrowWhip();
            stateTimer = WhipDuration * Mathf.Clamp01(progress);
            UpdatePose(0f);
        }

        internal void CancelDirect()
        {
            holdAimForTest = false;
            BeginCancel();
        }

        internal FragGrenadeProjectile ReleaseDirect()
        {
            holdAimForTest = false;
            BeginThrowWhip();
            ReleaseProjectile();
            state = State.FollowThrough;
            stateTimer = 0f;
            UpdatePose(0f);
            return LastThrown;
        }
    }
}
