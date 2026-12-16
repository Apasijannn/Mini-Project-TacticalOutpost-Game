using System.Collections.Generic;
using UnityEngine;
using Outpost.Enemy;
using Outpost.Final;
using Outpost.Player;

namespace Outpost.Env
{
    public enum BlackoutTier
    {
        Normal,         // HP >= 75%: semua lampu stabil normal
        FlickerLow,     // 50% <= HP < 75%: siklus peringatan (kedap-kedip -> mati sebentar -> hidup lagi)
        FlickerHeavy,   // 10% <= HP < 50%: semua lampu kedap-kedip terus secara acak dan tidak bersamaan
        Chaos           // HP < 10%: semua lampu mati total kecuali 2 tower terdekat generator
    }

    /// <summary>
    /// Dynamic Blackout System — pencahayaan lingkungan bereaksi terhadap HP Generator
    /// dan diskalakan oleh DDA (FinalSession.DdaOut):
    ///   - HP >= 75%      : Normal (semua lampu stabil)
    ///   - 50% <= HP < 75%: Peringatan gangguan generator — kedap-kedip -> mati sebentar -> hidup lagi secara berkala
    ///   - 10% <= HP < 50%: Semua lampu kedap-kedip terus-menerus secara acak dan tidak bersamaan (independen per lampu)
    ///   - HP < 10%       : Blackout total — semua lampu padam kecuali 2 tower yang paling dekat dengan generator
    /// Bekerja harmonis dengan WaveEvent.Blackout (FinalSession), EnvFlicker, OutpostDustBeam, dan GeneratorDestruction.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class DynamicBlackoutSystem : MonoBehaviour
    {
        public static DynamicBlackoutSystem Instance { get; private set; }

        /// <summary>Faktor daya grid global (0..1) yang dibaca juga oleh EnvFlicker agar selaras saat blackout.</summary>
        public static float GlobalGridFactor { get; private set; } = 1f;

        public BlackoutTier CurrentTier { get; private set; } = BlackoutTier.Normal;
        public float CurrentGridFactor { get; private set; } = 1f;
        public float CombinedLightFactor { get; private set; } = 1f;
        public bool IsTotalDarkness { get; private set; }
        public float ActiveDifficulty { get; private set; } = 0.5f;
        public float FlickerScale { get; private set; } = 1f;
        public float OffDurationScale { get; private set; } = 1f;
        public float ThresholdFlickerLow { get; private set; } = 0.75f;
        public float ThresholdFlickerHeavy { get; private set; } = 0.50f;
        public float ThresholdChaos { get; private set; } = 0.10f;
        public bool WaveEventBlackoutActive { get { return waveEventActive; } }
        internal LaneId FuseLane => lanePowerUntil is float end && Time.time >= end ? LaneId.None : fuseLane;
        internal LaneId PoweredLane => lanePowerUntil.HasValue ? FuseLane : LaneId.None;
        internal float PowerSecondsRemaining => lanePowerUntil is float end ? Mathf.Max(0f, end - Time.time) : 0f;

        public string StatusLabel
        {
            get
            {
                if (IsTotalDarkness || CurrentTier == BlackoutTier.Chaos)
                    return PoweredLane == LaneId.None ? "BLACKOUT (2 TOWERS)" : "BLACKOUT (LANE POWERED)";
                switch (CurrentTier)
                {
                    case BlackoutTier.FlickerLow:
                        return warnPhase == WarningPhase.BriefOff ? "POWER DIP" : "WARNING FLICKER";
                    case BlackoutTier.FlickerHeavy:
                        return "ASYNC FLICKER";
                    default:
                        return waveEventActive ? "EVENT BLACKOUT" : "STABLE";
                }
            }
        }

        enum WarningPhase { Idle, Flicker, BriefOff, Recover }

        struct LaneHeading
        {
            public LaneId lane;
            public Vector3 direction;
        }

        LaneHeading[] headings;
        Vector3 circuitCenter;
        LaneId fuseLane;
        float lanePowerDuration;
        float? lanePowerUntil;

        sealed class TrackedLight
        {
            public Light light;
            public LaneId lane;
            public float baseIntensity;
            public bool isDirectional;
            public Transform towerRoot;
            public bool isNearGeneratorTower;
            public float seed;
            public float currentFactor = 1f;
            public float targetFactor = 1f;
            public float nextSwitchTime;
            public bool isDarkPulse;
        }

        sealed class TrackedFixture
        {
            public Renderer renderer;
            public LaneId lane;
            public Color baseEmission;
            public Transform towerRoot;
            public bool isNearGeneratorTower;
            public TrackedLight linkedLight;
            public float seed;
            public float currentFactor = 1f;
            public float targetFactor = 1f;
            public float nextSwitchTime;
            public bool isDarkPulse;
            public MaterialPropertyBlock mpb;
        }

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        readonly List<TrackedLight> trackedLights = new List<TrackedLight>();
        readonly List<TrackedFixture> trackedFixtures = new List<TrackedFixture>();
        readonly HashSet<Light> knownLights = new HashSet<Light>();
        readonly HashSet<Renderer> knownFixtures = new HashSet<Renderer>();
        readonly HashSet<Transform> nearGeneratorTowers = new HashSet<Transform>();

        float baseAmbient = 1f;
        bool ambientCaptured;
        float nextScanTime;
        float waveEventFactor = 1f;
        bool waveEventActive;
        GeneratorDestruction cachedDestruction;
        Vector3 lastGeneratorPos = new Vector3(float.NaN, float.NaN, float.NaN);
        int lastTowerLightCount = -1;
        string lastTowerLogKey = "";

        // State Tier 1 (< 75%): kedap-kedip -> mati sebentar -> hidup lagi
        WarningPhase warnPhase = WarningPhase.Idle;
        float warnTimer;
        float warnRecoverDur = 0.55f;

        // State Tier 2 (< 50%..10%): bunyi listrik berkala
        float nextAsyncBuzzTime;

        float smoothFactor = 1f;
        float lastToastTime = -99f;
        BlackoutTier lastAnnouncedTier = BlackoutTier.Normal;

        // Audio listrik sintetis (tanpa bergantung aset audio eksternal)
        AudioSource audioSrc;
        AudioClip buzzClip, powerDownClip, powerUpClip;

        public static DynamicBlackoutSystem EnsureInstalled()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Dynamic Blackout System");
            return go.AddComponent<DynamicBlackoutSystem>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            GlobalGridFactor = 1f;
            BuildAudio();
        }

