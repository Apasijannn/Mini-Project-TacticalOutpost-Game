using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Outpost.UI
{
    public static class HudStyle
    {
        public static Color Ivory => GameMenu.Paper;
        public static readonly Color Muted = new Color(.77f, .82f, .86f);
        public static Color Amber => GameMenu.Signal;
        public static readonly Color Panel = new Color(.018f, .026f, .04f, .88f);
        public static readonly Color Ally = new Color(.24f, .89f, 1f);
        public static readonly Color Danger = new Color(1f, .22f, .16f);
        internal static readonly Color Rule = new Color(.84f,.88f,.92f,.32f);
        static readonly Vector2 Mid = Vector2.one * .5f;

        // Share the menu's soft orange falloff. Draw over the plate but under its text.
        internal static RawImage Glow(Transform plate, float strength = 1f)
        {
            var glow = new GameObject("Glow", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var rect = glow.rectTransform;
            rect.SetParent(plate, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = new Vector2(-.2f, -.52f);
            rect.anchorMax = new Vector2(1.2f, 1.52f);
            rect.anchoredPosition = Vector2.zero;
            // Compact keycaps need extra horizontal spread compared to a long menu bar.
            var size = ((RectTransform)plate).rect.size;
            rect.sizeDelta = new Vector2(Mathf.Max(0, size.y * 1.2f - size.x * .4f), 0);
            glow.raycastTarget = false;
            glow.color = new Color(1, 1, 1, strength);
            var menu = GameMenu.Instance;
            if (menu != null) glow.texture = menu.SelectionGlow;
            else glow.enabled = false;
            return glow;
        }

        internal static HudInsignia Patch(Transform parent, Vector2 at, float size, Color color, int symbol)
        {
            var go = new GameObject("Insignia", typeof(RectTransform), typeof(HudInsignia));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Mid;
            rect.anchoredPosition = at;
            rect.sizeDelta = Vector2.one*size;
            var icon = go.GetComponent<HudInsignia>();
            icon.color = color;
            icon.raycastTarget = false;
            icon.SetSymbol(symbol);
            return icon;
        }

        internal static void Corners(Transform parent, Color color, float length = 15)
        {
            for(int x=0;x<2;x++)
            for(int y=0;y<2;y++)
            {
                var anchor = new Vector2(x,y);
                var pos = (anchor-Mid)*8;
                Box("Corner",parent,anchor,pos,new Vector2(length,2),color);
                Box("Corner",parent,anchor,pos,new Vector2(2,length),color);
            }
        }

        internal static void Key(Transform parent,string key,string action,float x,float y,bool selected=false)
        {
            float width = Mathf.Max(48, 14*key.Length+18);
            var keycap = Box("Key",parent,Mid,new Vector2(x+width/2,y),new Vector2(width,36),selected ? Amber : Ivory);
            if (selected) Glow(keycap.transform);
            var name = Text("Binding",keycap.transform,22,TextAnchor.MiddleCenter,Mid,Vector2.zero,new Vector2(width,36));
            name.color = GameMenu.Ink;
            name.text = key;
            var label = Text("Action",parent,22,TextAnchor.MiddleLeft,Mid,new Vector2(x+width+112,y),new Vector2(196,38));
            label.text = action;
            label.characterSpacing = 3;
        }

        static readonly string[] SceneImages = {"Outpost","Arena","Dungeon","Viper","BlackoutCity"};
        internal static Texture2D SceneView(int index) => Resources.Load<Texture2D>("SceneViews/"+SceneImages[index]);

        internal static Rect Cover(Texture image, float width, float height)
        {
            if (!image) return new Rect(0,0,1,1);
            float ratio = width * image.height / (height * image.width);
            float w = Mathf.Min(1,ratio), h = Mathf.Min(1,1/ratio);
            return new Rect((1-w)*.5f,(1-h)*.5f,w,h);
        }

        internal static void Artwork(Transform parent, int index, float x, float y, float width, float height)
        {
            var go = new GameObject("Operation art",typeof(RectTransform),typeof(RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Mid;
            rect.anchoredPosition = new Vector2(x,y);
            rect.sizeDelta = new Vector2(width,height);
            var image = go.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = SceneView(index);
            image.enabled = image.texture != null;
            var crop = Cover(image.texture,width,height);
            if (index == 3) crop.y = (1 - crop.height) * .85f;
            image.uvRect = crop;
        }

        static readonly TextAlignmentOptions[] Alignments = {
            TextAlignmentOptions.TopLeft, TextAlignmentOptions.Top, TextAlignmentOptions.TopRight,
            TextAlignmentOptions.MidlineLeft, TextAlignmentOptions.Center, TextAlignmentOptions.MidlineRight,
            TextAlignmentOptions.BottomLeft, TextAlignmentOptions.Bottom, TextAlignmentOptions.BottomRight };

        public static TMP_Text Text(string name, Transform parent, float size, TextAnchor alignment, Vector2 anchor, Vector2 position, Vector2 box, bool mono = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position; rect.sizeDelta = box;
            var text = go.GetComponent<TextMeshProUGUI>();
            var menu = GameMenu.Instance;
            text.font = menu != null ? mono ? menu.monoFont : menu.headingFont : TMP_Settings.defaultFontAsset;
            text.fontSize = size; text.color = Ivory; text.alignment = Alignments[(int)alignment];
            text.raycastTarget = false; text.richText = true; text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }
        public static HudFade Fade(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HudFade));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var fade = go.GetComponent<HudFade>();
            fade.color = Panel;
            fade.raycastTarget = false;
            return fade;
        }
        public static UnityEngine.UI.Image Box(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position; rect.sizeDelta = size;
            var image = go.GetComponent<UnityEngine.UI.Image>(); image.color = color; image.raycastTarget = false; return image;
        }
    }
}
