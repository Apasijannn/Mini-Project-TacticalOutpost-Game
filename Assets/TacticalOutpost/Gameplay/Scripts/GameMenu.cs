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
        TMP_Text loadingLabel, settingsFeedback, qualityLabel;
        UnityEngine.UI.Slider volumeSlider, sensitivitySlider, fovSlider;
        UnityEngine.UI.Toggle bobToggle, fullscreenToggle;
        UnityEngine.UI.Button firstButton;
        int selectedQuality;
        bool loading;
        MenuBackdrop backdrop;
        readonly System.Collections.Generic.List<Canvas> hidden = new System.Collections.Generic.List<Canvas>();
        Texture2D gradient;
        AudioSource uiAudio;
        AudioClip click;
        GameObject briefing, dossier;
        FieldManualViewer manualViewer;
        TMP_Text dossierName, dossierDescription, dossierStatus, dossierCounter;
        readonly System.Collections.Generic.List<(GameObject row, TMP_Text key, TMP_Text value)> statRows = new System.Collections.Generic.List<(GameObject, TMP_Text, TMP_Text)>();
        bool showWeapons;
        int dossierIndex;

        void Awake() { Instance = this; GameOptions.ApplyGlobal(); }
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
            var music = gameObject.AddComponent<AudioSource>();
            music.clip = Resources.Load<AudioClip>("Audio/MenuMusic");
            if (music.clip == null) yield break;
            music.loop = true; music.ignoreListenerPause = true; music.volume = 0; music.Play();
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { music.volume = .6f * t / 2f; yield return null; }
            music.volume = .6f;
        }
        void Update()
        {
            if (!mainMenu || loading) return;
            if (backdrop != null && backdrop.Ready && content.alpha < 1f)
            {
                loadingScreen.SetActive(false);
                content.alpha = Mathf.MoveTowards(content.alpha, 1f, Time.unscaledDeltaTime * 1.9f);
                PositionOptions(content.alpha);
                content.interactable = true;
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
                    EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
            }
            if (choosingMode) return;
            if (CurrentPage != Page.Home && BackPressed) ShowPage(Page.Home);
        }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f; AudioListener.pause = false; AudioListener.volume = GameOptions.Volume;
            if (gradient != null) Destroy(gradient);
            if (selectionGlow != null) Destroy(selectionGlow);
            if (click != null) Destroy(click);
        }
        public void TogglePause()
        {
            if (mainMenu || loading || overlay == null) return;
            var hp = PlayerHealth.Instance; var wave = WaveDirector.Instance;
            if (hp == null || hp.IsDead || (wave != null && (wave.CurrentPhase == WaveDirector.Phase.Defeat || wave.CurrentPhase == WaveDirector.Phase.Victory))) return;
            if (IsPaused)
            {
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
            AudioListener.volume = GameOptions.Volume;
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
            Time.timeScale = 1f; AudioListener.pause = false; AudioListener.volume = GameOptions.Volume; FpsController.LockCursor(false);
            loadingLabel.text = path == GameScene ? "DEPLOYING TO THE OUTPOST..." : "RETURNING TO COMMAND...";
            loadingScreen.SetActive(true); yield return null;
            yield return SceneManager.LoadSceneAsync(path);
        }
        public void ShowPage(Page page)
        {
            if (CurrentPage == Page.Settings) AudioListener.volume = GameOptions.Volume;
            CurrentPage = page;
            home.SetActive(page == Page.Home); settings.SetActive(page == Page.Settings);
            controls.SetActive(page == Page.Controls); manual.SetActive(page == Page.FieldManual);
            if (page == Page.Settings) RefreshSettings();
            SetSection(page);
            if (EventSystem.current != null)
            {
                var selected = page == Page.Home ? (UnityEngine.UI.Selectable)(returnButton ?? firstButton) :
                    page == Page.Settings ? volumeSlider : (page == Page.Controls ? controls : manual).GetComponentInChildren<UnityEngine.UI.Selectable>();
                EventSystem.current.SetSelectedGameObject(selected.gameObject);
                // Reopening pause can retain the same selection without dispatching OnSelect.
                if (page == Page.Home && selected is MenuChoice choice) choice.ShowFocus(true);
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
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = primary ? new Color(.75f, .46f, .14f) : new Color(.46f, .19f, .055f);
            colors.fadeDuration = .12f; button.colors = colors;
            if (primary) HudStyle.Glow(image.transform);
            Box("Edge", image.transform, 0, 0, primary ? 5 : 2, height, primary ? Ivory : accent);
            Label("Label", image.transform, text, 24, 0, width - 42, height, height > 60 ? 29 : 22,
                primary ? new Color(.055f, .07f, .065f) : Ivory, headingFont, TextAlignmentOptions.MidlineLeft);
            button.onClick.AddListener(() => { PlayClick(); action(); }); return button;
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
            click = AudioClip.Create("Command confirm", 1600, 1, 22050, false); var samples = new float[1600];
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(i * .22f) * Mathf.Sin(Mathf.PI * i / samples.Length) * .16f;
            click.SetData(samples, 0); ShowPage(Page.Home);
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
            var panel = PagePanel("Settings", "OPTIONS", "SETTINGS", "Apply to save changes. Back restores your previous settings."); settings = panel.gameObject;
            Box("Divider",panel,695,214,1,386,HudStyle.Rule);
            Box("Footer rule",panel,40,650,1144,1,HudStyle.Rule);
            volumeSlider = SettingSlider(panel, "MASTER VOLUME", 214, 0, 1, value => (value * 100).ToString("F0") + "%");
            sensitivitySlider = SettingSlider(panel, "MOUSE SENSITIVITY", 350, .04f, .3f, value => (value / .11f).ToString("F2") + "x");
            fovSlider = SettingSlider(panel, "FIELD OF VIEW", 486, 60, 100, value => value.ToString("F0") + " deg");
            fovSlider.wholeNumbers = true; volumeSlider.onValueChanged.AddListener(value => AudioListener.volume = value);
            var display = Box("Display options",panel,722,214,462,386,Color.clear);
            bobToggle = SettingToggle(display.transform, "HEAD BOB", 0);
            fullscreenToggle = SettingToggle(display.transform, "FULLSCREEN", 136);
            var quality = Button("QUALITY", display.transform, "", 12, 272, 450, 114, () => {
                selectedQuality = (selectedQuality + 1) % QualitySettings.names.Length; UpdateQuality();
            }); qualityLabel = quality.GetComponentInChildren<TMP_Text>();
            Button("RESET DEFAULTS", panel, "RESTORE DEFAULTS", 40, 690, 324, 72, ResetSettings);
            Button("APPLY SETTINGS", panel, "APPLY CHANGES    >", 860, 690, 324, 72, ApplySettings, true);
            settingsFeedback = Label("Settings status", panel, "", 384, 705, 456, 44, 21, Muted, bodyFont, TextAlignmentOptions.MidlineRight);
        }
        UnityEngine.UI.Slider SettingSlider(Transform parent, string title, float y, float min, float max, System.Func<float, string> format)
        {
            Box(title + " row",parent,40,y,620,114,new Color(.066f,.083f,.11f,.84f));
            Label(title,parent,title,62,y+20,430,38,26,Paper,headingFont);
            var value = Label(title + " value", parent, "", 498, y+20, 140, 36, 23, Signal, monoFont, TextAlignmentOptions.TopRight);
            var rect = At(title + " slider", parent, 62, y + 66, 576, 32);
            var hit = rect.gameObject.AddComponent<UnityEngine.UI.Image>(); hit.color = Color.clear;
            var slider = rect.gameObject.AddComponent<UnityEngine.UI.Slider>(); slider.minValue = min; slider.maxValue = max;
            Box("Track", rect, 0, 11, 576, 10, new Color(.13f,.15f,.19f));
            var fillArea = At("Fill area", rect, 0, 11, 576, 10); var fill = Box("Fill", fillArea, 0, 0, 576, 10, Signal);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            // Same orange bloom as the toggles, hugging the bar so it grows with the value.
            var bloom = HudStyle.Glow(fill.transform, .9f).rectTransform;
            bloom.anchorMin = Vector2.zero; bloom.anchorMax = Vector2.one;
            bloom.offsetMin = new Vector2(-16, -15); bloom.offsetMax = new Vector2(16, 15);
            var handleArea = At("Handle area", rect, 8, 0, 560, 32); var handle = Box("Handle", handleArea, 0, 0, 16, 30, Ivory);
            handle.raycastTarget = true; handle.rectTransform.pivot = new Vector2(.5f, .5f); handle.rectTransform.sizeDelta = new Vector2(16, 0);
            slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform; slider.targetGraphic = handle;
            {
                var colors = slider.colors;
                colors.selectedColor = colors.highlightedColor = Signal;
                slider.colors = colors;
            }
            slider.onValueChanged.AddListener(v => value.text = format(v)); value.text = format(slider.value); return slider;
        }
        UnityEngine.UI.Toggle SettingToggle(Transform parent, string title, float y)
        {
            var row = Box(title,parent,12,y,450,114,Color.white);
            row.raycastTarget=true;
            var toggle = row.gameObject.AddComponent<UnityEngine.UI.Toggle>();
            var track = Box("Track",row.transform,315,36,110,42,Ink);
            var mark = Box("Check",track.transform,0,0,110,42,Signal);
            var light = HudStyle.Glow(mark.transform);
            toggle.targetGraphic = row;
            toggle.graphic = mark;
            toggle.toggleTransition=UnityEngine.UI.Toggle.ToggleTransition.None;
            var colors=toggle.colors;
            colors.normalColor=new Color(.066f,.083f,.11f,.84f);
            colors.selectedColor=colors.highlightedColor=new Color(.24f,.15f,.09f);
            toggle.colors=colors;
            Label("Title",row.transform,title,22,0,271,114,26,Paper,headingFont,TextAlignmentOptions.MidlineLeft);
            var value=Label("State",track.transform,"",0,0,110,42,22,Paper,headingFont,TextAlignmentOptions.Center);
            void Sync(bool on)
            {
                value.text = on ? "ON" : "OFF";
                value.color = on ? Ink : Muted;
                light.gameObject.SetActive(on);
            }
            toggle.onValueChanged.AddListener(Sync);
            Sync(toggle.isOn);
            return toggle;
        }
        void UpdateQuality() { qualityLabel.text = "QUALITY     <color=#FF913D>" + QualitySettings.names[selectedQuality].ToUpperInvariant() + "   ></color>"; }
        void RefreshSettings()
        {
            volumeSlider.value = GameOptions.Volume; sensitivitySlider.value = GameOptions.Sensitivity; fovSlider.value = GameOptions.FieldOfView;
            bobToggle.isOn = GameOptions.HeadBob; fullscreenToggle.isOn = GameOptions.Fullscreen;
            selectedQuality = GameOptions.Quality; UpdateQuality(); settingsFeedback.text = "";
        }
        void ResetSettings()
        {
            volumeSlider.value = 1; sensitivitySlider.value = .11f; fovSlider.value = 70; bobToggle.isOn = true; fullscreenToggle.isOn = Screen.fullScreen;
            selectedQuality = QualitySettings.GetQualityLevel(); UpdateQuality(); settingsFeedback.text = "Defaults restored. Apply to save.";
        }
        public void ApplySettings()
        {
            GameOptions.Save(volumeSlider.value, sensitivitySlider.value, fovSlider.value, bobToggle.isOn, selectedQuality, fullscreenToggle.isOn);
            settingsFeedback.text = "Settings saved.";
        }
        void BuildControls()
        {
            var panel = PagePanel("Controls", "OPERATOR CONTROLS", "CONTROLS", "Keyboard and mouse bindings. Orange keys are active in gameplay."); controls = panel.gameObject;
            var keyboard = At("Keyboard diagram", panel, 40, 224, 860, 300);
            KeyRow(keyboard, 0, "ESC F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12", 55);
            KeyRow(keyboard, 54, "~ 1 2 3 4 5 6 7 8 9 0 - = BKSP", 52);
            KeyRow(keyboard, 103, "TAB Q W E R T Y U I O P [ ] |", 52);
            KeyRow(keyboard, 152, "CAPS A S D F G H J K L ; ' ENTER", 52);
            KeyRow(keyboard, 201, "LSHIFT Z X C V B N M , . / RSHIFT", 52);
            KeyRow(keyboard, 250, "LCTRL WIN ALT SPACE ALT WIN MENU RCTRL", 52);
            var mouse = Box("Mouse diagram", panel, 968, 224, 180, 245, new Color(.09f, .13f, .13f));
            Box("Left button", mouse.transform, 8, 8, 78, 92, new Color(.30f, .25f, .15f)); Box("Right button", mouse.transform, 94, 8, 78, 92, new Color(.30f, .25f, .15f));
            Label("LMB", mouse.transform, "LMB\nFIRE", 8, 20, 78, 70, 18, Amber, monoFont, TextAlignmentOptions.Center);
            Label("RMB", mouse.transform, "RMB\nAIM", 94, 20, 78, 70, 18, Amber, monoFont, TextAlignmentOptions.Center);
            Box("Wheel", mouse.transform, 85, 17, 10, 38, Muted); Label("Look", mouse.transform, "MOUSE\nLOOK / AIM", 8, 125, 164, 90, 20, Ivory, monoFont, TextAlignmentOptions.Center);
            var arrows = At("Arrow keys", panel, 968, 477, 180, 74);
            string[] arrowNames = { "UP", "LEFT", "DOWN", "RIGHT" };
            for (int i = 0; i < arrowNames.Length; i++)
            {
                float x = i == 0 ? 61 : (i - 1) * 61, y = i == 0 ? 0 : 38;
                var key = Box(arrowNames[i], arrows, x, y, 57, 34, new Color(.28f,.125f,.043f));
                Label("Key label", key.transform, arrowNames[i], 0, 0, 57, 34, 13, Amber, monoFont, TextAlignmentOptions.Center);
            }
            string[] keys = { "WASD / ARROWS", "L-SHIFT", "L-CTRL / C", "SPACE", "LMB / RMB", "R / I", "1 / 2 / Q", "M", "ESC" };
            string[] actions = { "Move", "Sprint forward", "Crouch", "Jump", "Fire / aim down sights", "Reload / inspect", "Select / swap weapon", "Expand the minimap", "Pause / close menu" };
            for (int i = 0; i < keys.Length; i++)
            {
                float x = 40 + i % 3 * 390, y = 565 + i / 3 * 48;
                Label("Binding " + keys[i], panel, keys[i], x, y, 170, 35, 17, Amber, monoFont);
                Label("Action " + keys[i], panel, actions[i], x + 174, y - 1, 210, 40, 22, Ivory);
            }
            Label("Debug hint", panel, "SURVIVAL    3 / 4 / 5  UPGRADE     G / H / J / K  VIPER     V  REVIVE     T  RELAY     X  EXTRACT     F10  DIRECTOR", 40, 744, 1140, 32, 16, Signal, monoFont);
        }
        void KeyRow(Transform parent, float y, string row, float width)
        {
            float x = 0;
            foreach (string key in row.Split(' '))
            {
                float w = key == "SPACE" ? 320 : key == "LSHIFT" || key == "RSHIFT" ? 94 : key == "ENTER" || key == "BKSP" ? 82 : key == "TAB" || key == "CAPS" || key == "LCTRL" || key == "RCTRL" ? 76 : width;
                bool bound = " ESC 1 2 3 4 5 Q W A S D LSHIFT LCTRL C SPACE R I M F8 F10 G H J K E F V T X ".Contains(" " + key + " ");
                var box = Box("Key " + key, parent, x, y, w - 4, 42, bound ? new Color(.28f,.125f,.043f) : new Color(.072f,.095f,.123f));
                Box("Key edge", box.transform, 0, 40, w - 4, 2, bound ? Amber : new Color(.23f, .29f, .27f));
                Label("Key label", box.transform, key, 0, 0, w - 4, 40, key.Length > 3 ? 15 : 18, bound ? Amber : Muted, monoFont, TextAlignmentOptions.Center); x += w;
            }
        }
        void BuildManual()
        {
            var panel = PagePanel("Field manual", "INTELLIGENCE", "FIELD MANUAL", "Review the mission, inspect hostiles and browse your equipment."); manual = panel.gameObject;
            Button("BRIEFING", panel, "BRIEFING", 40, 195, 350, 46, () => { briefing.SetActive(true); dossier.SetActive(false); });
            Button("HOSTILES", panel, "HOSTILES", 420, 195, 350, 46, () => OpenDossier(false));
            Button("ARSENAL", panel, "ARSENAL", 800, 195, 384, 46, () => OpenDossier(true));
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
            Label("Manual footer",briefing.transform,"VIPER     /     G   HOLD        H   REPAIR        J   AUTO        K   FOLLOW",40,674,1144,38,20,Signal,monoFont);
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
        }
        void OpenDossier(bool weapons) { showWeapons = weapons; dossierIndex = 0; briefing.SetActive(false); dossier.SetActive(true); ChangeDossier(0); }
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
