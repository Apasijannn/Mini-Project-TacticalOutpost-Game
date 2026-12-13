using System.IO;
using Outpost.Player;
using UnityEditor;
using UnityEngine;
using Key = Outpost.EditorTools.CharacterMotionClip.Key;

namespace Outpost.EditorTools
{
    public static class FirstPersonMotionBaker
    {
        const string Folder = "Assets/TacticalOutpost/Gameplay/Resources/Character/Operator";

        [MenuItem("Tactical Outpost/Character/Bake Motion Clips")]
        public static void Bake()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            BakeSet(WeaponKind.Rifle);
            BakeSet(WeaponKind.Pistol);
            ViperMotionBaker.Bake();
            AssetDatabase.SaveAssets();
            Debug.Log("[BAKE] Authored player and VIPER animation clips");
        }

        // Keys use normalized time and millimetres, so reload still follows each gameplay timer.
        static Key K(float time, float x=0, float y=0, float z=0, float pitch=0, float yaw=0, float roll=0) =>
            new Key(time, new Vector3(x,y,z)*.001f, new Vector3(pitch,yaw,roll));

        static void BakeSet(WeaponKind kind)
        {
            bool side = kind == WeaponKind.Pistol;
            void Write(string action, float seconds, bool loop, Key[] item, params Key[] shoulders)
            {
                var clip = new CharacterMotionClip(kind + action, seconds);
                clip.Track("WeaponMotion", item);
                clip.Track("TorsoMotion", shoulders);
                clip.Save(Folder, loop);
            }
            float amp = side ? 1.2f : 1f;
            Write("Idle", side ? 3.65f : 3.95f, true,
                new[] { K(0), K(.18f,-1,1.1f,.7f,-.11f,-.12f,.06f), K(.41f,-1.6f,3.4f*amp,1.9f,-.26f,-.16f,.24f),
                    K(.54f,.2f,3f,1.3f,-.21f,.08f,.18f), K(.81f,1.3f,-1,-.7f,.15f,.16f,-.21f), K(1) },
                K(0), K(.4f,0,4,2), K(.8f,0,-1,-1), K(1));
            Write("Walk", .8f, true,
                new[] { K(0,-6,-3,0,.4f,-.6f,-.85f), K(.12f,-4,-7,-3,.7f,-.38f,-.42f),
                    K(.31f,3,5,4,-.63f,.5f,.71f), K(.5f,6,-3,0,.4f,.6f,.85f), K(.62f,4,-7,-3,.7f,.38f,.42f),
                    K(.81f,-3,5,4,-.63f,-.5f,-.71f), K(1,-6,-3,0,.4f,-.6f,-.85f) },
                K(0,-8,-3,1), K(.25f,0,4*amp,5), K(.5f,8,-3,1), K(.75f,0,4*amp,5), K(1,-8,-3,1));
            Write("Sprint", .58f, true, side ? new[] {
                    K(0,21,-58,-23,18,-16,14), K(.21f,43,-39,-48,12,-14,20), K(.5f,64,-72,-70,21,-9,28),
                    K(.76f,42,-48,-40,15,-11,22), K(1,21,-58,-23,18,-16,14) }
                : new[] { K(0,4,-40,-21,10,-27,-13), K(.22f,23,-18,-17,6,-24,-8), K(.5f,48,-51,-24,12,-20,-5),
                    K(.76f,26,-22,-14,7,-21,-10), K(1,4,-40,-21,10,-27,-13) },
                K(0,-14,-8,-14), K(.25f,0,1,2), K(.5f,14,-16,-6), K(.75f,0,-3,-4), K(1,-14,-8,-14));
            Write("Jump", .62f, false,
                new[] { K(0), K(.19f,2,-32*amp,-7,4,1,-3), K(.49f,-5,16,6,-3,-1,-4), K(1,7,22,-7,-3,1,-7) },
                K(0), K(.22f,0,-17,-6), K(1,-6,12,4));
            Write("Land", .31f, false,
                new[] { K(0), K(.28f,4,-39*amp,-16,5,-1,2), K(.66f,-1,8,3,-1,0,-.8f), K(1) },
                K(0), K(.28f,1,-22,-4), K(.7f,0,5,1), K(1));
            Write("Aim", .125f, false,
                new[] { K(0), K(.4f,side ? 2 : 6,-5,-7,1,-.6f,side ? 3 : -3), K(.82f,-1,1,2,-.3f,.1f,.35f), K(1) },
                K(0), K(.45f,-6,3,9), K(1,side ? -3 : -8,side ? 22 : 14,side ? 22 : 12));
            Write("Equip", .32f, false,
                new[] { K(0,side ? 54 : 27,-184,-47,32,-12,side ? 21 : -21), K(.38f,21,-48,-13,10,-7,-8),
                    K(.71f,-3,7,4,-1.4f,.8f,1.1f), K(1) }, K(0,8,-42,-14), K(.67f,0,6,0), K(1));
            Write("Holster", .16f, false,
                new[] { K(0), K(.3f,5,-17,-5,5,-3,side ? 5 : -6), K(1,45,-208,-45,42,-19,side ? 28 : -22) },
                K(0), K(.5f,3,-9,-8), K(1,12,-52,-20));
            Write("Inspect", side ? 2.12f : 2.47f, false, side ? new[] {
                    K(0), K(.13f,19,11,-19,-8,-14,8), K(.32f,33,94,-22,-17,-52,26),
                    K(.47f,36,91,-30,-13,-55,22), K(.67f,-24,62,-14,-19,17,-26), K(.8f,-21,51,-9,-13,15,-24),
                    K(.94f,1,-5,-2,2,0,3), K(1) }
                : new[] { K(0), K(.12f,3,24,10,-4,-11,-6), K(.28f,12,102,46,-15,-42,-13),
                    K(.46f,19,88,39,-11,-45,-17), K(.65f,-41,77,51,4,-15,34), K(.79f,-47,67,47,7,-12,29),
                    K(.94f,1,-6,-4,2,0,-2), K(1) },
                K(0), K(.28f,4,24,19), K(.48f,9,26,21), K(.68f,-14,16,25), K(.87f,-8,7,4), K(1));
            Reload(kind, side);
        }

