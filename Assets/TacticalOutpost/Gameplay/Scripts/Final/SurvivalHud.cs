using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.UI;
using Outpost.Player;
using Outpost.Enemy;
using Outpost.UI;
using static Outpost.UI.HudStyle;

namespace Outpost.Final
{
    internal sealed partial class SurvivalRun
    {
        static readonly Vector2 Mid = new Vector2(.5f,.5f);
        static readonly Color Ink = new Color(.018f,.028f,.044f,.96f);
        static readonly Color Slate = new Color(.08f,.11f,.14f,.93f);
        Canvas hud;
        Transform live, dashboard, cards, medalBar, evac;
        RectTransform radioBubble;
        CanvasGroup radioGroup;
        Image radioBg, radioAccent, radioFillBar, radioChipBg;
        Image radioAvatarBg, radioAvatarRim, chatBubbleBg, chatTailOuter, chatTailInner;
        RawImage radioPortrait;
        TMP_Text radioCmdBadge;
        Image[] radioBorders, radioEqBars, chatBorders;
        TMP_Text radioHeader, radioChipText, subtitle;
        TMP_Text offerTitle, armoryTag, cardsHint;
        TMP_Text xp, objective, medalLabel, remaining, waypoint, rendezvous;
        TMP_Text metrics, plan, decisions, debugTitle, state;
        readonly TMP_Text[] perkTitle = new TMP_Text[3], perkDesc = new TMP_Text[3];
        readonly Image[] bars = new Image[4];
        readonly float[] radioEqSamples = new float[64];
        readonly float[] radioEqSmooth = new float[3];
        string radioSource = "VIPER", radioMessage = "";
        float radioStart = -10f, radioDuration = 3.8f;
        float subtitleUntil, medalUntil, runTime;
        float radioVisAlpha;
        static Sprite cachedLeftTailSprite;
        static Texture2D cachedCommandAvatar;
        Texture2D viperPortraitTex;
        Vector3 cameraStart;
        Quaternion cameraRotation;

        static Transform Block(Transform p, string id, float x, float y, float w, float h, Color color)
            => Box(id,p,Mid,new Vector2(x,y),new Vector2(w,h),color).transform;

        static TMP_Text Label(Transform p, string content, float x, float y, float w, float h, int size,
            Color color, bool mono = false, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var t = Text(content.Length > 0 ? content : "Readout", p, size, align, Mid, new Vector2(x,y),new Vector2(w,h),mono);
            t.color = color;
            t.text = content;
            return t;
        }

        static void Fill(Transform node)
        {
            var rect = (RectTransform)node;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        VolumeProfile grade;
        void GradeScene()
        {
            var camera = motor.playerCamera;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.volumeLayerMask |= 1;
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 90;
            grade = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = grade;
            var color = grade.Add<ColorAdjustments>();
            color.saturation.Override(-17f);
            color.postExposure.Override(FinalMode.SelectedMap == FinalMode.Map.Industrial ? -.78f : .08f);
            var edge = grade.Add<Vignette>();
            edge.intensity.Override(.27f);
            edge.smoothness.Override(.53f);
            if (FinalMode.SelectedMap == FinalMode.Map.Industrial)
                grade.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        }

        void BuildHud()
        {
            GradeScene();
            var go = new GameObject("Survival HUD",typeof(Canvas),typeof(CanvasScaler));
            go.transform.SetParent(transform,false);
            hud = go.GetComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceOverlay;
            hud.sortingOrder = 79;
            var scale = go.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1920,1080);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            live = Block(go.transform,"Survival",0,0,1,1,Color.clear);
            Fill(live);
            var tracker = Fade("Objectives",live,new Vector2(0,1),new Vector2(44,-368),new Vector2(398,112)).transform;
            tracker.localRotation = Quaternion.Euler(0,0,-1.15f);
            Block(tracker,"Signal",-158,55,82,3,Amber);
            xp = Label(tracker,"",-14,27,336,50,35,Ivory,false,Left);
            objective = Label(tracker,"",-14,-23,336,58,19,Ivory,true,Left);
            BuildRadioBubble();
            medalBar = Fade("Medal",live,Mid,new Vector2(0,121),new Vector2(526,50)).transform;
            Patch(medalBar,new Vector2(-172,0),58,Amber,8);
            medalLabel = Label(medalBar,"",31,0,342,46,25,Ivory);
            medalBar.gameObject.AddComponent<HudReveal>().offset = new Vector2(0,18);
            medalBar.gameObject.SetActive(false);
            waypoint = Label(Block(live,"Relay",0,0,272,44,Panel),"",0,0,266,58,19,Amber);
            rendezvous = Label(Block(live,"Exfil",0,0,272,44,Panel),"",0,0,266,58,19,Ally);
            armoryTag = Label(Block(live,"Armory",0,0,272,44,Panel),"",0,0,266,58,19,Amber);
            BuildCards();
            BuildDashboard();
        }

