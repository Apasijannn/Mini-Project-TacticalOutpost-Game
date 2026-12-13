using System;
using UnityEditor;
using UnityEngine;

namespace Outpost.EditorTools
{
    // Preserve the artist's anatomy and tangent normals. URP Lit layers the finer skin
    // detail only on the exposed arms, without splitting the torso into more draw calls.
    internal static class ForearmDetailBaker
    {
        const string Folder = "Assets/TacticalOutpost/Gameplay/Materials/Operator/";
        const int Size = 1024;
        const int MaskSize = 512;
        const float Tiling = 5.5f;
        static readonly Vector2 Offset = new Vector2(-3.91f, -.81f);

        internal static Material Bake(SkinnedMeshRenderer original, BoneWeight[] weights, int[] triangles)
        {
            var color = new Color32[Size * Size];
            var relief = new Color32[color.Length];
            PaintSkin(color, relief);
            var mask = SkinMask(original, weights, triangles);
            var detail = CharacterTexture.Save(Folder + "ForearmTone.png", color, Size);
            var normal = CharacterTexture.Save(Folder + "ForearmGrain.png", relief, Size, height: .018f);
            var coverage = CharacterTexture.Save(Folder + "ForearmMask.png", mask, MaskSize);
            const string path = Folder + "OperatorSkin.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(original.sharedMaterial);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.CopyPropertiesFromMaterial(original.sharedMaterial);
            material.SetTexture("_DetailMask", coverage);
            material.SetTexture("_DetailAlbedoMap", detail);
            material.SetTextureScale("_DetailAlbedoMap", Vector2.one * Tiling);
            material.SetTextureOffset("_DetailAlbedoMap", Offset);
            material.SetTexture("_DetailNormalMap", normal);
            material.SetFloat("_DetailNormalMapScale", .28f);
            material.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(material);
            return material;
        }

        static void PaintSkin(Color32[] color, Color32[] relief)
        {
            var random = new System.Random(491);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // The shared arm island runs from the cuff at u=.07 to the shirt at u=.94.
                float u = (x + .5f) / Size, v = (y + .5f) / Size;
                float broad = Mathf.PerlinNoise(7f*u, 6f*v) - .5f;
                float mottling = Mathf.PerlinNoise(31f*u, 29f*v) - .5f;
                float grain = Mathf.PerlinNoise(195f*u, 227f*v) - .5f;
                float pore = (float)random.NextDouble() - .5f;
                float crease = u + .016f * Mathf.Sin(9f*v) + .005f*mottling;
                float cuff = Mathf.Clamp01((.16f - crease) * 11f);
                float folds = Mathf.Max(0f, Mathf.Cos(crease*270f)) * Mathf.Clamp01((.23f-crease)*9f);
                float variation = 13f*broad + 15f*mottling + 10f*grain + 5f*pore - 5f*folds - 17f*cuff;
                // Neutral detail albedo is 0.5 linear; keep the lit side warm, not white.
                int i = y*Size+x;
                color[i] = new Color32((byte)(106f+variation), (byte)(97f+variation-6f*mottling),
                    (byte)(90f+variation-4f*broad), 255);
                byte h = (byte)(128f + 16f*grain + 10f*pore - 12f*folds);
                relief[i] = new Color32(h,h,h,255);
            }

            // Fine, irregular shafts following the arm rather than isotropic noise.
            for (int n = 0; n < 1850; n++)
            {
                int x = random.Next(28, Size-30), y = random.Next(30, Size-30);
                float growth = Mathf.Clamp01((y/(float)Size - .26f)*3.4f);
                float angle = (float)random.NextDouble() * 1.6f - .8f;
                int length = random.Next(4,21);
                for (int j = 0; j < length; j++)
                {
                    float t = j/(float)length;
                    int pixel = (y + Mathf.RoundToInt(j * (angle + t*.21f))) * Size + x + j;
                    color[pixel] = Color32.Lerp(color[pixel], new Color32(32,24,20,255), growth * .34f * (1f - t));
                }
            }
        }

        // The mesh has separate UV islands at the wrist and sleeve. Traverse triangle
        // connectivity, not bone dominance: the shirt and bare arm share shoulder weights.
        static Color32[] SkinMask(SkinnedMeshRenderer original, BoneWeight[] weights, int[] triangles)
        {
            var uv = original.sharedMesh.uv;
            var bones = original.bones;
            int elbow = Array.FindIndex(bones, b => b.name == "Elbow_L");
            var island = Array.ConvertAll(weights, w => w.boneIndex0 == elbow);
            bool expanded;
            do
            {
                expanded = false;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                    if (island[a] == island[b] && island[b] == island[c]) continue;
                    island[a] = island[b] = island[c] = true;
                    expanded = true;
                }
            } while (expanded);

            var mask = new Color32[MaskSize*MaskSize];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (!island[triangles[i]]) continue;
                Vector2 a = uv[triangles[i]]*MaskSize, b = uv[triangles[i+1]]*MaskSize, c = uv[triangles[i+2]]*MaskSize;
                var min = Vector2.Min(a, Vector2.Min(b,c)); var max = Vector2.Max(a, Vector2.Max(b,c));
                float area = Cross(b-a,c-a);
                if (Mathf.Abs(area) < .0001f) continue;
                for (int y = (int)min.y; y <= max.y; ++y)
                for (int x = (int)min.x; x <= max.x; ++x)
                {
                    Vector2 d = new Vector2(x+.5f,y+.5f) - a;
                    float u = Cross(d,c-a)/area, v = Cross(b-a,d)/area;
                    if (u < 0f || v < 0f || u + v > 1f) continue;
                    // One texel of bleed keeps bilinear filtering off the UV seam.
                    for (int row = y-1; row <= y+1; row++)
                    for (int col = x-1; col <= x+1; col++) mask[row*MaskSize+col] = new Color32(0,0,0,255);
                }
            }
            return mask;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
