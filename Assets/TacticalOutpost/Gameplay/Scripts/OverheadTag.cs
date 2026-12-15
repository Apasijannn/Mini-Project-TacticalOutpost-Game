using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    /// <summary>
    /// Name plate over a unit's head: a small diamond, the name, and a slim bar whose lost health fades out in a pale
    /// "chip" a moment after each hit. World space, turned to the camera, and grown with distance so it stays readable.
    /// Zombies use it in red, VIPER in blue.
    /// </summary>
    public sealed class OverheadTag
    {
        const float W = 300f, BarH = 9f, NameH = 34f;

        readonly Canvas canvas;
        readonly Image back, lag, fill, diamond, gloss;
        readonly TMP_Text title, note;
        readonly Color tint;
        readonly float width;
        float lagFraction = 1f, lagHold, flash, last = 1f;

        public bool Enabled { get => canvas.enabled; set => canvas.enabled = value; }

        public OverheadTag(Transform parent, string name, Color tint, float width)
        {
            this.tint = tint; this.width = width;
            var go = new GameObject("Nameplate", typeof(RectTransform), typeof(Canvas)) { layer = 2 };   // Ignore Raycast: never stops a bullet
            go.transform.SetParent(parent, false);
            canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 5;
            var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(W, NameH + BarH + 6);
            rt.pivot = new Vector2(.5f, 0);

            back = Box("Back", rt, new Vector2(0, 0), new Vector2(W, BarH + 4), new Color(0, 0, 0, .72f));
            lag = Box("Chip", rt, new Vector2(2, 2), new Vector2(W - 4, BarH), new Color(1, .93f, .86f, .9f));
            fill = Box("Fill", rt, new Vector2(2, 2), new Vector2(W - 4, BarH), tint);
            gloss = Box("Gloss", rt, new Vector2(2, 2 + BarH * .55f), new Vector2(W - 4, BarH * .45f), new Color(1, 1, 1, .16f));

            diamond = Box("Diamond", rt, new Vector2(9, BarH + 4 + NameH * .5f), new Vector2(12, 12), tint);
            diamond.rectTransform.pivot = new Vector2(.5f, .5f); diamond.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            title = HudStyle.Text("Name", rt, 27, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(22, BarH + 4), new Vector2(W * 1.4f, NameH));
            ((RectTransform)title.transform).pivot = Vector2.zero;
            title.text = name.ToUpperInvariant(); title.fontStyle = FontStyles.Bold; title.characterSpacing = 4;
            title.overflowMode = TextOverflowModes.Overflow;
            note = HudStyle.Text("Note", rt, 22, TextAnchor.UpperLeft, new Vector2(0, 0), new Vector2(0, -4), new Vector2(W * 1.4f, 30));
            ((RectTransform)note.transform).pivot = new Vector2(0, 1); note.overflowMode = TextOverflowModes.Overflow; note.text = "";
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
        }

        static Image Box(string n, RectTransform parent, Vector2 at, Vector2 size, Color c)
        {
            var go = new GameObject(n, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = at; rt.sizeDelta = size;
            var im = go.GetComponent<Image>(); im.color = c; im.raycastTarget = false; return im;
        }

        /// <summary>Stand the plate at 'top' (its bottom edge), turned to the camera; it grows a little with distance.</summary>
        public void Place(Vector3 top, Camera cam)
        {
            float d = (cam.transform.position - top).magnitude;
            float grow = Mathf.Clamp(d / 8f, .3f, 3.2f);          // about the same size on screen at any range
            canvas.transform.localScale = Vector3.one * (width * grow / W);
            canvas.transform.position = top;
            canvas.transform.rotation = cam.transform.rotation;
        }

        /// <summary>Health 0..1, overall fade 0..1, an optional colour override and a second line (empty = none).</summary>
        public void Set(float fraction, float alpha, Color? colour = null, string subtitle = "")
        {
            fraction = Mathf.Clamp01(fraction);
            if (fraction < last - .001f) { flash = 1f; lagHold = .35f; }
            if (fraction > lagFraction) lagFraction = fraction;
            last = fraction;
            lagHold -= Time.deltaTime;
            if (lagHold <= 0f) lagFraction = Mathf.MoveTowards(lagFraction, fraction, .9f * Time.deltaTime);
            flash = Mathf.MoveTowards(flash, 0f, 4f * Time.deltaTime);

            Color c = colour ?? tint;
            fill.rectTransform.sizeDelta = new Vector2((W - 4) * fraction, BarH);
            lag.rectTransform.sizeDelta = new Vector2((W - 4) * lagFraction, BarH);
            gloss.rectTransform.sizeDelta = new Vector2((W - 4) * fraction, BarH * .45f);
            var f = Color.Lerp(c, Color.white, flash * .55f); f.a = alpha; fill.color = f;
            lag.color = new Color(1, .93f, .86f, .85f * alpha);
            gloss.color = new Color(1, 1, 1, .16f * alpha);
            back.color = new Color(0, 0, 0, .72f * alpha);
            var dc = c; dc.a = alpha; diamond.color = dc;
            title.color = new Color(1, 1, 1, .96f * alpha);
            note.text = subtitle; note.color = new Color(c.r, c.g, c.b, alpha);
        }
    }
}
