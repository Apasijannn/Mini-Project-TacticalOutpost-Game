using System.IO;
using UnityEditor;
using UnityEngine;

namespace Outpost.EditorTools
{
    public static class ViperMotionBaker
    {
        const string DirectoryPath = "Assets/TacticalOutpost/Gameplay/Resources/Character/Viper";

        struct Key
        {
            public float time;
            public Vector3 torsoPosition, torsoEuler, weaponPosition, weaponEuler;
            public Key(float t, Vector3 tp, Vector3 te, Vector3 wp, Vector3 we)
            { time = t; torsoPosition = tp; torsoEuler = te; weaponPosition = wp; weaponEuler = we; }
        }

        public static void Bake()
        {
            Directory.CreateDirectory(DirectoryPath);
            AssetDatabase.Refresh();
            BakeClip("ViperAlert", true,
                K(0f, 0f, 0f, 0f, 0f, 0f), K(.25f, 0f, .008f, .35f, .001f, 0f),
                K(.5f, 0f, .012f, .65f, -.001f, 0f), K(.75f, 0f, .006f, .25f, 0f, 0f), K(1f, 0f, 0f, 0f, 0f, 0f));
            BakeClip("ViperWalk", true,
                K(0f, 0f, 0f, 0f, 0f, 0f), K(.25f, -.012f, .005f, -1.4f, .012f, -.006f),
                K(.5f, 0f, -.002f, 0f, 0f, .004f), K(.75f, .012f, .005f, 1.4f, -.012f, -.006f), K(1f, 0f, 0f, 0f, 0f, 0f));
            BakeClip("ViperRun", true,
                K(0f, 0f, 0f, 0f, 0f, 0f), K(.25f, -.022f, .012f, -2.8f, .026f, -.014f),
                K(.5f, 0f, -.005f, 0f, 0f, .009f), K(.75f, .022f, .012f, 2.8f, -.026f, -.014f), K(1f, 0f, 0f, 0f, 0f, 0f));
            BakeClip("ViperRecoil", false,
                K(0f, 0f, 0f, 0f, 0f, 0f), K(.12f, new Vector3(0f, -.018f, 0f), new Vector3(-2.4f, 0f, 0f), new Vector3(0f, .03f, -.105f), new Vector3(-12f, 0f, 1.8f)),
                K(.3f, new Vector3(0f, -.01f, 0f), new Vector3(-1.3f, 0f, 0f), new Vector3(0f, .018f, -.06f), new Vector3(-6f, 0f, .8f)),
                K(.62f, new Vector3(0f, 0f, 0f), new Vector3(.2f, 0f, 0f), new Vector3(0f, 0f, -.012f), new Vector3(-1.2f, 0f, .2f)), K(1f, 0f, 0f, 0f, 0f, 0f));
            BakeClip("ViperRepair", true,
                K(0f, 0f, 0f, 0f, 0f, 0f),
                K(.2f, new Vector3(.003f, -.003f, 0f), new Vector3(2.8f, 0f, 0f), new Vector3(0f, -.012f, 0f), new Vector3(4f, 0f, -1.2f)),
                K(.5f, new Vector3(-.004f, .004f, 0f), new Vector3(4.2f, 0f, 0f), new Vector3(0f, -.02f, 0f), new Vector3(6f, 0f, 1.8f)),
                K(.8f, new Vector3(.003f, -.003f, 0f), new Vector3(2.8f, 0f, 0f), new Vector3(0f, -.012f, 0f), new Vector3(4f, 0f, -1.2f)), K(1f, 0f, 0f, 0f, 0f, 0f));
            BakeClip("ViperFall", false,
                K(0f, 0f, 0f, 0f, 0f, 0f),
                K(.18f, new Vector3(0f, -.025f, 0f), new Vector3(-5f, 0f, 0f), new Vector3(0f, -.025f, 0f), new Vector3(-9f, 0f, 1f)),
                K(.48f, new Vector3(0f, -.045f, 0f), new Vector3(-13f, 0f, 0f), new Vector3(0f, -.08f, 0f), new Vector3(-27f, 0f, 5f)),
                K(.76f, new Vector3(0f, -.052f, 0f), new Vector3(-16f, 0f, 0f), new Vector3(0f, -.12f, 0f), new Vector3(-35f, 0f, 8f)),
                K(1f, new Vector3(0f, -.052f, 0f), new Vector3(-16f, 0f, 0f), new Vector3(0f, -.12f, 0f), new Vector3(-35f, 0f, 8f)));
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static Key K(float t, float px, float py, float rx, float ry, float rz) =>
            new Key(t, new Vector3(px, py, 0f), new Vector3(rx, ry, rz), Vector3.zero, Vector3.zero);

        static Key K(float t, Vector3 torsoPosition, Vector3 torsoEuler, Vector3 weaponPosition, Vector3 weaponEuler) =>
            new Key(t, torsoPosition, torsoEuler, weaponPosition, weaponEuler);

        static void BakeClip(string name, bool loop, params Key[] keys)
        {
            var clip = new CharacterMotionClip(name, 1f);
            clip.Track("TorsoMotion", System.Array.ConvertAll(keys, k =>
                new CharacterMotionClip.Key(k.time, k.torsoPosition, k.torsoEuler)));
            clip.Track("WeaponMotion", System.Array.ConvertAll(keys, k =>
                new CharacterMotionClip.Key(k.time, k.weaponPosition, k.weaponEuler)));
            clip.Save(DirectoryPath, loop);
        }
    }
}
