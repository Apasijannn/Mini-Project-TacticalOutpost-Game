using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Persistent full-screen black transition & loading overlay that stays alive across scene loads
    /// and additive world/environment setup, revealing the scene only once gameplay is fully ready.
    /// </summary>
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        static SceneLoadingOverlay instance;
        public static bool IsActive => instance != null && instance.active;

        CanvasGroup group;
        TMP_Text titleText, statusText, percentText;
        Image fillBar;
        RawImage wordmark;

        bool active;
        bool fadingOut;
        float targetProgress;
        float shownProgress;
        float lastTouchTime;

        const float BarWidth = 540f;
        const float SafetyTimeout = 16f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
        }

        static SceneLoadingOverlay Ensure()
        {
            if (instance != null) return instance;
            var go = new GameObject("SceneLoadingOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoadingOverlay>();
            instance.Build();
            return instance;
        }

        void Build()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9999;

            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = true;
            group.interactable = false;

            // Pure black full-screen backdrop so no half-loaded world ever flashes through.
            var bgGo = new GameObject("BlackScreen", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = Color.black;
            bgImg.raycastTarget = true;

            var center = new GameObject("LoadingBlock", typeof(RectTransform));
            center.transform.SetParent(transform, false);
            var cRt = (RectTransform)center.transform;
            cRt.anchorMin = cRt.anchorMax = cRt.pivot = new Vector2(0.5f, 0.5f);
            cRt.anchoredPosition = new Vector2(0f, -12f);
            cRt.sizeDelta = new Vector2(BarWidth, 170f);

            // Subtle BLACKOUT wordmark above the loading bar if present in Resources.
            var titleTex = Resources.Load<Texture2D>("BlackoutTitle");
            if (titleTex != null)
            {
                var wmGo = new GameObject("Wordmark", typeof(RectTransform), typeof(RawImage));
                wmGo.transform.SetParent(center.transform, false);
                var wmRt = (RectTransform)wmGo.transform;
                wmRt.anchorMin = wmRt.anchorMax = wmRt.pivot = new Vector2(0.5f, 1f);
                wmRt.anchoredPosition = new Vector2(0f, 74f);
                wmRt.sizeDelta = new Vector2(360f, 120f);
                wordmark = wmGo.GetComponent<RawImage>();
                wordmark.texture = titleTex;
                wordmark.color = new Color(.95f, .955f, .94f, .92f);
                wordmark.raycastTarget = false;
            }

            var mono = GameMenu.Instance != null && GameMenu.Instance.monoFont != null
                ? GameMenu.Instance.monoFont
                : TMP_Settings.defaultFontAsset;
            var head = GameMenu.Instance != null && GameMenu.Instance.headingFont != null
                ? GameMenu.Instance.headingFont
                : mono;

            // Destination / Operation title above bar.
            titleText = MakeLabel("Title", center.transform, head, 24f, new Color(.95f, .955f, .94f, .90f),
                TextAlignmentOptions.BottomLeft, new Vector2(0f, 36f), new Vector2(BarWidth - 110f, 36f));
            titleText.characterSpacing = 5f;
            titleText.text = "LOADING";

            // Live percentage readout on the right.
            percentText = MakeLabel("Percent", center.transform, mono, 24f, GameMenu.Signal,
                TextAlignmentOptions.BottomRight, new Vector2(BarWidth - 110f, 36f), new Vector2(110f, 36f));
            percentText.characterSpacing = 2f;
            percentText.text = "0%";

            // Sleek horizontal loading bar track + fill.
            var trackGo = new GameObject("BarTrack", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(center.transform, false);
            var trackRt = (RectTransform)trackGo.transform;
            trackRt.anchorMin = trackRt.anchorMax = trackRt.pivot = new Vector2(0f, 0.5f);
            trackRt.anchoredPosition = new Vector2(0f, -8f);
            trackRt.sizeDelta = new Vector2(BarWidth, 6f);
            trackGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);

            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = fillRt.anchorMax = fillRt.pivot = new Vector2(0f, 0.5f);
            fillRt.anchoredPosition = Vector2.zero;
            fillRt.sizeDelta = new Vector2(0f, 6f);
            fillBar = fillGo.GetComponent<Image>();
            fillBar.color = GameMenu.Signal;

            // Subtle stage subtitle below the bar.
            statusText = MakeLabel("Status", center.transform, mono, 15f, new Color(.72f, .77f, .81f, .82f),
                TextAlignmentOptions.TopLeft, new Vector2(0f, -24f), new Vector2(BarWidth, 28f));
            statusText.characterSpacing = 3.5f;
            statusText.text = "LOADING WORLD...";

            gameObject.SetActive(false);
        }

        static TMP_Text MakeLabel(string name, Transform parent, TMP_FontAsset font, float size, Color color,
            TextAlignmentOptions align, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = font != null ? font : TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        public static void Begin(string title, string status = "LOADING WORLD...")
        {
            var o = Ensure();
            o.active = true;
            o.fadingOut = false;
            o.targetProgress = 0.04f;
            o.shownProgress = 0f;
            o.lastTouchTime = Time.unscaledTime;
            o.titleText.text = string.IsNullOrEmpty(title) ? "LOADING" : title.ToUpperInvariant();
            o.statusText.text = string.IsNullOrEmpty(status) ? "LOADING WORLD..." : status.ToUpperInvariant();
            o.RefreshBar();
            o.group.blocksRaycasts = true;
            o.gameObject.SetActive(true);
        }

        public static void SetProgress(float progress01, string status = null)
        {
            if (instance == null || !instance.active) return;
            instance.targetProgress = Mathf.Max(instance.targetProgress, Mathf.Clamp01(progress01));
            instance.lastTouchTime = Time.unscaledTime;
            if (!string.IsNullOrEmpty(status))
                instance.statusText.text = status.ToUpperInvariant();
        }

        public static void Finish(string status = "READY")
        {
            if (instance == null || !instance.active) return;
            instance.targetProgress = 1f;
            instance.lastTouchTime = Time.unscaledTime;
            if (!string.IsNullOrEmpty(status))
                instance.statusText.text = status.ToUpperInvariant();
            instance.fadingOut = true;
        }

        public static bool IsOpaque => instance != null && instance.active && instance.group.alpha >= 0.99f;

        void RefreshBar()
        {
            float p = Mathf.Clamp01(shownProgress);
            if (fillBar != null) fillBar.rectTransform.sizeDelta = new Vector2(BarWidth * p, 6f);
            if (percentText != null) percentText.text = Mathf.RoundToInt(p * 100f) + "%";
        }

        void Update()
        {
            if (!active) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Safety valve so an unexpected scene path can never trap the player on black.
            if (!fadingOut && Time.unscaledTime - lastTouchTime > SafetyTimeout)
                fadingOut = true;

            float climbSpeed = fadingOut ? 4.2f : 1.65f;
            shownProgress = Mathf.MoveTowards(shownProgress, targetProgress, dt * climbSpeed);
            RefreshBar();

            if (!fadingOut)
            {
                group.alpha = Mathf.MoveTowards(group.alpha, 1f, dt * 6.5f);
            }
            else if (shownProgress >= 0.995f)
            {
                group.blocksRaycasts = false;
                group.alpha = Mathf.MoveTowards(group.alpha, 0f, dt * 2.6f);
                if (group.alpha <= 0.005f)
                {
                    group.alpha = 0f;
                    active = false;
                    fadingOut = false;
                    gameObject.SetActive(false);
                }
            }
        }
    }
}