        void OnDestroy()
        {
            RestoreAll();
            GlobalGridFactor = 1f;
            if (Instance == this) Instance = null;
            if (buzzClip != null) Destroy(buzzClip);
            if (powerDownClip != null) Destroy(powerDownClip);
            if (powerUpClip != null) Destroy(powerUpClip);
        }

        /// <summary>Dipanggil FinalSession saat WaveEvent.Blackout aktif/berakhir agar tidak bentrok menimpa intensitas lampu.</summary>
        public void SetWaveEventBlackout(bool active, float lightFactor)
        {
            waveEventActive = active;
            waveEventFactor = active ? Mathf.Clamp(lightFactor, 0.05f, 1f) : 1f;
            if (!ambientCaptured) CaptureEnvironment();
        }

        // Only Final registers circuits. Use the authored enemy approaches as the sector headings.
        internal void ConfigureLaneCircuits(GeneratorHealth generator, IReadOnlyList<EnvSpawnPoint> spawnPoints)
        {
            if (generator == null) return;
            circuitCenter = generator.transform.position;
            headings = new[]
            {
                Heading(LaneId.North, spawnPoints),
                Heading(LaneId.West, spawnPoints),
                Heading(LaneId.South, spawnPoints),
            };
            foreach (var lamp in trackedLights)
                if (lamp.light != null && !lamp.isDirectional) lamp.lane = LaneAt(lamp.light.transform.position);
            foreach (var fixture in trackedFixtures)
                if (fixture.renderer != null) fixture.lane = fixture.linkedLight?.lane ?? LaneAt(fixture.renderer.bounds.center);
        }

        LaneHeading Heading(LaneId lane, IReadOnlyList<EnvSpawnPoint> points)
        {
            Vector3 sum = Vector3.zero;
            foreach (var point in points)
                if (point.lane == lane) sum += point.transform.position - circuitCenter;
            sum.y = 0f;
            return new LaneHeading { lane = lane, direction = sum.normalized };
        }

        internal LaneId AimedLane(Vector3 direction)
        {
            if (direction.x * direction.x + direction.z * direction.z < 0.0625f) return LaneId.None;
            return ClosestLane(direction, 0.55f);
        }

        LaneId ClosestLane(Vector3 direction, float alignment)
        {
            if (headings == null) return LaneId.None;
            direction.y = 0f;
            direction.Normalize();
            LaneId best = LaneId.None;
            foreach (var heading in headings)
            {
                float dot = Vector3.Dot(direction, heading.direction);
                if (dot <= alignment) continue;
                alignment = dot;
                best = heading.lane;
            }
            return best;
        }

        LaneId LaneAt(Vector3 position)
        {
            if (headings == null) return LaneId.None;
            var offset = position - circuitCenter;
            offset.y = 0f;
            // The generator's own fixtures are not part of the approaches.
            return offset.sqrMagnitude < 81f ? LaneId.None : ClosestLane(offset, 0.35f);
        }

        internal bool TryArmLaneFuse(LaneId lane, float seconds)
        {
            if (lane == LaneId.None || FuseLane != LaneId.None) return false;
            foreach (var lamp in trackedLights)
            {
                if (lamp.lane != lane || lamp.light == null || !lamp.light.enabled || lamp.baseIntensity <= 0f) continue;
                fuseLane = lane;
                lanePowerDuration = seconds;
                lanePowerUntil = null;
                return true;
            }
            return false;
        }

        void LateUpdate()
        {
            var gen = ActiveGenerator();

            if (!ambientCaptured || Time.time >= nextScanTime)
            {
                CaptureEnvironment();
                RefreshNearGeneratorTowers(gen);
                nextScanTime = Time.time + 2.5f;
            }
            else if (gen != null && (float.IsNaN(lastGeneratorPos.x) || (gen.transform.position - lastGeneratorPos).sqrMagnitude > 1f))
            {
                RefreshNearGeneratorTowers(gen);
            }

            UpdateDdaParameters();

            // Saat cinematic ledakan generator berjalan, tahan lampu redup stabil agar flash ledakan terlihat dramatis
            if (cachedDestruction != null && cachedDestruction.Playing)
            {
                ApplyUniformOverride(0.08f, 0.12f, 0.18f);
                return;
            }

            float hp = gen != null ? Mathf.Clamp01(gen.Fraction) : 1f;

            var session = FinalSession.Instance;
            bool enabledByProfile = session == null || session.Profile == null || session.Profile.dynamicBlackoutEnabled;
            BlackoutTier newTier = enabledByProfile ? EvaluateTier(hp) : BlackoutTier.Normal;

            if (newTier != CurrentTier)
                OnTierChanged(CurrentTier, newTier, gen);
            CurrentTier = newTier;

            float dt = Time.deltaTime;
            EvaluateGridPower(hp, dt);
            ApplyLighting(ComputeDirectionalFactor(), ComputeAmbientFactor());
        }

