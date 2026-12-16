using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Flat 2.0 architectural Controls schematic matching BLACKOUT's Black Ops III-inspired
    /// menu & HUD language: sharp rectilinear wireframe/glass keycaps, pure flat 2D vector mouse
    /// schematic, official BLACKOUT/HUD color palette, and glowing orange selection states.
    /// </summary>
    internal sealed class ControlsDiagram : MonoBehaviour
    {
        enum Category { None, Move, Combat, Objective, Viper, System }

        sealed class KeySpec
        {
            public readonly string id;
            public readonly string legend;
            public readonly string action;
            public readonly float units;
            public readonly Key inputKey;
            public readonly Category category;
            public readonly float arrowRot;
            public readonly float fadeAlpha;

            public KeySpec(string id, string legend, string action = null, float units = 1f, Key inputKey = Key.None,
                Category category = Category.None, float arrowRot = float.NaN, float fadeAlpha = 1f)
            {
                this.id = id;
                this.legend = legend;
                this.action = action;
                this.units = units;
                this.inputKey = inputKey;
                this.category = category;
                this.arrowRot = arrowRot;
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
            public Image bg;
            public Image borderTop, borderBot, borderLeft, borderRight;
            public Image accentBar;
            public RawImage hotGlow;
            public TMP_Text legendText;
            public TMP_Text actionText;
            public Image arrowImage;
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
            public Color idleTint;
            public Color hotTint;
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

        // 100% official BLACKOUT / Black Ops III Flat 2.0 palette (zero foreign colors)
        static readonly Color ColIdleFill    = new Color(.042f, .058f, .085f, .44f);
        static readonly Color ColIdleBorder  = new Color(.74f, .81f, .88f, .14f);
        static readonly Color ColIdleText    = new Color(.50f, .57f, .65f, .52f);

        static readonly Color ColCombat      = GameMenu.Signal;                     // #FF7D1F BLACKOUT Hero Orange
        static readonly Color ColMove        = GameMenu.Paper;                      // #F2F4F0 Crisp Tactical Ivory
        static readonly Color ColObjective   = new Color(.96f, .76f, .28f, 1f);     // Native HUD Gold (Pickup/Headshot)
        static readonly Color ColViper       = HudStyle.Ally;                       // #3DE3FF Native HUD VIPER Cyan
        static readonly Color ColSystem      = new Color(.56f, .64f, .73f, 1f);     // Quiet Steel-Silver

        static readonly Color ColActionText  = GameMenu.Paper;
        static readonly Color DeckBg         = new Color(.026f, .036f, .054f, .76f);
        static readonly Color DeckBorder     = new Color(.84f, .88f, .92f, .24f);
        static readonly Color LeaderAmber    = new Color(1f, .54f, .18f, .72f);
        static readonly Color LeaderGold     = new Color(.96f, .76f, .28f, .66f);

        static readonly Dictionary<string, DetailInfo> Details = new Dictionary<string, DetailInfo>
        {
            { "ESC",    new DetailInfo("ESC",          "PAUSE OPERATION  /  CLOSE ACTIVE MENU",                            "SYSTEM",     Category.System) },
            { "F10",    new DetailInfo("F10",          "TOGGLE AI DIRECTOR & DDA DIFFICULTY TELEMETRY",                    "SYSTEM",     Category.System) },
            { "1",      new DetailInfo("1",            "EQUIP AK-47 ASSAULT RIFLE  (PRIMARY SLOT)",                        "COMBAT",     Category.Combat) },
            { "2",      new DetailInfo("2",            "EQUIP M1911 SIDEARM  (SECONDARY SLOT)",                            "COMBAT",     Category.Combat) },
            { "3",      new DetailInfo("3",            "EQUIP MK2 FRAG GRENADE  /  HOLD LMB TO AIM, RMB TO CANCEL",        "COMBAT",     Category.Combat) },
            { "4",      new DetailInfo("4",            "SELECT FIELD PERK OR ARMORY UPGRADE SLOT 1",                       "OBJECTIVES", Category.Objective) },
            { "5",      new DetailInfo("5",            "SELECT FIELD PERK OR ARMORY UPGRADE SLOT 2",                       "OBJECTIVES", Category.Objective) },
            { "6",      new DetailInfo("6",            "SELECT FIELD PERK OR ARMORY UPGRADE SLOT 3",                       "OBJECTIVES", Category.Objective) },
            { "Q",      new DetailInfo("Q",            "QUICK-SWAP PREVIOUS WEAPON  /  RETURN FROM GRENADE",               "COMBAT",     Category.Combat) },
            { "W",      new DetailInfo("W / UP",       "MOVE FORWARD  (ARROW KEYS ALSO SUPPORTED)",                        "MOVEMENT",   Category.Move) },
            { "A",      new DetailInfo("A / LEFT",     "STRAFE LEFT  (ARROW KEYS ALSO SUPPORTED)",                         "MOVEMENT",   Category.Move) },
            { "S",      new DetailInfo("S / DOWN",     "MOVE BACKWARD  (ARROW KEYS ALSO SUPPORTED)",                       "MOVEMENT",   Category.Move) },
            { "D",      new DetailInfo("D / RIGHT",    "STRAFE RIGHT  (ARROW KEYS ALSO SUPPORTED)",                        "MOVEMENT",   Category.Move) },
            { "E",      new DetailInfo("E",            "REPAIR POWER GENERATOR  /  INTERACT WITH OBJECTIVE",               "OBJECTIVES", Category.Objective) },
            { "R",      new DetailInfo("R",            "RELOAD EQUIPPED FIREARM",                                          "COMBAT",     Category.Combat) },
            { "T",      new DetailInfo("T",            "ACTIVATE TACTICAL SIGNAL RELAY",                                   "OBJECTIVES", Category.Objective) },
            { "I",      new DetailInfo("I",            "INSPECT EQUIPPED WEAPON",                                          "COMBAT",     Category.Combat) },
            { "F",      new DetailInfo("F",            "ARM LANE FUSE DEFENSE  (BLACKOUT GRID)",                           "OBJECTIVES", Category.Objective) },
            { "G",      new DetailInfo("G",            "VIPER ALLY ORDER: HOLD CURRENT DEFENSIVE POSITION",                "VIPER ALLY", Category.Viper) },
            { "H",      new DetailInfo("H",            "VIPER ALLY ORDER: PRIORITIZE GENERATOR REPAIR",                    "VIPER ALLY", Category.Viper) },
            { "J",      new DetailInfo("J",            "VIPER ALLY ORDER: AUTONOMOUS UTILITY AI",                          "VIPER ALLY", Category.Viper) },
            { "K",      new DetailInfo("K",            "VIPER ALLY ORDER: FOLLOW OPERATOR",                                "VIPER ALLY", Category.Viper) },
            { "LSHIFT", new DetailInfo("L-SHIFT",      "SPRINT FORWARD  (TACTICAL RUN)",                                   "MOVEMENT",   Category.Move) },
            { "X",      new DetailInfo("X",            "CONFIRM EXTRACTION AT HELIPAD / EXIT ZONE",                        "OBJECTIVES", Category.Objective) },
            { "C",      new DetailInfo("C",            "CROUCH  (ALTERNATE TO L-CTRL)",                                    "MOVEMENT",   Category.Move) },
            { "V",      new DetailInfo("V",            "REVIVE DOWNED ALLY VIPER",                                         "VIPER ALLY", Category.Viper) },
            { "M",      new DetailInfo("M",            "EXPAND / COLLAPSE TACTICAL MINIMAP",                               "SYSTEM",     Category.System) },
            { "LCTRL",  new DetailInfo("L-CTRL",       "CROUCH  /  STEADY AIM STANCE",                                     "MOVEMENT",   Category.Move) },
            { "SPACE",  new DetailInfo("SPACE",        "JUMP  /  CLEAR LOW OBSTACLES",                                     "MOVEMENT",   Category.Move) },
            { "LMB",    new DetailInfo("LMB",          "FIRE WEAPON  /  HOLD TO PULL PIN & AIM GRENADE, RELEASE TO THROW", "COMBAT",     Category.Combat) },
            { "RMB",    new DetailInfo("RMB",          "AIM DOWN SIGHTS (ADS)  /  CANCEL GRENADE THROW",                   "COMBAT",     Category.Combat) },
            { "WHEEL",  new DetailInfo("SCROLL WHEEL", "CYCLE AK-47, M1911 SIDEARM & MK2 FRAG GRENADE",                    "COMBAT",     Category.Combat) },
        };

        Sprite sprArrow, sprMouseBase, sprMouseLmb, sprMouseRmb, sprMouseWheel;

        readonly Dictionary<string, KeyVisual> keysById = new Dictionary<string, KeyVisual>();
        readonly List<KeyVisual> allKeys = new List<KeyVisual>();
        readonly Dictionary<string, MousePart> mouseParts = new Dictionary<string, MousePart>();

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
            sprArrow      = LoadSprite("UI/Controls/KeyArrow");
            sprMouseBase  = LoadSprite("UI/Controls/MouseFlatBase");
            sprMouseLmb   = LoadSprite("UI/Controls/MouseFlatLMB");
            sprMouseRmb   = LoadSprite("UI/Controls/MouseFlatRMB");
            sprMouseWheel = LoadSprite("UI/Controls/MouseFlatWheel");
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

        static RectTransform BuildDeckFrame(GameMenu menu, RectTransform panel, string name, float x, float y, float w, float h)
        {
            var rect = menu.At(name, panel, x, y, w, h);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = DeckBg;
            bg.raycastTarget = false;
            menu.Box("Top",   rect, 0,     0,     w, 1, DeckBorder);
            menu.Box("Bot",   rect, 0,     h - 1, w, 1, DeckBorder);
            menu.Box("Left",  rect, 0,     0,     1, h, DeckBorder);
            menu.Box("Right", rect, w - 1, 0,     1, h, DeckBorder);
            HudStyle.Corners(rect, new Color(1f, .49f, .12f, .52f), 11f);
            return rect;
        }

        void BuildKeyboard(GameMenu menu, RectTransform panel)
        {
            // Sharp Flat 2.0 architectural container matching Mouse pad & Settings cards (844 x 484)
            var deck = BuildDeckFrame(menu, panel, "Keyboard deck", 28, 190, 844, 484);

            const float U = 69f;
            const float LeftPad = 17f;

            // Row 0: Function row (11.74u -> ESC PAUSE through F10 DIRECTOR)
            BuildKeyRow(menu, deck, LeftPad, 16f, 58f, U, new[]
            {
                new KeySpec("ESC", "ESC", "PAUSE",    1f, Key.Escape, Category.System),
                KeySpec.Gap(0.30f),
                new KeySpec("F1",  "F1",  null,       1f, Key.F1),
                new KeySpec("F2",  "F2",  null,       1f, Key.F2),
                new KeySpec("F3",  "F3",  null,       1f, Key.F3),
                new KeySpec("F4",  "F4",  null,       1f, Key.F4),
                KeySpec.Gap(0.22f),
                new KeySpec("F5",  "F5",  null,       1f, Key.F5),
                new KeySpec("F6",  "F6",  null,       1f, Key.F6),
                new KeySpec("F7",  "F7",  null,       1f, Key.F7),
                new KeySpec("F8",  "F8",  null,       1f, Key.F8),
                KeySpec.Gap(0.22f),
                new KeySpec("F9",  "F9",  null,       1f, Key.F9),
                new KeySpec("F10", "F10", "DIRECTOR", 1f, Key.F10, Category.System),
            });

            // Symmetric overhead brackets (LOADOUT orange, UPGRADES gold)
            DrawGroupBracket(menu, deck, LeftPad + 1f * U + 4f, LeftPad + 4f * U - 4f, 82f, "LOADOUT",  ColCombat,    LeaderAmber);
            DrawGroupBracket(menu, deck, LeftPad + 4f * U + 4f, LeftPad + 7f * U - 4f, 82f, "UPGRADES", ColObjective, LeaderGold);

            // Row 1: Number row
            BuildKeyRow(menu, deck, LeftPad, 106f, 70f, U, new[]
            {
                new KeySpec("TILDE", "~", null,     1f, Key.Backquote),
                new KeySpec("1",     "1", "AK-47",  1f, Key.Digit1, Category.Combat),
                new KeySpec("2",     "2", "PISTOL", 1f, Key.Digit2, Category.Combat),
                new KeySpec("3",     "3", "FRAG",   1f, Key.Digit3, Category.Combat),
                new KeySpec("4",     "4", "SLOT 1", 1f, Key.Digit4, Category.Objective),
                new KeySpec("5",     "5", "SLOT 2", 1f, Key.Digit5, Category.Objective),
                new KeySpec("6",     "6", "SLOT 3", 1f, Key.Digit6, Category.Objective),
                new KeySpec("7",     "7", null,     1f, Key.Digit7),
                new KeySpec("8",     "8", null,     1f, Key.Digit8),
                new KeySpec("9",     "9", null,     1f, Key.Digit9, Category.None, float.NaN, 0.72f),
                new KeySpec("0",     "0", null,     1f, Key.Digit0, Category.None, float.NaN, 0.42f),
                new KeySpec("MINUS", "-", null,     0.74f, Key.Minus, Category.None, float.NaN, 0.22f),
            });

            // Row 2: QWERTY row
            BuildKeyRow(menu, deck, LeftPad, 180f, 70f, U, new[]
            {
                new KeySpec("TAB", "TAB", null,      1.45f, Key.Tab),
                new KeySpec("Q",   "Q",   "SWAP",    1f,    Key.Q, Category.Combat),
                new KeySpec("W",   "W",   null,      1f,    Key.W, Category.Move, arrowRot: 0f),
                new KeySpec("E",   "E",   "REPAIR",  1f,    Key.E, Category.Objective),
                new KeySpec("R",   "R",   "RELOAD",  1f,    Key.R, Category.Combat),
                new KeySpec("T",   "T",   "RELAY",   1f,    Key.T, Category.Objective),
                new KeySpec("Y",   "Y",   null,      1f,    Key.Y),
                new KeySpec("U",   "U",   null,      1f,    Key.U),
                new KeySpec("I",   "I",   "INSPECT", 1f,    Key.I, Category.Combat),
                new KeySpec("O",   "O",   null,      1f,    Key.O, Category.None, float.NaN, 0.68f),
                new KeySpec("P",   "P",   null,      1.29f, Key.P, Category.None, float.NaN, 0.34f),
            });

            // Row 3: Home row
            BuildKeyRow(menu, deck, LeftPad, 254f, 70f, U, new[]
            {
                new KeySpec("CAPS", "CAPS", null,     1.68f, Key.CapsLock),
                new KeySpec("A",    "A",    null,     1f,    Key.A, Category.Move, arrowRot: 90f),
                new KeySpec("S",    "S",    null,     1f,    Key.S, Category.Move, arrowRot: 180f),
                new KeySpec("D",    "D",    null,     1f,    Key.D, Category.Move, arrowRot: -90f),
                new KeySpec("F",    "F",    "FUSE",   1f,    Key.F, Category.Objective),
                new KeySpec("G",    "G",    "HOLD",   1f,    Key.G, Category.Viper),
                new KeySpec("H",    "H",    "REPAIR", 1f,    Key.H, Category.Viper),
                new KeySpec("J",    "J",    "AUTO",   1f,    Key.J, Category.Viper),
                new KeySpec("K",    "K",    "FOLLOW", 1f,    Key.K, Category.Viper),
                new KeySpec("L",    "L",    null,     1f,    Key.L, Category.None, float.NaN, 0.52f),
                new KeySpec("SEMI", ";",    null,     1.06f, Key.Semicolon, Category.None, float.NaN, 0.25f),
            });

            // Row 4: Shift row
            BuildKeyRow(menu, deck, LeftPad, 328f, 70f, U, new[]
            {
                new KeySpec("LSHIFT", "SHIFT", "SPRINT",  2.18f, Key.LeftShift, Category.Move),
                new KeySpec("Z",      "Z",     null,      1f,    Key.Z),
                new KeySpec("X",      "X",     "EXTRACT", 1f,    Key.X, Category.Objective),
                new KeySpec("C",      "C",     "CROUCH",  1f,    Key.C, Category.Move),
                new KeySpec("V",      "V",     "REVIVE",  1f,    Key.V, Category.Viper),
                new KeySpec("B",      "B",     null,      1f,    Key.B),
                new KeySpec("N",      "N",     null,      1f,    Key.N),
                new KeySpec("M",      "M",     "MAP",     1f,    Key.M, Category.System),
                new KeySpec("COMMA",  ",",     null,      1f,    Key.Comma,  Category.None, float.NaN, 0.65f),
                new KeySpec("PERIOD", ".",     null,      1f,    Key.Period, Category.None, float.NaN, 0.36f),
                new KeySpec("SLASH",  "/",     null,      0.56f, Key.Slash,  Category.None, float.NaN, 0.18f),
            });

            // Row 5: Bottom modifier row
            BuildKeyRow(menu, deck, LeftPad, 402f, 66f, U, new[]
            {
                new KeySpec("LCTRL", "CTRL",  "CROUCH", 1.35f, Key.LeftCtrl, Category.Move),
                new KeySpec("WIN",   "WIN",   null,     1.15f, Key.LeftMeta),
                new KeySpec("LALT",  "ALT",   null,     1.15f, Key.LeftAlt),
                new KeySpec("SPACE", "SPACE", "JUMP",   5.85f, Key.Space, Category.Move),
                new KeySpec("RALT",  "ALT",   null,     1.2f,  Key.RightAlt, Category.None, float.NaN, 0.45f),
                new KeySpec("FN",    "FN",    null,     1.04f, Key.None,     Category.None, float.NaN, 0.22f),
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
            const float Gap = 4f;
            foreach (var spec in specs)
            {
                float cellW = spec.units * unitPx;
                if (!spec.IsGap)
                {
                    float w = cellW - Gap;
                    float h = height - Gap;
                    bool bound = spec.category != Category.None;

                    var keyRect = menu.At("Key " + spec.id, parent, x + Gap * 0.5f, y + Gap * 0.5f, w, h);
                    var bg = keyRect.gameObject.AddComponent<Image>();
                    bg.color = FillForCategory(spec.category, spec.fadeAlpha);
                    bg.raycastTarget = true;

                    // Soft orange selection bloom (only active when hovered/pressed, matching GameMenu & FpsHud!)
                    var glow = HudStyle.Glow(keyRect, 0.85f);
                    glow.canvasRenderer.SetAlpha(0f);

                    // Crisp 1px rectilinear hairline outline
                    Color borderCol = BorderForCategory(spec.category, spec.fadeAlpha);
                    var bTop   = menu.Box("BT", keyRect, 0,     0,     w, 1, borderCol);
                    var bBot   = menu.Box("BB", keyRect, 0,     h - 1, w, 1, borderCol);
                    var bLeft  = menu.Box("BL", keyRect, 0,     0,     1, h, borderCol);
                    var bRight = menu.Box("BR", keyRect, w - 1, 0,     1, h, borderCol);

                    // Crisp solid bottom accent bar on active keys (matching FpsHud weapon slots & GameMenu buttons!)
                    Image accentBar = null;
                    if (bound)
                    {
                        float barH = spec.category == Category.Combat ? 3f : 2.5f;
                        Color ac = ColorForCategory(spec.category);
                        ac.a *= spec.fadeAlpha;
                        accentBar = menu.Box("Bar", keyRect, 0, h - barH, w, barH, ac);
                    }

                    var kv = new KeyVisual
                    {
                        id = spec.id,
                        inputKey = spec.inputKey,
                        category = spec.category,
                        baseAlpha = spec.fadeAlpha,
                        bg = bg,
                        borderTop = bTop,
                        borderBot = bBot,
                        borderLeft = bLeft,
                        borderRight = bRight,
                        accentBar = accentBar,
                        hotGlow = glow,
                    };

                    // Top-left key symbol (crisp flat typography)
                    float legFs = spec.legend.Length >= 4 ? 10.5f : spec.legend.Length == 3 ? 11f : 13f;
                    Color legCol = bound ? ColorForCategory(spec.category) : ColIdleText;
                    legCol.a *= spec.fadeAlpha;
                    kv.legendText = menu.Label("Legend", keyRect, spec.legend, 7f, 5f, w - 12f, 18f,
                        legFs, legCol, menu.monoFont, TextAlignmentOptions.TopLeft);

                    // Direct centered action indicator
                    if (!float.IsNaN(spec.arrowRot) && sprArrow != null)
                    {
                        var iconRect = menu.At("Arrow", keyRect, 0, 0, 18f, 18f);
                        iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
                        iconRect.anchoredPosition = new Vector2(0f, -5f);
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
                        float actFs = spec.id == "SPACE" ? 15f : wideKey ? 13f : spec.action.Length >= 8 ? 9.5f : spec.action.Length >= 7 ? 10.5f : 11.8f;
                        float actTop = h < 58f ? 21f : 26f;
                        kv.actionText = menu.Label("Action", keyRect, spec.action, 4f, actTop, w - 8f, h - actTop - 5f,
                            actFs, ColActionText, menu.monoFont, TextAlignmentOptions.Center);
                    }

                    var relay = keyRect.gameObject.AddComponent<HoverRelay>();
                    if (spec.fadeAlpha >= 0.65f)
                    {
                        string capturedId = spec.id;
                        relay.onEnter = () => OnElementEnter(capturedId);
                        relay.onExit = () => OnElementExit(capturedId);
                    }
                    else
                    {
                        relay.onEnter = () => GameMenu.Instance?.PlayHover(0.36f, 0.90f, true);
                    }

                    keysById[spec.id] = kv;
                    allKeys.Add(kv);
                }
                x += cellW;
            }
        }

        void BuildMouse(GameMenu menu, RectTransform panel)
        {
            // Identical Flat 2.0 architectural frame matching Keyboard deck (312 x 484)
            var padRect = BuildDeckFrame(menu, panel, "Mouse desk pad", 884, 190, 312, 484);

            // Crisp Flat 2D Vector Mouse Schematic (236 x 354, zero 3D shading, zero blurry shadows!)
            var mouseRect = menu.At("Gaming mouse", padRect, 38, 122, 236, 354);
            MakeOverlay(mouseRect, "MouseBase", sprMouseBase, Color.white);
            var idlePaddle = new Color(1f, .49f, .12f, .24f);
            var hotPaddle  = new Color(1f, .49f, .12f, .92f);
            var lmbImg   = MakeOverlay(mouseRect, "MouseLMB",   sprMouseLmb,   idlePaddle);
            var rmbImg   = MakeOverlay(mouseRect, "MouseRMB",   sprMouseRmb,   idlePaddle);
            var wheelImg = MakeOverlay(mouseRect, "MouseWheel", sprMouseWheel, new Color(1f, .52f, .14f, .92f));

            // 1. LMB callout (top-left column)
            var lmbPill = menu.Box("LMB pill", padRect, 16, 16, 48, 22, new Color(1f, .49f, .12f, .18f));
            menu.Box("LMB pill edge", lmbPill.transform, 0, 20, 48, 2, ColCombat);
            var lmbPillTxt = menu.Label("LMB pill txt", lmbPill.transform, "LMB", 0, 0, 48, 21, 12.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("LMB title", padRect, "FIRE / THROW", 16, 42, 124, 20, 13f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            menu.Box("LMB line V", padRect, 32, 68, 1.5f, 186, LeaderAmber);
            menu.Box("LMB line H", padRect, 32, 253, 93, 1.5f, LeaderAmber);
            menu.Box("LMB dot",    padRect, 122, 250, 6, 6, ColCombat);

            // 2. RMB callout (top-right column)
            var rmbPill = menu.Box("RMB pill", padRect, 248, 16, 48, 22, new Color(1f, .49f, .12f, .18f));
            menu.Box("RMB pill edge", rmbPill.transform, 0, 20, 48, 2, ColCombat);
            var rmbPillTxt = menu.Label("RMB pill txt", rmbPill.transform, "RMB", 0, 0, 48, 21, 12.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("RMB title", padRect, "AIM / CANCEL", 172, 42, 124, 20, 13f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineRight);
            menu.Box("RMB line V", padRect, 279, 68, 1.5f, 186, LeaderAmber);
            menu.Box("RMB line H", padRect, 187, 253, 93, 1.5f, LeaderAmber);
            menu.Box("RMB dot",    padRect, 184, 250, 6, 6, ColCombat);

            // 3. SCROLL WHEEL callout (stacked top-to-bottom, generous breathing space below LMB/RMB)
            var whlPill = menu.Box("Scroll pill", padRect, 122, 100, 68, 22, new Color(1f, .49f, .12f, .18f));
            menu.Box("Scroll edge", whlPill.transform, 0, 20, 68, 2, ColCombat);
            var whlPillTxt = menu.Label("Scroll txt", whlPill.transform, "SCROLL", 0, 0, 68, 21, 12f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("Scroll title", padRect, "SWAP SLOT", 96, 126, 120, 20, 12.5f, ColActionText, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("Scroll line V", padRect, 155.5f, 152, 1.5f, 85, LeaderAmber);
            menu.Box("Scroll dot",    padRect, 153f, 234, 6, 6, ColCombat);

            RegisterMousePart("LMB",   lmbImg,   lmbPill, lmbPillTxt, idlePaddle, hotPaddle, menu, mouseRect, 48, 78, 58, 96);
            RegisterMousePart("RMB",   rmbImg,   rmbPill, rmbPillTxt, idlePaddle, hotPaddle, menu, mouseRect, 130, 78, 58, 96);
            RegisterMousePart("WHEEL", wheelImg, whlPill, whlPillTxt, new Color(1f, .52f, .14f, .92f), GameMenu.Paper, menu, mouseRect, 104, 98, 28, 66);

            AttachHover(lmbPill.gameObject, "LMB");
            AttachHover(rmbPill.gameObject, "RMB");
            AttachHover(whlPill.gameObject, "WHEEL");
        }

        void BuildCategoryStrip(GameMenu menu, RectTransform panel)
        {
            float x = 28f;
            const float y = 690f;
            x = AddCategoryChip(menu, panel, x, y, "MOVEMENT",   ColMove,      Category.Move);
            x = AddCategoryChip(menu, panel, x, y, "COMBAT",     ColCombat,    Category.Combat);
            x = AddCategoryChip(menu, panel, x, y, "OBJECTIVES", ColObjective, Category.Objective);
            x = AddCategoryChip(menu, panel, x, y, "VIPER ALLY", ColViper,     Category.Viper);
            AddCategoryChip(menu, panel, x, y,     "SYSTEM",     ColSystem,    Category.System);
        }

        float AddCategoryChip(GameMenu menu, Transform parent, float x, float y, string label, Color color, Category cat)
        {
            float w = 32f + label.Length * 8.9f;
            var hit = menu.Box("Cat " + label, parent, x, y, w, 26, new Color(color.r, color.g, color.b, 0f));
            hit.raycastTarget = true;
            var dot = menu.Box("Dot", hit.transform, 4, 8, 10, 10, color);
            if (cat == Category.Combat) HudStyle.Glow(dot.transform, 0.55f);
            menu.Label("Lbl", hit.transform, label, 22, 0, w - 22, 26, 13f,
                new Color(.86f, .90f, .94f, .94f), menu.monoFont, TextAlignmentOptions.MidlineLeft);

            var relay = hit.gameObject.AddComponent<HoverRelay>();
            relay.onEnter = () =>
            {
                GameMenu.Instance?.PlayHover(0.84f, 1.06f);
                hit.color = new Color(color.r, color.g, color.b, .12f);
                hoveredCategory = cat;
                RefreshAllVisuals();
            };
            relay.onExit = () =>
            {
                hit.color = new Color(color.r, color.g, color.b, 0f);
                if (hoveredCategory == cat) { hoveredCategory = Category.None; RefreshAllVisuals(); }
            };
            return x + w + 18f;
        }

        void BuildDetailBar(GameMenu menu, RectTransform panel)
        {
            var bar = menu.Box("Detail bar", panel, 28, 734, 1168, 44, new Color(.035f, .048f, .068f, .95f)).rectTransform;
            detailBarRoot = bar.gameObject;
            detailAccent = menu.Box("Accent", bar, 0, 0, 4, 44, ColCombat);
            menu.Box("Top", bar, 0, 0, 1168, 1, DeckBorder);
            menu.Box("Bot", bar, 0, 43, 1168, 1, DeckBorder);

            detailBadgeBg = menu.Box("Badge", bar, 18, 9, 148, 26, ColCombat);
            detailBadgeText = menu.Label("Badge txt", detailBadgeBg.transform, "", 0, 0, 148, 26, 14f,
                GameMenu.Ink, menu.monoFont, TextAlignmentOptions.Center);
            detailDescText = menu.Label("Desc", bar, "", 182, 0, 778, 44, 15.5f,
                GameMenu.Paper, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            detailCatText = menu.Label("Cat", bar, "", 968, 0, 182, 44, 13f,
                ColCombat, menu.monoFont, TextAlignmentOptions.MidlineRight);
            detailBarRoot.SetActive(false);
        }

        void RegisterMousePart(string id, Image overlay, Image pillBg, TMP_Text pillTxt, Color idleTint, Color hotTint,
            GameMenu menu, Transform mouseRect, float hx, float hy, float hw, float hh)
        {
            var part = new MousePart
            {
                id = id,
                overlay = overlay,
                pillBg = pillBg,
                pillText = pillTxt,
                idleTint = idleTint,
                hotTint = hotTint,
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

        static Color ColorForCategory(Category cat) => cat switch
        {
            Category.Combat    => ColCombat,
            Category.Move      => ColMove,
            Category.Objective => ColObjective,
            Category.Viper     => ColViper,
            Category.System    => ColSystem,
            _                  => ColIdleText,
        };

        static Color FillForCategory(Category cat, float fade)
        {
            Color c = cat switch
            {
                Category.Combat    => new Color(.34f, .16f, .05f, .78f),
                Category.Move      => new Color(.14f, .18f, .24f, .86f),
                Category.Objective => new Color(.24f, .19f, .07f, .72f),
                Category.Viper     => new Color(.06f, .20f, .26f, .76f),
                Category.System    => new Color(.08f, .11f, .16f, .78f),
                _                  => ColIdleFill,
            };
            c.a *= fade;
            return c;
        }

        static Color BorderForCategory(Category cat, float fade)
        {
            Color c = cat switch
            {
                Category.Combat    => new Color(1f, .52f, .16f, .78f),
                Category.Move      => new Color(.88f, .92f, .96f, .46f),
                Category.Objective => new Color(.96f, .76f, .28f, .58f),
                Category.Viper     => new Color(.24f, .89f, 1f, .64f),
                Category.System    => new Color(.56f, .64f, .73f, .38f),
                _                  => ColIdleBorder,
            };
            c.a *= fade;
            return c;
        }

        void OnElementEnter(string id)
        {
            if (hoveredId != id)
            {
                bool bound = Details.ContainsKey(id);
                GameMenu.Instance?.PlayHover(bound ? 0.92f : 0.46f, bound ? 1.06f : 0.92f, true);
            }
            hoveredId = id;
            RefreshAllVisuals();
        }
        void OnElementExit(string id) { if (hoveredId == id) { hoveredId = null; RefreshAllVisuals(); } }

        internal void InspectForPreview(string id) { hoveredId = id; RefreshAllVisuals(); }

        void OnDisable()
        {
            hoveredId = null;
            hoveredCategory = Category.None;
            livePressedId = null;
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

                float alpha = dimmed ? kv.baseAlpha * 0.28f : kv.baseAlpha;
                Color catColor = ColorForCategory(kv.category);

                if (hot)
                {
                    // Identical to GameMenu selected tab & FpsHud active weapon slot: solid glowing accent + dark Ink text!
                    Color hotBg = kv.category == Category.None ? ColCombat : catColor;
                    kv.bg.color = hotBg;
                    if (kv.hotGlow != null) kv.hotGlow.canvasRenderer.SetAlpha(kv.hovered || kv.pressed ? 0.9f : 0.45f);
                    SetBorder(kv, GameMenu.Paper);
                    if (kv.accentBar != null) kv.accentBar.color = GameMenu.Paper;
                    if (kv.legendText != null) kv.legendText.color = GameMenu.Ink;
                    if (kv.actionText != null) kv.actionText.color = GameMenu.Ink;
                    if (kv.arrowImage != null) kv.arrowImage.color = GameMenu.Ink;
                }
                else
                {
                    kv.bg.color = FillForCategory(kv.category, alpha);
                    if (kv.hotGlow != null) kv.hotGlow.canvasRenderer.SetAlpha(0f);
                    SetBorder(kv, BorderForCategory(kv.category, alpha));
                    if (kv.accentBar != null)
                    {
                        Color ac = catColor; ac.a *= alpha;
                        kv.accentBar.color = ac;
                    }
                    Color leg = kv.category != Category.None ? catColor : ColIdleText;
                    leg.a *= alpha;
                    if (kv.legendText != null) kv.legendText.color = leg;
                    if (kv.actionText != null) kv.actionText.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                    if (kv.arrowImage != null) kv.arrowImage.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                }
            }

            foreach (var p in mouseParts.Values)
            {
                p.hovered = p.id == hoveredId;
                p.catLit = hoveredCategory == Category.Combat;
                bool hot = p.hovered || p.catLit || p.pressed;
                if (p.overlay != null) p.overlay.color = hot ? p.hotTint : p.idleTint;
                if (p.pillBg != null) p.pillBg.color = hot ? ColCombat : new Color(1f, .49f, .12f, .18f);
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

        static void SetBorder(KeyVisual kv, Color c)
        {
            if (kv.borderTop != null) kv.borderTop.color = c;
            if (kv.borderBot != null) kv.borderBot.color = c;
            if (kv.borderLeft != null) kv.borderLeft.color = c;
            if (kv.borderRight != null) kv.borderRight.color = c;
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
