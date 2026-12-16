using Outpost.Dungeon;
using Outpost.Final;
using Outpost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Outpost.PCG
{
    public sealed class PcgModeSelect : MonoBehaviour
    {
        const float Gap = 32, CoverHeight = 420;
        GameMenu menu;
        GameObject chooser, modeRow, mapRow;
        CanvasGroup group;
        readonly MenuChoice[] cards = new MenuChoice[4], maps = new MenuChoice[2];
        TMP_Text category, heading, objective;

        public void Open()
        {
            if (chooser == null) BuildUi();
            menu.ShowOperations(true);
            chooser.SetActive(true);
            // The mode row is kept in code but hidden: START OPERATION goes straight to the map, each map is its own mode.
            ShowRow(true, 0);
        }

        void ShowRow(bool pickMap, int index)
        {
            modeRow.SetActive(!pickMap);
            mapRow.SetActive(pickMap);
            category.text = pickMap ? "" : "BLACKOUT   /   MODES";
            heading.text = pickMap ? "SELECT MAP" : "SELECT MODE";
            group.alpha = 0;
            menu.SelectSilently((pickMap ? maps : cards)[index].gameObject);
        }

        void Update()
        {
            if (chooser == null || !chooser.activeSelf) return;
            group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime * 7f);
            if (GameMenu.BackPressed) Close();
        }

        void Close()
        {
            chooser.SetActive(false);
            menu.ShowOperations(false);
        }

        void Launch(int mode, FinalMode.Map map = FinalMode.Map.Industrial)
        {
            PcgMode.Active = mode == 1;
            DungeonMode.Active = mode == 2;
            FinalMode.Active = mode == 3;
            FinalMode.SelectedMap = map;
            chooser.SetActive(false);
            menu.PlayClick();
            menu.StartGame();
        }

        void BuildUi()
        {
            menu = GetComponent<GameMenu>();
            chooser = new GameObject("PCG Mode Select", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            chooser.transform.SetParent(transform, false);
            var canvas = chooser.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 205;
            var scaler = chooser.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            group = chooser.AddComponent<CanvasGroup>();

            var shade = menu.Box("Shade", chooser.transform, 0, 0, 0, 0, new Color(.042f, .061f, .083f, .70f)).rectTransform;
            shade.anchorMin = Vector2.zero;
            shade.anchorMax = Vector2.one;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            var frame = menu.At("Frame", chooser.transform, 0, 0, 1920, 1080);
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f, .5f);
            frame.anchoredPosition = Vector2.zero;

            category = menu.Label("Category", frame, "", 192, 94, 1500, 32, 20, GameMenu.Signal, menu.monoFont);
            heading = menu.Label("Heading", frame, "", 189, 131, 1536, 92, 66, GameMenu.Paper, menu.headingFont);
            objective = menu.Label("Objective", frame, "", 192, 821, 1536, 94, 29, GameMenu.Paper, menu.bodyFont, TextAlignmentOptions.Center);
            modeRow = menu.At("Modes", frame, 192, 250, 1536, 530).gameObject;
            mapRow = menu.At("Maps", frame, 192, 250, 1536, 530).gameObject;


            MakeCard(cards, 0, "MODE MINI PROJECT", "MINI PROJECT", "OUTPOST DEFENSE",
                "Defend the generator for three waves. Watch the three approach lanes and keep the power on.",
                HudStyle.SceneView(0), () => Launch(0));
            MakeCard(cards, 1, "MODE PCG", "PROCEDURAL ARENA", "RANDOM LAYOUT",
                "Survive three waves in a new layout. Scout the gates, cover and supply caches before the first attack.",
                HudStyle.SceneView(1), () => Launch(1));
            MakeCard(cards, 2, "MODE DUNGEON", "PROCEDURAL DUNGEON", "RESTORE POWER",
                "Find a path through the shifting compound. Reach the generator to restore power.",
                HudStyle.SceneView(2), () => Launch(2));
            MakeCard(cards, 3, "MODE FINAL", "FINAL OPERATION", "ENDLESS SURVIVAL",
                "Survive adaptive waves with VIPER. Extract after wave 3 or stay and chase your best score.",
                HudStyle.SceneView(3), () => { menu.PlayClick(); ShowRow(true, 0); });
            MakeCard(maps, 0, "MAP INDUSTRIAL", "INDUSTRIAL OUTPOST", "GENERATOR DEFENSE",
                "<color=#FF943F>GENERATOR DEFENSE</color>    Hold three lanes with VIPER and keep the generator alive. Adaptive waves, a field perk after every wave, extraction from wave 3.",
                Resources.Load<Texture2D>("SceneViews/IndustrialMap"), () => Launch(3));
            MakeCard(maps, 1, "MAP CITY", "DEAD DISTRICT", "ENDLESS SURVIVAL",
                "<color=#FF943F>ENDLESS SURVIVAL</color>    No generator, no way out. Earn points, buy upgrades at the armory and outlast endless rounds. Barricades shift every wave.",
                Resources.Load<Texture2D>("SceneViews/BlackoutCity"), () => Launch(3, FinalMode.Map.City));
            Connect(cards);
            Connect(maps);
            menu.BuildPrompts(frame, "A / D", "NAVIGATE");
            var back = menu.Box("BACK", frame, 1640, 989, 174, 52, Color.white);
            back.raycastTarget = true;
            var button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = back;
            var backColors = button.colors;
            backColors.normalColor = new Color(.105f, .13f, .16f, .92f);
            backColors.highlightedColor = new Color(.35f, .17f, .075f, 1f);
            backColors.selectedColor = backColors.normalColor;
            backColors.pressedColor = new Color(.46f, .19f, .055f, 1f);
            backColors.fadeDuration = .12f;
            button.colors = backColors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            menu.Box("Edge", back.transform, 0, 0, 2, 52, GameMenu.Signal);
            button.gameObject.AddComponent<MenuHoverSound>();
            button.onClick.AddListener(() => { menu.PlayClick(false); Close(); });
            menu.Label("Back", back.transform, "ESC    BACK", 0, 0, 174, 52, 22, GameMenu.Paper, menu.headingFont, TextAlignmentOptions.Center);
        }

        static void Connect(MenuChoice[] row)
        {
            for (int i = 0; i < row.Length; i++)
            {
                row[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = row[(i + row.Length - 1) % row.Length],
                    selectOnRight = row[(i + 1) % row.Length]
                };
            }
        }

        void MakeCard(MenuChoice[] row, int index, string name, string title, string subtitle,
            string description, Texture2D texture, UnityEngine.Events.UnityAction action)
        {
            bool isMap = row == maps;
            var parent = isMap ? mapRow.transform : modeRow.transform;
            float width = (1536 - Gap * (row.Length - 1)) / row.Length;
            var slot = menu.Box(name, parent, index * (width + Gap), 0, width, 510, Color.clear);
            slot.raycastTarget = true;
            var button = slot.gameObject.AddComponent<MenuChoice>();
            row[index] = button;
            button.transition = Selectable.Transition.None;
            var border = menu.Box("Frame", slot.transform, 0, 0, width, CoverHeight, Color.white);
            var cover = menu.At("Artwork", border.transform, 2, 2, width - 4, CoverHeight - 4).gameObject.AddComponent<RawImage>();
            cover.texture = texture;
            cover.raycastTarget = false;
            cover.uvRect = HudStyle.Cover(texture,width-4,CoverHeight-4);
            if (!isMap)
            {
                var tag = menu.Box("Index", border.transform, 14, 14, 99, 34, new Color(.01f, .02f, .03f, .86f));
                menu.Label("Number", tag.transform, "MODE 0" + (index + 1), 0, 0, 99, 34, 17, GameMenu.Paper, menu.monoFont, TextAlignmentOptions.Center);
            }
            var reveal = slot.gameObject.AddComponent<HudReveal>();
            reveal.delay = .045f*index;
            reveal.offset = new Vector2(0,-25);
            var ribbon = menu.Box("Ribbon", border.transform, 2, CoverHeight - 59, width - 4, 57, new Color(.01f, .016f, .02f, .81f));
            var header = menu.Label("Type", ribbon.transform, subtitle, 0, 0, width - 4, 57, 20, GameMenu.Paper, menu.monoFont, TextAlignmentOptions.Midline);
            header.characterSpacing = 5;
            var plate = menu.Box("Nameplate", slot.transform, 0, 438, width, 72, Color.white);
            var caption = menu.Box("Inset", plate.transform, 1, 1, width - 2, 70, GameMenu.Ink);
            var glow = HudStyle.Glow(caption.transform);
            var label = menu.Label("Title", caption.transform, title, 0, 0, width - 2, 70, 29, GameMenu.Paper, menu.headingFont, TextAlignmentOptions.Midline);
            label.characterSpacing = 3;
            var corners = menu.At("Focus", border.transform, -7, -7, width + 14, CoverHeight + 14);
            for (int i = 0; i < 4; i++)
            {
                bool left = i % 2 == 0, top = i < 2;
                menu.Box("Bracket", corners, left ? 0 : width - 6, top ? 0 : CoverHeight + 11, 20, 3, GameMenu.Amber);
                menu.Box("Bracket", corners, left ? 0 : width + 11, top ? 0 : CoverHeight - 6, 3, 20, GameMenu.Amber);
            }
            button.ShowFocus = active =>
            {
                corners.gameObject.SetActive(active);
                border.color = plate.color = active ? GameMenu.Signal : new Color(.75f, .8f, .84f, .45f);
                cover.color = active ? Color.white : new Color(.87f, .9f, .93f);
                caption.color = active ? GameMenu.Signal : GameMenu.Ink;
                glow.gameObject.SetActive(active);
                label.color = active ? GameMenu.Ink : GameMenu.Paper;
                if (active)
                {
                    // Draw the halo behind adjacent plates. Navigation uses the explicit row order.
                    slot.transform.SetAsFirstSibling();
                    objective.text = description;
                }
            };
            button.ShowFocus(false);
            button.onClick.AddListener(action);
        }
    }
}