        static Sprite GetLeftTailSprite()
        {
            if (cachedLeftTailSprite != null) return cachedLeftTailSprite;
            const int w = 16, h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Left-pointing triangle: sharp tip at (x = 0, y = h*0.5), full vertical base at right edge (x = w-1).
                    float t = x / (float)(w - 1); // 0 at left tip, 1 at right base
                    float halfH = t * (h * 0.5f);
                    float distFromCenter = Mathf.Abs(y - (h - 1) * 0.5f);
                    float alpha = Mathf.Clamp01(halfH - distFromCenter + 0.85f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply(false, true);
            cachedLeftTailSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return cachedLeftTailSprite;
        }

        // Crisp procedural military radar / comms emblem for COMMAND & OPS transmissions so their avatar tile
        // matches the visual weight and framing of VIPER's portrait photo.
        static Texture2D GetCommandAvatarTexture()
        {
            if (cachedCommandAvatar != null) return cachedCommandAvatar;
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var bg = new Color(.045f, .035f, .022f, 1f);
            var grid = new Color(1f, .56f, .16f, .10f);
            var ring = new Color(1f, .56f, .16f, .42f);
            var bright = new Color(1f, .64f, .24f, 1f);
            var cx = n * 0.5f;
            var cy = n * 0.57f;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    Color c = bg;
                    // Subtle tactical grid + crosshair lines
                    if (x % 16 == 0 || y % 16 == 0) c = Color.Lerp(c, grid, grid.a);
                    float dx = x - cx;
                    float dy = y - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // Soft radial glow behind emblem
                    float glow = Mathf.Exp(-(r * r) / (2f * 26f * 26f)) * 0.24f;
                    c = Color.Lerp(c, bright, glow);

                    // Outer radar ring & inner ring
                    float outerR = Mathf.Clamp01(1.35f - Mathf.Abs(r - 31f));
                    float innerR = Mathf.Clamp01(1.25f - Mathf.Abs(r - 19f));
                    c = Color.Lerp(c, ring, Mathf.Max(outerR * 0.72f, innerR * 0.55f));

                    // Broadcast signal arcs (left and right of antenna mast)
                    if (Mathf.Abs(Mathf.Cos(ang)) > 0.55f && dy > -10f && dy < 20f)
                    {
                        float arc1 = Mathf.Clamp01(1.4f - Mathf.Abs(r - 13f));
                        float arc2 = Mathf.Clamp01(1.4f - Mathf.Abs(r - 23f));
                        c = Color.Lerp(c, bright, Mathf.Max(arc1, arc2) * 0.85f);
                    }

                    // Central radio mast + beacon tip
                    float mastHalfW = Mathf.Lerp(5.5f, 1.4f, Mathf.Clamp01((y - (cy - 22f)) / 24f));
                    if (y >= cy - 22f && y <= cy + 2f && Mathf.Abs(dx) <= mastHalfW)
                    {
                        float edge = Mathf.Clamp01(mastHalfW - Mathf.Abs(dx) + 0.6f);
                        bool hollow = y < cy - 6f && Mathf.Abs(dx) < mastHalfW - 2.2f && ((int)(y - cy) % 6 != 0);
                        if (!hollow) c = Color.Lerp(c, bright, edge * 0.92f);
                    }
                    float tip = Mathf.Clamp01(4.2f - Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy + 4f)));
                    if (tip > 0f) c = Color.Lerp(c, Color.white, tip * 0.95f);

                    // Subtle dark gradient strip along bottom for the CMD/OPS tag
                    if (y < 22) c = Color.Lerp(c, new Color(.02f, .016f, .012f, 1f), (22 - y) / 22f * 0.85f);

                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply(false, true);
            cachedCommandAvatar = tex;
            return cachedCommandAvatar;
        }

