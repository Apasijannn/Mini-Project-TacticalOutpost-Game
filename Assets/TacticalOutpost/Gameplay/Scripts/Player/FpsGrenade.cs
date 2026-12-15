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

        const float EquipDuration = 0.26f;
        const float PullPinDuration = 0.28f;
        const float WindupBlendDuration = 0.18f;
        const float CancelDuration = 0.22f;
        const float WhipDuration = 0.13f;
        const float FollowThroughDuration = 0.24f;

        public int Count { get; private set; }
        public int MaxCount => maxCount;
        public bool NeedsAmmo => Count < maxCount;
        public State CurrentState => state;
        public bool IsActive => state != State.Stowed;
        public bool IsAiming => state == State.PullingPin || state == State.Aiming;
        public bool IsBusyThrowing => state == State.Throwing || state == State.FollowThrough;
        public bool CanSwitchAway => state != State.Throwing && state != State.FollowThrough;

        internal Transform GripRight => gripRight;
        internal Transform GripLeft => gripLeft;
        internal float RightRelease { get; private set; }
        internal float LeftRelease { get; private set; }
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

            if (!inputAllowed && (state == State.PullingPin || state == State.Aiming))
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
                    if (pullT >= 0.36f && !pinPulledAudio)
                    {
                        pinPulledAudio = true;
                        PlayFoley(GrenadeAudio.PinPull, 0.78f);
                    }
                    pinPull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.34f, 0.96f, pullT));

                    if (stateTimer >= PullPinDuration)
                    {
                        pinPull = 1f;
                        SetPinObjectsVisible(false);
                        if (releaseQueued)
                        {
                            BeginThrowWhip();
                        }
                        else
                        {
                            state = State.Aiming;
                            stateTimer = 0f;
                            aimBlend = 0f;
                        }
                    }
                    break;

                case State.Aiming:
                    if (rmbPressed)
                    {
                        BeginCancel();
                        break;
                    }
                    aimBlend = Mathf.MoveTowards(aimBlend, 1f, dt / WindupBlendDuration);
                    if (!lmbHeld)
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
            PlayFoley(GrenadeAudio.PinCancel, 0.65f);
        }

        void BeginThrowWhip()
        {
            preview?.Hide();
            whipStartPos = holder.localPosition;
            whipStartRot = holder.localRotation;
            whipLeftStartPos = gripLeft.localPosition;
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
            PlayFoley(GrenadeAudio.ThrowSpoon, 0.85f);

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

            Vector3 readyPos = new Vector3(0.135f, -0.155f, 0.340f) + sway + (sprinting ? new Vector3(-0.025f, -0.028f, -0.02f) : Vector3.zero);
            Quaternion readyRot = Quaternion.Euler(sprinting ? new Vector3(16f, -24f, 14f) : new Vector3(8f, -16f, 10f));
            Vector3 readyLeft = readyPos + new Vector3(-0.165f, -0.080f, -0.025f);

            Vector3 pullPos = new Vector3(0.055f, -0.115f, 0.360f) + sway * 0.35f;
            Quaternion pullRot = Quaternion.Euler(10f, -24f, 18f);

            float pitchNorm = controller != null ? Mathf.Clamp(-controller.Pitch / 85f, -1f, 1f) : 0f;
            Vector3 windupPos = new Vector3(0.205f, -0.085f + pitchNorm * 0.030f, 0.255f) + sway * 0.25f;
            Quaternion windupRot = Quaternion.Euler(-20f - pitchNorm * 12f, -12f, -14f);
            Vector3 windupLeft = new Vector3(-0.185f, -0.125f + pitchNorm * 0.02f, 0.355f) + sway * 0.25f;

            Vector3 rPos = readyPos;
            Quaternion rRot = readyRot;
            Vector3 lPos = readyLeft;
            Quaternion lRot = Quaternion.Euler(12f, 24f, -18f);
            RightRelease = 0f;
            LeftRelease = 0.42f;
            ShoulderOffset = Vector3.zero;
            ChestTwist = 0f;

            switch (state)
            {
                case State.Equipping:
                {
                    float t = Smooth(stateTimer / EquipDuration);
                    rPos = Vector3.Lerp(new Vector3(0.22f, -0.38f, 0.20f), readyPos, t);
                    rRot = Quaternion.Slerp(Quaternion.Euler(26f, -8f, -12f), readyRot, t);
                    lPos = Vector3.Lerp(new Vector3(-0.24f, -0.38f, 0.20f), readyLeft, t);
                    LeftRelease = Mathf.Lerp(0.65f, 0.42f, t);
                    break;
                }
                case State.Ready:
                    break;

                case State.PullingPin:
                {
                    float t = Mathf.Clamp01(stateTimer / PullPinDuration);
                    float bring = Smooth(Mathf.InverseLerp(0f, 0.35f, t));
                    rPos = Vector3.Lerp(readyPos, pullPos, bring);
                    rRot = Quaternion.Slerp(readyRot, pullRot, bring);

                    // Place pin & ring smoothly outward along +X in visualRoot (= -X left in camera space).
                    ApplyPinOffset(pinPull);
                    Vector3 ringInWeapons = GetRingLocalInWeapons(rPos, rRot);
                    lPos = Vector3.Lerp(readyLeft, ringInWeapons, bring);
                    lRot = Quaternion.Euler(8f, 18f, -24f);
                    LeftRelease = Mathf.Lerp(0.42f, 0.04f, bring);
                    ShoulderOffset = new Vector3(0f, 0f, 0.01f * bring);
                    ChestTwist = -4f * bring;
                    break;
                }
                case State.Aiming:
                {
                    float b = Smooth(aimBlend);
                    rPos = Vector3.Lerp(pullPos, windupPos, b);
                    rRot = Quaternion.Slerp(pullRot, windupRot, b);
                    Vector3 pullEndLeft = pullPos + new Vector3(-0.14f, 0.015f, -0.01f);
                    lPos = Vector3.Lerp(pullEndLeft, windupLeft, b);
                    lRot = Quaternion.Slerp(Quaternion.Euler(8f, 18f, -24f), Quaternion.Euler(4f, 34f, -8f), b);
                    LeftRelease = Mathf.Lerp(0.08f, 0.52f, b);
                    ShoulderOffset = new Vector3(0.025f * b, 0.008f * b, -0.02f * b);
                    ChestTwist = Mathf.Lerp(-4f, 14f, b);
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
                    lPos = Vector3.Lerp(ringInWeapons, readyLeft, toReady);
                    LeftRelease = Mathf.Lerp(0.10f, 0.42f, toReady);
                    ChestTwist = Mathf.Lerp(10f * aimBlend, 0f, toReady);
                    break;
                }
                case State.Throwing:
                {
                    float raw = Mathf.Clamp01(stateTimer / WhipDuration);
                    // Snappy ease-in whip acceleration mirroring real overhand throw mechanics.
                    float whip = raw * raw * (2.2f - 1.2f * raw);
                    Vector3 releasePos = new Vector3(0.085f, -0.045f, 0.445f);
                    Quaternion releaseRot = Quaternion.Euler(36f, -24f, 14f);
                    rPos = Vector3.Lerp(whipStartPos, releasePos, whip) + Vector3.up * (Mathf.Sin(whip * Mathf.PI) * 0.045f);
                    rRot = Quaternion.Slerp(whipStartRot, releaseRot, whip);
                    lPos = Vector3.Lerp(whipLeftStartPos, new Vector3(-0.27f, -0.22f, 0.16f), whip);
                    lRot = Quaternion.Euler(22f, 12f, -24f);
                    RightRelease = Mathf.Lerp(0f, 0.35f, Mathf.InverseLerp(0.75f, 1f, whip));
                    LeftRelease = 0.65f;
                    ShoulderOffset = Vector3.Lerp(new Vector3(0.025f, 0.008f, -0.02f), new Vector3(-0.02f, -0.01f, 0.03f), whip);
                    ChestTwist = Mathf.Lerp(14f, -15f, whip);
                    break;
                }
                case State.FollowThrough:
                {
                    float t = Mathf.Clamp01(stateTimer / FollowThroughDuration);
                    float arc = Smooth(Mathf.InverseLerp(0f, 0.52f, t));
                    float drop = Smooth(Mathf.InverseLerp(0.48f, 1f, t));
                    Vector3 mid = new Vector3(-0.02f, -0.19f, 0.34f);
                    rPos = Vector3.Lerp(Vector3.Lerp(new Vector3(0.085f, -0.045f, 0.445f), mid, arc), new Vector3(0.06f, -0.39f, 0.22f), drop);
                    rRot = Quaternion.Slerp(Quaternion.Euler(36f, -24f, 14f), Quaternion.Euler(52f, -10f, 22f), arc);
                    lPos = Vector3.Lerp(new Vector3(-0.27f, -0.22f, 0.16f), new Vector3(-0.25f, -0.38f, 0.18f), drop);
                    RightRelease = Mathf.Lerp(0.35f, 0.88f, arc);
                    LeftRelease = 0.72f;
                    ChestTwist = Mathf.Lerp(-15f, 0f, Smooth(t));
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
            return holderPos + holderRot * inHolder + new Vector3(-0.012f, -0.008f, -0.005f);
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
            if (holder != null) holder.gameObject.SetActive(visible);
        }

        void PlayFoley(AudioClip clip, float volume)
        {
            if (clip != null && foleySrc != null) foleySrc.PlayOneShot(clip, volume);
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
