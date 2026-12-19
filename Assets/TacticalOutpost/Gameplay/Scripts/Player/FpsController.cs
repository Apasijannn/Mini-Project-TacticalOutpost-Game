using UnityEngine;
using UnityEngine.InputSystem;

namespace Outpost.Player
{
    /// <summary>Gerak first person: WASD, mouse look, sprint (Shift), jongkok (Ctrl/C), lompat (Space), head bob.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class FpsController : MonoBehaviour
    {
        [Header("Referensi")]
        public Transform cameraRoot;        // pivot kepala (yang diputar pitch)
        public Camera playerCamera;

        [Header("Gerak")]
        public float walkSpeed = 4.2f;
        public float sprintSpeed = 6.6f;
        public float crouchSpeed = 2.2f;
        public float acceleration = 14f;
        public float jumpHeight = 1.05f;
        public float gravity = -22f;

        [Header("Suara langkah (isi AudioClip di Inspector)")]
        public AudioClip walkClip;              // dilooping selama berjalan
        public AudioClip runClip;               // dilooping selama sprint
        [Range(0f, 1f)] public float walkVolume = 0.5f;
        [Range(0f, 1f)] public float runVolume = 0.7f;
        [Range(0f, 1f)] public float crouchVolume = 0.25f;

        [Header("Kamera")]
        public float mouseSensitivity = 0.11f;   // derajat per piksel
        public float maxPitch = 85f;
        public float baseFov = 70f;
        public float standEyeHeight = 1.62f;
        public float crouchEyeHeight = 1.05f;
        public float standHeight = 1.8f;
        public float crouchHeight = 1.35f;
        public bool headBob = true;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsGrounded { get { return cc != null && cc.isGrounded; } }
        public Vector3 HorizontalVelocity { get { return new Vector3(velocity.x, 0f, velocity.z); } }
        internal Vector3 ActualHorizontalVelocity
        {
            get
            {
                var motion = cc.velocity;
                motion.y = 0f;
                return motion;
            }
        }
        public float Pitch { get { return pitch; } }
        public bool InputEnabled = true;

        /// <summary>Tambahan pitch sementara dari recoil (derajat, positif = kamera naik).</summary>
        [HideInInspector] public float recoilPitch;
        [HideInInspector] public float recoilYaw;
        [HideInInspector] public float fovMultiplier = 1f;   // dipakai ADS

        CharacterController cc;
        AudioSource stepSrc;
        Vector3 velocity;
        float pitch;
        const float DefaultShakeDuration = .55f;
        float shakeStart, shakeStrength, shakeDuration = DefaultShakeDuration;
        float blastFovKick;
        float throwImpulseTime = -10f, throwPitchDeg, throwRollDeg;
        const float ThrowImpulseDuration = 0.28f;
        float bobTimer;
        float eyeHeight;
        float fovCurrent;
        float lastSprint = -5f, burstEnd, burstReady, slideEnd, slideReady, landing, surfaceCheck;
        float surfacePitch = 1;
        Vector3 slideDir, mantleStart, mantleEnd;
        bool climbing;
        float mantleTime;
        internal bool Sliding => Time.time < slideEnd;
        bool Burst => IsSprinting && Time.time < burstEnd;
        int SolidMask => ~LayerMask.GetMask("Player","Enemy","Marker","Ignore Raycast","UI");

        bool StartMantle()
        {
            Vector3 p = transform.position;
            if (!Physics.Raycast(p + Vector3.up * .48f, transform.forward, out var face,
                    1.15f, SolidMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(face.normal.y) > .35f) return false;
            Vector3 probe = p + transform.forward * (face.distance + cc.radius + .18f) + Vector3.up * 1.6f;
            if (!Physics.Raycast(probe,Vector3.down,out var top,1.14f,SolidMask,QueryTriggerInteraction.Ignore)
                || top.normal.y < .8f || top.point.y - p.y > 1.38f) return false;
            float radius = cc.radius * .96f;
            Vector3 end = top.point + Vector3.up * .065f;
            Vector3 raised = new Vector3(p.x,end.y+.12f,p.z);
            Vector3 low = Vector3.up * radius, high = Vector3.up * (standHeight-radius);
            if (Physics.CheckCapsule(end+low,end+high,radius,SolidMask,QueryTriggerInteraction.Ignore)
                || Physics.CapsuleCast(raised+low,raised+high,radius,transform.forward,Vector3.Distance(raised,end),SolidMask,QueryTriggerInteraction.Ignore)
                || Physics.SphereCast(p+high,radius,Vector3.up,out _,raised.y-p.y,SolidMask,QueryTriggerInteraction.Ignore)) return false;
            mantleStart = p;
            mantleEnd = end;
            velocity = Vector3.zero;
            mantleTime = 0;
            climbing = true;
            return true;
        }

        void Mantle()
        {
            mantleTime = Mathf.Min(1,mantleTime + Time.deltaTime / .46f);
            var target = Vector3.Lerp(mantleStart,mantleEnd,Mathf.SmoothStep(0,1,(mantleTime-.47f)/.53f));
            target.y = Mathf.Lerp(mantleStart.y,mantleEnd.y+.12f,Mathf.SmoothStep(0,1,mantleTime/.47f));
            var collision = cc.Move(target-transform.position);
            if (mantleTime >= 1 || (collision & CollisionFlags.Above) != 0) climbing = false;
        }

        void Awake()
        {
            Outpost.UI.GameOptions.ApplyToPlayer(this);
            cc = GetComponent<CharacterController>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
            if (cameraRoot == null && playerCamera != null) cameraRoot = playerCamera.transform.parent;
            eyeHeight = standEyeHeight;
            fovCurrent = baseFov;
            stepSrc = gameObject.AddComponent<AudioSource>();
            stepSrc.playOnAwake = false; stepSrc.loop = true; stepSrc.spatialBlend = 0f;
        }

        void Start() { LockCursor(true); }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !Outpost.UI.MinimapController.CloseLargeMap())
            {
                if (Outpost.UI.GameMenu.Instance != null) Outpost.UI.GameMenu.Instance.TogglePause();
                else LockCursor(false);
            }
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked && InputEnabled) LockCursor(true);

