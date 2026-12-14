using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Outpost.UI;

namespace Outpost.Final
{
    /// <summary>
    /// Final Operation uses the same adaptive session on either defense map.
    /// </summary>
    public static class FinalMode
    {
        public enum Map { Industrial, Procedural }
        public static Map SelectedMap { get; set; }
        public static bool Active { get; set; }
        public static int? PendingSeed { get; set; }
        /// <summary>Difficulty yang dibawa ke percobaan berikutnya (ENTER setelah kalah/menang). Null = pakai startDifficulty.</summary>
        public static float? CarriedDifficulty { get; set; }
        static readonly List<int> history = new List<int>();
        public static IReadOnlyList<int> SeedHistory { get { return history; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ResetSelection();
            history.Clear();
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        static void ResetSelection()
        {
            Active = false;
            SelectedMap = Map.Industrial;
            PendingSeed = null;
            CarriedDifficulty = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == GameMenu.MenuScene) ResetSelection();
            else if (scene.path == GameMenu.GameScene && Active)
            {
                if (SelectedMap == Map.Procedural)
                    PCG.PcgSession.Install(scene, NextSeed(FinalProfile.Load()));
                var go = new GameObject("Final Session");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.AddComponent<FinalSession>();
                go.AddComponent<FinalViperOrders>();
            }
        }

        public static int NextSeed(FinalProfile profile)
        {
            int seed;
            if (PendingSeed.HasValue) { seed = PendingSeed.Value; PendingSeed = null; }
            else if (profile == null || profile.useRandomSeed) seed = System.Environment.TickCount & 0x7fffff;
            else seed = profile.seed;
            history.Remove(seed);
            history.Insert(0, seed);
            if (history.Count > 8) history.RemoveAt(history.Count - 1);
            return seed;
        }
    }
}
