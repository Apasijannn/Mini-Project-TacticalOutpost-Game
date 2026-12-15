using System.Linq;
using Outpost.Enemy;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

/// Dead District horde: female zombie (melee + light throws) and ghoul (heavy rock thrower).
/// Run with the Unity CLI: run_script --file Tools/SceneAuthoring/DeadDistrictZombies.cs --entry DeadDistrictZombies.Build
public static class DeadDistrictZombies
{
    const string Enemies = "Assets/TacticalOutpost/Gameplay/Enemies/";
    const string GhoulFbx = "Assets/_GhoulZombie/Ghoul@Animations.fbx", FemaleFbx = "Assets/Female Zombie/Art/Mesh/Female Zombie.fbx";
    const string Rock = "Assets/PolyOne/Rocks Stylized/Prefabs/SM_Rocks_04.prefab";
    const float GhoulHeight = 2.05f;

    /// Skins for the two new zombies. The FBX import gives them blank default materials: the female gets the asset's
    /// own URP materials (matched by renderer name from its sample prefab), the ghoul a URP Lit built from its Volume4 maps.
    public static string Skins()
    {
        var log = new System.Text.StringBuilder();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Female Zombie/Prefabs/Female Zombie.prefab");
        var byName = source.GetComponentsInChildren<Renderer>(true).ToDictionary(r => r.name, r => r.sharedMaterials);
        var root = PrefabUtility.LoadPrefabContents(Enemies + "Prefabs/Zombie_Female.prefab");
        foreach (var r in root.transform.Find("Model").GetComponentsInChildren<Renderer>(true))
            if (byName.TryGetValue(r.name, out var mats)) { r.sharedMaterials = mats; log.Append(r.name + "=" + string.Join("+", mats.Select(m => m.name)) + " "); }
            else { r.sharedMaterials = byName["Hair"]; log.Append(r.name + "=hair "); }
        PrefabUtility.SaveAsPrefabAsset(root, Enemies + "Prefabs/Zombie_Female.prefab"); PrefabUtility.UnloadPrefabContents(root);

        string G = "Assets/_GhoulZombie/Ghoul_Volume4_", path = Enemies + "Materials/Zombie_Ghoul.mat";
        System.IO.Directory.CreateDirectory(Enemies + "Materials");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(G + n + ".png");
        mat.SetTexture("_BaseMap", T("color")); mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", T("nmap")); mat.SetFloat("_BumpScale", 1); mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", T("metalness")); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Smoothness", .35f);
        mat.SetTexture("_EmissionMap", T("emissive")); mat.SetColor("_EmissionColor", Color.white); mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(mat);
        root = PrefabUtility.LoadPrefabContents(Enemies + "Prefabs/Zombie_Ghoul.prefab");
        foreach (var r in root.transform.Find("Model").GetComponentsInChildren<Renderer>(true)) { r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray(); log.Append(r.name + "=Zombie_Ghoul "); }
        PrefabUtility.SaveAsPrefabAsset(root, Enemies + "Prefabs/Zombie_Ghoul.prefab"); PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    public static string Build()
    {
        var log = new System.Text.StringBuilder();
        Clean(log);
        Female(log);
        GhoulImport(log);
        var ghoulController = GhoulController();
        var rock = AssetDatabase.LoadAssetAtPath<GameObject>(Rock);

        var femaleCfg = Config("Zombie_Female", c =>
        {
            // Light skirmisher: small stones, quick arm, quick feet.
            c.displayName = "Female Zombie"; c.maxHealth = 95; c.walkSpeed = 1.6f; c.runSpeed = 4.1f; c.attackDamage = 9; c.attackRange = 1.6f;
            c.throwProjectile = rock; c.throwVariety = Rocks(1, 6, 10, 11); c.keepDistance = 13; c.throwRange = 16; c.throwMinRange = 4;
            c.throwCooldown = 2.6f; c.throwDamage = 7; c.throwSpeed = 19; c.throwRelease = .5f; c.throwRockScale = .2f;
        });
        var ghoulCfg = Config("Zombie_Ghoul", c =>
        {
            c.displayName = "Ghoul Thrower"; c.maxHealth = 130; c.walkSpeed = 1.3f; c.runSpeed = 3.5f; c.attackDamage = 14; c.attackRange = 1.8f; c.attackHitDelay = .55f;
            // Heavy artillery: boulders on a slow, high arc with a long wind up.
            c.throwProjectile = rock; c.throwVariety = Rocks(2, 4, 5, 7, 8); c.keepDistance = 15; c.throwRange = 21; c.throwMinRange = 5;
            c.throwCooldown = 5.4f; c.throwDamage = 22; c.throwSpeed = 10; c.throwRelease = .62f; c.throwRockScale = .58f;
            c.sightRadius = 26; c.staggerThreshold = .16f;
        });

        var female = Prefab("Zombie_Female", FemaleFbx, femaleCfg, null, "Female Zombie", log);
        var ghoul = Prefab("Zombie_Ghoul", GhoulFbx, ghoulCfg, ghoulController, "Ghoul Thrower", log);

        var profile = AssetDatabase.LoadAssetAtPath<Outpost.Final.FinalProfile>("Assets/TacticalOutpost/Gameplay/Resources/Final/Final_Profile.asset");
        profile.cityVariants = new[]
        {
            new EnemyVariant { id = "female", prefab = female, kind = EnemyKind.Normal, minWave = 2, maxWave = 3, weight = 1.4f },
            new EnemyVariant { id = "ghoul", prefab = ghoul, kind = EnemyKind.Normal, minWave = 3, maxWave = 3, weight = .9f },
        };
        var weights = profile.variantWeights.Where(w => w.id != "female" && w.id != "ghoul").ToList();
        weights.Add(new Outpost.Final.FinalProfile.VariantWeight { id = "female", weight = new Vector2(1f, 2.2f) });
        weights.Add(new Outpost.Final.FinalProfile.VariantWeight { id = "ghoul", weight = new Vector2(.4f, 1.8f) });
        profile.variantWeights = weights.ToArray();
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    /// Demo scenes, render-pipeline packages and lighting presets from the store packages are not part of the game.
    static void Clean(System.Text.StringBuilder log)
    {
        foreach (var p in new[] { "Assets/Female Zombie/DemoScene", "Assets/Female Zombie/HDPR.unitypackage", "Assets/Female Zombie/UPR.unitypackage", "Assets/Female Zombie/README.pdf",
            "Assets/_GhoulZombie/GhoulScene.unity", "Assets/_GhoulZombie/GhoulSceneSettings.lighting", "Assets/_GhoulZombie/PPS_Ghoul.asset", "Assets/_GhoulZombie/Floor.mat", "Assets/_GhoulZombie/Black.mat",
            "Assets/_GhoulZombie/GhoulMaterial.mat", "Assets/PolyOne/Rocks Stylized/Scene", "Assets/PolyOne/Rocks Stylized/Materials/Plane_M.mat" })
            if (AssetDatabase.DeleteAsset(p)) log.Append("deleted " + p + "; ");
        log.AppendLine();
    }

    /// The female zombie ships with Standard materials on some exports: make sure every one renders in URP.
    static void Female(System.Text.StringBuilder log)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Female Zombie/Art/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            log.Append(m.name + ":" + m.shader.name + " ");
            if (m.shader == lit) continue;
            var albedo = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null; var normal = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            m.shader = lit;
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Smoothness", .28f);
            EditorUtility.SetDirty(m);
        }
        log.AppendLine();
    }

    /// Ghoul: legacy clips become a Generic rig with in-place motion and a sane size.
    static void GhoulImport(System.Text.StringBuilder log)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(GhoulFbx);
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.motionNodeName = "Character1_Reference/Character1_Hips";
        mi.importAnimation = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        var clips = (mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations).Where(c => c.name != "Animations").ToArray();
        foreach (var c in clips)
        {
            bool loop = c.name == "Run" || c.name == "Walk" || c.name == "Idle";
            c.loopTime = loop; c.loopPose = loop;
            // Forward travel of the hips becomes root motion, which the brain never applies: the ghoul runs in place
            // and the NavMeshAgent moves the body. Height and turn stay baked into the pose.
            c.lockRootRotation = c.lockRootHeightY = true; c.lockRootPositionXZ = false;
            c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
        }
        mi.clipAnimations = clips;
        mi.SaveAndReimport();
        // Size from the bind pose: scale the import so the ghoul stands about two metres.
        var probe = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GhoulFbx));
        float height = probe.GetComponentInChildren<SkinnedMeshRenderer>().bounds.size.y;
        Object.DestroyImmediate(probe);
        if (Mathf.Abs(height - GhoulHeight) > .05f)
        {
            mi.globalScale *= GhoulHeight / height;
            mi.SaveAndReimport();
        }
        log.AppendLine("ghoul height " + height.ToString("0.00") + " -> scale " + mi.globalScale.ToString("0.000"));
    }

    static AnimatorController GhoulController()
    {
        string path = Enemies + "Enemy_Ghoul.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        foreach (var t in new[] { "Attack", "Throw", "Scream", "Die" }) ctrl.AddParameter(t, AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("DeathType", AnimatorControllerParameterType.Int);
        ctrl.AddParameter("AltWalk", AnimatorControllerParameterType.Bool);
        var clips = AssetDatabase.LoadAllAssetsAtPath(GhoulFbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
        var sm = ctrl.layers[0].stateMachine;

        var move = sm.AddState("Locomotion");
        var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", useAutomaticThresholds = false };
        AssetDatabase.AddObjectToAsset(tree, ctrl);
        tree.AddChild(clips["Idle"], 0); tree.AddChild(clips["Walk"], 1.2f); tree.AddChild(clips["Run"], 3.4f);
        move.motion = tree; sm.defaultState = move;

        AnimatorState Once(string name, string clip, float speed = 1)
        {
            var s = sm.AddState(name); s.motion = clips[clip]; s.speed = speed;
            var back = s.AddTransition(move); back.hasExitTime = true; back.exitTime = .92f; back.duration = .12f;
            return s;
        }
        void From(AnimatorState s, string trigger, float blend)
        {
            var t = sm.AddAnyStateTransition(s); t.AddCondition(AnimatorConditionMode.If, 0, trigger); t.duration = blend; t.canTransitionToSelf = false;
        }
        From(Once("Attack", "Attack1"), "Attack", .08f);
        From(Once("Throw", "Attack2", 1.1f), "Throw", .08f);
        From(Once("Scream", "Attack1", .6f), "Scream", .1f);
        var death = sm.AddState("Death"); death.motion = clips["Death"];
        From(death, "Die", .1f);
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    const string FatFbx = "Assets/ArtStore3D/Fat Zombie(Low Poly)/Model/FatZombie.fbx";

    /// Bloater gets its own body (ArtStore3D Fat Zombie) instead of the walker mesh; the prefab path, and so its GUID in every catalog, stays.
    public static string Bloater()
    {
        var log = new System.Text.StringBuilder();
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ArtStore3D/Fat Zombie(Low Poly)/Materials/FatZombie_Mat.mat");
        if (mat.shader.name != "Universal Render Pipeline/Lit")
        {
            string tex = "Assets/ArtStore3D/Fat Zombie(Low Poly)/Textures/FatZombie_";
            mat.shader = Shader.Find("Universal Render Pipeline/Lit");
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "AlbedoMap.png"));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "Normal.png")); mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "MetallicSmoothness.png")); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Smoothness", .45f);
            EditorUtility.SetDirty(mat);
        }
        var cfg = AssetDatabase.LoadAssetAtPath<EnemyConfig>(Enemies + "Configs/Zombie_Bloater.asset");
        cfg.tint = Color.white; cfg.visualScale = 1.05f; EditorUtility.SetDirty(cfg);
        Prefab("Zombie_Bloater", FatFbx, cfg, null, "Bloater", log);
        // Keep the head at the others' height (~1.7 m, measured in play) and widen the frame so it reads as heavy, not small.
        var root = PrefabUtility.LoadPrefabContents(Enemies + "Prefabs/Zombie_Bloater.prefab");
        var model = root.transform.Find("Model"); model.localPosition *= .97f; model.localScale = new Vector3(1.25f, .97f, 1.25f);
        var capsule = root.GetComponent<CapsuleCollider>(); capsule.radius *= 1.25f; capsule.height = 1.9f; capsule.center = Vector3.up * .95f;
        var agent = root.GetComponent<NavMeshAgent>(); agent.radius *= 1.2f; agent.height = 1.9f;
        PrefabUtility.SaveAsPrefabAsset(root, Enemies + "Prefabs/Zombie_Bloater.prefab"); PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        return log.ToString() + " shader " + mat.shader.name;
    }

    static GameObject[] Rocks(params int[] ids) => System.Array.ConvertAll(ids, i =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/PolyOne/Rocks Stylized/Prefabs/SM_Rocks_{i:00}.prefab"));

    public static string Throwers()
    {
        var rock = AssetDatabase.LoadAssetAtPath<GameObject>(Rock);
        var f = Config("Zombie_Female", c =>
        {
            c.walkSpeed = 1.6f; c.runSpeed = 4.1f;
            c.throwProjectile = rock; c.throwVariety = Rocks(1, 6, 10, 11); c.keepDistance = 13; c.throwRange = 16; c.throwMinRange = 4;
            c.throwCooldown = 2.6f; c.throwDamage = 7; c.throwSpeed = 19; c.throwRelease = .5f; c.throwRockScale = .2f;
        });
        var g = Config("Zombie_Ghoul", c =>
        {
            c.throwProjectile = rock; c.throwVariety = Rocks(2, 4, 5, 7, 8); c.keepDistance = 15; c.throwRange = 21; c.throwMinRange = 5;
            c.throwCooldown = 5.4f; c.throwDamage = 22; c.throwSpeed = 10; c.throwRelease = .62f; c.throwRockScale = .58f;
        });
        AssetDatabase.SaveAssets();
        return $"female rocks {f.throwVariety.Length} ghoul rocks {g.throwVariety.Length}";
    }

    static EnemyConfig Config(string name, System.Action<EnemyConfig> setup)
    {
        string path = Enemies + "Configs/" + name + ".asset";
        var c = AssetDatabase.LoadAssetAtPath<EnemyConfig>(path);
        if (c == null) { c = Object.Instantiate(AssetDatabase.LoadAssetAtPath<EnemyConfig>(Enemies + "Configs/Zombie_Walker.asset")); AssetDatabase.CreateAsset(c, path); }
        setup(c); c.name = name; c.kind = EnemyKind.Normal;
        EditorUtility.SetDirty(c);
        return c;
    }

    /// Same root as Zombie_Walker (capsule, agent, health, brain, bar, minimap blip); only the model and its sizes change.
    static GameObject Prefab(string name, string fbx, EnemyConfig cfg, RuntimeAnimatorController controller, string label, System.Text.StringBuilder log)
    {
        var root = PrefabUtility.LoadPrefabContents(Enemies + "Prefabs/Zombie_Walker.prefab");
        var old = root.transform.Find("Model");
        var oldAnimator = old.GetComponent<Animator>();
        if (controller == null) controller = oldAnimator.runtimeAnimatorController;
        Object.DestroyImmediate(old.gameObject);

        var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
        model.name = "Model"; model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.layer;
        foreach (var legacy in model.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(legacy);
        var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().First();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = false;

        // Feet on the ground: the lowest point of the bind pose sits at the root.
        var bounds = model.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        model.transform.localPosition = new Vector3(-(bounds.center.x - root.transform.position.x), -(bounds.min.y - root.transform.position.y), -(bounds.center.z - root.transform.position.z));
        float height = bounds.size.y;

        Transform head;
        if (animator.avatar.isHuman)
        {
            string bone = animator.avatar.humanDescription.human.First(h => h.humanName == "Head").boneName;
            head = model.GetComponentsInChildren<Transform>().First(t => t.name == bone);
        }
        else head = model.GetComponentsInChildren<Transform>().First(t => t.name.EndsWith("Head"));

        var health = root.GetComponent<EnemyHealth>(); health.config = cfg; health.headBone = head;
        var brain = root.GetComponent<EnemyBrain>(); brain.config = cfg; brain.animator = animator;
        var capsule = root.GetComponent<CapsuleCollider>(); capsule.height = Mathf.Max(1.6f, height); capsule.center = Vector3.up * capsule.height * .5f;
        var agent = root.GetComponent<NavMeshAgent>(); agent.height = capsule.height;
        var bar = root.GetComponent<EnemyHealthBar>(); bar.label = label;
        root.name = name;
        log.AppendLine(name + " height " + height.ToString("0.00") + " head " + head.name + " avatar " + animator.avatar.name + " human " + animator.avatar.isHuman + " ctrl " + controller.name);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Enemies + "Prefabs/" + name + ".prefab");
        PrefabUtility.UnloadPrefabContents(root);
        return prefab;
    }
}