        void BuildRadioBubble()
        {
            const float W = 480f, H = 116f;
            var bl = Vector2.zero;
            var bc = new Vector2(0.5f, 0f);
            viperPortraitTex = Resources.Load<Texture2D>("Portraits/Viper");

            // Anchored cleanly at bottom-center of screen (never stacked over VIPER's left HP card).
            var go = new GameObject("Comms Bubble", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(live, false);
            radioBubble = (RectTransform)go.transform;
            radioBubble.anchorMin = radioBubble.anchorMax = radioBubble.pivot = bc;
            radioBubble.anchoredPosition = new Vector2(0f, 38f);
            radioBubble.sizeDelta = new Vector2(W, H);
            radioGroup = go.GetComponent<CanvasGroup>();
            radioGroup.alpha = 0f;
            radioGroup.interactable = false;
            radioGroup.blocksRaycasts = false;

            // Outer tactical radio card + hairline borders + left accent strip.
            radioBg = Box("Body", radioBubble, bl, Vector2.zero, new Vector2(W, H), new Color(.018f, .028f, .044f, .94f));
            radioBorders = new[]
            {
                Box("BorderTop", radioBubble, bl, new Vector2(0f, H - 1f), new Vector2(W, 1f), Ally),
                Box("BorderBot", radioBubble, bl, Vector2.zero, new Vector2(W, 1f), Ally),
                Box("BorderRight", radioBubble, bl, new Vector2(W - 1f, 0f), new Vector2(1f, H), Ally),
            };
            radioAccent = Box("Accent", radioBubble, bl, Vector2.zero, new Vector2(4f, H), Ally);
            Box("HeaderRule", radioBubble, bl, new Vector2(14f, 80f), new Vector2(W - 28f, 1f), new Color(.84f, .90f, .95f, .14f));

            // Animated 3-bar mini tactical radio equalizer in the header.
            radioEqBars = new Image[3];
            for (int i = 0; i < 3; i++)
                radioEqBars[i] = Box("Eq" + i, radioBubble, bl, new Vector2(16f + i * 6f, 91f), new Vector2(3.5f, 12f), Ally);

            radioHeader = Text("Speaker", radioBubble, 15, TextAnchor.MiddleLeft, bl, new Vector2(42f, 85f), new Vector2(262f, 26f), true);
            radioHeader.characterSpacing = 3.2f;
            radioHeader.color = Ally;

            // Right-side status / distance pill chip.
            radioChipBg = Box("ChipBg", radioBubble, bl, new Vector2(W - 158f, 87f), new Vector2(144f, 22f), new Color(.09f, .14f, .19f, .90f));
            radioChipText = Text("ChipText", radioChipBg.transform, 14, TextAnchor.MiddleCenter, bl, Vector2.zero, new Vector2(144f, 22f), true);
            radioChipText.characterSpacing = 1.1f;
            radioChipText.color = Ivory;

            // Left portrait box (60x60) inside the body row showing VIPER's photo (or CMD/OPS badge for Command radio).
            const float AvX = 14f, AvY = 12f, AvSize = 60f;
            radioAvatarBg = Box("AvatarFrame", radioBubble, bl, new Vector2(AvX, AvY), new Vector2(AvSize, AvSize), new Color(.01f, .016f, .026f, .96f));
            var faceGo = new GameObject("AvatarPhoto", typeof(RectTransform), typeof(RawImage));
            faceGo.transform.SetParent(radioAvatarBg.transform, false);
            var faceRt = (RectTransform)faceGo.transform;
            faceRt.anchorMin = Vector2.zero;
            faceRt.anchorMax = Vector2.one;
            faceRt.offsetMin = new Vector2(2f, 2f);
            faceRt.offsetMax = new Vector2(-2f, -2f);
            radioPortrait = faceGo.GetComponent<RawImage>();
            radioPortrait.raycastTarget = false;
            radioPortrait.texture = viperPortraitTex;
            radioAvatarRim = Box("AvatarRim", radioAvatarBg.transform, bl, new Vector2(0f, AvSize - 2.5f), new Vector2(AvSize, 2.5f), Ally);

            radioCmdBadge = Text("CmdBadge", radioAvatarBg.transform, 13, TextAnchor.LowerCenter, bl, new Vector2(0f, 3f), new Vector2(AvSize, 18f), true);
            radioCmdBadge.fontStyle = FontStyles.Bold;
            radioCmdBadge.characterSpacing = 2.5f;
            radioCmdBadge.color = Ivory;
            radioCmdBadge.gameObject.SetActive(false);

            // Right chat speech bubble with a left-pointing tail aimed directly at VIPER's portrait.
            const float BubX = 88f, BubY = 12f, BubW = W - BubX - 14f, BubH = 60f;
            var leftTailSpr = GetLeftTailSprite();
            chatTailOuter = Box("ChatTailOuter", radioBubble, bl, new Vector2(BubX - 11f, BubY + 21f), new Vector2(12f, 18f), Ally);
            chatTailOuter.sprite = leftTailSpr;

            chatBubbleBg = Box("ChatBubble", radioBubble, bl, new Vector2(BubX, BubY), new Vector2(BubW, BubH), new Color(.058f, .092f, .130f, .96f));
            chatBorders = new[]
            {
                Box("ChatTop", chatBubbleBg.transform, bl, new Vector2(0f, BubH - 1f), new Vector2(BubW, 1f), Ally),
                Box("ChatBot", chatBubbleBg.transform, bl, Vector2.zero, new Vector2(BubW, 1f), Ally),
                Box("ChatLeft", chatBubbleBg.transform, bl, Vector2.zero, new Vector2(1f, BubH), Ally),
                Box("ChatRight", chatBubbleBg.transform, bl, new Vector2(BubW - 1f, 0f), new Vector2(1f, BubH), Ally),
            };
            // Inner tail drawn on top of ChatLeft so the speech pointer fuses seamlessly into the chat bubble interior.
            chatTailInner = Box("ChatTailInner", radioBubble, bl, new Vector2(BubX - 9f, BubY + 22f), new Vector2(11f, 16f), new Color(.058f, .092f, .130f, .96f));
            chatTailInner.sprite = leftTailSpr;

            // Main chat dialogue text ("viper: help me!" / "viper: understood." / "command: ...") inside the bubble.
            // Uses bodyFont (not headingFont, which is all-caps) so lowercase chat renders naturally.
            subtitle = Text("Message", chatBubbleBg.transform, 19, TextAnchor.MiddleLeft, bl, new Vector2(13f, 4f), new Vector2(BubW - 24f, BubH - 8f), false);
            var body = GameMenu.Instance?.bodyFont;
            if (body != null) subtitle.font = body;
            subtitle.color = Ivory;
            subtitle.textWrappingMode = TextWrappingModes.Normal;
            subtitle.overflowMode = TextOverflowModes.Ellipsis;
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 15.5f;
            subtitle.fontSizeMax = 19.5f;

            // Bottom progress / revive / transmission timer bar.
            Box("BarTrack", radioBubble, bl, new Vector2(4f, 1f), new Vector2(W - 5f, 3.5f), new Color(1f, 1f, 1f, .10f));
            radioFillBar = Box("BarFill", radioBubble, bl, new Vector2(4f, 1f), new Vector2(W - 5f, 3.5f), Ally);

            radioBubble.gameObject.SetActive(false);
        }

        void UpdateRadioBubble()
        {
            if (radioBubble == null || player == null) return;

            bool allyDown = ally != null && ally.Action == AllyAction.Down;
            bool radioActive = Time.time < subtitleUntil && !string.IsNullOrEmpty(radioMessage);
            bool showDownMode = allyDown && (lastRescue > 0f || !radioActive || radioSource == "VIPER");
            bool visible = showDownMode || radioActive;

            float dt = Time.deltaTime;
            radioVisAlpha = Mathf.MoveTowards(radioVisAlpha, visible ? 1f : 0f, dt * (visible ? 7.5f : 5f));
            bool shouldEnable = radioVisAlpha > 0.01f;
            if (radioBubble.gameObject.activeSelf != shouldEnable) radioBubble.gameObject.SetActive(shouldEnable);
            if (!shouldEnable) return;

            radioGroup.alpha = radioVisAlpha;
            float popOffset = (1f - Mathf.SmoothStep(0f, 1f, radioVisAlpha)) * -10f;
            radioBubble.anchoredPosition = new Vector2(0f, 38f + popOffset);

            const float BarMaxW = 475f;
            Color accent, bubbleFill;
            bool isViperSpeaker;
            if (radioChipBg != null && radioChipBg.gameObject.activeSelf != showDownMode)
                radioChipBg.gameObject.SetActive(showDownMode);
            if (showDownMode)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7.5f);
                bool reviving = lastRescue > 0f;
                float dist = Vector3.Distance(player.transform.position, ally.transform.position);
                accent = reviving ? Ally : Color.Lerp(Danger, new Color(1f, .46f, .36f), pulse * 0.45f);
                isViperSpeaker = true;

                radioBg.color = reviving
                    ? new Color(.018f, .038f, .054f, .95f)
                    : Color.Lerp(new Color(.044f, .014f, .020f, .95f), new Color(.082f, .020f, .026f, .96f), pulse * 0.55f);
                bubbleFill = reviving
                    ? new Color(.048f, .105f, .145f, .97f)
                    : Color.Lerp(new Color(.125f, .032f, .040f, .97f), new Color(.195f, .044f, .052f, .98f), pulse * 0.55f);
                radioHeader.text = reviving ? "VIPER  //  REVIVING" : "!  VIPER DOWN";
                radioChipBg.color = reviving
                    ? new Color(.08f, .28f, .36f, .95f)
                    : Color.Lerp(new Color(.36f, .07f, .08f, .95f), new Color(.55f, .10f, .10f, .98f), pulse);
                radioChipText.text = reviving
                    ? $"{Mathf.Clamp01(lastRescue / 1.5f):0%}   HOLD [V]"
                    : $"{dist:0} M   HOLD [V]";
                radioChipText.color = Ivory;

                subtitle.text = reviving
                    ? "<color=#52E5FF><b>viper:</b></color> hang tight, almost back up!"
                    : dist <= 3.2f
                        ? "<color=#FF6B5A><b>viper:</b></color> help me! hold [v] to get me up!"
                        : $"<color=#FF6B5A><b>viper:</b></color> help me! get close ({dist:0}m) and hold [v].";

                if (radioPortrait != null)
                    radioPortrait.color = reviving ? Color.white : Color.Lerp(Color.white, new Color(1f, .72f, .70f), pulse * 0.45f);

                float fillFrac = reviving ? Mathf.Clamp01(lastRescue / 1.5f) : (0.35f + 0.65f * pulse);
                radioFillBar.rectTransform.sizeDelta = new Vector2(BarMaxW * fillFrac, 3.5f);
            }
            else
            {
                isViperSpeaker = radioSource == "VIPER";
                accent = isViperSpeaker ? Ally : Amber;

                radioBg.color = new Color(.018f, .028f, .044f, .94f);
                bubbleFill = isViperSpeaker
                    ? new Color(.052f, .092f, .132f, .96f)
                    : new Color(.096f, .068f, .036f, .96f);
                radioHeader.text = isViperSpeaker ? "VIPER  //  COMMS" : radioSource + "  //  RADIO";

                string tagHex = isViperSpeaker ? "#52E5FF" : "#FF983F";
                string who = radioSource.ToLowerInvariant();
                string bodyMsg = radioMessage.ToLowerInvariant();
                subtitle.text = $"<color={tagHex}><b>{who}:</b></color> {bodyMsg}";
                if (radioPortrait != null) radioPortrait.color = Color.white;

                float remFrac = Mathf.Clamp01((subtitleUntil - Time.time) / Mathf.Max(0.2f, radioDuration));
                radioFillBar.rectTransform.sizeDelta = new Vector2(BarMaxW * remFrac, 3.5f);
            }