            bool active = InputEnabled && Cursor.lockState == CursorLockMode.Locked;
            Look(active ? mouse : null);
            Move(active ? kb : null);
            UpdateFootsteps(active);
            UpdateCamera();
        }

        void Look(Mouse mouse)
        {
            if (mouse == null) return;
            Vector2 d = mouse.delta.ReadValue() * mouseSensitivity * fovMultiplier;
            transform.Rotate(0f, d.x, 0f, Space.World);
            pitch = Mathf.Clamp(pitch - d.y, -maxPitch, maxPitch);
        }

        void Move(Keyboard kb)
        {
            if (!cc.enabled) { velocity = Vector3.zero; IsSprinting = false; return; }
            Vector2 input = Vector2.zero;
            bool wantSprint = false, wantCrouch = false, jump = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
                wantSprint = kb.leftShiftKey.isPressed;
                wantCrouch = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            input = Vector2.ClampMagnitude(input, 1f);

            if (Outpost.Final.FinalMode.Active)
            {
                if (Time.timeScale <= 0) return;
                if (climbing) { Mantle(); return; }
                if (wantSprint && kb.leftShiftKey.wasPressedThisFrame)
                {
                    if (Time.time-lastSprint < .33f && Time.time >= burstReady && input.y > 0)
                    {
                        burstEnd = Time.time + 1.65f;
                        burstReady = Time.time + 4;
                    }
                    lastSprint = Time.time;
                }
                if (!wantSprint || input.y <= 0) burstEnd = 0;
                if (cc.isGrounded && IsSprinting && !IsCrouching && wantCrouch &&
                    Time.time >= slideReady && HorizontalVelocity.magnitude > 4.5f)
                {
                    slideDir = HorizontalVelocity.normalized;
                    slideEnd = Time.time + .55f;
                    slideReady = Time.time + 1.4f;
                    burstEnd = 0;
                }
                if (Sliding) wantCrouch = true;
                if (jump && cc.isGrounded && input.y > 0 && !wantCrouch && !IsCrouching && StartMantle()) return;
                if (cc.isGrounded && velocity.y < -5f) landing = Mathf.Min(.115f,-velocity.y*.01f);
            }

            // jongkok (tidak boleh berdiri bila ada langit-langit)
            if (wantCrouch) IsCrouching = true;
            else if (IsCrouching && CanStand()) IsCrouching = false;

            IsSprinting = wantSprint && !IsCrouching && input.y > 0.1f;
            float target = IsCrouching ? crouchSpeed : (IsSprinting ? sprintSpeed : walkSpeed);

            Vector3 wish = (transform.right * input.x + transform.forward * input.y) * target;
            if (Burst) wish *= 1.23f;
            if (Sliding) wish = slideDir * Mathf.Lerp(3.4f, sprintSpeed * 1.22f, (slideEnd-Time.time)/.55f);
            Vector3 h = Vector3.MoveTowards(new Vector3(velocity.x, 0, velocity.z), wish, acceleration * Time.deltaTime);
            velocity.x = h.x; velocity.z = h.z;

            if (cc.isGrounded && velocity.y < 0f) velocity.y = -2f;
            if (jump && cc.isGrounded && !IsCrouching) velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            velocity.y += gravity * Time.deltaTime;

            float targetH = IsCrouching ? crouchHeight : standHeight;
            cc.height = Mathf.MoveTowards(cc.height, targetH, 6f * Time.deltaTime);
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);

            cc.Move(velocity * Time.deltaTime);
        }

        // suara langkah: loop jalan / lari selama player bergerak di tanah; berhenti saat diam / di udara / mati
        void UpdateFootsteps(bool active)
        {
            if (stepSrc == null) return;
            bool moving = active && cc.isGrounded && HorizontalVelocity.magnitude > 0.5f;
            AudioClip want = !moving ? null : (IsSprinting ? runClip : walkClip);
            if (want == null) { if (stepSrc.isPlaying) stepSrc.Stop(); return; }
            if (stepSrc.clip != want) { stepSrc.clip = want; stepSrc.Play(); }
            else if (!stepSrc.isPlaying) stepSrc.Play();
            stepSrc.volume = (IsCrouching ? crouchVolume : (IsSprinting ? runVolume : walkVolume)) * Outpost.UI.GameOptions.ActiveSfxVolume;
            if (Outpost.Final.FinalMode.Active && Time.time >= surfaceCheck)
            {
                surfaceCheck = Time.time + .25f;
                surfacePitch = 1;
                if (Physics.Raycast(transform.position + Vector3.up*.2f,Vector3.down,out var hit,.6f,SolidMask,QueryTriggerInteraction.Ignore))
                {
                    var material = hit.collider.sharedMaterial;
                    string surface = (material != null ? material.name : hit.collider.name).ToLowerInvariant();
                    surfacePitch = surface.Contains("metal") ? 1.14f : surface.Contains("grass") || surface.Contains("dirt") ? .89f : 1;
                }
            }
            stepSrc.pitch = surfacePitch * (Sliding ? .65f : Burst ? 1.12f : IsCrouching ? .85f : 1f);
        }

        bool CanStand()
        {
            Vector3 p = transform.position;
            // Sweep the crown from its current position, including interrupted crouch transitions.
            float r = cc.radius;
            return !Physics.CheckCapsule(p + Vector3.up * (cc.height - r), p + Vector3.up * (standHeight - r),
                r, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore);
        }

        void UpdateCamera()
        {
            if (cameraRoot == null) return;
            float targetEye = IsCrouching ? crouchEyeHeight : standEyeHeight;
            eyeHeight = Mathf.Lerp(eyeHeight, targetEye, 10f * Time.deltaTime);

            Vector3 bob = Vector3.zero;
            float speed = HorizontalVelocity.magnitude;
            if (headBob && !Sliding && cc.isGrounded && speed > 0.2f)
            {
                bobTimer += Time.deltaTime * (IsSprinting ? 11f : IsCrouching ? 6f : 8f);
                float amp = IsSprinting ? 0.045f : 0.025f;
                bob = new Vector3(Mathf.Cos(bobTimer * 0.5f) * amp * 0.6f, Mathf.Sin(bobTimer) * amp, 0f);
            }
            else bobTimer = 0f;

            landing = Mathf.MoveTowards(landing,0,Time.deltaTime*.69f);
            if (headBob) bob.y -= landing;
            cameraRoot.localPosition = new Vector3(0f, eyeHeight, 0f) + bob;
            SetRecoil(recoilPitch, recoilYaw);

            if (playerCamera != null)
            {
                blastFovKick = Mathf.MoveTowards(blastFovKick, 0f, 15f * Time.deltaTime);
                float f = baseFov * fovMultiplier * (Burst ? 1.12f : Sliding ? 1.08f : IsSprinting ? 1.06f : 1f) + blastFovKick;
                fovCurrent = Mathf.Lerp(fovCurrent, f, 12f * Time.deltaTime);
                playerCamera.fieldOfView = fovCurrent;
            }
        }

        internal void ShakeCamera(Vector3 source, float range) => ShakeCamera(source, range, 1f, DefaultShakeDuration);

        internal void ShakeCamera(Vector3 source, float range, float intensityMultiplier, float duration = DefaultShakeDuration)
        {
            if (playerCamera == null || range <= 0.01f) return;
            float near = 1f - Vector3.Distance(playerCamera.transform.position, source) / range;
            if (near <= 0f) return;
            float strength = near * near * Mathf.Max(0.1f, intensityMultiplier) * (headBob ? 1f : .35f);
            // Air-pressure FOV shockwave kick for heavy blasts.
            if (intensityMultiplier > 1.2f)
                blastFovKick = Mathf.Max(blastFovKick, near * near * Mathf.Min(6.5f, intensityMultiplier * 2.4f) * (headBob ? 1f : 0.35f));
            // A distant blast must not restart or weaken an existing close impulse.
            if (strength <= ShakeAt(Time.time - shakeStart)) return;
            shakeStart = Time.time;
            shakeStrength = strength;
            shakeDuration = Mathf.Max(0.2f, duration);
        }

        internal void AddThrowImpulse(float pitchDeg = 1.6f, float rollDeg = -2.1f)
        {
            float scale = headBob ? 1f : 0.35f;
            throwImpulseTime = Time.time;
            throwPitchDeg = pitchDeg * scale;
            throwRollDeg = rollDeg * scale;
        }

        float ShakeAt(float age)
        {
            float fade = Mathf.Max(0f, 1f - age / Mathf.Max(0.05f, shakeDuration));
            return shakeStrength * fade * fade;
        }

        void LateUpdate()
        {
            if (cameraRoot == null) return;

            if (shakeStrength > 0f)
            {
                float age = Time.time - shakeStart;
                if (age >= shakeDuration)
                {
                    shakeStrength = 0f;
                }
                else
                {
                    float amp = ShakeAt(age);
                    // Multi-frequency rotational trauma + subtle vertical/lateral jolt for heavy blasts.
                    var kick = new Vector3(
                        -2.85f * Mathf.Cos(56f * age) + 0.9f * Mathf.Sin(113f * age),
                        1.35f * Mathf.Sin(79f * age),
                        1.85f * Mathf.Sin(41f * age) + 0.7f * Mathf.Cos(97f * age));
                    cameraRoot.localRotation *= Quaternion.Euler(kick * amp);
                    float posAmp = Mathf.Min(0.036f, amp * 0.016f);
                    cameraRoot.localPosition += new Vector3(
                        Mathf.Sin(67f * age) * posAmp,
                        Mathf.Cos(83f * age) * posAmp * 0.85f,
                        -Mathf.Abs(Mathf.Sin(45f * age)) * posAmp * 0.6f);
                }
            }

            float throwAge = Time.time - throwImpulseTime;
            if (throwAge >= 0f && throwAge < ThrowImpulseDuration)
            {
                float u = throwAge / ThrowImpulseDuration;
                // Crisp heave snap peaking at 22% then smoothly settling back to zero.
                float env = u < 0.22f
                    ? Mathf.SmoothStep(0f, 1f, u / 0.22f)
                    : Mathf.Pow(1f - (u - 0.22f) / 0.78f, 1.8f);
                cameraRoot.localRotation *= Quaternion.Euler(throwPitchDeg * env, 0f, throwRollDeg * env);
            }
        }

        public void SetRecoil(float vertical, float horizontal)
        {
            recoilPitch = vertical; recoilYaw = horizontal;
            if (cameraRoot != null)
                cameraRoot.localRotation = Quaternion.Euler(Mathf.Clamp(pitch - recoilPitch, -89f, 89f), recoilYaw, 0f);
        }

        /// <summary>Pindahkan player ke posisi/arah tertentu (dipakai respawn).</summary>
        public void Teleport(Vector3 pos, float yaw)
        {
            climbing = false;
            slideEnd = burstEnd = landing = 0;
            cc.enabled = false;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            velocity = Vector3.zero; pitch = 0f;
            shakeStrength = 0f; blastFovKick = 0f; throwImpulseTime = -10f;
            cc.enabled = true;
        }
    }
}
