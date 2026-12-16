using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Outpost.Final
{
    internal sealed class FinalBarrelVisuals
    {
        internal sealed class SharedAssets : System.IDisposable
        {
            internal readonly Material Signal;
            internal readonly AudioClip Hiss;
            internal readonly GameObject Explosion = Resources.Load<GameObject>("Final/BarrelBlast");
            internal readonly GameObject Wreck = Resources.Load<GameObject>("Final/BarrelWreck");
            internal readonly Transform Wreckage;
            internal readonly AudioClip Blast;
            // Unity evaluates custom rolloff at listener distance / maxDistance.
            internal readonly AnimationCurve BlastRolloff = new AnimationCurve(
                new Keyframe(0f, 1f, 0f, -1.6f),
                new Keyframe(.125f, .62f, -2.7f, -2.7f),
                new Keyframe(.375f, .22f, -.87f, -.87f),
                new Keyframe(.75f, .04f, -.25f, -.25f),
                new Keyframe(1f, 0f, 0f, 0f));

            internal SharedAssets(AudioClip blast, float fuseDelay, Transform wreckage)
            {
                Wreckage = wreckage;
                Blast = blast;
                Signal = new Material(Shader.Find("Sprites/Default")) { name = "Barrel fuse signal" };
                Hiss = CreateHiss(fuseDelay);
            }

            static AudioClip CreateHiss(float seconds)
            {
                const int sampleRate = 16000;
                var samples = new float[Mathf.RoundToInt(sampleRate * seconds)];
                uint seed = 761u;
                float low = 0f;
                for (int i = 0; i < samples.Length; i++)
                {
                    seed = unchecked(seed * 1664525u + 1013904223u);
                    float noise = (seed >> 16) / 32768f - 1f;
                    low += (noise - low) * 0.1f;
                    float t = i / (float)samples.Length;
                    float envelope = Mathf.Min(Mathf.Min(t * 14f, (1f - t) * 18f), 1f);
                    samples[i] = (noise - low) * envelope * (0.14f + t * 0.2f);
                }
                var clip = AudioClip.Create("Barrel fuse hiss", samples.Length, 1, sampleRate, false);
                clip.SetData(samples, 0);
                return clip;
            }

            public void Dispose()
            {
                Object.Destroy(Signal);
                Object.Destroy(Hiss);
            }
        }

        static readonly int GroundMask = LayerMask.GetMask("Default", "Ground");
        static readonly Color Amber = new Color(1f, 0.64f, 0.18f);
        static readonly Color Red = new Color(1f, 0.20f, 0.06f);
        readonly Transform root;
        readonly Renderer shell;
        readonly MeshCollider body;
        readonly Transform fire;
        readonly Light glow;
        readonly SharedAssets assets;
        AudioSource sound;
        LineRenderer[] bands;
        ParticleSystem sparks;

        internal float BlastLifetime => Mathf.Max(6f, assets.Blast.length);

        internal FinalBarrelVisuals(Transform root, MeshCollider body, Transform fire, SharedAssets assets)
        {
            this.root = root;
            this.body = body;
            this.fire = fire;
            this.assets = assets;
            shell = body.GetComponent<Renderer>();
            glow = fire.GetComponentInChildren<Light>();
        }

        internal void Impact(int hitsRemaining, Vector3 point, Vector3 outward)
        {
            // The authored flame identifies an untouched barrel. Draw hit counters
            // only when a barrel is shot, not for every burning prop on the map.
            if (bands == null)
            {
                bands = new LineRenderer[FinalExplosiveBarrel.RequiredHits];
                var bounds = body.bounds;
                for (int i = 0; i < bands.Length; i++) bands[i] = CreateBand(bounds, i);
            }
            bands[hitsRemaining].enabled = false;
            ScatterSparks(point, outward, 6 + (bands.Length - hitsRemaining) * 4);
        }

        internal void Prime()
        {
            foreach (var band in bands)
            {
                band.startColor = band.endColor = Red;
                band.enabled = true;
            }
            var emitter = new GameObject("Barrel audio");
            emitter.transform.SetParent(root, false);
            sound = emitter.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 1f;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 2f;
            sound.maxDistance = 42f;
            sound.dopplerLevel = 0f;
            sound.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
            sound.PlayOneShot(assets.Hiss, 0.55f);
        }

        internal void Cancel() => HideBands();

        internal void Detonate(Vector3 center)
        {
            HideBands();
            shell.enabled = false;
            LeaveWreck(center);
            // Keep the authored burst in world units even on scaled map props.
            var fx = Object.Instantiate(assets.Explosion, center, Quaternion.identity);
            fx.transform.SetParent(root, true);

            sound.Stop();
            sound.transform.position = center;
            sound.clip = assets.Blast;
            sound.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
            sound.priority = 40;
            sound.minDistance = .5f;
            sound.maxDistance = 64f;
            sound.rolloffMode = AudioRolloffMode.Custom;
            sound.SetCustomCurve(AudioSourceCurveType.CustomRolloff, assets.BlastRolloff);
            sound.Play();
            glow.range = 14f;
        }

        void LeaveWreck(Vector3 center)
        {
            // The spent prop and its scorch share a ground plane, not the short-lived blast.
            Vector3 foot = root.position;
            Quaternion rotation = root.rotation;
            if (Physics.Raycast(center, Vector3.down, out var ground, 1f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                foot = ground.point;
                rotation = Quaternion.FromToRotation(root.up, ground.normal) * rotation;
            }
            Object.Instantiate(assets.Wreck, foot, rotation, assets.Wreckage);
        }

        internal IEnumerator FadeFlash()
        {
            const float duration = .46f;
            var flame = glow.color;
            for (float time = 0f; time < duration; time += Time.deltaTime)
            {
                float fade = 1f - time / duration;
                glow.color = Color.Lerp(flame, new Color(1f, .84f, .55f), fade * fade);
                glow.intensity = 42f * fade * fade * fade;
                yield return null;
            }
            fire.gameObject.SetActive(false);
        }

        void HideBands()
        {
            foreach (var band in bands) band.enabled = false;
        }

        LineRenderer CreateBand(Bounds bounds, int index)
        {
            var band = new GameObject("Fuse band " + (index + 1)).AddComponent<LineRenderer>();
            band.transform.SetParent(root, false);
            band.sharedMaterial = assets.Signal;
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

        void ScatterSparks(Vector3 position, Vector3 outward, int count)
        {
            if (sparks == null) sparks = CreateSparks();
            var emit = new ParticleSystem.EmitParams { position = position + outward * 0.025f };
            for (int i = 0; i < count; i++)
            {
                emit.velocity = outward * Random.Range(1.4f, 4.2f) + Random.insideUnitSphere * 2.6f + Vector3.up;
                sparks.Emit(emit, 1);
            }
        }

        ParticleSystem CreateSparks()
        {
            var node = new GameObject("Barrel hit sparks");
            node.transform.SetParent(root, false);
            var particles = node.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.038f);
            main.startColor = new ParticleSystem.MinMaxGradient(Amber, Color.white);
            main.gravityModifier = 0.8f;
            main.maxParticles = 64;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = assets.Signal;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.8f;
            renderer.velocityScale = 0.11f;
            particles.Play(false);
            return particles;
        }
    }
}
