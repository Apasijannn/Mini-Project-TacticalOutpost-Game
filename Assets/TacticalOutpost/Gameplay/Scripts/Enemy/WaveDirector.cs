using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Outpost.Env;
using Outpost.Player;
using Outpost.UI;
using TMPro;

namespace Outpost.Enemy
{
    /// <summary>
    /// Alur wave: Wave 1 -> 2 -> 3. Zombie muncul dari lane map industrial secara bergiliran dengan jumlah
    /// Wave berikutnya saat clear atau timer habis. Wave final menambah satu boss di setiap lane.
    /// Menang: wave terakhir (termasuk boss) habis. Kalah: generator hancur (atau player gugur, ditangani FpsHud).
    /// Semua angka bisa diubah di Inspector (objek "WaveDirector").
    /// </summary>
    public class WaveDirector : MonoBehaviour
    {
        [Serializable]
        public class Wave
        {
            public int perSide = 5;      // nama field repo dipertahankan agar data tetap kompatibel; total = perSide x 2, dibagi ke seluruh lane
            public bool boss;            // true = tambah satu boss di tiap lane
        }

        public enum Phase { Waiting, Banner, Spawning, Fighting, Cleared, Victory, Defeat }

        [Header("Sumber musuh")]
        public EnemyCatalog catalog;

        [Header("Daftar wave (urutan = Wave 1, 2, 3 ...)")]
        public Wave[] waves =
        {
            new Wave { perSide = 12 },
            new Wave { perSide = 18 },
            new Wave { perSide = 24, boss = true },
        };

        [Header("Waktu (detik)")]
        public float firstWaveDelay = 6f;
        [Min(10f)] public float waveInterval = 60f;
        public float bannerTime = 3f;
        public float spawnInterval = 0.45f;     // jeda antar zombie, lane bergiliran
        public float bossDelay = 3.5f;          // jeda setelah zombie terakhir muncul sampai boss muncul

        [Header("Boss")]
        public string bossVariantId = "boss_v1";    // id varian di EnemyCatalog; kosong = acak
        public float bossScale = 2f;                // ukuran akhir boss dibanding zombie biasa (x2)

        public static WaveDirector Instance { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public int CurrentWave { get; private set; }
        public int TotalWaves { get { return waves != null ? waves.Length : 0; } }
        public int EnemiesAlive
        {
            get { int n = 0; foreach (var e in tracked) if (e != null && !e.IsDead) n++; return n; }
        }

        internal Outpost.Final.SurvivalRun Survival { get; set; }
        internal event Action<int> OnWavePreparing;
        internal Wave Definition(int n) => waves[(n - 1) % waves.Length];
        internal bool EndingCinematic => cinematic;
        internal void Extract()
        {
            if (Survival == null || ended) return;
            StopAllCoroutines();
            Victory();
            Time.timeScale = 0;
        }
        public event Action<int> OnWaveStarted;
        public event Action<int> OnWaveCleared;
        public event Action OnVictory;
        public event Action OnDefeat;
        internal event Action OnIntermission;
        internal float IntermissionSeconds { get; set; }
        internal IReadOnlyList<EnvSpawnPoint> SpawnPoints => spawnPoints;

        readonly List<EnemyHealth> tracked = new List<EnemyHealth>();
        readonly List<EnvSpawnPoint> spawnPoints = new List<EnvSpawnPoint>();
        PlayerHealth playerHealth;

        Canvas canvas;
        CanvasGroup hudVisibility;
        TMP_Text waveText, countText, bannerText, subText, endText;
        MilitaryText bannerTyping, subTyping, endTyping;
        Image endPanel, bannerEdge, endEdge, gridBar;
        HudFade bannerBack;
        TMP_Text gridLabel;
        int shownWave = -1, shownAlive = -1, shownSeconds = -2, shownGrid = -1;
        Image bossGlow;
        Sprite bossGlowSprite;
        bool dangerBanner;
        float bannerUntil, bannerStart;
        string bannerTitle = "";
        bool ended;
        bool cinematic;
        float nextWaveAt = -1f;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            BuildUi();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (bossGlowSprite != null) { Destroy(bossGlowSprite.texture); Destroy(bossGlowSprite); }
            Time.timeScale = 1f;
        }

