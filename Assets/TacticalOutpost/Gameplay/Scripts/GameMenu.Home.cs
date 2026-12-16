using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.UI
{
    public sealed partial class GameMenu
    {
        internal static readonly Color Signal = new Color(1f, .49f, .12f);
        internal static readonly Color Ink = new Color(.035f, .047f, .058f);
        internal static readonly Color Paper = new Color(.95f, .955f, .94f);
        internal static bool BackPressed =>
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);

        public GameObject playerPrefab;
        RectTransform portrait;
        RectTransform wordmark;
        Texture2D selectionGlow;
        internal Texture2D SelectionGlow => selectionGlow != null ? selectionGlow : (selectionGlow = MakeGlow());
        MenuChoice[] options;
        MenuChoice returnButton;
        bool choosingMode;

        void BuildPortrait()
        {
            portrait = At("Portrait", overlay.transform, 0, 0, 0, 0);
            portrait.anchorMax = Vector2.one;
            portrait.anchorMin = Vector2.zero;
            portrait.offsetMin = portrait.offsetMax = Vector2.zero;
            var display = At("Player portrait", portrait, 0, 0, 0, 0);
            display.anchorMin = new Vector2(.68f, 0);
            display.anchorMax = new Vector2(.68f, 1);
            display.pivot = new Vector2(.5f, .5f);
            var aspect = display.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            aspect.aspectRatio = MenuOperator.Aspect;
            display.gameObject.AddComponent<RawImage>().raycastTarget = false;
            display.gameObject.AddComponent<MenuOperator>().Build(playerPrefab);
            var atmosphere = At("Embers", portrait.transform, 0, 0, 0, 0);
            atmosphere.anchorMin = Vector2.zero;
            atmosphere.anchorMax = Vector2.one;
            atmosphere.offsetMin = atmosphere.offsetMax = Vector2.zero;
            atmosphere.gameObject.AddComponent<MenuEmbers>().raycastTarget = false;
        }

        void AddWordmark(Transform parent, float x, float y, float width)
        {
            var title = At("BLACKOUT", parent, x, y, width, width / 3).gameObject.AddComponent<RawImage>();
            title.texture = Resources.Load<Texture2D>("BlackoutTitle");
            title.color = Paper;
            title.raycastTarget = false;
        }

        void BuildMainMenu()
        {
            wordmark = At("Brand", frame, 104, 183, 608, 215);
            wordmark.localRotation = Quaternion.Euler(0, 0, -2.8f);
            var series = Label("Operation", wordmark, "TACTICAL OUTPOST", 5, 0, 590, 36, 21, Signal, monoFont);
            series.characterSpacing = 18;
            AddWordmark(wordmark, 0, 7, 608);

            options = new[]
            {
                MakeOption("START", "START OPERATION", 436, OpenOperations),
                MakeOption("SETTINGS", "SETTINGS", 506, () => ShowPage(Page.Settings)),
                MakeOption("CONTROLS", "CONTROLS", 576, () => ShowPage(Page.Controls)),
                MakeOption("FIELD MANUAL", "FIELD MANUAL", 646, () => ShowPage(Page.FieldManual)),
                MakeOption("EXIT", "EXIT GAME", 744, Exit)
            };
            firstButton = options[0];
            PositionOptions(0);

            home = At("Home", frame, 0, 0, 1920, 1080).gameObject;
            BuildPrompts(home.transform, "W / S", "NAVIGATE");
            Label("Build", home.transform, "BLACKOUT   /   V" + Application.version, 1220, 998, 594, 34,
                17, new Color(.76f, .79f, .8f), monoFont, TextAlignmentOptions.MidlineRight);
        }

        internal void BuildPrompts(Transform parent, string keys, string action)
        {
            Box("Rule", parent, 106, 972, 1708, 1, new Color(.85f, .92f, 1, .26f));
            KeyHint(parent, 106, keys, action);
            KeyHint(parent, 332, "ENTER", "SELECT");
        }

        void KeyHint(Transform parent, float x, string keys, string action)
        {
            var key = Box("Key", parent, x, 998, 76, 34, new Color(.82f, .85f, .85f));
            Label("Key name", key.transform, keys, 0, 0, 76, 34, 21, Ink, headingFont, TextAlignmentOptions.Midline);
            Label("Action", parent, action, x + 90, 998, 122, 34, 21, Paper, headingFont, TextAlignmentOptions.MidlineLeft);
        }

        static Texture2D MakeGlow()
        {
            var glow = new Texture2D(128, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < glow.height; y++)
            for (int x = 0; x < glow.width; x++)
            {
                float edge = Mathf.Max(0, Mathf.Abs(x - 63.5f) - 44);
                float height = y - 15.5f;
                float falloff = Mathf.Exp(-edge * edge / 59f - height * height / 35f);
                glow.SetPixel(x, y, new Color(1, .24f, .04f, falloff * .51f));
            }
            glow.Apply(false, true);
            return glow;
        }

        void PositionOptions(float progress)
        {
            for (int i = 0; i < options.Length; i++)
            {
                var row = (RectTransform)options[i].transform;
                float remaining = 1 - Mathf.Clamp01((progress - .07f * i) / .72f);
                var position = row.anchoredPosition;
                position.x = 106 - 94 * remaining * remaining * remaining;
                row.anchoredPosition = position;
                // All baselines converge towards the same off-screen point on the right.
                float angle = Mathf.Atan2(-position.y - 535, 4800 - position.x) * Mathf.Rad2Deg;
                row.localRotation = Quaternion.Euler(0, 0, angle);
            }
        }

        MenuChoice MakeOption(string name, string text, float y, UnityEngine.Events.UnityAction action)
        {
            var hit = Box(name, frame, 106, y, 382, 64, Color.clear);
            hit.raycastTarget = true;
            var button = hit.gameObject.AddComponent<MenuChoice>();
            button.transition = Selectable.Transition.None;
            var label = Label("Label", hit.transform, text, 19, 0, 360, 64, 35, Paper, bodyFont, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 3;
            float width = Mathf.Ceil(label.preferredWidth) + 48;
            var bar = Box("Selection", hit.transform, 0, 3, width, 58, Signal);
            var glow = HudStyle.Glow(bar.transform);
            var marker = Label("Cursor", bar.transform, ">", -34, 0, 26, 58, 26, Signal, monoFont, TextAlignmentOptions.Midline);
            label.transform.SetAsLastSibling();
            button.ShowFocus = focused =>
            {
                bar.color = focused ? Signal : new Color(.016f, .023f, .032f, .54f);
                marker.gameObject.SetActive(focused);
                glow.gameObject.SetActive(focused);
                label.color = focused ? Ink : Paper;
            };
            button.ShowFocus(false);
            button.onClick.AddListener(() => { PlayClick(); action(); });
            return button;
        }

        internal void PlayClick(bool strong = true)
        {
            var clip = strong ? click : (clickSub != null ? clickSub : click);
            if (uiAudio != null && clip != null) uiAudio.PlayOneShot(clip, strong ? .48f : .44f);
        }

        internal void PlayHover(float volumeScale = 1f, float pitchScale = 1f, bool lightTick = false)
        {
            var clip = lightTick && hoverTickClip != null ? hoverTickClip : hoverClip;
            if (suppressHover || hoverAudio == null || clip == null) return;
            float now = Time.unscaledTime;
            if (now - lastHoverAudio < (lightTick ? 0.028f : 0.040f)) return;
            lastHoverAudio = now;
            hoverAudio.pitch = Mathf.Clamp(pitchScale * Random.Range(0.99f, 1.015f), 0.80f, 1.30f);
            hoverAudio.PlayOneShot(clip, (lightTick ? 0.44f : 0.40f) * Mathf.Clamp01(volumeScale));
        }

        internal void SelectSilently(GameObject target)
        {
            if (EventSystem.current == null || target == null) return;
            bool prev = suppressHover;
            suppressHover = true;
            try { EventSystem.current.SetSelectedGameObject(target); }
            finally { suppressHover = prev; }
        }

        // Crisp tactical-electronic HUD relay tick (~28ms): fixed-pitch odd-harmonic digital pulse + micro-switch transient.
        // Uses zero upward pitch glide so it sounds dry, sharp, and techy (never bubbly).
        static AudioClip BuildHoverClip()
        {
            const int sr = 44100;
            const float duration = 0.028f;
            int n = Mathf.RoundToInt(sr * duration);
            var samples = new float[n];
            uint seed = 0x51A7u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0007f);
                float tailFade = Mathf.Clamp01((1f - u) / 0.16f);

                seed = unchecked(seed * 1664525u + 1013904223u);
                float white = (seed >> 16) / 32768f - 1f;
                lp += (white - lp) * 0.22f;
                float hpClick = (white - lp) * Mathf.Exp(-t * 1250f) * 0.58f;

                // Fixed stepped digital harmonics (no sine glide) soft-saturated for crisp circuit timbre.
                float f1 = Mathf.Sin(2f * Mathf.PI * 2280f * t);
                float f2 = Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.42f;
                float f3 = Mathf.Sin(2f * Mathf.PI * 5120f * t) * 0.24f;
                float pulse = (float)System.Math.Tanh((f1 + f2 + f3) * 1.45f) * Mathf.Exp(-t * 155f) * 0.48f;
                float snap = Mathf.Sin(2f * Mathf.PI * 6600f * t) * Mathf.Exp(-t * 980f) * 0.30f;

                samples[i] = Mathf.Clamp((hpClick + pulse + snap) * attack * tailFade, -1f, 1f);
            }
            var clip = AudioClip.Create("Menu electronic hover", n, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // Stepped tactical-electronic confirmation lock-in (~62ms): crisp relay detent + clean digital telemetry harmonic.
        static AudioClip BuildClickClip()
        {
            const int sr = 44100;
            const float duration = 0.062f;
            int n = Mathf.RoundToInt(sr * duration);
            var samples = new float[n];
            uint seed = 0x9C31u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0008f);
                float tailFade = Mathf.Clamp01((1f - u) / 0.14f);

                seed = unchecked(seed * 1664525u + 1013904223u);
                float white = (seed >> 16) / 32768f - 1f;
                lp += (white - lp) * 0.25f;

                // Stage 1 (0..18ms): crisp mechanical-electronic detent click.
                float s1Env = Mathf.Exp(-t * 165f);
                float s1 = ((white - lp) * Mathf.Exp(-t * 1050f) * 0.55f
                    + (float)System.Math.Tanh((Mathf.Sin(2f * Mathf.PI * 1380f * t) + Mathf.Sin(2f * Mathf.PI * 2760f * t) * 0.45f) * 1.35f) * s1Env * 0.48f);

                // Stage 2 (17..62ms): clean high-tech stepped lock-in ping (fixed 2070 Hz + 4140 Hz).
                float s2 = 0f;
                if (t >= 0.017f)
                {
                    float t2 = t - 0.017f;
                    float a2 = Mathf.Clamp01(t2 / 0.0012f);
                    float s2Env = Mathf.Exp(-t2 * 82f) * a2;
                    float tone = Mathf.Sin(2f * Mathf.PI * 2070f * t2) * 0.58f
                        + Mathf.Sin(2f * Mathf.PI * 3105f * t2) * 0.24f
                        + Mathf.Sin(2f * Mathf.PI * 4140f * t2) * 0.20f;
                    s2 = (float)System.Math.Tanh(tone * 1.25f) * s2Env * 0.52f;
                }

                samples[i] = Mathf.Clamp((s1 + s2) * attack * tailFade, -1f, 1f);
            }
            var clip = AudioClip.Create("Command confirm", n, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void SetSection(Page page)
        {
            bool onHome = page == Page.Home;
            wordmark.localScale = Vector3.one * (onHome ? 1f : .72f);
            if (!onHome) returnButton = options[(int)page];
            foreach (var option in options)
            {
                option.Pinned = !onHome && option == returnButton;
                option.ShowFocus(option.Pinned);
                option.navigation = new Navigation { mode = Navigation.Mode.Vertical };
            }
        }

        void OpenOperations()
        {
            if (GuardUnsavedSettings()) return;
            CloseUnsavedPrompt();
            CloseDropdown();
            if (TryGetComponent<Outpost.PCG.PcgModeSelect>(out var modes)) modes.Open();
            else StartGame();
        }

        internal void ShowOperations(bool visible)
        {
            choosingMode = visible;
            frame.gameObject.SetActive(!visible);
            portrait.gameObject.SetActive(!visible);
            backdrop.SetOverview(visible);
            if (!visible)
            {
                returnButton = options[0];
                ShowPage(Page.Home);
            }
        }
    }
}
