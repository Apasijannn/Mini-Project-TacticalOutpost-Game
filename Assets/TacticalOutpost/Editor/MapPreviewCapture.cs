using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Outpost.EditorTools
{
    /// <summary>
    /// Captures cinematic 16:9 key-art previews directly from the real playable scenes
    /// (TacticalOutpost_Solo & BlackoutCity) with pre-simulated fire/rain VFX and URP post-processing.
    /// </summary>
    [InitializeOnLoad]
    public static class MapPreviewCapture
    {
        const string IndustrialScene = "Assets/Scenes/TacticalOutpost_Solo.unity";
        const string CityScene = "Assets/Scenes/Final/BlackoutCity.unity";
        const string OutDir = "Assets/TacticalOutpost/Gameplay/Resources/SceneViews";
        const string ScoutDir = "Logs/MapScout";
        const string PendingFlag = "Logs/MapScout/.pending_capture";
        const int Width = 1920;
        const int Height = 1080;

        static MapPreviewCapture()
        {
            EditorApplication.delayCall += TryRunPendingCapture;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                EditorApplication.delayCall += TryRunPendingCapture;
        }

        static void TryRunPendingCapture()
        {
            if (Application.isBatchMode || !File.Exists(PendingFlag)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryRunPendingCapture;
                return;
            }
            try { File.Delete(PendingFlag); } catch { }
            CaptureFinalsInternal(false);
        }

        struct Shot
        {
            public string name;
            public Vector3 pos;
            public Vector3 target;
            public float fov;
            public float exposure;
            public float saturation;
            public Shot(string n, Vector3 p, Vector3 t, float f = 46f, float exp = -0.35f, float sat = -6f)
            { name = n; pos = p; target = t; fov = f; exposure = exp; saturation = sat; }
        }

        // Candidate shots for Industrial Outpost (Generator Defense)
        static readonly Shot[] IndustrialShots =
        {
            // 1) Low heroic diagonal down main shipping-container corridor toward glowing Power Station + watchtowers
            new Shot("ind_01_diag_low",   new Vector3(-16.5f, 3.1f,  15.5f), new Vector3(-3.5f, 4.0f, -18.0f), 46f, -0.52f, -8f),
            // 2) Refined elevated tactical 3/4 view across barricaded compound, burning barrels, watchtowers & red Power Station
            new Shot("ind_02_elev_34",    new Vector3(-18.2f, 8.0f,   9.2f), new Vector3(-4.5f, 3.6f, -19.5f), 45f, -0.48f, -6f),
            // 3) Right-flank low dramatic angle past jersey barriers & burning drums looking toward red generator + towers
            new Shot("ind_03_right_low",  new Vector3( 12.5f, 2.8f,  14.0f), new Vector3(-5.5f, 4.2f, -19.0f), 48f, -0.52f, -8f),
            // 4) Close-in dramatic compound approach framing both watchtowers & burning barrels on rule-of-thirds
            new Shot("ind_04_mid_hero",   new Vector3(-12.0f, 4.2f,   7.5f), new Vector3(-2.5f, 4.5f, -21.0f), 48f, -0.58f, -8f),
            // 5) High cinematic establishing overview of the entire lit industrial outpost at night
            new Shot("ind_05_overview",   new Vector3(-34.0f, 18.5f, 24.0f), new Vector3(-4.0f, 3.0f, -14.0f), 45f, -0.45f, -8f),
        };

        // Candidate shots for Dead District (Endless Survival — BlackoutCity)
        static readonly Shot[] CityShots =
        {
            // 1) East plaza forward-line low heroic shot across the Armory Junction toward blazing West/North buildings & watchtowers
            new Shot("city_01_armory_west", new Vector3(24.5f, 3.2f, -4.5f),  new Vector3(-12.0f, 5.2f,  2.5f), 50f,  0.12f, -6f),
            // 2) Refined elevated 3/4 command shot from SE over fortified Armory Intersection + burning skyscrapers + rain-slicked roads
            new Shot("city_02_elev_junc",   new Vector3(21.8f, 7.6f, -14.2f), new Vector3(-5.5f,  5.2f,  7.2f), 48f,  0.18f, -5f),
            // 3) Looking North up burning North Avenue past Armory crates, sandbags, wrecked trucks & blazing upper floors
            new Shot("city_03_north_ave",   new Vector3(-4.5f, 3.0f, -18.0f), new Vector3( 3.0f,  6.8f, 26.0f), 50f,  0.14f, -6f),
            // 4) Dramatic NE corner angle past watchtower & barricades across the illuminated Armory Plaza into burning South/West
            new Shot("city_04_ne_plaza",    new Vector3(20.5f, 5.2f,  15.5f), new Vector3(-8.0f,  4.2f, -8.5f), 48f,  0.12f, -6f),
            // 5) Sweeping elevated urban apocalypse skyline shot showing 3-way junction, burning towers & burning avenues
            new Shot("city_05_skyline",     new Vector3(36.0f, 15.5f,-19.0f), new Vector3(-6.0f,  4.5f,  4.0f), 46f,  0.12f, -6f),
        };

        public static void ScoutAll()
        {
            Directory.CreateDirectory(ScoutDir);
            CaptureSet(IndustrialScene, IndustrialShots, true, ScoutDir);
            CaptureSet(CityScene, CityShots, false, ScoutDir);
            Debug.Log("[MAP_PREVIEW] Scout complete: " + ScoutDir);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [MenuItem("Tactical Outpost/Capture Cinematic Map Previews")]
        public static void CaptureFinals() => CaptureFinalsInternal(true);

        static void CaptureFinalsInternal(bool promptSave)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MAP_PREVIEW] Stop Play Mode first.");
                return;
            }
            if (promptSave && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(ScoutDir);
            var prev = SceneManager.GetActiveScene().path;

            // Render the 2 refined final hero shots directly into Resources/SceneViews (and copy into Logs/MapScout for verification).
            var indHero = new Shot("IndustrialMap", IndustrialShots[1].pos, IndustrialShots[1].target, IndustrialShots[1].fov, IndustrialShots[1].exposure, IndustrialShots[1].saturation);
            var cityHero = new Shot("BlackoutCity", CityShots[1].pos, CityShots[1].target, CityShots[1].fov, CityShots[1].exposure, CityShots[1].saturation);

            CaptureSet(IndustrialScene, new[] { indHero }, true, OutDir);
            File.Copy(Path.Combine(OutDir, "IndustrialMap.png"), Path.Combine(ScoutDir, "final_industrial.png"), true);

            CaptureSet(CityScene, new[] { cityHero }, false, OutDir);
            File.Copy(Path.Combine(OutDir, "BlackoutCity.png"), Path.Combine(ScoutDir, "final_city.png"), true);

            AssetDatabase.Refresh();
            ConfigureImport(OutDir + "/IndustrialMap.png");
            ConfigureImport(OutDir + "/BlackoutCity.png");

            if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
            Debug.Log("[MAP_PREVIEW] Saved polished IndustrialMap.png and BlackoutCity.png.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static void CaptureSet(string scenePath, Shot[] shots, bool isIndustrial, string outFolder)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // Pre-simulate all fire, barrel flame, smoke & rain ParticleSystems so flames roar live in Edit Mode captures.
            var particles = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var ps in particles)
            {
                if (ps == null) continue;
                ps.Simulate(3.2f, false, true, false);
            }

            // Stage atmospheric posed zombies + (for Dead District) tactical street barricades around Armory Plaza.
            bool animModeStarted = false;
            if (!AnimationMode.InAnimationMode())
            {
                AnimationMode.StartAnimationMode();
                animModeStarted = true;
            }
            var staged = StageZombies(isIndustrial);
            if (!isIndustrial) StageCityBarricades(staged);
            try
            {
                foreach (var shot in shots)
                {
                    RenderShot(shot, Path.Combine(outFolder, shot.name + ".png"));
                }
            }
            finally
            {
                if (animModeStarted && AnimationMode.InAnimationMode())
                    AnimationMode.StopAnimationMode();
                foreach (var go in staged) if (go != null) Object.DestroyImmediate(go);
            }
        }

        static void StageCityBarricades(List<GameObject> staged)
        {
            var city = Object.FindFirstObjectByType<Outpost.Final.CityMap>();
            if (city == null || city.slots == null || city.kits == null || city.kits.Length == 0) return;
            int placed = 0;
            for (int i = 0; i < city.slots.Length && placed < 6; i++)
            {
                var slot = city.slots[i];
                if (slot == null) continue;
                var kit = city.kits[placed % city.kits.Length];
                if (kit == null) continue;
                var go = Object.Instantiate(kit, slot.position, Quaternion.Euler(0f, slot.eulerAngles.y, 0f));
                go.hideFlags = HideFlags.HideAndDontSave;
                go.SetActive(true);
                staged.Add(go);
                placed++;
            }
        }

        static List<GameObject> StageZombies(bool isIndustrial)
        {
            var spawned = new List<GameObject>();
            var prefabs = new List<GameObject>();
            string[] paths =
            {
                "Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/Zombie_Bloater.prefab",
                "Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/Zombie_Ghoul.prefab",
                "Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/Zombie_Runner.prefab",
                "Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/Zombie_Walker.prefab",
                "Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/Zombie_Female.prefab",
            };
            foreach (var p in paths)
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (pf != null) prefabs.Add(pf);
            }
            if (prefabs.Count == 0) return spawned;

            // Natural advancing squad positions (spread out across lanes, never clumped in an awkward circle).
            (Vector3 pos, float yaw)[] spots = isIndustrial
                ? new[]
                {
                    (new Vector3(-7.5f, 0.35f, -5.0f),  15f),
                    (new Vector3(-1.2f, 0.35f, -9.5f), -12f),
                    (new Vector3(-10.5f, 0.35f, -12.0f), 25f),
                    (new Vector3( 3.2f, 0.35f, -6.5f), -28f),
                    (new Vector3(-5.0f, 0.35f, -15.5f),  8f),
                }
                : new[]
                {
                    (new Vector3(-3.5f, 0.05f,  4.5f),  85f),
                    (new Vector3( 6.5f, 0.05f,  9.0f), 145f),
                    (new Vector3(-8.0f, 0.05f, -2.5f),  68f),
                    (new Vector3( 2.5f, 0.05f, 15.5f), 175f),
                    (new Vector3(-12.5f, 0.05f, 3.0f),  92f),
                    (new Vector3( 8.5f, 0.05f, -6.5f),  40f),
                };

            int mask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker");
            for (int i = 0; i < spots.Length; i++)
            {
                var pf = prefabs[i % prefabs.Count];
                Vector3 p = spots[i].pos;
                if (Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out var hit, 14f, mask, QueryTriggerInteraction.Ignore))
                    p = hit.point;
                var go = Object.Instantiate(pf, p, Quaternion.Euler(0f, spots[i].yaw, 0f));
                go.hideFlags = HideFlags.HideAndDontSave;
                // Disable runtime AI/health scripts & UI bars, then sample a real Walk/Run/Attack AnimationClip directly
                // via AnimationClip.SampleAnimation (works deterministically in Edit Mode, guaranteeing zero T-poses!).
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
                foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
                bool posed = false;
                var anim = go.GetComponentInChildren<Animator>();
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    AnimationClip chosen = null;
                    foreach (var clip in anim.runtimeAnimatorController.animationClips)
                    {
                        if (clip == null || clip.length < 0.1f) continue;
                        string cn = clip.name.ToLowerInvariant();
                        if (cn.Contains("die") || cn.Contains("death") || cn.Contains("tpose") || cn.Contains("t-pose") || cn.Contains("bind")) continue;
                        if (cn.Contains("run") || cn.Contains("walk") || cn.Contains("crawl") || cn.Contains("attack") || cn.Contains("chase"))
                        {
                            chosen = clip;
                            break;
                        }
                        if (chosen == null) chosen = clip;
                    }
                    if (chosen != null)
                    {
                        float sampleT = chosen.length * ((0.22f + i * 0.27f) % 0.85f);
                        if (AnimationMode.InAnimationMode())
                            AnimationMode.SampleAnimationClip(anim.gameObject, chosen, sampleT);
                        else
                            chosen.SampleAnimation(anim.gameObject, sampleT);
                        posed = true;
                    }
                }
                if (!posed)
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                spawned.Add(go);
            }
            return spawned;
        }

        static void RenderShot(Shot shot, string outPath)
        {
            var camGo = new GameObject("MapPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = shot.fov;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 450f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            cam.cullingMask = ~((1 << 8) | (1 << 14) | (1 << 30));
            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            var volGo = new GameObject("MapPreviewVolume") { hideFlags = HideFlags.HideAndDontSave };
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 500;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = profile;

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.68f);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(shot.exposure);
            color.contrast.Override(14f);
            color.saturation.Override(shot.saturation);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.28f);
            vig.smoothness.Override(0.55f);

            camGo.transform.SetPositionAndRotation(shot.pos, Quaternion.LookRotation(shot.target - shot.pos));

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            // Render via SRP SubmitRenderRequest + AsyncGPUReadback so both D3D12 (live Editor) and D3D11 (batchmode) stay stable.
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request))
                RenderPipeline.SubmitRenderRequest(cam, request);
            else
            {
                var prevTarget = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = prevTarget;
            }

            var readback = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
            readback.WaitForCompletion();

            if (!readback.hasError)
            {
                var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                tex.SetPixelData(readback.GetData<byte>(), 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log("[MAP_PREVIEW] Captured " + outPath);
            }
            else
            {
                var prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log("[MAP_PREVIEW] Captured (fallback) " + outPath);
            }

            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(profile);
            Object.DestroyImmediate(volGo);
            Object.DestroyImmediate(camGo);
        }

        static void ConfigureImport(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.compressionQuality = 100;
            importer.SaveAndReimport();
        }
    }
}
