using System.Collections;
using Outpost.Enemy;
using Outpost.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Outpost.Final
{
    internal sealed class FinalExplosiveBarrel : MonoBehaviour, IDamageable
    {
        const int RequiredHits = 3;
        const float BlastRadius = 6f;
        const float EnemyDamage = 240f;
        const float PlayerDamage = 68f;
        internal const float FuseDelay = 0.42f;
        static readonly Color Amber = new Color(1f, 0.64f, 0.18f);
        static readonly Color Red = new Color(1f, 0.20f, 0.06f);

        readonly LineRenderer[] bands = new LineRenderer[RequiredHits];
        FinalSession session;
        GeneratorDestruction effects;
        Collider body;
        Transform fire;
        Light glow;
        Material signal;
        ParticleSystem sparks;
        AudioSource sound;
        AudioClip hiss;
        int occluders;
        int hits;

        internal void Bind(FinalSession owner, GeneratorDestruction fx, Material material, AudioClip fuseSound)
        {
            session = owner;
            effects = fx;
            signal = material;
            hiss = fuseSound;
            occluders = ~LayerMask.GetMask("Player", "Enemy", "Marker", "Ignore Raycast", "UI");
            body = GetComponentInChildren<MeshCollider>();
            fire = transform.Find("Burning barrel - visual only");
            glow = fire.GetComponentInChildren<Light>();
            fire.gameObject.SetActive(false);

            var bounds = body.bounds;
            for (int i = 0; i < bands.Length; i++)
                bands[i] = CreateBand(bounds, i);

            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 1f;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 2f;
            sound.maxDistance = 42f;
            sound.dopplerLevel = 0f;
        }

        LineRenderer CreateBand(Bounds bounds, int index)
        {
            var band = new GameObject("Fuse band " + (index + 1)).AddComponent<LineRenderer>();
            band.transform.SetParent(transform, false);
            band.sharedMaterial = signal;
            band.startColor = band.endColor = Amber;
            band.useWorldSpace = true;
            band.loop = true;
            band.widthMultiplier = 0.026f;
            band.shadowCastingMode = ShadowCastingMode.Off;
            band.receiveShadows = false;
            const int segments = 32;
            band.positionCount = segments;
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.018f;
            var center = new Vector3(bounds.center.x, bounds.max.y - 0.12f - index * 0.075f, bounds.center.z);
            for (int i = 0; i < segments; i++)
            {
                float angle = (2f * Mathf.PI / segments) * i;
                band.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
            return band;
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (amount <= 0f || hits >= RequiredHits || !session.Running) return;
            ++hits;
            ScatterSparks(hitPoint, -hitDirection, 6 + hits * 4);
            bands[RequiredHits - hits].enabled = false;
            if (hits == RequiredHits) StartCoroutine(Detonate());
        }

        void ScatterSparks(Vector3 position, Vector3 outward, int count)
        {
            if (sparks == null)
            {
                var node = new GameObject("Barrel hit sparks");
                node.transform.SetParent(transform, false);
                sparks = node.AddComponent<ParticleSystem>();
                sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = sparks.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.038f);
                main.startColor = new ParticleSystem.MinMaxGradient(Amber, Color.white);
                main.gravityModifier = 0.8f;
                main.maxParticles = 64;
                var emission = sparks.emission;
                emission.enabled = false;
                var shape = sparks.shape;
                shape.enabled = false;
                var renderer = node.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = signal;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 1.8f;
                renderer.velocityScale = 0.11f;
                sparks.Play(false);
            }
            var emit = new ParticleSystem.EmitParams { position = position + outward * 0.025f };
            for (int i = 0; i < count; i++)
            {
                emit.velocity = outward * Random.Range(1.4f, 4.2f) + Random.insideUnitSphere * 2.6f + Vector3.up;
                sparks.Emit(emit, 1);
            }
        }

        IEnumerator Detonate()
        {
            foreach (var band in bands)
            {
                band.startColor = band.endColor = Red;
                band.enabled = true;
            }
            fire.gameObject.SetActive(true);
            sound.PlayOneShot(hiss, 0.55f);
            yield return new WaitForSeconds(FuseDelay);
            foreach (var band in bands) band.enabled = false;
            if (!session.Running)
            {
                fire.gameObject.SetActive(false);
                yield break;
            }

            Vector3 center = body.bounds.center;
            body.gameObject.SetActive(false);
            PlayBlast(center);
            DamageTargets(center);
            Destroy(gameObject, Mathf.Max(6f, effects.tankBlastSound.length));
            const float flashTime = 0.32f;
            for (float time = 0f; time < flashTime; time += Time.deltaTime)
            {
                float fade = 1f - time / flashTime;
                glow.intensity = 16f * fade * fade;
                yield return null;
            }
            fire.gameObject.SetActive(false);
        }

        void PlayBlast(Vector3 center)
        {
            var fx = Instantiate(effects.explosion, center, Quaternion.identity, transform);
            fx.name = "Barrel blast";
            fx.transform.localScale *= 0.7f;
            foreach (var particles in fx.GetComponentsInChildren<ParticleSystem>())
            {
                particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                particles.Play(false);
            }
            sound.PlayOneShot(effects.tankBlastSound, 0.65f);
            glow.range = 12f;
        }

        void DamageTargets(Vector3 center)
        {
            // Damage can kill and remove the current enemy from Alive.
            for (int i = EnemyHealth.Alive.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyHealth.Alive[i];
                Vector3 offset = enemy.transform.position + Vector3.up * 0.9f - center;
                float strength = BlastStrength(center, offset);
                if (strength <= 0f) continue;
                Vector3 outward = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
                Vector3 launch = outward * Mathf.Lerp(4f, 9f, strength) + Vector3.up * Mathf.Lerp(2f, 4.5f, strength);
                enemy.TakeBlastDamage(EnemyDamage * strength, offset, launch);
            }
            var player = PlayerHealth.Instance;
            if (player == null || player.IsDead) return;
            Vector3 chest = player.transform.position + Vector3.up;
            Vector3 delta = chest - center;
            float playerStrength = BlastStrength(center, delta);
            if (playerStrength > 0f) player.TakeDamage(PlayerDamage * playerStrength, chest, delta.normalized);
        }

        float BlastStrength(Vector3 center, Vector3 offset)
        {
            float squared = offset.sqrMagnitude;
            if (squared >= BlastRadius * BlastRadius) return 0f;
            float distance = Mathf.Sqrt(squared);
            if (distance > 0.001f && Physics.Raycast(center, offset / distance, distance, occluders, QueryTriggerInteraction.Ignore)) return 0f;
            return 1f - distance / BlastRadius;
        }
    }
}
