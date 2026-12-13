using System.IO;
using UnityEditor;
using UnityEngine;

namespace Outpost.EditorTools
{
    internal static class CharacterTexture
    {
        internal static Texture2D Save(string path, Color32[] data, int size, bool srgb = false, float height = 0f)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, !srgb);
            texture.SetPixels32(data);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = height > 0f ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb;
            importer.convertToNormalmap = height > 0f;
            if (height > 0f) importer.heightmapScale = height;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