        void Start()
        {
            CollectSpawnPoints();
            playerHealth = PlayerHealth.Instance;
            if (playerHealth != null) playerHealth.OnDied += OnPlayerDied;
            foreach (var g in GeneratorHealth.All) g.OnDestroyed += OnGeneratorDestroyed;
            StartCoroutine(Run());
        }

        void OnDisable()
        {
            foreach (var g in GeneratorHealth.All) if (g != null) g.OnDestroyed -= OnGeneratorDestroyed;
            if (playerHealth != null) playerHealth.OnDied -= OnPlayerDied;
        }

        void CollectSpawnPoints()
        {
            spawnPoints.Clear();
            foreach (var p in FindObjectsByType<EnvSpawnPoint>(FindObjectsSortMode.None))
                if (p.group == "Enemy") spawnPoints.Add(p);
            if (spawnPoints.Count == 0) FailSpawn("No enemy routes are configured for the industrial map.");
        }

        // ---------------------------------------------------------------- alur

        IEnumerator Run()
        {
            if (ended) yield break;
            CurrentPhase = Phase.Waiting;
            yield return Countdown("READY", firstWaveDelay, "First contact in");
            for (int w = 0; Survival != null || w < waves.Length; w++)
            {
                if (ended) yield break;
                CurrentWave = w + 1;
                tracked.RemoveAll(e => e == null || e.IsDead);
                var def = Definition(CurrentWave);
                bool final = Survival == null && w == waves.Length - 1;
                OnWavePreparing?.Invoke(CurrentWave);
                if (Survival != null) Survival.BeginRound(CurrentWave, def);
                nextWaveAt = final ? -1f : Time.time + Mathf.Max(waveInterval, bannerTime + spawnInterval * def.perSide * 2 + 1f);
                CurrentPhase = Phase.Banner;
                Banner(final ? "FINAL WAVE" : "WAVE " + CurrentWave, def.perSide * 2 + (def.boss && Survival != null ? " incoming. Boss contact expected." : " zombies incoming. Hold the line!"), bannerTime);
                yield return new WaitForSeconds(bannerTime);
                if (ended) yield break;
                CurrentPhase = Phase.Spawning;
                if (OnWaveStarted != null) OnWaveStarted(CurrentWave);
                yield return SpawnWave(def);
                if (ended) yield break;
                CurrentPhase = Phase.Fighting;
                while (!ended && EnemiesAlive > 0 && (final || Time.time < nextWaveAt))
                    yield return new WaitForSeconds(0.25f);
                if (ended) yield break;
                if (EnemiesAlive == 0 && OnWaveCleared != null) OnWaveCleared(CurrentWave);
                if (Survival != null && !ended) Survival.Recover(CurrentWave, EnemiesAlive);
                if (!final && !ended && IntermissionSeconds > 0f)
                {
                    CurrentPhase = Phase.Cleared;
                    nextWaveAt = Time.time + IntermissionSeconds;
                    OnIntermission?.Invoke();
                    if (Survival != null)
                    {
                        while (!ended && Time.time < nextWaveAt) yield return null;
                        Survival.CloseRecovery();
                    }
                    else yield return Countdown("RESUPPLY", IntermissionSeconds, "Next wave in");
                }
            }
            Victory();
        }

        IEnumerator Countdown(string title, float seconds, string prompt)
        {
            float end = Time.time + seconds;
            while (Time.time < end && !ended)
            {
                int left = Mathf.CeilToInt(end - Time.time);
                Banner(title, prompt + " " + left + "s. Get ready.", 1.2f);
                yield return new WaitForSeconds(0.25f);
            }
        }

