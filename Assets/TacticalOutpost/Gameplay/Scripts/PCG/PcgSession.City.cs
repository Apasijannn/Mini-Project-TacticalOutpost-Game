using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Outpost.Enemy;
using Outpost.Env;
using Outpost.Final;
using Outpost.Player;
using Outpost.UI;

namespace Outpost.PCG
{
    /// <summary>Blackout City: same gameplay hand-over as the procedural arena, but the level is an authored scene whose barricades, flanks and caches are generated.</summary>
    public sealed partial class PcgSession
    {
        public CityMap City { get; private set; }
        bool layoutBusy;

        IEnumerator StartCity()
        {
            var scene = SceneManager.GetSceneByPath(CityMap.ScenePath);
            if (!scene.isLoaded)
            {
                SceneLoadingOverlay.SetProgress(0.40f, "LOADING DEAD DISTRICT...");
                var loading = SceneManager.LoadSceneAsync(CityMap.ScenePath, LoadSceneMode.Additive);
                if (loading == null) { Debug.LogError("[CITY] Scene is not in the build settings: " + CityMap.ScenePath, this); SceneLoadingOverlay.Finish(); yield break; }
                while (!loading.isDone)
                {
                    SceneLoadingOverlay.SetProgress(0.40f + Mathf.Clamp01(loading.progress / 0.9f) * 0.30f, "LOADING DEAD DISTRICT...");
                    yield return null;
                }
                scene = SceneManager.GetSceneByPath(CityMap.ScenePath);
            }
            SceneManager.SetActiveScene(scene);
            City = scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<CityMap>(true)).FirstOrDefault(c => c != null);
            if (City == null) { Debug.LogError("[CITY] CityMap component is missing.", this); SceneLoadingOverlay.Finish(); yield break; }
            foreach (var t in gameScene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
                if (t.name == "Approach lane invisible walls") t.gameObject.SetActive(false);

            Seed = finalMapSeed.Value;
            profile = Instantiate(profile);
            profile.supplyMinRadius = 9; profile.supplyMaxRadius = 48; profile.supplySpacing = 12;
            Arena = CityArena();
            var session = FinalProfile.Load();
            SceneLoadingOverlay.SetProgress(0.76f, "GENERATING STREET BARRICADES...");
            yield return LayoutCity(1, FinalMode.CarriedDifficulty ?? (session.ddaEnabled ? session.startDifficulty : .5f), new Vector3[0], null);
            ApplyToScene(Arena);
            // Endless survival: the city has no generator. Its health, bar and attack ring stay out of the game.
            var generator = FindInGame<GeneratorHealth>(); if (generator != null) generator.gameObject.SetActive(false);
            var area = FindInGame<PlayArea>(); if (area != null) { area.min = City.playMin; area.max = City.playMax; }
            var minimap = FindInGame<MinimapController>(); if (minimap != null) { minimap.mapCenter = new Vector3(-8, 0, 0); minimap.largeCamSize = 74; minimap.sunBoost = .75f; }   // wet paving is brighter from above than the outpost asphalt

            SceneLoadingOverlay.SetProgress(0.88f, "INITIALIZING SQUAD & ARMORY...");
            Random.InitState(Seed);
            systems.SetActive(true);
            DynamicBlackoutSystem.EnsureInstalled();
            Ready = true;
            yield return null;
            var fps = FindInGame<FpsController>();
            if (fps != null && fps.isActiveAndEnabled) fps.Teleport(Arena.playerSpawn + Vector3.up * .1f, Arena.playerYaw);
            subscribed = WaveDirector.Instance;
            if (subscribed != null) { subscribed.OnWaveStarted += OnWaveStarted; subscribed.OnDefeat += OnDefeat; }
        }

        PcgArena CityArena()
        {
            var a = Template();
            a.profile = profile; a.seed = Seed; a.root = City.transform; a.layoutRoot = City.layoutRoot; a.half = 92;
            a.generatorTemplate = City.generator.gameObject;
            a.generatorBounds = PcgArena.Measure(City.generator.gameObject);
            a.generatorPos = a.generatorBounds.center; a.groundY = a.generatorBounds.min.y + .08f; a.generatorPos.y = a.groundY;
            a.playerSpawn = City.playerSpawn.position; a.playerYaw = City.playerSpawn.eulerAngles.y;
            foreach (var l in City.lanes) a.gates.Add(new PcgGate { lane = l.lane, center = l.gate, inward = l.inward, along = Vector3.Cross(Vector3.up, l.inward), halfWidth = 5 });
            a.connected = true;
            return a;
        }

