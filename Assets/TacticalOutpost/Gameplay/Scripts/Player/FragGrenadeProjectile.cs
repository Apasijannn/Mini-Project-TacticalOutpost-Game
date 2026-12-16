using System;
using System.Collections;
using Outpost.Enemy;
using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Live physics-driven MK2 frag grenade projectile:
    /// ContinuousDynamic Rigidbody with surface-aware bounce damping, realistic tumbling,
    /// impact audio, multi-point blast occlusion, zombie blast launch, barrel chain reactions,
    /// camera shake, VFX, scorch mark, and 3D detonation audio.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FragGrenadeProjectile : MonoBehaviour
    {
        public static event Action OnAnyHit;
        public static event Action<Vector3, float> OnAnyDetonated;

        [Header("Fuse & Blast")]
        public float fuseSeconds = 3.0f;
        public float blastRadius = 8.5f;
        public float enemyDamage = 280f;
        public float playerDamage = 55f;
        public float cameraShakeRange = 36f;
        public float noiseRadius = 46f;

        [Header("Assets (optional overrides; fallback to Resources/Final)")]
        public GameObject blastVfxPrefab;
        public GameObject scorchPrefab;
        public AudioClip blastClip;

        static int groundMask = -1;
        static int GroundMask => groundMask >= 0 ? groundMask : (groundMask = LayerMask.GetMask("Default", "Ground", "Obstacle", "Cover"));
        static PhysicsMaterial sharedPhysMat;
        static Material sharedSparkMat;

        Rigidbody rb;
        SphereCollider col;
        Collider throwerCollider;
        AudioSource audioSrc;
        ParticleSystem fuseSparks;
        float spawnedAt;
        float lastBounceAudio = -10f;
        int bounceCount;
        bool detonated;
        bool collisionRestored;

        internal bool Detonated => detonated;
        internal int BounceCount => bounceCount;
        internal Rigidbody Body => rb;

        internal void Launch(Vector3 velocity, Vector3 angularVelocity, Collider ignoreThrower, AudioClip explosionAudio = null)
        {
            if (fuseSeconds <= 0.1f) fuseSeconds = 3.0f;
            if (blastRadius <= 0.1f) blastRadius = 8.5f;
            if (enemyDamage <= 0.1f) enemyDamage = 280f;
            if (playerDamage <= 0.1f) playerDamage = 55f;
            if (cameraShakeRange <= 0.1f) cameraShakeRange = 36f;
            if (noiseRadius <= 0.1f) noiseRadius = 46f;

            throwerCollider = ignoreThrower;
            if (explosionAudio != null) blastClip = explosionAudio;
            spawnedAt = Time.time;

            SetupPhysics();
            SetupAudioAndSparks();

            if (throwerCollider != null && col != null)
                Physics.IgnoreCollision(col, throwerCollider, true);

            rb.linearVelocity = velocity;
            rb.angularVelocity = angularVelocity;
        }

        void SetupPhysics()
        {
            col = GetComponent<SphereCollider>();
            if (col == null)
            {
                col = gameObject.AddComponent<SphereCollider>();
                col.radius = GrenadePhysics.ColliderRadius;
                col.center = new Vector3(0f, 0.055f, 0f);
            }
            if (sharedPhysMat == null)
            {
                sharedPhysMat = new PhysicsMaterial("MK2 Grenade Physics")
                {
                    bounciness = 0.54f,
                    dynamicFriction = 0.44f,
                    staticFriction = 0.66f,
                    // Maximum ensures walls/props with default 0-bounce colliders still reflect the grenade cleanly.
                    bounceCombine = PhysicsMaterialCombine.Maximum,
                    frictionCombine = PhysicsMaterialCombine.Average,
                };
            }
            col.sharedMaterial = sharedPhysMat;

            rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = GrenadePhysics.Mass;
            rb.linearDamping = GrenadePhysics.LinearDamping;
            rb.angularDamping = GrenadePhysics.AngularDamping;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        void SetupAudioAndSparks()
        {
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 1f;
            audioSrc.rolloffMode = AudioRolloffMode.Linear;
            audioSrc.minDistance = 2.8f;
            audioSrc.maxDistance = 35f;
            audioSrc.dopplerLevel = 0.1f;

            // Subtle crisp circular amber spark emitter at the top fuse cap (zero square quad artifacts).
            var node = new GameObject("Fuse Sparks");
            node.transform.SetParent(transform, false);
            node.transform.localPosition = new Vector3(0f, 0.108f, 0f);
            fuseSparks = node.AddComponent<ParticleSystem>();
            var main = fuseSparks.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.09f, 0.19f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.85f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.007f, 0.015f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.28f), new Color(1f, 0.98f, 0.85f));
            main.gravityModifier = 0.45f;
            main.maxParticles = 18;
            var em = fuseSparks.emission;
            em.rateOverTime = 20f;
            var shape = fuseSparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.010f;
            var rend = node.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = GetCircularSparkMat();
        }

        static Material GetCircularSparkMat()
        {
            if (sharedSparkMat != null) return sharedSparkMat;
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply(false, true);
            sharedSparkMat = new Material(Shader.Find("Sprites/Default")) { name = "Grenade Fuse Spark Circle", mainTexture = tex };
            return sharedSparkMat;
        }

        void Update()
        {
            if (detonated) return;
            float age = Time.time - spawnedAt;
            if (!collisionRestored && age >= 0.25f && throwerCollider != null && col != null)
            {
                Physics.IgnoreCollision(col, throwerCollider, false);
                collisionRestored = true;
            }
            if (age >= fuseSeconds) Detonate();
        }

        void OnCollisionEnter(Collision collision)
        {
            if (detonated || rb == null) return;

            Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.up;
            float impactSpeed = collision.relativeVelocity.magnitude;
            float incomingNormal = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
            if (incomingNormal < 0.14f && impactSpeed < 0.35f) return;

            bounceCount++;
            bool softSurface = IsSoftSurface(collision.collider);
            bool isWall = Mathf.Abs(normal.y) < 0.55f;

            // Surface-aware rebound: crisp wall bank + realistic diminishing floor hops even below PhysX's 2 m/s bounceThreshold.
            Vector3 v = rb.linearVelocity;
            float vn = Vector3.Dot(v, normal);
            if (isWall && !softSurface && incomingNormal > 1.0f && vn < incomingNormal * 0.42f)
            {
                vn = incomingNormal * 0.50f;
            }
            else if (!isWall && bounceCount <= 8 && incomingNormal >= 0.22f)
            {
                float floorRest = softSurface
                    ? (bounceCount <= 2 ? 0.30f : 0.20f)
                    : (bounceCount <= 1 ? 0.54f : bounceCount <= 3 ? 0.48f : bounceCount <= 5 ? 0.42f : 0.34f);
                if (vn < incomingNormal * floorRest) vn = incomingNormal * floorRest;
            }

            Vector3 vNormal = normal * vn;
            Vector3 vTangent = v - normal * Vector3.Dot(v, normal);

            float normalKeep = isWall
                ? (softSurface ? 0.58f : 0.96f)
                : (softSurface ? 0.82f : 0.95f);
            float tangentKeep = isWall
                ? (softSurface ? 0.72f : 0.84f)
                : (softSurface ? 0.64f : (bounceCount <= 1 ? 0.84f : 0.78f));
            rb.linearVelocity = vNormal * normalKeep + vTangent * tangentKeep;
            rb.angularVelocity *= isWall ? 0.88f : (softSurface ? 0.68f : 0.84f);

            // Real-world physics audio: loud/deeper on hard impacts, quieter/higher/faster on rapid settling micro-hops.
            float effectiveImpact = Mathf.Max(incomingNormal, impactSpeed * 0.42f);
            float minGap = Mathf.Lerp(0.028f, 0.068f, Mathf.Clamp01(effectiveImpact / 6.0f));
            if (Time.time - lastBounceAudio >= minGap && audioSrc != null)
            {
                lastBounceAudio = Time.time;
                bool metalSurface = !softSurface && IsMetalSurface(collision.collider);
                float norm = Mathf.Clamp01(Mathf.InverseLerp(0.14f, 10.5f, effectiveImpact));
                float vol = Mathf.Lerp(0.045f, 1.0f, Mathf.Pow(norm, 1.15f));
                // Lighter settling bounces excite higher, tighter shell chatter; heavy slams carry lower cast-iron mass.
                float impactPitch = Mathf.Lerp(1.18f, 0.89f, norm);
                audioSrc.pitch = impactPitch * UnityEngine.Random.Range(0.95f, 1.06f);
                AudioClip bounceClip = softSurface
                    ? GrenadeAudio.BounceSoft
                    : (effectiveImpact < 1.35f && !metalSurface
                        ? GrenadeAudio.BounceMicro
                        : (metalSurface ? GrenadeAudio.BounceMetal : GrenadeAudio.BounceHard));
                audioSrc.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
                audioSrc.PlayOneShot(bounceClip, vol);
            }
        }

        void OnCollisionStay(Collision collision)
        {
            if (detonated || rb == null || audioSrc == null) return;
            // Subtle rapid serrated-shell chatter while still rolling/tumbling along hard ground before coming to rest.
            float angSpeed = rb.angularVelocity.magnitude;
            float linSpeed = rb.linearVelocity.magnitude;
            if (linSpeed < 0.55f || angSpeed < 3.5f) return;
            if (IsSoftSurface(collision.collider)) return;

            float rollInterval = Mathf.Lerp(0.105f, 0.038f, Mathf.Clamp01(linSpeed / 5.5f));
            if (Time.time - lastBounceAudio < rollInterval) return;

            lastBounceAudio = Time.time;
            float vol = Mathf.Clamp(linSpeed * 0.018f, 0.028f, 0.11f);
            audioSrc.pitch = Mathf.Lerp(1.16f, 1.28f, UnityEngine.Random.value);
            audioSrc.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
            audioSrc.PlayOneShot(GrenadeAudio.BounceMicro, vol);
        }

        static bool IsMetalSurface(Collider c)
        {
            if (c == null) return false;
            string n = (c.sharedMaterial != null ? c.sharedMaterial.name + " " : "") + c.name;
            n = n.ToLowerInvariant();
            return n.Contains("metal") || n.Contains("steel") || n.Contains("container") || n.Contains("cargo")
                || n.Contains("barrel") || n.Contains("truck") || n.Contains("car") || n.Contains("vehicle")
                || n.Contains("bike") || n.Contains("tank") || n.Contains("pipe") || n.Contains("fence")
                || n.Contains("tower") || n.Contains("generator") || n.Contains("gate");
        }

        static bool IsSoftSurface(Collider c)
        {
            if (c == null) return false;
            string n = (c.sharedMaterial != null ? c.sharedMaterial.name : c.name).ToLowerInvariant();
            return n.Contains("grass") || n.Contains("dirt") || n.Contains("mud") || n.Contains("sand") || n.Contains("soil") || n.Contains("terrain");
        }

        internal void Detonate()
        {
            if (detonated) return;
            detonated = true;

            Vector3 center = col != null ? col.bounds.center : transform.position + Vector3.up * 0.06f;
            Vector3 blastOrigin = center + Vector3.up * 0.18f;

            // Hide mesh & freeze physics immediately while audio/light finish.
            if (col != null) col.enabled = false;
            if (rb != null) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            if (fuseSparks != null) fuseSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            SpawnVisualsAndAudio(center);
            ApplyBlastDamage(blastOrigin);
            FpsWeapon.EmitNoise(center, noiseRadius);
            OnAnyDetonated?.Invoke(center, blastRadius);

            StartCoroutine(WaitAndCleanup());
        }

        void SpawnVisualsAndAudio(Vector3 center)
        {
            var fxPrefab = blastVfxPrefab != null ? blastVfxPrefab : Resources.Load<GameObject>("Final/BarrelBlast");
            var scorch = scorchPrefab != null ? scorchPrefab : Resources.Load<GameObject>("Final/GrenadeScorch");

            bool hasGround = Physics.Raycast(center + Vector3.up * 0.35f, Vector3.down, out var ground, 1.8f, GroundMask, QueryTriggerInteraction.Ignore);
            Vector3 groundPoint = hasGround ? ground.point : center;
            Vector3 groundNormal = hasGround ? ground.normal : Vector3.up;

            GrenadeBlastEffects.Spawn(center, groundPoint, groundNormal, hasGround, fxPrefab, scorch);

            // Primary deep thunderous recorded explosion boom (pure recorded audio, zero synthetic chimes/pings).
            AudioClip clip = blastClip;
            if (clip == null)
            {
                var genFx = FindFirstObjectByType<GeneratorDestruction>();
                if (genFx != null) clip = genFx.buildingBlastSound != null ? genFx.buildingBlastSound : genFx.tankBlastSound;
            }
            if (clip != null && audioSrc != null)
            {
                audioSrc.Stop();
                audioSrc.transform.position = center;
                audioSrc.clip = clip;
                audioSrc.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
                audioSrc.pitch = UnityEngine.Random.Range(0.86f, 0.94f);
                audioSrc.spatialBlend = 0.65f;
                audioSrc.spread = 60f;
                audioSrc.priority = 24;
                audioSrc.minDistance = 7f;
                audioSrc.maxDistance = 110f;
                audioSrc.rolloffMode = AudioRolloffMode.Custom;
                audioSrc.SetCustomCurve(AudioSourceCurveType.CustomRolloff, GrenadeAudio.BlastRolloff);
                audioSrc.Play();
            }

            // Close-range shockwave pressure & brief concussion ear-ring when player is near the blast.
            var player = PlayerHealth.Instance;
            if (player != null && !player.IsDead)
            {
                float pDist = Vector3.Distance(player.transform.position + Vector3.up, center);
                if (pDist < 13f)
                {
                    var concClip = GrenadeAudio.Concussion;
                    if (concClip != null)
                    {
                        float prox = 1f - pDist / 13f;
                        var concGo = new GameObject("Grenade Concussion Audio");
                        var csrc = concGo.AddComponent<AudioSource>();
                        csrc.playOnAwake = false;
                        csrc.spatialBlend = 0f;
                        csrc.bypassListenerEffects = true;
                        csrc.volume = Mathf.Lerp(0.10f, 0.34f, prox * prox) * Outpost.UI.GameOptions.ActiveSfxVolume;
                        csrc.clip = concClip;
                        csrc.Play();
                        Destroy(concGo, concClip.length + 0.2f);
                    }
                }
            }
        }

        void ApplyBlastDamage(Vector3 blastOrigin)
        {
            float radiusSq = blastRadius * blastRadius;
            int occluders = GrenadePhysics.OccluderMask;
            bool hitAnyEnemy = false;

            // Player gets full credit for grenade kills & damage (score, Armory points, DDA).
            var prevSource = EnemyBrain.DamageSource;
            EnemyBrain.DamageSource = null;
            try
            {
                for (int i = EnemyHealth.Alive.Count - 1; i >= 0; i--)
                {
                    var enemy = EnemyHealth.Alive[i];
                    if (enemy == null || enemy.IsDead) continue;

                    Vector3 chest = enemy.transform.position + Vector3.up * 0.9f;
                    Vector3 head = enemy.transform.position + Vector3.up * 1.55f;
                    float strength = EvaluateMultiPointStrength(blastOrigin, chest, head, radiusSq, occluders, out Vector3 hitOffset);
                    if (strength <= 0f) continue;

                    float dmg = enemyDamage * strength;
                    Vector3 launch = dmg >= enemy.Health ? LaunchVelocity(hitOffset, strength) : Vector3.zero;
                    enemy.TakeBlastDamage(dmg, hitOffset, launch);
                    hitAnyEnemy = true;
                }
            }
            finally
            {
                EnemyBrain.DamageSource = prevSource;
            }

            if (hitAnyEnemy) OnAnyHit?.Invoke();

            // Chain reaction: trigger explosive barrels within blast radius & kick loose dynamic rigidbodies.
            var hits = Physics.OverlapSphere(blastOrigin, blastRadius * 1.25f, ~0, QueryTriggerInteraction.Ignore);
            var triggered = new System.Collections.Generic.HashSet<IDamageable>();
            var pushedBodies = new System.Collections.Generic.HashSet<Rigidbody>();
            for (int i = 0; i < hits.Length; i++)
            {
                var c = hits[i];
                if (c == null) continue;

                var dynRb = c.attachedRigidbody;
                if (dynRb != null && dynRb != rb && !dynRb.isKinematic && pushedBodies.Add(dynRb))
                {
                    dynRb.AddExplosionForce(420f, blastOrigin, blastRadius * 1.35f, 1.35f, ForceMode.Impulse);
                }

                var dmgTarget = c.GetComponentInParent<IDamageable>();
                if (dmgTarget == null || !triggered.Add(dmgTarget)) continue;
                if (dmgTarget is EnemyHealth || dmgTarget is PlayerHealth || dmgTarget is GeneratorHealth) continue;

                Vector3 targetCenter = c.bounds.center;
                Vector3 toTarget = targetCenter - blastOrigin;
                float d = toTarget.magnitude;
                if (d > blastRadius * 0.92f) continue;
                if (d > 0.05f && Physics.Raycast(blastOrigin, toTarget / d, out var occ, d, occluders, QueryTriggerInteraction.Ignore)
                    && occ.collider.GetComponentInParent<IDamageable>() != dmgTarget)
                    continue;

                // Trigger explosive barrels immediately via their standard IDamageable contract.
                Vector3 dir = d > 0.001f ? toTarget / d : Vector3.up;
                for (int k = 0; k < 3; k++) dmgTarget.TakeDamage(50f, targetCenter, dir);
            }

            // Player self-damage & heavy multi-frequency camera shake + FOV pressure kick.
            var player = PlayerHealth.Instance;
            if (player == null || player.IsDead) return;
            var controller = player.GetComponent<FpsController>();
            if (controller != null) controller.ShakeCamera(blastOrigin, cameraShakeRange, 2.3f, 0.92f);

            Vector3 pChest = player.transform.position + Vector3.up * 1.0f;
            Vector3 pHead = player.transform.position + Vector3.up * 1.55f;
            float pStrength = EvaluateMultiPointStrength(blastOrigin, pChest, pHead, radiusSq, occluders, out Vector3 pOffset);
            if (pStrength > 0f)
                player.TakeDamage(playerDamage * pStrength, pChest, pOffset.sqrMagnitude > 0.0001f ? pOffset.normalized : Vector3.up);
        }

        float EvaluateMultiPointStrength(Vector3 origin, Vector3 primary, Vector3 secondary, float radiusSq, int occluders, out Vector3 bestOffset)
        {
            bestOffset = primary - origin;
            float sqr = bestOffset.sqrMagnitude;
            if (sqr >= radiusSq) return 0f;
            float dist = Mathf.Sqrt(sqr);
            float baseFalloff = Mathf.Pow(1f - dist / blastRadius, 0.85f);

            bool primaryClear = dist <= 0.05f || !Physics.Raycast(origin, bestOffset / dist, dist, occluders, QueryTriggerInteraction.Ignore);
            if (primaryClear) return baseFalloff;

            Vector3 secOff = secondary - origin;
            float secDist = secOff.magnitude;
            if (secDist < blastRadius && (secDist <= 0.05f || !Physics.Raycast(origin, secOff / secDist, secDist, occluders, QueryTriggerInteraction.Ignore)))
            {
                bestOffset = secOff;
                return Mathf.Pow(1f - secDist / blastRadius, 0.85f) * 0.65f;
            }
            return 0f;
        }

        static Vector3 LaunchVelocity(Vector3 offset, float strength)
        {
            offset.y = 0f;
            return (offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector3.forward) * Mathf.Lerp(6.0f, 13.5f, strength)
                + Vector3.up * Mathf.Lerp(3.2f, 6.8f, strength);
        }

        IEnumerator WaitAndCleanup()
        {
            float wait = audioSrc != null && audioSrc.clip != null ? Mathf.Max(1.6f, audioSrc.clip.length / Mathf.Max(0.5f, audioSrc.pitch) + 0.3f) : 2.0f;
            yield return new WaitForSeconds(wait);
            Destroy(gameObject);
        }
    }
}
