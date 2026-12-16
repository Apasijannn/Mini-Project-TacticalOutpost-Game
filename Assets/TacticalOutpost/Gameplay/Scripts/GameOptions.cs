using System;
using System.Collections.Generic;
using Outpost.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Outpost.UI
{
    public enum DisplayMode
    {
        Fullscreen = 0,
        Borderless = 1,
        Windowed = 2
    }

    public static class GameOptions
    {
        const string Prefix = "Outpost.Settings.";

        public static float Volume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Volume", 1f));
        public static float MusicVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "MusicVolume", 1f));
        public static float SfxVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "SfxVolume", 1f));
        public static float Sensitivity => Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Sensitivity", .11f), .04f, .3f);
        public static float FieldOfView => Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Fov", 70f), 60f, 100f);
        public static DisplayMode DefaultDisplayMode
        {
            get
            {
                if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen) return DisplayMode.Fullscreen;
                if (Screen.fullScreenMode == FullScreenMode.Windowed) return DisplayMode.Windowed;
                return DisplayMode.Borderless;
            }
        }
        public static DisplayMode ScreenMode
        {
            get
            {
                if (PlayerPrefs.HasKey(Prefix + "DisplayMode"))
                    return (DisplayMode)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "DisplayMode", (int)DefaultDisplayMode), 0, 2);
                if (PlayerPrefs.HasKey(Prefix + "Fullscreen"))
                    return PlayerPrefs.GetInt(Prefix + "Fullscreen", 1) != 0 ? DisplayMode.Borderless : DisplayMode.Windowed;
                return DefaultDisplayMode;
            }
        }
        public static Vector2Int DefaultResolution
        {
            get
            {
                var cur = Screen.currentResolution;
                if (cur.width >= 1024 && cur.height >= 600) return new Vector2Int(cur.width, cur.height);
                return new Vector2Int(1920, 1080);
            }
        }
        public static int ResolutionWidth => Mathf.Max(1024, PlayerPrefs.GetInt(Prefix + "ResWidth", DefaultResolution.x));
        public static int ResolutionHeight => Mathf.Max(600, PlayerPrefs.GetInt(Prefix + "ResHeight", DefaultResolution.y));

        public static List<Vector2Int> GetAvailableResolutions()
        {
            var unique = new HashSet<Vector2Int>();
            var all = Screen.resolutions;
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    int w = all[i].width, h = all[i].height;
                    if (w >= 1024 && h >= 600) unique.Add(new Vector2Int(w, h));
                }
            }
            if (unique.Count == 0)
            {
                unique.Add(new Vector2Int(1920, 1080));
                unique.Add(new Vector2Int(1600, 900));
                unique.Add(new Vector2Int(1280, 720));
            }
            unique.Add(DefaultResolution);
            if (PlayerPrefs.HasKey(Prefix + "ResWidth") && PlayerPrefs.HasKey(Prefix + "ResHeight"))
                unique.Add(new Vector2Int(ResolutionWidth, ResolutionHeight));
            var list = new List<Vector2Int>(unique);
            // Highest resolution first (standard PC FPS dropdown order).
            list.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
            return list;
        }

        static bool previewingAudio;
        static float previewMaster = 1f;
        static float previewMusic = 1f;
        static float previewSfx = 1f;

        static readonly HashSet<int> ManagedAudioIds = new HashSet<int>();
        static readonly Dictionary<int, float> AmbientBaseVolumes = new Dictionary<int, float>();
        static bool sceneHooked;

        public static float ActiveMasterVolume => previewingAudio ? previewMaster : Volume;
        public static float ActiveMusicVolume => previewingAudio ? previewMusic : MusicVolume;
        public static float ActiveSfxVolume => previewingAudio ? previewSfx : SfxVolume;

        public static event Action OnAudioChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStaticState()
        {
            previewingAudio = false;
            previewMaster = previewMusic = previewSfx = 1f;
            ManagedAudioIds.Clear();
            AmbientBaseVolumes.Clear();
            OnAudioChanged = null;
            sceneHooked = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InitSceneAudioSync()
        {
            if (sceneHooked) return;
            sceneHooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            AudioListener.volume = ActiveMasterVolume;
            SyncSceneAmbientSfx();
            OnAudioChanged?.Invoke();
        }

        public static void MarkManagedAudio(AudioSource source)
        {
            if (source == null) return;
            int id = source.GetInstanceID();
            ManagedAudioIds.Add(id);
            AmbientBaseVolumes.Remove(id);
        }

        public static void PreviewAudio(float master, float music, float sfx)
        {
            previewingAudio = true;
            previewMaster = Mathf.Clamp01(master);
            previewMusic = Mathf.Clamp01(music);
            previewSfx = Mathf.Clamp01(sfx);
            ApplyAudio();
        }

        public static void RestoreAudio()
        {
            previewingAudio = false;
            ApplyAudio();
        }

        public static void ApplyGlobal()
        {
            previewingAudio = false;
            ApplyAudio();
            ApplyDisplay();
        }

        public static void ApplyDisplay()
        {
            if (Application.isEditor) return;
            bool hasRes = PlayerPrefs.HasKey(Prefix + "ResWidth") && PlayerPrefs.HasKey(Prefix + "ResHeight");
            bool hasMode = PlayerPrefs.HasKey(Prefix + "DisplayMode") || PlayerPrefs.HasKey(Prefix + "Fullscreen");
            if (!hasRes && !hasMode) return;
            int w = hasRes ? ResolutionWidth : Screen.width;
            int h = hasRes ? ResolutionHeight : Screen.height;
            DisplayMode dm = hasMode ? ScreenMode : DefaultDisplayMode;
            FullScreenMode mode = dm == DisplayMode.Fullscreen ? FullScreenMode.ExclusiveFullScreen
                : dm == DisplayMode.Windowed ? FullScreenMode.Windowed
                : FullScreenMode.FullScreenWindow;
            if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode)
                Screen.SetResolution(w, h, mode);
        }

        static void ApplyAudio()
        {
            AudioListener.volume = ActiveMasterVolume;
            SyncSceneAmbientSfx();
            OnAudioChanged?.Invoke();
        }

        public static void SyncSceneAmbientSfx()
        {
            float sfx = ActiveSfxVolume;
            var sources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i];
                if (src == null || !src.loop || !src.playOnAwake) continue;
                int id = src.GetInstanceID();
                if (ManagedAudioIds.Contains(id)) continue;
                if (!AmbientBaseVolumes.TryGetValue(id, out float baseVol))
                {
                    baseVol = src.volume;
                    AmbientBaseVolumes[id] = baseVol;
                }
                src.volume = baseVol * sfx;
            }
        }

        public static void ApplyToPlayer(FpsController player)
        {
            if (player == null) return;
            player.mouseSensitivity = Sensitivity;
            player.baseFov = FieldOfView;
        }

        public static void Save(float masterVolume, float musicVolume, float sfxVolume, float sensitivity, float fov, DisplayMode displayMode, int resWidth, int resHeight)
        {
            PlayerPrefs.SetFloat(Prefix + "Volume", Mathf.Clamp01(masterVolume));
            PlayerPrefs.SetFloat(Prefix + "MusicVolume", Mathf.Clamp01(musicVolume));
            PlayerPrefs.SetFloat(Prefix + "SfxVolume", Mathf.Clamp01(sfxVolume));
            PlayerPrefs.SetFloat(Prefix + "Sensitivity", Mathf.Clamp(sensitivity, .04f, .3f));
            PlayerPrefs.SetFloat(Prefix + "Fov", Mathf.Clamp(fov, 60f, 100f));
            PlayerPrefs.SetInt(Prefix + "DisplayMode", (int)displayMode);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", displayMode != DisplayMode.Windowed ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "ResWidth", Mathf.Max(1024, resWidth));
            PlayerPrefs.SetInt(Prefix + "ResHeight", Mathf.Max(600, resHeight));
            PlayerPrefs.Save();
            ApplyGlobal();
            if (PlayerHealth.Instance != null) ApplyToPlayer(PlayerHealth.Instance.GetComponent<FpsController>());
        }
    }
}
