using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    // One untextured mesh for the lower vignette and drifting sparks over the portrait.
    public sealed class MenuEmbers : MaskableGraphic
    {
        void Update() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect area = rectTransform.rect;
            Color shade = new Color(.01f, .017f, .026f, .73f);
            mesh.AddVert(area.min, shade, Vector2.zero);
            mesh.AddVert(new Vector2(area.xMax, area.yMin), shade, Vector2.zero);
            mesh.AddVert(new Vector2(area.xMax, area.yMin + area.height * .2f), Color.clear, Vector2.zero);
            mesh.AddVert(new Vector2(area.xMin, area.yMin + area.height * .2f), Color.clear, Vector2.zero);
            mesh.AddTriangle(0, 2, 1);
            mesh.AddTriangle(0, 3, 2);

            float time = Time.unscaledTime;
            for (int i = 0; i < 34; i++)
            {
                float age = Mathf.Repeat(time / (6 + i % 6) + i * .618f, 1);
                float x = .32f + Mathf.Repeat(i * .273f, .68f);
                float y = age * (.32f + Mathf.Repeat(i * .17f, .51f));
                float drift = Mathf.Sin(i + time * .74f);
                Vector2 point = area.min + new Vector2(area.width * x + 30 * drift, area.height * y);
                float brightness = Mathf.Sin(age * Mathf.PI) * (.62f + .32f * Mathf.Sin(i + time * 3));
                float radius = 1 + i % 4 * .58f;
                AddSpark(mesh, point, radius * 3, drift, new Color(1, .22f, .03f, .23f * brightness));
                AddSpark(mesh, point, radius, drift, new Color(1, .52f, .13f, brightness));
            }
        }

        static void AddSpark(VertexHelper mesh, Vector2 point, float radius, float tilt, Color color)
        {
            int start = mesh.currentVertCount;
            Vector2 along = new Vector2(tilt, 1.5f) * radius;
            Vector2 across = new Vector2(.72f, -.45f * tilt) * radius;
            mesh.AddVert(point, color, Vector2.zero);
            color.a = 0;
            mesh.AddVert(point + along, color, Vector2.zero);
            mesh.AddVert(point + across, color, Vector2.zero);
            mesh.AddVert(point - along, color, Vector2.zero);
            mesh.AddVert(point - across, color, Vector2.zero);
            for (int i = 0; i < 4; i++)
                mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % 4);
        }
    }
}