            // Show VIPER's portrait photo when VIPER speaks, or the tactical Command Radio emblem + tag for COMMAND/OPS.
            bool showViperPhoto = isViperSpeaker && viperPortraitTex != null;
            if (radioPortrait != null)
            {
                Texture2D desiredTex = showViperPhoto ? viperPortraitTex : GetCommandAvatarTexture();
                if (radioPortrait.texture != desiredTex) radioPortrait.texture = desiredTex;
                if (!radioPortrait.gameObject.activeSelf) radioPortrait.gameObject.SetActive(true);
                if (!showViperPhoto) radioPortrait.color = Color.white;
            }
            if (radioCmdBadge != null)
            {
                if (radioCmdBadge.gameObject.activeSelf == showViperPhoto) radioCmdBadge.gameObject.SetActive(!showViperPhoto);
                if (!showViperPhoto)
                {
                    radioCmdBadge.text = radioSource == "COMMAND" ? "CMD" : radioSource == "VIPER" ? "VPR" : radioSource;
                    radioCmdBadge.color = accent;
                }
            }
            radioAvatarRim.color = accent;
            radioAvatarBg.color = showViperPhoto
                ? new Color(.01f, .016f, .026f, .96f)
                : new Color(.045f, .032f, .018f, .96f);

            // Tint outer card, inner chat bubble, and left speech pointer consistently.
            radioAccent.color = accent;
            radioHeader.color = accent;
            radioFillBar.color = accent;
            Color borderTint = new Color(accent.r, accent.g, accent.b, showDownMode ? 0.65f : 0.42f);
            Color bubbleBorderTint = new Color(accent.r, accent.g, accent.b, showDownMode ? 0.78f : 0.56f);
            for (int i = 0; i < radioBorders.Length; i++) radioBorders[i].color = borderTint;
            chatBubbleBg.color = bubbleFill;
            for (int i = 0; i < chatBorders.Length; i++) chatBorders[i].color = bubbleBorderTint;
            chatTailOuter.color = bubbleBorderTint;
            chatTailInner.color = bubbleFill;

