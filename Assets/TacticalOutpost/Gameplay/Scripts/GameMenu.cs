using System.Collections;
using Outpost.Enemy;
using Outpost.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace Outpost.UI
{
    [DefaultExecutionOrder(-100)]
    public sealed partial class GameMenu : MonoBehaviour
    {
        public const string MenuScene = "Assets/Scenes/Gameplay/TacticalOutpost_Menu.unity";
        public const string GameScene = "Assets/Scenes/Gameplay/TacticalOutpost_Game.unity";
        public enum Page { Home, Settings, Controls, FieldManual }
        enum SettingsTab { Sound, Video, Gameplay }
        public static GameMenu Instance { get; private set; }
        public bool mainMenu;
        public Sprite primaryButton, secondaryButton, panelSprite;
        public Font font;
        public TMP_FontAsset headingFont, bodyFont, monoFont;
        public ManualEntry[] manualEntries;
        public Vector3[] previewSpawns, previewTargets;
        public bool IsPaused { get; private set; }
        public Page CurrentPage { get; private set; }
        public static readonly Color Ivory = new Color(.95f, .955f, .94f);
        public static readonly Color Muted = new Color(.72f, .77f, .81f);
        public static readonly Color Amber = new Color(1f, .49f, .12f);
        public static readonly Color Panel = new Color(.035f, .05f, .052f, .96f);
        GameObject overlay, home, settings, controls, manual, loadingScreen;
        RectTransform frame;
        CanvasGroup content;
        static readonly string[] DisplayModeNames = { "FULLSCREEN", "BORDERLESS", "WINDOWED" };
        TMP_Text loadingLabel, settingsFeedback, displayModeLabel, resolutionLabel;
        UnityEngine.UI.Slider volumeSlider, musicSlider, sfxSlider, sensitivitySlider, fovSlider;
        GameObject soundTabContent, videoTabContent, gameplayTabContent, dropdownOverlay, unsavedPrompt;
        RectTransform settingsPanel;
        System.Action<bool> setSoundTabVisual, setVideoTabVisual, setGameplayTabVisual;
        readonly System.Collections.Generic.List<Vector2Int> resolutions = new System.Collections.Generic.List<Vector2Int>();
        DisplayMode selectedDisplayMode;
        int selectedResolution;
        string openDropdownKey;
        TMP_Text openDropdownChevron;
        UnityEngine.UI.Button firstButton;
        bool loading;
        MenuBackdrop backdrop;
        readonly System.Collections.Generic.List<Canvas> hidden = new System.Collections.Generic.List<Canvas>();
        Texture2D gradient;
        AudioSource uiAudio, hoverAudio, musicAudio;
        AudioClip click, clickSub, hoverClip, hoverTickClip;
        bool ownsClick, ownsHover, syncingSettings;
        float musicFade;
        float lastHoverAudio = -10f;
        float lastSfxPreview = -10f;
        bool suppressHover;
        GameObject briefing, dossier;
        System.Action<bool>[] setManualTabVisual;
        FieldManualViewer manualViewer;
        TMP_Text dossierName, dossierDescription, dossierStatus, dossierCounter;
        readonly System.Collections.Generic.List<(GameObject row, TMP_Text key, TMP_Text value)> statRows = new System.Collections.Generic.List<(GameObject, TMP_Text, TMP_Text)>();
        bool showWeapons;
        int dossierIndex;

        void Awake() { Instance = this; GameOptions.OnAudioChanged += SyncMenuAudio; GameOptions.ApplyGlobal(); }
        void Start()
        {
            BuildUi(); overlay.SetActive(mainMenu);
            if (mainMenu)
            {
                Time.timeScale = 1f; AudioListener.pause = false; FpsController.LockCursor(false);
                backdrop = gameObject.AddComponent<MenuBackdrop>();
                backdrop.entries = manualEntries; backdrop.spawns = previewSpawns; backdrop.targets = previewTargets;
                content.alpha = 0; content.interactable = false;
                loadingScreen.SetActive(true); loadingLabel.text = "ESTABLISHING UPLINK...";
                StartCoroutine(PlayMenuMusic());
            }
        }
        // "Chill Main Menu music" by Augmentality (OpenGameArt, CC0), leading and trailing silence trimmed so it loops cleanly.
        IEnumerator PlayMenuMusic()
        {
            musicAudio = gameObject.AddComponent<AudioSource>();
            musicAudio.playOnAwake = false;
            musicAudio.clip = Resources.Load<AudioClip>("Audio/MenuMusic");
            if (musicAudio.clip == null) yield break;
            GameOptions.MarkManagedAudio(musicAudio);
            musicAudio.loop = true; musicAudio.ignoreListenerPause = true; musicFade = 0f;
            musicAudio.volume = 0f; musicAudio.Play();
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime)
            {
                musicFade = Mathf.Clamp01(t / 2f);
                musicAudio.volume = musicFade * GameOptions.ActiveMusicVolume;
                yield return null;
            }
            musicFade = 1f;
            musicAudio.volume = GameOptions.ActiveMusicVolume;
        }
        void SyncMenuAudio()
        {
            if (musicAudio != null) musicAudio.volume = musicFade * GameOptions.ActiveMusicVolume;
            float sfx = GameOptions.ActiveSfxVolume;
            if (uiAudio != null) uiAudio.volume = sfx;
            if (hoverAudio != null) hoverAudio.volume = sfx;
        }
        void Update()
        {
            if (!mainMenu || loading) return;
            if (backdrop != null && backdrop.Ready && content.alpha < 1f)
            {
                loadingScreen.SetActive(false);
                if (SceneLoadingOverlay.IsActive) SceneLoadingOverlay.Finish("COMMAND READY");
                content.alpha = Mathf.MoveTowards(content.alpha, 1f, Time.unscaledDeltaTime * 1.9f);
                PositionOptions(content.alpha);
                content.interactable = true;
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
                    SelectSilently(firstButton.gameObject);
            }
            if (choosingMode) return;
            if (CurrentPage != Page.Home && BackPressed)
            {
                if (CloseUnsavedPrompt()) return;
                if (CloseDropdown()) return;
                ShowPage(Page.Home);
            }
        }
        void OnDestroy()
        {
            GameOptions.OnAudioChanged -= SyncMenuAudio;
            if (Instance == this) Instance = null;
            Time.timeScale = 1f; AudioListener.pause = false; GameOptions.RestoreAudio();
            if (gradient != null) Destroy(gradient);
            if (selectionGlow != null) Destroy(selectionGlow);
            if (ownsClick && click != null) Destroy(click);
            if (ownsHover && hoverClip != null) Destroy(hoverClip);
        }
        public void TogglePause()
        {
            if (mainMenu || loading || overlay == null) return;
            var hp = PlayerHealth.Instance; var wave = WaveDirector.Instance;
            if (hp == null || hp.IsDead || (wave != null && (wave.CurrentPhase == WaveDirector.Phase.Defeat || wave.CurrentPhase == WaveDirector.Phase.Victory))) return;
            if (IsPaused)
            {
                if (CloseUnsavedPrompt()) return;
                if (CloseDropdown()) return;
                if (CurrentPage != Page.Home) ShowPage(Page.Home); else Resume();
                return;
            }
            IsPaused = true; overlay.SetActive(true); ShowPage(Page.Home);
            FrontView.Show();
            foreach (var hud in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (hud.enabled && hud.isRootCanvas && hud.renderMode != RenderMode.WorldSpace && hud.gameObject != overlay) { hud.enabled = false; hidden.Add(hud); }
            hp.GetComponent<FpsController>().InputEnabled = false;
            Time.timeScale = 0f; AudioListener.pause = true; FpsController.LockCursor(false);
        }
        public void Resume()
        {
            if (!IsPaused || loading) return;
            if (GuardUnsavedSettings()) return;
            CloseUnsavedPrompt();
            CloseDropdown();
            GameOptions.RestoreAudio();
            IsPaused = false; overlay.SetActive(false); Time.timeScale = 1f; AudioListener.pause = false;
            FrontView.Hide();
            foreach (var hud in hidden) if (hud != null) hud.enabled = true;
            hidden.Clear();
            StartCoroutine(RestoreControls());
        }
        IEnumerator RestoreControls()
        {
            // The click that selects Resume must not fire the weapon.
            yield return null;
            if (IsPaused || loading || PlayerHealth.Instance == null || PlayerHealth.Instance.IsDead) yield break;
            PlayerHealth.Instance.GetComponent<FpsController>().InputEnabled = true; FpsController.LockCursor(true);
        }
        public void StartGame() { if (!loading) StartCoroutine(LoadScene(GameScene)); }
        public void Exit()
        {
            if (loading) return;
            if (GuardUnsavedSettings()) return;
            CloseUnsavedPrompt();
            CloseDropdown();
            if (!mainMenu) { StartCoroutine(LoadScene(MenuScene)); return; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        IEnumerator LoadScene(string path)
        {
            loading = true; content.interactable = false;
            Time.timeScale = 1f; AudioListener.pause = false; GameOptions.RestoreAudio(); FpsController.LockCursor(false);

            bool toGame = path == GameScene;
            string title = !toGame ? "MAIN MENU"
                : Outpost.Final.FinalMode.Active
                    ? (Outpost.Final.FinalMode.SelectedMap == Outpost.Final.FinalMode.Map.City ? "DEAD DISTRICT" : "INDUSTRIAL OUTPOST")
                    : Outpost.PCG.PcgMode.Active ? "PROCEDURAL ARENA"
                    : Outpost.Dungeon.DungeonMode.Active ? "PROCEDURAL DUNGEON"
                    : "INDUSTRIAL OUTPOST";
            string status = toGame ? "LOADING WORLD..." : "RETURNING TO COMMAND...";

            SceneLoadingOverlay.Begin(title, status);
            while (!SceneLoadingOverlay.IsOpaque) yield return null;

            var op = SceneManager.LoadSceneAsync(path);
            if (op == null) { SceneLoadingOverlay.Finish(); yield break; }
            while (!op.isDone)
            {
                float frac = Mathf.Clamp01(op.progress / 0.9f);
                SceneLoadingOverlay.SetProgress(0.06f + frac * (toGame ? 0.30f : 0.50f), status);
                yield return null;
            }
        }
        public void ShowPage(Page page)
        {
            if (page != Page.Settings && GuardUnsavedSettings()) return;
            CloseUnsavedPrompt();
            CloseDropdown();
            if (CurrentPage == Page.Settings) GameOptions.RestoreAudio();
            CurrentPage = page;
            home.SetActive(page == Page.Home); settings.SetActive(page == Page.Settings);
            controls.SetActive(page == Page.Controls); manual.SetActive(page == Page.FieldManual);
            if (page == Page.Settings)
            {
                RefreshSettings();
                SelectSettingsTab(SettingsTab.Sound);
            }
            else if (page == Page.FieldManual)
            {
                OpenBriefing();
            }
            SetSection(page);
            if (EventSystem.current != null)
            {
                if (page == Page.Home)
                {
                    var selected = (UnityEngine.UI.Selectable)(returnButton ?? firstButton);
                    SelectSilently(selected.gameObject);
                    // Reopening pause can retain the same selection without dispatching OnSelect.
                    if (selected is MenuChoice choice) choice.ShowFocus(true);
                }
                else
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
            }
        }

        internal RectTransform At(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height); return rect;
        }
        internal UnityEngine.UI.Image Box(string name, Transform parent, float x, float y, float width, float height, Color color)
        {
            var image = At(name, parent, x, y, width, height).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color; image.raycastTarget = false; return image;
        }
        internal TMP_Text Label(string name, Transform parent, string text, float x, float y, float width, float height, float size, Color color,
            TMP_FontAsset face = null, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var label = At(name, parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = face != null ? face : bodyFont != null ? bodyFont : TMP_Settings.defaultFontAsset;
            label.text = text; label.fontSize = size; label.color = color; label.alignment = align;
            label.raycastTarget = false; label.overflowMode = TextOverflowModes.Truncate; return label;
        }
        UnityEngine.UI.Button Button(string name, Transform parent, string text, float x, float y, float width, float height, UnityEngine.Events.UnityAction action, bool primary = false)
        {
            var image = Box(name, parent, x, y, width, height, Color.white); image.raycastTarget = true;
            var button = image.gameObject.AddComponent<UnityEngine.UI.Button>(); button.targetGraphic = image;
            var colors = button.colors;
            var accent = Signal;
            colors.normalColor = primary ? accent : new Color(.105f, .13f, .16f, .92f);
            colors.highlightedColor = primary ? new Color(1f, .79f, .42f) : new Color(.35f, .17f, .075f);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = primary ? new Color(.75f, .46f, .14f) : new Color(.46f, .19f, .055f);
            colors.fadeDuration = .12f; button.colors = colors;
            if (primary) HudStyle.Glow(image.transform);
            Box("Edge", image.transform, 0, 0, primary ? 5 : 2, height, primary ? Ivory : accent);
            Label("Label", image.transform, text, 24, 0, width - 42, height, height > 60 ? 29 : 22,
                primary ? new Color(.055f, .07f, .065f) : Ivory, headingFont, TextAlignmentOptions.MidlineLeft);
            button.onClick.AddListener(() => { PlayClick(primary); action(); });
            button.gameObject.AddComponent<MenuHoverSound>();
            return button;
        }
        void BuildUi()
        {
            if (EventSystem.current == null) new GameObject("Menu EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            if (mainMenu && EventSystem.current != null && EventSystem.current.TryGetComponent<InputSystemUIInputModule>(out var input))
                input.deselectOnBackgroundClick = false;
            overlay = new GameObject("Menu overlay", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
            var scaler = overlay.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            if (mainMenu) BuildPortrait();
            var shadeRect = At("Backdrop", overlay.transform, 0, 0, 0, 0);
            shadeRect.anchorMin = Vector2.zero; shadeRect.anchorMax = Vector2.one; shadeRect.offsetMin = shadeRect.offsetMax = Vector2.zero;
            var background = shadeRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            gradient = new Texture2D(256, 1, TextureFormat.RGBA32, false); gradient.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < 256; i++)
            {
                float t = i / 255f;
                float alpha = mainMenu ? Mathf.Lerp(.86f, 0, Mathf.SmoothStep(0, 1, (t - .1f) * 2.1f)) : Mathf.Lerp(.95f, .3f, Mathf.SmoothStep(0, 1, (t - .22f) * 2.4f));
                gradient.SetPixel(i, 0, new Color(.015f, .025f, .027f, alpha));
            }
            gradient.Apply(); background.texture = gradient; background.raycastTarget = false;
            frame = At("Command interface", overlay.transform, 0, 0, 1920, 1080);
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f, .5f); frame.anchoredPosition = Vector2.zero;
            content = frame.gameObject.AddComponent<CanvasGroup>();
            if (mainMenu) BuildMainMenu();
            else BuildPauseMenu();
            BuildSettings(); BuildControls(); BuildManual();
            loadingScreen = Box("Deployment screen", overlay.transform, 0, 0, 0, 0, new Color(.015f, .025f, .027f, .98f)).gameObject;
            var loadRect = (RectTransform)loadingScreen.transform; loadRect.anchorMin = Vector2.zero; loadRect.anchorMax = Vector2.one;
            loadRect.offsetMin = loadRect.offsetMax = Vector2.zero;
            var loadingFrame = At("Loading content", loadingScreen.transform, 0, 0, 900, 180);
            loadingFrame.anchorMin = loadingFrame.anchorMax = loadingFrame.pivot = new Vector2(.5f, .5f); loadingFrame.anchoredPosition = Vector2.zero;
            AddWordmark(loadingFrame, 213, -54, 474);
            loadingLabel = Label("Loading status", loadingFrame, "DEPLOYING...", 0, 110, 900, 50, 20, Signal, monoFont, TextAlignmentOptions.Center);
            loadingScreen.SetActive(false);
            uiAudio = gameObject.AddComponent<AudioSource>(); uiAudio.playOnAwake = false; uiAudio.ignoreListenerPause = true;
            hoverAudio = gameObject.AddComponent<AudioSource>(); hoverAudio.playOnAwake = false; hoverAudio.ignoreListenerPause = true;
            GameOptions.MarkManagedAudio(uiAudio);
            GameOptions.MarkManagedAudio(hoverAudio);
            SyncMenuAudio();
            click = Resources.Load<AudioClip>("Audio/UI_Confirm_Lock");
            if (click == null) { click = BuildClickClip(); ownsClick = true; }
            clickSub = Resources.Load<AudioClip>("Audio/UI_Confirm_Click");
            hoverClip = Resources.Load<AudioClip>("Audio/UI_Hover_Device");
            if (hoverClip == null) { hoverClip = BuildHoverClip(); ownsHover = true; }
            hoverTickClip = Resources.Load<AudioClip>("Audio/UI_Hover_Tick");
            ShowPage(Page.Home);
        }
        void BuildPauseMenu()
        {
            wordmark = At("Brand", frame, 104, 183, 608, 215);
            wordmark.localRotation = Quaternion.Euler(0,0,-2.8f);
            var tag = Label("Status",wordmark,"OPERATION PAUSED",5,0,590,36,21,Signal,monoFont);
            tag.characterSpacing = 18;
            AddWordmark(wordmark,0,7,608);
            options = new[]
            {
                MakeOption("RESUME","RESUME OPERATION",436,Resume),
                MakeOption("SETTINGS","SETTINGS",506,()=>ShowPage(Page.Settings)),
                MakeOption("CONTROLS","CONTROLS",576,()=>ShowPage(Page.Controls)),
                MakeOption("FIELD MANUAL","FIELD MANUAL",646,()=>ShowPage(Page.FieldManual)),
                MakeOption("EXIT","MAIN MENU",744,Exit)
            };
            firstButton = options[0];
            PositionOptions(1);
            home = At("Home",frame,0,0,1920,1080).gameObject;
            BuildPrompts(home.transform,"W / S","NAVIGATE");
            KeyHint(home.transform,1602,"ESC","RESUME");
            home.transform.SetAsFirstSibling();
        }
        RectTransform PagePanel(string name, string category, string title, string summary)
        {
            var panel = Box(name,frame,610,138,1224,806,new Color(.018f,.027f,.046f,.96f)).rectTransform;
            panel.gameObject.AddComponent<HudReveal>();
            HudStyle.Corners(panel,Signal,22);
            Box("Edge",panel,0,0,1224,2,HudStyle.Rule);
            Box("Header rule",panel,40,177,1144,1,HudStyle.Rule);
            Box("Title accent",panel,40,52,6,62,Signal);
            Label("Heading",panel,title,62,44,900,76,62,Paper,headingFont,TextAlignmentOptions.MidlineLeft);
            Label("Summary",panel,summary,64,122,1100,36,21,Muted,bodyFont);
            Button("BACK",panel,"ESC    BACK",1008,59,176,46,()=>ShowPage(Page.Home));
            return panel;
        }
        void BuildSettings()
        {
            var panel = PagePanel("Settings", "OPTIONS", "SETTINGS", "Apply to save changes. Back restores your previous settings.");
            settingsPanel = panel;
            settings = panel.gameObject;
            Box("Navbar divider", panel, 310, 204, 1, 422, HudStyle.Rule);
            Box("Footer rule", panel, 40, 650, 1144, 1, HudStyle.Rule);

            // Left sidebar navigation separating Sound, Video, and Gameplay settings.
            setSoundTabVisual = MakeSettingsNavTab(panel, "SOUND", 204, () => SelectSettingsTab(SettingsTab.Sound));
            setVideoTabVisual = MakeSettingsNavTab(panel, "VIDEO", 268, () => SelectSettingsTab(SettingsTab.Video));
            setGameplayTabVisual = MakeSettingsNavTab(panel, "GAMEPLAY", 332, () => SelectSettingsTab(SettingsTab.Gameplay));

            // Right content pane: Sound tab (Master, Music, SFX).
            soundTabContent = At("Sound settings", panel, 334, 204, 850, 422).gameObject;
            var soundHeader = Label("Sound section", soundTabContent.transform, "AUDIO MIX", 0, 0, 420, 24, 14, Signal, monoFont, TextAlignmentOptions.MidlineLeft);
            soundHeader.characterSpacing = 6;
            volumeSlider = SettingSlider(soundTabContent.transform, "MASTER VOLUME", 36, 0, 1, value => (value * 100).ToString("F0") + "%", 850);
            musicSlider = SettingSlider(soundTabContent.transform, "MUSIC VOLUME", 164, 0, 1, value => (value * 100).ToString("F0") + "%", 850);
            sfxSlider = SettingSlider(soundTabContent.transform, "SFX VOLUME", 292, 0, 1, value => (value * 100).ToString("F0") + "%", 850);
            volumeSlider.onValueChanged.AddListener(_ => OnAudioSliderChanged(true));
            musicSlider.onValueChanged.AddListener(_ => OnAudioSliderChanged(false));
            sfxSlider.onValueChanged.AddListener(_ => OnAudioSliderChanged(true));

            // Right content pane: Video tab (Display Mode dropdown, Resolution dropdown).
            videoTabContent = At("Video settings", panel, 334, 204, 850, 422).gameObject;
            var videoHeader = Label("Video section", videoTabContent.transform, "DISPLAY", 0, 0, 420, 24, 14, Signal, monoFont, TextAlignmentOptions.MidlineLeft);
            videoHeader.characterSpacing = 6;
            displayModeLabel = SettingDropdownRow(videoTabContent.transform, "DISPLAY MODE", 36, 850, chevron =>
                OpenDropdown("DISPLAY_MODE", chevron, 334 + 496, 204 + 36 + 31 + 50 + 4, 330,
                    DisplayModeNames, (int)selectedDisplayMode, idx =>
                    {
                        selectedDisplayMode = (DisplayMode)idx;
                        UpdateDisplayModeLabel();
                    }));
            resolutionLabel = SettingDropdownRow(videoTabContent.transform, "RESOLUTION", 164, 850, chevron =>
            {
                var labels = new string[resolutions.Count];
                for (int i = 0; i < resolutions.Count; i++) labels[i] = resolutions[i].x + " x " + resolutions[i].y;
                OpenDropdown("RESOLUTION", chevron, 334 + 496, 204 + 164 + 31 + 50 + 4, 330,
                    labels, selectedResolution, idx =>
                    {
                        selectedResolution = idx;
                        UpdateResolutionLabel();
                    });
            });

            // Right content pane: Gameplay tab (Mouse Sensitivity, Field of View).
            gameplayTabContent = At("Gameplay settings", panel, 334, 204, 850, 422).gameObject;
            var gameHeader = Label("Gameplay section", gameplayTabContent.transform, "CAMERA & INPUT", 0, 0, 420, 24, 14, Signal, monoFont, TextAlignmentOptions.MidlineLeft);
            gameHeader.characterSpacing = 6;
            sensitivitySlider = SettingSlider(gameplayTabContent.transform, "MOUSE SENSITIVITY", 36, .04f, .3f, value => (value / .11f).ToString("F2") + "x", 850);
            fovSlider = SettingSlider(gameplayTabContent.transform, "FIELD OF VIEW", 164, 60, 100, value => value.ToString("F0") + " deg", 850);
            fovSlider.wholeNumbers = true;

            Button("RESET DEFAULTS", panel, "RESTORE DEFAULTS", 40, 690, 324, 72, ResetSettings);
            Button("APPLY SETTINGS", panel, "APPLY CHANGES    >", 860, 690, 324, 72, ApplySettings, true);
            settingsFeedback = Label("Settings status", panel, "", 384, 705, 456, 44, 21, Muted, bodyFont, TextAlignmentOptions.MidlineRight);

            SelectSettingsTab(SettingsTab.Sound);
        }
        System.Action<bool> MakeSettingsNavTab(Transform parent, string title, float y, UnityEngine.Events.UnityAction onClick)
        {
            const float tabH = 58f;
            var plate = Box("Tab " + title, parent, 40, y, 246, tabH, Color.white);
            plate.raycastTarget = true;
            var button = plate.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = plate;
            var edge = Box("Edge", plate.transform, 0, 0, 4, tabH, Signal);
            var glow = HudStyle.Glow(plate.transform, .42f);
            glow.rectTransform.anchorMin = Vector2.zero;
            glow.rectTransform.anchorMax = Vector2.one;
            glow.rectTransform.offsetMin = new Vector2(-10, -8);
            glow.rectTransform.offsetMax = new Vector2(12, 8);
            var titleLabel = Label("Title", plate.transform, title, 22, 0, 186, tabH, 25, Paper, headingFont, TextAlignmentOptions.MidlineLeft);
            var arrow = Label("Arrow", plate.transform, ">", 212, 0, 24, tabH, 21, Signal, monoFont, TextAlignmentOptions.Midline);
            button.onClick.AddListener(() => { PlayClick(false); onClick(); });
            button.gameObject.AddComponent<MenuHoverSound>();

            return active =>
            {
                var colors = button.colors;
                colors.normalColor = active ? new Color(.22f, .12f, .055f, .96f) : new Color(.066f, .083f, .11f, .80f);
                colors.highlightedColor = active ? new Color(.29f, .15f, .07f, .98f) : new Color(.20f, .11f, .06f, .92f);
                colors.selectedColor = colors.normalColor;
                colors.pressedColor = new Color(.36f, .18f, .07f, 1f);
                colors.fadeDuration = .10f;
                button.colors = colors;
                plate.canvasRenderer.SetColor(colors.normalColor);
                edge.rectTransform.sizeDelta = new Vector2(active ? 5 : 2, tabH);
                edge.color = active ? Signal : new Color(.45f, .52f, .60f, .42f);
                glow.gameObject.SetActive(active);
                titleLabel.color = active ? Paper : Muted;
                arrow.gameObject.SetActive(active);
            };
        }
        void SelectSettingsTab(SettingsTab tab)
        {
            CloseDropdown();
            bool isSound = tab == SettingsTab.Sound;
            bool isVideo = tab == SettingsTab.Video;
            bool isGameplay = tab == SettingsTab.Gameplay;
            if (soundTabContent != null) soundTabContent.SetActive(isSound);
            if (videoTabContent != null) videoTabContent.SetActive(isVideo);
            if (gameplayTabContent != null) gameplayTabContent.SetActive(isGameplay);
            setSoundTabVisual?.Invoke(isSound);
            setVideoTabVisual?.Invoke(isVideo);
            setGameplayTabVisual?.Invoke(isGameplay);
        }
        TMP_Text SettingDropdownRow(Transform parent, string title, float y, float width, System.Action<TMP_Text> onTrigger)
        {
            var row = Box(title + " row", parent, 0, y, width, 112, new Color(.066f, .083f, .11f, .84f));
            row.raycastTarget = true;
            row.gameObject.AddComponent<MenuHoverSound>();
            Box("Accent", row.transform, 0, 0, 3, 112, new Color(1f, .49f, .12f, .45f));
            Label("Title", row.transform, title, 24, 0, width - 380, 112, 26, Paper, headingFont, TextAlignmentOptions.MidlineLeft);

            float dropW = 330f, dropH = 50f;
            float dropX = width - 24f - dropW;
            float dropY = (112f - dropH) * 0.5f;

            var trigger = Box("Dropdown " + title, row.transform, dropX, dropY, dropW, dropH, Color.white);
            trigger.raycastTarget = true;
            var btn = trigger.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = trigger;
            var colors = btn.colors;
            colors.normalColor = new Color(.038f, .052f, .072f, .98f);
            colors.highlightedColor = new Color(.24f, .13f, .06f, .98f);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = new Color(.34f, .17f, .065f, 1f);
            colors.fadeDuration = .09f;
            btn.colors = colors;

            Box("Border top", trigger.transform, 0, 0, dropW, 1, new Color(.84f, .88f, .92f, .20f));
            Box("Border left", trigger.transform, 0, 0, 1, dropH, new Color(.84f, .88f, .92f, .20f));
            Box("Border right", trigger.transform, dropW - 1, 0, 1, dropH, new Color(.84f, .88f, .92f, .20f));
            Box("Bottom rule", trigger.transform, 0, dropH - 2, dropW, 2, Signal);

            var valueLabel = Label("Value", trigger.transform, "", 18, 0, dropW - 58, dropH, 20, Signal, monoFont, TextAlignmentOptions.MidlineLeft);
            var chevron = Label("Chevron", trigger.transform, "v", dropW - 40, 0, 32, dropH, 18, Paper, monoFont, TextAlignmentOptions.Center);

            btn.onClick.AddListener(() => { PlayClick(false); onTrigger(chevron); });
            btn.gameObject.AddComponent<MenuHoverSound>();
            return valueLabel;
        }
        void OpenDropdown(string key, TMP_Text chevron, float x, float y, float width, string[] items, int selectedIndex, System.Action<int> onSelect)
        {
            bool wasSame = openDropdownKey == key;
            CloseDropdown();
            if (wasSame || settingsPanel == null || items == null || items.Length == 0) return;

            openDropdownKey = key;
            openDropdownChevron = chevron;
            if (openDropdownChevron != null) openDropdownChevron.text = "^";

            var overlayRoot = At("Dropdown overlay", settingsPanel, 0, 0, 1224, 806).gameObject;
            overlayRoot.transform.SetAsLastSibling();
            dropdownOverlay = overlayRoot;

            // Transparent click-catcher closes dropdown when clicking anywhere outside the list.
            var catcher = Box("Backdrop catcher", overlayRoot.transform, 0, 0, 1224, 806, new Color(0, 0, 0, .001f));
            catcher.raycastTarget = true;
            var catcherBtn = catcher.gameObject.AddComponent<UnityEngine.UI.Button>();
            catcherBtn.transition = UnityEngine.UI.Selectable.Transition.None;
            catcherBtn.onClick.AddListener(() => CloseDropdown());

            const float itemH = 44f;
            const int maxVisible = 6;
            const float pad = 4f;
            bool scrollable = items.Length > maxVisible;
            int visibleCount = Mathf.Min(items.Length, maxVisible);
            float listH = visibleCount * itemH + pad * 2f;

            var popup = Box("Dropdown list", overlayRoot.transform, x, y, width, listH, new Color(.016f, .024f, .040f, .995f));
            popup.raycastTarget = true;
            Box("Frame top", popup.transform, 0, 0, width, 1, new Color(1f, .49f, .12f, .70f));
            Box("Frame bottom", popup.transform, 0, listH - 1, width, 1, new Color(1f, .49f, .12f, .70f));
            Box("Frame left", popup.transform, 0, 0, 1, listH, new Color(1f, .49f, .12f, .70f));
            Box("Frame right", popup.transform, width - 1, 0, 1, listH, new Color(1f, .49f, .12f, .70f));

            float scrollBarW = scrollable ? 8f : 0f;
            float viewW = width - 4f - scrollBarW;
            float viewH = listH - pad * 2f;

            var viewport = At("Viewport", popup.transform, 2, pad, viewW, viewH);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var vpHit = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            vpHit.color = Color.clear;
            vpHit.raycastTarget = true;

            float contentH = items.Length * itemH;
            var contentRect = At("Content", viewport, 0, 0, viewW, contentH);

            var scroll = popup.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = contentRect;
            scroll.horizontal = false;
            scroll.vertical = scrollable;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;
            scroll.inertia = true;
            scroll.decelerationRate = .12f;

            if (scrollable)
            {
                var sbTrack = Box("Scrollbar", popup.transform, width - 8, pad + 2, 5, viewH - 4, new Color(.12f, .15f, .19f, .85f));
                var sb = sbTrack.gameObject.AddComponent<UnityEngine.UI.Scrollbar>();
                sb.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
                var slideArea = At("Slide area", sbTrack.transform, 0, 0, 5, viewH - 4);
                slideArea.anchorMin = Vector2.zero; slideArea.anchorMax = Vector2.one;
                slideArea.offsetMin = slideArea.offsetMax = Vector2.zero;
                var sbHandle = Box("Handle", slideArea, 0, 0, 5, 24, Signal);
                sbHandle.raycastTarget = true;
                sb.handleRect = sbHandle.rectTransform;
                sb.targetGraphic = sbHandle;
                scroll.verticalScrollbar = sb;
                scroll.verticalScrollbarVisibility = UnityEngine.UI.ScrollRect.ScrollbarVisibility.Permanent;
            }

            for (int i = 0; i < items.Length; i++)
            {
                int index = i;
                bool active = index == selectedIndex;
                var itemPlate = Box("Option " + index, contentRect, 0, index * itemH, viewW, itemH, Color.white);
                itemPlate.raycastTarget = true;
                var itemBtn = itemPlate.gameObject.AddComponent<UnityEngine.UI.Button>();
                itemBtn.targetGraphic = itemPlate;
                var c = itemBtn.colors;
                c.normalColor = active ? new Color(.24f, .13f, .06f, .98f) : new Color(.045f, .060f, .085f, .96f);
                c.highlightedColor = active ? new Color(.32f, .16f, .07f, 1f) : new Color(.20f, .11f, .06f, .98f);
                c.selectedColor = c.normalColor;
                c.pressedColor = new Color(.38f, .19f, .07f, 1f);
                c.fadeDuration = .08f;
                itemBtn.colors = c;

                if (active) Box("Active bar", itemPlate.transform, 0, 0, 4, itemH, Signal);
                if (i < items.Length - 1) Box("Divider", itemPlate.transform, 10, itemH - 1, viewW - 20, 1, new Color(.84f, .88f, .92f, .10f));

                Label("Label", itemPlate.transform, items[index], 16, 0, viewW - (active ? 98 : 24), itemH, 19,
                    active ? Paper : Ivory, monoFont, TextAlignmentOptions.MidlineLeft);
                if (active) Label("Tag", itemPlate.transform, "CURRENT", viewW - 86, 0, 74, itemH, 12, Signal, monoFont, TextAlignmentOptions.MidlineRight);

                itemBtn.onClick.AddListener(() =>
                {
                    PlayClick(false);
                    onSelect(index);
                    CloseDropdown();
                });
                var hover = itemBtn.gameObject.AddComponent<MenuHoverSound>();
                hover.volumeScale = 0.72f;
                hover.pitchScale = 1.12f;
            }

            if (scrollable && selectedIndex > 0)
            {
                float maxScroll = Mathf.Max(1f, contentH - viewH);
                float targetY = Mathf.Clamp(selectedIndex * itemH - viewH * 0.35f, 0f, maxScroll);
                scroll.verticalNormalizedPosition = 1f - targetY / maxScroll;
            }
        }
        bool CloseDropdown()
        {
            bool hadOpen = dropdownOverlay != null || openDropdownKey != null;
            if (openDropdownChevron != null) openDropdownChevron.text = "v";
            openDropdownChevron = null;
            openDropdownKey = null;
            if (dropdownOverlay != null)
            {
                Destroy(dropdownOverlay);
                dropdownOverlay = null;
            }
            return hadOpen;
        }
        void UpdateDisplayModeLabel()
        {
            if (displayModeLabel == null) return;
            int idx = Mathf.Clamp((int)selectedDisplayMode, 0, DisplayModeNames.Length - 1);
            displayModeLabel.text = DisplayModeNames[idx];
        }
        void UpdateResolutionLabel()
        {
            if (resolutionLabel == null || resolutions.Count == 0) return;
            var res = resolutions[Mathf.Clamp(selectedResolution, 0, resolutions.Count - 1)];
            resolutionLabel.text = res.x + " x " + res.y;
        }
        int FindResolutionIndex(int width, int height)
        {
            for (int i = 0; i < resolutions.Count; i++)
                if (resolutions[i].x == width && resolutions[i].y == height) return i;
            int best = 0, bestDiff = int.MaxValue;
            for (int i = 0; i < resolutions.Count; i++)
            {
                int diff = Mathf.Abs(resolutions[i].x - width) + Mathf.Abs(resolutions[i].y - height);
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }
            return best;
        }
        void OnAudioSliderChanged(bool playSfxSample)
        {
            if (syncingSettings) return;
            GameOptions.PreviewAudio(volumeSlider.value, musicSlider.value, sfxSlider.value);
            if (playSfxSample && Time.unscaledTime - lastSfxPreview >= 0.14f)
            {
                lastSfxPreview = Time.unscaledTime;
                PlayHover(0.85f, 1.0f, true);
            }
        }
        UnityEngine.UI.Slider SettingSlider(Transform parent, string title, float y, float min, float max, System.Func<float, string> format, float width = 850f)
        {
            var row = Box(title + " row", parent, 0, y, width, 112, new Color(.066f, .083f, .11f, .84f));
            row.raycastTarget = true;
            row.gameObject.AddComponent<MenuHoverSound>();
            Box("Accent", row.transform, 0, 0, 3, 112, new Color(1f, .49f, .12f, .45f));
            Label(title, parent, title, 24, y + 18, width - 196, 38, 26, Paper, headingFont);
            var value = Label(title + " value", parent, "", width - 166, y + 18, 142, 36, 23, Signal, monoFont, TextAlignmentOptions.TopRight);
            float trackW = width - 48f;
            var rect = At(title + " slider", parent, 24, y + 64, trackW, 32);
            var hit = rect.gameObject.AddComponent<UnityEngine.UI.Image>(); hit.color = Color.clear;
            var slider = rect.gameObject.AddComponent<UnityEngine.UI.Slider>(); slider.minValue = min; slider.maxValue = max;
            slider.gameObject.AddComponent<MenuHoverSound>();
            Box("Track", rect, 0, 11, trackW, 10, new Color(.13f, .15f, .19f));
            var fillArea = At("Fill area", rect, 0, 11, trackW, 10); var fill = Box("Fill", fillArea, 0, 0, trackW, 10, Signal);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            // Soft orange bloom hugging the bar so it grows with the value.
            var bloom = HudStyle.Glow(fill.transform, .9f).rectTransform;
            bloom.anchorMin = Vector2.zero; bloom.anchorMax = Vector2.one;
            bloom.offsetMin = new Vector2(-16, -15); bloom.offsetMax = new Vector2(16, 15);
            var handleArea = At("Handle area", rect, 8, 0, trackW - 16f, 32); var handle = Box("Handle", handleArea, 0, 0, 16, 30, Ivory);
            handle.raycastTarget = true; handle.rectTransform.pivot = new Vector2(.5f, .5f); handle.rectTransform.sizeDelta = new Vector2(16, 0);
            slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform; slider.targetGraphic = handle;
            {
                var colors = slider.colors;
                colors.selectedColor = colors.highlightedColor = Signal;
                slider.colors = colors;
            }
            slider.onValueChanged.AddListener(v => value.text = format(v)); value.text = format(slider.value); return slider;
        }
        void RefreshSettings()
        {
            CloseDropdown();
            resolutions.Clear();
            resolutions.AddRange(GameOptions.GetAvailableResolutions());
            selectedDisplayMode = GameOptions.ScreenMode;
            selectedResolution = FindResolutionIndex(GameOptions.ResolutionWidth, GameOptions.ResolutionHeight);
            syncingSettings = true;
            volumeSlider.value = GameOptions.Volume;
            musicSlider.value = GameOptions.MusicVolume;
            sfxSlider.value = GameOptions.SfxVolume;
            sensitivitySlider.value = GameOptions.Sensitivity;
            fovSlider.value = GameOptions.FieldOfView;
            syncingSettings = false;
            UpdateDisplayModeLabel();
            UpdateResolutionLabel();
            settingsFeedback.text = "";
        }
        void ResetSettings()
        {
            CloseDropdown();
            var defRes = GameOptions.DefaultResolution;
            selectedDisplayMode = GameOptions.DefaultDisplayMode;
            selectedResolution = FindResolutionIndex(defRes.x, defRes.y);
            syncingSettings = true;
            volumeSlider.value = 1f;
            musicSlider.value = 1f;
            sfxSlider.value = 1f;
            sensitivitySlider.value = .11f;
            fovSlider.value = 70f;
            syncingSettings = false;
            UpdateDisplayModeLabel();
            UpdateResolutionLabel();
            GameOptions.PreviewAudio(1f, 1f, 1f);
            settingsFeedback.text = "Defaults restored. Apply to save.";
        }
        public void ApplySettings()
        {
            CloseDropdown();
            var res = resolutions.Count > 0 ? resolutions[Mathf.Clamp(selectedResolution, 0, resolutions.Count - 1)] : GameOptions.DefaultResolution;
            GameOptions.Save(volumeSlider.value, musicSlider.value, sfxSlider.value, sensitivitySlider.value, fovSlider.value, selectedDisplayMode, res.x, res.y);
            settingsFeedback.text = "Settings saved.";
        }
        bool HasUnsavedSettings()
        {
            if (volumeSlider == null) return false;
            var res = resolutions.Count > 0 ? resolutions[Mathf.Clamp(selectedResolution, 0, resolutions.Count - 1)] : GameOptions.DefaultResolution;
            return Mathf.Abs(volumeSlider.value - GameOptions.Volume) > 0.001f
                || Mathf.Abs(musicSlider.value - GameOptions.MusicVolume) > 0.001f
                || Mathf.Abs(sfxSlider.value - GameOptions.SfxVolume) > 0.001f
                || Mathf.Abs(sensitivitySlider.value - GameOptions.Sensitivity) > 0.0005f
                || Mathf.Abs(fovSlider.value - GameOptions.FieldOfView) > 0.01f
                || selectedDisplayMode != GameOptions.ScreenMode
                || res.x != GameOptions.ResolutionWidth
                || res.y != GameOptions.ResolutionHeight;
        }
        bool GuardUnsavedSettings()
        {
            if (CurrentPage != Page.Settings || !HasUnsavedSettings()) return false;
            ShowUnsavedPrompt();
            return true;
        }
        void ShowUnsavedPrompt()
        {
            CloseDropdown();
            CloseUnsavedPrompt();
            if (frame == null) return;

            var modal = At("Unsaved changes modal", frame, 0, 0, 1920, 1080).gameObject;
            modal.transform.SetAsLastSibling();
            unsavedPrompt = modal;

            var dimmer = Box("Dimmer", modal.transform, 0, 0, 1920, 1080, new Color(.008f, .013f, .022f, .76f));
            dimmer.raycastTarget = true;
            var dimBtn = dimmer.gameObject.AddComponent<UnityEngine.UI.Button>();
            dimBtn.transition = UnityEngine.UI.Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => { PlayClick(false); CloseUnsavedPrompt(); });

            const float cardW = 640f, cardH = 282f;
            var card = Box("Dialog", modal.transform, (1920f - cardW) * .5f, (1080f - cardH) * .5f, cardW, cardH, new Color(.020f, .030f, .050f, .99f)).rectTransform;
            card.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            card.gameObject.AddComponent<HudReveal>();
            HudStyle.Corners(card, Signal, 18);
            Box("Top accent", card, 0, 0, cardW, 2, Signal);
            Box("Border bottom", card, 0, cardH - 1, cardW, 1, HudStyle.Rule);
            Box("Border left", card, 0, 0, 1, cardH, HudStyle.Rule);
            Box("Border right", card, cardW - 1, 0, 1, cardH, HudStyle.Rule);

            Box("Title accent", card, 32, 34, 5, 40, Signal);
            Label("Title", card, "UNSAVED CHANGES", 50, 27, 558, 54, 38, Paper, headingFont, TextAlignmentOptions.MidlineLeft);
            Box("Header rule", card, 32, 94, cardW - 64, 1, HudStyle.Rule);
            Label("Message", card, "You have unsaved changes. Apply or discard them?", 32, 112, cardW - 64, 56, 21, Muted, bodyFont, TextAlignmentOptions.TopLeft);

            Button("DISCARD", card, "DISCARD", 32, 188, 274, 62, () =>
            {
                CloseUnsavedPrompt();
                GameOptions.RestoreAudio();
                RefreshSettings();
                settingsFeedback.text = "Changes discarded.";
            });
            Button("APPLY CHANGES", card, "APPLY CHANGES    >", 334, 188, 274, 62, () =>
            {
                ApplySettings();
                CloseUnsavedPrompt();
            }, true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
        bool CloseUnsavedPrompt()
        {
            if (unsavedPrompt == null) return false;
            Destroy(unsavedPrompt);
            unsavedPrompt = null;
            return true;
        }
        void BuildControls()
        {
            var panel = PagePanel("Controls", "OPERATOR CONTROLS", "CONTROLS", "All active bindings directly on hardware. Hover or press any key for full details.");
            controls = panel.gameObject;
            ControlsDiagram.Build(this, panel);
        }
        void BuildManual()
        {
            var panel = PagePanel("Field manual", "INTELLIGENCE", "FIELD MANUAL", "Review the mission, inspect hostiles and browse your equipment."); manual = panel.gameObject;
            setManualTabVisual = new[]
            {
                MakeManualTab(panel, "BRIEFING", 40, 190, 350, 58, OpenBriefing),
                MakeManualTab(panel, "HOSTILES", 420, 190, 350, 58, () => OpenDossier(false)),
                MakeManualTab(panel, "ARSENAL", 800, 190, 384, 58, () => OpenDossier(true))
            };
            briefing = At("Briefing", panel, 0, 48, 1224, 728).gameObject;
            string[] titles = { "HOLD THE LINE", "ARMORY POINTS", "READ THE STREETS" };
            string[] copy = {
                "Industrial Map: keep the generator online, E to repair, F to arm a lane. Dead District: no generator, survive endless waves.",
                "Hits, kills, medals and relays earn points. Spend them at the plaza armory on upgrades that stack in ranks.",
                "M opens the tactical map: yellow contacts, red boss. A mutant boss arrives every third wave. Answer distress signals for bonus."
            };
            for(int i=0;i<3;i++)
            {
                var card=Box("Briefing "+i,briefing.transform,40+i*390,222,364,407,new Color(.064f,.079f,.108f));
                HudStyle.Artwork(card.transform,i==2?3:i,0,111,364,185);
                Box("Edge",card.transform,0,184,364,2,Signal);
                Label("Title",card.transform,titles[i],20,205,326,50,30,Paper,headingFont);
                Label("Body",card.transform,copy[i],20,258,325,141,21,Muted,bodyFont);
            }
            dossier = At("Dossier", panel, 0, 260, 1224, 500).gameObject;
            var image = At("360 inspection", dossier.transform, 40, 0, 550, 440).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            image.raycastTarget = true; manualViewer = image.gameObject.AddComponent<FieldManualViewer>();
            Label("Inspect hint", dossier.transform, "DRAG TO ROTATE 360 / IDLE AUTO ROTATE", 40, 456, 550, 28, 14, Amber, monoFont, TextAlignmentOptions.Center);
            Button("PREVIOUS ENTRY", dossier.transform, "< PREV", 40, 0, 140, 44, () => ChangeDossier(-1));
            Button("NEXT ENTRY", dossier.transform, "NEXT >", 450, 0, 140, 44, () => ChangeDossier(1));
            dossierCounter = Label("Entry counter", dossier.transform, "", 190, 9, 250, 28, 15, Amber, monoFont, TextAlignmentOptions.Center);
            dossierName = Label("Entry name", dossier.transform, "", 630, 0, 550, 53, 38, Ivory, headingFont);
            dossierStatus = Label("Entry status", dossier.transform, "", 630, 58, 550, 45, 16, Amber, monoFont);
            dossierDescription = Label("Entry description", dossier.transform, "", 630, 108, 550, 90, 22, Ivory);
            for (int i = 0; i < 10; i++)   // stats table: one row per value, zebra striped
            {
                var row = Box("Stat row " + i, dossier.transform, 630, 208 + i * 25, 550, 24, i % 2 == 0 ? new Color(.09f, .11f, .15f, .92f) : new Color(.06f, .075f, .1f, .92f));
                statRows.Add((row.gameObject, Label("Key", row.transform, "", 12, 0, 300, 24, 15, Muted, monoFont, TextAlignmentOptions.MidlineLeft),
                    Label("Value", row.transform, "", 230, 0, 308, 24, 16, Ivory, monoFont, TextAlignmentOptions.MidlineRight)));
            }
            Label("Stats note", dossier.transform, "Live loadout values. Headshots use the target's multiplier.", 630, 468, 550, 28, 17, Muted);
            dossier.SetActive(false);
            SetManualTabVisual(0);
        }
        System.Action<bool> MakeManualTab(Transform parent, string title, float x, float y, float width, float height, UnityEngine.Events.UnityAction onClick)
        {
            var plate = Box(title, parent, x, y, width, height, Color.white);
            plate.raycastTarget = true;
            var btn = plate.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = plate;
            var edge = Box("Edge", plate.transform, 0, 0, 4, height, Signal);
            // Same look as the settings nav tabs: orange glow, thick edge and arrow on the active tab.
            var glow = HudStyle.Glow(plate.transform, .42f);
            glow.rectTransform.anchorMin = Vector2.zero;
            glow.rectTransform.anchorMax = Vector2.one;
            glow.rectTransform.offsetMin = new Vector2(-10, -8);
            glow.rectTransform.offsetMax = new Vector2(12, 8);
            var label = Label("Label", plate.transform, title, 22, 0, width - 60, height, 25, Paper, headingFont, TextAlignmentOptions.MidlineLeft);
            var arrow = Label("Arrow", plate.transform, ">", width - 34, 0, 24, height, 21, Signal, monoFont, TextAlignmentOptions.Midline);
            btn.onClick.AddListener(() => { PlayClick(false); onClick(); });
            btn.gameObject.AddComponent<MenuHoverSound>();
            return active =>
            {
                var c = btn.colors;
                c.normalColor = active ? new Color(.22f, .12f, .055f, .96f) : new Color(.066f, .083f, .11f, .80f);
                c.highlightedColor = active ? new Color(.29f, .15f, .07f, .98f) : new Color(.20f, .11f, .06f, .92f);
                c.selectedColor = c.normalColor;
                c.pressedColor = new Color(.36f, .18f, .07f, 1f);
                c.fadeDuration = .10f;
                btn.colors = c;
                plate.canvasRenderer.SetColor(c.normalColor);
                edge.rectTransform.sizeDelta = new Vector2(active ? 5 : 2, height);
                edge.color = active ? Signal : new Color(.45f, .52f, .60f, .42f);
                glow.gameObject.SetActive(active);
                label.color = active ? Paper : Muted;
                arrow.gameObject.SetActive(active);
            };
        }
        void SetManualTabVisual(int activeIndex)
        {
            if (setManualTabVisual == null) return;
            for (int i = 0; i < setManualTabVisual.Length; i++)
                setManualTabVisual[i]?.Invoke(i == activeIndex);
        }
        void OpenBriefing()
        {
            if (briefing != null) briefing.SetActive(true);
            if (dossier != null) dossier.SetActive(false);
            SetManualTabVisual(0);
        }
        void OpenDossier(bool weapons)
        {
            showWeapons = weapons;
            dossierIndex = 0;
            briefing.SetActive(false);
            dossier.SetActive(true);
            SetManualTabVisual(weapons ? 2 : 1);
            ChangeDossier(0);
        }
        void ChangeDossier(int delta)
        {
            var entries = System.Array.FindAll(manualEntries ?? System.Array.Empty<ManualEntry>(), e => e != null && e.visual != null && (e.weapon != null) == showWeapons);
            if (entries.Length == 0) { dossierName.text = "NO INTEL AVAILABLE"; return; }
            dossierIndex = (dossierIndex + delta + entries.Length) % entries.Length;
            var entry = entries[dossierIndex]; manualViewer.Show(entry);
            dossierName.text = entry.Title.ToUpperInvariant(); dossierDescription.text = entry.description; string[] stats = entry.Stats.Split('\n');
            for (int i = 0; i < statRows.Count; i++)
            {
                var parts = i < stats.Length ? stats[i].Split(new[] { "   " }, 2, System.StringSplitOptions.None) : null;
                statRows[i].row.SetActive(parts != null);
                if (parts != null) { statRows[i].key.text = parts[0]; statRows[i].value.text = parts.Length > 1 ? parts[1] : ""; }
            }
            dossierStatus.text = entry.weapon != null ? "STANDARD LOADOUT / " + (entry.weapon.kind == WeaponKind.Rifle ? "PRIMARY" : "SECONDARY") :
                entry.enemy.kind == EnemyKind.Boss ? "BOSS / EVERY THIRD WAVE" : entry.enemy.throwProjectile != null ? "RANGED THROWER / DEAD DISTRICT" : "MELEE HOSTILE / ALL MAPS";
            dossierCounter.text = (dossierIndex + 1) + " / " + entries.Length;
        }
    }
}
