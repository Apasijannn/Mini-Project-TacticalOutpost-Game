using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Ground Branch-inspired direct-read tactical Controls diagram paired with realistic
    /// 3D-shaded PBT mechanical keycaps and an ergonomic gaming mouse. Every binding is readable
    /// directly on its physical keycap or via clean leader lines, color-coded by category, with
    /// interactive hover/press inspection and category highlighting.
    /// </summary>
    internal sealed class ControlsDiagram : MonoBehaviour
    {
        enum Category { None, Move, Combat, Squad, System }

        sealed class KeySpec
        {
            public readonly string id;
            public readonly string legend;
            public readonly string action; // printed directly on keycap (or null if unbound/arrow)
            public readonly float units;
            public readonly Key inputKey;
            public readonly Category category;
            public readonly float arrowRot; // NaN = text action, else WASD arrow icon rotation
            public readonly bool homingBar;
            public readonly float fadeAlpha; // < 1 for softly faded unused right-edge ghost keys

            public KeySpec(string id, string legend, string action = null, float units = 1f, Key inputKey = Key.None,
                Category category = Category.None, float arrowRot = float.NaN, bool homingBar = false, float fadeAlpha = 1f)
            {
                this.id = id;
                this.legend = legend;
                this.action = action;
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

        // Category color palette cohesive with Tactical Outpost: BLACKOUT
        static readonly Color ColIdleText   = new Color(.44f, .51f, .59f, .82f);
        static readonly Color ColCombat     = new Color(1f, .52f, .16f, 1f);     // Signature Amber
        static readonly Color ColMove       = new Color(.84f, .91f, .97f, 1f);   // Crisp Steel-Ivory
        static readonly Color ColSquad      = new Color(.22f, .88f, 1f, 1f);     // VIPER Cyan
        static readonly Color ColSystem     = new Color(.68f, .76f, .85f, 1f);   // Clean Silver
        static readonly Color ColHotText    = new Color(1f, .98f, .94f, 1f);
        static readonly Color ColActionText = new Color(.94f, .96f, .98f, .96f);
        static readonly Color DeskBorder    = new Color(.22f, .28f, .35f, .45f);
        static readonly Color LeaderAmber   = new Color(1f, .54f, .18f, .62f);
        static readonly Color LeaderCyan    = new Color(.22f, .88f, 1f, .58f);

        static readonly Dictionary<string, DetailInfo> Details = new Dictionary<string, DetailInfo>
        {
            { "ESC",    new DetailInfo("ESC",          "PAUSE OPERATION  /  CLOSE ACTIVE MENU",                            "SYSTEM",           Category.System) },
            { "F8",     new DetailInfo("F8",           "TOGGLE ENEMY DEBUG SPAWNER OVERLAY",                               "SYSTEM",           Category.System) },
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

        Sprite sprChassis, sprIdle, sprCombat, sprMove, sprSquad, sprSystem, sprHover, sprArrow;
        Sprite sprMouseBase, sprMouseLmb, sprMouseRmb, sprMouseWheel;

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
            sprChassis    = LoadSprite("UI/Controls/KeyboardChassis");
            sprIdle       = LoadSprite("UI/Controls/KeycapIdle");
            sprCombat     = LoadSprite("UI/Controls/KeycapBound");
            sprMove       = LoadSprite("UI/Controls/KeycapMove");
            sprSquad      = LoadSprite("UI/Controls/KeycapSquad");
            sprSystem     = LoadSprite("UI/Controls/KeycapSystem");
            sprHover      = LoadSprite("UI/Controls/KeycapHover");
            sprArrow      = LoadSprite("UI/Controls/KeyArrow");
            sprMouseBase  = LoadSprite("UI/Controls/MouseBase");
            sprMouseLmb   = LoadSprite("UI/Controls/MouseLMB");
            sprMouseRmb   = LoadSprite("UI/Controls/MouseRMB");
            sprMouseWheel = LoadSprite("UI/Controls/MouseWheel");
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
            var cable = menu.Box("Keyboard cable", panel, 286, 184, 12, 16, new Color(.08f, .095f, .12f, .95f));
            menu.Box("Cable boot", cable.transform, -3, 9, 18, 8, new Color(.12f, .14f, .17f, 1f));

            // Machined anodized chassis plate (798 x 434)
            var chassisRect = menu.At("Keyboard chassis", panel, 40, 198, 798, 434);
            var chassisImg = chassisRect.gameObject.AddComponent<Image>();
            chassisImg.raycastTarget = false;
            if (sprChassis != null)
            {
                chassisImg.sprite = sprChassis;
                chassisImg.type = Image.Type.Sliced;
                chassisImg.color = Color.white;
            }
            else
            {
                chassisImg.color = new Color(.032f, .042f, .058f, .94f);
            }

            const float U = 62f;
            const float LeftPad = 16f;

            // Row 0: Function row (12.3u exact -> ESC, F1-F4, F5-F8, F9-F10)
            BuildKeyRow(menu, chassisRect, LeftPad, 16f, 54f, U, new[]
            {
                new KeySpec("ESC", "ESC", "PAUSE",    1f, Key.Escape, Category.System),
                KeySpec.Gap(0.5f),
                new KeySpec("F1",  "F1",  null,       1f, Key.F1),
                new KeySpec("F2",  "F2",  null,       1f, Key.F2),
                new KeySpec("F3",  "F3",  null,       1f, Key.F3),
                new KeySpec("F4",  "F4",  null,       1f, Key.F4),
                KeySpec.Gap(0.4f),
                new KeySpec("F5",  "F5",  null,       1f, Key.F5),
                new KeySpec("F6",  "F6",  null,       1f, Key.F6),
                new KeySpec("F7",  "F7",  null,       1f, Key.F7),
                new KeySpec("F8",  "F8",  "SPAWN",    1f, Key.F8,  Category.System),
                KeySpec.Gap(0.4f),
                new KeySpec("F9",  "F9",  null,       1f, Key.F9),
                new KeySpec("F10", "F10", "DIRECTOR", 1f, Key.F10, Category.System),
            });

            // Overhead group brackets inside the channel between F-row and Number row (y = 74..94)
            DrawGroupBracket(menu, chassisRect, LeftPad + 1f * U + 4f, LeftPad + 4f * U - 4f, 75f, "LOADOUT", ColCombat, LeaderAmber);
            DrawGroupBracket(menu, chassisRect, LeftPad + 4f * U + 4f, LeftPad + 7f * U - 4f, 75f, "SURVIVAL UPGRADES", ColSquad, LeaderCyan);

            // Row 1: Number row (1..3 Combat Loadout, 4..6 Survival Upgrades, rightmost ghost keys faded)
            BuildKeyRow(menu, chassisRect, LeftPad, 96f, 62f, U, new[]
            {
                new KeySpec("TILDE", "~", null,     1f, Key.Backquote),
                new KeySpec("1",     "1", "AK-47",  1f, Key.Digit1, Category.Combat),
                new KeySpec("2",     "2", "PISTOL", 1f, Key.Digit2, Category.Combat),
                new KeySpec("3",     "3", "FRAG",   1f, Key.Digit3, Category.Combat),
                new KeySpec("4",     "4", "SLOT 1", 1f, Key.Digit4, Category.Squad),
                new KeySpec("5",     "5", "SLOT 2", 1f, Key.Digit5, Category.Squad),
                new KeySpec("6",     "6", "SLOT 3", 1f, Key.Digit6, Category.Squad),
                new KeySpec("7",     "7", null,     1f, Key.Digit7),
                new KeySpec("8",     "8", null,     1f, Key.Digit8),
                new KeySpec("9",     "9", null,     1f, Key.Digit9, Category.None, float.NaN, false, 0.72f),
                new KeySpec("0",     "0", null,     1f, Key.Digit0, Category.None, float.NaN, false, 0.45f),
                new KeySpec("MINUS", "-", null,     1.3f, Key.Minus, Category.None, float.NaN, false, 0.24f),
            });

            // Row 2: QWERTY row
            BuildKeyRow(menu, chassisRect, LeftPad, 160f, 62f, U, new[]
            {
                new KeySpec("TAB",    "TAB", null,      1.5f, Key.Tab),
                new KeySpec("Q",      "Q",   "SWAP",    1f,   Key.Q, Category.Combat),
                new KeySpec("W",      "W",   null,      1f,   Key.W, Category.Move, arrowRot: 0f),
                new KeySpec("E",      "E",   "REPAIR",  1f,   Key.E, Category.Squad),
                new KeySpec("R",      "R",   "RELOAD",  1f,   Key.R, Category.Combat),
                new KeySpec("T",      "T",   "RELAY",   1f,   Key.T, Category.Squad),
                new KeySpec("Y",      "Y",   null,      1f,   Key.Y),
                new KeySpec("U",      "U",   null,      1f,   Key.U),
                new KeySpec("I",      "I",   "INSPECT", 1f,   Key.I, Category.Combat),
                new KeySpec("O",      "O",   null,      1f,   Key.O, Category.None, float.NaN, false, 0.65f),
                new KeySpec("P",      "P",   null,      1f,   Key.P, Category.None, float.NaN, false, 0.38f),
                new KeySpec("LBRACK", "[",   null,      0.8f, Key.LeftBracket, Category.None, float.NaN, false, 0.20f),
            });

            // Row 3: Home row (WASD arrows, F=Fuse, G/H/J/K=VIPER Squad Orders)
            BuildKeyRow(menu, chassisRect, LeftPad, 224f, 62f, U, new[]
            {
                new KeySpec("CAPS", "CAPS", null, 1.75f, Key.CapsLock),
                new KeySpec("A",    "A",    null, 1f,    Key.A, Category.Move, arrowRot: 90f),
                new KeySpec("S",    "S",    null, 1f,    Key.S, Category.Move, arrowRot: 180f),
                new KeySpec("D",    "D",    null, 1f,    Key.D, Category.Move, arrowRot: -90f),
                new KeySpec("F",    "F",    "FUSE", 1f,  Key.F, Category.Squad, float.NaN, homingBar: true),
                new KeySpec("G",    "G",    "<size=7.5><color=#68E8FF>VIPER</color></size>\nHOLD",   1f, Key.G, Category.Squad),
                new KeySpec("H",    "H",    "<size=7.5><color=#68E8FF>VIPER</color></size>\nREPAIR", 1f, Key.H, Category.Squad),
                new KeySpec("J",    "J",    "<size=7.5><color=#68E8FF>VIPER</color></size>\nAUTO",   1f, Key.J, Category.Squad, float.NaN, homingBar: true),
                new KeySpec("K",    "K",    "<size=7.5><color=#68E8FF>VIPER</color></size>\nFOLLOW", 1f, Key.K, Category.Squad),
                new KeySpec("L",    "L",    null, 1f,    Key.L, Category.None, float.NaN, false, 0.45f),
                new KeySpec("SEMI", ";",    null, 0.55f, Key.Semicolon, Category.None, float.NaN, false, 0.22f),
            });

            // Row 4: Shift row
            BuildKeyRow(menu, chassisRect, LeftPad, 288f, 62f, U, new[]
            {
                new KeySpec("LSHIFT", "SHIFT", "SPRINT",  2.25f, Key.LeftShift, Category.Move),
                new KeySpec("Z",      "Z",     null,      1f,    Key.Z),
                new KeySpec("X",      "X",     "EXTRACT", 1f,    Key.X, Category.Squad),
                new KeySpec("C",      "C",     "CROUCH",  1f,    Key.C, Category.Move),
                new KeySpec("V",      "V",     "REVIVE",  1f,    Key.V, Category.Squad),
                new KeySpec("B",      "B",     null,      1f,    Key.B),
                new KeySpec("N",      "N",     null,      1f,    Key.N),
                new KeySpec("M",      "M",     "MAP",     1f,    Key.M, Category.System),
                new KeySpec("COMMA",  ",",     null,      1f,    Key.Comma, Category.None, float.NaN, false, 0.65f),
                new KeySpec("PERIOD", ".",     null,      1f,    Key.Period, Category.None, float.NaN, false, 0.38f),
                new KeySpec("SLASH",  "/",     null,      1.05f, Key.Slash, Category.None, float.NaN, false, 0.20f),
            });

            // Row 5: Bottom modifier row
            BuildKeyRow(menu, chassisRect, LeftPad, 352f, 62f, U, new[]
            {
                new KeySpec("LCTRL", "CTRL",  "CROUCH", 1.35f, Key.LeftCtrl, Category.Move),
                new KeySpec("WIN",   "WIN",   null,     1.2f,  Key.LeftMeta),
                new KeySpec("LALT",  "ALT",   null,     1.2f,  Key.LeftAlt),
                new KeySpec("SPACE", "SPACE", "JUMP",   6.0f,  Key.Space, Category.Move),
                new KeySpec("RALT",  "ALT",   null,     1.25f, Key.RightAlt, Category.None, float.NaN, false, 0.48f),
                new KeySpec("FN",    "FN",    null,     1.3f,  Key.None, Category.None, float.NaN, false, 0.22f),
            });
        }

        static void DrawGroupBracket(GameMenu menu, Transform parent, float x1, float x2, float y, string title, Color textColor, Color lineColor)
        {
            float w = x2 - x1;
            menu.Label("Bracket " + title, parent, title, x1, y - 4f, w, 15f, 10.5f, textColor, menu.monoFont, TextAlignmentOptions.Center);
            // Crisp U-shaped bracket line sitting right above the keycaps
            menu.Box("BracketH", parent, x1, y + 12f, w, 1.5f, lineColor);
            menu.Box("BracketL", parent, x1, y + 12f, 1.5f, 6f, lineColor);
            menu.Box("BracketR", parent, x2 - 1.5f, y + 12f, 1.5f, 6f, lineColor);
        }

        void BuildKeyRow(GameMenu menu, Transform parent, float startX, float y, float height, float unitPx, KeySpec[] specs)
        {
            float x = startX;
            const float Pad = 5.5f;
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
                    img.raycastTarget = spec.fadeAlpha >= 0.6f;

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

                    // Top-left physical keycap legend (authentic double-shot keycap layout!)
                    float legFs = spec.legend.Length >= 4 ? 9.5f : spec.legend.Length == 3 ? 10f : 12f;
                    var legCol = bound ? accent : ColIdleText;
                    legCol.a *= spec.fadeAlpha;
                    var legLbl = menu.Label("Legend", keyRect, spec.legend, Pad + 7f, Pad + 4f, cellW - 12f, 18f,
                        legFs, legCol, menu.monoFont, TextAlignmentOptions.TopLeft);
                    kv.legendText = legLbl;

                    // Direct action indicator inside the keycap dish (arrow icon for WASD, action text for all other bound keys)
                    if (!float.IsNaN(spec.arrowRot) && sprArrow != null)
                    {
                        var iconRect = menu.At("Arrow", keyRect, 0, 0, 15f, 15f);
                        iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
                        iconRect.anchoredPosition = new Vector2(0f, -3f);
                        iconRect.localRotation = Quaternion.Euler(0f, 0f, spec.arrowRot);
                        var arrowImg = iconRect.gameObject.AddComponent<Image>();
                        arrowImg.sprite = sprArrow;
                        arrowImg.color = ColActionText;
                        arrowImg.raycastTarget = false;
                        kv.arrowImage = arrowImg;
                    }
                    else if (!string.IsNullOrEmpty(spec.action))
                    {
                        bool twoLines = spec.action.Contains("\n");
                        bool wideKey = spec.units >= 1.3f;
                        float actFs = spec.id == "SPACE" ? 13f : wideKey ? 11.5f : spec.action.Length >= 8 ? 8.2f : twoLines ? 9.2f : 9.6f;
                        float actTop = twoLines ? Pad + 18f : (height < 58f ? Pad + 19f : Pad + 22f);
                        float actH = twoLines ? height - 22f : height - 26f;
                        var actLbl = menu.Label("Action", keyRect, spec.action, Pad + 3f, actTop, cellW - 6f, actH,
                            actFs, ColActionText, menu.monoFont, TextAlignmentOptions.Center);
                        actLbl.lineSpacing = -8f;
                        actLbl.richText = true;
                        kv.actionText = actLbl;
                    }

                    if (spec.homingBar)
                    {
                        var bar = menu.Box("Homing", keyRect, Pad + cellW * 0.5f - 5f, Pad + height - 11f, 10f, 1.8f,
                            new Color(accent.r, accent.g, accent.b, .55f));
                        kv.homingBar = bar;
                    }
                    else if (spec.id == "SPACE")
                    {
                        var bar = menu.Box("SpaceBar", keyRect, Pad + cellW * 0.5f - 28f, Pad + height - 11f, 56f, 2f,
                            new Color(accent.r, accent.g, accent.b, .48f));
                        kv.homingBar = bar;
                    }

                    if (spec.fadeAlpha >= 0.6f)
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
            // Dark tactical mouse-mat zone aligned top & bottom with the keyboard (332 x 434)
            var padRect = menu.At("Mouse desk pad", panel, 852, 198, 332, 434);
            var padBg = padRect.gameObject.AddComponent<Image>();
            padBg.color = new Color(.024f, .034f, .050f, .86f);
            padBg.raycastTarget = false;

            menu.Box("PadTop",   padRect, 0,   0,   332, 1,   DeskBorder);
            menu.Box("PadBot",   padRect, 0,   433, 332, 1,   DeskBorder);
            menu.Box("PadLeft",  padRect, 0,   0,   1,   434, DeskBorder);
            menu.Box("PadRight", padRect, 331, 0,   1,   434, DeskBorder);
            HudStyle.Corners(padRect, new Color(1f, .52f, .16f, .42f), 11f);

            // Layered 3D-shaded ergonomic gaming mouse (204 x 306) centered cleanly in lower section
            var mouseRect = menu.At("Gaming mouse", padRect, 64, 118, 204, 306);
            MakeOverlay(mouseRect, "MouseBase",  sprMouseBase,  Color.white);
            var lmbImg   = MakeOverlay(mouseRect, "MouseLMB",   sprMouseLmb,   new Color(1f, 1f, 1f, 0.34f));
            var rmbImg   = MakeOverlay(mouseRect, "MouseRMB",   sprMouseRmb,   new Color(1f, 1f, 1f, 0.34f));
            var wheelImg = MakeOverlay(mouseRect, "MouseWheel", sprMouseWheel, new Color(1f, 1f, 1f, 0.92f));

            // ------------------------------------------------------------
            // NON-CROSSING STEPPED LEADER-LINE CALLOUTS (Ground Branch clarity!)
            // ------------------------------------------------------------
            // 1. LMB callout (top-left) -> drops left of mouse shoulder, steps right onto LMB paddle
            var lmbPill = menu.Box("LMB pill", padRect, 14, 16, 40, 20, new Color(.24f, .12f, .04f, .95f));
            menu.Box("LMB pill edge", lmbPill.transform, 0, 18, 40, 2, ColCombat);
            var lmbPillTxt = menu.Label("LMB pill txt", lmbPill.transform, "LMB", 0, 0, 40, 19, 11.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("LMB title", padRect, "FIRE / THROW", 60, 16, 108, 20, 12.5f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            menu.Label("LMB sub",   padRect, "Hold to aim frag", 14, 39, 148, 18, 11f, GameMenu.Muted, menu.bodyFont, TextAlignmentOptions.MidlineLeft);
            // Stepped leader line: down at x=34 (y=60..226), right to LMB dot at (128, 226)
            menu.Box("LMB line V", padRect, 34, 60, 1.5f, 167, LeaderAmber);
            menu.Box("LMB line H", padRect, 34, 226, 94, 1.5f, LeaderAmber);
            menu.Box("LMB dot",    padRect, 125, 223, 6, 6, ColCombat);

            // 2. RMB callout (top-right) -> drops right of mouse shoulder, steps left onto RMB paddle
            var rmbPill = menu.Box("RMB pill", padRect, 278, 16, 40, 20, new Color(.24f, .12f, .04f, .95f));
            menu.Box("RMB pill edge", rmbPill.transform, 0, 18, 40, 2, ColCombat);
            var rmbPillTxt = menu.Label("RMB pill txt", rmbPill.transform, "RMB", 0, 0, 40, 19, 11.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Label("RMB title", padRect, "AIM / CANCEL", 168, 16, 104, 20, 12.5f, ColActionText, menu.monoFont, TextAlignmentOptions.MidlineRight);
            menu.Label("RMB sub",   padRect, "ADS / cancel frag", 170, 39, 148, 18, 11f, GameMenu.Muted, menu.bodyFont, TextAlignmentOptions.MidlineRight);
            // Stepped leader line: down at x=297 (y=60..226), left to RMB dot at (204, 226)
            menu.Box("RMB line V", padRect, 297, 60, 1.5f, 167, LeaderAmber);
            menu.Box("RMB line H", padRect, 204, 226, 94, 1.5f, LeaderAmber);
            menu.Box("RMB dot",    padRect, 201, 223, 6, 6, ColCombat);

            // 3. SCROLL WHEEL callout (center-upper) -> straight vertical leader straight into wheel
            var whlPill = menu.Box("Scroll pill", padRect, 76, 80, 180, 24, new Color(.14f, .09f, .05f, .94f));
            menu.Box("Scroll edge", whlPill.transform, 0, 22, 180, 2, ColCombat);
            var whlPillTxt = menu.Label("Scroll txt", whlPill.transform, "SCROLL  /  SWAP SLOT", 0, 0, 180, 23, 11.5f, ColCombat, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("Scroll line V", padRect, 165.5f, 104, 1.5f, 104, LeaderAmber);
            menu.Box("Scroll dot",    padRect, 163f, 205, 6, 6, ColCombat);

            // Bottom subtle sensor caption well below the mouse tail
            menu.Label("Mouse caption", padRect, "MOUSE MOVE   /   LOOK & AIM", 12, 398, 308, 22, 12f,
                new Color(.68f, .75f, .82f, .90f), menu.monoFont, TextAlignmentOptions.Center);

            RegisterMousePart("LMB",   lmbImg,   lmbPill, lmbPillTxt, 0.34f, 0.90f, menu, mouseRect, 42, 68, 50, 82);
            RegisterMousePart("RMB",   rmbImg,   rmbPill, rmbPillTxt, 0.34f, 0.90f, menu, mouseRect, 112, 68, 50, 82);
            RegisterMousePart("WHEEL", wheelImg, whlPill, whlPillTxt, 0.90f, 1.00f, menu, mouseRect, 90, 84, 24, 56);

            AttachHover(lmbPill.gameObject, "LMB");
            AttachHover(rmbPill.gameObject, "RMB");
            AttachHover(whlPill.gameObject, "WHEEL");
        }

        void BuildCategoryStrip(GameMenu menu, RectTransform panel)
        {
            // Clean single horizontal category color key (hover any category to spotlight its keys!)
            float x = 40f;
            const float y = 656f;
            x = AddCategoryChip(menu, panel, x, y, "MOVEMENT",         ColMove,   Category.Move);
            x = AddCategoryChip(menu, panel, x, y, "COMBAT / LOADOUT", ColCombat, Category.Combat);
            x = AddCategoryChip(menu, panel, x, y, "SURVIVAL / VIPER", ColSquad,  Category.Squad);
            AddCategoryChip(menu, panel, x, y, "SYSTEM",           ColSystem, Category.System);

            menu.Label("Arrow note", panel, "ARROW KEYS ALSO MOVE", 852, y, 332, 26, 12.5f,
                new Color(.62f, .69f, .77f, .82f), menu.monoFont, TextAlignmentOptions.MidlineRight);
        }

        float AddCategoryChip(GameMenu menu, Transform parent, float x, float y, string label, Color color, Category cat)
        {
            float w = 34f + label.Length * 9.2f;
            var hit = menu.Box("Cat " + label, parent, x, y, w, 26, new Color(color.r, color.g, color.b, 0f));
            hit.raycastTarget = true;
            var dot = menu.Box("Dot", hit.transform, 4, 8, 10, 10, color);
            if (cat == Category.Combat || cat == Category.Squad) HudStyle.Glow(dot.transform, 0.55f);
            menu.Label("Lbl", hit.transform, label, 22, 0, w - 22, 26, 13f,
                new Color(.82f, .87f, .92f, .92f), menu.monoFont, TextAlignmentOptions.MidlineLeft);

            var relay = hit.gameObject.AddComponent<HoverRelay>();
            relay.onEnter = () =>
            {
                hit.color = new Color(color.r, color.g, color.b, .10f);
                hoveredCategory = cat;
                RefreshAllVisuals();
            };
            relay.onExit = () =>
            {
                hit.color = new Color(color.r, color.g, color.b, 0f);
                if (hoveredCategory == cat) { hoveredCategory = Category.None; RefreshAllVisuals(); }
            };
            return x + w + 22f;
        }

        void BuildDetailBar(GameMenu menu, RectTransform panel)
        {
            // Dynamic detail strip shown only while hovering or pressing a key/mouse button
            var bar = menu.Box("Detail bar", panel, 40, 706, 1144, 44, new Color(.035f, .048f, .068f, .95f)).rectTransform;
            detailBarRoot = bar.gameObject;
            detailAccent = menu.Box("Accent", bar, 0, 0, 4, 44, ColCombat);
            menu.Box("Top", bar, 0, 0, 1144, 1, new Color(.28f, .35f, .43f, .42f));
            menu.Box("Bot", bar, 0, 43, 1144, 1, new Color(.28f, .35f, .43f, .42f));

            detailBadgeBg = menu.Box("Badge", bar, 18, 9, 148, 26, ColCombat);
            detailBadgeText = menu.Label("Badge txt", detailBadgeBg.transform, "", 0, 0, 148, 26, 14f,
                GameMenu.Ink, menu.monoFont, TextAlignmentOptions.Center);
            detailDescText = menu.Label("Desc", bar, "", 182, 0, 754, 44, 15.5f,
                GameMenu.Paper, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            detailCatText = menu.Label("Cat", bar, "", 944, 0, 182, 44, 13f,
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

                float alpha = dimmed ? kv.baseAlpha * 0.38f : kv.baseAlpha;
                if (kv.capImage != null)
                {
                    kv.capImage.sprite = hot ? sprHover : SpriteForCategory(kv.category);
                    kv.capImage.color = new Color(1f, 1f, 1f, alpha);
                }

                Color accent = hot ? ColHotText : ColorForCategory(kv.category);
                accent.a *= alpha;
                if (kv.legendText != null) kv.legendText.color = accent;
                if (kv.actionText != null) kv.actionText.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                if (kv.arrowImage != null) kv.arrowImage.color = new Color(ColActionText.r, ColActionText.g, ColActionText.b, alpha);
                if (kv.homingBar != null) kv.homingBar.color = new Color(accent.r, accent.g, accent.b, 0.55f * alpha);

                float dip = kv.pressed ? 2.2f : kv.hovered ? 1.1f : 0f;
                kv.rect.anchoredPosition = kv.restPos + new Vector2(0f, -dip);
            }

            foreach (var p in mouseParts.Values)
            {
                p.hovered = p.id == hoveredId;
                p.catLit = hoveredCategory == Category.Combat;
                bool hot = p.hovered || p.catLit || p.pressed;
                if (p.overlay != null) p.overlay.color = new Color(1f, 1f, 1f, hot ? p.activeAlpha : p.idleAlpha);
                if (p.pillBg != null) p.pillBg.color = hot ? ColCombat : (p.id == "WHEEL" ? new Color(.14f, .09f, .05f, .94f) : new Color(.24f, .12f, .04f, .95f));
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