        GeneratorHealth ActiveGenerator()
        {
            for (int i = 0; i < GeneratorHealth.All.Count; i++)
            {
                var g = GeneratorHealth.All[i];
                if (g != null && g.IsAlive) return g;
            }
            return GeneratorHealth.All.Count > 0 ? GeneratorHealth.All[0] : null;
        }

        void UpdateDdaParameters()
        {
            var session = FinalSession.Instance;
            if (session != null && session.Profile != null)
            {
                var p = session.Profile;
                bool ddaOn = session.DdaEnabled;
                ActiveDifficulty = ddaOn ? session.Difficulty : 0.5f;
                var o = DdaModel.Output(p, ActiveDifficulty);
                FlickerScale = ddaOn ? o.blackoutFlickerScale : 1f;
                OffDurationScale = ddaOn ? o.blackoutOffScale : 1f;
                float shift = ddaOn ? o.blackoutThresholdShift : 0f;
                ThresholdFlickerLow = Mathf.Clamp(p.blackoutTierFlickerLow + shift, 0.58f, 0.90f);
                ThresholdFlickerHeavy = Mathf.Clamp(p.blackoutTierFlickerHeavy + shift, 0.34f, ThresholdFlickerLow - 0.12f);
                ThresholdChaos = Mathf.Clamp(p.blackoutTierChaos + shift * 0.5f, 0.05f, ThresholdFlickerHeavy - 0.12f);
            }
            else
            {
                ActiveDifficulty = 0.5f;
                FlickerScale = 1f;
                OffDurationScale = 1f;
                ThresholdFlickerLow = 0.75f;
                ThresholdFlickerHeavy = 0.50f;
                ThresholdChaos = 0.10f;
            }
        }

        BlackoutTier EvaluateTier(float hp)
        {
            if (hp < ThresholdChaos) return BlackoutTier.Chaos;
            if (hp < ThresholdFlickerHeavy) return BlackoutTier.FlickerHeavy;
            if (hp < ThresholdFlickerLow) return BlackoutTier.FlickerLow;
            return BlackoutTier.Normal;
        }

        void OnTierChanged(BlackoutTier oldTier, BlackoutTier newTier, GeneratorHealth gen)
        {
            float t = Time.time;

            if (newTier == BlackoutTier.FlickerLow)
            {
                // Begitu turun ke bawah 75%, segera jalankan siklus kedap-kedip -> mati sebentar -> hidup lagi
                warnPhase = WarningPhase.Idle;
                warnTimer = oldTier == BlackoutTier.Normal ? 0.15f : 2.0f;
            }
            else if (newTier == BlackoutTier.FlickerHeavy)
            {
                // Acak jadwal kedipan awal tiap lampu agar langsung tidak bersamaan sejak detik pertama
                for (int i = 0; i < trackedLights.Count; i++)
                {
                    var tl = trackedLights[i];
                    if (tl.isDirectional) continue;
                    tl.isDarkPulse = Random.value < 0.45f;
                    tl.targetFactor = tl.isDarkPulse ? Random.Range(0f, 0.18f) : Random.Range(0.65f, 1f);
                    tl.nextSwitchTime = t + Random.Range(0.02f, 0.36f);
                }
                for (int i = 0; i < trackedFixtures.Count; i++)
                {
                    var tf = trackedFixtures[i];
                    tf.isDarkPulse = Random.value < 0.45f;
                    tf.targetFactor = tf.isDarkPulse ? 0f : 1f;
                    tf.nextSwitchTime = t + Random.Range(0.02f, 0.36f);
                }
                nextAsyncBuzzTime = t + Random.Range(1.2f, 2.8f);
            }
            else if (newTier == BlackoutTier.Chaos)
            {
                RefreshNearGeneratorTowers(gen);
            }

            bool worse = (int)newTier > (int)oldTier;
            if (worse)
            {
                if (newTier == BlackoutTier.Chaos) PlayClip(powerDownClip, 0.48f);
                else PlayClip(buzzClip, 0.28f);

                if (Time.unscaledTime - lastToastTime > 6f || (int)newTier > (int)lastAnnouncedTier)
                {
                    lastToastTime = Time.unscaledTime;
                    lastAnnouncedTier = newTier;
                    switch (newTier)
                    {
                        case BlackoutTier.FlickerLow:
                            HudEvents.ShowToast("GENERATOR PROBLEM — POWER FLUCTUATION DETECTED", new Color(1f, 0.82f, 0.30f));
                            break;
                        case BlackoutTier.FlickerHeavy:
                            HudEvents.ShowToast("OUTPOST GRID UNSTABLE — PROTECT GENERATOR", new Color(1f, 0.55f, 0.20f));
                            break;
                        case BlackoutTier.Chaos:
                            HudEvents.ShowToast("CRITICAL BLACKOUT — ONLY GENERATOR TOWERS ONLINE", new Color(1f, 0.24f, 0.20f));
                            break;
                    }
                }
            }
            else if (oldTier != BlackoutTier.Normal)
            {
                PlayClip(powerUpClip, 0.32f);
                if (newTier == BlackoutTier.Normal && Time.unscaledTime - lastToastTime > 6f)
                {
                    lastToastTime = Time.unscaledTime;
                    HudEvents.ShowToast("POWER GRID STABILIZED", new Color(0.45f, 1f, 0.65f));
                }
            }

            if (FinalSession.Instance != null)
                FinalSession.Instance.Log("Power grid: " + oldTier + " → " + newTier + " (DDA flicker ×" + FlickerScale.ToString("0.00") + ", off ×" + OffDurationScale.ToString("0.00") + ")");
        }

