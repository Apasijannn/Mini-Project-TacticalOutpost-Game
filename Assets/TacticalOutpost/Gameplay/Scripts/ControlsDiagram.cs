using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Full-scale direct-read tactical Controls diagram pairing realistic 3D PBT mechanical
    /// keycaps and an ergonomic gaming mouse with cohesive military color coding (Warm-Stone
    /// Movement, Tactical Amber Combat/Loadout, Military Olive-Sage Survival/VIPER, Steel System).
    /// </summary>
    internal sealed class ControlsDiagram : MonoBehaviour
    {
        enum Category { None, Move, Combat, Squad, System }

        sealed class KeySpec
        {
            public readonly string id;
            public readonly string legend;
            public readonly string action;
            public readonly string cornerTag; // optional subtle top-right micro tag (e.g. VPR on G/H/J/K)
            public readonly float units;
            public readonly Key inputKey;
            public readonly Category category;
            public readonly float arrowRot;
            public readonly bool homingBar;
            public readonly float fadeAlpha;

            public KeySpec(string id, string legend, string action = null, float units = 1f, Key inputKey = Key.None,
                Category category = Category.None, float arrowRot = float.NaN, bool homingBar = false,
                float fadeAlpha = 1f, string cornerTag = null)
            {
                this.id = id;
                this.legend = legend;
                this.action = action;
                this.cornerTag = cornerTag;
                this.units = units;
                this.inputKey = inputKey;
                this.category = category;
                this.arrowRot = arrowRot;
                this.homingBar = homingBar;
                this.fadeAlpha = fadeAlpha;
            }

            public static KeySpec Gap(float units) => new KeySpec(null, null, null, units);
            public bool IsGap => id == null;
        }

        readonly struct DetailInfo
        {
            public readonly string badge;
            public readonly string detail;
            public readonly string categoryName;
            public readonly Category category;
            public DetailInfo(string badge, string detail, string categoryName, Category category)
            {
                this.badge = badge;
                this.detail = detail;
                this.categoryName = categoryName;
                this.category = category;
            }
        }

        sealed class KeyVisual
        {
            public string id;
            public Key inputKey;
            public Category category;
            public float baseAlpha;
            public RectTransform rect;
            public Vector2 restPos;
            public Image capImage;
            public TMP_Text legendText;
            public TMP_Text actionText;
            public TMP_Text cornerTagText;
            public Image arrowImage;
            public Image homingBar;
            public bool hovered;
            public bool catLit;
            public bool pressed;
        }

        sealed class MousePart
        {
            public string id;
            public Image overlay;
            public Image pillBg;
            public TMP_Text pillText;
            public float idleAlpha;
            public float activeAlpha;
            public bool hovered;
            public bool catLit;
            public bool pressed;
        }

        sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public System.Action onEnter;
            public System.Action onExit;
            public void OnPointerEnter(PointerEventData e) => onEnter?.Invoke();
            public void OnPointerExit(PointerEventData e) => onExit?.Invoke();
        }

        // Restrained, high-contrast tactical military color system cohesive with BLACKOUT
        static readonly Color ColIdleText   = new Color(.34f, .40f, .48f, .76f);
        static readonly Color ColCombat     = new Color(1f, .52f, .16f, 1f);      // Hero Tactical Amber (#FF7D1F)
        static readonly Color ColMove       = new Color(.84f, .88f, .92f, 1f);    // Matte Two-Tone Stone-Ivory
        static readonly Color ColMoveChip   = new Color(.52f, .58f, .64f, 1f);    // Warm-Stone chip (clearly distinct from System)
        static readonly Color ColSquad      = new Color(.56f, .82f, .61f, 1f);    // Muted Military Olive-Sage (Ground Branch vibe)
        static readonly Color ColSystem     = new Color(.62f, .69f, .78f, 1f);    // Dark Steel-Silver
        static readonly Color ColSystemChip = new Color(.28f, .33f, .40f, 1f);    // Distinct dark steel chip
        static readonly Color ColHotText    = new Color(1f, .98f, .94f, 1f);
        static readonly Color ColActionText = new Color(.95f, .96f, .98f, .98f);
        static readonly Color ColSubText    = new Color(.70f, .76f, .82f, .92f);
        static readonly Color DeskBorder    = new Color(.22f, .27f, .33f, .46f);
        static readonly Color LeaderAmber   = new Color(1f, .54f, .18f, .65f);
        static readonly Color LeaderSage    = new Color(.52f, .78f, .57f, .62f);

        static readonly Dictionary<string, DetailInfo> Details = new Dictionary<string, DetailInfo>
        {
            { "ESC",    new DetailInfo("ESC",          "PAUSE OPERATION  /  CLOSE ACTIVE MENU",                            "SYSTEM",           Category.System) },
            { "F10",    new DetailInfo("F10",          "TOGGLE AI DIRECTOR & DDA DIFFICULTY TELEMETRY",                    "SYSTEM",           Category.System) },
            { "1",      new DetailInfo("1",            "EQUIP AK-47 ASSAULT RIFLE  (PRIMARY SLOT)",                        "COMBAT / LOADOUT", Category.Combat) },
            { "2",      new DetailInfo("2",            "EQUIP M1911 SIDEARM  (SECONDARY SLOT)",                            "COMBAT / LOADOUT", Category.Combat) },
            { "3",      new DetailInfo("3",            "EQUIP MK2 FRAG GRENADE  /  HOLD LMB TO AIM, RMB TO CANCEL",        "COMBAT / LOADOUT", Category.Combat) },
            { "4",      new DetailInfo("4",            "SELECT SURVIVAL PERK OR ARMORY UPGRADE SLOT 1",                    "SURVIVAL / VIPER", Category.Squad) },
            { "5",      new DetailInfo("5",            "SELECT SURVIVAL PERK OR ARMORY UPGRADE SLOT 2",                    "SURVIVAL / VIPER", Category.Squad) },
            { "6",      new DetailInfo("6",            "SELECT SURVIVAL PERK OR ARMORY UPGRADE SLOT 3",                    "SURVIVAL / VIPER", Category.Squad) },
            { "Q",      new DetailInfo("Q",            "QUICK-SWAP PREVIOUS WEAPON  /  RETURN FROM GRENADE",               "COMBAT / LOADOUT", Category.Combat) },
            { "W",      new DetailInfo("W / UP",       "MOVE FORWARD  (ARROW KEYS ALSO SUPPORTED)",                        "MOVEMENT",         Category.Move) },
            { "A",      new DetailInfo("A / LEFT",     "STRAFE LEFT  (ARROW KEYS ALSO SUPPORTED)",                         "MOVEMENT",         Category.Move) },
            { "S",      new DetailInfo("S / DOWN",     "MOVE BACKWARD  (ARROW KEYS ALSO SUPPORTED)",                       "MOVEMENT",         Category.Move) },
            { "D",      new DetailInfo("D / RIGHT",    "STRAFE RIGHT  (ARROW KEYS ALSO SUPPORTED)",                        "MOVEMENT",         Category.Move) },
            { "E",      new DetailInfo("E",            "REPAIR POWER GENERATOR  /  INTERACT WITH OBJECTIVE",               "SURVIVAL / VIPER", Category.Squad) },
            { "R",      new DetailInfo("R",            "RELOAD EQUIPPED FIREARM",                                          "COMBAT / LOADOUT", Category.Combat) },
            { "T",      new DetailInfo("T",            "ACTIVATE TACTICAL SIGNAL RELAY",                                   "SURVIVAL / VIPER", Category.Squad) },
            { "I",      new DetailInfo("I",            "INSPECT EQUIPPED WEAPON",                                          "COMBAT / LOADOUT", Category.Combat) },
            { "F",      new DetailInfo("F",            "ARM LANE FUSE DEFENSE  (SURVIVAL BLACKOUT)",                       "SURVIVAL / VIPER", Category.Squad) },
            { "G",      new DetailInfo("G",            "VIPER SQUAD ORDER: HOLD CURRENT DEFENSIVE POSITION",               "SURVIVAL / VIPER", Category.Squad) },
            { "H",      new DetailInfo("H",            "VIPER SQUAD ORDER: PRIORITIZE GENERATOR REPAIR",                   "SURVIVAL / VIPER", Category.Squad) },
            { "J",      new DetailInfo("J",            "VIPER SQUAD ORDER: AUTONOMOUS UTILITY AI",                         "SURVIVAL / VIPER", Category.Squad) },
            { "K",      new DetailInfo("K",            "VIPER SQUAD ORDER: FOLLOW OPERATOR",                               "SURVIVAL / VIPER", Category.Squad) },
            { "LSHIFT", new DetailInfo("L-SHIFT",      "SPRINT FORWARD  (TACTICAL RUN)",                                   "MOVEMENT",         Category.Move) },
            { "X",      new DetailInfo("X",            "CONFIRM EXTRACTION AT HELIPAD / EXIT ZONE",                        "SURVIVAL / VIPER", Category.Squad) },
            { "C",      new DetailInfo("C",            "CROUCH  (ALTERNATE TO L-CTRL)",                                    "MOVEMENT",         Category.Move) },
            { "V",      new DetailInfo("V",            "REVIVE DOWNED ALLY VIPER",                                         "SURVIVAL / VIPER", Category.Squad) },
            { "M",      new DetailInfo("M",            "EXPAND / COLLAPSE TACTICAL MINIMAP",                               "SYSTEM",           Category.System) },
            { "LCTRL",  new DetailInfo("L-CTRL",       "CROUCH  /  STEADY AIM STANCE",                                     "MOVEMENT",         Category.Move) },
            { "SPACE",  new DetailInfo("SPACE",        "JUMP  /  CLEAR LOW OBSTACLES",                                     "MOVEMENT",         Category.Move) },
            { "LMB",    new DetailInfo("LMB",          "FIRE WEAPON  /  HOLD TO PULL PIN & AIM GRENADE, RELEASE TO THROW", "COMBAT / LOADOUT", Category.Combat) },
            { "RMB",    new DetailInfo("RMB",          "AIM DOWN SIGHTS (ADS)  /  CANCEL GRENADE THROW",                   "COMBAT / LOADOUT", Category.Combat) },
            { "WHEEL",  new DetailInfo("SCROLL WHEEL", "CYCLE AK-47, M1911 SIDEARM & MK2 FRAG GRENADE",                    "COMBAT / LOADOUT", Category.Combat) },
        };

        Sprite sprChassisFade, sprIdle, sprCombat, sprMove, sprSquad, sprSystem, sprHover, sprArrow;
        Sprite sprMouseBase, sprMouseLmb, sprMouseRmb, sprMouseWheel;

        readonly Dictionary<string, KeyVisual> keysById = new Dictionary<string, KeyVisual>();
        readonly List<KeyVisual> allKeys = new List<KeyVisual>();
        readonly Dictionary<string, MousePart> mouseParts = new Dictionary<string, MousePart>();

        Image f10PillBg;
        TMP_Text f10PillText;
        bool f10Pressed;

        GameObject detailBarRoot;
        Image detailAccent;
        Image detailBadgeBg;
        TMP_Text detailBadgeText;
        TMP_Text detailDescText;
        TMP_Text detailCatText;

        string hoveredId;
        Category hoveredCategory = Category.None;
        string livePressedId;
        float wheelFlashUntil;

        internal static ControlsDiagram Build(GameMenu menu, RectTransform panel)
        {
            var diagram = panel.gameObject.AddComponent<ControlsDiagram>();
            diagram.Construct(menu, panel);
            return diagram;
        }

        void LoadSprites()
        {
            sprChassisFade = LoadSprite("UI/Controls/KeyboardChassisFade");
            sprIdle        = LoadSprite("UI/Controls/KeycapIdle");
            sprCombat      = LoadSprite("UI/Controls/KeycapBound");
            sprMove        = LoadSprite("UI/Controls/KeycapMove");
            sprSquad       = LoadSprite("UI/Controls/KeycapSquad");
            sprSystem      = LoadSprite("UI/Controls/KeycapSystem");
            sprHover       = LoadSprite("UI/Controls/KeycapHover");
            sprArrow       = LoadSprite("UI/Controls/KeyArrow");
            sprMouseBase   = LoadSprite("UI/Controls/MouseBase");
            sprMouseLmb    = LoadSprite("UI/Controls/MouseLMB");
            sprMouseRmb    = LoadSprite("UI/Controls/MouseRMB");
            sprMouseWheel  = LoadSprite("UI/Controls/MouseWheel");
        }

        static Sprite LoadSprite(string path)
        {
            var s = Resources.Load<Sprite>(path);
            if (s != null) return s;
            var tex = Resources.Load<Texture2D>(path);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        void Construct(GameMenu menu, RectTransform panel)
        {
            LoadSprites();
            BuildKeyboard(menu, panel);
            BuildMouse(menu, panel);
            BuildCategoryStrip(menu, panel);
            BuildDetailBar(menu, panel);
            HideDetailBar();
        }

        void BuildKeyboard(GameMenu menu, RectTransform panel)
        {
            // Braided USB cable stub exiting upper deck
            var cable = menu.Box("Keyboard cable", panel, 286, 178, 12, 16, new Color(.08f, .095f, .12f, .95f));
            menu.Box("Cable boot", cable.transform, -3, 9, 18, 8, new Color(.12f, .14f, .17f, 1f));

            // Seamless open-right anodized chassis plate (822 x 484) — right side fades naturally into panel!
            var chassisRect = menu.At("Keyboard chassis", panel, 28, 190, 822, 484);
            var chassisImg = chassisRect.gameObject.AddComponent<Image>();
            chassisImg.raycastTarget = false;
            if (sprChassisFade != null)
            {
                chassisImg.sprite = sprChassisFade;
                chassisImg.type = Image.Type.Simple;
                chassisImg.color = Color.white;
            }
            else
            {
                chassisImg.color = new Color(.030f, .038f, .052f, .92f);
            }

            const float U = 75f;
            const float LeftPad = 16f;

            // Row 0: Function row (ESC = PAUSE, F1..F8 softly fading out on right; F10 lives cleanly in footer)
            BuildKeyRow(menu, chassisRect, LeftPad, 16f, 60f, U, new[]
            {
                new KeySpec("ESC", "ESC", "PAUSE", 1f, Key.Escape, Category.System),
                KeySpec.Gap(0.45f),
                new KeySpec("F1",  "F1",  null,    1f, Key.F1),
                new KeySpec("F2",  "F2",  null,    1f, Key.F2),
                new KeySpec("F3",  "F3",  null,    1f, Key.F3),
                new KeySpec("F4",  "F4",  null,    1f, Key.F4),
                KeySpec.Gap(0.35f),
                new KeySpec("F5",  "F5",  null,    1f, Key.F5),
                new KeySpec("F6",  "F6",  null,    1f, Key.F6),
                new KeySpec("F7",  "F7",  null,    1f, Key.F7, Category.None, float.NaN, false, 0.72f),
                new KeySpec("F8",  "F8",  null,    1f, Key.F8, Category.None, float.NaN, false, 0.36f),
            });

            // Crisp overhead group brackets in channel between F-row and Number row
            DrawGroupBracket(menu, chassisRect, LeftPad + 1f * U + 5f, LeftPad + 4f * U - 5f, 82f, "LOADOUT",           ColCombat, LeaderAmber);
            DrawGroupBracket(menu, chassisRect, LeftPad + 4f * U + 5f, LeftPad + 7f * U - 5f, 82f, "SURVIVAL UPGRADES", ColSquad,  LeaderSage);

            // Row 1: Number row (75 x 72px keycaps!)
            BuildKeyRow(menu, chassisRect, LeftPad, 106f, 72f, U, new[]
            {
                new KeySpec("TILDE", "~", null,     1f, Key.Backquote),
                new KeySpec("1",     "1", "AK-47",  1f, Key.Digit1, Category.Combat),
                new KeySpec("2",     "2", "PISTOL", 1f, Key.Digit2, Category.Combat),
                new KeySpec("3",     "3", "FRAG",   1f, Key.Digit3, Category.Combat),
                new KeySpec("4",     "4", "SLOT 1", 1f, Key.Digit4, Category.Squad),
                new KeySpec("5",     "5", "SLOT 2", 1f, Key.Digit5, Category.Squad),
                new KeySpec("6",     "6", "SLOT 3", 1f, Key.Digit6, Category.Squad),
                new KeySpec("7",     "7", null,     1f, Key.Digit7),
                new KeySpec("8",     "8", null,     1f, Key.Digit8, Category.None, float.NaN, false, 0.78f),
                new KeySpec("9",     "9", null,     1f, Key.Digit9, Category.None, float.NaN, false, 0.44f),
                new KeySpec("0",     "0", null,     0.7f, Key.Digit0, Category.None, float.NaN, false, 0.18f),
            });

            // Row 2: QWERTY row
            BuildKeyRow(menu, chassisRect, LeftPad, 180f, 72f, U, new[]
            {
                new KeySpec("TAB", "TAB", null,      1.45f, Key.Tab),
                new KeySpec("Q",   "Q",   "SWAP",    1f,    Key.Q, Category.Combat),
                new KeySpec("W",   "W",   null,      1f,    Key.W, Category.Move, arrowRot: 0f),
                new KeySpec("E",   "E",   "REPAIR",  1f,    Key.E, Category.Squad),
                new KeySpec("R",   "R",   "RELOAD",  1f,    Key.R, Category.Combat),
                new KeySpec("T",   "T",   "RELAY",   1f,    Key.T, Category.Squad),
                new KeySpec("Y",   "Y",   null,      1f,    Key.Y),
                new KeySpec("U",   "U",   null,      1f,    Key.U),
                new KeySpec("I",   "I",   "INSPECT", 1f,    Key.I, Category.Combat),
                new KeySpec("O",   "O",   null,      1f,    Key.O, Category.None, float.NaN, false, 0.44f),
            });

            // Row 3: Home row (WASD arrows, F=Fuse, G/H/J/K=VIPER Orders with subtle VPR corner tag)
            BuildKeyRow(menu, chassisRect, LeftPad, 254f, 72f, U, new[]
            {
                new KeySpec("CAPS", "CAPS", null,     1.68f, Key.CapsLock),
                new KeySpec("A",    "A",    null,     1f,    Key.A, Category.Move, arrowRot: 90f),
                new KeySpec("S",    "S",    null,     1f,    Key.S, Category.Move, arrowRot: 180f),
                new KeySpec("D",    "D",    null,     1f,    Key.D, Category.Move, arrowRot: -90f),
                new KeySpec("F",    "F",    "FUSE",   1f,    Key.F, Category.Squad, float.NaN, homingBar: true),
                new KeySpec("G",    "G",    "HOLD",   1f,    Key.G, Category.Squad, float.NaN, false, 1f, "VPR"),
                new KeySpec("H",    "H",    "REPAIR", 1f,    Key.H, Category.Squad, float.NaN, false, 1f, "VPR"),
                new KeySpec("J",    "J",    "AUTO",   1f,    Key.J, Category.Squad, float.NaN, homingBar: true, 1f, "VPR"),
                new KeySpec("K",    "K",    "FOLLOW", 1f,    Key.K, Category.Squad, float.NaN, false, 1f, "VPR"),
                new KeySpec("L",    "L",    null,     1f,    Key.L, Category.None,  float.NaN, false, 0.36f),
            });

            // Subtle continuous olive-sage link strip right beneath G-H-J-K tying the VIPER cluster together
            float gStartX = LeftPad + (1.68f + 4f) * U + 6f;
            menu.Box("Viper link bar", chassisRect, gStartX, 325.5f, 4f * U - 12f, 2f, new Color(ColSquad.r, ColSquad.g, ColSquad.b, .72f));

            // Row 4: Shift row
            BuildKeyRow(menu, chassisRect, LeftPad, 328f, 72f, U, new[]
            {
                new KeySpec("LSHIFT", "SHIFT", "SPRINT",  2.18f, Key.LeftShift, Category.Move),
                new KeySpec("Z",      "Z",     null,      1f,    Key.Z),
                new KeySpec("X",      "X",     "EXTRACT", 1f,    Key.X, Category.Squad),
                new KeySpec("C",      "C",     "CROUCH",  1f,    Key.C, Category.Move),
                new KeySpec("V",      "V",     "REVIVE",  1f,    Key.V, Category.Squad),
                new KeySpec("B",      "B",     null,      1f,    Key.B),
                new KeySpec("N",      "N",     null,      1f,    Key.N),
                new KeySpec("M",      "M",     "MAP",     1f,    Key.M, Category.System),
                new KeySpec("COMMA",  ",",     null,      1f,    Key.Comma,  Category.None, float.NaN, false, 0.50f),
                new KeySpec("PERIOD", ".",     null,      0.52f, Key.Period, Category.None, float.NaN, false, 0.20f),
            });

            // Row 5: Bottom modifier row
            BuildKeyRow(menu, chassisRect, LeftPad, 402f, 72f, U, new[]
            {
                new KeySpec("LCTRL", "CTRL",  "CROUCH", 1.35f, Key.LeftCtrl, Category.Move),
                new KeySpec("WIN",   "WIN",   null,     1.15f, Key.LeftMeta),
                new KeySpec("LALT",  "ALT",   null,     1.15f, Key.LeftAlt),
                new KeySpec("SPACE", "SPACE", "JUMP",   5.85f, Key.Space, Category.Move),
                new KeySpec("RALT",  "ALT",   null,     1.2f,  Key.RightAlt, Category.None, float.NaN, false, 0.34f),
            });
        }

        static void DrawGroupBracket(GameMenu menu, Transform parent, float x1, float x2, float y, string title, Color textColor, Color lineColor)
        {
            float w = x2 - x1;
            menu.Label("Bracket " + title, parent, title, x1, y - 4f, w, 16f, 11.5f, textColor, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("BracketH", parent, x1, y + 13f, w, 1.5f, lineColor);
            menu.Box("BracketL", parent, x1, y + 13f, 1.5f, 6f, lineColor);
            menu.Box("BracketR", parent, x2 - 1.5f, y + 13f, 1.5f, 6f, lineColor);
        }

        void BuildKeyRow(GameMenu menu, Transform parent, float startX, float y, float height, float unitPx, KeySpec[] specs)
        {
            float x = startX;
            const float Pad = 6.5f;
            foreach (var spec in specs)
            {
                float cellW = spec.units * unitPx;
                if (!spec.IsGap)
                {
                    bool bound = spec.category != Category.None;
                    var keyRect = menu.At("Key " + spec.id, parent, x - Pad, y - Pad, cellW + Pad * 2f, height + Pad * 2f);
                    var img = keyRect.gameObject.AddComponent<Image>();
                    img.sprite = SpriteForCategory(spec.category);
                    img.type = Image.Type.Sliced;
                    img.color = new Color(1f, 1f, 1f, spec.fadeAlpha);
                    img.raycastTarget = spec.fadeAlpha >= 0.65f;

                    var kv = new KeyVisual
                    {
                        id = spec.id,
                        inputKey = spec.inputKey,
                        category = spec.category,
                        baseAlpha = spec.fadeAlpha,
                        rect = keyRect,
                        restPos = keyRect.anchoredPosition,
                        capImage = img,
                    };

                    Color accent = ColorForCategory(spec.category);

                    // Top-left physical keycap legend inset squarely inside the flat sculpted top dish!
                    float legFs = spec.legend.Length >= 4 ? 11f : spec.legend.Length == 3 ? 11.5f : 13.5f;
                    var legCol = bound ? accent : ColIdleText;
                    legCol.a *= spec.fadeAlpha;
                    var legLbl = menu.Label("Legend", keyRect, spec.legend, Pad + 10f, Pad + 7f, cellW - 18f, 20f,
                        legFs, legCol, menu.monoFont, TextAlignmentOptions.TopLeft);
                    kv.legendText = legLbl;

                    // Optional subtle top-right micro tag (e.g. VPR on G/H/J/K)
                    if (!string.IsNullOrEmpty(spec.cornerTag))
                    {
                        var tagCol = new Color(accent.r, accent.g, accent.b, 0.72f * spec.fadeAlpha);
                        var tagLbl = menu.Label("Tag", keyRect, spec.cornerTag, Pad + 6f, Pad + 8f, cellW - 16f, 16f,
                            8.5f, tagCol, menu.monoFont, TextAlignmentOptions.TopRight);
                        kv.cornerTagText = tagLbl;
                    }

                    // Large, crisp direct action indicator inside the keycap dish
                    if (!float.IsNaN(spec.arrowRot) && sprArrow != null)
                    {
                        var iconRect = menu.At("Arrow", keyRect, 0, 0, 19f, 19f);
                        iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
                        iconRect.anchoredPosition = new Vector2(0f, -3.5f);
                        iconRect.localRotation = Quaternion.Euler(0f, 0f, spec.arrowRot);
                        var arrowImg = iconRect.gameObject.AddComponent<Image>();
                        arrowImg.sprite = sprArrow;
                        arrowImg.color = ColActionText;
                        arrowImg.raycastTarget = false;
                        kv.arrowImage = arrowImg;
                    }
                    else if (!string.IsNullOrEmpty(spec.action))
                    {
                        bool wideKey = spec.units >= 1.3f;
                        float actFs = spec.id == "SPACE" ? 15f : wideKey ? 13.5f : spec.action.Length >= 7 ? 10.5f : 11.8f;
                        float actTop = height < 66f ? Pad + 24f : Pad + 28f;
                        float actH = height - (height < 66f ? 30f : 35f);
                        var actLbl = menu.Label("Action", keyRect, spec.action, Pad + 5f, actTop, cellW - 10f, actH,
                            actFs, ColActionText, menu.monoFont, TextAlignmentOptions.Center);
                        kv.actionText = actLbl;
                    }

                    if (spec.homingBar)
                    {
                        var bar = menu.Box("Homing", keyRect, Pad + cellW * 0.5f - 6f, Pad + height - 13f, 12f, 2f,
                            new Color(accent.r, accent.g, accent.b, .58f));
                        kv.homingBar = bar;
                    }
                    else if (spec.id == "SPACE")
                    {
                        var bar = menu.Box("SpaceBar", keyRect, Pad + cellW * 0.5f - 34f, Pad + height - 13f, 68f, 2f,
                            new Color(accent.r, accent.g, accent.b, .45f));
                        kv.homingBar = bar;
                    }

                    if (spec.fadeAlpha >= 0.65f)
                    {
                        var relay = keyRect.gameObject.AddComponent<HoverRelay>();
                        string capturedId = spec.id;
                        relay.onEnter = () => OnElementEnter(capturedId);
                        relay.onExit = () => OnElementExit(capturedId);
                    }

                    keysById[spec.id] = kv;
                    allKeys.Add(kv);
                }
                x += cellW;
            }
        }

        void BuildMouse(GameMenu menu, RectTransform panel)
        {
            // Dark tactical mouse-mat zone aligned top & bottom with the keyboard (332 x 484)
            var padRect = menu.At("Mouse desk pad", panel, 864, 190, 332, 484);
            var padBg = padRect.gameObject.AddComponent<Image>();
            padBg.color = new Color(.022f, .030f, .044f, .86f);
            padBg.raycastTarget = false;

            menu.Box("PadTop",   padRect, 0,   0,   332, 1,   DeskBorder);
            menu.Box("PadBot",   padRect, 0,   483, 332, 1,   DeskBorder);
            menu.Box("PadLeft",  padRect, 0,   0,   1,   484, DeskBorder);
            menu.Box("PadRight", padRect, 331, 0,   1,   484, DeskBorder);
            HudStyle.Corners(padRect, new Color(1f, .52f, .16f, .44f), 12f);

            // Large realistic 3D ergonomic gaming mouse (232 x 348) — subtle edge-lit amber paddles at rest!
            var mouseRect = menu.At("Gaming mouse", padRect, 50, 118, 232, 348);
            MakeOverlay(mouseRect, "MouseBase",  sprMouseBase,  Color.white);
            var lmbImg   = MakeOverlay(mouseRect, "MouseLMB",   sprMouseLmb,   new Color(1f, 1f, 1f, 0.36f));
            var rmbImg   = MakeOverlay(mouseRect, "MouseRMB",   sprMouseRmb,   new Color(1f, 1f, 1f, 0.36f));
            var wheelImg = MakeOverlay(mouseRect, "MouseWheel", sprMouseWheel, new Color(1f, 1f, 1f, 0.94f));

            // 1. LMB callout (top-left) -> stepped leader line down left margin onto LMB paddle
            var lmbPill = menu.Box("LMB pill", padRect, 14, 16, 44, 22, new Color(.24f, .12f, .04f, .96f));
            menu.Box("LMB pill edge", lmbPill.transform, 0, 20, 44, 2, ColCombat);
            var lmbPillTxt = menu.Label("LMB pill txt", lmbPill.transform, "LMB", 0, 0, 44, 21, 12.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("LMB title", padRect, "FIRE / THROW", 64, 16, 108, 22, 13.5f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            menu.Label("LMB sub",   padRect, "Hold to aim frag", 14, 42, 152, 20, 12.5f, ColSubText, menu.bodyFont, TextAlignmentOptions.MidlineLeft);
            menu.Box("LMB line V", padRect, 34, 66, 1.5f, 181, LeaderAmber);
            menu.Box("LMB line H", padRect, 34, 246, 100, 1.5f, LeaderAmber);
            menu.Box("LMB dot",    padRect, 131, 243, 6, 6, ColCombat);

            // 2. RMB callout (top-right) -> stepped leader line down right margin onto RMB paddle
            var rmbPill = menu.Box("RMB pill", padRect, 274, 16, 44, 22, new Color(.24f, .12f, .04f, .96f));
            menu.Box("RMB pill edge", rmbPill.transform, 0, 20, 44, 2, ColCombat);
            var rmbPillTxt = menu.Label("RMB pill txt", rmbPill.transform, "RMB", 0, 0, 44, 21, 12.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("RMB title", padRect, "AIM / CANCEL", 164, 16, 104, 22, 13.5f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineRight);
            menu.Label("RMB sub",   padRect, "ADS / cancel frag", 166, 42, 152, 20, 12.5f, ColSubText, menu.bodyFont, TextAlignmentOptions.MidlineRight);
            menu.Box("RMB line V", padRect, 297, 66, 1.5f, 181, LeaderAmber);
            menu.Box("RMB line H", padRect, 198, 246, 100, 1.5f, LeaderAmber);
            menu.Box("RMB dot",    padRect, 195, 243, 6, 6, ColCombat);

            // 3. SCROLL WHEEL callout (center-upper) -> straight vertical leader straight into wheel
            var whlPill = menu.Box("Scroll pill", padRect, 68, 86, 196, 26, new Color(.14f, .09f, .05f, .94f));
            menu.Box("Scroll edge", whlPill.transform, 0, 24, 196, 2, ColCombat);
            var whlPillTxt = menu.Label("Scroll txt", whlPill.transform, "SCROLL  /  SWAP SLOT", 0, 0, 196, 25, 12.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("Scroll line V", padRect, 165.5f, 112, 1.5f, 118, LeaderAmber);
            menu.Box("Scroll dot",    padRect, 163f, 227, 6, 6, ColCombat);

            // Bottom subtle sensor caption well below the mouse tail
            menu.Label("Mouse caption", padRect, "MOUSE MOVE   /   LOOK & AIM", 12, 446, 308, 24, 13f,
                ColSubText, menu.monoFont, TextAlignmentOptions.Center);

            RegisterMousePart("LMB",   lmbImg,   lmbPill, lmbPillTxt, 0.36f, 0.95f, menu, mouseRect, 48, 76, 56, 94);
            RegisterMousePart("RMB",   rmbImg,   rmbPill, rmbPillTxt, 0.36f, 0.95f, menu, mouseRect, 128, 76, 56, 94);
            RegisterMousePart("WHEEL", wheelImg, whlPill, whlPillTxt, 0.92f, 1.00f, menu, mouseRect, 102, 96, 28, 64);

            AttachHover(lmbPill.gameObject, "LMB");
            AttachHover(rmbPill.gameObject, "RMB");
            AttachHover(whlPill.gameObject, "WHEEL");
        }

        void BuildCategoryStrip(GameMenu menu, RectTransform panel)
        {
            // Clean horizontal category color key (hover to spotlight!) + compact F10 & Arrows indicators on right
            float x = 28f;
            const float y = 690f;
            x = AddCategoryChip(menu, panel, x, y, "MOVEMENT",               ColMoveChip,   Category.Move);
            x = AddCategoryChip(menu, panel, x, y, "COMBAT / LOADOUT",       ColCombat,     Category.Combat);
            x = AddCategoryChip(menu, panel, x, y, "SURVIVAL / VIPER (G-K)", ColSquad,      Category.Squad);
            AddCategoryChip(menu, panel, x, y,     "SYSTEM",                 ColSystemChip, Category.System);

            // Compact interactive [F10] DIRECTOR pill + ARROW KEYS note on right side
            f10PillBg = menu.Box("F10 pill", panel, 864, y, 146, 26, new Color(.11f, .13f, .17f, .94f));
            menu.Box("F10 edge", f10PillBg.transform, 0, 24, 146, 2, ColSystem);
            f10PillText = menu.Label("F10 txt", f10PillBg.transform, "F10   DIRECTOR", 0, 0, 146, 25, 12.5f,
                ColSystem, menu.monoFont, TextAlignmentOptions.Center);
            AttachHover(f10PillBg.gameObject, "F10");

            menu.Label("Arrow note", panel, "ARROWS  =  MOVE", 1020, y, 176, 26, 12.5f,
                ColSubText, menu.monoFont, TextAlignmentOptions.MidlineRight);
        }

        float AddCategoryChip(GameMenu menu, Transform parent, float x, float y, string label, Color color, Category cat)
        {
            float w = 32f + label.Length * 8.9f;
            var hit = menu.Box("Cat " + label, parent, x, y, w, 26, new Color(color.r, color.g, color.b, 0f));
            hit.raycastTarget = true;
            var dot = menu.Box("Dot", hit.transform, 4, 8, 10, 10, color);
            if (cat == Category.Combat) HudStyle.Glow(dot.transform, 0.55f);
            menu.Label("Lbl", hit.transform, label, 22, 0, w - 22, 26, 13f,
                new Color(.84f, .88f, .92f, .94f), menu.monoFont, TextAlignmentOptions.MidlineLeft);

            var relay = hit.gameObject.AddComponent<HoverRelay>();
            relay.onEnter = () =>
            {
                hit.color = new Color(color.r, color.g, color.b, .12f);
                hoveredCategory = cat;
                RefreshAllVisuals();
            };
            relay.onExit = () =>
            {
                hit.color = new Color(color.r, color.g, color.b, 0f);
                if (hoveredCategory == cat) { hoveredCategory = Category.None; RefreshAllVisuals(); }
            };
            return x + w + 16f;
        }

        void BuildDetailBar(GameMenu menu, RectTransform panel)
        {
            // Dynamic detail strip shown only while hovering or pressing a key/mouse control
            var bar = menu.Box("Detail bar", panel, 28, 734, 1168, 44, new Color(.035f, .048f, .068f, .95f)).rectTransform;
            detailBarRoot = bar.gameObject;
            detailAccent = menu.Box("Accent", bar, 0, 0, 4, 44, ColCombat);
            menu.Box("Top", bar, 0, 0, 1168, 1, new Color(.28f, .35f, .43f, .42f));
            menu.Box("Bot", bar, 0, 43, 1168, 1, new Color(.28f, .35f, .43f, .42f));

            detailBadgeBg = menu.Box("Badge", bar, 18, 9, 148, 26, ColCombat);
            detailBadgeText = menu.Label("Badge txt", detailBadgeBg.transform, "", 0, 0, 148, 26, 14f,
                GameMenu.Ink, menu.monoFont, TextAlignmentOptions.Center);
            detailDescText = menu.Label("Desc", bar, "", 182, 0, 778, 44, 15.5f,
                GameMenu.Paper, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            detailCatText = menu.Label("Cat", bar, "", 968, 0, 182, 44, 13f,
                ColCombat, menu.monoFont, TextAlignmentOptions.MidlineRight);
            detailBarRoot.SetActive(false);
        }

        void RegisterMousePart(string id, Image overlay, Image pillBg, TMP_Text pillTxt, float idleAlpha, float activeAlpha,
            GameMenu menu, Transform mouseRect, float hx, float hy, float hw, float hh)
        {
            var part = new MousePart
            {
                id = id,
                overlay = overlay,
                pillBg = pillBg,
                pillText = pillTxt,
                idleAlpha = idleAlpha,
                activeAlpha = activeAlpha,
            };
            mouseParts[id] = part;

            var hit = menu.At("Hit " + id, mouseRect, hx, hy, hw, hh).gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            AttachHover(hit.gameObject, id);
        }

        void AttachHover(GameObject target, string id)
        {
            if (target.TryGetComponent<Image>(out var img)) img.raycastTarget = true;
            var relay = target.AddComponent<HoverRelay>();
            relay.onEnter = () => OnElementEnter(id);
            relay.onExit = () => OnElementExit(id);
        }

        static Image MakeOverlay(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        Sprite SpriteForCategory(Category cat) => cat switch
        {
            Category.Combat => sprCombat,
            Category.Move   => sprMove,
            Category.Squad  => sprSquad,
            Category.System => sprSystem,
            _               => sprIdle,
        };

        static Color ColorForCategory(Category cat) => cat switch
        {
            Category.Combat => ColCombat,
            Category.Move   => ColMove,
            Category.Squad  => ColSquad,
            Category.System => ColSystem,
            _               => ColIdleText,
        };

        void OnElementEnter(string id) { hoveredId = id; RefreshAllVisuals(); }
        void OnElementExit(string id) { if (hoveredId == id) { hoveredId = null; RefreshAllVisuals(); } }

        internal void InspectForPreview(string id) { hoveredId = id; RefreshAllVisuals(); }

        void OnDisable()
        {
            hoveredId = null;
            hoveredCategory = Category.None;
            livePressedId = null;
            f10Pressed = false;
            wheelFlashUntil = 0f;
            RefreshAllVisuals();
        }

        void Update()
        {
            bool changed = false;
            string currentPressed = null;

            var kb = Keyboard.current;
            if (kb != null)
            {
                for (int i = 0; i < allKeys.Count; i++)
                {
                    var kv = allKeys[i];
                    bool down = kv.inputKey != Key.None && kv.inputKey != Key.Escape && kb[kv.inputKey].isPressed;
                    if (down != kv.pressed) { kv.pressed = down; changed = true; }
                    if (down && currentPressed == null) currentPressed = kv.id;
                }
                bool f10Down = kb.f10Key.isPressed;
                if (f10Down != f10Pressed) { f10Pressed = f10Down; changed = true; }
                if (f10Down && currentPressed == null) currentPressed = "F10";
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool lDown = mouse.leftButton.isPressed;
                bool rDown = mouse.rightButton.isPressed;
                if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.05f) wheelFlashUntil = Time.unscaledTime + 0.35f;
                bool wDown = Time.unscaledTime < wheelFlashUntil;

                changed |= SetMousePressed("LMB", lDown);
                changed |= SetMousePressed("RMB", rDown);
                changed |= SetMousePressed("WHEEL", wDown);

                if (currentPressed == null)
                {
                    if (lDown) currentPressed = "LMB";
                    else if (rDown) currentPressed = "RMB";
                    else if (wDown) currentPressed = "WHEEL";
                }
            }

            if (currentPressed != livePressedId) { livePressedId = currentPressed; changed = true; }
            if (changed) RefreshAllVisuals();
        }

        bool SetMousePressed(string id, bool pressed)
        {
            if (!mouseParts.TryGetValue(id, out var part) || part.pressed == pressed) return false;
            part.pressed = pressed;
            return true;
        }

        void RefreshAllVisuals()
        {
            for (int i = 0; i < allKeys.Count; i++)
            {
                var kv = allKeys[i];
                kv.hovered = kv.id == hoveredId;
                kv.catLit = hoveredCategory != Category.None && kv.category == hoveredCategory;
                bool hot = kv.hovered || kv.catLit || kv.pressed;
                bool dimmed = hoveredCategory != Category.None && kv.category != hoveredCategory;

                float alpha = dimmed ? kv.baseAlpha * 0.35f : kv.baseAlpha;
                if (kv.capImage != null)
                {
                    kv.capImage.sprite = hot ? sprHover : SpriteForCategory(kv.category);
                    kv.capImage.color = new Color(1f, 1f, 1f, alpha);
                }

                Color accent = hot ? ColHotText : ColorForCategory(kv.category);
                accent.a *= alpha;
                if (kv.legendText != null) kv.legendText.color = accent;
                if (kv.cornerTagText != null) kv.cornerTagText.color = new Color(accent.r, accent.g, accent.b, 0.72f * alpha);
                if (kv.actionText != null) kv.actionText.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                if (kv.arrowImage != null) kv.arrowImage.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                if (kv.homingBar != null) kv.homingBar.color = new Color(accent.r, accent.g, accent.b, 0.58f * alpha);

                float dip = kv.pressed ? 2.4f : kv.hovered ? 1.2f : 0f;
                kv.rect.anchoredPosition = kv.restPos + new Vector2(0f, -dip);
            }

            if (f10PillBg != null && f10PillText != null)
            {
                bool hot = hoveredId == "F10" || hoveredCategory == Category.System || f10Pressed;
                f10PillBg.color = hot ? ColCombat : new Color(.11f, .13f, .17f, .94f);
                f10PillText.color = hot ? GameMenu.Ink : ColSystem;
            }

            foreach (var p in mouseParts.Values)
            {
                p.hovered = p.id == hoveredId;
                p.catLit = hoveredCategory == Category.Combat;
                bool hot = p.hovered || p.catLit || p.pressed;
                if (p.overlay != null) p.overlay.color = new Color(1f, 1f, 1f, hot ? p.activeAlpha : p.idleAlpha);
                if (p.pillBg != null) p.pillBg.color = hot ? ColCombat : (p.id == "WHEEL" ? new Color(.14f, .09f, .05f, .94f) : new Color(.24f, .12f, .04f, .96f));
                if (p.pillText != null) p.pillText.color = hot ? GameMenu.Ink : ColCombat;
            }

            string inspectId = hoveredId ?? livePressedId;
            if (!string.IsNullOrEmpty(inspectId))
            {
                if (Details.TryGetValue(inspectId, out var info))
                    ShowDetailBar(info.badge, info.detail, info.categoryName, ColorForCategory(info.category));
                else
                    ShowDetailBar(inspectId, "UNBOUND KEY  /  NO ACTION ASSIGNED", "UNBOUND", ColIdleText);
            }
            else
            {
                HideDetailBar();
            }
        }

        void HideDetailBar()
        {
            if (detailBarRoot != null) detailBarRoot.SetActive(false);
        }

        void ShowDetailBar(string badge, string desc, string categoryName, Color accent)
        {
            if (detailBarRoot != null) detailBarRoot.SetActive(true);
            if (detailAccent != null) detailAccent.color = accent;
            if (detailBadgeBg != null) detailBadgeBg.color = accent;
            if (detailBadgeText != null)
            {
                detailBadgeText.text = badge;
                detailBadgeText.color = GameMenu.Ink;
            }
            if (detailDescText != null) detailDescText.text = desc;
            if (detailCatText != null)
            {
                detailCatText.text = categoryName;
                detailCatText.color = accent;
            }
        }
    }
}