        IEnumerator SpawnWave(Wave def)
        {
            var lanes = spawnPoints.GroupBy(p => p.lane).Select(g => Shuffled(g.ToList())).ToArray();
            if (lanes.Length == 0) { FailSpawn("No enemy approach lanes are available."); yield break; }
            for (int i = 0; i < def.perSide * 2; i++)
            {
                if (ended) yield break;
                if (Survival != null)
                {
                    while (!ended && EnemiesAlive >= Survival.PopulationLimit) yield return new WaitForSeconds(.25f);
                    if (ended) yield break;
                }
                var lane = lanes[i % lanes.Length];
                SpawnOne(lane[(i / lanes.Length) % lane.Count], EnemyKind.Normal);
                yield return new WaitForSeconds(Survival == null ? spawnInterval : Survival.SpawnDelay(i, def.perSide * 2, spawnInterval));
            }
            if (def.boss)
            {
                if (Survival != null)
                {
                    lanes = lanes.OrderBy(_ => UnityEngine.Random.value).Take(Survival.BossCount).ToArray();
                    Survival.BossWarning();
                }
                Banner(lanes.Length > 1 ? "BOSSES INBOUND" : "BOSS INBOUND", GeneratorHealth.All.Count > 0 ? "Heavy contact approaching. Protect the generator!" : "Heavy contact approaching. Keep moving!", Mathf.Max(3f, bossDelay), true);
                yield return new WaitForSeconds(bossDelay);
                if (ended) yield break;
                foreach (var lane in lanes)
                {
                    if (ended) yield break;
                    SpawnOne(lane[0], EnemyKind.Boss);
                }
            }
        }

        void SpawnOne(EnvSpawnPoint point, EnemyKind kind)
        {
            if (catalog == null) { FailSpawn("Enemy catalog is not assigned."); return; }
            EnemyVariant v = null;
            if (kind == EnemyKind.Boss && !string.IsNullOrEmpty(bossVariantId))
                foreach (var x in catalog.variants) if (x != null && x.id == bossVariantId && x.prefab != null) { v = x; break; }
            int tier = Survival != null ? Mathf.Min(3, CurrentWave) : CurrentWave;
            if (v == null) v = catalog.Pick(kind, kind == EnemyKind.Boss ? Mathf.Max(3, tier) : tier);
            if (v == null) { FailSpawn("Enemy variant is unavailable: " + kind); return; }

            Vector2 jitter = UnityEngine.Random.insideUnitCircle * 0.6f;
            var go = EnemyDebugSpawner.SpawnAt(v.prefab, point.transform.position + new Vector3(jitter.x, 0f, jitter.y));
            if (go == null) { FailSpawn("Enemy entry point is outside the navigation surface: " + point.name); return; }
            go.transform.rotation = point.transform.rotation;
            var hp = go.GetComponent<EnemyHealth>();
            if (hp == null) { Destroy(go); FailSpawn("Enemy prefab has no health component."); return; }
            if (kind == EnemyKind.Boss && hp.config != null)
                go.transform.localScale = Vector3.one * (bossScale / Mathf.Max(0.01f, hp.config.visualScale));
            tracked.Add(hp);
        }

        void FailSpawn(string message)
        {
            Debug.LogError("[WaveDirector] " + message, this);
            ended = true; CurrentPhase = Phase.Defeat;
            ShowEnd("DEPLOYMENT FAILED", "Enemy routes are unavailable. Press ENTER to try again.", new Color(0.35f, 0f, 0f, 0.7f));
            StopControls();
            Time.timeScale = 0f;
        }

        void OnPlayerDied()
        {
            if (ended) return;
            ended = true; CurrentPhase = Phase.Defeat;
            if (OnDefeat != null) OnDefeat();
            StopControls();
            if (PlayerDeathView.Instance != null) { Time.timeScale = 1f; PlayerDeathView.Instance.Begin(); }
            else Time.timeScale = 0f;
        }

        List<EnvSpawnPoint> Shuffled(List<EnvSpawnPoint> src)
        {
            var l = new List<EnvSpawnPoint>(src);
            for (int i = l.Count - 1; i > 0; i--) { int k = UnityEngine.Random.Range(0, i + 1); var t = l[i]; l[i] = l[k]; l[k] = t; }
            return l;
        }

