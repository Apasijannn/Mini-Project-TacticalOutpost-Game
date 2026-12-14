using UnityEngine;
using UnityEngine.UI;

namespace Outpost.UI
{
    // Small vector patches. A single mesh per insignia, including its border.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class HudInsignia : MaskableGraphic
    {
        int symbol;
        public void SetSymbol(int id) { symbol = id; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var size = rectTransform.rect.size;
            float unit = Mathf.Min(size.x,size.y) / 100;
            Vector2 center = rectTransform.rect.center;
            void Line(float x, float y, float u, float v, float width = 6)
            {
                Vector2 a = new Vector2(x,y), b = new Vector2(u,v);
                var d = (b-a).normalized * (width*.5f);
                var n = new Vector2(-d.y,d.x);
                int i = mesh.currentVertCount;
                mesh.AddVert(center+(a-d-n)*unit,color,Vector2.zero);
                mesh.AddVert(center+(a-d+n)*unit,color,Vector2.zero);
                mesh.AddVert(center+(b+d+n)*unit,color,Vector2.zero);
                mesh.AddVert(center+(b+d-n)*unit,color,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);
                mesh.AddTriangle(i,i+2,i+3);
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                Line(0,46,39*sign,24,3);
                Line(39*sign,24,39*sign,-19,3);
                Line(39*sign,-19,0,-46,3);
            }
            switch(symbol)
            {
                case 0: // heartbeat
                    Line(-28,0,-15,0); Line(-15,0,-6,20); Line(-6,20,5,-21);
                    Line(5,-21,14,0); Line(14,0,27,0); break;
                case 1: case 7: // spanner
                    Line(-17,-17,7,7,11); Line(1,7,1,18); Line(1,18,7,24);
                    Line(7,1,18,1); Line(18,1,24,7); break;
                case 2: // lightning
                    Line(9,23,-13,-2,10); Line(-13,-2,12,2,8); Line(12,2,-9,-23,10); break;
                case 3: // crate
                    Line(-21,12,21,12); Line(-21,-16,21,-16);
                    Line(-21,12,-21,-16); Line(21,12,21,-16); Line(-7,12,-7,-2); Line(7,12,7,-2); break;
                case 4: case 6:
                    Line(-17,0,17,0,13); Line(0,-17,0,17,13); break;
                case 5: // two ranks
                    for(int y=17;y>=0;y-=17)
                    { Line(-20,y-12,0,y,7); Line(0,y,20,y-12,7); }
                    break;
                default:
                    for(int i=0;i<5;i++)
                    {
                        float a=i*Mathf.PI*.4f,b=a+Mathf.PI*.8f;
                        Line(22*Mathf.Sin(a),22*Mathf.Cos(a),22*Mathf.Sin(b),22*Mathf.Cos(b),5);
                    }
                    break;
            }
        }
    }
}
