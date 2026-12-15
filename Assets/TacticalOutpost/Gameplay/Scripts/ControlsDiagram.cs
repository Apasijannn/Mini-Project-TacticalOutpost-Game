using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Realistic interactive TKL-87 mechanical keyboard and ergonomic gaming mouse diagram
    /// for the Controls page. Supports hover inspection, bidirectional binding-row highlighting,
    /// and live physical keyboard/mouse input preview.
    /// </summary>
    internal sealed class ControlsDiagram : MonoBehaviour
    {
        sealed class KeySpec
        {
            public readonly string id;
            public readonly string label;
            public readonly float units;
            public readonly bool gap;
            public readonly Key inputKey;
            public readonly float arrowRot; // NaN = text legend, else arrow icon Z rotation
            public readonly bool homingBar;

            public KeySpec(string id, string label, float units = 1f, Key inputKey = Key.None, float arrowRot = float.NaN, bool homingBar = false)
            {
                this.id = id;
                this.label = label;
                this.units = units;
                this.inputKey = inputKey;
                this.arrowRot = arrowRot;
                this.homingBar = homingBar;
            }

            public static KeySpec Gap(float units) => new KeySpec(null, null, units) { };
            public bool IsGap => id == null;
        }

        readonly struct BindingInfo
        {
            public readonly string badge;
            public readonly string description;
            public readonly string category;
            public BindingInfo(string badge, string description, string category)
            {
                this.badge = badge;
                this.description = description;
                this.category = category;
            }
        }

        sealed class KeyVisual
        {
            public string id;
            public Key inputKey;
            public bool bound;
            public RectTransform rect;
            public Vector2 restPos;
            public Image capImage;
            public TMP_Text labelText;
            public Image arrowImage;
            public Image homingBar;
            public bool hovered;
            public bool rowLit;
            public bool pressed;
        }

        sealed class MousePart
        {
            public string id;
            public Image overlay;
            public Image badgeBg;
            public TMP_Text badgeText;
            public float idleAlpha;
            public float activeAlpha;
            public bool hovered;
            public bool rowLit;
            public bool pressed;
        }

        sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public System.Action onEnter;
            public System.Action onExit;
            public void OnPointerEnter(PointerEventData e) => onEnter?.Invoke();
            public void OnPointerExit(PointerEventData e) => onExit?.Invoke();
        }

        static readonly Color KeyTextIdle = new Color(.48f, .54f, .62f, .88f);
        static readonly Color KeyTextBound = new Color(1f, .68f, .36f, 1f);
        static readonly Color KeyTextHot = new Color(1f, .97f, .92f, 1f);
        static readonly Color DeckTint = new Color(.032f, .042f, .058f, .94f);
        static readonly Color DeskBorder = new Color(.22f, .28f, .35f, .45f);
        static readonly Color LeaderLine = new Color(1f, .58f, .22f, .55f);

        static readonly Dictionary<string, BindingInfo> Bindings = new Dictionary<string, BindingInfo>
        {
            { "ESC",    new BindingInfo("ESC",          "PAUSE GAME  /  CLOSE ACTIVE MENU",                         "SYSTEM") },
            { "F8",     new BindingInfo("F8",           "TOGGLE ENEMY DEBUG SPAWNER OVERLAY",                       "DEBUG") },
            { "F10",    new BindingInfo("F10",          "TOGGLE AI DIRECTOR & DDA TELEMETRY PANEL",                 "SYSTEM") },
            { "1",      new BindingInfo("1",            "EQUIP AK-47 ASSAULT RIFLE  (PRIMARY)",                     "LOADOUT") },
            { "2",      new BindingInfo("2",            "EQUIP M1911 SIDEARM  (SECONDARY)",                         "LOADOUT") },
            { "3",      new BindingInfo("3",            "EQUIP MK2 FRAG GRENADE  /  HOLD LMB AIM, RMB CANCEL",      "LOADOUT") },
            { "4",      new BindingInfo("4",            "SURVIVAL UPGRADE  /  ARMORY SLOT 1",                       "SURVIVAL") },
            { "5",      new BindingInfo("5",            "SURVIVAL UPGRADE  /  ARMORY SLOT 2",                       "SURVIVAL") },
            { "6",      new BindingInfo("6",            "SURVIVAL UPGRADE  /  ARMORY SLOT 3",                       "SURVIVAL") },
            { "Q",      new BindingInfo("Q",            "QUICK-SWAP LAST WEAPON  /  RETURN FROM GRENADE",           "LOADOUT") },
            { "W",      new BindingInfo("W",            "MOVE FORWARD",                                             "MOVEMENT") },
            { "A",      new BindingInfo("A",            "STRAFE LEFT",                                              "MOVEMENT") },
            { "S",      new BindingInfo("S",            "MOVE BACKWARD",                                            "MOVEMENT") },
            { "D",      new BindingInfo("D",            "STRAFE RIGHT",                                             "MOVEMENT") },
            { "UP",     new BindingInfo("UP ARROW",     "MOVE FORWARD",                                             "MOVEMENT") },
            { "DOWN",   new BindingInfo("DOWN ARROW",   "MOVE BACKWARD",                                            "MOVEMENT") },
            { "LEFT",   new BindingInfo("LEFT ARROW",   "STRAFE LEFT",                                              "MOVEMENT") },
            { "RIGHT",  new BindingInfo("RIGHT ARROW",  "STRAFE RIGHT",                                             "MOVEMENT") },
            { "LSHIFT", new BindingInfo("L-SHIFT",      "SPRINT FORWARD  (TACTICAL RUN)",                           "MOVEMENT") },
            { "LCTRL",  new BindingInfo("L-CTRL",       "CROUCH  /  STEADY STANCE",                                 "MOVEMENT") },
            { "C",      new BindingInfo("C",            "CROUCH  (ALTERNATE)",                                      "MOVEMENT") },
            { "SPACE",  new BindingInfo("SPACE",        "JUMP  /  VAULT LOW OBSTACLES",                             "MOVEMENT") },
            { "R",      new BindingInfo("R",            "RELOAD EQUIPPED FIREARM",                                  "COMBAT") },
            { "I",      new BindingInfo("I",            "INSPECT EQUIPPED WEAPON",                                  "COMBAT") },
            { "E",      new BindingInfo("E",            "REPAIR POWER GENERATOR  /  INTERACT",                      "SURVIVAL") },
            { "F",      new BindingInfo("F",            "ARM LANE FUSE DEFENSE  (SURVIVAL)",                        "SURVIVAL") },
            { "G",      new BindingInfo("G",            "VIPER ORDER: HOLD DEFENSIVE POSITION",                     "VIPER SQUAD") },
            { "H",      new BindingInfo("H",            "VIPER ORDER: REPAIR GENERATOR",                            "VIPER SQUAD") },
            { "J",      new BindingInfo("J",            "VIPER ORDER: AUTONOMOUS UTILITY AI",                       "VIPER SQUAD") },
            { "K",      new BindingInfo("K",            "VIPER ORDER: FOLLOW OPERATOR",                             "VIPER SQUAD") },
            { "V",      new BindingInfo("V",            "REVIVE DOWNED ALLY VIPER",                                 "VIPER SQUAD") },
            { "T",      new BindingInfo("T",            "ACTIVATE TACTICAL SIGNAL RELAY",                           "SURVIVAL") },
            { "X",      new BindingInfo("X",            "CONFIRM EXTRACTION AT LANDING ZONE",                       "SURVIVAL") },
            { "M",      new BindingInfo("M",            "EXPAND / COLLAPSE TACTICAL MINIMAP",                       "TACTICAL") },
            { "LMB",    new BindingInfo("LMB",          "FIRE WEAPON  /  HOLD TO AIM GRENADE, RELEASE TO THROW",    "COMBAT") },
            { "RMB",    new BindingInfo("RMB",          "AIM DOWN SIGHTS (ADS)  /  CANCEL GRENADE THROW",           "COMBAT") },
            { "WHEEL",  new BindingInfo("SCROLL WHEEL", "CYCLE PRIMARY, SIDEARM & MK2 FRAG GRENADE",                "LOADOUT") },
        };

        Sprite sprChassis, sprIdle, sprBound, sprHover, sprArrow;
        Sprite sprMouseBase, sprMouseLmb, sprMouseRmb, sprMouseWheel;

        readonly Dictionary<string, KeyVisual> keysById = new Dictionary<string, KeyVisual>();
        readonly List<KeyVisual> allKeys = new List<KeyVisual>();
        readonly Dictionary<string, MousePart> mouseParts = new Dictionary<string, MousePart>();

        Image inspectorBadgeBg;
        TMP_Text inspectorBadgeText;
        TMP_Text inspectorDescText;
        TMP_Text inspectorCatText;
        GameObject inspectorDefaultGroup;
        GameObject inspectorActiveGroup;

        string hoveredId;
        string[] hoveredRowIds;
        string hoveredRowBadge;
        string hoveredRowDesc;
        string hoveredRowCat;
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
            sprBound      = LoadSprite("UI/Controls/KeycapBound");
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
            BuildInspectorBar(menu, panel);
            BuildBindingList(menu, panel);
            ShowDefaultInspector();
        }

        void BuildKeyboard(GameMenu menu, RectTransform panel)
        {
            // Subtle braided USB cable stub exiting top-center of keyboard chassis
            var cable = menu.Box("Keyboard cable", panel, 464, 180, 12, 18, new Color(.08f, .095f, .12f, .95f));
            menu.Box("Cable boot", cable.transform, -3, 10, 18, 8, new Color(.12f, .14f, .17f, 1f));

            // Machined anodized TKL-87 chassis frame (860 x 310)
            var chassisRect = menu.At("Keyboard chassis", panel, 40, 196, 860, 310);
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
                chassisImg.color = DeckTint;
            }

            const float U = 45f;
            const float LeftPad = 16f;
            const float TklX = LeftPad + 15f * U + 18f; // 16 + 675 + 18 = 709

            // Row 0: Function row (15.0u exact) + TKL Print/Scroll/Pause (3.0u)
            BuildKeyRow(menu, chassisRect, LeftPad, 18f, 38f, U, new[]
            {
                new KeySpec("ESC", "ESC", 1f, Key.Escape),
                KeySpec.Gap(1f),
                new KeySpec("F1",  "F1",  1f, Key.F1),
                new KeySpec("F2",  "F2",  1f, Key.F2),
                new KeySpec("F3",  "F3",  1f, Key.F3),
                new KeySpec("F4",  "F4",  1f, Key.F4),
                KeySpec.Gap(0.5f),
                new KeySpec("F5",  "F5",  1f, Key.F5),
                new KeySpec("F6",  "F6",  1f, Key.F6),
                new KeySpec("F7",  "F7",  1f, Key.F7),
                new KeySpec("F8",  "F8",  1f, Key.F8),
                KeySpec.Gap(0.5f),
                new KeySpec("F9",  "F9",  1f, Key.F9),
                new KeySpec("F10", "F10", 1f, Key.F10),
                new KeySpec("F11", "F11", 1f, Key.F11),
                new KeySpec("F12", "F12", 1f, Key.F12),
            });
            BuildKeyRow(menu, chassisRect, TklX, 18f, 38f, U, new[]
            {
                new KeySpec("PRT", "PRT", 1f, Key.PrintScreen),
                new KeySpec("SCR", "SCR", 1f, Key.ScrollLock),
                new KeySpec("PAU", "PAU", 1f, Key.Pause),
            });

            // Row 1: Number row (15.0u) + Nav top (3.0u)
            BuildKeyRow(menu, chassisRect, LeftPad, 68f, 44f, U, new[]
            {
                new KeySpec("TILDE", "~",    1f, Key.Backquote),
                new KeySpec("1",     "1",    1f, Key.Digit1),
                new KeySpec("2",     "2",    1f, Key.Digit2),
                new KeySpec("3",     "3",    1f, Key.Digit3),
                new KeySpec("4",     "4",    1f, Key.Digit4),
                new KeySpec("5",     "5",    1f, Key.Digit5),
                new KeySpec("6",     "6",    1f, Key.Digit6),
                new KeySpec("7",     "7",    1f, Key.Digit7),
                new KeySpec("8",     "8",    1f, Key.Digit8),
                new KeySpec("9",     "9",    1f, Key.Digit9),
                new KeySpec("0",     "0",    1f, Key.Digit0),
                new KeySpec("MINUS", "-",    1f, Key.Minus),
                new KeySpec("EQ",    "=",    1f, Key.Equals),
                new KeySpec("BKSP",  "BKSP", 2f, Key.Backspace),
            });
            BuildKeyRow(menu, chassisRect, TklX, 68f, 44f, U, new[]
            {
                new KeySpec("INS",  "INS", 1f, Key.Insert),
                new KeySpec("HOME", "HOM", 1f, Key.Home),
                new KeySpec("PGUP", "PGU", 1f, Key.PageUp),
            });

            // Row 2: QWERTY row (15.0u) + Nav bottom (3.0u)
            BuildKeyRow(menu, chassisRect, LeftPad, 113f, 44f, U, new[]
            {
                new KeySpec("TAB",    "TAB", 1.5f, Key.Tab),
                new KeySpec("Q",      "Q",   1f,   Key.Q),
                new KeySpec("W",      "W",   1f,   Key.W),
                new KeySpec("E",      "E",   1f,   Key.E),
                new KeySpec("R",      "R",   1f,   Key.R),
                new KeySpec("T",      "T",   1f,   Key.T),
                new KeySpec("Y",      "Y",   1f,   Key.Y),
                new KeySpec("U",      "U",   1f,   Key.U),
                new KeySpec("I",      "I",   1f,   Key.I),
                new KeySpec("O",      "O",   1f,   Key.O),
                new KeySpec("P",      "P",   1f,   Key.P),
                new KeySpec("LBRACK", "[",   1f,   Key.LeftBracket),
                new KeySpec("RBRACK", "]",   1f,   Key.RightBracket),
                new KeySpec("BSLASH", "\\",  1.5f, Key.Backslash),
            });
            BuildKeyRow(menu, chassisRect, TklX, 113f, 44f, U, new[]
            {
                new KeySpec("DEL",  "DEL", 1f, Key.Delete),
                new KeySpec("END",  "END", 1f, Key.End),
                new KeySpec("PGDN", "PGD", 1f, Key.PageDown),
            });

            // Row 3: Home row (15.0u) + TKL Status LEDs & laser-etched hardware badge
            BuildKeyRow(menu, chassisRect, LeftPad, 158f, 44f, U, new[]
            {
                new KeySpec("CAPS",  "CAPS",  1.75f, Key.CapsLock),
                new KeySpec("A",     "A",     1f,    Key.A),
                new KeySpec("S",     "S",     1f,    Key.S),
                new KeySpec("D",     "D",     1f,    Key.D),
                new KeySpec("F",     "F",     1f,    Key.F, float.NaN, homingBar: true),
                new KeySpec("G",     "G",     1f,    Key.G),
                new KeySpec("H",     "H",     1f,    Key.H),
                new KeySpec("J",     "J",     1f,    Key.J, float.NaN, homingBar: true),
                new KeySpec("K",     "K",     1f,    Key.K),
                new KeySpec("L",     "L",     1f,    Key.L),
                new KeySpec("SEMI",  ";",     1f,    Key.Semicolon),
                new KeySpec("QUOTE", "'",     1f,    Key.Quote),
                new KeySpec("ENTER", "ENTER", 2.25f, Key.Enter),
            });
            BuildTklStatusPlate(menu, chassisRect, TklX, 165f, 3f * U);

            // Row 4: Shift row (15.0u) + Up Arrow
            BuildKeyRow(menu, chassisRect, LeftPad, 203f, 44f, U, new[]
            {
                new KeySpec("LSHIFT", "SHIFT", 2.25f, Key.LeftShift),
                new KeySpec("Z",      "Z",     1f,    Key.Z),
                new KeySpec("X",      "X",     1f,    Key.X),
                new KeySpec("C",      "C",     1f,    Key.C),
                new KeySpec("V",      "V",     1f,    Key.V),
                new KeySpec("B",      "B",     1f,    Key.B),
                new KeySpec("N",      "N",     1f,    Key.N),
                new KeySpec("M",      "M",     1f,    Key.M),
                new KeySpec("COMMA",  ",",     1f,    Key.Comma),
                new KeySpec("PERIOD", ".",     1f,    Key.Period),
                new KeySpec("SLASH",  "/",     1f,    Key.Slash),
                new KeySpec("RSHIFT", "SHIFT", 2.75f, Key.RightShift),
            });
            BuildKeyRow(menu, chassisRect, TklX, 203f, 44f, U, new[]
            {
                KeySpec.Gap(1f),
                new KeySpec("UP", "UP", 1f, Key.UpArrow, arrowRot: 0f),
                KeySpec.Gap(1f),
            });

            // Row 5: Bottom modifier row (15.0u) + Left / Down / Right Arrows
            BuildKeyRow(menu, chassisRect, LeftPad, 248f, 44f, U, new[]
            {
                new KeySpec("LCTRL", "CTRL",  1.25f, Key.LeftCtrl),
                new KeySpec("WIN",   "WIN",   1.25f, Key.LeftMeta),
                new KeySpec("LALT",  "ALT",   1.25f, Key.LeftAlt),
                new KeySpec("SPACE", "SPACE", 6.25f, Key.Space),
                new KeySpec("RALT",  "ALT",   1.25f, Key.RightAlt),
                new KeySpec("FN",    "FN",    1.25f, Key.None),
                new KeySpec("MENU",  "MENU",  1.25f, Key.ContextMenu),
                new KeySpec("RCTRL", "CTRL",  1.25f, Key.RightCtrl),
            });
            BuildKeyRow(menu, chassisRect, TklX, 248f, 44f, U, new[]
            {
                new KeySpec("LEFT",  "LEFT",  1f, Key.LeftArrow,  arrowRot: 90f),
                new KeySpec("DOWN",  "DOWN",  1f, Key.DownArrow,  arrowRot: 180f),
                new KeySpec("RIGHT", "RIGHT", 1f, Key.RightArrow, arrowRot: -90f),
            });
        }

        void BuildTklStatusPlate(GameMenu menu, Transform parent, float x, float y, float width)
        {
            // Three hardware indicator LEDs (CAPS, SCRL, GAME MODE) + subtle model stencil
            string[] leds = { "CAP", "SCR", "TAC" };
            for (int i = 0; i < leds.Length; i++)
            {
                float lx = x + 18f + i * 38f;
                bool lit = i == 2; // Tactical Mode LED glowing amber
                var ledColor = lit ? GameMenu.Signal : new Color(.16f, .20f, .26f, .9f);
                var pill = menu.Box("LED " + leds[i], parent, lx, y + 4f, 18f, 4f, ledColor);
                if (lit) HudStyle.Glow(pill.transform, 0.7f);
                menu.Label("LEDLbl " + leds[i], parent, leds[i], lx - 6f, y + 10f, 30f, 14f, 9f,
                    new Color(.42f, .49f, .57f, .78f), menu.monoFont, TextAlignmentOptions.Center);
            }
            menu.Label("ModelStamp", parent, "BLACKOUT // TKL-87", x, y + 23f, width, 14f, 9.5f,
                new Color(.34f, .41f, .49f, .62f), menu.monoFont, TextAlignmentOptions.Center);
        }

        void BuildKeyRow(GameMenu menu, Transform parent, float startX, float y, float height, float unitPx, KeySpec[] specs)
        {
            float x = startX;
            const float Pad = 4.5f; // compensates for shadow/glow halo margin in 128x128 keycap sprite
            foreach (var spec in specs)
            {
                float cellW = spec.units * unitPx;
                if (!spec.IsGap)
                {
                    bool bound = Bindings.ContainsKey(spec.id);
                    var keyRect = menu.At("Key " + spec.id, parent, x - Pad, y - Pad, cellW + Pad * 2f, height + Pad * 2f);
                    var img = keyRect.gameObject.AddComponent<Image>();
                    img.sprite = bound ? sprBound : sprIdle;
                    img.type = Image.Type.Sliced;
                    img.color = Color.white;
                    img.raycastTarget = true;

                    var kv = new KeyVisual
                    {
                        id = spec.id,
                        inputKey = spec.inputKey,
                        bound = bound,
                        rect = keyRect,
                        restPos = keyRect.anchoredPosition,
                        capImage = img,
                    };

                    if (!float.IsNaN(spec.arrowRot) && sprArrow != null)
                    {
                        var iconRect = menu.At("Arrow", keyRect, 0, 0, 12f, 12f);
                        iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
                        iconRect.anchoredPosition = new Vector2(0f, 2.5f); // centered on sculpted top dish
                        iconRect.localRotation = Quaternion.Euler(0f, 0f, spec.arrowRot);
                        var arrowImg = iconRect.gameObject.AddComponent<Image>();
                        arrowImg.sprite = sprArrow;
                        arrowImg.color = bound ? KeyTextBound : KeyTextIdle;
                        arrowImg.raycastTarget = false;
                        kv.arrowImage = arrowImg;
                    }
                    else
                    {
                        float fs = spec.label.Length >= 4 ? 11.5f : spec.label.Length == 3 ? 12f : 14.5f;
                        // Slight upward shift (-3px from top) centers text naturally on the upper sculpted dish
                        var lbl = menu.Label("Legend", keyRect, spec.label, Pad + 2f, Pad - 2f, cellW - 4f, height - 4f,
                            fs, bound ? KeyTextBound : KeyTextIdle, menu.monoFont, TextAlignmentOptions.Center);
                        kv.labelText = lbl;
                    }

                    if (spec.homingBar)
                    {
                        var bar = menu.Box("Homing", keyRect, Pad + cellW * 0.5f - 4.5f, Pad + height - 12f, 9f, 1.8f,
                            bound ? new Color(1f, .62f, .28f, .65f) : new Color(.45f, .52f, .60f, .45f));
                        kv.homingBar = bar;
                    }
                    else if (spec.id == "SPACE")
                    {
                        var bar = menu.Box("SpaceBar", keyRect, Pad + cellW * 0.5f - 22f, Pad + height - 11f, 44f, 2f,
                            new Color(1f, .56f, .20f, .55f));
                        kv.homingBar = bar;
                    }

                    var relay = keyRect.gameObject.AddComponent<HoverRelay>();
                    string capturedId = spec.id;
                    relay.onEnter = () => OnElementEnter(capturedId);
                    relay.onExit = () => OnElementExit(capturedId);

                    keysById[spec.id] = kv;
                    allKeys.Add(kv);
                }
                x += cellW;
            }
        }

        void BuildMouse(GameMenu menu, RectTransform panel)
        {
            // Dark tactical mouse-mat desk pad matching keyboard height (262 x 310)
            var padRect = menu.At("Mouse desk pad", panel, 922, 196, 262, 310);
            var padBg = padRect.gameObject.AddComponent<Image>();
            padBg.color = new Color(.026f, .036f, .052f, .88f);
            padBg.raycastTarget = false;

            // Subtle stitched border lines around desk pad
            menu.Box("PadTop", padRect, 0, 0, 262, 1, DeskBorder);
            menu.Box("PadBot", padRect, 0, 309, 262, 1, DeskBorder);
            menu.Box("PadLeft", padRect, 0, 0, 1, 310, DeskBorder);
            menu.Box("PadRight", padRect, 261, 0, 1, 310, DeskBorder);
            HudStyle.Corners(padRect, new Color(1f, .52f, .16f, .42f), 10f);

            // Layered 3D-shaded ergonomic gaming mouse (192 x 288, pixel-aligned parts!)
            var mouseRect = menu.At("Gaming mouse", padRect, 35, 2, 192, 288);
            var baseImg = MakeOverlay(mouseRect, "MouseBase", sprMouseBase, Color.white);
            baseImg.preserveAspect = true;

            var lmbImg = MakeOverlay(mouseRect, "MouseLMB", sprMouseLmb, new Color(1f, 1f, 1f, 0.36f));
            var rmbImg = MakeOverlay(mouseRect, "MouseRMB", sprMouseRmb, new Color(1f, 1f, 1f, 0.36f));
            var wheelImg = MakeOverlay(mouseRect, "MouseWheel", sprMouseWheel, new Color(1f, 1f, 1f, 0.90f));

            // Tactile callout pills + crisp leader lines pointing cleanly onto each button
            // LMB callout (left flank)
            var lmbBadgeBg = menu.Box("LMB pill", padRect, 8, 92, 48, 22, new Color(.22f, .11f, .04f, .92f));
            menu.Box("LMB accent", lmbBadgeBg.transform, 0, 20, 48, 2, GameMenu.Amber);
            var lmbBadgeTxt = menu.Label("LMB txt", lmbBadgeBg.transform, "LMB", 0, 0, 48, 21, 12.5f, GameMenu.Amber, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("LMB leader", padRect, 56, 102, 34, 1.5f, LeaderLine);
            menu.Box("LMB dot", padRect, 88, 100, 5, 5, GameMenu.Amber);

            // RMB callout (right flank)
            var rmbBadgeBg = menu.Box("RMB pill", padRect, 206, 92, 48, 22, new Color(.22f, .11f, .04f, .92f));
            menu.Box("RMB accent", rmbBadgeBg.transform, 0, 20, 48, 2, GameMenu.Amber);
            var rmbBadgeTxt = menu.Label("RMB txt", rmbBadgeBg.transform, "RMB", 0, 0, 48, 21, 12.5f, GameMenu.Amber, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("RMB leader", padRect, 172, 102, 34, 1.5f, LeaderLine);
            menu.Box("RMB dot", padRect, 169, 100, 5, 5, GameMenu.Amber);

            // SCROLL WHEEL callout (top-right clear space with stepped tactical leader line)
            var whlBadgeBg = menu.Box("Wheel pill", padRect, 184, 24, 68, 20, new Color(.14f, .10f, .07f, .92f));
            menu.Box("Wheel accent", whlBadgeBg.transform, 0, 18, 68, 2, new Color(1f, .56f, .20f, .80f));
            var whlBadgeTxt = menu.Label("Wheel txt", whlBadgeBg.transform, "SCROLL", 0, 0, 68, 19, 11f, KeyTextBound, menu.monoFont, TextAlignmentOptions.Center);
            menu.Box("Wheel leader H", padRect, 131, 33, 53, 1.5f, LeaderLine);
            menu.Box("Wheel leader V", padRect, 131, 33, 1.5f, 59, LeaderLine);
            menu.Box("Wheel dot", padRect, 129, 90, 5, 5, GameMenu.Amber);

            // Bottom subtle sensor caption
            menu.Label("Mouse caption", padRect, "OPTICAL SENSOR  /  LOOK & AIM", 8, 278, 246, 22, 11.5f,
                new Color(.60f, .67f, .74f, .86f), menu.monoFont, TextAlignmentOptions.Center);

            RegisterMousePart("LMB",   lmbImg,   lmbBadgeBg, lmbBadgeTxt, 0.36f, 0.90f, menu, mouseRect, 40, 64, 46, 78);
            RegisterMousePart("RMB",   rmbImg,   rmbBadgeBg, rmbBadgeTxt, 0.36f, 0.90f, menu, mouseRect, 106, 64, 46, 78);
            RegisterMousePart("WHEEL", wheelImg, whlBadgeBg, whlBadgeTxt, 0.88f, 1.00f, menu, mouseRect, 84, 80, 24, 52);

            // Also let hovering the callout badges trigger the exact same mouse highlight
            AttachHover(lmbBadgeBg.gameObject, "LMB");
            AttachHover(rmbBadgeBg.gameObject, "RMB");
            AttachHover(whlBadgeBg.gameObject, "WHEEL");
        }

        void RegisterMousePart(string id, Image overlay, Image badgeBg, TMP_Text badgeTxt, float idleAlpha, float activeAlpha,
            GameMenu menu, Transform mouseRect, float hx, float hy, float hw, float hh)
        {
            var part = new MousePart
            {
                id = id,
                overlay = overlay,
                badgeBg = badgeBg,
                badgeText = badgeTxt,
                idleAlpha = idleAlpha,
                activeAlpha = activeAlpha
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

        void BuildInspectorBar(GameMenu menu, RectTransform panel)
        {
            var bar = menu.Box("Inspector bar", panel, 40, 518, 1144, 40, new Color(.035f, .048f, .068f, .94f)).rectTransform;
            menu.Box("Bar accent", bar, 0, 0, 4, 40, GameMenu.Signal);
            menu.Box("Bar top", bar, 0, 0, 1144, 1, new Color(.28f, .35f, .43f, .42f));
            menu.Box("Bar bot", bar, 0, 39, 1144, 1, new Color(.28f, .35f, .43f, .42f));

            // Default legend state
            var def = menu.At("Default legend", bar, 0, 0, 1144, 40);
            inspectorDefaultGroup = def.gameObject;
            var activeDot = menu.Box("Legend active dot", def, 20, 15, 10, 10, GameMenu.Signal);
            HudStyle.Glow(activeDot.transform, 0.7f);
            menu.Label("Legend active txt", def, "BACKLIT KEY  =  ACTIVE BINDING", 38, 0, 310, 40, 14f, GameMenu.Ivory, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            menu.Box("Legend dim dot", def, 344, 15, 10, 10, new Color(.22f, .26f, .33f, 1f));
            menu.Label("Legend dim txt", def, "DARK KEY  =  UNBOUND", 362, 0, 240, 40, 14f, GameMenu.Muted, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            menu.Label("Legend hint", def, "HOVER OR PRESS ANY KEY / MOUSE BUTTON TO INSPECT", 600, 0, 526, 40, 13.5f,
                new Color(1f, .64f, .32f, .88f), menu.monoFont, TextAlignmentOptions.MidlineRight);

            // Active inspected key state
            var act = menu.At("Active inspect", bar, 0, 0, 1144, 40);
            inspectorActiveGroup = act.gameObject;
            inspectorBadgeBg = menu.Box("Inspect badge", act, 18, 7, 148, 26, GameMenu.Signal);
            inspectorBadgeText = menu.Label("Inspect badge txt", inspectorBadgeBg.transform, "", 0, 0, 148, 26, 14.5f,
                GameMenu.Ink, menu.monoFont, TextAlignmentOptions.Center);
            inspectorDescText = menu.Label("Inspect desc", act, "", 182, 0, 770, 40, 16f,
                GameMenu.Paper, menu.monoFont, TextAlignmentOptions.MidlineLeft);
            inspectorCatText = menu.Label("Inspect cat", act, "", 962, 0, 164, 40, 13.5f,
                GameMenu.Signal, menu.monoFont, TextAlignmentOptions.MidlineRight);
            inspectorActiveGroup.SetActive(false);
        }

        void BuildBindingList(GameMenu menu, RectTransform panel)
        {
            string[] keys = { "WASD / ARROWS", "L-SHIFT", "L-CTRL / C", "SPACE", "LMB / RMB", "R / I", "1 / 2 / 3 / Q", "M", "ESC" };
            string[] actions = { "Move", "Sprint forward", "Crouch", "Jump", "Fire, throw / aim, cancel", "Reload / inspect", "Weapons / grenade / swap", "Expand the minimap", "Pause / close menu" };
            string[] categories = { "MOVEMENT", "MOVEMENT", "MOVEMENT", "MOVEMENT", "COMBAT", "COMBAT", "LOADOUT", "TACTICAL", "SYSTEM" };
            string[][] rowMap =
            {
                new[] { "W", "A", "S", "D", "UP", "DOWN", "LEFT", "RIGHT" },
                new[] { "LSHIFT" },
                new[] { "LCTRL", "C" },
                new[] { "SPACE" },
                new[] { "LMB", "RMB" },
                new[] { "R", "I" },
                new[] { "1", "2", "3", "Q", "WHEEL" },
                new[] { "M" },
                new[] { "ESC" },
            };

            for (int i = 0; i < keys.Length; i++)
            {
                float x = 40f + i % 3 * 390f;
                float y = 574f + i / 3 * 46f;
                var rowHit = menu.Box("Row " + keys[i], panel, x - 6f, y - 4f, 382f, 38f, new Color(1f, .49f, .12f, 0f));
                rowHit.raycastTarget = true;

                menu.Label("Binding " + keys[i], panel, keys[i], x, y, 154, 32, 16.5f, GameMenu.Amber, menu.monoFont, TextAlignmentOptions.MidlineLeft);
                menu.Label("Action " + keys[i], panel, actions[i], x + 158, y - 1, 224, 34, 21f, GameMenu.Ivory, menu.bodyFont, TextAlignmentOptions.MidlineLeft);

                int idx = i;
                var relay = rowHit.gameObject.AddComponent<HoverRelay>();
                relay.onEnter = () =>
                {
                    rowHit.color = new Color(1f, .49f, .12f, .09f);
                    hoveredRowIds = rowMap[idx];
                    hoveredRowBadge = keys[idx];
                    hoveredRowDesc = actions[idx].ToUpperInvariant();
                    hoveredRowCat = categories[idx];
                    RefreshAllVisuals();
                };
                relay.onExit = () =>
                {
                    rowHit.color = new Color(1f, .49f, .12f, 0f);
                    if (hoveredRowIds == rowMap[idx])
                    {
                        hoveredRowIds = null;
                        RefreshAllVisuals();
                    }
                };
            }

            menu.Box("Footer rule", panel, 40, 722, 1144, 1, new Color(.84f, .88f, .92f, .18f));
            menu.Label("Survival hint", panel,
                "SURVIVAL    4 / 5 / 6  UPGRADE     G / H / J / K  VIPER     E  REPAIR     F  FUSE     V  REVIVE     T  RELAY     X  EXTRACT     F10  DIRECTOR",
                40, 738, 1144, 30, 14.5f, GameMenu.Signal, menu.monoFont, TextAlignmentOptions.MidlineLeft);
        }

        void OnElementEnter(string id)
        {
            hoveredId = id;
            RefreshAllVisuals();
        }

        void OnElementExit(string id)
        {
            if (hoveredId == id)
            {
                hoveredId = null;
                RefreshAllVisuals();
            }
        }

        /// <summary>Programmatic hover trigger used by automated visual verification.</summary>
        internal void InspectForPreview(string id)
        {
            hoveredId = id;
            RefreshAllVisuals();
        }

        void OnDisable()
        {
            hoveredId = null;
            hoveredRowIds = null;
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
                    if (down != kv.pressed)
                    {
                        kv.pressed = down;
                        changed = true;
                    }
                    if (down && currentPressed == null) currentPressed = kv.id;
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool lDown = mouse.leftButton.isPressed;
                bool rDown = mouse.rightButton.isPressed;
                if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.05f)
                    wheelFlashUntil = Time.unscaledTime + 0.35f;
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

            if (currentPressed != livePressedId)
            {
                livePressedId = currentPressed;
                changed = true;
            }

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
            // Clear row-lit flags, then apply current hovered binding row
            for (int i = 0; i < allKeys.Count; i++)
            {
                allKeys[i].hovered = allKeys[i].id == hoveredId;
                allKeys[i].rowLit = false;
            }
            foreach (var p in mouseParts.Values)
            {
                p.hovered = p.id == hoveredId;
                p.rowLit = false;
            }

            if (hoveredRowIds != null)
            {
                for (int i = 0; i < hoveredRowIds.Length; i++)
                {
                    string rid = hoveredRowIds[i];
                    if (keysById.TryGetValue(rid, out var kv)) kv.rowLit = true;
                    if (mouseParts.TryGetValue(rid, out var mp)) mp.rowLit = true;
                }
            }

            // Apply physical keycap states (sprite + subtle mechanical press travel + legend luminance)
            for (int i = 0; i < allKeys.Count; i++)
            {
                var kv = allKeys[i];
                bool hot = kv.hovered || kv.rowLit || kv.pressed;
                if (kv.capImage != null)
                    kv.capImage.sprite = hot ? sprHover : kv.bound ? sprBound : sprIdle;

                Color textColor = hot ? KeyTextHot : kv.bound ? KeyTextBound : KeyTextIdle;
                if (kv.labelText != null) kv.labelText.color = textColor;
                if (kv.arrowImage != null) kv.arrowImage.color = textColor;
                if (kv.homingBar != null)
                    kv.homingBar.color = hot ? KeyTextHot : kv.bound ? new Color(1f, .62f, .28f, .65f) : new Color(.45f, .52f, .60f, .45f);

                // Mechanical switch travel on physical press or direct hover
                float dip = kv.pressed ? 2.0f : kv.hovered ? 1.0f : 0f;
                kv.rect.anchoredPosition = kv.restPos + new Vector2(0f, -dip);
            }

            // Apply mouse overlay states
            foreach (var p in mouseParts.Values)
            {
                bool hot = p.hovered || p.rowLit || p.pressed;
                if (p.overlay != null)
                    p.overlay.color = new Color(1f, 1f, 1f, hot ? p.activeAlpha : p.idleAlpha);
                if (p.badgeBg != null)
                    p.badgeBg.color = hot ? GameMenu.Signal : (p.id == "WHEEL" ? new Color(.14f, .10f, .07f, .92f) : new Color(.22f, .11f, .04f, .92f));
                if (p.badgeText != null)
                    p.badgeText.color = hot ? GameMenu.Ink : GameMenu.Amber;
            }

            // Update Inspector Bar (priority: direct key/mouse hover -> live pressed key -> hovered binding row -> default)
            string inspectId = hoveredId ?? livePressedId;
            if (!string.IsNullOrEmpty(inspectId))
            {
                if (Bindings.TryGetValue(inspectId, out var info))
                    ShowActiveInspector(info.badge, info.description, info.category, bound: true);
                else
                    ShowActiveInspector(inspectId, "UNBOUND KEY  /  NO ACTION ASSIGNED", "UNBOUND", bound: false);
            }
            else if (hoveredRowIds != null)
            {
                ShowActiveInspector(hoveredRowBadge, hoveredRowDesc, hoveredRowCat, bound: true);
            }
            else
            {
                ShowDefaultInspector();
            }
        }

        void ShowDefaultInspector()
        {
            if (inspectorDefaultGroup != null) inspectorDefaultGroup.SetActive(true);
            if (inspectorActiveGroup != null) inspectorActiveGroup.SetActive(false);
        }

        void ShowActiveInspector(string badge, string desc, string category, bool bound)
        {
            if (inspectorDefaultGroup != null) inspectorDefaultGroup.SetActive(false);
            if (inspectorActiveGroup != null) inspectorActiveGroup.SetActive(true);
            if (inspectorBadgeBg != null) inspectorBadgeBg.color = bound ? GameMenu.Signal : new Color(.20f, .24f, .31f, 1f);
            if (inspectorBadgeText != null)
            {
                inspectorBadgeText.text = badge;
                inspectorBadgeText.color = bound ? GameMenu.Ink : GameMenu.Ivory;
            }
            if (inspectorDescText != null) inspectorDescText.text = desc;
            if (inspectorCatText != null)
            {
                inspectorCatText.text = category;
                inspectorCatText.color = bound ? GameMenu.Signal : GameMenu.Muted;
            }
        }
    }
}