            // Drive the 3 mini radio equalizer bars from live spoken audio amplitude when transmitting.
            float voiceLevel = 0f;
            bool liveVoice = voice != null && voice.isPlaying;
            if (liveVoice)
            {
                voice.GetOutputData(radioEqSamples, 0);
                float sumSq = 0f;
                for (int s = 0; s < radioEqSamples.Length; s++)
                    sumSq += radioEqSamples[s] * radioEqSamples[s];
                voiceLevel = Mathf.Clamp01(Mathf.Sqrt(sumSq / radioEqSamples.Length) * 5.2f);
            }
            float speed = showDownMode ? 11f : 14f;
            for (int i = 0; i < radioEqBars.Length; i++)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.time * speed + i * 2.15f);
                float targetLevel = liveVoice
                    ? Mathf.Clamp01(0.12f + voiceLevel * (0.65f + 0.55f * wave))
                    : (showDownMode ? 0.22f + 0.55f * wave : 0.14f + 0.28f * wave);
                radioEqSmooth[i] = Mathf.Lerp(radioEqSmooth[i], targetLevel, Mathf.Clamp01(dt * 24f));
                float h = Mathf.Lerp(4f, 16f, radioEqSmooth[i]);
                radioEqBars[i].rectTransform.sizeDelta = new Vector2(3.5f, h);
                radioEqBars[i].color = accent;
            }
        }

        readonly HudInsignia[] badges = new HudInsignia[3];
        Image countdown;
        void BuildCards()
        {
            // Raised cleanly above the bottom-center comms bubble (top y=154) so the bottom keybind hint never overlaps.
            cards = Block(live,"Field upgrades",0,-250,1090,164,Color.clear);
            var head = Block(cards,"Offer",0,70,1072,40,Ink);
            offerTitle = Label(head,"FIELD UPGRADE",-328,0,375,40,24,Ivory,false,Left);
            offerTitle.characterSpacing=6;
            remaining = Label(head,"",242,0,556,36,18,Amber,true,Right);
            countdown = Box("Countdown",head,new Vector2(0,0),Vector2.zero,new Vector2(1072,2),Amber);
            for(int i=0;i<3;i++)
            {
                bool primary=i==0;
                var card = Block(cards,"Choice",(i-1)*364,-20,344,118,primary?new Color(.164f,.073f,.026f,.97f):Ink);
                var entrance = card.gameObject.AddComponent<HudReveal>();
                entrance.delay=i*.045f;
                entrance.offset=new Vector2(0,-24);
                if(primary) Corners(card,Amber);
                Block(card,"Baseline",0,-58,344,2,primary?Amber:Rule);
                badges[i]=Patch(card,new Vector2(-121,0),76,primary?Amber:Ivory,0);
                var key = Block(card,"Hotkey",-59,21,32,32,primary?Amber:Ivory);
                if (primary) Glow(key);
                Label(key,(i+4).ToString(),0,0,30,34,23,GameMenu.Ink);
                perkTitle[i]=Label(card,"",62,21,194,42,25,primary?Amber:Ivory,false,Left);
                perkDesc[i]=Label(card,"",42,-19,234,54,20,Muted,false,Left);
                var font=GameMenu.Instance?.bodyFont;
                if(font!=null) perkDesc[i].font=font;
                perkDesc[i].enableAutoSizing=true;
                perkDesc[i].fontSizeMin=16;
                perkDesc[i].fontSizeMax=20;
            }
            var hintPlate = Fade("Keybind hint", cards, Mid, new Vector2(0f, -100f), new Vector2(440f, 34f));
            hintPlate.color = new Color(.014f, .022f, .034f, .76f);
            cardsHint = Label(hintPlate.transform, "press [4] / [5] / [6] to buy", 0f, 0f, 430f, 34f, 22, Ivory, false, TextAnchor.MiddleCenter);
            var hintFont = GameMenu.Instance?.bodyFont;
            if (hintFont != null) cardsHint.font = hintFont;
            cards.gameObject.SetActive(false);
        }
        static string PerkTitle(int i) => i < 6 ? Names[i] : i == 6 ? "TRAUMA KIT" : i == 7 ? "GRID PATCH" : "BOUNTY";
        void ShowCards()
        {
            offerTitle.text = "FIELD UPGRADE";
            if (cardsHint != null) cardsHint.text = "press [4] / [5] / [6] to select";
            for (int i=0;i<3;i++)
            {
                int id = (int)options[i];
                badges[i].SetSymbol(id);
                perkTitle[i].text = PerkTitle(id);
                perkDesc[i].text = id < 6 ? Details[id] : id == 6 ? "Heal 60 HP" : id == 7 ? "Repair 150 HP" : "+1,000 points";
            }
            cards.gameObject.SetActive(true);
            Draw();
        }

        void Marker(TMP_Text label, bool visible, Vector3 pos, string text, string key, float progress)
        {
            var plate = (RectTransform)label.transform.parent;
            plate.gameObject.SetActive(visible);
            if (!visible) return;
            var cam = motor.playerCamera;
            float dist = Vector3.Distance(player.transform.position,pos);
            var uv = cam.WorldToViewportPoint(pos + Vector3.up * 1.4f);
            var size = ((RectTransform)live).rect.size;
            var delta = Vector2.Scale(new Vector2(uv.x-.5f,uv.y-.5f),size);
            if (uv.z <= 0) delta = new Vector2(delta.x > 0 ? -size.x : size.x, -96);
            float edge = size.x * .5f - 170;
            if (delta.x < -size.x * .5f + 570) delta.y = Mathf.Min(delta.y, size.y * .5f - 584);
            if (Mathf.Abs(delta.x) < 180 && Mathf.Abs(delta.y + 48) < 54) delta.y = 24;
            string prefix = delta.x < -edge ? "<<  " : delta.x > edge ? ">>  " : "";
            plate.sizeDelta = new Vector2(272,dist <= Radius ? 60 : 38);
            plate.anchoredPosition = dist <= Radius ? new Vector2(0,74) :
                new Vector2(Mathf.Clamp(delta.x,-edge,edge),Mathf.Clamp(delta.y+48,-130,102));
            label.text = dist <= Radius ? $"HOLD  [{key}]    {text}\n{progress:0%}" : $"{prefix}{text}   <color=#FFFFFF>{dist:0} M</color>";
        }

        static string Clock(float seconds) => $"{(int)seconds/60:00}:{(int)seconds%60:00}";

        void Draw()
        {
            xp.text = $"<color=#FF983F>{(Endless ? points : score):N0}</color>   <size=19>PTS    <color=#FF943F>/</color>    {phase}</size>";
            objective.text = (mission ? $"{taskName}   {Mathf.CeilToInt(missionDeadline-Time.time):00}s" :
                exitOpen ? "EXTRACTION AVAILABLE" : Endless ? "SURVIVE   /   ARMORY UPGRADES" : "HOLD THE GENERATOR") +
                $"\n{Clock(Time.time-started)}  /  " + (Time.time-lastAssist < 2 ? "VIPER ASSIST  +50" :
                Time.time-lastKill < 3.5f ? $"CHAIN  x{chain:00}" : "F10  DIRECTOR");
            medalBar.gameObject.SetActive(Time.time < medalUntil);
            medalLabel.text = medal + "    <color=#FF943F>+250</color>";
            Marker(waypoint,mission,beacon,taskName,"T",taskHold/1.5f);
            Marker(rendezvous,exitOpen,exit,"EXTRACT","X",exitHold/3f);
            // Armory waypoint: between rounds, or whenever the points cover the cheapest offer.
            bool shop = Endless && !atArmory && (wave.CurrentPhase == WaveDirector.Phase.Cleared || points >= Cheapest());
            Marker(armoryTag,shop,session.GroundCenter,"ARMORY","",0);
            if (Endless && atArmory)
            {
                ShowArmory();
                remaining.text = $"POINTS   <color=#FFFFFF>{points:N0}</color>";
                remaining.color = Time.time - shopFlash < .6f ? Danger : Amber;
                countdown.rectTransform.sizeDelta = new Vector2(1072,3);
            }
            if (mission && exitOpen && Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.x - ((RectTransform)rendezvous.transform.parent).anchoredPosition.x) < 245 &&
                Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.y - ((RectTransform)rendezvous.transform.parent).anchoredPosition.y) < 58)
                ((RectTransform)rendezvous.transform.parent).anchoredPosition += Vector2.down * 60;
            if (choosing)
            {
                float left = Mathf.Max(0,recoveryEnd-Time.time);
                remaining.text = $"AUTO SELECT   [4]    /    {Mathf.CeilToInt(left):00}s";
                countdown.rectTransform.sizeDelta = new Vector2(1072*Mathf.Clamp01(left/wave.IntermissionSeconds),3);
            }
            if (dashboard.gameObject.activeSelf) DrawDashboard();
        }

        readonly TMP_Text[] rates = new TMP_Text[4], behavior = new TMP_Text[5];
        readonly Image[] utilities = new Image[5];
        TMP_Text model, activeEvent, nextEvent, forecast, confidence, order;
        const TextAnchor Left = TextAnchor.MiddleLeft, Right = TextAnchor.MiddleRight;
        void BuildDashboard()
        {
            dashboard = Block(live,"Adaptive AI",0,0,1,1,new Color(.025f,.033f,.055f,.998f));
            Fill(dashboard);
            var board = Block(dashboard,"Analysis",0,0,1920,1080,Color.clear);
            board.gameObject.AddComponent<HudReveal>();
            Label(board,"BLACKOUT    /    FINAL OPERATION",-450,429,806,46,21,Amber,true,Left);
            Label(board,"AI DIRECTOR",-450,342,814,132,92,Ivory,false,Left);
            debugTitle = Label(board,"",402,357,900,114,24,Ivory,true,Right);
            string[] titles = {"PLAYER PERFORMANCE","WAVE GENERATION","SQUAD DECISIONS"};
            for (int i=0;i<3;i++)
            {
                var column = Block(board,"Section",(i-1)*580,3,544,536,new Color(.078f,.093f,.118f,.98f));
                Block(column,"Edge",0,267,544,2,Rule);
                var tab = Block(column,"Number",-226,221,46,37,Amber);
                Glow(tab, .85f);
                Label(tab,$"0{i+1}",0,0,44,37,24,GameMenu.Ink);
                Label(column,titles[i],36,220,448,54,32,Ivory,false,Left);
                Block(column,"Line",0,175,490,1,Rule);
            }
            string[] labels = { "ACCURACY","SURVIVAL",session.Endless ? "OBJECTIVE" : "GRID","KILL RATE" };
            for (int i=0;i<4;i++)
            {
                float y = 138-i*44;
                Label(board,labels[i],-741,y,165,34,21,Ivory,false,Left);
                var track = Block(board,"Measure",-541,y,232,8,Slate);
                bars[i] = Box("Value",track,new Vector2(0,.5f),Vector2.zero,new Vector2(1,8),Amber);
                rates[i] = Label(board,"",-377,y,84,34,20,Muted,true,Right);
            }
            metrics = Label(board,"",-580,-82,488,118,21,Muted,true,TextAnchor.UpperLeft);
            model = Label(board,"",-580,-165,488,46,25,Amber,false,Left);
            confidence = Label(board,"",-580,-212,488,42,18,Muted,true,Left);
            activeEvent = Label(board,"",0,118,488,86,33,Ivory,false,Left);
            plan = Label(board,"",0,45,488,84,21,Muted,true,Left);
            Block(board,"Line",0,-5,488,1,Rule);
            forecast = Label(board,"",0,-45,488,36,20,Amber,true,Left);
            nextEvent = Label(board,"",0,-100,488,66,30,Ivory,false,Left);
            decisions = Label(board,"",0,-188,488,112,20,Muted,true,Left);
            order = Label(board,"",580,133,488,48,28,Ally,false,Left);
            for(int i=0;i<5;i++)
            {
                float y=68-i*51;
                Label(board,AllyBrain.ActionNames[i],422,y,172,42,21,Ivory,false,Left);
                var track = Block(board,"Weight",620,y,224,8,Slate);
                utilities[i]=Box("Value",track,new Vector2(0,.5f),Vector2.zero,new Vector2(1,8),Ally);
                behavior[i]=Label(board,"",778,y,92,40,21,Muted,true,Right);
            }
            state = Label(board,"",580,-207,488,54,20,Muted,true,Left);
            enemyState = Label(board,"",0,-350,1708,75,23,Ivory,true,Left);
            Block(board,"Rule",0,-432,1708,1,Rule);
            Key(board,"F5","DDA",-854,-480);
            Key(board,"F6 / F7","PRESSURE +/-",-664,-480);
            Key(board,"F9","EXPERIMENTS",-328,-480);
            Key(board,"F11","TACTICAL DATA",-36,-480);
            Key(board,"F12","MODEL",308,-480);
            Key(board,"F10","CLOSE",697,-480,true);
            dashboard.gameObject.SetActive(false);
        }
        TMP_Text enemyState;
        void DrawDashboard()
        {
            var w = session.Tracker.Current;
            var c = DdaModel.Score(session.Profile,w);
            var f = session.Forest;
            var p = f.Predict(c);
            var values = new Vector4(c.accuracy,c.damage,c.generator,c.killRate);
            for (int i=0;i<4;i++)
            {
                bool unused = i == 2 && session.Endless;                  // no generator: the objective term is off
                bars[i].rectTransform.sizeDelta = new Vector2(unused ? 0 : 232 * values[i],8);
                rates[i].text = unused ? "OFF" : $"{values[i]:0%}";
            }
            string label = !f.Available ? "MISSING" : !f.Enabled ? "OFF" : !f.CanBlend(w) ? "WARMUP" :
                p.x > p.y && p.x > p.z ? "STRUGGLING" : p.z > p.y ? "DOMINATING" : "BALANCED";
            debugTitle.text = $"SEED  {session.Seed}     /     WAVE  {wave.CurrentWave:00}     /     DDA  {(session.DdaEnabled ? "ON" : "OFF")}\n" +
                $"PREV  {session.PreviousDifficulty:0.00}     LIVE  {session.Pressure:0.00}     <color=#FF943F>NEXT  {session.PreviewDifficulty:0.00}</color>";
            metrics.text = $"HITS {w.hits}/{w.shots}    KILLS {w.kills}    {w.seconds:0}s\nDAMAGE {w.damageTaken:0}  LOW HP {w.lowestHealth:0%}  {(session.Endless ? $"PTS {this.points:N0}" : $"GRID -{w.generatorLoss:0}")}\nRULE {c.score:0.00}    BLEND {f.Blend(c,w):0.00}";
            model.text = "RANDOM FOREST   /   " + label;
            confidence.text = $"LOW {p.x:0%}     MID {p.y:0%}     HIGH {p.z:0%}";
            var evt = session.CurrentEvent;
            var next = session.NextEvent;
            var points = session.Tactical;
            activeEvent.text = evt == null ? "DEPLOYING" : evt.primary == WaveEvent.ClearNight && Modifier.Length > 0 ? Modifier : evt.Title;
            plan.text = evt == null ? "" : $"{wave.Definition(wave.CurrentWave).perSide*2} REGULAR    CAP {PopulationLimit}\nINTERVAL {wave.spawnInterval:0.00}s    DROP {session.DropRate:0%}";
            forecast.text = $"FORECAST   /   WAVE {wave.CurrentWave+1:00}";
            nextEvent.text = next?.Title ?? "PLANNING";
            decisions.text = $"{wave.Definition(wave.CurrentWave+1).perSide*2} REGULAR    BUDGET {next?.budget:0.0}\nPOINTS {points.points.Count} / {points.candidates} TESTED\nVALID {points.valid}    TRIES {next?.attempts}";
            order.text = ally == null ? "NO SIGNAL" : $"VIPER   /   {ally.Action.ToString().ToUpperInvariant()}    <size=21>{ally.Order.ToString().ToUpperInvariant()}</size>";
            for(int i=0;i<5;i++)
            {
                float v = ally == null ? 0 : ally.Scores[i];
                bool active = ally != null && (int)ally.Action == i;
                behavior[i].text = v.ToString("0.00");
                behavior[i].color = utilities[i].color = active ? Ally : Muted;
                utilities[i].rectTransform.sizeDelta = new Vector2(224*Mathf.Clamp01(v/1.6f),8);
            }
            state.text = $"NEXT SUPPORT WEIGHT   {DdaModel.Output(session.Profile,session.PreviewDifficulty).supportWeight:0.00}";
            enemyState.text = "NO ACTIVE CONTACTS";
            foreach(var e in EnemyHealth.Alive)
            {
                if (e == null || e.IsDead || !e.TryGetComponent<EnemyBrain>(out var brain)) continue;
                enemyState.text = $"<color=#FF943F>{brain.Role}</color>    /    {brain.CurrentState}    /    TARGET  {brain.DebugTarget}    /    MEMORY  {brain.config.memoryTime:0.0}s    /    PURSUIT  {brain.PursuitBias:+0.00;-0.00;0}";
                break;
            }
        }
    }
}
