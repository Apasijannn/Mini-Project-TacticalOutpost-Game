using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    // A soft backing for type over changing scenery. No textures or material instances.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudFade : Image
    {
        public bool edgeOnly;

        void Edges(VertexHelper mesh)
        {
            // Only the periphery flashes. Leave the view through the middle unobstructed.
            Rect r = rectTransform.rect;
            for (int row = 0; row < 3; row++)
            {
                Vector2 pad = r.size * (row == 0 ? 0 : row == 1 ? .07f : .23f);
                Color tint = color;
                tint.a *= row == 0 ? 1 : row == 1 ? .35f : 0;
                mesh.AddVert(r.min + pad, tint, Vector2.zero);
                mesh.AddVert(new Vector2(r.xMin + pad.x, r.yMax - pad.y), tint, Vector2.zero);
                mesh.AddVert(r.max - pad, tint, Vector2.zero);
                mesh.AddVert(new Vector2(r.xMax - pad.x, r.yMin + pad.y), tint, Vector2.zero);
                if (row == 0) continue;
                for (int side = 0; side < 4; side++)
                {
                    int i = row * 4 + side, j = row * 4 + (side + 1) % 4;
                    mesh.AddTriangle(i - 4, j - 4, i);
                    mesh.AddTriangle(i, j - 4, j);
                }
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (edgeOnly) { Edges(mesh); return; }
            var rect = rectTransform.rect;
            float pivot = rectTransform.pivot.x;
            bool center = pivot > 0 && pivot < 1;
            float ramp = center ? .21f : .24f;
            Row(mesh, rect.xMin, pivot == 0 ? color : Color.clear);
            Row(mesh, rect.xMin + rect.width * ramp, pivot == 1 ? color * .84f : color);
            Row(mesh, rect.xMax - rect.width * ramp, pivot == 0 ? color * .84f : color);
            Row(mesh, rect.xMax, pivot == 1 ? color : Color.clear);
            for (int i = 0; i < 6; i += 2)
            {
                mesh.AddTriangle(i, i + 1, i + 2);
                mesh.AddTriangle(i + 2, i + 1, i + 3);
            }
        }

        void Row(VertexHelper mesh, float x, Color tint)
        {
            mesh.AddVert(new Vector2(x, rectTransform.rect.yMin), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x, rectTransform.rect.yMax), tint, Vector2.zero);
        }
    }
}