        static void Reload(WeaponKind kind, bool side)
        {
            var clip = new CharacterMotionClip(kind + "Reload", side ? 1.55f : 2.1f);
            clip.Track("WeaponMotion", side ? new[] { K(0), K(.14f,28,49,-5,-8,-8,-13), K(.29f,29,128,26,-17,-25,-34),
                K(.49f,43,152,47,-21,-28,-41), K(.64f,26,133,39,-16,-23,-35), K(.72f,25,135,21,-19,-23,-32),
                K(.84f,14,45,0,-8,-10,-11), K(.95f,2,-7,-2,1.1f,0,1), K(1) }
                : new[] { K(0), K(.13f,6,50,24,-5,-9,-13), K(.28f,-14,93,64,-12,-23,-26),
                    K(.47f,3,132,82,-16,-23,-31), K(.61f,-9,129,77,-14,-27,-23), K(.73f,-15,118,62,-15,-25,-25),
                    K(.84f,-4,53,25,-6,-10,-9), K(.94f,1,-6,-2,1,0,2), K(1) });
            clip.Track("MagazineMotion", side ? new[] { K(0), K(.27f), K(.4f,-4,-115,-21,-6,-4,3),
                    K(.5f,-39,-179,-27,-12,-9,-5), K(.61f,-4,-104,-18,-3,0,2), K(.7f), K(1) }
                : new[] { K(0), K(.28f), K(.37f,-3,-76,9,-8,0,2), K(.48f,-48,-162,26,-17,-8,-8),
                    K(.55f,-37,-148,17,-13,-9,-4), K(.66f,-2,-65,5,-5,-2,1), K(.715f), K(1) });
            // Zero offsets across the contact interval lock every joint to the magazine.
            clip.Track("SupportMotion", K(0), K(.06f), K(.155f,-42,-22,side ? -10 : 14), K(.26f),
                K(.73f), K(.84f,-41,-26,side ? 4 : 13), K(.93f), K(1));
            clip.Save(Folder, false);
        }
    }
}
