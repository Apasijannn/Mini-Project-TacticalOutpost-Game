using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    // One reusable strip, five degrees between ticks. Only relabel when we cross a tick.
    internal sealed class HudCompass
    {
        static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        readonly Image[] marks = new Image[25];
        readonly TMP_Text[] labels = new TMP_Text[25];
        readonly TMP_Text bearing;
        int lastStep = -1;
        float lastYaw = -100;

        public HudCompass(Transform root)
        {
            var top = new Vector2(.5f, 1);
            var band = HudStyle.Fade("Compass", root, top, new Vector2(0, -18), new Vector2(812, 62));
            band.color = new Color(.015f,.021f,.034f,.71f);
            for (int i = 0; i < marks.Length; i++)
            {
                var tick = marks[i] = HudStyle.Box("Tick", band.transform, top, Vector2.zero, Vector2.zero, Color.white);
                var label = labels[i] = HudStyle.Text("Direction", tick.transform, 18, TextAnchor.MiddleCenter, top,
                    new Vector2(0, -21), new Vector2(62, 34));
                label.characterSpacing = 6;
            }
            var marker = HudStyle.Box("Heading marker", band.transform, top, new Vector2(0, -4), new Vector2(10,10), HudStyle.Amber);
            marker.rectTransform.pivot = new Vector2(.5f, .5f);
            marker.rectTransform.anchoredPosition = new Vector2(0,-8);
            marker.transform.localRotation = Quaternion.Euler(0,0,45);
            var plate = HudStyle.Box("Heading", band.transform, top, new Vector2(0,-19), new Vector2(68, 35), HudStyle.Amber);
            HudStyle.Glow(plate.transform, .75f);
            bearing = HudStyle.Text("Bearing", plate.transform, 26, TextAnchor.MiddleCenter, top, Vector2.zero, new Vector2(68,38), true);
            bearing.color = GameMenu.Ink;
            HudStyle.Box("Index", plate.transform, top, Vector2.zero, new Vector2(68, 2), HudStyle.Amber);
        }

        public void SetHeading(float yaw)
        {
            if (Mathf.Abs(lastYaw - yaw) < .05f) return;
            lastYaw = yaw;
            int step = Mathf.RoundToInt(yaw / 5);
            int degrees = Mathf.RoundToInt(yaw) % 360;
            bearing.SetText("{0:000}", degrees);
            for (int i = 0; i < marks.Length; i++)
            {
                int index = step + i - marks.Length / 2;
                float x = (index * 5 - yaw) * 5.6f;
                var mark = marks[i];
                var label = labels[i];
                if (step != lastStep)
                {
                    int d = (index * 5 + 360) % 360;
                    label.enabled = d % 15 == 0;
                    if (label.enabled)
                    {
                        label.text = d % 45 == 0 ? Points[d / 45] : d.ToString();
                        label.fontSize = d % 45 == 0 ? 21 : 17;
                    }
                    mark.rectTransform.sizeDelta = new Vector2(2, d % 15 == 0 ? 13 : 6);
                }
                float fade = Mathf.Clamp01((340 - Mathf.Abs(x)) / 95);
                mark.rectTransform.anchoredPosition = new Vector2(x, -8);
                mark.color = new Color(1,1,1, fade * .78f);
                if (label.enabled) label.color = new Color(1,1,1, fade * Mathf.Clamp01((Mathf.Abs(x) - 48) / 21));
            }
            lastStep = step;
        }
    }
}
