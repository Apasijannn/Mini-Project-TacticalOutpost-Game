// Authoring tool for Assets/Scenes/Final/BlackoutCity.unity (map Final Operation).
// Run in a open editor: unity command run_script --file Tools/SceneAuthoring/BlackoutCityBuilder.cs --entry BlackoutCityBuilder.Base
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static partial class BlackoutCityBuilder
{
    public const string ScenePath = "Assets/Scenes/Final/BlackoutCity.unity";
    const string Demo = "Assets/Versatile Studio Assets/Demo City By Versatile Studio/Prefabs/";
    // Junction of the source city that becomes the generator square. The city is turned 180 degrees so its
    // three streets match the North / West / South approaches and the plaza between the towers faces East.
    static readonly Vector3 Junction = new Vector3(-36f, 0f, -83f);

    public static string Base()
    {
        // The asset prefab only holds the streets; the demo scene holds the dressed city, so copy that.
        System.IO.Directory.CreateDirectory("Assets/Scenes/Final");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var demo = EditorSceneManager.OpenScene("Assets/Versatile Studio Assets/Demo City By Versatile Studio/Scenes/demo_city_night.unity", OpenSceneMode.Additive);
        EditorSceneManager.SetActiveScene(scene);
        var city = new GameObject("City");
        foreach (var root in demo.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<MeshRenderer>(true) == null) continue;
            EditorSceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetParent(city.transform, true);
        }
        EditorSceneManager.CloseScene(demo, true);
        foreach (var t in city.GetComponentsInChildren<Transform>(true))
            if (t != null && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) PrefabUtility.UnpackPrefabInstance(t.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var c in city.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        city.transform.rotation = Quaternion.Euler(0, 180, 0);
        city.transform.position = new Vector3(Junction.x, 0, Junction.z);

        foreach (var l in city.GetComponentsInChildren<Light>(true))
        {
            var extra = l.GetComponent<UniversalAdditionalLightData>();
            if (extra) Object.DestroyImmediate(extra);
            Object.DestroyImmediate(l);
        }
        var log = new System.Text.StringBuilder();
        // The source nests every prop under road meshes; flatten into readable groups so trimming one never removes another.
        var groups = new Dictionary<string, Transform>();
        Transform Group(string n) { if (!groups.TryGetValue(n, out var t)) { t = groups[n] = new GameObject(n).transform; t.SetParent(city.transform, false); } return t; }
        foreach (var r in city.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name.ToLowerInvariant();
            r.transform.SetParent(Group(n.StartsWith("city_part") ? "Streets" : n.Contains("house") || n.Contains("office") || n.Contains("basement") || n.Contains("factory") ? "Buildings"
                : n.StartsWith("tree") || n.StartsWith("hedge") ? "Greenery" : n.StartsWith("lamp") || n.StartsWith("building_lamp") ? "City lamps" : "Street furniture"), true);
        }
        foreach (Transform t in city.transform.Cast<Transform>().ToList()) if (!groups.ContainsValue(t)) Object.DestroyImmediate(t.gameObject);
        foreach (var r in city.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            string n = r.name.ToLowerInvariant();
            var b = r.bounds;
            float d = new Vector2(b.center.x, b.center.z).magnitude;
            bool ground = n.StartsWith("city_part"), building = n.Contains("house") || n.Contains("office") || n.Contains("basement") || n.Contains("factory");
            float keep = ground ? 700 : building ? 520 : n.StartsWith("tree") ? 190 : n.StartsWith("highway") ? 600 : 125;
            float near = new Vector2(Mathf.Max(0, Mathf.Abs(b.center.x) - b.extents.x), Mathf.Max(0, Mathf.Abs(b.center.z) - b.extents.z)).magnitude;
            if ((ground ? near : d) > keep || n.StartsWith("quad")) { Object.DestroyImmediate(r.gameObject); continue; }
            var go = r.gameObject;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            if (near > 120) continue;
            var mf = go.GetComponent<MeshFilter>();
            if (ground || building || n.StartsWith("fence") || n.StartsWith("concrete"))
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                go.layer = ground ? 13 : 0;
                if (ground) log.AppendLine(go.name + " verts=" + mf.sharedMesh.vertexCount + " sub=" + string.Join(",", r.sharedMaterials.Select(m => m.name)) + " " + b);
            }
            else if (n.StartsWith("bench") || n.StartsWith("hedge")) go.AddComponent<BoxCollider>();
            else if (n.StartsWith("lamp_pole") || n.StartsWith("tree"))
            {
                var c = go.AddComponent<CapsuleCollider>();
                float s = go.transform.lossyScale.y;
                c.center = new Vector3(0, 2f / s, 0); c.height = 4f / s; c.radius = (n.StartsWith("tree") ? .35f : .18f) / s;
            }
        }
        // MeshRenderer bounds need a physics sync before raycasting the junction height.
        Physics.SyncTransforms();
        float y = Ground(Vector3.zero, 13);
        city.transform.position += Vector3.down * y;
        Physics.SyncTransforms();
        System.IO.Directory.CreateDirectory("Assets/Scenes/Final");
        EditorSceneManager.SaveScene(scene, ScenePath);
        foreach (var g in city.GetComponentsInChildren<Renderer>(true).GroupBy(r => System.Text.RegularExpressions.Regex.Replace(r.name, @"[ _]*\(?\d+\)?$", "")).OrderByDescending(g => g.Count())) log.Append(g.Key + " " + g.Count() + "; ");
        return log + "junction y " + y + " renderers " + city.GetComponentsInChildren<Renderer>(true).Length;
    }

    const string Out3 = "Assets/TacticalOutpost/Prefabs/City/";

    /// The vehicle packs ship rigged, scripted prefabs with 150+ renderers. The map needs parked wrecks: one mesh, box colliders, no scripts.
    public static string Vehicles()
    {
        System.IO.Directory.CreateDirectory(Out3);
        string E = "Assets/ThirdParty/Environment/";
        var log = new System.Text.StringBuilder();
        Material Burnt(string name, Material src)
        {
            string path = Out3 + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(src);
            m.SetColor("_BaseColor", new Color(.62f, .42f, .31f)); m.SetFloat("_Smoothness", .22f); m.SetFloat("_Metallic", 0);
            m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(m);
            return m;
        }
        void Make(string name, GameObject source, System.Func<Renderer, int, Material> pick)
        {
            var go = Object.Instantiate(source, Vector3.zero, Quaternion.identity);
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer sk) { mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; sk.BakeMesh(mesh, true); }
                else if (r is MeshRenderer) mesh = r.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null) continue;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var mat = pick(r, i);
                    if (mat == null) continue;
                    if (!byMat.TryGetValue(mat, out var list)) byMat[mat] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = r.localToWorldMatrix });
                }
            }
            var parts = new List<CombineInstance>();
            foreach (var kv in byMat)
            {
                var part = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                part.CombineMeshes(kv.Value.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            }
            var full = new Mesh { name = name + "_Mesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            full.CombineMeshes(parts.ToArray(), false, false);
            var off = new Vector3(full.bounds.center.x, full.bounds.min.y, full.bounds.center.z);
            full.vertices = full.vertices.Select(v => v - off).ToArray(); full.RecalculateBounds();
            full.uv3 = null; full.uv4 = null; full.colors = null;
            MeshUtility.SetMeshCompression(full, ModelImporterMeshCompression.Medium);
            string meshPath = Out3 + name + "_Mesh.asset";
            var kept = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (kept == null) AssetDatabase.CreateAsset(full, meshPath); else { EditorUtility.CopySerialized(full, kept); EditorUtility.SetDirty(kept); }
            AssetDatabase.SaveAssets(); full = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            Object.DestroyImmediate(go);
            foreach (bool burnt in new[] { false, true })
            {
                var o = new GameObject(name + (burnt ? "_Burnt" : ""));
                o.AddComponent<MeshFilter>().sharedMesh = full;
                o.AddComponent<MeshRenderer>().sharedMaterials = byMat.Keys.Select(m => burnt ? Burnt(m.name + "_Burnt", m) : m).ToArray();
                // Hull of the real body: the roof, bonnet and bed carry the player instead of a box at 60% height.
                var hull = o.AddComponent<MeshCollider>(); hull.sharedMesh = full; hull.convex = true;
                PrefabUtility.SaveAsPrefabAsset(o, Out3 + o.name + ".prefab"); Object.DestroyImmediate(o);
            }
            log.AppendLine(name + " tris=" + full.triangles.Length / 3 + " sub=" + full.subMeshCount + " size=" + full.bounds.size + " mats=" + string.Join(",", byMat.Keys.Select(m => m.name)));
        }
        Make("CityPickup", AssetDatabase.LoadAssetAtPath<GameObject>(E + "DoomsdayPickup/Prefabs/P_RSG_Crossroad_Pickup_Clean_URP.prefab"), (r, i) => r.sharedMaterials[Mathf.Min(i, r.sharedMaterials.Length - 1)]);
        var bike = AssetDatabase.FindAssets("t:Model", new[] { E + "Motorcycle" }).Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).First();
        var mats = AssetDatabase.FindAssets("t:Material", new[] { E + "Motorcycle" }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).ToList();
        log.AppendLine("bike mats " + string.Join(",", mats.Select(m => m.name + ":" + m.shader.name)));
        Make("CityBike", bike, (r, i) => { var n = r.sharedMaterials[Mathf.Min(i, r.sharedMaterials.Length - 1)]; string key = n != null && n.name.ToLower().Contains("engine") ? "Engine" : "Body"; return mats.FirstOrDefault(m => m.name.Contains(key)); });
        AssetDatabase.SaveAssets();
        foreach (var f in System.IO.Directory.GetFiles(Out3).Where(f => f.EndsWith("_Mesh.asset")).Concat(System.IO.Directory.GetFiles(Out3, "City*.prefab"))) AssetDatabase.ImportAsset(f.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
        return log.ToString();
    }

    public static float Ground(Vector3 p, int layer = 13)
    {
        return Physics.Raycast(new Vector3(p.x, 200, p.z), Vector3.down, out var h, 400, 1 << layer) ? h.point.y : float.NaN;
    }

    // ------------------------------------------------------------------ dressing

    const string R = "Assets/RPG_FPS_game_assets_industrial/", War = "Assets/Sector Warzone/", Def = "Assets/ThirdParty/Environment/DefenseLine/Prefabs/P_rsg_military_";
    const string Jersey1 = War + "Concrete Barriers/Prefabs/PRE_Concrete Barrier_1.prefab", Jersey2 = War + "Concrete Barriers/Prefabs/PRE_Concrete Barrier_2.prefab", Jersey3 = War + "Concrete Barriers/Prefabs/PRE_Concrete Barrier_3.prefab";
    const string Sand = Def + "sandbox_01.prefab", Hog = Def + "antitank_hedgehog_01.prefab", Wire = Def + "barbed_wire_01.prefab", Block = Def + "concret_block_01.prefab";
    const string Box1 = R + "Containers/Cargo_container_v1/Cargo_container_v1_LD1close.prefab", Box2 = R + "Containers/Cargo_container_v1/Cargo_container_v1_LD2close.prefab", BoxOpen = R + "Containers/Cargo_container_v1/Cargo_container_v1_LD1open.prefab";
    const string Dump = R + "Dumpsters/Dumpsters_v1/Dumpsters_v1_garbadge.prefab", DumpE = R + "Dumpsters/Dumpsters_v1/Dumpsters_v1_empty.prefab";
    const string Genset = R + "Other_props/Generators/Generator_v1/Generator_v1.prefab", EBox = R + "Other_props/Electric_box/Electric_box_v1/Electric_box_v1.prefab", EBox2 = R + "Other_props/Electric_box/Electric_box_v2/Electric_box_v2.prefab";
    const string Bags = R + "Other_props/Palets/Bags_on_pallet_v1/Bags_on_pallet_v1_1.prefab", Bags2 = R + "Other_props/Palets/Bags_on_pallet_v1/Bags_on_pallet_v1_2.prefab", Pal = R + "Other_props/Palets/Palet_v1/Palet_v1_single.prefab", PalSet = R + "Other_props/Palets/Palet_v1/Palet_v1_set.prefab";
    const string Crate = R + "Boxes/Wooden_box_v1/Wooden_box_v1_LD1.prefab", Crate2 = R + "Boxes/Wooden_box_v1/Wooden_box_v1_LD1square.prefab", Drum = R + "Barrels/Barrel_v1/Barrel_v1_LD1.prefab", Drum2 = R + "Barrels/Barrel_v3/Barrel_v3_single.prefab", Drum4 = R + "Barrels/Barrel_v2/Barrel_v2_quadro.prefab";
    const string FireA = "Assets/TacticalOutpost/Prefabs/BurningBarrels/BurningBarrel_Military.prefab", FireB = "Assets/TacticalOutpost/Prefabs/BurningBarrels/BurningBarrel_Custom.prefab", FireC = "Assets/TacticalOutpost/Prefabs/BurningBarrels/BurningBarrel_Biohazard.prefab";
    const string Truck = Out3 + "CityPickup.prefab", TruckB = Out3 + "CityPickup_Burnt.prefab", Bike = Out3 + "CityBike.prefab", BikeB = Out3 + "CityBike_Burnt.prefab";
    const string Rubble = "Assets/TacticalOutpost/Gameplay/Effects/Destruction/Concrete_fence_v1_s1Debris.prefab", Scorch = "Assets/TacticalOutpost/Gameplay/Effects/Destruction/BarrelScorch.prefab";
    const string VfxBig = "Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Big_Smoke.prefab", VfxMid = "Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium_Smoke.prefab";

    static System.Random rng;
    static float J(float a) => ((float)rng.NextDouble() * 2 - 1) * a;
    static int solidMask = (1 << 0) | (1 << 13);

    /// One hand-placed prop: sits on whatever is under it, follows the slope, and is never perfectly straight.
    static GameObject Put(Transform parent, string path, float x, float z, float yaw, float scale = 1, float tilt = 0, float sink = 0, float messy = 4, bool solid = true, float from = 9.5f, float roll = 0)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) throw new System.Exception("missing " + path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.Euler(roll, 0, tilt) * prefab.transform.rotation;
        go.transform.localScale = prefab.transform.localScale * scale * (1 + J(.03f));
        Physics.SyncTransforms();
        var b = Tight(go);
        x += J(messy * .04f); z += J(messy * .04f);
        go.SetActive(false); Physics.SyncTransforms();
        Vector3 n = Vector3.up, p = new Vector3(x, 0, z);
        if (Physics.Raycast(new Vector3(x, from, z), Vector3.down, out var h, 30, solidMask)) { p = h.point; if (h.normal.y > .9f) n = h.normal; }
        var turn = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0, yaw + J(messy), 0);
        // Ground under the whole footprint, not only the middle: on a kerb or a step the prop rests on the highest point.
        float lift = 0, low = 0;
        for (int i = -1; i <= 1; i++)
            for (int k = -1; k <= 1; k++)
            {
                var q = p + turn * new Vector3(i * b.extents.x * .8f, 0, k * b.extents.z * .8f);
                if (!Physics.Raycast(q + Vector3.up * .45f, Vector3.down, out var g, 3, solidMask)) continue;     // from kerb height: walls and props next to it are not floor
                lift = Mathf.Max(lift, g.point.y - p.y); low = Mathf.Min(low, g.point.y - p.y);
            }
        if (low < -.25f && solid) uneven.Add(go.name + " (" + x.ToString("0.0") + "," + z.ToString("0.0") + ") overhang " + (-low).ToString("0.00"));
        p.y += lift;
        go.SetActive(true);
        go.transform.rotation = turn * go.transform.rotation;
        go.transform.position = p + turn * (go.transform.position - new Vector3(b.center.x, b.min.y + sink, b.center.z));
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) Object.DestroyImmediate(rb);
        if (solid) Outpost.PCG.PcgArena.EnsureSolid(go);
        else foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) if (solid) GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
        if (solid) Separate(go);
        Physics.SyncTransforms();
        return go;
    }

    static readonly List<string> uneven = new List<string>();

    /// Bounds from the vertices. Renderer.bounds is the box of a rotated box: on a bike lying on its side it reaches
    /// far below the real mesh, and the bike ends up floating above the road.
    static Bounds Tight(GameObject go)
    {
        bool any = false; var b = new Bounds();
        foreach (var f in go.GetComponentsInChildren<MeshFilter>())
        {
            var r = f.GetComponent<Renderer>(); var mesh = f.sharedMesh;
            if (mesh == null || r == null || !r.enabled || r.name.ToLower().Contains("beam") || r.name.ToLower().Contains("dust")) continue;
            var m = f.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices) { var w = m.MultiplyPoint3x4(v); if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w); }
        }
        return any ? b : Outpost.PCG.PcgArena.Measure(go);
    }

    static Transform Root(string name, Transform parent = null)
    {
        var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
    }

    static Light Glow(Transform parent, Vector3 p, Color c, float intensity, float range, string name = "Warm fire glow")
    {
        var l = new GameObject(name).AddComponent<Light>(); l.transform.SetParent(parent, false); l.transform.position = p;
        l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        return l;
    }

    static readonly Color Fire = new Color(1f, .46f, .14f), Sodium = new Color(1f, .63f, .3f), Cold = new Color(.78f, .88f, 1f);

    static void Wreck(Transform parent, string path, float x, float z, float yaw, bool burning, float tilt = 0)
    {
        Put(parent, Scorch, x, z, yaw, 1.8f, 0, -.02f, 4, false);      // first: placed after the wreck, its ground ray lands on the roof
        var go = Put(parent, path, x, z, yaw, 1, tilt, tilt != 0 ? .1f : .04f);
        if (!burning) return;
        var t = Root("Burning barrel wreck fire", parent); t.position = go.transform.position;
        var fx = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VfxMid), t);
        fx.transform.position = go.transform.position + go.transform.forward * 2.1f + Vector3.up * .9f;
        Glow(t, fx.transform.position + Vector3.up * 1.4f, Fire, 26, 15).gameObject.AddComponent<Outpost.Env.EnvFlicker>().baseIntensity = 26;
    }

    /// A row with the small gaps, yaw drift and depth drift of something pushed into place by hand.
    static void Row(Transform parent, string[] kinds, Vector2 a, Vector2 b, float pitch, float messy = 9)
    {
        var d = b - a; int n = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / pitch));
        float yaw = -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; var side = new Vector2(-d.y, d.x).normalized;
        for (int i = 0; i < n; i++)
        {
            var p = a + d * ((i + .5f) / n) + side * J(.28f);
            Put(parent, kinds[rng.Next(kinds.Length)], p.x, p.y, yaw, 1, 0, 0, messy);
        }
    }

    public static string Dress()
    {
        rng = new System.Random(2612); AssetDatabase.Refresh(); uneven.Clear(); separated.Clear();
        foreach (var n in new[] { "Dressing", "Atmosphere", "Grid", "Gameplay" }) { var old = GameObject.Find(n); if (old) Object.DestroyImmediate(old); }
        Physics.SyncTransforms();
        var dress = Root("Dressing");

        // The plaza wall in front of the generator is gone: blown open, so base and junction read as one fight space.
        var wall = GameObject.Find("fence_part17"); if (wall) Object.DestroyImmediate(wall);
        foreach (var r in GameObject.Find("City").GetComponentsInChildren<MeshRenderer>())
        {
            var c = r.bounds.center;
            bool hedge = r.name.StartsWith("hedge") && c.x > 14 && c.x < 19 && Mathf.Abs(c.z) < 18;
            bool lamp = r.name.StartsWith("lamp_pole_small") && c.x > 14 && c.x < 17 && Mathf.Abs(c.z) < 4;
            bool tree = r.name.StartsWith("tree") && c.x > 20 && c.x < 29 && Mathf.Abs(c.z) < 4;
            if (hedge || lamp || tree) Object.DestroyImmediate(r.gameObject);
        }
        Physics.SyncTransforms();

        // --- forward line between the base and the generator
        var line = Root("Forward line", dress);
        foreach (var a in new[] { -62f, -47f, -38f, -8f, 4f, 13f, 41f, 50f, 64f })
        {
            float rad = a * Mathf.Deg2Rad, dist = 19.5f + J(.5f);
            Put(line, Sand, 1.5f + Mathf.Cos(rad) * dist, Mathf.Sin(rad) * dist * .86f, 90 - a, 1, 0, 0, 12);
        }
        Put(line, Jersey1, 14.5f, 9.5f, 78); Put(line, Jersey2, 14.2f, -8.2f, 108); Put(line, Jersey3, 12.2f, -17.6f, 22);
        Put(line, Block, 15.8f, 14.2f, 30); Put(line, Block, 16.9f, 13.1f, 64); Put(line, Rubble, 15.8f, 5.6f, 80, 1, 84, .1f, 15, false);
        Put(line, Rubble, 16.1f, -12.4f, 100, 1, 82, .1f, 15, false); Put(line, Pal, 18.8f, 10.4f, 25, 1, 0, 0, 20);
        Put(line, Drum, 17.2f, -5.9f, 0); Put(line, Drum2, 17.8f, -5.1f, 70); Put(line, Crate2, 20.4f, 2.6f, 18); Put(line, Crate, 20.9f, 4.2f, 96);

        // --- player base in the plaza between the towers
        var camp = Root("Base camp", dress);
        Put(camp, Truck, 43.5f, 8.4f, 205); Put(camp, Bike, 33.2f, 11.6f, 128); Put(camp, Genset, 45.2f, -11.4f, 8); Put(camp, EBox, 41.8f, -12.6f, 178); Put(camp, EBox2, 48.6f, -12.4f, 184);
        Put(camp, Bags, 31.4f, -8.6f, 14); Put(camp, Bags2, 34.2f, -9.8f, -20); Put(camp, PalSet, 37.5f, -11.8f, 40); Put(camp, Crate, 29.2f, 8.2f, 33); Put(camp, Crate2, 30.6f, 9.4f, 8); Put(camp, Crate, 29.6f, 10.2f, 101);
        Put(camp, Drum4, 39.8f, 12.6f, 22); Put(camp, Drum, 38.2f, 11.6f, 0); Put(camp, DumpE, 52.5f, -9.4f, 97); Put(camp, Pal, 35.6f, 8.2f, 60, 1, 0, 0, 20);
        Put(camp, FireA, 27.2f, -6.2f, 40); Put(camp, FireC, 47.8f, 3.4f, 10);
        foreach (var q in new[] { (59.5f, 11.8f, 84f), (60.6f, 3.2f, 98f), (59.8f, -5.6f, 87f), (60.4f, -13.2f, 92f) }) Put(camp, rng.Next(2) == 0 ? Box1 : Box2, q.Item1, q.Item2, q.Item3);
        Put(camp, Box2, 60.2f, -1.2f, 93); Put(camp, Jersey2, 55.2f, 6.5f, 70); Put(camp, Jersey1, 53.0f, 10.4f, 96);

        // --- North avenue: pile-up, then a roadblock the horde leaks through
        var n1 = Root("North avenue", dress);
        Wreck(n1, TruckB, 8.6f, 41.5f, 24, true); Wreck(n1, TruckB, -4.4f, 54.4f, 152, false); Wreck(n1, Truck, -3.6f, 29.5f, 196, false); Put(n1, BikeB, 1.2f, 35.4f, 70, 1, 78, .12f); Put(n1, Dump, -5.8f, 35.6f, 84);
        Put(n1, Jersey1, -4.6f, 61.6f, 8); Put(n1, Jersey3, -6.6f, 59.0f, -38); Put(n1, Jersey2, 9.2f, 62.0f, -12); Put(n1, Jersey1, 12.9f, 61.2f, 10); Put(n1, Hog, -1.2f, 59.4f, 30); Put(n1, Hog, 7.0f, 59.0f, 66); Put(n1, Wire, 10.8f, 58.6f, 14);
        Put(n1, Box1, -13.6f, 62.4f, -7); Put(n1, Box2, -21.8f, 63.2f, 5); Put(n1, Dump, -26.4f, 60.2f, 70);
        Put(n1, DumpE, 19.0f, 61.8f, 12); Put(n1, Box2, 24.2f, 62.2f, -4); Put(n1, Box1, 38.6f, 62.6f, 6); Put(n1, Dump, 43.6f, 61.0f, 20);
        Put(n1, Crate, -10.4f, 47.2f, 22); Put(n1, FireB, 13.4f, 49.4f, 0); Put(n1, FireA, -12.8f, 30.6f, 0);

        // --- South avenue
        var s1 = Root("South avenue", dress);
        Wreck(s1, TruckB, -3.6f, -37.6f, -18, true); Wreck(s1, Truck, 8.0f, -51.0f, 168, false); Wreck(s1, TruckB, 7.4f, -26.6f, 38, false); Put(s1, Bike, 2.2f, -30.8f, 110, 1, 76, .12f); Put(s1, Dump, 11.2f, -39.0f, 92);
        Put(s1, Jersey2, -7.4f, -60.4f, -10); Put(s1, Jersey1, -4.4f, -61.4f, 12); Put(s1, Jersey3, 8.4f, -61.0f, 18); Put(s1, Jersey2, 11.4f, -59.6f, -32); Put(s1, Hog, -2.2f, -58.4f, 20); Put(s1, Hog, 5.2f, -59.0f, 55); Put(s1, Wire, -6.6f, -57.2f, -12);
        Put(s1, Box2, -13.0f, -61.4f, 8); Put(s1, Box1, -31.4f, -61.8f, -5);
        Put(s1, Box1, 19.6f, -61.0f, -8); Put(s1, Box2, 28.0f, -61.8f, 6); Put(s1, Box1, 36.4f, -61.2f, -4); Put(s1, Dump, 42.4f, -57.4f, 30);
        Put(s1, FireC, 12.8f, -25.2f, 0); Put(s1, FireB, -9.4f, -49.6f, 0); Put(s1, Crate2, 13.2f, -46.4f, 30); Put(s1, PalSet, -6.0f, -28.8f, 12);

        // --- West street
        var w1 = Root("West street", dress);
        Wreck(w1, Truck, -33.0f, 3.9f, 74, false); Wreck(w1, TruckB, -55.5f, -3.9f, 246, true); Wreck(w1, Truck, -22.4f, -3.4f, 262, false); Put(w1, BikeB, -42.4f, -5.4f, 20, 1, -77, .12f); Put(w1, Dump, -46.6f, 5.8f, 4);
        Put(w1, Jersey1, -73.4f, 5.6f, 82); Put(w1, Jersey3, -72.2f, 8.4f, 50); Put(w1, Jersey2, -73.6f, -4.8f, 96); Put(w1, Hog, -70.6f, 2.8f, 12); Put(w1, Hog, -71.2f, -2.2f, 48); Put(w1, Wire, -69.4f, -5.8f, 80);
        Put(w1, Box1, -74.4f, 23.4f, 86); Put(w1, Box2, -74.6f, -13.6f, 93); Put(w1, Box1, -75.2f, -21.4f, 85); Put(w1, Crate, -69.2f, 13.0f, 12);
        Put(w1, FireA, -23.6f, -7.0f, 0); Put(w1, FireC, -62.8f, 6.8f, 0); Put(w1, Bags, -27.4f, 6.6f, 8); Put(w1, Drum4, -39.2f, -7.2f, 30);

        // --- dead trees among the living ones
        var trees = Root("Dead trees", dress);
        foreach (var t in new[] { ("Dry3333", 30f, 46f, .7f), ("Dry5818", -13.6f, 52f, .6f), ("Dry6524", 31f, -44f, .7f), ("Dry7509", -24f, -33f, .6f), ("Dry4910", -52f, 16.5f, .62f), ("Dry8872", -50f, -18f, .62f), ("Dry4195", 52f, 14f, .6f) })
        {
            var g = Put(trees, "Assets/Dry_Trees/Prefab/" + t.Item1 + ".prefab", t.Item2, t.Item3, J(180), t.Item4, 0, .1f, 10, false);
            var cap = g.AddComponent<CapsuleCollider>(); float sc = g.transform.lossyScale.y; cap.radius = .3f / sc; cap.height = 4 / sc; cap.center = g.transform.InverseTransformPoint(g.transform.position + Vector3.up * 2);
        }

        // --- floors burning above the street: warm landmarks that tell the three avenues apart at night
        var high = Root("Burning floors", dress);
        foreach (var q in new[] { (3f, 10.5f, 20f, 296f, 4.6f), (3f, 12f, 30f, 60f, 4f), (2f, 10f, -20f, 222f, 5f), (2f, 12f, -28f, 110f, 4f), (-30f, 11f, 0f, 320f, 4.6f), (-34f, 10f, 0f, 215f, 4.6f) })
        {
            var d = Quaternion.Euler(0, q.Item4, 0) * Vector3.forward;
            if (!Physics.Raycast(new Vector3(q.Item1, q.Item2, q.Item3), d, out var h, 90, 1) || Mathf.Abs(h.normal.y) > .3f) { Debug.Log("[CITYBUILD] no facade " + q); continue; }
            Debug.Log("[CITYBUILD] facade " + h.collider.name + " " + h.point + " n " + h.normal);
            var side = Vector3.Cross(h.normal, Vector3.up);
            var t = Root("Burning barrel floor fire", high); t.position = h.point + h.normal * .5f;
            for (int k = -1; k <= 1; k++)
            {
                var fx = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(k == 0 ? VfxBig : VfxMid), t);
                fx.transform.position = t.position + side * k * 3.4f + Vector3.up * J(.3f); fx.transform.localScale = Vector3.one * q.Item5 * (k == 0 ? 1 : .8f);
            }
            Glow(t, t.position + h.normal * 2.4f + Vector3.up, Fire, 240, 34).gameObject.AddComponent<Outpost.Env.EnvFlicker>().baseIntensity = 240;
        }

        BuildGrid(); Fires(dress);
        Atmosphere();
        EditorSceneManager.MarkSceneDirty(dress.gameObject.scene); EditorSceneManager.SaveScene(dress.gameObject.scene);
        return "uneven " + uneven.Count + ": " + string.Join("; ", uneven) + "\nstuck " + separated.Count + ": " + string.Join("; ", separated) + "\nprops " + dress.GetComponentsInChildren<MeshRenderer>().Length + " lights " + Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
    }

    static void BuildGrid()
    {
        var grid = Root("Grid"); var lamps = Root("Street lamps", grid);
        var city = GameObject.Find("City");
        // Existing plaza lamps near the fight get a real light; a few stay dead.
        int k = 0;
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("lamp_pole_small")).OrderBy(r => r.bounds.center.x).ToList())
        {
            var b = r.bounds; GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
            if (Mathf.Abs(b.center.x) > 95 || Mathf.Abs(b.center.z) > 90) continue;
            if (++k % 4 == 0) { Off(r); continue; }
            Glow(lamps, new Vector3(b.center.x, b.max.y + .15f, b.center.z), Sodium, 16, 15, "Street lamp light");
        }
        foreach (var q in new[] { (-6.4f, 27f, 90f, 1), (13.6f, 33f, 270f, 1), (-6.6f, 66f, 90f, 1), (-9.0f, -26f, 90f, 1), (10.4f, -44f, 270f, 1), (-9.2f, -70f, 90f, 1), (-36f, 7.4f, 180f, 1), (-50f, -7.6f, 0f, 1), (-84f, 7.2f, 180f, 1), (34f, -13.5f, 0f, 1) })
        {
            var go = Put(lamps, Demo + "lamp_pole_single_orange.prefab", q.Item1, q.Item2, q.Item3, .78f, 0, .05f, 3);
            foreach (var l in go.GetComponentsInChildren<Light>()) { l.name = "Street lamp light"; l.type = LightType.Spot; l.color = Sodium; l.intensity = 150; l.range = 24; l.spotAngle = 118; l.innerSpotAngle = 50; l.shadows = LightShadows.Soft; l.shadowStrength = .9f; l.transform.rotation = Quaternion.Euler(90, 0, 0); l.bounceIntensity = 0; l.lightmapBakeType = LightmapBakeType.Realtime; SmallShadow(l); }
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
        }
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("building_lamp")))
        {
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
            var c = r.bounds.center; if (c.magnitude > 80 || ++k % 2 == 0) { Off(r); continue; }
            Glow(lamps, c + Vector3.down * .6f, Cold, 14, 13, "Facade lamp light");
        }

        // Generator and watch towers come from the lit templates the other arenas already use.
        var pcg = EditorSceneManager.OpenScene(Outpost.PCG.PcgEnvironment.ScenePath, OpenSceneMode.Additive);
        var env = Outpost.PCG.PcgEnvironment.FindIn(pcg);
        GameObject Copy(GameObject src, string name, Vector3 at, float yaw)
        {
            var go = Object.Instantiate(src); EditorSceneManager.MoveGameObjectToScene(go, grid.gameObject.scene); go.transform.SetParent(grid, true); go.name = name; go.SetActive(true);
            go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.Euler(0, yaw, 0) * src.transform.rotation;
            var b = Outpost.PCG.PcgArena.Measure(go);
            go.SetActive(false); Physics.SyncTransforms();
            float y = Physics.Raycast(new Vector3(at.x, 9.5f, at.z), Vector3.down, out var h, 30, solidMask) ? h.point.y : 0;
            go.transform.position = new Vector3(at.x - b.center.x, y - b.min.y - .08f, at.z - b.center.z);
            go.SetActive(true); Outpost.PCG.PcgArena.EnsureSolid(go);
            return go;
        }
        foreach (var q in new[] { ("Corner Tower NE", 30.5f, 23.5f, 1f), ("Corner Tower SE", 27f, -24.5f, 1f), ("Corner Tower NW", -19.5f, 33f, .45f), ("Corner Tower SW", -24.5f, -50f, .45f) })
            foreach (var l in Copy(env.towerTemplate, q.Item1, new Vector3(q.Item2, 0, q.Item3), 0).GetComponentsInChildren<Light>()) { l.intensity *= q.Item4; l.range = 38; }
        foreach (var q in new[] { (31.5f, 12.4f, 1f), (49.5f, -5.5f, .8f), (13.6f, 16.4f, .8f), (-13.5f, -13f, .7f) })
            foreach (var l in Copy(env.lampTemplate, "Work light", new Vector3(q.Item1, 0, q.Item2), 180).GetComponentsInChildren<Light>()) { l.intensity *= q.Item3 * 2.6f; l.range = Mathf.Max(l.range, 3); }
        // Dead District has no generator: the poured pad in the junction carries the armory, where points buy upgrades.
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "Armory pad"; pad.layer = 13; pad.transform.SetParent(grid); pad.transform.position = new Vector3(1, -.14f, 0); pad.transform.localScale = new Vector3(13.4f, .44f, 21.2f);
        pad.GetComponent<MeshRenderer>().sharedMaterial = Mat("City Pad", "Universal Render Pipeline/Lit", null, m => { m.CopyPropertiesFromMaterial(AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Materials/Outpost_Concrete_Foundation.mat")); m.SetColor("_BaseColor", new Color(.42f, .42f, .41f)); m.SetFloat("_Smoothness", .55f); m.mainTextureScale = new Vector2(5, 7); Grime(m, 4, 1.4f, 1); });
        Physics.SyncTransforms();
        var armory = Root("Armory (objective)", grid);
        Put(armory, Crate2, 1, 0, 20); Put(armory, Crate, -.5f, -1.3f, 64);                  // weapon crates side by side
        Put(armory, Bags, -1.6f, 1.6f, 15); Put(armory, Bags2, 3.4f, 1.8f, -30); Put(armory, PalSet, -1.8f, -1.6f, 40);
        Put(armory, Drum, 3.3f, -1.5f, 0); Put(armory, Drum2, 3.9f, -.9f, 50); Put(armory, Genset, 1, -3.2f, 90); Put(armory, EBox, -.8f, -3.3f, 180);
        Put(armory, Sand, -2.8f, 3.4f, 40); Put(armory, Sand, 4.8f, 3.2f, -40); Put(armory, Sand, -3.4f, -.2f, 92);
        foreach (var l in Copy(env.lampTemplate, "Armory work light", new Vector3(4.9f, 0, -3.4f), 225).GetComponentsInChildren<Light>()) { l.intensity *= 2.2f; l.range = Mathf.Max(l.range, 3); }
        Glow(armory, new Vector3(1, 2.7f, 0), new Color(1f, .62f, .25f), 9, 10, "Warm fire glow (armory)");     // battery lamp: not on the grid
        EditorSceneManager.CloseScene(pcg, true);
        Physics.SyncTransforms();
        CityWindows(city); Wet(city);
    }

    /// Ten lamps have to share one shadow atlas with the towers.
    static void SmallShadow(Light l)
    {
        var d = l.GetComponent<UniversalAdditionalLightData>(); if (d == null) d = l.gameObject.AddComponent<UniversalAdditionalLightData>();
        var so = new SerializedObject(d); so.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue = 0; so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Off(Renderer r)
    {
        r.sharedMaterials = r.sharedMaterials.Select(m => m.name.EndsWith("_light") ? Variant(m, "Dead lamp", m2 => { m2.SetColor("_EmissionColor", Color.black); m2.DisableKeyword("_EMISSION"); m2.SetColor("_BaseColor", new Color(.2f, .2f, .19f)); }) : m).ToArray();
    }
    static Material Variant(Material src, string name, System.Action<Material> change)
    {
        string path = Out3 + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
        m.shader = src.shader; m.CopyPropertiesFromMaterial(src); change(m); EditorUtility.SetDirty(m);
        return m;
    }

    /// Half the city already lost power. The rest keeps a dim, warm light that CityMap fades with the generator.
    static void CityWindows(GameObject city)
    {
        int i = 0;
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.sharedMaterials; bool change = false;
            bool dark = r.bounds.extents.x > 3 && (i++ * 7919 % 10) < 6;
            for (int m = 0; m < mats.Length; m++)
            {
                string n = mats[m].name.Replace("City ", "").Replace(" dark", "").Replace(" lit", "");
                if (n != "building_interior" && n != "highrise_facades") continue;
                var src = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets(n + " t:Material", new[] { "Assets/Versatile Studio Assets" })[0]));
                mats[m] = dark ? Variant(src, "City " + n + " dark", x => { x.SetColor("_EmissionColor", new Color(.012f, .015f, .022f)); x.SetColor("_BaseColor", new Color(.4f, .42f, .46f)); })
                               : Variant(src, "City " + n + " lit", x => x.SetColor("_EmissionColor", new Color(.62f, .43f, .25f)));
                change = true;
            }
            if (change) r.sharedMaterials = mats;
        }
    }

    static void Atmosphere()
    {
        var root = Root("Atmosphere");
        var moon = new GameObject("Moon").AddComponent<Light>(); moon.transform.SetParent(root); moon.type = LightType.Directional;
        moon.color = new Color(.55f, .68f, 1f); moon.intensity = 1.15f; moon.shadows = LightShadows.Soft; moon.shadowStrength = .85f; moon.transform.rotation = Quaternion.Euler(38, 238, 0);
        var vol = new GameObject("Night volume").AddComponent<UnityEngine.Rendering.Volume>(); vol.transform.SetParent(root); vol.isGlobal = true;
        vol.sharedProfile = Grade();
        var ti = (TextureImporter)AssetImporter.GetAtPath(Tex + "City_Sky.png");
        if (ti.maxTextureSize != 4096 || ti.mipmapEnabled) { ti.maxTextureSize = 4096; ti.mipmapEnabled = false; ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.alphaSource = TextureImporterAlphaSource.None; ti.SaveAndReimport(); }
        var sky = Mat("City Sky", "Skybox/Panoramic", null, m => { m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "City_Sky.png")); m.SetFloat("_Exposure", 1.25f); m.SetFloat("_Rotation", 200); m.SetColor("_Tint", new Color(.5f, .5f, .5f)); });
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.34f, .42f, .58f); RenderSettings.ambientEquatorColor = new Color(.24f, .28f, .37f); RenderSettings.ambientGroundColor = new Color(.12f, .12f, .14f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = new Color(.045f, .056f, .082f); RenderSettings.fogDensity = .0085f;
        RenderSettings.sun = moon; RenderSettings.reflectionIntensity = .55f; RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
        foreach (var q in new[] { ("Junction", new Vector3(3, 3.2f, 0), new Vector3(44, 26, 60)), ("North", new Vector3(3, 4.5f, 52), new Vector3(44, 26, 50)), ("South", new Vector3(1, 2.2f, -52), new Vector3(44, 26, 50)), ("West", new Vector3(-48, 4, 0), new Vector3(66, 26, 40)), ("Base", new Vector3(40, 4, 0), new Vector3(40, 26, 36)) })
        {
            var p = new GameObject("Reflection " + q.Item1).AddComponent<ReflectionProbe>(); p.transform.SetParent(root); p.transform.position = q.Item2;
            p.size = q.Item3; p.boxProjection = true; p.blendDistance = 6; p.resolution = 256; p.hdr = true; p.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom; p.farClipPlane = 300; p.intensity = .9f;
        }
    }

    public static string Probes()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var p in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None))
        {
            string path = "Assets/Scenes/Final/BlackoutCity/" + p.name + ".exr";
            System.IO.Directory.CreateDirectory("Assets/Scenes/Final/BlackoutCity");
            p.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            sb.Append(p.name + " " + Lightmapping.BakeReflectionProbe(p, path) + "; ");
            p.customBakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(path);
            EditorUtility.SetDirty(p);
        }
        EditorSceneManager.SaveOpenScenes();
        return sb.ToString();
    }

    public static string Views()
    {
        Shot("p1", new Vector3(34, Ground(new Vector3(34, 0, 1)) + 1.7f, 1), Quaternion.Euler(-2, 268, 0), 70);
        Shot("p2", new Vector3(3, Ground(new Vector3(3, 0, 20)) + 1.7f, 20), Quaternion.Euler(-2, 358, 0), 70);
        Shot("p3", new Vector3(2, Ground(new Vector3(2, 0, -17)) + 1.7f, -17), Quaternion.Euler(-2, 184, 0), 70);
        Shot("p4", new Vector3(-14, Ground(new Vector3(-14, 0, 1)) + 1.7f, 1), Quaternion.Euler(-2, 272, 0), 70);
        void Eye(string n, float x, float z, float pitch, float yaw, float fov = 66) => Shot(n, new Vector3(x, (Floor(x, z, out var h) ? h.point.y : 0) + 1.7f, z), Quaternion.Euler(pitch, yaw, 0), fov);
        Eye("q1", 20, 8, 2, 245); Eye("q2", 26, 22, 4, 225); Eye("q3", -20, 9, 0, 110); Eye("q4", 10, 48, 0, 200); Eye("q5", -8, -48, 0, 20); Eye("q6", -60, 3, 0, 85);
        Shot("p5", new Vector3(44, 26, -30), Quaternion.Euler(28, -62, 0), 62);
        Shot("p6", new Vector3(-2, 1.7f, 30), Quaternion.Euler(0, 165, 0), 72);
        return "ok";
    }

    // ------------------------------------------------------------------ surface detail: one mesh per material, so density is nearly free

    const string Tex = "Assets/TacticalOutpost/Textures/City/", Baked = "Assets/Scenes/Final/BlackoutCity/";

    static Material Mat(string name, string shader, string texture, System.Action<Material> setup)
    {
        string path = Out3 + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find(shader);
        if (texture != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + texture + ".png"));
        setup(m); EditorUtility.SetDirty(m); return m;
    }
    static void Grime(Material m, float tile, float albedo, float normal)
    {
        m.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "City_Grime.png")); m.SetTexture("_DetailNormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "City_Grime_N.png"));
        m.SetTextureScale("_DetailAlbedoMap", Vector2.one * tile); m.SetFloat("_DetailAlbedoMapScale", albedo); m.SetFloat("_DetailNormalMapScale", normal); m.EnableKeyword("_DETAIL_SCALED"); m.EnableKeyword("_NORMALMAP");
    }

    /// Rain-soaked, dirty copies of the city materials. The store assets themselves stay untouched.
    static void Wet(GameObject city)
    {
        var look = new Dictionary<string, (float smooth, float bump, float tile, float grime, float shade)>
        {
            ["sideway_tile"] = (.38f, .12f, 3, 1.1f, .8f), ["asphalt_4_tracks"] = (.9f, .7f, 3, .8f, .85f), ["asphalt_2-5_tracks"] = (.9f, .7f, 3, .8f, .85f), ["asphalt_2_tracks"] = (.9f, .7f, 3, .8f, .85f), ["asphalt_square"] = (.9f, .7f, 3, .8f, .85f), ["asphalt_extra"] = (.9f, .7f, 3, .8f, .85f), ["asphalt_highway"] = (.9f, .7f, 3, .8f, .85f),
            ["building_bases"] = (.42f, 1, 7, 1.5f, .78f), ["building_facades"] = (.5f, 1, 6, 1.2f, .85f), ["highway_wall"] = (.45f, 1, 4, 1.5f, .75f), ["road_sideway_fences"] = (.48f, 1.1f, 5, 1.4f, .78f), ["props_main"] = (.45f, 1, 5, 1, .85f), ["vegetation_non_tp"] = (.3f, 1, 4, .8f, .75f), ["vegetation_main"] = (.22f, 1, 1, 0, .72f),
        };
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.sharedMaterials; bool change = false;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i].name.Replace("City ", "").Replace(" wet", ""); if (!look.TryGetValue(n, out var q)) continue;
                var src = AssetDatabase.FindAssets(n + " t:Material", new[] { "Assets/Versatile Studio Assets" }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).First(m => m.name == n);
                mats[i] = Variant(src, "City " + n + " wet", m => { m.SetFloat("_Smoothness", q.smooth); m.SetFloat("_BumpScale", q.bump); m.SetColor("_BaseColor", new Color(q.shade, q.shade, q.shade * 1.02f)); if (q.grime > 0) Grime(m, q.tile, q.grime, n == "sideway_tile" ? .15f : .8f); }); change = true;
            }
            if (change) r.sharedMaterials = mats;
        }
    }

    /// The store fire burns lemon yellow under this grade; push it back to orange.
    static void Fires(Transform root)
    {
        foreach (var r in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("M_VFX_Fire") && !r.sharedMaterial.name.StartsWith("City"))
                r.sharedMaterial = Variant(r.sharedMaterial, "City " + r.sharedMaterial.name, m => { m.SetColor("_Color", new Color(1, .43f, .10f, 0)); m.SetFloat("_EmissionIntensity", 60); });
    }

    static void Blend(Material m, bool additive = false)
    {
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", additive ? 2 : 0); m.SetFloat("_ZWrite", 0); m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000; m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
    }
    static void Cutout(Material m)
    {
        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .5f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 0); m.renderQueue = 2450; m.SetOverrideTag("RenderType", "TransparentCutout"); m.SetFloat("_Smoothness", .25f);
    }

    sealed class Soup
    {
        public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<int> t = new();
        public void Quad(Vector3 p, Vector3 right, Vector3 fwd, Vector3 up, Rect r)
        {
            int i = v.Count; v.Add(p - right - fwd); v.Add(p - right + fwd); v.Add(p + right + fwd); v.Add(p + right - fwd);
            for (int k = 0; k < 4; k++) n.Add(up);
            uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMin, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMin));
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        public GameObject Build(Transform parent, string name, Material mat, bool shadows)
        {
            System.IO.Directory.CreateDirectory(Baked);
            string path = Baked + name + ".asset"; var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); bool fresh = m == null; if (fresh) m = new Mesh();
            m.Clear(); m.name = name; m.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateTangents(); m.RecalculateBounds();
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }

    static float Gauss() => (float)(System.Math.Sqrt(-2 * System.Math.Log(1 - rng.NextDouble())) * System.Math.Cos(6.283 * rng.NextDouble()));
    /// Street, plaza or stair tread under this spot. Props are ignored, so decals and rubble never float on a barrel.
    static bool Floor(float x, float z, out RaycastHit h)
    {
        h = default; float best = 99;
        foreach (var q in Physics.RaycastAll(new Vector3(x, 9.5f, z), Vector3.down, 30, solidMask)) if (q.distance < best && q.transform.root.name != "Dressing" && q.transform.root.name != "Grid") { best = q.distance; h = q; }
        return best < 99 && h.normal.y > .9f && h.point.y < 5.5f;
    }
    static bool PlayZone(float x, float z) => (x > -28 && x < 45 && Mathf.Abs(z) < 84) || (x > -92 && x < 62 && Mathf.Abs(z) < 26);

    public static string Detail()
    {
        rng = new System.Random(404); AssetDatabase.Refresh();
        var old = GameObject.Find("Surface detail"); if (old) Object.DestroyImmediate(old);
        foreach (var f in System.IO.Directory.GetFiles(Tex, "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(f.Replace('\\', '/')); bool streak = f.Contains("Rain") || f.Contains("Mist"); if (f.Contains("Sky")) continue;
            if (f.Contains("Grime"))
            {
                if (ti.wrapMode == TextureWrapMode.Repeat && ti.anisoLevel == 6) continue;
                ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 6; ti.sRGBTexture = false; ti.textureType = f.Contains("_N") ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.SaveAndReimport(); continue;
            }
            if (ti.alphaIsTransparency && ti.maxTextureSize == 1024) continue;
            ti.alphaIsTransparency = true; ti.maxTextureSize = 1024; ti.wrapMode = TextureWrapMode.Clamp; ti.anisoLevel = streak ? 1 : 8; ti.SaveAndReimport();
        }
        Physics.SyncTransforms();
        var root = Root("Surface detail");
        var vents = new List<Vector3>();

        // Litter drifts against walls, curbs and wrecks instead of spreading evenly.
        var litter = new Soup(); int tries = 0;
        while (litter.v.Count < 4 * 2300 && tries++ < 60000)
        {
            float x = -90 + 150 * (float)rng.NextDouble(), z = -80 + 160 * (float)rng.NextDouble();
            if (!PlayZone(x, z) || !Floor(x, z, out var h)) continue;
            float near = 9; Vector3 o = h.point + Vector3.up * .25f;
            for (int k = 0; k < 8; k++) { var d = Quaternion.Euler(0, k * 45, 0) * Vector3.forward; if (Physics.Raycast(o, d, out var w, 1.8f, solidMask)) near = Mathf.Min(near, w.distance); }
            if (rng.NextDouble() > (near < 1.8f ? 1.05f - near * .5f : .055f)) continue;
            int cell = near < 1.8f && rng.Next(3) > 0 ? 12 + rng.Next(4) : rng.Next(16); float s = cell >= 12 ? .30f + .22f * (float)rng.NextDouble() : cell >= 8 ? .2f + .2f * (float)rng.NextDouble() : .13f + .1f * (float)rng.NextDouble();
            int n = near < 1.8f ? 1 + rng.Next(3) : 1;
            for (int k = 0; k < n; k++)
            {
                if (!Floor(x + J(.35f) * k, z + J(.35f) * k, out var q)) continue;
                var up = (q.normal + new Vector3(J(.12f), 0, J(.12f))).normalized; var rt = Vector3.Cross(up, Quaternion.Euler(0, J(180), 0) * Vector3.forward).normalized;
                litter.Quad(q.point + up * (.012f + .012f * (float)rng.NextDouble()), rt * s, Vector3.Cross(rt, up) * s, up, new Rect((cell % 4) * .25f, 1 - (cell / 4 + 1) * .25f, .25f, .25f));
            }
        }
        litter.Build(root, "Litter", Mat("City Litter", "Universal Render Pipeline/Lit", "City_Litter", Cutout), false);

        // Oil, soot, blood and skid marks.
        var stain = new Soup();
        void Stain(float x, float z, int cell, float size, float yaw)
        {
            if (!Floor(x, z, out var h)) return;
            var rt = Vector3.Cross(h.normal, Quaternion.Euler(0, yaw, 0) * Vector3.forward).normalized;
            stain.Quad(h.point + h.normal * .02f, rt * size, Vector3.Cross(rt, h.normal) * size, h.normal, new Rect((cell % 2) * .5f, cell < 2 ? .5f : 0, .5f, .5f));
        }
        for (int i = 0; i < 46; i++) { bool ns = rng.Next(3) > 0; Stain(ns ? 3 + J(7) : -20 - 60 * (float)rng.NextDouble(), ns ? J(64) : J(5), 0, .5f + 1.1f * (float)rng.NextDouble(), J(180)); }
        foreach (var q in new[] { (3f, 31f, 12f), (6.6f, 47f, -14f), (-1.6f, -32f, 10f), (4.6f, -45f, 168f), (-29f, 1.8f, 82f), (-50f, -1.6f, 70f), (2f, 56f, 4f), (1f, -55f, -6f), (-64f, .4f, 96f) }) Stain(q.Item1, q.Item2, 3, 2.1f, q.Item3);
        foreach (var q in new[] { (13.2f, 3f), (16.8f, -1f), (19f, 7f), (2f, 13f), (-7f, -9f), (-12f, 3f), (6f, 24f), (-3f, 38f), (4f, 52f), (9f, -23f), (-1f, -42f), (6f, -55f), (-25f, -3f), (-44f, 1f), (-66f, 3f), (27f, 3f), (23f, -4f), (34f, -6f) })
        { Stain(q.Item1 + J(1), q.Item2 + J(1), 2, .6f + .8f * (float)rng.NextDouble(), J(180)); if (rng.Next(2) == 0) Stain(q.Item1 + J(2.4f), q.Item2 + J(2.4f), 2, .35f, J(180)); }
        foreach (var l in GameObject.Find("Dressing").GetComponentsInChildren<Light>().Where(l => l.transform.parent.name != "Burning barrel floor fire")) Stain(l.transform.position.x, l.transform.position.z, 1, 1.5f, J(180));
        stain.Build(root, "Stains", Mat("City Stains", "Universal Render Pipeline/Lit", "City_Stains", m => { Blend(m); m.SetFloat("_Smoothness", .55f); m.renderQueue = 2990; }), false);

        // Broken masonry around the breached wall, the roadblocks and the wrecks.
        var rock = new Soup();
        void Chunk(Vector3 p, Vector3 up, float s)
        {
            var q = Quaternion.Euler(J(40), J(180), J(40)); var half = new Vector3(1, .35f + .5f * (float)rng.NextDouble(), .6f + .5f * (float)rng.NextDouble()) * s; var c = new Vector3[8];
            for (int i = 0; i < 8; i++) c[i] = p + up * half.y * .5f + q * new Vector3(((i & 1) * 2 - 1) * half.x * (1 + J(.35f)), ((i >> 1 & 1) * 2 - 1) * half.y * (1 + J(.35f)), ((i >> 2 & 1) * 2 - 1) * half.z * (1 + J(.35f)));
            foreach (var f in new[] { new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 } })
            {
                int i = rock.v.Count; var n = Vector3.Cross(c[f[1]] - c[f[0]], c[f[2]] - c[f[0]]).normalized; var o = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                for (int k = 0; k < 4; k++) { rock.v.Add(c[f[k]]); rock.n.Add(n); rock.uv.Add(o + new Vector2(k == 1 || k == 2 ? s * 3.2f : 0, k > 1 ? s * 3.2f : 0)); }
                rock.t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
        }
        void Pile(float x, float z, float sx, float sz, int count, float big)
        {
            for (int i = 0; i < count; i++)
            {
                float g = Gauss(), gg = Gauss(); if (!Floor(x + g * sx, z + gg * sz, out var h)) continue;
                float s = (.02f + big * Mathf.Pow((float)rng.NextDouble(), 4)) * Mathf.Clamp(1.4f - .35f * (Mathf.Abs(g) + Mathf.Abs(gg)), .35f, 1.2f); Chunk(h.point, h.normal, s);
            }
        }
        Pile(15.6f, 6f, 1.1f, 3.6f, 420, .2f); Pile(15.7f, -11.5f, 1.1f, 3.4f, 400, .2f); Pile(15.6f, 17.5f, .8f, 1.6f, 180, .17f); Pile(15.4f, -19f, .8f, 1.4f, 160, .17f);
        foreach (var q in new[] { (4f, 61f), (3f, -60f), (-73f, 1f) }) Pile(q.Item1, q.Item2, q.Item1 < -50 ? 1.8f : 5, q.Item1 < -50 ? 4 : 1.8f, 170, .2f);
        foreach (var q in new[] { (8.6f, 41f), (-4.4f, 54f), (-3.6f, -37.6f), (8f, -51f), (-33f, 3.9f), (-55.5f, -3.9f), (-6f, 35f), (11f, -39f), (-46f, 5.8f) }) Pile(q.Item1, q.Item2, 2.2f, 2.6f, 90, .13f);
        foreach (var r in GameObject.Find("City").GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("bench") && PlayZone(r.bounds.center.x, r.bounds.center.z))) Pile(r.bounds.center.x, r.bounds.center.z, 1.4f, 1.4f, 10, .07f);
        rock.Build(root, "Rubble", Mat("City Rubble", "Universal Render Pipeline/Lit", null, m => { var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Materials/Outpost_Concrete_Foundation.mat"); m.CopyPropertiesFromMaterial(src); m.SetColor("_BaseColor", new Color(.46f, .44f, .41f)); m.SetFloat("_Smoothness", .3f); m.mainTextureScale = Vector2.one; Grime(m, 2, 1.1f, 1); }), true);

        Cables(root); Boards(root); Weather();
        AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(root.gameObject.scene);
        return "litter " + litter.v.Count / 4 + " stains " + stain.v.Count / 4 + " rubble " + rock.v.Count / 24 + "\n" + boardLog;
    }

    static void Cables(Transform root)
    {
        var tube = new Soup();
        void Tube(List<Vector3> p, float r)
        {
            const int S = 6; int start = tube.v.Count;
            for (int i = 0; i < p.Count; i++)
            {
                var d = (p[Mathf.Min(i + 1, p.Count - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; var a = Vector3.Cross(d, Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up).normalized; var b = Vector3.Cross(d, a);
                for (int k = 0; k <= S; k++) { float t = k * 6.2832f / S; var n = a * Mathf.Cos(t) + b * Mathf.Sin(t); tube.v.Add(p[i] + n * r); tube.n.Add(n); tube.uv.Add(new Vector2(k / (float)S, i)); }
            }
            for (int i = 0; i < p.Count - 1; i++) for (int k = 0; k < S; k++) { int q = start + i * (S + 1) + k; tube.t.AddRange(new[] { q, q + 1, q + S + 1, q + 1, q + S + 2, q + S + 1 }); }
        }
        void OnGround(Vector2 a, Vector2 b, float wobble, float r)
        {
            var p = new List<Vector3>(); float len = (b - a).magnitude, ph = J(3); int n = Mathf.CeilToInt(len / .45f); var side = new Vector2(-(b - a).y, (b - a).x).normalized;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, w = Mathf.Sin(Mathf.PI * t) * wobble * (Mathf.Sin(t * len * .33f + ph) + .5f * Mathf.Sin(t * len * .81f + ph * 2)); var q = Vector2.Lerp(a, b, t) + side * w;
                float y = Physics.Raycast(new Vector3(q.x, 9.5f, q.y), Vector3.down, out var h, 30, solidMask) ? h.point.y : 0; p.Add(new Vector3(q.x, y + r * .8f, q.y));
            }
            for (int pass = 0; pass < 3; pass++) for (int i = 1; i < p.Count - 1; i++) { var m = p[i]; m.y = Mathf.Max(m.y, (p[i - 1].y + p[i + 1].y) * .5f - .02f); p[i] = m; }
            Tube(p, r);
        }
        void Hang(Vector3 a, Vector3 b, float sag, float r) { var p = new List<Vector3>(); for (int i = 0; i <= 18; i++) { float t = i / 18f; p.Add(Vector3.Lerp(a, b, t) + Vector3.down * sag * 4 * t * (1 - t)); } Tube(p, r); }
        for (int i = 0; i < 4; i++) OnGround(new Vector2(7.2f, -6 + i * .32f), new Vector2(43.6f, -11.2f + i * .2f), .55f, .05f);
        OnGround(new Vector2(7.2f, 3), new Vector2(25.5f, 22.5f), .5f, .045f); OnGround(new Vector2(7.2f, -8), new Vector2(25f, -22f), .5f, .045f); OnGround(new Vector2(-5.2f, 4), new Vector2(-24, 6.4f), .7f, .05f); OnGround(new Vector2(45, -10), new Vector2(47.6f, 2.4f), .5f, .03f);
        // Street lamps carry the last live feeder lines over the junction.
        var tops = GameObject.Find("Street lamps").GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("lamp_pole_single")).Select(r => new Vector3(r.transform.position.x, r.bounds.max.y - .2f, r.transform.position.z)).ToList();
        foreach (var pair in new[] { (0, 1), (1, 2), (0, 6), (3, 4), (4, 5), (3, 6), (6, 7), (7, 8) }) for (int k = 0; k < 2; k++) if (pair.Item2 < tops.Count) Hang(tops[pair.Item1] + Vector3.down * k * .35f, tops[pair.Item2] + Vector3.down * k * .35f, .9f + k * .3f + Vector3.Distance(tops[pair.Item1], tops[pair.Item2]) * .018f, .022f);
        Hang(new Vector3(3, 8.1f, 7), tops[0], 1.2f, .035f); Hang(new Vector3(0, 8.1f, -7), tops[3], 1.2f, .035f); Hang(new Vector3(5, 8.1f, -5), new Vector3(43.5f, 15, -20), 3.2f, .03f); Hang(new Vector3(5, 8.1f, 6), new Vector3(44.5f, 17, 21), 3.4f, .03f);
        tube.Build(root, "Cables", Mat("City Cable", "Universal Render Pipeline/Lit", null, m => { m.SetColor("_BaseColor", new Color(.035f, .035f, .04f)); m.SetFloat("_Smoothness", .45f); }), true);
    }

    static string boardLog = "";
    static void Boards(Transform root)
    {
        boardLog = ""; var holder = Root("Signs and graffiti", root);
        // Projects an image onto whatever wall the ray meets.
        void Stick(string tex, float x, float y, float z, float yaw, float width, float roll = 0, bool paint = false)
        {
            var d = Quaternion.Euler(0, yaw, 0) * Vector3.forward; float gy = Ground(new Vector3(x, 0, z));
            if (!Physics.Raycast(new Vector3(x, gy + y, z), d, out var h, 40, 1) || Mathf.Abs(h.normal.y) > .35f || h.collider.GetComponentsInParent<Transform>().Any(t => t.name == "Armory (objective)")) { boardLog += "MISS " + tex + " " + x + "," + z + "\n"; return; }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + tex + ".png"); float hgt = width * t.height / t.width;
            var go = GameObject.CreatePrimitive(paint ? PrimitiveType.Quad : PrimitiveType.Cube); Object.DestroyImmediate(go.GetComponent<Collider>()); go.name = tex; go.transform.SetParent(holder);
            go.transform.rotation = Quaternion.LookRotation(-h.normal, Vector3.up) * Quaternion.Euler(0, 0, roll + J(2) + (paint ? 0 : 180)); go.transform.position = h.point + h.normal * (paint ? .03f : .04f); go.transform.localScale = new Vector3(width, hgt, .03f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat("City " + tex, "Universal Render Pipeline/Lit", tex, m => { if (paint) { Blend(m); m.SetFloat("_Smoothness", .2f); m.renderQueue = 2985; } else { m.SetFloat("_Smoothness", .35f); m.SetFloat("_Metallic", .2f); } });
            boardLog += tex + " on " + h.collider.name + " d" + h.distance.ToString("0.0") + " at " + h.point + "\n";
        }
        Stick("Sign_Quarantine", -14, 2.0f, 50, 0, 3.2f); Stick("Sign_Quarantine", 38, 2.0f, 52, 0, 3.4f, 1); Stick("Sign_Quarantine", -15, 2.0f, -50, 180, 3.2f, -2); Stick("Sign_Quarantine", 28, 2, -52, 180, 3.2f);
        Stick("Sign_Quarantine", 9.2f, .62f, 52, 0, 1.5f, 3); Stick("Sign_Quarantine", -5, .62f, -52, 180, 1.5f, -3); Stick("Sign_Curfew", 24.5f, 1.8f, 50, 0, 2.6f, -2); Stick("Sign_Curfew", -60, 2.0f, 20, 270, 2.8f);
        Stick("Graffiti_Dark", 20, 1.5f, -50, 180, 5.4f, 0, true); Stick("Graffiti_Help", -22, 1.6f, 50, 0, 4.8f, 0, true); Stick("Graffiti_X", -60, 1.6f, -18, 270, 4.4f, 0, true);
        Stick("Graffiti_Grid", 34, 1.6f, 4, 0, 4.6f, 0, true); Stick("Graffiti_Lights", 34, 1.5f, -4, 180, 4.4f, 0, true); Stick("Graffiti_Help", 44, 1.6f, -6, 90, 5f, 0, true); Stick("Graffiti_Dark", -14, 1.2f, 3, 0, 3.4f, 0, true); Stick("Graffiti_X", -13, 1.2f, -2, 180, 2.4f, 0, true);
        Stick("Sign_Grid", 24, 2.0f, 4, 270, 3.0f); Stick("Sign_Voltage", 22, 1.7f, -5, 270, 1.1f, 2); Stick("Sign_Voltage", 2, 1.7f, 24, 180, 1.1f); Stick("Sign_Voltage", 1, 1.7f, -24, 0, 1.1f, -3); Stick("Sign_Voltage", -14, 1.7f, -2, 90, 1.1f); Stick("Sign_Grid", -20, 2.2f, 2.4f, 90, 3.0f, 1);
        Stick("Sign_Evac", 10, 1.4f, 26, 90, 2.4f, 2); Stick("Sign_EvacL", 10, 1.4f, -27, 90, 2.4f, -2); Stick("Sign_Evac", 50, 2.2f, 3, 90, 3.2f);
    }

    static void Weather()
    {
        var old = GameObject.Find("Weather"); if (old) Object.DestroyImmediate(old); var root = Root("Weather");
        ParticleSystem System(string name, Vector3 at, Vector3 box, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(root); go.transform.position = at; var ps = go.AddComponent<ParticleSystem>(); var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var m = ps.main; m.loop = true; m.prewarm = true; m.simulationSpace = ParticleSystemSimulationSpace.World; var s = ps.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = box; return ps;
        }
        var rainMat = Mat("City Rain", "Universal Render Pipeline/Particles/Unlit", "City_RainStreak", m => { Blend(m); m.SetColor("_BaseColor", new Color(.62f, .72f, .9f, .17f)); });
        var rain = System("Rain", new Vector3(0, 11, 0), new Vector3(34, .1f, 34), rainMat); { var m = rain.main; m.startLifetime = .85f; m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(.012f, .022f); m.maxParticles = 1500; m.duration = 2; var e = rain.emission; e.rateOverTime = 1300; var v = rain.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = -1.6f; v.y = -15; v.z = .8f; var r = rain.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .045f; r.lengthScale = 1; }
        var mistMat = Mat("City Mist", "Universal Render Pipeline/Particles/Unlit", "City_Mist", m => { Blend(m); m.SetColor("_BaseColor", new Color(.42f, .48f, .58f, .2f)); m.SetFloat("_SoftParticlesEnabled", 1); m.SetFloat("_SoftParticlesNearFadeDistance", 0); m.SetFloat("_SoftParticlesFarFadeDistance", 2.2f); m.SetVector("_SoftParticleFadeParams", new Vector4(0, 1 / 2.2f, 0, 0)); m.EnableKeyword("_SOFTPARTICLES_ON"); m.SetFloat("_CameraFadingEnabled", 1); m.SetVector("_CameraFadeParams", new Vector4(1.5f, 1 / 4f, 0, 0)); m.EnableKeyword("_FADING_ON"); });
        foreach (var q in new[] { (3f, 1.4f, 0f, 34f, 34f, 11), (3f, 2.4f, 52f, 26f, 50f, 13), (1f, -.2f, -52f, 26f, 50f, 13), (-52f, 2.0f, 0f, 60f, 16f, 13), (40f, 2.2f, 0f, 34f, 22f, 8) })
        {
            var mist = System("Street mist", new Vector3(q.Item1, q.Item2, q.Item3), new Vector3(q.Item4, 1.2f, q.Item5), mistMat); var m = mist.main; m.startLifetime = new ParticleSystem.MinMaxCurve(14, 22); m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(7, 13); m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); m.duration = 18; m.maxParticles = q.Item6 * 2;
            var e = mist.emission; e.rateOverTime = q.Item6 / 18f; var v = mist.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = new ParticleSystem.MinMaxCurve(-.35f, -.1f); v.y = new ParticleSystem.MinMaxCurve(0, .03f); v.z = new ParticleSystem.MinMaxCurve(-.12f, .12f);
            var c = mist.colorOverLifetime; c.enabled = true; var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .3f), new GradientAlphaKey(1, .7f), new GradientAlphaKey(0, 1) }); c.color = g; var ro = mist.rotationOverLifetime; ro.enabled = true; ro.z = new ParticleSystem.MinMaxCurve(-.04f, .04f);
        }
        // Foggy cones under the sodium lamps, using the same beam the towers and generator have.
        var beamMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Materials/Generator_DustBeam.mat"); var cone = AssetDatabase.LoadAllAssetsAtPath("Assets/TacticalOutpost/Materials/DustBeamCone.asset").OfType<Mesh>().First();
        foreach (var l in GameObject.Find("Street lamps").GetComponentsInChildren<Light>().Where(l => l.type == LightType.Spot && l.GetComponentInChildren<OutpostDustBeam>() == null))
        { var b = new GameObject("Dust beam"); b.transform.SetParent(l.transform, false); b.AddComponent<MeshFilter>().sharedMesh = cone; b.AddComponent<MeshRenderer>().sharedMaterial = beamMat; var d = b.AddComponent<OutpostDustBeam>(); d.source = l; d.length = 8.5f; d.density = .085f; d.Refresh(); }
        // Warning beacons on the three roadblocks; CityMap blinks them.
        var amber = Mat("City Beacon", "Universal Render Pipeline/Lit", null, m => { m.SetColor("_BaseColor", new Color(1, .45f, .08f)); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; m.SetColor("_EmissionColor", new Color(6, 2.1f, .25f)); });
        var beacons = Root("Beacons", root);
        foreach (var q in new[] { (-6.6f, 59.0f), (12.9f, 61.2f), (-7.4f, -60.4f), (11.4f, -59.6f), (-73.4f, 5.6f), (-73.6f, -4.8f) })
        { if (!Physics.Raycast(new Vector3(q.Item1, 9.5f, q.Item2), Vector3.down, out var h, 30, 1)) continue; var s = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(s.GetComponent<Collider>()); s.name = "Beacon"; s.transform.SetParent(beacons); s.transform.position = h.point + Vector3.up * .07f; s.transform.localScale = new Vector3(.16f, .2f, .16f); s.GetComponent<MeshRenderer>().sharedMaterial = amber; Glow(s.transform, s.transform.position + Vector3.up * .25f, new Color(1, .5f, .1f), 9, 9, "Beacon glow"); }
    }

    /// The map's own film look. SurvivalHud still layers its damage and exposure grade on top.
    static UnityEngine.Rendering.VolumeProfile Grade()
    {
        string path = Out3 + "BlackoutCity_Profile.asset"; AssetDatabase.DeleteAsset(path);
        var p = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>(); AssetDatabase.CreateAsset(p, path);
        T Add<T>() where T : UnityEngine.Rendering.VolumeComponent { var c = p.Add<T>(); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, p); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        var c1 = Add<ColorAdjustments>(); c1.postExposure.Override(.55f); c1.contrast.Override(12); c1.saturation.Override(-6);
        var b = Add<Bloom>(); b.threshold.Override(.95f); b.intensity.Override(.55f); b.scatter.Override(.7f); b.highQualityFiltering.Override(true);
        var s = Add<SplitToning>(); s.shadows.Override(new Color(.40f, .48f, .56f)); s.highlights.Override(new Color(.58f, .50f, .42f)); s.balance.Override(-12);
        Add<Vignette>().intensity.Override(.24f);
        var g = Add<FilmGrain>(); g.type.Override(FilmGrainLookup.Medium2); g.intensity.Override(.22f); g.response.Override(.75f);
        Add<ChromaticAberration>().intensity.Override(.045f);
        EditorUtility.SetDirty(p); AssetDatabase.SaveAssets(); return p;
    }

    // ------------------------------------------------------------------ gameplay: NavMesh, lanes, kits, CityMap

    /// Spot near p (at most 4 m away) where a 5 x 2.6 m barricade touches no building, wreck or prop.
    static bool Free(ref Vector3 p, float yaw)
    {
        var q = Quaternion.Euler(0, yaw, 0);
        for (int i = 0; i < 60; i++)
        {
            float a = i * 2.4f, r = Mathf.Sqrt(i / 60f) * 4; var c = p + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            if (!Floor(c.x, c.z, out var h)) continue;
            if (Physics.CheckBox(h.point + Vector3.up * 1.15f, new Vector3(2.5f, .7f, 1.3f), q, 1)) continue;
            p = h.point; return true;
        }
        return false;
    }

    static GameObject Kit(Transform parent, string name, params (string path, float x, float z, float yaw, float tilt)[] parts)
    {
        var kit = new GameObject(name); kit.transform.SetParent(parent, false);
        foreach (var q in parts)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(q.path), kit.transform);
            go.transform.localPosition = Vector3.zero; go.transform.rotation = Quaternion.Euler(0, q.yaw, 0) * Quaternion.Euler(0, 0, q.tilt) * go.transform.rotation;
            Physics.SyncTransforms();
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) Object.DestroyImmediate(rb);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) { GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0); if (t.gameObject.layer == 13) t.gameObject.layer = 0; }
            var b = Tight(go);
            go.transform.position += kit.transform.position + new Vector3(q.x - b.center.x, -b.min.y - .03f, q.z - b.center.z) - Vector3.zero;
            Outpost.PCG.PcgArena.EnsureSolid(go);
        }
        // one carving box for the whole kit: zombies go around it, never through the gaps between parts
        Physics.SyncTransforms();
        var all = Outpost.PCG.PcgArena.Measure(kit); var o = kit.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        o.shape = UnityEngine.AI.NavMeshObstacleShape.Box; o.center = kit.transform.InverseTransformPoint(all.center); o.size = all.size; o.carving = true; o.carveOnlyStationary = false;
        return kit;
    }

    /// Solid wedge that runs from 'top' towards -z and ends at height 'foot'.
    static void Ramp(Transform parent, Vector3 top, float width, float length, float foot)
    {
        float w = width / 2, y = top.y, f = foot; var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int i = v.Count; v.AddRange(new[] { a, b, c, d }); foreach (var q in new[] { a, b, c, d }) uv.Add(new Vector2(q.x + q.y, q.z + q.y * .5f) * .35f); tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); }
        Vector3 P(float x, float h, float z) => new Vector3(x, h - y, z);
        Quad(P(-w, y, 0), P(w, y, 0), P(w + .4f, f, -length), P(-w - .4f, f, -length));
        Quad(P(-w, f, 0), P(-w, y, 0), P(-w - .4f, f, -length), P(-w - .4f, f, -length)); Quad(P(w, y, 0), P(w, f, 0), P(w + .4f, f, -length), P(w + .4f, f, -length));
        var m = new Mesh { name = "Collapsed slab" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        string path = "Assets/Scenes/Final/BlackoutCity/Collapsed slab.asset"; AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(m, path);
        var go = new GameObject("Collapsed slab", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider)) { layer = 13 }; go.transform.SetParent(parent); go.transform.position = top;
        go.GetComponent<MeshFilter>().sharedMesh = m; go.GetComponent<MeshCollider>().sharedMesh = m; go.GetComponent<MeshRenderer>().sharedMaterial = GameObject.Find("City").GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("basement_mid")).sharedMaterial;
        Physics.SyncTransforms();
        for (int i = 0; i < 7; i++) Put(go.transform, Rubble, top.x + (i % 2 == 0 ? -1 : 1) * (w + J(.5f)), top.z - .6f - i * 1f, J(180), .5f + J(.15f), 80, .12f, 20, false);
    }

    static string log2;
    public static string Nav()
    {
        rng = new System.Random(77); log2 = "";
        var old = GameObject.Find("Gameplay");
        var gen = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "Armory (objective)");
        gen.SetParent(null, true); if (old) Object.DestroyImmediate(old);
        var root = Root("Gameplay"); gen.SetParent(root, true);
        Physics.SyncTransforms();

        // The south-west plaza drops to street level behind the containers: a collapsed slab lets that flank climb in.
        Ramp(root, new Vector3(-24.6f, 1.97f, -65.45f), 5.4f, 7.4f, -1.62f);

        // --- closed to zombies: everything that is not street, plaza or spawn pocket
        var closed = Root("Closed to zombies", root);
        void Shut(float x0, float x1, float z0, float z1)
        {
            var v = new GameObject("Closed").AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>(); v.transform.SetParent(closed); v.transform.position = new Vector3((x0 + x1) / 2, 3, (z0 + z1) / 2);
            v.size = new Vector3(x1 - x0, 24, z1 - z0); v.center = Vector3.zero; v.area = 1;
        }
        Shut(-120, -8.5f, 61, 130); Shut(15.5f, 23, 61, 130); Shut(41, 120, 61, 130); Shut(23, 28.4f, 61, 64.5f); Shut(34.2f, 41, 61, 64.5f); Shut(-9, 42, 86, 130);      // north edge, gap at the NE gate
        Shut(8.8f, 120, -130, -60.4f); Shut(-120, -32, -130, -60.4f); Shut(-32, -28.4f, -64, -60.4f); Shut(-21.4f, -10, -66, -60.4f); Shut(-15, -10, -130, -60.4f); Shut(-30, 10, -130, -84);
        Shut(-120, -74, 25.5f, 130); Shut(-120, -74, -130, -11.5f); Shut(-120, -74, 10.6f, 13.4f); Shut(-76.5f, -74, 13, 14.2f); Shut(-76.5f, -74, 20.6f, 26); Shut(-130, -97, -60, 60);
        Shut(57, 130, -130, 130);

        foreach (int agent in new[] { 0, -1372625422 })
        {
            var s = new GameObject(agent == 0 ? "NavMesh zombies" : "NavMesh boss").AddComponent<Unity.AI.Navigation.NavMeshSurface>(); s.transform.SetParent(root);
            s.agentTypeID = agent; s.collectObjects = Unity.AI.Navigation.CollectObjects.Volume; s.center = new Vector3(-18, 3, 1); s.size = new Vector3(164, 13, 180);
            s.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders; s.layerMask = -21285; s.overrideVoxelSize = true; s.voxelSize = .16f; s.minRegionArea = 6;
            s.BuildNavMesh();
            string path = "Assets/Scenes/Final/BlackoutCity/" + s.name + ".asset"; AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(s.navMeshData, path);
            log2 += s.name + " ok; ";
        }

        AssetDatabase.SaveAssets();
        foreach (var s in root.GetComponentsInChildren<Unity.AI.Navigation.NavMeshSurface>()) { s.RemoveData(); s.AddData(); }      // writing the asset drops the live copy

        // --- the player may not leave the block: walls on Ignore Raycast, so bullets and zombies pass
        var walls = Root("Player limits", root);
        void Wall(float x, float z, float sx, float sz) { var w = new GameObject("Limit").AddComponent<BoxCollider>(); w.gameObject.layer = 2; w.transform.SetParent(walls); w.transform.position = new Vector3(x, 8, z); w.size = new Vector3(sx, 34, sz); }
        Wall(-10, 60.6f, 170, 1); Wall(-10, -59.6f, 170, 1); Wall(-73, 0, 1, 130); Wall(57.6f, 0, 1, 130);

        var map = root.gameObject.AddComponent<Outpost.Final.CityMap>();
        map.generator = gen; map.groundY = Outpost.PCG.PcgArena.Measure(gen.gameObject).min.y; map.layoutRoot = Root("Generated layout", root);
        map.playerSpawn = Root("Player spawn", root); map.playerSpawn.SetPositionAndRotation(new Vector3(37, Ground(new Vector3(37, 0, .5f)), .5f), Quaternion.Euler(0, 270, 0));

        // --- lanes
        Transform[] Points(Transform parent, string name, float yaw, params (float x, float z)[] at) => at.Select((q, i) =>
        {
            var t = Root(name + " " + (i + 1), parent); t.SetPositionAndRotation(new Vector3(q.x, Ground(new Vector3(q.x, 0, q.z)), q.z), Quaternion.Euler(0, yaw, 0)); return t;
        }).ToArray();
        GameObject Gate(Transform parent, float x, float z, float yaw)
        {
            var g = Kit(parent, "Flank gate", (Jersey1, -2.3f, .1f, 4, 0), (Jersey3, .1f, -.15f, -5, 0), (Jersey2, 2.4f, .1f, 3, 0), (Wire, -1.2f, 1.1f, 6, 0), (Wire, 1.8f, 1.0f, -4, 0), (Hog, .2f, -1.5f, 25, 0));
            g.transform.SetPositionAndRotation(new Vector3(x, Ground(new Vector3(x, 0, z)), z), Quaternion.Euler(0, yaw, 0)); Separate(g); return g;
        }
        var lanes = Root("Lanes", root);
        map.lanes = new[]
        {
            new Outpost.Final.CityMap.Lane { lane = Outpost.Env.LaneId.North, gate = new Vector3(4, 0, 62), inward = Vector3.back, flankGate = Gate(lanes, 31.3f, 62.2f, 2),
                street = Points(lanes, "North street", 180, (3.4f, 67f), (.2f, 69.5f), (7.4f, 70.5f), (3.6f, 73f), (-.6f, 75.5f), (8.6f, 76.5f), (4.2f, 79f)), flank = Points(lanes, "North-east flank", 190, (31, 67), (28, 70), (34.5f, 71)) },
            new Outpost.Final.CityMap.Lane { lane = Outpost.Env.LaneId.South, gate = new Vector3(1.5f, 0, -61), inward = Vector3.forward, flankGate = Gate(lanes, -24.9f, -61.8f, 183),
                street = Points(lanes, "South street", 0, (1.4f, -66f), (-2, -68.5f), (5.4f, -69.5f), (1.8f, -72f), (-2.6f, -74.5f), (5.8f, -75.5f), (1.6f, -78f)), flank = Points(lanes, "South-west flank", 10, (-24.6f, -74.5f), (-27f, -76.5f), (-22.2f, -77.5f)) },
            new Outpost.Final.CityMap.Lane { lane = Outpost.Env.LaneId.West, gate = new Vector3(-74, 0, 0), inward = Vector3.right, flankGate = Gate(lanes, -74.4f, 17.2f, 91),
                street = Points(lanes, "West street", 90, (-79, .2f), (-81.5f, -3), (-82.5f, 3.4f), (-85, 0), (-87.5f, -3.4f), (-88.5f, 3.2f), (-91, -.2f)), flank = Points(lanes, "North-west flank", 90, (-79.5f, 17.5f), (-82.5f, 20.5f), (-84, 16)) },
        };

        // --- barricade kits and the places they may stand
        var kits = Root("Barricade kits", root);
        map.kits = new[]
        {
            Kit(kits, "Jersey line", (Jersey1, -1.9f, .15f, 7, 0), (Jersey2, .35f, -.1f, -4, 0), (Jersey3, 2.4f, .5f, 24, 0)),
            Kit(kits, "Sandbag nest", (Sand, -1.2f, 0, 4, 0), (Sand, 1.35f, .2f, -12, 0), (Crate2, .4f, -1.1f, 28, 0)),
            Kit(kits, "Hedgehog wire", (Hog, -1.7f, 0, 20, 0), (Hog, 1.6f, .25f, 62, 0), (Wire, 0, .9f, 3, 0)),
            Kit(kits, "Street junk", (Dump, -.9f, 0, 6, 0), (PalSet, 1.6f, .3f, -18, 0), (Drum, 1.5f, -.95f, 0, 0), (Drum2, .7f, -1.1f, 40, 0)),
            Kit(kits, "Supply drop", (Bags, -1.1f, .1f, 12, 0), (Crate, .75f, -.2f, -22, 0), (Crate2, 1.0f, .95f, 8, 0)),
            Kit(kits, "Concrete teeth", (Block, -1.9f, .1f, 18, 0), (Block, -.3f, -.2f, -27, 0), (Block, 1.5f, .25f, 40, 0)),
        };
        foreach (var k in map.kits) k.SetActive(false);
        var slots = Root("Barricade slots", root); var list = new List<Transform>(); int bad = 0;
        foreach (var q in new[] {
            (4f, 24.5f, 6f), (10.2f, 30.5f, -14f), (3f, 37f, 10f), (-1.5f, 44f, -8f), (6f, 49.5f, 12f), (3.2f, 55f, -6f),
            (1f, -23.5f, 5f), (-4.6f, -29.5f, -12f), (3f, -36f, 9f), (7f, -42.5f, -15f), (-1.5f, -47f, 6f), (2.5f, -54f, -8f),
            (-17.5f, 4.4f, 92f), (-28f, -1f, 84f), (-38.5f, -2.8f, 97f), (-46f, 1.2f, 88f), (-52.5f, 3.8f, 79f), (-63f, -1.8f, 93f),
            (29f, 34f, 20f), (31f, -33f, -24f), (-19f, 22f, 62f), (-21f, -27f, -58f), (33f, 50f, 8f), (-20f, -44f, 12f), (-50f, 18f, 74f) })
        {
            var p = new Vector3(q.Item1, 0, q.Item2);
            if (!Free(ref p, q.Item3)) { bad++; log2 += "no room at " + p + "; "; continue; }
            var t = Root("Slot " + (list.Count + 1), slots); t.SetPositionAndRotation(p, Quaternion.Euler(0, q.Item3, 0)); list.Add(t);
        }
        map.slots = list.ToArray();

        Transform Find(string n) => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == n);
        map.rain = Find("Rain"); map.beacons = Find("Beacons");
        map.windows = GameObject.Find("City").GetComponentsInChildren<Renderer>().Where(r => r.sharedMaterials.Any(m => m != null && m.name.EndsWith(" lit"))).ToArray();
        EditorSceneManager.MarkSceneDirty(root.gameObject.scene); EditorSceneManager.SaveScene(root.gameObject.scene); AssetDatabase.SaveAssets();

        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.All(x => x.path != ScenePath)) { scenes.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = scenes.ToArray(); }

        // --- static check: every spawn reaches the generator with all gates closed
        var normal = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = 0, areaMask = -1 }; var boss = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = -1372625422, areaMask = -1 };
        foreach (var l in map.lanes)
        {
            log2 += "\n" + l.lane + " street " + string.Concat(l.street.Select(t => map.Reaches(t.position, normal) ? "Y" : "n")) + " boss " + string.Concat(l.street.Select(t => map.Reaches(t.position, boss) ? "Y" : "n")) + " flank " + string.Concat(l.flank.Select(t => map.Reaches(t.position, normal) ? "Y" : "n")) + " y " + l.street[0].position.y.ToString("0.0") + "/" + l.flank[0].position.y.ToString("0.0");
        }
        return log2 + "\nplayer " + map.Reaches(map.playerSpawn.position, normal) + " spawn " + map.playerSpawn.position + " slots " + list.Count + " bad " + bad + " windows " + map.windows.Length + " rain " + map.rain + " beacons " + map.beacons;
    }

    public static string Open() { EditorSceneManager.OpenScene(ScenePath); return SystemInfo.graphicsDeviceType.ToString(); }

    public static string Heights()
    {
        var sb = new System.Text.StringBuilder("z\\x   ");
        for (int x = -90; x <= 80; x += 10) sb.Append(x.ToString().PadLeft(6));
        for (int z = 90; z >= -90; z -= 10)
        {
            sb.Append("\n" + z.ToString().PadLeft(5));
            for (int x = -90; x <= 80; x += 10)
            {
                string s = Physics.Raycast(new Vector3(x, 200, z), Vector3.down, out var h, 400) ? (h.collider.gameObject.layer == 13 ? h.point.y.ToString("0.0") : "#" + h.point.y.ToString("0")) : "-";
                sb.Append(s.PadLeft(6));
            }
        }
        return sb.ToString();
    }

    /// Key art for the map card and the after action report.
    public static string Card()
    {
        Shot("card", new Vector3(10, (Floor(10, 48, out var h) ? h.point.y : 0) + 1.5f, 48.5f), Quaternion.Euler(-3, 202, 0), 60, false, 2880, 1920);
        return "ok";
    }

    public static string Shots()
    {
        var env = new GameObject("tmp light").AddComponent<Light>(); env.type = LightType.Directional; env.intensity = 1.6f; env.transform.rotation = Quaternion.Euler(60, 30, 0);
        try
        {
            Shot("top", new Vector3(-8, 300, 0), Quaternion.Euler(90, 0, 0), 95, true);
            Shot("a1", new Vector3(45, 35, -5), Quaternion.Euler(28, -90, 0), 65);
            Shot("a2", new Vector3(6, 1.7f, 0), Quaternion.Euler(0, 90, 0), 70);
            Shot("a3", new Vector3(0, 30, 70), Quaternion.Euler(25, 180, 0), 65);
            Shot("a4", new Vector3(0, 30, -70), Quaternion.Euler(25, 0, 0), 65);
        }
        finally { Object.DestroyImmediate(env.gameObject); }
        return "ok";
    }

    public const string Out = "C:/Users/Lenovo/AppData/Local/Temp/claude/s/913841952633/scratchpad/";
    /// Close-ups of the props the grounding check flagged (and the armory), for a look before the scene is accepted.
    public static string Probe() { Shot("probe", new Vector3(31.3f, 5.2f, 54f), Quaternion.Euler(12, 0, 0), 60, false, 960, 600); Shot("probe2", new Vector3(31.3f, 6.5f, 70f), Quaternion.Euler(18, 180, 0), 60, false, 960, 600); return "ok"; }

    /// Lineup of the city zombies under a work light, to check their skins.
    public static string Lineup()
    {
        var made = new List<GameObject>(); var at = new Vector3(6, 0, 14);
        if (Physics.Raycast(at + Vector3.up * 9, Vector3.down, out var h, 30, solidMask)) at.y = h.point.y;
        string[] names = { "Zombie_Female", "Zombie_Ghoul", "Zombie_Walker" };
        for (int i = 0; i < names.Length; i++)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacticalOutpost/Gameplay/Enemies/Prefabs/" + names[i] + ".prefab"));
            go.transform.SetPositionAndRotation(at + Vector3.right * (i - 1) * 1.6f, Quaternion.Euler(0, 180, 0)); made.Add(go);
        }
        var key = new GameObject("lineup light").AddComponent<Light>(); key.type = LightType.Spot; key.range = 14; key.spotAngle = 70; key.intensity = 18; key.color = new Color(1, .9f, .8f);
        key.transform.SetPositionAndRotation(at + new Vector3(1.5f, 3.2f, -3.5f), Quaternion.LookRotation(at + Vector3.up - (at + new Vector3(1.5f, 3.2f, -3.5f)))); made.Add(key.gameObject);
        var eye = at + new Vector3(0, 1.3f, -4.6f);
        Shot("lineup", eye, Quaternion.LookRotation(at + Vector3.up * 1.05f - eye), 42, false, 1280, 800);
        foreach (var m in made) Object.DestroyImmediate(m);
        return "lineup " + at;
    }

    /// Slide a freshly placed prop sideways out of any other prop it sinks into. Stacking (the overlap points up) is
    /// left alone, and the base city (buildings, kerbs) never moves anything: the ground check already handles those.
    static void Separate(GameObject go)
    {
        var mine = go.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).ToArray();
        for (int pass = 0; pass < 6; pass++)
        {
            Physics.SyncTransforms();
            Vector3 push = Vector3.zero;
            foreach (var a in mine)
                foreach (var b in Physics.OverlapBox(a.bounds.center, a.bounds.extents, Quaternion.identity, solidMask | 1, QueryTriggerInteraction.Ignore))
                {
                    // City walls, kerbs and fences count too (a truck sat inside the terrace wall); floors are skipped by the vertical-push test below.
                    if (b.isTrigger || b.transform.IsChildOf(go.transform) || b.gameObject.layer == 2) continue;
                    if (!Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out var dir, out float d) || d < .02f) continue;
                    if (Mathf.Abs(dir.y) > .7f) continue;
                    dir.y = 0; push += dir.normalized * (d + .03f);
                }
            if (push.sqrMagnitude < .0001f) return;
            go.transform.position += push;
        }
        separated.Add(go.name + " " + go.transform.position.ToString("F1"));
    }
    static readonly List<string> separated = new List<string>();

    /// Push every placed vehicle out of walls in the open scene, without rebuilding the city.
    public static string Unclip()
    {
        separated.Clear(); string moved = "";
        foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Select(t => t.gameObject)
                     .Where(g => PrefabUtility.IsAnyPrefabInstanceRoot(g) && (g.name.StartsWith("CityPickup") || g.name.StartsWith("CityBike"))))
        {
            var before = go.transform.position; Separate(go);
            if ((go.transform.position - before).sqrMagnitude > .0001f) moved += go.name + " " + before.ToString("F1") + " -> " + go.transform.position.ToString("F1") + "; ";
        }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return moved == "" ? "nothing moved" : moved + string.Join(" | ", separated);
    }

    /// Pairs of props whose colliders sink into each other (more than 6 cm), outside the base city geometry.
    public static string Overlaps()
    {
        Physics.SyncTransforms();
        var city = GameObject.Find("City");
        bool Prop(Collider c) => !c.isTrigger && c.enabled && c.gameObject.activeInHierarchy && (city == null || !c.transform.IsChildOf(city.transform)) && c.bounds.size.magnitude < 14 && c.gameObject.layer != 2;
        var all = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(Prop).ToList();
        var sb = new System.Text.StringBuilder(); int n = 0; var seen = new HashSet<(int, int)>();
        foreach (var a in all)
            foreach (var b in Physics.OverlapBox(a.bounds.center, a.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (b == a || !Prop(b) || a.transform.root == b.transform.root && Top(a) == Top(b)) continue;
                var key = a.GetInstanceID() < b.GetInstanceID() ? (a.GetInstanceID(), b.GetInstanceID()) : (b.GetInstanceID(), a.GetInstanceID());
                if (!seen.Add(key)) continue;
                if (!Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out _, out float d) || d < .06f) continue;
                n++; sb.Append(Top(a).name + " x " + Top(b).name + " " + d.ToString("0.00") + " @" + a.bounds.center.ToString("F1") + "\n");
            }
        return "overlaps " + n + "\n" + sb;
    }

    // The placed object a collider belongs to: the child right under its group root.
    static Transform Top(Collider c) { var t = c.transform; while (t.parent != null && t.parent.parent != null && t.parent.GetComponent<Collider>() != null) t = t.parent; while (t.parent != null && t.parent.parent != null && t.parent.parent.parent != null) t = t.parent; return t; }

    public static string Check()
    {
        var sb = new System.Text.StringBuilder(); int i = 0;
        foreach (var q in new[] { (31.4f, -8.7f), (52.4f, -9.4f), (59.4f, 11.9f), (53.0f, 10.4f), (-6.6f, 59.0f), (42.4f, -57.4f), (13.3f, -46.6f), (-6.0f, -28.8f), (-9.1f, -26f), (33.3f, 11.7f), (20.6f, 3.4f), (1f, 0f) })
        {
            float y = Physics.Raycast(new Vector3(q.Item1, 9.5f, q.Item2), Vector3.down, out var h, 30, solidMask) ? h.point.y : 0;
            var p = new Vector3(q.Item1, y, q.Item2); var eye = p + new Vector3(4.2f, 2.4f, -4.2f);
            Shot("u" + i, eye, Quaternion.LookRotation(p + Vector3.up * .5f - eye), 55, false, 640, 400);
            sb.Append(i++ + " " + (h.collider ? h.collider.name : "-") + " y" + y.ToString("0.00") + "; ");
        }
        return sb.ToString();
    }

    public static void Shot(string name, Vector3 p, Quaternion q, float size, bool ortho = false, int w = 1600, int h = 900)
    {
        var cam = new GameObject("shot").AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(p, q); cam.farClipPlane = 800; cam.nearClipPlane = .1f;
        if (ortho) { cam.orthographic = true; cam.orthographicSize = size; } else cam.fieldOfView = size;
        var data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = !ortho; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var grade = new GameObject("hud grade").AddComponent<UnityEngine.Rendering.Volume>(); grade.transform.SetParent(cam.transform); grade.priority = 90; grade.sharedProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
        var ca = grade.sharedProfile.Add<ColorAdjustments>(); ca.saturation.Override(-17); ca.postExposure.Override(.08f);
        var rainSys = GameObject.Find("Rain"); if (rainSys) rainSys.transform.position = p + Vector3.up * 8;
        foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) { ps.Clear(true); ps.Simulate(6, true, true); }
        var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt;
        cam.Render(); cam.Render();
        RenderTexture.active = rt;
        var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
        System.IO.File.WriteAllBytes(Out + name + ".png", t.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Object.DestroyImmediate(t); Object.DestroyImmediate(rt); Object.DestroyImmediate(cam.gameObject);
    }

    // ------------------------------------------------------------------ armory (Poly Haven props, CC0)

    const string PH = "Assets/ThirdParty/PolyHaven/";

    /// URP materials for the Poly Haven FBX files: diffuse, OpenGL normal, and the ARM map turned into metallic (R) + smoothness (A).
    public static string PolyHaven()
    {
        var log = new System.Text.StringBuilder();
        foreach (var dir in System.IO.Directory.GetDirectories(PH))
        {
            string id = System.IO.Path.GetFileName(dir), fbx = PH + id + "/" + id + ".fbx", tex = PH + id + "/textures/";
            var files = System.IO.Directory.GetFiles(tex).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToList();
            foreach (var f in files)
            {
                var ti = AssetImporter.GetAtPath(f) as TextureImporter; if (ti == null) continue;
                bool nor = f.Contains("_nor_gl_"), linear = nor || f.Contains("_ms_") || f.Contains("_arm_");
                var type = nor ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type || ti.sRGBTexture == linear) { ti.textureType = type; ti.sRGBTexture = !linear; ti.SaveAndReimport(); }
            }
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            foreach (var name in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().Select(m => m.name).Distinct().ToList())
            {
                // Some models carry a second texture set (rifle accessories, shelf drawers): the set whose prefix the material name starts with wins.
                string Map(string kind) => files.Where(f => f.Contains(kind)).OrderByDescending(f => { var pre = System.IO.Path.GetFileName(f); pre = pre.Substring(0, pre.IndexOf(kind)); return name.StartsWith(pre) ? pre.Length : -1; }).FirstOrDefault();
                var mat = Mat("PH " + name, "Universal Render Pipeline/Lit", null, m =>
                {
                    m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Map("_diff_")));
                    var n = Map("_nor_gl_"); if (n != null) { m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(n)); m.EnableKeyword("_NORMALMAP"); }
                    var ms = Map("_ms_"); if (ms != null) { m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ms)); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", .85f); }
                });
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
            }
            mi.SaveAndReimport();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var inst = Object.Instantiate(go); var b = Tight(inst); Object.DestroyImmediate(inst);
            log.Append(id + " " + b.size.ToString("F2") + "; ");
        }
        return log.ToString();
    }

    /// Dead District armory: no poured pad any more. A field armory in the middle of the junction: workbench facing
    /// the player spawn (south), shelving behind it, crates on the west wing, fuel and tools on the east wing.
    public static string Armory()
    {
        rng = new System.Random(2112); uneven.Clear();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t != null && t.name == "Armory pad").ToList()) Object.DestroyImmediate(t.gameObject);
        var armory = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "Armory (objective)");
        while (armory.childCount > 0) Object.DestroyImmediate(armory.GetChild(0).gameObject);
        Physics.SyncTransforms();
        string P(string id) => PH + id + "/" + id + ".fbx";
        const float cx = 1, cz = 0;
        // messy: degrees of random yaw (and messy * 4 cm of drift); tilt lays a prop on its side.
        GameObject At(string id, float x, float z, float yaw, bool solid = true, float from = 9.5f, float roll = 0, float messy = 6, float tilt = 0)
        {
            var go = Put(armory, id.StartsWith("Assets/") ? id : P(id), cx + x, cz + z, yaw, 1, tilt, 0, messy, solid, from, roll);
            // Poly Haven meshes import in centimetres under a x100 node: too small for EnsureSolid's size filter, so box them here.
            if (solid && go.GetComponentInChildren<Collider>() == null)
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { var c = mf.gameObject.AddComponent<BoxCollider>(); c.center = mf.sharedMesh.bounds.center; c.size = mf.sharedMesh.bounds.size; }
            Physics.SyncTransforms(); return go;
        }
        GameObject Top(string id, float x, float z, float yaw, float roll = 0) => At(id, x, z, yaw, false, 9.5f, roll, 2);     // on a table or crate: turned, barely shifted
        // Shelves need their real boards to stand things on: mesh colliders instead of the one box around the whole frame.
        GameObject Shelf(string id, float x, float z, float yaw)
        {
            var go = At(id, x, z, yaw, true, 9.5f, 0, 2);
            foreach (var bc in go.GetComponentsInChildren<BoxCollider>()) Object.DestroyImmediate(bc);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            Physics.SyncTransforms(); return go;
        }

        // Workbench: two tables pushed together, not quite in line; kit laid out the way someone left it.
        At("wooden_table_02", -.57f, 0, 0, true, 9.5f, 0, 1); At("wooden_table_02", .6f, .05f, 4, true, 9.5f, 0, 1);
        Top("bolt_action_rifle_7_62", -.5f, .16f, -4, 90); Top("bolt_action_rifle_7_62", -.42f, -.14f, 2, 90);       // side by side, never crossing
        Top("ammo_box", .18f, .2f, 18); Top("ammo_box", .38f, .16f, -27);
        Top("service_pistol", .3f, -.17f, 41, 90); Top("binoculars", .62f, -.2f, -58);
        Top("vintage_radio_transceiver", .88f, .1f, -14);
        Top("bench_vice_01", -1.0f, .2f, 90); At("ammo_box", -1.0f, -.75f, 80, false, 9.5f, 0, 10, 90);
        At("folding_wooden_stool", -.25f, -1.0f, 33, true, 9.5f, 0, 8);
        At("folding_wooden_stool", 1.6f, -.9f, 0, true, 9.5f, 0, 10, 90);                                         // knocked over

        // Back wall of shelving behind the bench, not quite square to it, stocked unevenly.
        Shelf("worn_metal_rack", -2.05f, 2.0f, -7); Shelf("steel_frame_shelves_03", 0, 1.95f, 2); Shelf("worn_metal_rack", 2.1f, 1.85f, 9);
        At("ammo_box", -2.3f, 2.0f, 75, false, 1.35f, 0, 2); At("medical_box", -1.85f, 2.0f, 12, false, 1.35f, 0, 2);
        At("ammo_box", -2.2f, 2.0f, 110, false, 1.95f, 0, 2); At("ammo_box", -1.95f, 2.0f, 95, false, 1.95f, 0, 2);
        At("plastic_crate_01", -.7f, 1.95f, -9, false, 1.35f, 0, 2); At("long_life_food", 0.15f, 1.95f, 14, false, 1.35f, 0, 2);
        At("plastic_crate_01", -.6f, 1.95f, 16, false, 1.95f, 0, 2); At("medical_box", .7f, 1.95f, -20, false, 1.95f, 0, 2);
        At("long_life_food", .75f, 1.95f, 6, false, 1.35f, 0, 2);
        At("plastic_crate_01", 1.9f, 1.85f, 22, false, 1.35f, 0, 2); At("ammo_box", 2.3f, 1.85f, 70, false, 1.95f, 0, 2);
        At("plastic_crate_01", -1.1f, 2.95f, 25, true, 9.5f, 0, 10);                                               // spare crate on the ground behind

        // West wing: crates stacked by hand, the top one off square, one opened in front.
        At("wooden_military_crate", -3.3f, 1.0f, 84); At("wooden_military_crate", -3.25f, 1.0f, 101, true, 9.5f, 0, 4);
        At("wooden_military_crate", -3.5f, -.45f, 68); At("old_military_crate", -2.4f, -1.9f, 128, true, 9.5f, 0, 8);
        Top("ammo_box", -3.6f, -.3f, 30); Top("ammo_box", -3.4f, -.55f, -15); At("ammo_box", -2.9f, -1.0f, 50, false, 9.5f, 0, 15, 90);
        At("medical_box", -2.6f, .2f, 35, false, 9.5f, 0, 15);

        // East wing: tool cart and chest at angles, fuel cans with one tipped over, drum and generator.
        At("tool_cart", 3.1f, 1.0f, 72); At("metal_tool_chest", 3.35f, -.45f, -118);
        At("metal_jerrycan_green", 2.9f, -1.5f, 17); At("metal_jerrycan_green", 3.25f, -1.45f, -12); At("metal_jerrycan_green", 3.6f, -1.75f, 70, true, 9.5f, 0, 10, 90);
        At("barrel_03", 3.4f, -2.5f, 0, true, 9.5f, 0, 30); At("portable_generator", 1.9f, -2.3f, 27, true, 9.5f, 0, 10);

        // HESCO wall closing the back, staggered; low corners at the front; all four streets stay open.
        At(Sand, -2.4f, 3.6f, 3, true, 9.5f, 0, 4); At(Sand, -0.8f, 3.75f, -4, true, 9.5f, 0, 4); At(Sand, 0.85f, 3.55f, 5, true, 9.5f, 0, 4); At(Sand, 2.5f, 3.7f, -2, true, 9.5f, 0, 4);
        At(Sand, -4.6f, -3.2f, 18, true, 9.5f, 0, 6); At(Sand, 4.7f, -3.0f, -23, true, 9.5f, 0, 6);
        // Clutter that makes it lived in: small kit on the cart and chest, spare stock, tyres, a hand truck mid-delivery.
        Top("metal_toolbox", 3.05f, 1.05f, 64); Top("portable_searchlight", -3.3f, 1.1f, 140);
        At("wooden_crate_02", -4.5f, 1.9f, 77, true, 9.5f, 0, 6); At("wooden_crate_01", -4.45f, 1.9f, 95, true, 9.5f, 0, 6); At("plastic_crate_02", -4.7f, .6f, 20, true, 9.5f, 0, 10);
        At("hand_truck", -4.5f, -1.1f, 112, true, 9.5f, 0, 6); At("wooden_crate_01", -4.2f, -2.2f, -17, true, 9.5f, 0, 6);   // unloaded next to it
        At("old_tyre", 4.5f, 2.2f, 0, true, 9.5f, 90, 20); At("old_tyre", 4.5f, 2.2f, 0, true, 9.5f, 90, 20); At("old_tyre", 5.05f, 1.6f, 70, true, 9.5f, 0, 10);
        At("Barrel_01", 4.05f, -2.85f, 0, true, 9.5f, 0, 40); At("plastic_jerrycan", 1.3f, -2.75f, -30, true, 9.5f, 0, 12); At("power_box_01", 2.45f, -3.3f, 15, true, 9.5f, 0, 4);
        At(Pal, 5.2f, .2f, 82, true, 9.5f, 0, 6); At("plastic_crate_02", 5.2f, .2f, 10, true, 9.5f, 0, 6);

        // Warming barrel at the south-west, a stool and a tyre to sit on.
        At(FireA, -2.3f, -3.3f, 0, true, 9.5f, 0, 20); At("metal_stool_02", -3.45f, -3.75f, 25, true, 9.5f, 0, 15); At("old_tyre", -1.5f, -4.0f, 0, true, 9.5f, 90, 30);

        // Outer ring: pallets and spare crates by the HESCO wall, wire coils and hedgehogs on the corners (streets stay clear).
        At(PalSet, -4.5f, 3.4f, 18, true, 9.5f, 0, 6); At("wooden_crate_02", 4.7f, 3.4f, -14, true, 9.5f, 0, 6); At("plastic_crate_02", 4.6f, 3.4f, 30, true, 9.5f, 0, 10);
        At(Wire, -6.0f, -4.4f, 35, true, 9.5f, 0, 8); At(Wire, 6.1f, -4.2f, -30, true, 9.5f, 0, 8);
        At(Hog, -6.6f, 4.6f, 20, true, 9.5f, 0, 20); At(Hog, 6.8f, 4.7f, -15, true, 9.5f, 0, 20);

        // Two tripod work lights at the back corners of the bench, clear of the walk-up side, angled down onto the bench top.
        foreach (var (x, z) in new[] { (-1.85f, .75f), (1.9f, .8f) })
        {
            float yaw = Mathf.Atan2(-x, -z) * Mathf.Rad2Deg + 180;                                              // the heads face the model's -Z
            var stand = At("Assets/Industrial Props/Prefabs/WorkLight.prefab", x, z, yaw, true, 9.5f, 0, 2); var tb = Tight(stand);
            // The pack ships Built-in materials: swap in the URP floodlight ones (same lamp head) and a URP orange.
            var orange = Mat("Armory WorkLight Orange", "Universal Render Pipeline/Lit", null, m => { m.SetColor("_BaseColor", new Color(.85f, .38f, .08f)); m.SetFloat("_Smoothness", .35f); });
            foreach (var r in stand.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = r.sharedMaterials.Select(m => m == null ? m : m.name == "Black" ? AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Materials/TowerFloodlight_Black.mat")
                    : m.name == "UnlightWhite" ? AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Materials/TowerFloodlight_Bulb.mat") : m.name == "Orange" ? orange : m).ToArray();
            var l = new GameObject("Workbench light").AddComponent<Light>(); l.transform.SetParent(stand.transform, true);
            var head = new Vector3(tb.center.x, tb.max.y - .25f, tb.center.z);
            l.transform.SetPositionAndRotation(head, Quaternion.LookRotation(new Vector3(cx, .85f, cz) - head));
            l.type = LightType.Spot; l.color = new Color(1f, .93f, .82f); l.intensity = 120; l.range = 12; l.spotAngle = 62; l.innerSpotAngle = 30; l.shadows = LightShadows.Soft;
        }
        Glow(armory, new Vector3(cx, 2.4f, cz + .6f), new Color(1f, .62f, .25f), 4, 8, "Warm fire glow (armory)");
        string settled = Settle(armory);
        Physics.SyncTransforms();
        var b = Outpost.PCG.PcgArena.Measure(armory.gameObject);
        string where = settled + "\n" + string.Join(" ", armory.Cast<Transform>().Where(t => t.GetComponent<Light>() == null).Select(t => t.name.Split(' ')[0] + "@" + (t.position.y).ToString("0.00")));
        return "armory " + armory.childCount + " parts, bounds " + b.center.ToString("F1") + " size " + b.size.ToString("F1") + (uneven.Count > 0 ? " uneven: " + string.Join(", ", uneven) : "") + "\n" + where;
    }

    public static string Near()
    {
        var c = new Vector3(1, 0, 0);
        return string.Join("; ", Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => !r.transform.IsChildOf(GameObject.Find("Armory (objective)").transform) && Vector3.Distance(new Vector3(r.bounds.center.x, 0, r.bounds.center.z), c) < 3 && r.bounds.size.y < 1.5f).Select(r => r.name + " " + r.bounds.size.ToString("F1")).Distinct().Take(20));
    }

    /// Props against their real shapes, not their boxes: every mesh gets a temporary collider, then (1) props that sink into
    /// another prop are pushed out (up when the overlap is from above, sideways otherwise) and (2) every prop drops until its
    /// lowest vertex rests on whatever is under it. Shelves are skipped as obstacles (things stand inside them).
    public static string Settle(Transform root)
    {
        var props = root.Cast<Transform>().Where(t => t.GetComponentInChildren<MeshFilter>() != null).ToList();
        var own = root.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToList();
        foreach (var c in own) c.enabled = false;
        var temp = new List<Collider>(); var hull = new Dictionary<Transform, List<MeshCollider>>();
        foreach (var t in props)
        {
            hull[t] = new List<MeshCollider>();
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.GetComponent<Renderer>() == null || !mf.GetComponent<Renderer>().enabled) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc);
                var cv = mf.gameObject.AddComponent<MeshCollider>(); cv.sharedMesh = mf.sharedMesh; cv.convex = true; cv.enabled = false; temp.Add(cv); hull[t].Add(cv);
            }
        }
        bool Holder(Transform t) => t.name.Contains("shelves") || t.name.Contains("rack") || t.name.Contains("tool_cart");     // open frames: things stand inside their hull
        int mask = ~(1 << 2); var log = new System.Text.StringBuilder(); int pushed = 0, dropped = 0;
        Physics.SyncTransforms();

        // (1) overlaps between props, later prop moves (hulls on only here: a disabled collider has empty bounds)
        foreach (var l in hull.Values) foreach (var cv in l) cv.enabled = true;
        Physics.SyncTransforms();
        for (int pass = 0; pass < 10; pass++)
        {
            int moved = 0;
            for (int i = 0; i < props.Count; i++)
                for (int k = i + 1; k < props.Count; k++)
                {
                    var a = props[i]; var b = props[k];
                    if (Holder(a) || Holder(b)) continue;
                    Vector3 worst = Vector3.zero; float depth = 0;
                    foreach (var ca in hull[a]) foreach (var cb in hull[b])
                    {
                        if (!ca.bounds.Intersects(cb.bounds)) continue;
                        if (Physics.ComputePenetration(cb, cb.transform.position, cb.transform.rotation, ca, ca.transform.position, ca.transform.rotation, out var dir, out float d) && d > depth) { depth = d; worst = dir; }
                    }
                    if (depth < .03f) continue;                                                            // under 3 cm: a prop resting between handles or on a rim
                    Vector3 move = worst.y > .55f ? Vector3.up * (depth / worst.y) : new Vector3(worst.x, 0, worst.z).normalized * (depth / Mathf.Max(.3f, new Vector2(worst.x, worst.z).magnitude));
                    b.position += move + move.normalized * .01f; moved++; pushed++;
                    if (pass < 3) log.Append(pass + ":" + b.name.Split(' ')[0] + " out of " + a.name.Split(' ')[0] + " " + depth.ToString("0.00") + "; ");
                    Physics.SyncTransforms();
                }
            if (moved == 0) break;
        }
        foreach (var l in hull.Values) foreach (var cv in l) cv.enabled = false;
        Physics.SyncTransforms();

        // (2) drop onto support, lowest props first so their tops are final before things land on them
        for (int pass = 0; pass < 2; pass++)
            foreach (var t in props.OrderBy(t => Tight(t.gameObject).min.y))
            {
                var mine = new HashSet<Collider>(t.GetComponentsInChildren<Collider>());
                float drop = 1;
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    var v = mf.sharedMesh.vertices; var m = mf.transform.localToWorldMatrix; int stride = Mathf.Max(1, v.Length / 1500);
                    for (int i = 0; i < v.Length; i += stride)
                    {
                        var w = m.MultiplyPoint3x4(v[i]);
                        foreach (var h in Physics.RaycastAll(w + Vector3.up * .02f, Vector3.down, 1.02f, mask, QueryTriggerInteraction.Ignore))
                            if (!mine.Contains(h.collider)) drop = Mathf.Min(drop, h.distance - .02f);
                    }
                }
                if (drop > .006f && drop < 1) { t.position += Vector3.down * drop; dropped++; if (pass == 0 && drop > .03f) log.Append(t.name.Split(' ')[0] + " down " + drop.ToString("0.00") + "; "); Physics.SyncTransforms(); }
            }

        foreach (var c in temp) Object.DestroyImmediate(c);
        foreach (var c in own) if (c) c.enabled = true;
        Physics.SyncTransforms();
        return "settle: pushed " + pushed + ", dropped " + dropped + " | " + log;
    }

    /// Same measurements without moving anything: the largest gap under each prop and any prop-into-prop overlap left.
    public static string Audit()
    {
        var root = GameObject.Find("Armory (objective)").transform;
        var before = root.Cast<Transform>().ToDictionary(t => t, t => t.position);
        string r = Settle(root);
        foreach (var kv in before) kv.Key.position = kv.Value;           // report only
        Physics.SyncTransforms();
        return r;
    }

    /// One atomic run, so nothing in the editor can swap the scene halfway: build the armory, audit it, rebake the
    /// NavMeshes and the junction reflection probe, check every street spawn still reaches the armory, save, and go back
    /// to the scene that was open before.
    public static string Finalize()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "editor is in Play Mode, nothing done";
        string back = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        EditorSceneManager.OpenScene(ScenePath);
        string built = Armory().Split('\n')[0];
        string audit = Audit();
        if (!audit.StartsWith("settle: pushed 0, dropped 0")) return "audit not clean, not saved: " + audit;
        string nav = Rebake();
        var probe = Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).First(x => x.name == "Reflection Junction");
        string exr = AssetDatabase.GetAssetPath(probe.customBakedTexture); Lightmapping.BakeReflectionProbe(probe, exr); AssetDatabase.ImportAsset(exr);
        probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(exr);

        var map = Object.FindFirstObjectByType<Outpost.Final.CityMap>(); int ok = 0, all = 0; var bad = new List<string>();
        var goal = new Vector3(1, 0, -2.2f);
        foreach (int agent in new[] { 0, -1372625422 })
        {
            var f = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = agent, areaMask = UnityEngine.AI.NavMesh.AllAreas };
            UnityEngine.AI.NavMesh.SamplePosition(goal, out var g, 3, f);
            foreach (var l in map.lanes)
                foreach (var t in l.street.Where(t => t != null))
                {
                    all++; var path = new UnityEngine.AI.NavMeshPath();
                    UnityEngine.AI.NavMesh.SamplePosition(t.position, out var s0, 4, f);
                    if (UnityEngine.AI.NavMesh.CalculatePath(s0.position, g.position, f, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete) ok++;
                    else bad.Add(l.lane + "/" + t.name + "/agent" + agent);
                }
        }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); EditorSceneManager.MarkSceneDirty(scene); bool saved = EditorSceneManager.SaveScene(scene);
        ArmoryShots();
        if (!string.IsNullOrEmpty(back) && back != ScenePath) EditorSceneManager.OpenScene(back);
        return built + "\n" + audit + "\nnav " + nav + "\npaths " + ok + "/" + all + (bad.Count > 0 ? " FAIL " + string.Join(", ", bad) : "") + "\nsaved " + saved + ", back to " + back;
    }

    /// Rebuild the two city NavMeshes in place (after props moved).
    public static string Rebake()
    {
        string s = "";
        foreach (var n in Object.FindObjectsByType<Unity.AI.Navigation.NavMeshSurface>(FindObjectsSortMode.None))
        {
            string path = AssetDatabase.GetAssetPath(n.navMeshData);
            n.BuildNavMesh();
            if (path != "") { AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(n.navMeshData, path); }
            s += n.name + " ok; ";
        }
        AssetDatabase.SaveAssets();
        foreach (var n in Object.FindObjectsByType<Unity.AI.Navigation.NavMeshSurface>(FindObjectsSortMode.None)) { n.RemoveData(); n.AddData(); }
        return s;
    }

    public static string ArmoryShots()
    {
        var c = new Vector3(1, 0, 0);
        Shot("arm_close_bench", c + new Vector3(0.2f, 1.05f, -1.3f), Quaternion.LookRotation(c + new Vector3(-.2f, .85f, 0) - (c + new Vector3(0.2f, 1.05f, -1.3f))), 50, false, 1200, 700);
        Shot("arm_close_east", c + new Vector3(2.6f, 1.3f, -4.6f), Quaternion.LookRotation(c + new Vector3(4f, .3f, -1.5f) - (c + new Vector3(2.6f, 1.3f, -4.6f))), 55, false, 1200, 700);
        Shot("arm_close_west", c + new Vector3(-1.2f, 1.4f, -4.4f), Quaternion.LookRotation(c + new Vector3(-3.6f, .3f, -.6f) - (c + new Vector3(-1.2f, 1.4f, -4.4f))), 55, false, 1200, 700);
        Shot("arm_eye", c + new Vector3(0, 1.7f, -9), Quaternion.Euler(8, 0, 0), 62);
        Shot("arm_high", c + new Vector3(-9, 7.5f, -9), Quaternion.LookRotation(c + Vector3.up * .5f - (c + new Vector3(-9, 7.5f, -9))), 55);
        Shot("arm_side", c + new Vector3(9, 2.6f, 4), Quaternion.LookRotation(c + Vector3.up * .6f - (c + new Vector3(9, 2.6f, 4))), 55);
        Shot("arm_top", c + new Vector3(0, 60, 0), Quaternion.Euler(90, 0, 0), 9, true, 1200, 1200);
        Shot("arm_bench", c + new Vector3(-1.6f, 1.9f, -2.4f), Quaternion.LookRotation(c + new Vector3(0, .8f, 0) - (c + new Vector3(-1.6f, 1.9f, -2.4f))), 50);
        return "ok";
    }
}
