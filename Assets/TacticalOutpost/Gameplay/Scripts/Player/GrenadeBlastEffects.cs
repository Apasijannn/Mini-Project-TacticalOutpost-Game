using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Outpost.Player
{
    /// <summary>
    /// High-impact multi-layered URP detonation visuals for the MK2 Frag Grenade:
    /// 1) Supercharged WarFX fireball & smoke core (1.65x hierarchy-scaled)
    /// 2) Towering vertical fireball & billowing dark frag smoke mushroom column
    /// 3) Rapidly expanding 3D ground shockwave ring + 360-degree radial dust blast collar
    /// 4) High-velocity bouncing incandescent shrapnel spark streaks
    /// 5) Physical-collision flying charred debris chunks raining back onto the ground
    /// 6) Enlarged charred crater scorch decal + lingering smoldering crater wisps & embers
    /// 7) Intense two-stage white-gold to flickering fiery-orange dynamic blast flash light
    /// </summary>
    internal static class GrenadeBlastEffects
    {
        static Mesh cachedRingMesh;
        static Mesh cachedDebrisMesh;
        static Material cachedSparkMat;
        static Material cachedDebrisMat;
        static Material cachedShockwaveBaseMat;

        internal static void Spawn(Vector3 center, Vector3 groundPoint, Vector3 groundNormal, bool hasGround,
            GameObject baseBlastPrefab, GameObject scorchPrefab)
        {
            var root = new GameObject("MK2 Frag Blast FX");
            root.transform.position = center;

            Material fireMat = null;
            Material smokeMat = null;
            Material dotMat = null;

            // 1) Supercharged WarFX core prefab (scaled UP cleanly via Hierarchy scaling mode).
            if (baseBlastPrefab != null)
            {
                var core = Object.Instantiate(baseBlastPrefab, center, Quaternion.identity, root.transform);
                core.transform.localScale = Vector3.one * 1.65f;
                foreach (var ps in core.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

                    var rend = ps.GetComponent<ParticleSystemRenderer>();
                    if (rend != null && rend.sharedMaterial != null)
                    {
                        string mn = rend.sharedMaterial.name;
                        if (fireMat == null && (mn.Contains("Fireball") || mn.Contains("Flame"))) fireMat = rend.sharedMaterial;
                        if (smokeMat == null && mn.Contains("Smoke")) smokeMat = rend.sharedMaterial;
                        if (dotMat == null && (mn.Contains("SmallDots") || mn.Contains("Glow"))) dotMat = rend.sharedMaterial;
                    }

                    // Boost the short WarFX flash/glow without blowing out the vivid orange fireball core.
                    if (ps.gameObject.name.Contains("Glow"))
                    {
                        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f);
                        var sc = main.startColor;
                        var c = sc.color;
                        c.a = Mathf.Clamp(c.a, 0.46f, 0.58f);
                        main.startColor = c;
                    }
                    ps.Play(false);
                }
            }

            Vector3 surfacePos = hasGround ? groundPoint : center;
            Vector3 upNormal = hasGround ? groundNormal : Vector3.up;

            // 2) Towering vertical fireball & dense dark smoke mushroom plume.
            SpawnVerticalFirePlume(root.transform, center, fireMat ?? GetSparkMat());
            SpawnSmokeMushroom(root.transform, center, smokeMat ?? GetSparkMat());

            // 3) Ground-hugging radial dust/smoke shockwave collar + expanding 3D shockwave ring.
            SpawnGroundDustWave(root.transform, surfacePos + upNormal * 0.14f, upNormal, smokeMat ?? GetSparkMat());
            var runner = root.AddComponent<BlastEffectRunner>();
            runner.Run(surfacePos + upNormal * 0.16f, upNormal, center + Vector3.up * 0.65f);

            // 4) High-velocity bouncing incandescent shrapnel spark streaks.
            SpawnShrapnelSparks(root.transform, center + Vector3.up * 0.22f, dotMat ?? GetSparkMat());

            // 5) Flying charred debris & concrete fragments erupting and bouncing across the yard.
            SpawnFlyingDebris(root.transform, center + Vector3.up * 0.20f);

            // 6) Enlarged crater scorch decal + lingering smoldering heat smoke & embers.
            if (hasGround)
            {
                if (scorchPrefab != null)
                {
                    // Preserve the prefab's flat-on-ground Quad orientation (Euler(90, 0, 0) maps Quad -Z face to +Y up)
                    // before applying random yaw and tilting to match the ground surface normal.
                    Quaternion baseRot = scorchPrefab.transform.localRotation;
                    Quaternion surfaceRot = Quaternion.FromToRotation(Vector3.up, groundNormal)
                        * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)
                        * baseRot;
                    var decal = Object.Instantiate(scorchPrefab, groundPoint + groundNormal * 0.025f, surfaceRot);
                    Vector3 s = decal.transform.localScale;
                    decal.transform.localScale = new Vector3(s.x * 1.38f, s.y * 1.38f, s.z);
                    Object.Destroy(decal, 35f);
                }
                SpawnCraterSmolder(root.transform, groundPoint + groundNormal * 0.08f, smokeMat ?? GetSparkMat(), dotMat ?? GetSparkMat());
            }

            Object.Destroy(root, 8.5f);
        }

        static void SpawnVerticalFirePlume(Transform parent, Vector3 pos, Material mat)
        {
            var go = new GameObject("Vertical Fire Plume");
            go.transform.SetParent(parent, false);
            go.transform.position = pos + Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.45f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 14.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.45f, 3.1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.58f, 0.95f), new Color(1f, 0.48f, 0.10f, 0.92f));
            main.gravityModifier = -0.35f;
            main.maxParticles = 32;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18), new ParticleSystem.Burst(0.06f, 8) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.55f;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.18f;
            drag.limit = 1.6f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.28f, 1.15f), new Keyframe(1f, 1.75f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.72f), 0f), new GradientColorKey(new Color(1f, 0.44f, 0.08f), 0.45f), new GradientColorKey(new Color(0.28f, 0.10f, 0.04f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.42f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.sortingOrder = 2;
            ps.Play(false);
        }

        static void SpawnSmokeMushroom(Transform parent, Vector3 pos, Material mat)
        {
            var go = new GameObject("Frag Smoke Plume");
            go.transform.SetParent(parent, false);
            go.transform.position = pos + Vector3.up * 0.25f;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.8f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 4.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.2f, 11.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.7f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.32f, 0.28f, 0.25f, 0.82f), new Color(0.14f, 0.13f, 0.13f, 0.88f));
            main.gravityModifier = -0.14f;
            main.maxParticles = 42;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.03f, 24), new ParticleSystem.Burst(0.14f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.75f;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.16f;
            drag.limit = 0.85f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.35f, 1.55f), new Keyframe(1f, 2.45f)));

            var rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.75f, 0.42f, 0.22f), 0f), new GradientColorKey(new Color(0.24f, 0.22f, 0.21f), 0.18f), new GradientColorKey(new Color(0.16f, 0.17f, 0.19f), 1f) },
                new[] { new GradientAlphaKey(0.88f, 0f), new GradientAlphaKey(0.72f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.sortingOrder = -1;
            ps.Play(false);
        }

        static void SpawnGroundDustWave(Transform parent, Vector3 pos, Vector3 normal, Material mat)
        {
            var go = new GameObject("Ground Shockwave Dust");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, normal);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.35f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(11.5f, 21f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.75f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.44f, 0.34f, 0.65f), new Color(0.30f, 0.26f, 0.22f, 0.72f));
            main.gravityModifier = -0.06f;
            main.maxParticles = 32;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            shape.radiusThickness = 0f;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.22f;
            drag.limit = 0.9f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.3f, 1.35f), new Keyframe(1f, 2.25f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.92f, 0.62f, 0.36f), 0f), new GradientColorKey(new Color(0.32f, 0.28f, 0.25f), 0.25f), new GradientColorKey(new Color(0.18f, 0.18f, 0.19f), 1f) },
                new[] { new GradientAlphaKey(0.76f, 0f), new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            ps.Play(false);
        }

        static void SpawnShrapnelSparks(Transform parent, Vector3 pos, Material mat)
        {
            var go = new GameObject("Shrapnel Sparks");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.25f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(15f, 36f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.96f, 0.78f, 1f), new Color(1f, 0.56f, 0.14f, 1f));
            main.gravityModifier = 1.65f;
            main.maxParticles = 72;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 64) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.28f;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.045f;
            drag.limit = 4f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.98f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.58f, 0.14f), 0.35f), new GradientColorKey(new Color(0.85f, 0.20f, 0.04f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.95f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var coll = ps.collision;
            coll.enabled = true;
            coll.type = ParticleSystemCollisionType.World;
            coll.mode = ParticleSystemCollisionMode.Collision3D;
            coll.bounce = 0.45f;
            coll.dampen = 0.28f;
            coll.collidesWith = GrenadePhysics.OccluderMask;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.lengthScale = 3.4f;
            rend.velocityScale = 0.085f;
            rend.sortingOrder = 4;
            ps.Play(false);
        }

        static void SpawnFlyingDebris(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Blast Debris Chunks");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 21f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.17f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.22f, 0.19f, 0.16f, 1f), new Color(0.10f, 0.09f, 0.09f, 1f));
            main.gravityModifier = 2.25f;
            main.maxParticles = 36;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 32) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 58f;
            shape.radius = 0.35f;

            var rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
            rol.y = new ParticleSystem.MinMaxCurve(-9f, 9f);
            rol.z = new ParticleSystem.MinMaxCurve(-9f, 9f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.78f, 1f), new Keyframe(1f, 0f)));

            var coll = ps.collision;
            coll.enabled = true;
            coll.type = ParticleSystemCollisionType.World;
            coll.mode = ParticleSystemCollisionMode.Collision3D;
            coll.bounce = 0.32f;
            coll.dampen = 0.45f;
            coll.collidesWith = GrenadePhysics.OccluderMask;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Mesh;
            rend.mesh = GetDebrisMesh();
            rend.sharedMaterial = GetDebrisMat();
            rend.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play(false);
        }

        static void SpawnCraterSmolder(Transform parent, Vector3 pos, Material smokeMat, Material dotMat)
        {
            var go = new GameObject("Crater Smolder");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 4.2f;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.18f, 0.17f, 0.17f, 0.42f);
            main.gravityModifier = -0.05f;
            main.maxParticles = 24;

            var em = ps.emission;
            em.rateOverTime = new ParticleSystem.MinMaxCurve(5f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.55f, 0.65f), new Keyframe(1f, 0f)));

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.9f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.28f, 0.22f, 0.18f), 0f), new GradientColorKey(new Color(0.15f, 0.15f, 0.16f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = smokeMat;
            ps.Play(false);

            // Slow rising hot orange embers from the charred ground.
            var embers = new GameObject("Crater Embers");
            embers.transform.SetParent(parent, false);
            embers.transform.position = pos;
            embers.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            var eps = embers.AddComponent<ParticleSystem>();
            eps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var emain = eps.main;
            emain.duration = 3.5f;
            emain.loop = false;
            emain.simulationSpace = ParticleSystemSimulationSpace.World;
            emain.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            emain.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 2.2f);
            emain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
            emain.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
            emain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.72f, 0.20f, 1f), new Color(1f, 0.35f, 0.06f, 1f));
            emain.gravityModifier = -0.08f;
            emain.maxParticles = 32;
            var eem = eps.emission;
            eem.rateOverTime = new ParticleSystem.MinMaxCurve(9f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.7f, 0.4f), new Keyframe(1f, 0f)));
            var eshape = eps.shape;
            eshape.shapeType = ParticleSystemShapeType.Circle;
            eshape.radius = 1.1f;
            var erend = embers.GetComponent<ParticleSystemRenderer>();
            erend.sharedMaterial = dotMat;
            eps.Play(false);
        }

        static Material GetSparkMat()
        {
            if (cachedSparkMat == null)
                cachedSparkMat = new Material(Shader.Find("Sprites/Default")) { name = "Grenade Spark Fallback" };
            return cachedSparkMat;
        }

        static Material GetDebrisMat()
        {
            if (cachedDebrisMat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
                cachedDebrisMat = new Material(shader) { name = "Grenade Debris Chunk" };
                if (cachedDebrisMat.HasProperty("_BaseColor")) cachedDebrisMat.SetColor("_BaseColor", new Color(0.16f, 0.14f, 0.13f, 1f));
                if (cachedDebrisMat.HasProperty("_Color")) cachedDebrisMat.SetColor("_Color", new Color(0.16f, 0.14f, 0.13f, 1f));
                if (cachedDebrisMat.HasProperty("_Smoothness")) cachedDebrisMat.SetFloat("_Smoothness", 0.08f);
            }
            return cachedDebrisMat;
        }

        static Material CreateShockwaveMat()
        {
            if (cachedShockwaveBaseMat == null)
            {
                cachedShockwaveBaseMat = new Material(Shader.Find("Sprites/Default")) { name = "Grenade Shockwave Ring" };
            }
            return new Material(cachedShockwaveBaseMat);
        }

        static Mesh GetRingMesh()
        {
            if (cachedRingMesh != null) return cachedRingMesh;
            // 3-ring feathered mesh: alpha fades smoothly 0 (inner) -> 1 (bright pressure crest) -> 0 (outer)
            // so the shockwave reads as a soft translucent supersonic vapor wave instead of a hard-edged ring.
            const int segments = 48;
            var verts = new List<Vector3>(segments * 3);
            var cols = new List<Color>(segments * 3);
            var tris = new List<int>(segments * 24);
            for (int i = 0; i < segments; i++)
            {
                float a = (2f * Mathf.PI * i) / segments;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts.Add(new Vector3(c * 0.68f, s * 0.68f, 0f));
                cols.Add(new Color(1f, 0.85f, 0.65f, 0f));
                verts.Add(new Vector3(c * 0.90f, s * 0.90f, 0f));
                cols.Add(new Color(1f, 0.96f, 0.88f, 1f));
                verts.Add(new Vector3(c * 1.00f, s * 1.00f, 0f));
                cols.Add(new Color(1f, 0.78f, 0.55f, 0f));
            }
            for (int i = 0; i < segments; i++)
            {
                int n = (i + 1) % segments;
                int a0 = i * 3, b0 = i * 3 + 1, c0 = i * 3 + 2;
                int a1 = n * 3, b1 = n * 3 + 1, c1 = n * 3 + 2;
                // Inner feather band (double-sided)
                tris.Add(a0); tris.Add(b0); tris.Add(b1);
                tris.Add(a0); tris.Add(b1); tris.Add(a1);
                tris.Add(a0); tris.Add(b1); tris.Add(b0);
                tris.Add(a0); tris.Add(a1); tris.Add(b1);
                // Outer feather band (double-sided)
                tris.Add(b0); tris.Add(c0); tris.Add(c1);
                tris.Add(b0); tris.Add(c1); tris.Add(b1);
                tris.Add(b0); tris.Add(c1); tris.Add(c0);
                tris.Add(b0); tris.Add(b1); tris.Add(c1);
            }
            cachedRingMesh = new Mesh { name = "GrenadeShockwaveRing" };
            cachedRingMesh.SetVertices(verts);
            cachedRingMesh.SetColors(cols);
            cachedRingMesh.SetTriangles(tris, 0);
            cachedRingMesh.RecalculateNormals();
            return cachedRingMesh;
        }

        static Mesh GetDebrisMesh()
        {
            if (cachedDebrisMesh != null) return cachedDebrisMesh;
            // Compact irregular angular rock chunk (8 vertices, jagged proportions).
            var verts = new[]
            {
                new Vector3(-0.55f, -0.35f, -0.45f),
                new Vector3( 0.50f, -0.40f, -0.35f),
                new Vector3( 0.42f, -0.32f,  0.52f),
                new Vector3(-0.48f, -0.38f,  0.42f),
                new Vector3(-0.36f,  0.48f, -0.32f),
                new Vector3( 0.46f,  0.34f, -0.40f),
                new Vector3( 0.34f,  0.44f,  0.38f),
                new Vector3(-0.44f,  0.30f,  0.46f),
            };
            var tris = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                1, 2, 6, 1, 6, 5,
                2, 3, 7, 2, 7, 6,
                3, 0, 4, 3, 4, 7,
            };
            cachedDebrisMesh = new Mesh { name = "GrenadeDebrisChunk" };
            cachedDebrisMesh.SetVertices(verts);
            cachedDebrisMesh.SetTriangles(tris, 0);
            cachedDebrisMesh.RecalculateNormals();
            return cachedDebrisMesh;
        }

        sealed class BlastEffectRunner : MonoBehaviour
        {
            internal void Run(Vector3 ringPos, Vector3 ringNormal, Vector3 lightPos)
            {
                StartCoroutine(AnimateShockwaveRing(ringPos, ringNormal));
                StartCoroutine(AnimateBlastLight(lightPos));
            }

            IEnumerator AnimateShockwaveRing(Vector3 pos, Vector3 normal)
            {
                var ringObj = new GameObject("Blast Shockwave Ring");
                ringObj.transform.SetParent(transform, false);
                ringObj.transform.position = pos;
                ringObj.transform.rotation = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.95f ? Vector3.forward : Vector3.up);

                var mf = ringObj.AddComponent<MeshFilter>();
                mf.sharedMesh = GetRingMesh();
                var mat = CreateShockwaveMat();
                var mr = ringObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                const float duration = 0.24f;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float u = Mathf.Clamp01(t / duration);
                    // Rapid supersonic expansion fading as a subtle translucent vapor pressure crest.
                    float expand = 1f - Mathf.Pow(1f - u, 2.3f);
                    float radius = Mathf.Lerp(0.55f, 8.8f, expand);
                    ringObj.transform.localScale = Vector3.one * radius;
                    Color c = Color.Lerp(new Color(1f, 0.94f, 0.84f, 0.36f), new Color(0.95f, 0.82f, 0.68f, 0f), Mathf.Pow(u, 0.80f));
                    mat.color = c;
                    yield return null;
                }

                Destroy(mat);
                Destroy(ringObj);
            }

            IEnumerator AnimateBlastLight(Vector3 pos)
            {
                var flashObj = new GameObject("Grenade Blast Light");
                flashObj.transform.SetParent(transform, false);
                flashObj.transform.position = pos;
                var light = flashObj.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 32f;
                light.shadows = LightShadows.None;

                const float duration = 0.64f;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float u = Mathf.Clamp01(t / duration);
                    float fade = 1f - u;
                    // Blinding white-gold initial core cooling rapidly into roaring fiery orange with ember flicker.
                    light.color = Color.Lerp(new Color(1f, 0.94f, 0.78f), new Color(1f, 0.40f, 0.07f), Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 2.2f)));
                    float flicker = 0.88f + 0.12f * Mathf.Sin(t * 78f);
                    light.intensity = 115f * fade * fade * fade * flicker;
                    light.range = Mathf.Lerp(32f, 10f, u);
                    yield return null;
                }

                Destroy(flashObj);
            }
        }
    }
}