        // ---------------------------------------------------------------- akhir permainan

        void OnGeneratorDestroyed(GeneratorHealth g)
        {
            if (ended) return;
            ended = true; CurrentPhase = Phase.Defeat;
            if (OnDefeat != null) OnDefeat();
            StopControls();
            var destruction = GetComponent<GeneratorDestruction>();
            if (destruction != null && destruction.explosion != null) StartCoroutine(GeneratorEnding(destruction, g));
            else { ShowEnd("OUTPOST LOST", "The generator is down. Press ENTER to try again.", new Color(0.35f, 0f, 0f, 0.7f)); Time.timeScale = 0f; }
        }
        IEnumerator GeneratorEnding(GeneratorDestruction destruction, GeneratorHealth generator)
        {
            cinematic = true;
            yield return destruction.Play(generator);
            canvas.gameObject.SetActive(true);
            ShowEnd("BLACKOUT", "The outpost has fallen. Press ENTER to try again.", new Color(.02f, .025f, .03f, .35f));
            Time.timeScale = 0f; cinematic = false;
        }

        void Victory()
        {
            if (ended) return;
            ended = true; CurrentPhase = Phase.Victory;
            if (OnVictory != null) OnVictory();
            if (Survival == null) ShowEnd("OUTPOST SECURED", "You held the line. Press ENTER to play again.", new Color(0f, 0.18f, 0.05f, 0.6f));
            StopControls();
        }

        void StopControls()
        {
            var hp = PlayerHealth.Instance;
            var c = hp != null ? hp.GetComponent<FpsController>() : null;
            if (c != null) c.InputEnabled = false;
            FpsController.LockCursor(false);
        }

        // ---------------------------------------------------------------- UI

        void Banner(string title, string sub, float seconds, bool danger = false)
        {
            if (bannerText == null) return;
            dangerBanner = danger;
            bannerText.color = danger ? new Color(1f, 0.18f, 0.12f, 0f) : new Color(.98f, .975f, .94f, 0f);
            subText.color = danger ? new Color(1f, 0.85f, 0.8f, 0f) : new Color(1f, 1f, 1f, 0f);
            if (title != bannerTitle)
            {
                bannerTitle = title; bannerStart = Time.unscaledTime;
                bannerTyping.Speak(title); subTyping.Speak(sub);
            }
            else subTyping.Instant(sub);
            bannerUntil = Time.unscaledTime + Mathf.Max(0.3f, seconds);
        }

        void ShowEnd(string title, string sub, Color panel)
        {
            if (endPanel == null) return;
            endPanel.color = new Color(HudStyle.Panel.r, HudStyle.Panel.g, HudStyle.Panel.b, .72f); endPanel.enabled = true;
            endEdge.color = title == "OUTPOST SECURED" ? HudStyle.Amber : HudStyle.Danger; endEdge.enabled = true;
            endText.enabled = true; endTyping.Speak(title + "\n<size=24>" + sub + "</size>");
            bannerUntil = 0f;
        }

        TMP_Text MakeText(string n, Transform parent, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box, bool mono = false)
        {
            return HudStyle.Text(n, parent, size, align, anchor, pos, box, mono);
        }