        void EvaluateGridPower(float hp, float dt)
        {
            if (dt <= 0f) return;
            IsTotalDarkness = false;
            float t = Time.time;

            // ---- TIER 0: NORMAL (HP >= 75%) ----
            if (CurrentTier == BlackoutTier.Normal)
            {
                smoothFactor = Mathf.MoveTowards(smoothFactor, 1f, dt * 2.8f);
                CurrentGridFactor = smoothFactor;
                for (int i = 0; i < trackedLights.Count; i++)
                {
                    var tl = trackedLights[i];
                    if (tl.isDirectional) continue;
                    tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, 1f, dt * 3.2f);
                }
                for (int i = 0; i < trackedFixtures.Count; i++)
                {
                    var tf = trackedFixtures[i];
                    tf.currentFactor = tf.linkedLight != null ? tf.linkedLight.currentFactor : Mathf.MoveTowards(tf.currentFactor, 1f, dt * 3.2f);
                }
                return;
            }

            // ---- TIER 1: WARNING CYCLE (50% <= HP < 75%) ----
            // Kedap-kedip -> mati sebentar -> hidup lagi untuk menandai ada masalah di generator
            if (CurrentTier == BlackoutTier.FlickerLow)
            {
                float severity = Mathf.InverseLerp(ThresholdFlickerLow, ThresholdFlickerHeavy, hp);
                warnTimer -= dt;
                if (warnTimer <= 0f)
                {
                    switch (warnPhase)
                    {
                        case WarningPhase.Idle:
                            warnPhase = WarningPhase.Flicker;
                            warnTimer = Random.Range(0.90f, 1.45f);
                            PlayClip(buzzClip, 0.24f);
                            break;
                        case WarningPhase.Flicker:
                            warnPhase = WarningPhase.BriefOff;
                            warnTimer = Mathf.Clamp(Random.Range(0.75f, 1.30f) * OffDurationScale, 0.55f, 2.2f);
                            PlayClip(powerDownClip, 0.30f);
                            break;
                        case WarningPhase.BriefOff:
                            warnPhase = WarningPhase.Recover;
                            warnRecoverDur = 0.55f;
                            warnTimer = warnRecoverDur;
                            PlayClip(powerUpClip, 0.26f);
                            break;
                        default:
                            warnPhase = WarningPhase.Idle;
                            warnTimer = Random.Range(5.0f, 8.5f) * Mathf.Lerp(1.1f, 0.72f, severity) / Mathf.Clamp(FlickerScale, 0.6f, 1.5f);
                            break;
                    }
                }

                float sum = 0f;
                int count = 0;

                if (warnPhase == WarningPhase.Idle)
                {
                    smoothFactor = Mathf.MoveTowards(smoothFactor, 1f, dt * 5f);
                    for (int i = 0; i < trackedLights.Count; i++)
                    {
                        var tl = trackedLights[i];
                        if (tl.isDirectional) continue;
                        tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, 1f, dt * 6f);
                        sum += tl.currentFactor;
                        count++;
                    }
                }
                else if (warnPhase == WarningPhase.Flicker)
                {
                    float freq = 18f * Mathf.Clamp(FlickerScale, 0.75f, 1.45f);
                    for (int i = 0; i < trackedLights.Count; i++)
                    {
                        var tl = trackedLights[i];
                        if (tl.isDirectional) continue;
                        float p = Mathf.PerlinNoise(t * freq + tl.seed * 0.23f, 3.7f);
                        float desired = p < 0.38f ? Mathf.Lerp(0.05f, 0.28f, p / 0.38f)
                                      : p < 0.62f ? Mathf.Lerp(0.35f, 0.68f, (p - 0.38f) / 0.24f)
                                      : Mathf.Lerp(0.75f, 1.0f, (p - 0.62f) / 0.38f);
                        tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, desired, dt * 26f);
                        sum += tl.currentFactor;
                        count++;
                    }
                }
                else if (warnPhase == WarningPhase.BriefOff)
                {
                    // Mati sebentar: seluruh lampu padam
                    for (int i = 0; i < trackedLights.Count; i++)
                    {
                        var tl = trackedLights[i];
                        if (tl.isDirectional) continue;
                        tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, 0f, dt * 18f);
                        sum += tl.currentFactor;
                        count++;
                    }
                }
                else // WarningPhase.Recover: hidup lagi dengan kedipan nyala singkat
                {
                    float u = 1f - Mathf.Clamp01(warnTimer / Mathf.Max(0.05f, warnRecoverDur));
                    for (int i = 0; i < trackedLights.Count; i++)
                    {
                        var tl = trackedLights[i];
                        if (tl.isDirectional) continue;
                        float desired;
                        if (u < 0.55f)
                        {
                            float blink = Mathf.PerlinNoise(t * 28f + tl.seed * 0.31f, 9.1f);
                            desired = blink > 0.42f ? Mathf.Lerp(0.45f, 0.95f, u / 0.55f) : 0.10f;
                        }
                        else
                        {
                            desired = Mathf.Lerp(0.80f, 1f, (u - 0.55f) / 0.45f);
                        }
                        tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, desired, dt * 24f);
                        sum += tl.currentFactor;
                        count++;
                    }
                }

                float avg = count > 0 ? sum / count : (warnPhase == WarningPhase.BriefOff ? 0f : 1f);
                smoothFactor = Mathf.MoveTowards(smoothFactor, avg, dt * 18f);
                CurrentGridFactor = smoothFactor;

                for (int i = 0; i < trackedFixtures.Count; i++)
                {
                    var tf = trackedFixtures[i];
                    tf.currentFactor = tf.linkedLight != null ? tf.linkedLight.currentFactor : smoothFactor;
                }
                return;
            }

            // ---- TIER 2: ASYNC RANDOM FLICKER (10% <= HP < 50%) ----
            // Semua lampu berkedip terus-menerus secara acak dan tidak bersamaan sampai 10%
            if (CurrentTier == BlackoutTier.FlickerHeavy)
            {
                float severity = Mathf.InverseLerp(ThresholdFlickerHeavy, ThresholdChaos, hp);
                float fScale = Mathf.Clamp(FlickerScale, 0.7f, 1.5f);
                float offScale = Mathf.Clamp(OffDurationScale, 0.65f, 1.5f);
                float moveSpeed = Mathf.Lerp(22f, 38f, severity);

                if (t >= nextAsyncBuzzTime)
                {
                    nextAsyncBuzzTime = t + Random.Range(2.4f, 5.2f) / fScale;
                    PlayClip(buzzClip, Mathf.Lerp(0.12f, 0.22f, severity));
                }

                float sum = 0f;
                int count = 0;
                for (int i = 0; i < trackedLights.Count; i++)
                {
                    var tl = trackedLights[i];
                    if (tl.isDirectional) continue;

                    if (t >= tl.nextSwitchTime)
                    {
                        float darkChance = tl.isDarkPulse
                            ? Mathf.Lerp(0.18f, 0.32f, severity)   // kalau sedang gelap, besar kemungkinan nyala lagi
                            : Mathf.Lerp(0.68f, 0.84f, severity);  // kalau sedang nyala, besar kemungkinan drop gelap
                        tl.isDarkPulse = Random.value < darkChance;

                        if (tl.isDarkPulse)
                        {
                            // Sebagian besar padam total, sisanya redup berat
                            tl.targetFactor = Random.value < Mathf.Lerp(0.55f, 0.85f, severity)
                                ? 0f
                                : Random.Range(0.04f, 0.22f);
                            tl.nextSwitchTime = t + Random.Range(0.05f, Mathf.Lerp(0.36f, 0.62f, severity)) * offScale;
                        }
                        else
                        {
                            tl.targetFactor = Random.Range(Mathf.Lerp(0.62f, 0.48f, severity), 1.05f);
                            tl.nextSwitchTime = t + Random.Range(0.05f, Mathf.Lerp(0.34f, 0.20f, severity)) / fScale;
                        }
                    }

                    float jitter = (Mathf.PerlinNoise(t * (14f + severity * 10f) * fScale + tl.seed, tl.seed * 0.41f) - 0.5f) * 0.20f;
                    float desired = tl.isDarkPulse ? tl.targetFactor : Mathf.Clamp(tl.targetFactor + jitter, 0.15f, 1.08f);
                    tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, desired, dt * moveSpeed);

                    sum += tl.currentFactor;
                    count++;
                }

                for (int i = 0; i < trackedFixtures.Count; i++)
                {
                    var tf = trackedFixtures[i];
                    if (tf.linkedLight != null)
                    {
                        tf.currentFactor = tf.linkedLight.currentFactor;
                    }
                    else
                    {
                        if (t >= tf.nextSwitchTime)
                        {
                            tf.isDarkPulse = !tf.isDarkPulse;
                            tf.targetFactor = tf.isDarkPulse ? 0f : Random.Range(0.55f, 1f);
                            tf.nextSwitchTime = t + Random.Range(0.06f, 0.35f);
                        }
                        tf.currentFactor = Mathf.MoveTowards(tf.currentFactor, tf.targetFactor, dt * moveSpeed);
                    }
                }

                float avg = count > 0 ? sum / count : 0.5f;
                smoothFactor = Mathf.MoveTowards(smoothFactor, avg, dt * 16f);
                CurrentGridFactor = smoothFactor;
                return;
            }

            // ---- TIER 3: CRITICAL BLACKOUT (HP < 10%) ----
            // Semua lampu padam total kecuali 2 tower yang paling dekat dengan generator
            IsTotalDarkness = true;
            for (int i = 0; i < trackedLights.Count; i++)
            {
                var tl = trackedLights[i];
                if (tl.isDirectional) continue;
                float target = tl.isNearGeneratorTower ? 1f : 0f;
                tl.currentFactor = Mathf.MoveTowards(tl.currentFactor, target, dt * (tl.isNearGeneratorTower ? 10f : 14f));
            }
            for (int i = 0; i < trackedFixtures.Count; i++)
            {
                var tf = trackedFixtures[i];
                if (tf.isNearGeneratorTower)
                    tf.currentFactor = tf.linkedLight != null ? tf.linkedLight.currentFactor : Mathf.MoveTowards(tf.currentFactor, 1f, dt * 10f);
                else
                    tf.currentFactor = Mathf.MoveTowards(tf.currentFactor, 0f, dt * 14f);
            }
            smoothFactor = Mathf.MoveTowards(smoothFactor, 0f, dt * 14f);
            CurrentGridFactor = smoothFactor;
        }

        float ComputeDirectionalFactor()
        {
            float evDir = waveEventActive ? 0.5f : 1f;
            float dynDir;
            switch (CurrentTier)
            {
                case BlackoutTier.Normal:
                    dynDir = 1f;
                    break;
                case BlackoutTier.FlickerLow:
                    dynDir = Mathf.Lerp(0.18f, 1f, CurrentGridFactor);
                    break;
                case BlackoutTier.FlickerHeavy:
                    dynDir = Mathf.Lerp(0.32f, 0.88f, CurrentGridFactor);
                    break;
                default:
                    dynDir = 0.08f;
                    break;
            }
            return evDir * dynDir;
        }

        float ComputeAmbientFactor()
        {
            float evAmb = waveEventActive ? 0.42f : 1f;
            float dynAmb;
            switch (CurrentTier)
            {
                case BlackoutTier.Normal:
                    dynAmb = 1f;
                    break;
                case BlackoutTier.FlickerLow:
                    dynAmb = Mathf.Lerp(0.22f, 1f, CurrentGridFactor);
                    break;
                case BlackoutTier.FlickerHeavy:
                    dynAmb = Mathf.Lerp(0.36f, 0.90f, CurrentGridFactor);
                    break;
                default:
                    dynAmb = 0.14f;
                    break;
            }
            return evAmb * dynAmb;
        }

        void ApplyLighting(float dirFactor, float ambFactor)
        {
            float combinedGrid = CurrentGridFactor * waveEventFactor;
            CombinedLightFactor = combinedGrid;
            GlobalGridFactor = CurrentTier == BlackoutTier.Chaos ? 0f : combinedGrid;
            // Charge starts running when the grid first flickers or a wave blackout begins.
            if (fuseLane != LaneId.None && !lanePowerUntil.HasValue && (CurrentTier != BlackoutTier.Normal || waveEventActive))
                lanePowerUntil = Time.time + lanePowerDuration;
            var restored = PoweredLane;

            for (int i = trackedLights.Count - 1; i >= 0; i--)
            {
                var tl = trackedLights[i];
                if (tl.light == null) { trackedLights.RemoveAt(i); continue; }
                if (tl.isDirectional)
                {
                    tl.light.intensity = tl.baseIntensity * dirFactor;
                }
                else
                {
                    // Saat HP < 10%, 2 tower dekat generator tetap menyala penuh sebagai penerangan darurat terakhir
                    float ev = (CurrentTier == BlackoutTier.Chaos && tl.isNearGeneratorTower) ? 1f : waveEventFactor;
                    float factor = restored != LaneId.None && tl.lane == restored ? 1f : tl.currentFactor * ev;
                    tl.light.intensity = tl.baseIntensity * factor;
                }
            }

            if (ambientCaptured)
                RenderSettings.ambientIntensity = baseAmbient * ambFactor;

            for (int i = trackedFixtures.Count - 1; i >= 0; i--)
            {
                var tf = trackedFixtures[i];
                if (tf.renderer == null) { trackedFixtures.RemoveAt(i); continue; }
                float ev = (CurrentTier == BlackoutTier.Chaos && tf.isNearGeneratorTower) ? 1f : waveEventFactor;
                float em = restored != LaneId.None && tf.lane == restored ? 1f : Mathf.Clamp01(tf.currentFactor * ev);
                tf.renderer.GetPropertyBlock(tf.mpb);
                tf.mpb.SetColor(EmissionId, tf.baseEmission * em);
                tf.renderer.SetPropertyBlock(tf.mpb);
            }
        }

        void ApplyUniformOverride(float gridFactor, float dirFactor, float ambFactor)
        {
            float combined = gridFactor * waveEventFactor;
            CombinedLightFactor = combined;
            GlobalGridFactor = combined;

            for (int i = trackedLights.Count - 1; i >= 0; i--)
            {
                var tl = trackedLights[i];
                if (tl.light == null) { trackedLights.RemoveAt(i); continue; }
                tl.light.intensity = tl.baseIntensity * (tl.isDirectional ? dirFactor : combined);
            }
            if (ambientCaptured)
                RenderSettings.ambientIntensity = baseAmbient * ambFactor;
            for (int i = trackedFixtures.Count - 1; i >= 0; i--)
            {
                var tf = trackedFixtures[i];
                if (tf.renderer == null) { trackedFixtures.RemoveAt(i); continue; }
                tf.renderer.GetPropertyBlock(tf.mpb);
                tf.mpb.SetColor(EmissionId, tf.baseEmission * Mathf.Clamp01(combined));
                tf.renderer.SetPropertyBlock(tf.mpb);
            }
        }

        void CaptureEnvironment()
        {
            if (cachedDestruction == null)
                cachedDestruction = FindFirstObjectByType<GeneratorDestruction>();

            if (!ambientCaptured)
            {
                baseAmbient = RenderSettings.ambientIntensity;
                ambientCaptured = true;
            }

            bool addedAny = false;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null || !l.enabled || knownLights.Contains(l)) continue;
                if (ShouldIgnoreLight(l)) continue;
                knownLights.Add(l);
                float seed = (Mathf.Abs(l.GetInstanceID()) % 997) * 0.73f + trackedLights.Count * 1.91f;
                trackedLights.Add(new TrackedLight
                {
                    light = l,
                    lane = l.type == LightType.Directional ? LaneId.None : LaneAt(l.transform.position),
                    baseIntensity = l.intensity,
                    isDirectional = l.type == LightType.Directional,
                    towerRoot = l.type == LightType.Directional ? null : FindTowerRoot(l.transform),
                    seed = seed,
                    currentFactor = 1f,
                    targetFactor = 1f,
                    nextSwitchTime = Time.time + Random.Range(0.05f, 0.35f),
                });
                addedAny = true;
            }

            // Temukan fixture lampu yang memiliki material emisif (mis. bohlam tiang jalan & kaca floodlight)
            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || knownFixtures.Contains(r)) continue;
                if (!IsLampFixture(r)) continue;
                var mat = r.sharedMaterial;
                if (mat == null || !mat.HasProperty(EmissionId)) continue;
                Color em = mat.GetColor(EmissionId);
                if (em.maxColorComponent < 0.25f) continue;
                knownFixtures.Add(r);
                float seed = (Mathf.Abs(r.GetInstanceID()) % 991) * 0.67f + trackedFixtures.Count * 1.37f;
                trackedFixtures.Add(new TrackedFixture
                {
                    renderer = r,
                    baseEmission = em,
                    towerRoot = FindTowerRoot(r.transform),
                    seed = seed,
                    currentFactor = 1f,
                    targetFactor = 1f,
                    nextSwitchTime = Time.time + Random.Range(0.05f, 0.35f),
                    mpb = new MaterialPropertyBlock(),
                });
                addedAny = true;
            }

            if (addedAny)
                LinkFixturesToLights();
        }

        void LinkFixturesToLights()
        {
            for (int i = 0; i < trackedFixtures.Count; i++)
            {
                var tf = trackedFixtures[i];
                if (tf.renderer == null) continue;
                Vector3 pos = tf.renderer.bounds.center;
                TrackedLight best = null;
                float bestScore = float.MaxValue;
                for (int j = 0; j < trackedLights.Count; j++)
                {
                    var tl = trackedLights[j];
                    if (tl.light == null || tl.isDirectional) continue;
                    if (tf.towerRoot != tl.towerRoot) continue;
                    Vector3 d = tl.light.transform.position - pos;
                    float horizSq = d.x * d.x + d.z * d.z;
                    if (horizSq > 6.25f || Mathf.Abs(d.y) > 10f) continue; // maks 2.5m horizontal (cocok untuk tiang lampu tinggi & floodlight)
                    float score = horizSq + d.y * d.y * 0.15f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = tl;
                    }
                }
                tf.linkedLight = best;
                tf.lane = best?.lane ?? LaneAt(pos);
            }
        }

        /// <summary>Tentukan 2 tower yang paling dekat dengan generator agar tetap menyala saat HP &lt; 10%.</summary>
        void RefreshNearGeneratorTowers(GeneratorHealth gen)
        {
            if (gen == null) return;
            Vector3 genPos = gen.transform.position;

            int towerLightCount = 0;
            var centroids = new Dictionary<Transform, Vector3>();
            var counts = new Dictionary<Transform, int>();
            for (int i = 0; i < trackedLights.Count; i++)
            {
                var tl = trackedLights[i];
                if (tl.light == null || tl.isDirectional || tl.towerRoot == null) continue;
                towerLightCount++;
                Vector3 sum;
                int c;
                centroids.TryGetValue(tl.towerRoot, out sum);
                counts.TryGetValue(tl.towerRoot, out c);
                centroids[tl.towerRoot] = sum + tl.light.transform.position;
                counts[tl.towerRoot] = c + 1;
            }

            if (!float.IsNaN(lastGeneratorPos.x)
                && (genPos - lastGeneratorPos).sqrMagnitude < 0.25f
                && towerLightCount == lastTowerLightCount)
                return;

            lastGeneratorPos = genPos;
            lastTowerLightCount = towerLightCount;

            var towers = new List<KeyValuePair<Transform, float>>(centroids.Count);
            foreach (var kv in centroids)
            {
                Vector3 center = kv.Value / Mathf.Max(1, counts[kv.Key]);
                float dx = center.x - genPos.x;
                float dz = center.z - genPos.z;
                towers.Add(new KeyValuePair<Transform, float>(kv.Key, dx * dx + dz * dz));
            }
            towers.Sort((a, b) => a.Value.CompareTo(b.Value));

            nearGeneratorTowers.Clear();
            int keep = Mathf.Min(2, towers.Count);
            string logKey = "";
            for (int i = 0; i < keep; i++)
            {
                nearGeneratorTowers.Add(towers[i].Key);
                if (i > 0) logKey += ", ";
                logKey += towers[i].Key.name + " (" + Mathf.Sqrt(towers[i].Value).ToString("0.0") + "m)";
            }

            for (int i = 0; i < trackedLights.Count; i++)
                trackedLights[i].isNearGeneratorTower = trackedLights[i].towerRoot != null && nearGeneratorTowers.Contains(trackedLights[i].towerRoot);
            for (int i = 0; i < trackedFixtures.Count; i++)
                trackedFixtures[i].isNearGeneratorTower = trackedFixtures[i].towerRoot != null && nearGeneratorTowers.Contains(trackedFixtures[i].towerRoot);

            if (keep > 0 && logKey != lastTowerLogKey)
            {
                lastTowerLogKey = logKey;
                Debug.Log("[BLACKOUT] 2 emergency towers near generator (from " + towers.Count + " towers): " + logKey);
            }
        }

        static Transform FindTowerRoot(Transform t)
        {
            if (t == null) return null;
            // 1) Struktur standar map industrial & PCG: "<GuardTower>/Corner floodlights - four single heads/.../Outward flood beam"
            for (var cur = t; cur != null; cur = cur.parent)
            {
                if (cur.name.IndexOf("Corner floodlights", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return cur.parent != null ? cur.parent : cur;
            }
            // 2) Fallback: prefab tower individual (hindari grup/folder kontainer seperti "Exterior infrastructure - SpaceZeta lamps and guard tower")
            for (var cur = t; cur != null; cur = cur.parent)
            {
                string n = cur.name;
                if (n.IndexOf("infrastructure", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("lamps and", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("asset lampu", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (n.IndexOf("perimeter guard tower", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Corner Tower", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Tower_SingleFloodlight", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return cur;
            }
            return null;
        }

        static bool ShouldIgnoreLight(Light l)
        {
            if (l.GetComponentInParent<PlayerHealth>() != null) return true;
            if (l.GetComponentInParent<AllyBrain>() != null) return true;
            if (l.GetComponentInParent<AllyBody>() != null) return true;
            if (l.GetComponentInParent<GeneratorDestruction>() != null) return true;
            if (l.GetComponentInParent<Camera>() != null) return true;
            // Api barel bukan lampu listrik generator — biarkan cahaya apinya tetap menyala alami
            for (var t = l.transform; t != null; t = t.parent)
            {
                string n = t.name;
                if (n.IndexOf("Warm fire glow", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("BurningBarrel", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Burning barrel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        static bool IsLampFixture(Renderer r)
        {
            if (r.GetComponent<OutpostDustBeam>() != null) return false;
            if (r.GetComponentInParent<PlayerHealth>() != null) return false;
            if (r.GetComponentInParent<AllyBrain>() != null) return false;
            if (r.GetComponentInParent<EnemyHealth>() != null) return false;
            for (var t = r.transform; t != null; t = t.parent)
            {
                string n = t.name;
                if (n.IndexOf("Lamp", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Flood", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Light", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        void RestoreAll()
        {
            for (int i = 0; i < trackedLights.Count; i++)
                if (trackedLights[i].light != null) trackedLights[i].light.intensity = trackedLights[i].baseIntensity;
            if (ambientCaptured) RenderSettings.ambientIntensity = baseAmbient;
            for (int i = 0; i < trackedFixtures.Count; i++)
                if (trackedFixtures[i].renderer != null) trackedFixtures[i].renderer.SetPropertyBlock(null);
            trackedLights.Clear();
            trackedFixtures.Clear();
            knownLights.Clear();
            knownFixtures.Clear();
            nearGeneratorTowers.Clear();
        }

        // ---------------------------------------------------------------- audio sintetis listrik

        void BuildAudio()
        {
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0f;

            buzzClip = SynthesizeBuzz(0.28f);
            powerDownClip = SynthesizeSweep(0.75f, 240f, 46f, 0.26f);
            powerUpClip = SynthesizeSweep(0.55f, 65f, 220f, 0.18f);
        }

        void PlayClip(AudioClip clip, float volume)
        {
            if (audioSrc == null || clip == null || AudioListener.pause) return;
            audioSrc.volume = Outpost.UI.GameOptions.ActiveSfxVolume;
            audioSrc.PlayOneShot(clip, volume);
        }

        static AudioClip SynthesizeBuzz(float duration)
        {
            const int rate = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
            var clip = AudioClip.Create("PowerBuzz", len, 1, rate, false);
            var data = new float[len];
            var rng = new System.Random(4207);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Sin(Mathf.PI * i / len);
                float hum = Mathf.Sin(t * Mathf.PI * 2f * 100f) * 0.45f + Mathf.Sin(t * Mathf.PI * 2f * 200f) * 0.25f;
                float crackle = ((float)rng.NextDouble() * 2f - 1f) * (rng.NextDouble() > 0.78 ? 0.85f : 0.12f);
                data[i] = (hum + crackle) * env * 0.22f;
            }
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip SynthesizeSweep(float duration, float startHz, float endHz, float gain)
        {
            const int rate = 22050;
            int len = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
            var clip = AudioClip.Create("PowerSweep", len, 1, rate, false);
            var data = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float hz = Mathf.Lerp(startHz, endHz, u * u);
                phase += hz * Mathf.PI * 2f / rate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.65f));
                data[i] = (Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2f) * 0.3f) * env * gain;
            }
            clip.SetData(data, 0);
            return clip;
        }
    }
}