        IEnumerator LayoutCity(int wave, float difficulty, IReadOnlyList<Vector3> people, Camera view)
        {
            layoutBusy = true;
            yield return City.Generate(Seed, wave, difficulty, Arena.normalFilter, Arena.bossFilter, people, view);
            foreach (var l in City.lanes) Arena.spawnPositions[l.lane] = City.SpawnPositions(l);
            profile.cachesPerWave = CityMap.SupplyCount(difficulty);
            layoutBusy = false;
            Debug.Log("[CITY] seed " + Seed + " · " + City.Summary() + " · hash " + City.LayoutHash(), this);
        }

        /// <summary>DDA output of the finished wave decides the next street layout.</summary>
        internal void RefreshCity(int wave, float difficulty)
        {
            if (City == null || layoutBusy || City.LayoutWave == wave && Mathf.Approximately(City.LayoutDifficulty, difficulty)) return;
            StartCoroutine(Refresh(wave, difficulty));
        }

        IEnumerator Refresh(int wave, float difficulty)
        {
            var people = EnemyHealth.Alive.Where(e => e != null).Select(e => e.transform.position).Concat(AllyBrain.All.Select(a => a.transform.position)).ToList();
            if (PlayerHealth.Instance != null) people.Add(PlayerHealth.Instance.transform.position);
            yield return LayoutCity(wave, difficulty, people, Camera.main);
            PlaceSpawns(Arena);
            if (FinalSession.Instance != null) FinalSession.Instance.RefreshTactical();
        }

        /// <summary>Acceptance run: every seed at three difficulties must keep all lanes connected. Writes Docs/Final/CityLayoutResults.md.</summary>
        public IEnumerator ValidateCity(int seeds)
        {
            while (layoutBusy) yield return null;
            int wave = City.LayoutWave; float was = City.LayoutDifficulty; var none = new Vector3[0];
            var text = new StringBuilder("# Blackout City: layout validation\n\nGenerated in Play Mode. A layout passes when the player, all seven entry points per lane, the boss route and every open flank have a complete NavMesh path to the generator.\n\n| Difficulty | Seeds | Passed | Fallback | Barricades (avg) | Open flanks | Caches | Attempts (avg / max) | Different layouts |\n|---:|---:|---:|---:|---:|---:|---:|---:|---:|\n");
            foreach (float d in new[] { 0f, .5f, 1f })
            {
                int pass = 0, fallback = 0, max = 0; float bars = 0, tries = 0; var hashes = new HashSet<int>();
                for (int s = 1; s <= seeds; s++)
                {
                    yield return City.Generate(s, 1, d, Arena.normalFilter, Arena.bossFilter, none, null);
                    if (City.Valid) pass++; if (City.Fallback) fallback++; bars += City.Barricades; tries += City.Attempts; max = Mathf.Max(max, City.Attempts); hashes.Add(City.LayoutHash());
                }
                text.AppendLine("| " + d.ToString("0.0") + " | " + seeds + " | " + pass + " | " + fallback + " | " + (bars / seeds).ToString("0.0") + " | " + CityMap.FlankCount(d) + " | " + CityMap.SupplyCount(d) + " | " + (tries / seeds).ToString("0.0") + " / " + max + " | " + hashes.Count + " |");
            }
            yield return City.Generate(500, 1, .5f, Arena.normalFilter, Arena.bossFilter, none, null); int first = City.LayoutHash();
            yield return City.Generate(501, 1, .5f, Arena.normalFilter, Arena.bossFilter, none, null);
            yield return City.Generate(500, 1, .5f, Arena.normalFilter, Arena.bossFilter, none, null);
            text.AppendLine("\nReproducibility: seed 500 twice gives hash " + first + " and " + City.LayoutHash() + (first == City.LayoutHash() ? " (identical)." : " (DIFFERENT)."));
            yield return LayoutCity(wave, was, none, null); PlaceSpawns(Arena);
            if (Application.isEditor) File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Docs", "Final", "CityLayoutResults.md")), text.ToString());
            Debug.Log("[CITY] validation\n" + text, this);
        }
    }
}
