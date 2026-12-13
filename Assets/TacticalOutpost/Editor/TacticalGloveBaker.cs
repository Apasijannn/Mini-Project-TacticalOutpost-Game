using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Outpost.EditorTools
{
    /// <summary>Paint the shared left/right UV islands in bind-pose wrist coordinates.</summary>
    public static class TacticalGloveBaker
    {
        const string Folder = "Assets/TacticalOutpost/Gameplay/Materials/Gloves";
        const int Size = 1024;
        const float Tiling = 5f;
        static readonly Vector2 Offset = new Vector2(-1.66f, -1.59f);

        public static Material Bake(SkinnedMeshRenderer skin, out bool[] covered)
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var mesh = skin.sharedMesh;
            var bones = skin.bones; var bind = mesh.bindposes; var weights = mesh.boneWeights;
            var vertices = mesh.vertices; var uv = mesh.uv; var indices = mesh.triangles;
            var points = new Vector3[vertices.Length];
            covered = new bool[vertices.Length];
            int left = Array.FindIndex(bones, b => b.name == "Wrist_L");
            int right = Array.FindIndex(bones, b => b.name == "Wrist_R");
            for (int i = 0; i < vertices.Length; i++)
            {
                string bone = bones[weights[i].boneIndex0].name;
                if (!bone.StartsWith("Wrist") && !bone.Contains("Finger") && !bone.StartsWith("Elbow")) continue;
                bool isLeft = bone.EndsWith("_L");
                // x: along hand, y: towards thumb, z: back of hand. Millimetres.
                Vector3 p = bind[isLeft ? left : right].MultiplyPoint3x4(vertices[i]);
                p = Vector3.Scale(p, new Vector3(1,-1,-1)) * (isLeft ? 1000f : -1000f);
                points[i] = p;
                // The artist split the UVs exactly at the cuffs. Skin weights span several
                // rings there; a weight or distance threshold makes a zigzag fabric edge.
                covered[i] = uv[i].x < .6f;
            }

            var cloth = new Color32[Size * Size];
            var relief = new Color32[cloth.Length];
            for (int i = 0; i < cloth.Length; i++)
            {
                cloth[i] = new Color32(52, 59, 55, 120);
                relief[i] = new Color32(120,120,120,255);
            }
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i+1], c = indices[i+2];
                if (!covered[a] || !covered[b] || !covered[c]) continue;
                Paint((Tiling*uv[a]+Offset)*Size, (Tiling*uv[b]+Offset)*Size, (Tiling*uv[c]+Offset)*Size,
                    points[a], points[b], points[c], cloth, relief);
            }
            var albedo = SaveMap("FieldGlove", cloth, false);
            var normal = SaveMap("FieldGloveHeight", relief, true);
            const string path = Folder + "/FieldGlove.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", Vector2.one * Tiling);
            mat.SetTextureOffset("_BaseMap", Offset);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 0.43f);
            mat.SetFloat("_Smoothness", 0.62f);
            mat.SetFloat("_SmoothnessTextureChannel", 1f);
            mat.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static void Paint(Vector2 a, Vector2 b, Vector2 c, Vector3 p, Vector3 q, Vector3 r,
            Color32[] cloth, Color32[] relief)
        {
            var min = Vector2.Min(a, Vector2.Min(b,c)); var max = Vector2.Max(a, Vector2.Max(b,c));
            float area = Cross(b-a,c-a);
            if (Mathf.Abs(area) < 0.001f) return;
            for (int y = Mathf.Max(0,(int)min.y); y <= Mathf.Min(Size-1,(int)max.y); ++y)
            for (int x = Mathf.Max(0,(int)min.x); x <= Mathf.Min(Size-1,(int)max.x); ++x)
            {
                var d = new Vector2(x + .5f, y + .5f) - a;
                float u = Cross(d,c-a) / area, v = Cross(b-a,d) / area;
                if (u < 0 || v < 0 || u+v > 1) continue;
                Vector3 point = p + (q-p)*u + (r-p)*v;
                float along = point.x, side = point.y, back = point.z;
                bool cuff = along < 27f;
                float weave = Mathf.Sin((x+y)*1.6f) * Mathf.Sin((x-y)*.77f);
                var color = cuff ? new Color32(35,40,39,105) : new Color32(62,70,61,89);
                int height = 107;
                // Reinforced palm and fingertip caps, four separate dorsal pads.
                float knuckle = along + Mathf.Max(0, -side - 12f)*.41f;
                float lane = Mathf.Repeat(side + 10f, 21f) - 10.5f;
                float pad = Mathf.Max(Mathf.Abs(knuckle-85f)-13f, Mathf.Abs(lane)-8.5f);
                if (!cuff && (back < -3f || knuckle > 146f))
                {
                    color = new Color32(36,40,40,122); height = 130;
                }
                else if (back > 3f && pad < 1f)
                {
                    color = new Color32(27,32,33,177);
                    height = Mathf.RoundToInt(Mathf.Lerp(110,198,Mathf.Clamp01(-pad*.55f)));
                }
                // Double rows of lockstitch, and a small woven identification tab.
                bool seam = Mathf.Abs(along - 3f)<.9f || Mathf.Abs(along-24f)<.85f ||
                    (back>0 && (Mathf.Abs(knuckle - 63f)<1f || Mathf.Abs(knuckle-109f)<1f));
                if (seam && Mathf.Repeat(side+back,5f)<3.3f)
                {
                    color = new Color32(126,119,95,105); height = 165;
                }
                if (back > 6 && Mathf.Abs(along - 14f) < 8f && Mathf.Abs(side+3f) < 18f)
                {
                    color = new Color32(18,22,24,137); height = 162;
                    if (Mathf.Abs(along - 14f)<4.8f && Mathf.Abs(side+3f)<11f && Mathf.Repeat(side+along*.42f,7f)<3.8f)
                        color = new Color32(201,139,56,119);
                }
                int k = y*Size+x, shade = Mathf.RoundToInt(weave*9f);
                cloth[k] = new Color32((byte)(color.r+shade), (byte)(color.g+shade), (byte)(color.b+shade), color.a);
                byte h = (byte)(height+shade);
                relief[k] = new Color32(h,h,h,255);
            }
        }

        static Texture2D SaveMap(string name, Color32[] colors, bool normal)
        {
            string path = Folder + "/" + name + ".png";
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(colors); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = !normal;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.convertToNormalmap = normal;
            importer.heightmapScale = .055f;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