        void BuildUi()
        {
            var cg = new GameObject("WaveHUD", typeof(Canvas), typeof(CanvasScaler));
            cg.transform.SetParent(transform, false);
            canvas = cg.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 60;
            hudVisibility = cg.AddComponent<CanvasGroup>();
            var sc = cg.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var right = Vector2.one;
            var objective = HudStyle.Fade("Defense", cg.transform, right, new Vector2(-48,-42), new Vector2(435, 146)).transform;
            objective.localRotation = Quaternion.Euler(0,0,1.55f);
            HudStyle.Box("Wave seam",objective,right,new Vector2(-24,-82),new Vector2(286,1),HudStyle.Rule);
            HudStyle.Box("Accent", objective, right, Vector2.zero, new Vector2(4,146), HudStyle.Amber);
            waveText = MakeText("WaveText", objective, 40, TextAnchor.MiddleRight, right, new Vector2(-23,-5), new Vector2(370,49));
            waveText.characterSpacing = 4;
            countText = MakeText("CountText", objective, 19, TextAnchor.MiddleRight, right, new Vector2(-24,-52), new Vector2(355,27), true);
            var track = HudStyle.Box("Grid track", objective, right, new Vector2(-24,-122), new Vector2(286,7), new Color(1,1,1,.24f));
            gridBar = HudStyle.Box("Integrity", track.transform, right, Vector2.zero, new Vector2(286,7), HudStyle.Amber);
            gridLabel = MakeText("Grid", objective, 22, TextAnchor.MiddleRight, right, new Vector2(-24,-85), new Vector2(340,32));
            gridLabel.characterSpacing = 5;
            var glow = new GameObject("BossWarningGlow", typeof(RectTransform), typeof(Image));
            glow.transform.SetParent(cg.transform, false);
            var gr = (RectTransform)glow.transform;
            gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.72f);
            gr.sizeDelta = new Vector2(1100, 220); gr.anchoredPosition = new Vector2(0, 0);
            var texture = new Texture2D(64, 16, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 16; y++) for (int x = 0; x < 64; x++)
            {
                float u = (x + 0.5f - 32f) / 32f, v = (y + 0.5f - 8f) / 8f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(u * u + v * v))));
            }
            texture.Apply();
            bossGlowSprite = Sprite.Create(texture, new Rect(0, 0, 64, 16), new Vector2(0.5f, 0.5f));
            bossGlow = glow.GetComponent<Image>(); bossGlow.sprite = bossGlowSprite;
            bossGlow.raycastTarget = false; bossGlow.color = Color.clear;
            var bannerAnchor = new Vector2(.5f, .72f);
            bannerBack = HudStyle.Fade("Transmission", cg.transform, bannerAnchor, Vector2.zero, new Vector2(880, 115));
            bannerBack.color = Color.clear;
            bannerEdge = HudStyle.Box("Transmission edge", bannerBack.transform, new Vector2(.5f,1), Vector2.zero, new Vector2(200, 3), Color.clear);
            bannerText = MakeText("Banner", cg.transform, 56, TextAnchor.MiddleCenter, bannerAnchor, new Vector2(0, 19), new Vector2(766, 70));
            bannerText.characterSpacing = 7;
            subText = MakeText("BannerSub", cg.transform, 24, TextAnchor.MiddleCenter, bannerAnchor, new Vector2(0, -31), new Vector2(750, 37), false);
            bannerText.transform.localRotation = Quaternion.Euler(0,0,-1.5f);
            bannerTyping = bannerText.gameObject.AddComponent<MilitaryText>(); subTyping = subText.gameObject.AddComponent<MilitaryText>();
            bannerText.color = new Color(.98f, .975f, .94f, 0f); subText.color = new Color(1f, 1f, 1f, 0f);

            var pgo = new GameObject("EndPanel", typeof(RectTransform), typeof(Image));
            pgo.transform.SetParent(cg.transform, false);
            var pr = (RectTransform)pgo.transform; pr.anchorMin = Vector2.zero; pr.anchorMax = Vector2.one; pr.offsetMin = pr.offsetMax = Vector2.zero;
            endPanel = pgo.GetComponent<Image>(); endPanel.raycastTarget = false; endPanel.enabled = false;
            endEdge = HudStyle.Box("End orange edge", cg.transform, new Vector2(.5f, .5f), new Vector2(0, 117), new Vector2(560, 3), HudStyle.Amber); endEdge.enabled = false;
            endText = MakeText("EndText", cg.transform, 64, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200, 200));
            endTyping = endText.gameObject.AddComponent<MilitaryText>();
            endText.enabled = false;
        }

        void Update()
        {
            if (hudVisibility != null) hudVisibility.alpha = MinimapController.Instance != null && MinimapController.Instance.IsLarge ? 0 : 1;
            int alive = EnemiesAlive;
            int seconds = nextWaveAt > 0 ? Mathf.Max(0, Mathf.CeilToInt(nextWaveAt - Time.time)) : -1;
            if (shownWave != CurrentWave || shownAlive != alive || shownSeconds != seconds)
            {
                shownWave = CurrentWave;
                shownAlive = alive;
                shownSeconds = seconds;
                waveText.text = CurrentWave > 0 ? $"WAVE  <color=#FF913D>{CurrentWave:00}</color><size=23> / {TotalWaves:00}</size>" : "OUTPOST DEFENSE";
                if (Survival != null)
                    waveText.text = CurrentWave == 0 ? "ENDLESS SURVIVAL" :
                        $"<size=22>ENDLESS    /    </size>WAVE  <color=#FF913D>{CurrentWave:00}</color>";
                countText.text = CurrentWave == 0 ? (GeneratorHealth.All.Count > 0 ? "PROTECT THE GENERATOR" : "SURVIVE THE NIGHT") :
                    $"CONTACTS {alive:00}   /   " + (seconds >= 0 ? $"NEXT {seconds / 60:00}:{seconds % 60:00}" : "FINAL WAVE");
                if (Survival != null && CurrentPhase == Phase.Spawning && seconds == 0)
                    countText.text = $"CONTACTS {alive:00}   /   INBOUND {Survival.RemainingNormal:00}";
            }
            if (gridLabel.gameObject.activeSelf && GeneratorHealth.All.Count == 0 && Survival != null)
            {
                gridLabel.gameObject.SetActive(false);                      // endless city: no generator bar
                gridBar.transform.parent.gameObject.SetActive(false);
            }
            if (GeneratorHealth.All.Count > 0 && GeneratorHealth.All[0] != null)
            {
                int percent = Mathf.CeilToInt(GeneratorHealth.All[0].Fraction * 100);
                if (percent != shownGrid)
                {
                    shownGrid = percent;
                    gridLabel.text = $"GENERATOR    {percent}%";
                    gridBar.rectTransform.sizeDelta = new Vector2(286f * percent / 100, 7);
                    gridBar.color = percent < 30 ? HudStyle.Danger : HudStyle.Amber;
                    gridLabel.color = percent < 30 ? HudStyle.Danger : HudStyle.Ivory;
                }
            }
            if (bannerText != null)
            {
                if (GameMenu.Instance != null && GameMenu.Instance.IsPaused) { bannerUntil += Time.unscaledDeltaTime; bannerStart += Time.unscaledDeltaTime; }
                float left = bannerUntil - Time.unscaledTime;
                float a = left <= 0f ? 0f : Mathf.Clamp01(Mathf.Min(left / 0.4f, (Time.unscaledTime - bannerStart) / 0.25f));
                var c = bannerText.color; c.a = a; bannerText.color = c;
                var c2 = subText.color; c2.a = a; subText.color = c2;
                bannerBack.color = new Color(HudStyle.Panel.r, HudStyle.Panel.g, HudStyle.Panel.b, .78f * a);
                bannerEdge.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(62,240,Mathf.SmoothStep(0,1,(Time.unscaledTime-bannerStart)*3)),3);
                var edgeColor = dangerBanner ? HudStyle.Danger : HudStyle.Amber; edgeColor.a = a; bannerEdge.color = edgeColor;
                if (bossGlow != null)
                    bossGlow.color = new Color(0.65f, 0.005f, 0.005f, dangerBanner ? a * (0.38f + 0.08f * Mathf.Sin((Time.unscaledTime - bannerStart) * 5f)) : 0f);
            }
            if (ended && !cinematic)
            {
                if (PlayerDeathView.Instance != null && PlayerDeathView.Instance.IsActive && !PlayerDeathView.Instance.Settled) return;
                var kb = Keyboard.current;
                if (Survival != null && !Survival.ReportVisible) return;
                if (Survival != null && kb != null && kb.bKey.wasPressedThisFrame)
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene(GameMenu.MenuScene);
                    return;
                }
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene(gameObject.scene.buildIndex);
                }
            }
        }
    }
}
