using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Outpost.EditorTools
{
    /// <summary>
    /// Audits prop placements (towers, vehicles, lamps, barrels, containers, barricades, cables)
    /// across BlackoutCity and TacticalOutpost_Solo using real Physics raycasts and tight mesh bounds.
    /// Produces a structured report + close-up diagnostic shots in Logs/SceneAudit/.
    /// </summary>
    [InitializeOnLoad]
    public static class ScenePlacementAudit
    {
        const string CityScene = "Assets/Scenes/Final/BlackoutCity.unity";
        const string SoloScene = "Assets/Scenes/TacticalOutpost_Solo.unity";
        const string OutDir = "Logs/SceneAudit";
        const string PendingAuditFlag = "Logs/SceneAudit/.run_audit";
        const string PendingFixFlag = "Logs/SceneAudit/.run_fix";
        const string PendingGraffitiFlag = "Logs/SceneAudit/.restore_graffiti";
        const string PendingBaseCampGapFlag = "Logs/SceneAudit/.fix_basecamp_gap";
        const string PendingPostMergeFlag = "Logs/SceneAudit/.post_merge_sync";

        static ScenePlacementAudit()
        {
            EditorApplication.delayCall += TryRunPending;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                    EditorApplication.delayCall += TryRunPending;
            };
        }

        static void TryRunPending()
        {
            if (Application.isBatchMode) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryRunPending;
                return;
            }
            if (File.Exists(PendingPostMergeFlag))
            {
                try { File.Delete(PendingPostMergeFlag); } catch { }
                ReapplyCityFixesPostMerge();
                return;
            }
            if (File.Exists(PendingBaseCampGapFlag))
            {
                try { File.Delete(PendingBaseCampGapFlag); } catch { }
                CloseBaseCampGap();
                return;
            }
            if (File.Exists(PendingGraffitiFlag))
            {
                try { File.Delete(PendingGraffitiFlag); } catch { }
                RestoreNoHelpComing();
                return;
            }
            if (File.Exists(PendingFixFlag))
            {
                try { File.Delete(PendingFixFlag); } catch { }
                RunFixAll(false);
                return;
            }
            if (File.Exists(PendingAuditFlag))
            {
                try { File.Delete(PendingAuditFlag); } catch { }
                RunAudit(false);
            }
        }

        [MenuItem("Tactical Outpost/Audit Scene Asset Placements")]
        public static void RunAuditMenu() => RunAudit(true);

        static void RunAudit(bool promptSave)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (promptSave && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(OutDir);
            var prev = SceneManager.GetActiveScene().path;
            var sb = new StringBuilder();

            AuditScene(CityScene, "city", sb);
            AuditScene(SoloScene, "solo", sb);

            string reportPath = Path.Combine(OutDir, "audit_report.txt");
            File.WriteAllText(reportPath, sb.ToString());
            Debug.Log("[AUDIT] Saved report to " + reportPath);

            if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
        }

        static void AuditScene(string scenePath, string tag, StringBuilder sb)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            sb.AppendLine("============================================================");
            sb.AppendLine($"SCENE: {scenePath}");
            sb.AppendLine("============================================================");

            int groundMask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker", "Player", "Enemy");
            var candidates = CollectAuditTargets(tag == "city");
            sb.AppendLine($"Checked {candidates.Count} prop roots.");

            var issues = new List<(GameObject go, Bounds b, float maxGap, float minGap, float clipDepth, string clipWith, string reason)>();

            foreach (var go in candidates)
            {
                var b = TightBounds(go);
                if (b.size.sqrMagnitude < 0.0001f) continue;

                // Temporarily disable own colliders so downward raycasts hit the surface UNDER the prop.
                var ownCols = go.GetComponentsInChildren<Collider>(true);
                var wasEnabled = new bool[ownCols.Length];
                for (int i = 0; i < ownCols.Length; i++)
                {
                    wasEnabled[i] = ownCols[i].enabled;
                    ownCols[i].enabled = false;
                }
                Physics.SyncTransforms();

                float minGround = float.MaxValue, maxGround = float.MinValue;
                int hits = 0;
                float ex = Mathf.Max(0.15f, b.extents.x * 0.78f);
                float ez = Mathf.Max(0.15f, b.extents.z * 0.78f);
                Vector2[] pts =
                {
                    new Vector2(0f, 0f),
                    new Vector2(-ex, -ez), new Vector2(ex, -ez),
                    new Vector2(-ex,  ez), new Vector2(ex,  ez),
                };
                float rayStartY = b.min.y + Mathf.Clamp(b.size.y * 0.45f, 0.5f, 2.2f);
                foreach (var off in pts)
                {
                    Vector3 origin = new Vector3(b.center.x + off.x, rayStartY, b.center.z + off.y);
                    if (Physics.Raycast(origin, Vector3.down, out var h, 18f, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        minGround = Mathf.Min(minGround, h.point.y);
                        maxGround = Mathf.Max(maxGround, h.point.y);
                        hits++;
                    }
                }

                for (int i = 0; i < ownCols.Length; i++) ownCols[i].enabled = wasEnabled[i];
                Physics.SyncTransforms();

                float maxGap = hits > 0 ? (b.min.y - minGround) : 99f;   // positive = floating corner above ground
                float minGap = hits > 0 ? (b.min.y - maxGround) : 99f;   // negative = sunken below highest ground point
                float slopeSpan = hits > 0 ? (maxGround - minGround) : 0f;

                // Horizontal clipping check against walls/buildings/other props (ignore floor pushes).
                float worstClip = 0f;
                string clipWith = "";
                foreach (var c in ownCols)
                {
                    if (!c.enabled || c.isTrigger) continue;
                    foreach (var other in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        if (other == c || other.isTrigger || other.transform.IsChildOf(go.transform)) continue;
                        if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, other, other.transform.position, other.transform.rotation, out var dir, out float dist))
                        {
                            if (Mathf.Abs(dir.y) > 0.72f) continue; // resting on floor
                            if (dist > worstClip) { worstClip = dist; clipWith = other.name; }
                        }
                    }
                }

                bool isHero = go.name.IndexOf("Tower", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("Pickup", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("Bike", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("Car", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.name.IndexOf("Work light", StringComparison.OrdinalIgnoreCase) >= 0;

                var reasons = new List<string>();
                if (hits == 0) reasons.Add("NO_GROUND");
                else
                {
                    if (minGap > 0.08f) reasons.Add($"FLOATING_ALL({minGap:0.00}m)");
                    else if (maxGap > 0.14f) reasons.Add($"OVERHANG({maxGap:0.00}m, span={slopeSpan:0.00}m)");
                    if (minGap < -0.35f) reasons.Add($"SUNKEN({minGap:0.00}m)");
                }
                if (worstClip > 0.12f) reasons.Add($"CLIP({worstClip:0.00}m w/{clipWith})");

                if (reasons.Count > 0 || (isHero && (maxGap > 0.06f || minGap < -0.18f || worstClip > 0.06f)))
                {
                    issues.Add((go, b, maxGap, minGap, worstClip, clipWith, reasons.Count > 0 ? string.Join(", ", reasons) : $"HERO_CHECK(gap={minGap:0.00}..{maxGap:0.00} clip={worstClip:0.00})"));
                }
            }

            // Sort worst anomalies first.
            issues.Sort((a, b) =>
            {
                float sa = Mathf.Max(Mathf.Abs(a.maxGap), a.clipDepth);
                float sbv = Mathf.Max(Mathf.Abs(b.maxGap), b.clipDepth);
                return sbv.CompareTo(sa);
            });

            sb.AppendLine($"Found {issues.Count} flagged items:");
            int shotCount = 0;
            foreach (var it in issues)
            {
                string path = GetHierarchyPath(it.go.transform);
                sb.AppendLine($"  - [{it.reason}] {path} | pos={it.go.transform.position:F2} | minY={it.b.min.y:0.00} size={it.b.size:F2}");

                // Capture close-up diagnostic screenshots for Towers + top floating/clipping props in City.
                bool wantShot = tag == "city" && (it.go.name.Contains("Tower") || (shotCount < 8 && (it.maxGap > 0.18f || it.clipDepth > 0.25f)));
                if (wantShot && shotCount < 10)
                {
                    string shotFile = Path.Combine(OutDir, $"{tag}_{shotCount:00}_{Sanitize(it.go.name)}.png");
                    CaptureCloseUp(it.b, shotFile);
                    shotCount++;
                }
            }

            // Always inspect all 4 Corner Towers, Work lights, Street lamps, and Cables endpoints in BlackoutCity.
            if (tag == "city")
            {
                sb.AppendLine("--- ALL CORNER TOWERS & WORK LIGHTS DETAIL ---");
                foreach (var go in candidates.Where(g => g.name.Contains("Tower") || g.name.Contains("Work light") || g.name.Contains("work light")))
                {
                    var b = TightBounds(go);
                    sb.AppendLine($"  TOWER/LIGHT: {GetHierarchyPath(go.transform)} pos={go.transform.position:F2} boundsMin={b.min:F2} boundsMax={b.max:F2}");
                }
                sb.AppendLine("--- ALL STREET LAMPS (lamp_pole_single) ---");
                var lampsRoot = GameObject.Find("Street lamps");
                if (lampsRoot != null)
                {
                    int idx = 0;
                    foreach (var r in lampsRoot.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("lamp_pole_single")))
                    {
                        var b = r.bounds;
                        sb.AppendLine($"  LAMP[{idx++}] active={r.gameObject.activeInHierarchy} {r.name} pos={r.transform.position:F2} minY={b.min.y:0.00} maxY={b.max.y:0.00}");
                    }
                }
                var cablesGo = GameObject.Find("Cables");
                if (cablesGo != null && cablesGo.TryGetComponent<MeshFilter>(out var cmf) && cmf.sharedMesh != null)
                {
                    var m = cmf.sharedMesh;
                    sb.AppendLine($"--- CABLES MESH: verts={m.vertexCount} tris={m.triangles.Length / 3} bounds={m.bounds} ---");
                }
            }
        }

        static List<GameObject> CollectAuditTargets(bool isCity)
        {
            var result = new List<GameObject>();
            var seen = new HashSet<GameObject>();

            if (isCity)
            {
                // Audit everything placed under Grid, Dressing, Street lamps (leave Poly Haven Armory workbench untouched).
                string[] groupNames = { "Grid", "Dressing", "Street lamps" };
                foreach (var gn in groupNames)
                {
                    var root = GameObject.Find(gn);
                    if (root == null) continue;
                    CollectPropsRecursive(root.transform, result, seen);
                }
            }
            else
            {
                foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    if (root.name.ToLowerInvariant().Contains("terrain") || root.name.ToLowerInvariant().Contains("ground")) continue;
                    CollectPropsRecursive(root.transform, result, seen);
                }
            }
            return result;
        }

        static void CollectPropsRecursive(Transform t, List<GameObject> list, HashSet<GameObject> seen)
        {
            if (!t.gameObject.activeInHierarchy) return;
            string nl = t.name.ToLowerInvariant();
            if (nl.Contains("litter") || nl.Contains("stain") || nl.Contains("rubble") || nl.Contains("cables")
                || nl.Contains("signs and graffiti") || nl.Contains("scorch") || nl.Contains("rain")
                || nl.Contains("ground") || nl.Contains("floor") || nl.Contains("road") || nl.Contains("asphalt")
                || nl.Contains("building") || nl.Contains("wall") || nl.Contains("fence") || nl.Contains("armory pad")
                || nl.Contains("quarantine boundaries"))
                return;

            bool isTargetRoot = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
                || nl.Contains("corner tower")
                || nl.Contains("watchtower")
                || nl.Contains("watch_tower")
                || nl.Contains("work light")
                || nl.Contains("lamp_pole_single")
                || nl.Contains("citypickup")
                || nl.Contains("citybike")
                || nl.Contains("burningbarrel")
                || nl.Contains("cargo_container");

            if (isTargetRoot)
            {
                if (seen.Add(t.gameObject) && t.GetComponentInChildren<MeshRenderer>() != null)
                    list.Add(t.gameObject);
                return;
            }

            for (int i = 0; i < t.childCount; i++)
                CollectPropsRecursive(t.GetChild(i), list, seen);
        }

        static Bounds TightBounds(GameObject go)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = mf.GetComponent<Renderer>();
                var mesh = mf.sharedMesh;
                if (mesh == null || r == null || !r.enabled) continue;
                string rn = r.name.ToLowerInvariant();
                if (rn.Contains("beam") || rn.Contains("dust") || rn.Contains("halo") || rn.Contains("light")) continue;
                var m = mf.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    var w = m.MultiplyPoint3x4(v);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; }
                    else b.Encapsulate(w);
                }
            }
            return b;
        }

        static string GetHierarchyPath(Transform t)
        {
            var stack = new Stack<string>();
            while (t != null) { stack.Push(t.name); t = t.parent; }
            return string.Join("/", stack);
        }

        static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        static void CaptureCloseUp(Bounds b, string outPath)
        {
            float dist = Mathf.Clamp(b.size.magnitude * 1.45f, 4.5f, 16f);
            Vector3 target = new Vector3(b.center.x, b.min.y + b.size.y * 0.35f, b.center.z);
            Vector3 camPos = target + new Vector3(dist * 0.72f, Mathf.Clamp(b.size.y * 0.45f, 1.4f, 5.5f), -dist * 0.72f);

            var camGo = new GameObject("AuditCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            camGo.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(target - camPos));

            // Add a soft fill headlight on the audit camera so dark undersides/legs are clearly visible.
            var fill = camGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.intensity = 18f;
            fill.range = dist * 2.2f;
            fill.shadows = LightShadows.None;

            const int W = 960, H = 540;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

            var rb = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
            rb.WaitForCompletion();
            if (!rb.hasError)
            {
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.SetPixelData(rb.GetData<byte>(), 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        [MenuItem("Tactical Outpost/Fix Misplaced Scene Assets")]
        public static void RunFixMenu() => RunFixAll(true);

        static void RestoreNoHelpComing()
        {
            var prev = SceneManager.GetActiveScene().path;
            var scene = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var signsRoot = GameObject.Find("Signs and graffiti");
            if (signsRoot == null)
            {
                var dress = GameObject.Find("Dressing");
                signsRoot = new GameObject("Signs and graffiti");
                if (dress != null) signsRoot.transform.SetParent(dress.transform, false);
            }

            // Remove any prior Base Camp Graffiti_Help copy (keep the North Avenue one at z~61 intact!).
            for (int i = signsRoot.transform.childCount - 1; i >= 0; i--)
            {
                var ch = signsRoot.transform.GetChild(i);
                if (ch.name == "Graffiti_Help" && ch.position.x > 30f)
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Prefabs/City/City Graffiti_Help.mat");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/TacticalOutpost/Textures/City/Graffiti_Help.png");
            float width = 4.6f;
            float height = tex != null ? width * tex.height / tex.width : 2.3f;
            int mask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker", "Player", "Enemy");

            // Target the moved Base Camp blue container (its original host!) directly using its actual bounds & orientation,
            // or fall back to raycasting the flat concrete building wall right behind Base Camp.
            GameObject placed = null;
            GameObject hostContainer = null;
            float bestDist = float.MaxValue;
            var baseCamp = GameObject.Find("Dressing/Base camp");
            if (baseCamp != null)
            {
                for (int i = 0; i < baseCamp.transform.childCount; i++)
                {
                    var c = baseCamp.transform.GetChild(i).gameObject;
                    if (!c.name.Contains("Cargo_container")) continue;
                    float d = Vector3.Distance(c.transform.position, new Vector3(57.5f, 3.8f, -12.5f));
                    if (d < bestDist) { bestDist = d; hostContainer = c; }
                }
            }

            if (hostContainer != null)
            {
                var cb = TightBounds(hostContainer);
                // Find the outward horizontal face of the container pointing most toward the Base Camp courtyard (-X/+Z).
                Vector3 toCourtyard = (new Vector3(44f, cb.center.y, -4f) - cb.center).normalized;
                Vector3 f = Vector3.ProjectOnPlane(hostContainer.transform.forward, Vector3.up).normalized;
                Vector3 r = Vector3.ProjectOnPlane(hostContainer.transform.right, Vector3.up).normalized;
                Vector3[] normals = { f, -f, r, -r };
                // Prefer a broadside face (longer horizontal dimension) facing the courtyard.
                Vector3 chosenNormal = normals[0];
                float bestScore = -99f;
                float faceSpan = 3.0f;
                foreach (var n in normals)
                {
                    float dot = Vector3.Dot(n, toCourtyard);
                    // Measure width perpendicular to n along the container bounds.
                    Vector3 perp = Vector3.Cross(Vector3.up, n).normalized;
                    float span = Mathf.Abs(perp.x) * cb.size.x + Mathf.Abs(perp.z) * cb.size.z;
                    float score = dot + (span > 5f ? 0.65f : -0.4f);
                    if (score > bestScore) { bestScore = score; chosenNormal = n; faceSpan = span; }
                }

                // Raycast straight into the chosen face from outside so the Quad sits exactly 3.5cm off the real mesh surface.
                Vector3 rayFrom = cb.center + chosenNormal * (Mathf.Max(cb.size.x, cb.size.z) + 2f);
                if (Physics.Raycast(rayFrom, -chosenNormal, out var h, 16f, mask, QueryTriggerInteraction.Ignore))
                {
                    float w = Mathf.Min(4.6f, faceSpan * 0.62f);
                    float ht = tex != null ? w * tex.height / tex.width : w * 0.5f;
                    ht = Mathf.Min(ht, cb.size.y * 0.78f);
                    w = tex != null ? ht * tex.width / tex.height : ht * 2f;

                    placed = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    UnityEngine.Object.DestroyImmediate(placed.GetComponent<Collider>());
                    placed.name = "Graffiti_Help";
                    placed.transform.SetParent(signsRoot.transform, false);
                    placed.transform.rotation = Quaternion.LookRotation(-h.normal, Vector3.up);
                    placed.transform.position = new Vector3(h.point.x, cb.center.y + 0.05f, h.point.z) + h.normal * 0.045f;
                    placed.transform.localScale = new Vector3(w, ht, 0.03f);
                    if (mat != null) placed.GetComponent<MeshRenderer>().sharedMaterial = mat;

                    Debug.Log($"[AUDIT_FIX] Restored Graffiti_Help flush on {hostContainer.name} @ {placed.transform.position:F2} (size {w:0.0}x{ht:0.0})");
                    CaptureLookAt(placed.transform.position + h.normal * 6.5f + Vector3.up * 0.8f, placed.transform.position,
                        Path.Combine(OutDir, "after_no_help_coming.png"));
                }
            }

            if (placed != null)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            else Debug.LogWarning("[AUDIT_FIX] Could not mount Graffiti_Help on Base Camp container.");

            if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
        }

        [MenuItem("Tactical Outpost/Close Base Camp Gap with NO HELP COMING")]
        public static void CloseBaseCampGapMenu() => CloseBaseCampGap();

        static void CloseBaseCampGap()
        {
            Directory.CreateDirectory(OutDir);
            var prev = SceneManager.GetActiveScene().path;
            bool alreadyOpen = string.Equals(prev, CityScene, StringComparison.OrdinalIgnoreCase);
            var scene = alreadyOpen ? SceneManager.GetActiveScene() : EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var log = new StringBuilder();
            int groundMask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker", "Player", "Enemy");

            var baseCamp = GameObject.Find("Dressing/Base camp");
            if (baseCamp == null) baseCamp = GameObject.Find("Dressing");
            if (baseCamp == null)
            {
                Debug.LogError("[AUDIT_FIX] Missing Dressing/Base camp");
                return;
            }

            // Locate EVACUATION container (#3 at ~60.4, 3.0, +3.0) and lower alley container (#6 at ~63.5, 2.86, -1.27).
            GameObject gapContainer = null;
            GameObject evacContainer = null;
            float bestC6 = float.MaxValue, bestC3 = float.MaxValue;
            for (int i = 0; i < baseCamp.transform.childCount; i++)
            {
                var c = baseCamp.transform.GetChild(i).gameObject;
                if (!c.name.Contains("Cargo_container")) continue;
                var tb = TightBounds(c);
                log.AppendLine($"EXISTING {c.name}: center={tb.center:F2} min={tb.min:F2} max={tb.max:F2}");
                if (tb.min.y > 1.85f) continue; // lower alley containers only
                float d6 = Vector2.Distance(new Vector2(tb.center.x, tb.center.z), new Vector2(63.5f, -1.3f));
                float d3 = Vector2.Distance(new Vector2(tb.center.x, tb.center.z), new Vector2(60.4f, 3.0f));
                if (d6 < bestC6) { bestC6 = d6; gapContainer = c; }
                if (d3 < bestC3) { bestC3 = d3; evacContainer = c; }
            }
            if (gapContainer == null)
            {
                log.AppendLine("FAILED: lower alley container #6 not found.");
                File.WriteAllText(Path.Combine(OutDir, "basecamp_gap.txt"), log.ToString());
                Debug.LogError("[AUDIT_FIX] " + log);
                return;
            }

            // Disable gapContainer's own colliders while measuring exact curb & floor geometry around the alley.
            var ownCols = gapContainer.GetComponentsInChildren<Collider>(true);
            var wasEn = new bool[ownCols.Length];
            for (int i = 0; i < ownCols.Length; i++) { wasEn[i] = ownCols[i].enabled; ownCols[i].enabled = false; }
            Physics.SyncTransforms();

            Bounds evacB = evacContainer != null && evacContainer != gapContainer
                ? TightBounds(evacContainer)
                : new Bounds(new Vector3(60.4f, 3.0f, 3.0f), new Vector3(4.5f, 3.4f, 8.7f));
            Bounds origB = TightBounds(gapContainer);

            // Place container #6 cleanly behind EVAC container (min.x = evacB.max.x + 0.35m) so there is zero clipping.
            float targetMinX = evacB.max.x + 0.35f;
            float probeX = targetMinX + origB.extents.x;

            // Measure exact Z of the concrete terrace retaining wall on the South (-Z) side of the alley!
            float curbZ = -8.15f;
            if (Physics.Raycast(new Vector3(probeX, 1.65f, -2.0f), Vector3.back, out var curbHit, 12f, groundMask, QueryTriggerInteraction.Ignore))
            {
                curbZ = curbHit.point.z;
                log.AppendLine($"MEASURED CURB HIT: {curbHit.collider.name} at {curbHit.point:F2} (normal={curbHit.normal:F2})");
            }
            else
            {
                // Fallback: step South with downward rays to find where ground steps up >0.4m onto the terrace!
                float baseY = 1.2f;
                if (Physics.Raycast(new Vector3(probeX, 5f, -3f), Vector3.down, out var bh, 10f, groundMask, QueryTriggerInteraction.Ignore))
                    baseY = bh.point.y;
                for (float z = -3.5f; z >= -11f; z -= 0.15f)
                {
                    if (Physics.Raycast(new Vector3(probeX, 5f, z), Vector3.down, out var dh, 10f, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        if (dh.point.y - baseY > 0.35f) { curbZ = z + 0.15f; break; }
                    }
                }
                log.AppendLine($"MEASURED CURB STEP: curbZ={curbZ:F2} (baseY={baseY:F2})");
            }

            // Park container #6 flush 12cm clear of the terrace wall, sealing 100% of the alley from EVAC container to terrace curb!
            float targetCenterX = targetMinX + origB.extents.x;
            float targetCenterZ = curbZ + 0.12f + origB.extents.z;
            Vector3 horizDelta = new Vector3(targetCenterX - origB.center.x, 0f, targetCenterZ - origB.center.z);

            // Sample ground under all 4 corners + center at destination and seat to lowest corner (-0.03m) so zero gap ever shows.
            float minGround = float.MaxValue, maxGround = float.MinValue;
            float ex = origB.extents.x * 0.85f, ez = origB.extents.z * 0.85f;
            Vector2[] pts = { Vector2.zero, new Vector2(-ex, -ez), new Vector2(ex, -ez), new Vector2(-ex, ez), new Vector2(ex, ez) };
            foreach (var off in pts)
            {
                if (Physics.Raycast(new Vector3(targetCenterX + off.x, 4.5f, targetCenterZ + off.y), Vector3.down, out var gh, 10f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    if (gh.point.y < 1.95f) // ignore stray curb hits
                    {
                        minGround = Mathf.Min(minGround, gh.point.y);
                        maxGround = Mathf.Max(maxGround, gh.point.y);
                    }
                }
            }
            if (minGround > 100f) minGround = origB.min.y;
            float dy = (minGround - 0.03f) - origB.min.y;

            Undo.RecordObject(gapContainer.transform, "Close Base Camp Gap");
            gapContainer.transform.position += new Vector3(horizDelta.x, dy, horizDelta.z);

            for (int i = 0; i < ownCols.Length; i++) ownCols[i].enabled = wasEn[i];
            Physics.SyncTransforms();

            var cb = TightBounds(gapContainer);
            log.AppendLine($"MOVED {gapContainer.name} -> bounds=({cb.min:F2}..{cb.max:F2}) ground=({minGround:F2}..{maxGround:F2})");

            // Move Base Camp Graffiti_Help ("NO HELP COMING") cleanly onto the exposed West-facing (-X) broadside!
            var signsRoot = GameObject.Find("Signs and graffiti");
            if (signsRoot == null)
            {
                var dress = GameObject.Find("Dressing");
                signsRoot = new GameObject("Signs and graffiti");
                if (dress != null) signsRoot.transform.SetParent(dress.transform, false);
            }
            for (int i = signsRoot.transform.childCount - 1; i >= 0; i--)
            {
                var ch = signsRoot.transform.GetChild(i);
                if (ch.name == "Graffiti_Help" && ch.position.x > 30f)
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacticalOutpost/Prefabs/City/City Graffiti_Help.mat");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/TacticalOutpost/Textures/City/Graffiti_Help.png");

            Vector3 f = Vector3.ProjectOnPlane(gapContainer.transform.forward, Vector3.up).normalized;
            Vector3 r = Vector3.ProjectOnPlane(gapContainer.transform.right, Vector3.up).normalized;
            Vector3[] normals = { f, -f, r, -r };
            Vector3 chosenNormal = Vector3.left;
            float bestScore = -99f;
            float faceSpan = cb.size.z;
            foreach (var n in normals)
            {
                float dot = Vector3.Dot(n, Vector3.left); // -X facing Base Camp player
                Vector3 perp = Vector3.Cross(Vector3.up, n).normalized;
                float spanW = Mathf.Abs(perp.x) * cb.size.x + Mathf.Abs(perp.z) * cb.size.z;
                float score = dot + (spanW > 5f ? 0.8f : -0.5f);
                if (score > bestScore) { bestScore = score; chosenNormal = n; faceSpan = spanW; }
            }

            float w = Mathf.Min(4.6f, faceSpan * 0.56f);
            float ht = tex != null ? w * tex.height / tex.width : w * 0.5f;
            ht = Mathf.Min(ht, cb.size.y * 0.74f);
            w = tex != null ? ht * tex.width / tex.height : ht * 2f;

            // Center NO HELP COMING right in the exposed gap window between EVAC container (evacB.min.z) and the terrace wall (curbZ)!
            float windowMidZ = (evacB.min.z + curbZ) * 0.5f;
            float targetZ = Mathf.Clamp(windowMidZ, cb.min.z + w * 0.54f, cb.max.z - w * 0.54f);
            Vector3 aimPoint = new Vector3(cb.center.x, cb.center.y + 0.08f, targetZ);
            Vector3 rayFrom = aimPoint + chosenNormal * (Mathf.Max(cb.size.x, cb.size.z) + 2f);
            if (Physics.Raycast(rayFrom, -chosenNormal, out var h, 16f, groundMask, QueryTriggerInteraction.Ignore))
            {
                var graf = GameObject.CreatePrimitive(PrimitiveType.Quad);
                UnityEngine.Object.DestroyImmediate(graf.GetComponent<Collider>());
                graf.name = "Graffiti_Help";
                graf.transform.SetParent(signsRoot.transform, false);
                graf.transform.rotation = Quaternion.LookRotation(-h.normal, Vector3.up);
                graf.transform.position = new Vector3(h.point.x, aimPoint.y, h.point.z) + h.normal * 0.045f;
                graf.transform.localScale = new Vector3(w, ht, 0.03f);
                if (mat != null) graf.GetComponent<MeshRenderer>().sharedMaterial = mat;

                log.AppendLine($"MOUNTED Graffiti_Help: pos={graf.transform.position:F2} normal={h.normal:F2} size={w:0.0}x{ht:0.0}");
                CaptureLookAt(new Vector3(44.5f, 3.0f, -2.5f), graf.transform.position, Path.Combine(OutDir, "after_basecamp_gap.png"));
                CaptureLookAt(graf.transform.position + h.normal * 7.2f + Vector3.up * 0.4f, graf.transform.position, Path.Combine(OutDir, "after_basecamp_gap_close.png"));
            }
            else
            {
                log.AppendLine("WARN: Graffiti_Help raycast missed container face!");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            File.WriteAllText(Path.Combine(OutDir, "basecamp_gap.txt"), log.ToString());
            Debug.Log("[AUDIT_FIX] CloseBaseCampGap done:\n" + log);

            if (!alreadyOpen && !string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
        }

        static void ReapplyCityFixesPostMerge()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Directory.CreateDirectory(OutDir);
            var prev = SceneManager.GetActiveScene().path;
            var log = new StringBuilder();

            // 1) Open team/main BlackoutCity fresh from disk (preserves Poly Haven Armory workbench & NavMesh)
            //    and re-apply prop grounding, Corner Tower SE, Quarantine boundaries, and clean Cables.asset.
            FixBlackoutCity(log);

            // 2) Fit Graffiti_Lights ("KEEP THE LIGHTS ON") cleanly inside its concrete retaining wall.
            var scene = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var signs = GameObject.Find("Signs and graffiti");
            if (signs != null)
            {
                var lights = signs.transform.Find("Graffiti_Lights");
                if (lights != null)
                {
                    lights.position = new Vector3(lights.position.x, 1.42f, lights.position.z);
                    lights.localScale = new Vector3(3.1f, 1.55f, 0.03f);
                    log.AppendLine($"FITTED Graffiti_Lights -> pos={lights.position:F2} scale={lights.localScale:F2}");
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 3) Close Base Camp alley gap with container #6 and mount NO HELP COMING front-and-center.
            CloseBaseCampGap();

            // 4) Capture verification shot of teammate's Poly Haven Armory + zero floating cables!
            scene = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);
            Physics.SyncTransforms();
            CaptureLookAt(new Vector3(13.5f, 4.2f, 9.5f), new Vector3(2.5f, 1.4f, 0.0f), Path.Combine(OutDir, "after_merge_armory.png"));

            File.WriteAllText(Path.Combine(OutDir, "post_merge_sync.txt"), log.ToString());
            Debug.Log("[AUDIT_FIX] Post-merge BlackoutCity sync complete!");

            if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
        }

        static void RunFixAll(bool promptSave)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (promptSave && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(OutDir);
            var prev = SceneManager.GetActiveScene().path;
            var log = new StringBuilder();

            FixBlackoutCity(log);
            FixIndustrialDuplicates(log);

            File.WriteAllText(Path.Combine(OutDir, "fix_report.txt"), log.ToString());
            Debug.Log("[AUDIT_FIX] Complete. See Logs/SceneAudit/fix_report.txt");

            // Immediately run a fresh post-fix audit to verify results!
            var postAudit = new StringBuilder();
            AuditScene(CityScene, "city_after", postAudit);
            File.WriteAllText(Path.Combine(OutDir, "audit_after.txt"), postAudit.ToString());

            // Refresh clean BlackoutCity.png & IndustrialMap.png previews automatically after fixes!
            if (File.Exists("Logs/MapScout/.pending_capture")) { try { File.Delete("Logs/MapScout/.pending_capture"); } catch { } }
            MapPreviewCapture.CaptureFinals();

            if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
                EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
        }

        static void FixBlackoutCity(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);
            Physics.SyncTransforms();
            log.AppendLine("=== FIXING BLACKOUTCITY ===");

            int groundMask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker", "Player", "Enemy");
            var candidates = CollectAuditTargets(true);

            // 1) Fix Corner Towers, Containers, Dumpsters, Concrete Barriers, Pallet Bags, Wooden Boxes, and Vehicles.
            int fixedProps = 0;
            foreach (var go in candidates)
            {
                string nl = go.name.ToLowerInvariant();
                if (nl.Contains("dry") || nl.Contains("work light")) continue;

                // Street lamps handled specially using narrow base footprint (never penalized for their overhanging arm).
                if (nl.Contains("lamp_pole_single")) continue;

                bool isVehicle = nl.Contains("citypickup") || nl.Contains("citybike");
                bool isTower = nl.Contains("corner tower");

                if (!MeasurePlacement(go, groundMask, false, out var b, out float maxGap, out float minGap, out float slopeSpan, out float worstClip, out string clipWith, out float avgGround, out Vector3 avgNormal))
                    continue;

                bool needsFix = isVehicle
                    ? (maxGap > 0.10f || minGap < -0.20f || worstClip > 0.08f)
                    : (maxGap > 0.22f || minGap < -0.35f || worstClip > 0.14f);

                if (!needsFix) continue;

                Vector3 origPos = go.transform.position;
                Quaternion origRot = go.transform.rotation;

                if (isVehicle)
                {
                    // Seat all 4 wheels flush to the road slope without floating overhangs.
                    Vector3 targetPos = origPos;
                    if (worstClip > 0.06f)
                        FindClearSpot(go, b, groundMask, 3.2f, 0.25f, out targetPos, out avgGround, out avgNormal);
                    else
                        targetPos.y += (avgGround - b.min.y - 0.03f);

                    go.transform.position = targetPos;
                    // Align gently to road slope if reasonable (never flip bikes lying on their side).
                    if (nl.Contains("citypickup") && avgNormal.y > 0.92f)
                    {
                        Vector3 fwd = Vector3.ProjectOnPlane(go.transform.forward, avgNormal).normalized;
                        if (fwd.sqrMagnitude > 0.1f)
                            go.transform.rotation = Quaternion.LookRotation(fwd, avgNormal);
                    }
                    // Final exact vertical seat after slope alignment.
                    if (MeasurePlacement(go, groundMask, false, out var b2, out _, out _, out _, out _, out _, out float g2, out _))
                        go.transform.position += Vector3.up * (g2 - b2.min.y - 0.03f);

                    Physics.SyncTransforms();
                    fixedProps++;
                    log.AppendLine($"  VEHICLE FIXED: {GetHierarchyPath(go.transform)} {origPos:F2} -> {go.transform.position:F2} (was gap={maxGap:0.00} clip={worstClip:0.00})");
                    continue;
                }

                float searchRadius = isTower ? 6.5f : 8.5f;
                float maxAllowedSpan = isTower ? 0.14f : 0.24f;
                if (FindClearSpot(go, b, groundMask, searchRadius, maxAllowedSpan, out Vector3 bestPos, out float bestGround, out _))
                {
                    go.transform.position = bestPos;
                    Physics.SyncTransforms();
                    // Re-measure to confirm improvement before committing.
                    MeasurePlacement(go, groundMask, false, out var bAfter, out float gapAfter, out float minAfter, out _, out float clipAfter, out _, out _, out _);
                    float beforeScore = Mathf.Max(0f, maxGap) + Mathf.Max(0f, -minGap) + worstClip * 1.5f;
                    float afterScore = Mathf.Max(0f, gapAfter) + Mathf.Max(0f, -minAfter) + clipAfter * 1.5f;
                    if (afterScore < beforeScore - 0.08f)
                    {
                        fixedProps++;
                        log.AppendLine($"  PROP FIXED: {GetHierarchyPath(go.transform)} {origPos:F2} -> {go.transform.position:F2} | gap {maxGap:0.00}->{gapAfter:0.00}, min {minGap:0.00}->{minAfter:0.00}, clip {worstClip:0.00}->{clipAfter:0.00}");
                        if (isTower) CaptureCloseUp(bAfter, Path.Combine(OutDir, "after_" + Sanitize(go.name) + ".png"));
                    }
                    else
                    {
                        go.transform.SetPositionAndRotation(origPos, origRot);
                        Physics.SyncTransforms();
                        log.AppendLine($"  PROP KEPT (no cleaner spot): {GetHierarchyPath(go.transform)} score {beforeScore:0.00} vs {afterScore:0.00}");
                    }
                }
                else
                {
                    log.AppendLine($"  PROP SKIPPED (no flat spot within {searchRadius}m): {GetHierarchyPath(go.transform)}");
                }
            }

            // 2) Fix Street Lamps (base footprint only: +/-0.24m) so poles never sink or stab into hedges/fences.
            int fixedLamps = 0;
            var lampsRoot = GameObject.Find("Street lamps");
            if (lampsRoot != null)
            {
                var lampRoots = new HashSet<GameObject>();
                foreach (var r in lampsRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.name.StartsWith("lamp_pole_single")) continue;
                    var rootGo = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject) ?? r.gameObject;
                    lampRoots.Add(rootGo);
                }
                foreach (var lamp in lampRoots)
                {
                    if (!MeasurePlacement(lamp, groundMask, true, out var b, out float maxGap, out float minGap, out _, out float worstClip, out string clipWith, out float avgGround, out _))
                        continue;
                    if (maxGap > 0.14f || minGap < -0.35f || worstClip > 0.15f)
                    {
                        Vector3 orig = lamp.transform.position;
                        if (FindClearSpot(lamp, b, groundMask, 4.0f, 0.18f, out Vector3 bestPos, out _, out _, narrowBase: true))
                        {
                            lamp.transform.position = bestPos;
                            Physics.SyncTransforms();
                            fixedLamps++;
                            log.AppendLine($"  LAMP FIXED: {lamp.name} {orig:F2} -> {bestPos:F2} (was min={minGap:0.00} clip={worstClip:0.00} w/{clipWith})");
                        }
                        else if (minGap < -0.35f || maxGap > 0.14f)
                        {
                            lamp.transform.position += Vector3.up * (avgGround - b.min.y - 0.04f);
                            Physics.SyncTransforms();
                            fixedLamps++;
                            log.AppendLine($"  LAMP SEATED: {lamp.name} {orig:F2} -> {lamp.transform.position:F2} (was min={minGap:0.00})");
                        }
                    }
                }
            }

            // 3) Fix every Sign & Graffiti under "Signs and graffiti":
            //    - Restore right-side-up Cube UV roll on Sign_* boards (Unity Cube -Z outward face needs up.y < 0).
            //    - Snap any floating decal/sign (whose backing container moved) flush onto a solid wall behind it,
            //      or delete it cleanly if stranded in open mid-air (e.g. floating "NO HELP COMING").
            int fixedSigns = 0, removedSigns = 0;
            var signsRoot = GameObject.Find("Signs and graffiti");
            if (signsRoot != null)
            {
                var signChildren = new List<Transform>();
                for (int i = 0; i < signsRoot.transform.childCount; i++) signChildren.Add(signsRoot.transform.GetChild(i));

                foreach (var ch in signChildren)
                {
                    if (ch == null) continue;
                    // On Unity PrimitiveType.Cube (Sign_*), BlackoutCityBuilder intentionally applies +180 roll
                    // because Cube's face UV is inverted when viewed from -Z; keep Sign_* at up.y < 0 and Graffiti_* (Quad) at up.y > 0.
                    bool isCubeSign = ch.name.StartsWith("Sign_", StringComparison.OrdinalIgnoreCase);
                    if (isCubeSign && ch.up.y > 0.25f)
                    {
                        ch.Rotate(0f, 0f, 180f, Space.Self);
                        fixedSigns++;
                        log.AppendLine($"  SIGN ORIENTATION RESTORED: {ch.name} @ {ch.position:F2}");
                    }
                    else if (!isCubeSign && ch.up.y < -0.25f)
                    {
                        ch.Rotate(0f, 0f, 180f, Space.Self);
                        fixedSigns++;
                        log.AppendLine($"  GRAFFITI ORIENTATION RESTORED: {ch.name} @ {ch.position:F2}");
                    }

                    // Check whether a solid wall/container exists right behind the sign (+forward points into wall).
                    Vector3 intoWall = ch.forward;
                    Vector3 probeStart = ch.position - intoWall * 0.28f;
                    bool hasBacking = Physics.Raycast(probeStart, intoWall, out var hitClose, 0.65f, groundMask, QueryTriggerInteraction.Ignore)
                        && !hitClose.transform.IsChildOf(ch);

                    // Also verify left & right edges aren't floating wildly off the side of a wall.
                    if (hasBacking)
                    {
                        float halfW = Mathf.Max(0.4f, ch.lossyScale.x * 0.38f);
                        bool leftOk = Physics.Raycast(probeStart - ch.right * halfW, intoWall, 0.85f, groundMask, QueryTriggerInteraction.Ignore);
                        bool rightOk = Physics.Raycast(probeStart + ch.right * halfW, intoWall, 0.85f, groundMask, QueryTriggerInteraction.Ignore);
                        if (!leftOk && !rightOk) hasBacking = false;
                    }

                    if (!hasBacking)
                    {
                        // Try snapping backward onto a clean flat vertical surface within 6m; otherwise delete stranded floating decal.
                        bool snapped = false;
                        if (Physics.Raycast(probeStart, intoWall, out var hitFar, 6.5f, groundMask, QueryTriggerInteraction.Ignore)
                            && !hitFar.transform.IsChildOf(ch) && Mathf.Abs(hitFar.normal.y) < 0.30f)
                        {
                            float halfW = Mathf.Max(0.4f, ch.lossyScale.x * 0.36f);
                            Vector3 backN = -hitFar.normal;
                            Vector3 checkOrigin = hitFar.point + hitFar.normal * 0.25f;
                            bool lOk = Physics.Raycast(checkOrigin - ch.right * halfW, backN, 0.65f, groundMask, QueryTriggerInteraction.Ignore);
                            bool rOk = Physics.Raycast(checkOrigin + ch.right * halfW, backN, 0.65f, groundMask, QueryTriggerInteraction.Ignore);
                            if (lOk && rOk)
                            {
                                ch.position = hitFar.point + hitFar.normal * (isCubeSign ? 0.04f : 0.03f);
                                snapped = true;
                                fixedSigns++;
                                log.AppendLine($"  FLOATING SIGN SNAPPED TO WALL: {ch.name} -> {ch.position:F2} (on {hitFar.collider.name})");
                            }
                        }
                        if (!snapped)
                        {
                            log.AppendLine($"  FLOATING SIGN REMOVED (no backing wall): {ch.name} @ {ch.position:F2}");
                            UnityEngine.Object.DestroyImmediate(ch.gameObject);
                            removedSigns++;
                        }
                    }
                }
            }

            // Capture verification close-up of the Base Camp container/EVAC sign area.
            CaptureCloseUp(new Bounds(new Vector3(58.5f, 2.6f, -3.5f), new Vector3(11f, 5f, 14f)), Path.Combine(OutDir, "after_basecamp_signs.png"));

            // 4) Build dramatic shipping-container quarantine boundaries behind all 3 zombie spawn avenues
            //    (North z=+85.5, South z=-84.5, West x=-97.5) so no avenue opens into an empty map void,
            //    while keeping 6+ meters of clear NavMesh room for every zombie spawn pocket!
            BuildQuarantineBoundaries(groundMask, log);

            // 5) Rebuild Cables.asset cleanly:
            //    - Ground feeder cables raycast ONLY against base City road/terrace & Armory pad (NEVER climbing crates, pallets, or tower roofs!).
            //    - Overhead lines anchor strictly to the real updated lamp_pole_single tops (ZERO mid-air Armory endpoints!).
            RebuildCleanCityCables(log);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            log.AppendLine($"SUMMARY BlackoutCity: props={fixedProps}, lamps={fixedLamps}, signsFixed={fixedSigns}, signsRemoved={removedSigns}");
        }

        static void BuildQuarantineBoundaries(int groundMask, StringBuilder log)
        {
            var dressing = GameObject.Find("Dressing");
            Transform parentRoot = dressing != null ? dressing.transform : null;
            var existing = GameObject.Find("Quarantine boundaries");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

            var holder = new GameObject("Quarantine boundaries");
            if (parentRoot != null) holder.transform.SetParent(parentRoot, false);

            var pfC1 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/Environment/Industrial/Containers/Cargo_container_v1/Cargo_container_v1_LD1close.prefab");
            var pfC2 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/Environment/Industrial/Containers/Cargo_container_v1/Cargo_container_v1_LD2close.prefab");
            var pfBarrier = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/Environment/Industrial/Concrete/Concrete_barrier_v1/PRE_Concrete Barrier_1.prefab");
            if (pfC1 == null)
                foreach (var guid in AssetDatabase.FindAssets("Cargo_container_v1_LD1close t:Prefab")) { pfC1 = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)); if (pfC1 != null) break; }
            if (pfC2 == null)
                foreach (var guid in AssetDatabase.FindAssets("Cargo_container_v1_LD2close t:Prefab")) { pfC2 = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)); if (pfC2 != null) break; }
            if (pfC1 == null) pfC1 = pfC2;
            if (pfC2 == null) pfC2 = pfC1;
            if (pfBarrier == null)
                foreach (var guid in AssetDatabase.FindAssets("PRE_Concrete Barrier_1 t:Prefab")) { pfBarrier = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)); if (pfBarrier != null) break; }
            if (pfC1 == null) { log.AppendLine("  BOUNDARIES: skipped (container prefab not found)"); return; }

            // Measure natural long axis of container & barrier at yaw=0 so broad sides ALWAYS face across the road!
            float ComputeBroadYaw(GameObject pf, bool spanAlongX, float jitterDeg = 0f)
            {
                var tmp = (GameObject)PrefabUtility.InstantiatePrefab(pf);
                tmp.transform.SetPositionAndRotation(Vector3.zero, pf.transform.rotation);
                Physics.SyncTransforms();
                var tb = TightBounds(tmp);
                bool naturalLongX = tb.size.x >= tb.size.z;
                UnityEngine.Object.DestroyImmediate(tmp);
                float baseYaw = (naturalLongX == spanAlongX) ? 0f : 90f;
                return baseYaw + jitterDeg;
            }

            float cYawX = ComputeBroadYaw(pfC1, spanAlongX: true);
            float cYawZ = ComputeBroadYaw(pfC1, spanAlongX: false);
            float bYawX = pfBarrier != null ? ComputeBroadYaw(pfBarrier, spanAlongX: true) : 0f;
            float bYawZ = pfBarrier != null ? ComputeBroadYaw(pfBarrier, spanAlongX: false) : 90f;

            var built = new List<GameObject>();

            // Helper: disable all already-placed boundary colliders during road raycast so nothing ever stacks accidentally on top of another prop.
            float SampleRoadY(float x, float z, float spanX, float spanZ)
            {
                var cols = holder.GetComponentsInChildren<Collider>(true);
                foreach (var c in cols) c.enabled = false;
                Physics.SyncTransforms();

                float minG = float.MaxValue;
                int hits = 0;
                Vector2[] offsets =
                {
                    Vector2.zero,
                    new Vector2(-spanX * 0.42f, -spanZ * 0.42f),
                    new Vector2( spanX * 0.42f, -spanZ * 0.42f),
                    new Vector2(-spanX * 0.42f,  spanZ * 0.42f),
                    new Vector2( spanX * 0.42f,  spanZ * 0.42f),
                };
                foreach (var o in offsets)
                {
                    if (Physics.Raycast(new Vector3(x + o.x, 10f, z + o.y), Vector3.down, out var h, 24f, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        minG = Mathf.Min(minG, h.point.y);
                        hits++;
                    }
                }
                foreach (var c in cols) c.enabled = true;
                Physics.SyncTransforms();
                return hits > 0 ? minG : 0f;
            }

            Bounds PlaceGrounded(GameObject pf, string name, float x, float z, float yaw)
            {
                if (pf == null) return default;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, holder.transform);
                go.name = name;
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * pf.transform.rotation;
                Physics.SyncTransforms();
                var b = TightBounds(go);
                float roadY = SampleRoadY(x, z, b.size.x, b.size.z);
                go.transform.position = new Vector3(x - b.center.x, roadY - b.min.y - 0.04f, z - b.center.z);
                Outpost.PCG.PcgArena.EnsureSolid(go);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
                Physics.SyncTransforms();
                built.Add(go);
                return TightBounds(go);
            }

            // Stack a 2nd-story container flush steel-on-steel directly onto a base container's measured roof (ZERO floating gap!).
            void PlaceStackedOn(GameObject pf, string name, Bounds baseA, Bounds baseB, float yaw)
            {
                if (pf == null) return;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, holder.transform);
                go.name = name;
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * pf.transform.rotation;
                Physics.SyncTransforms();
                var b = TightBounds(go);
                float cx = (baseA.center.x + baseB.center.x) * 0.5f;
                float cz = (baseA.center.z + baseB.center.z) * 0.5f;
                float roofY = Mathf.Min(baseA.max.y, baseB.max.y) - 0.02f;
                go.transform.position = new Vector3(cx - b.center.x, roofY - b.min.y, cz - b.center.z);
                Outpost.PCG.PcgArena.EnsureSolid(go);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
                Physics.SyncTransforms();
                built.Add(go);
            }

            // 1) NORTH AVENUE solid broadside container wall at z = +86.5 (spans x = -9 .. +16, 7.5m behind farthest North spawn at z=+79).
            var nW = PlaceGrounded(pfC1, "Boundary_North_W", -4.8f, 86.5f, cYawX);
            var nC = PlaceGrounded(pfC2, "Boundary_North_C",  3.3f, 86.5f, cYawX);
            var nE = PlaceGrounded(pfC1, "Boundary_North_E", 11.4f, 86.5f, cYawX);
            PlaceStackedOn(pfC2, "Boundary_North_Top1", nW, nC, cYawX);
            PlaceStackedOn(pfC1, "Boundary_North_Top2", nC, nE, cYawX);
            PlaceGrounded(pfBarrier, "Boundary_North_B1", -2.2f, 82.8f, bYawX + 4f);
            PlaceGrounded(pfBarrier, "Boundary_North_B2",  3.2f, 82.6f, bYawX - 2f);
            PlaceGrounded(pfBarrier, "Boundary_North_B3",  8.6f, 82.9f, bYawX + 3f);

            // 2) SOUTH AVENUE solid broadside container wall at z = -85.5 (spans x = -10 .. +14, 7.5m behind farthest South spawn at z=-78).
            var sW = PlaceGrounded(pfC2, "Boundary_South_W", -6.1f, -85.5f, cYawX);
            var sC = PlaceGrounded(pfC1, "Boundary_South_C",  2.0f, -85.5f, cYawX);
            var sE = PlaceGrounded(pfC2, "Boundary_South_E", 10.1f, -85.5f, cYawX);
            PlaceStackedOn(pfC1, "Boundary_South_Top1", sW, sC, cYawX);
            PlaceStackedOn(pfC2, "Boundary_South_Top2", sC, sE, cYawX);
            PlaceGrounded(pfBarrier, "Boundary_South_B1", -3.4f, -81.8f, bYawX - 3f);
            PlaceGrounded(pfBarrier, "Boundary_South_B2",  2.0f, -81.6f, bYawX + 2f);
            PlaceGrounded(pfBarrier, "Boundary_South_B3",  7.4f, -81.9f, bYawX - 4f);

            // 3) WEST STREET solid broadside container wall at x = -98.5 (spans z = -12 .. +12, 7.5m behind farthest West spawn at x=-91).
            var wS = PlaceGrounded(pfC1, "Boundary_West_S", -98.5f, -7.9f, cYawZ);
            var wC = PlaceGrounded(pfC2, "Boundary_West_C", -98.5f,  0.2f, cYawZ);
            var wN = PlaceGrounded(pfC1, "Boundary_West_N", -98.5f,  8.3f, cYawZ);
            PlaceStackedOn(pfC2, "Boundary_West_Top1", wS, wC, cYawZ);
            PlaceStackedOn(pfC1, "Boundary_West_Top2", wC, wN, cYawZ);
            PlaceGrounded(pfBarrier, "Boundary_West_B1", -94.8f, -5.2f, bYawZ + 3f);
            PlaceGrounded(pfBarrier, "Boundary_West_B2", -94.6f,  0.2f, bYawZ - 2f);
            PlaceGrounded(pfBarrier, "Boundary_West_B3", -94.9f,  5.6f, bYawZ + 4f);

            log.AppendLine($"  QUARANTINE BOUNDARIES BUILT: {built.Count} tightly-aligned broadside containers/barriers (cYawX={cYawX}, cYawZ={cYawZ}, bYawX={bYawX}, bYawZ={bYawZ})");

            // Capture verification shots looking straight down each avenue from the player's side!
            CaptureLookAt(new Vector3(3.2f, 5.5f, 65f),  new Vector3(3.2f, 3.0f, 86.5f),  Path.Combine(OutDir, "after_boundary_north.png"));
            CaptureLookAt(new Vector3(2.0f, 5.5f, -64f), new Vector3(2.0f, 3.0f, -85.5f), Path.Combine(OutDir, "after_boundary_south.png"));
            CaptureLookAt(new Vector3(-76f, 5.5f, 0.2f), new Vector3(-98.5f, 3.0f, 0.2f), Path.Combine(OutDir, "after_boundary_west.png"));
        }

        static void CaptureLookAt(Vector3 camPos, Vector3 target, string outPath)
        {
            var camGo = new GameObject("AuditLookCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 54f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            camGo.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(target - camPos));
            var fill = camGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.intensity = 22f;
            fill.range = 45f;
            fill.shadows = LightShadows.None;

            const int W = 960, H = 540;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var rb = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
            rb.WaitForCompletion();
            if (!rb.hasError)
            {
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.SetPixelData(rb.GetData<byte>(), 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        static void RebuildCleanCityCables(StringBuilder log)
        {
            var cablesGo = GameObject.Find("Cables");
            if (cablesGo == null || !cablesGo.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null)
            {
                log.AppendLine("  CABLES: skipped (not found)");
                return;
            }
            var mesh = mf.sharedMesh;

            // Collect ONLY base City architecture + Armory pad colliders for clean ground cable draping (exclude Dressing props & Corner Towers!).
            var disabledForCables = new List<Collider>();
            foreach (var groupName in new[] { "Dressing", "Street lamps", "Armory (objective)" })
            {
                var g = GameObject.Find(groupName);
                if (g == null) continue;
                foreach (var c in g.GetComponentsInChildren<Collider>(false))
                    if (c.enabled) { c.enabled = false; disabledForCables.Add(c); }
            }
            foreach (var towerName in new[] { "Corner Tower NE", "Corner Tower SE", "Corner Tower NW", "Corner Tower SW" })
            {
                var g = GameObject.Find(towerName);
                if (g == null) continue;
                foreach (var c in g.GetComponentsInChildren<Collider>(false))
                    if (c.enabled) { c.enabled = false; disabledForCables.Add(c); }
            }
            Physics.SyncTransforms();

            int cityFloorMask = ~LayerMask.GetMask("Ignore Raycast", "UI", "Marker", "Player", "Enemy");
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void AddTube(List<Vector3> pts, float r)
            {
                const int S = 6;
                int start = verts.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    var d = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                    if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
                    var a = Vector3.Cross(d, Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up).normalized;
                    var b = Vector3.Cross(d, a);
                    for (int k = 0; k <= S; k++)
                    {
                        float ang = k * 6.2831853f / S;
                        var n = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                        verts.Add(pts[i] + n * r);
                        norms.Add(n);
                        uvs.Add(new Vector2(k / (float)S, i));
                    }
                }
                for (int i = 0; i < pts.Count - 1; i++)
                    for (int k = 0; k < S; k++)
                    {
                        int q = start + i * (S + 1) + k;
                        tris.Add(q); tris.Add(q + 1); tris.Add(q + S + 1);
                        tris.Add(q + 1); tris.Add(q + S + 2); tris.Add(q + S + 1);
                    }
            }

            void AddGroundCable(Vector2 a, Vector2 b, float wobble, float r, float phase)
            {
                var pts = new List<Vector3>();
                float len = (b - a).magnitude;
                int n = Mathf.CeilToInt(len / 0.45f);
                var side = new Vector2(-(b - a).y, (b - a).x).normalized;
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    float w = Mathf.Sin(Mathf.PI * t) * wobble * (Mathf.Sin(t * len * 0.33f + phase) + 0.5f * Mathf.Sin(t * len * 0.81f + phase * 2f));
                    var q = Vector2.Lerp(a, b, t) + side * w;
                    // Raycast from modest height (5.5m) onto City road/terrace so we never snap onto roofs or elevated planters.
                    float y = 0f;
                    if (Physics.Raycast(new Vector3(q.x, 5.5f, q.y), Vector3.down, out var h, 14f, cityFloorMask, QueryTriggerInteraction.Ignore))
                        y = h.point.y;
                    pts.Add(new Vector3(q.x, y + r * 0.85f, q.y));
                }
                // Reject any abrupt vertical cliff climb (>0.45m per step) by clamping to smooth contour.
                for (int pass = 0; pass < 4; pass++)
                    for (int i = 1; i < pts.Count - 1; i++)
                    {
                        var m = pts[i];
                        float avg = (pts[i - 1].y + pts[i + 1].y) * 0.5f;
                        if (Mathf.Abs(m.y - avg) > 0.35f) m.y = avg;
                        else m.y = Mathf.Max(m.y, avg - 0.02f);
                        pts[i] = m;
                    }
                AddTube(pts, r);
            }

            void AddHangingCable(Vector3 a, Vector3 b, float sag, float r)
            {
                var pts = new List<Vector3>();
                for (int i = 0; i <= 18; i++)
                {
                    float t = i / 18f;
                    pts.Add(Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t));
                }
                AddTube(pts, r);
            }

            // Ground feeder cables hugging asphalt from Armory pad out to the nearby streets (staying on road/terrace, never climbing towers or pallets!).
            for (int i = 0; i < 3; i++)
                AddGroundCable(new Vector2(6.8f, -5.5f + i * 0.35f), new Vector2(23.5f, -7.2f + i * 0.25f), 0.45f, 0.045f, 1.1f + i * 0.7f);
            AddGroundCable(new Vector2(6.8f, 3.0f), new Vector2(21.5f, 17.5f), 0.45f, 0.042f, 2.3f);
            AddGroundCable(new Vector2(-5.2f, 4.0f), new Vector2(-24.0f, 6.4f), 0.65f, 0.045f, 0.8f);

            // Re-enable disabled colliders before querying lamp bounds.
            foreach (var c in disabledForCables) if (c != null) c.enabled = true;
            Physics.SyncTransforms();

            // Overhead power lines strictly between real street lamp tops (ZERO mid-air Armory cables!).
            var lampsRoot = GameObject.Find("Street lamps");
            if (lampsRoot != null)
            {
                var tops = lampsRoot.GetComponentsInChildren<MeshRenderer>(false)
                    .Where(r => r.name.StartsWith("lamp_pole_single"))
                    .Select(r => new Vector3(r.transform.position.x, r.bounds.max.y - 0.2f, r.transform.position.z))
                    .ToList();
                foreach (var pair in new[] { (0, 1), (1, 2), (0, 6), (3, 4), (4, 5), (3, 6), (6, 7), (7, 8) })
                {
                    if (pair.Item2 >= tops.Count) continue;
                    for (int k = 0; k < 2; k++)
                        AddHangingCable(tops[pair.Item1] + Vector3.down * k * 0.35f,
                                        tops[pair.Item2] + Vector3.down * k * 0.35f,
                                        0.9f + k * 0.3f + Vector3.Distance(tops[pair.Item1], tops[pair.Item2]) * 0.018f,
                                        0.022f);
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            EditorUtility.SetDirty(mesh);
            log.AppendLine($"  CABLES REBUILT: verts={verts.Count}, tris={tris.Count / 3}, bounds={mesh.bounds}");
        }

        static void FixIndustrialDuplicates(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(SoloScene, OpenSceneMode.Single);
            log.AppendLine("=== FIXING TACTICALOUTPOST_SOLO EXACT DUPLICATES ===");
            int removed = 0;

            // Remove only exact co-located duplicate props (<2cm apart, same prefab source or mesh) causing Z-fighting shimmer.
            var candidates = CollectAuditTargets(false);
            var kept = new List<(GameObject go, string key, Vector3 pos)>();
            foreach (var go in candidates)
            {
                if (go == null) continue;
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                string key = mf.sharedMesh.name;
                Vector3 pos = go.transform.position;
                bool dup = false;
                foreach (var k in kept)
                {
                    if (k.key == key && (k.pos - pos).sqrMagnitude < 0.0009f && Quaternion.Angle(k.go.transform.rotation, go.transform.rotation) < 1f)
                    {
                        // Never remove objects with custom gameplay scripts or lights/particles.
                        if (go.GetComponentInChildren<Light>() == null && go.GetComponentInChildren<ParticleSystem>() == null)
                        {
                            log.AppendLine($"  DUPLICATE REMOVED: {GetHierarchyPath(go.transform)} @ {pos:F2} (matches {GetHierarchyPath(k.go.transform)})");
                            UnityEngine.Object.DestroyImmediate(go);
                            removed++;
                            dup = true;
                            break;
                        }
                    }
                }
                if (!dup) kept.Add((go, key, pos));
            }
            if (removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            log.AppendLine($"SUMMARY Solo: exact Z-fighting duplicates removed={removed}");
        }

        static bool MeasurePlacement(GameObject go, int groundMask, bool narrowBase,
            out Bounds b, out float maxGap, out float minGap, out float slopeSpan,
            out float worstClip, out string clipWith, out float avgGround, out Vector3 avgNormal)
        {
            b = TightBounds(go);
            maxGap = minGap = slopeSpan = worstClip = avgGround = 0f;
            clipWith = "";
            avgNormal = Vector3.up;
            if (b.size.sqrMagnitude < 0.0001f) return false;

            var ownCols = go.GetComponentsInChildren<Collider>(true);
            var wasEnabled = new bool[ownCols.Length];
            for (int i = 0; i < ownCols.Length; i++) { wasEnabled[i] = ownCols[i].enabled; ownCols[i].enabled = false; }
            Physics.SyncTransforms();

            float minG = float.MaxValue, maxG = float.MinValue, sumG = 0f;
            Vector3 sumN = Vector3.zero;
            int hits = 0;
            float cx = narrowBase ? go.transform.position.x : b.center.x;
            float cz = narrowBase ? go.transform.position.z : b.center.z;
            float ex = narrowBase ? 0.22f : Mathf.Max(0.15f, b.extents.x * 0.78f);
            float ez = narrowBase ? 0.22f : Mathf.Max(0.15f, b.extents.z * 0.78f);
            Vector2[] pts = { Vector2.zero, new Vector2(-ex, -ez), new Vector2(ex, -ez), new Vector2(-ex, ez), new Vector2(ex, ez) };
            float rayY = b.min.y + Mathf.Clamp(b.size.y * 0.45f, 0.5f, 2.2f);
            foreach (var off in pts)
            {
                if (Physics.Raycast(new Vector3(cx + off.x, rayY, cz + off.y), Vector3.down, out var h, 18f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    minG = Mathf.Min(minG, h.point.y);
                    maxG = Mathf.Max(maxG, h.point.y);
                    sumG += h.point.y;
                    sumN += h.normal;
                    hits++;
                }
            }

            for (int i = 0; i < ownCols.Length; i++) ownCols[i].enabled = wasEnabled[i];
            Physics.SyncTransforms();

            if (hits == 0) return false;
            maxGap = b.min.y - minG;
            minGap = b.min.y - maxG;
            slopeSpan = maxG - minG;
            avgGround = sumG / hits;
            avgNormal = sumN.sqrMagnitude > 0.001f ? sumN.normalized : Vector3.up;

            foreach (var c in ownCols)
            {
                if (!c.enabled || c.isTrigger) continue;
                foreach (var other in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, groundMask, QueryTriggerInteraction.Ignore))
                {
                    if (other == c || other.isTrigger || other.transform.IsChildOf(go.transform)) continue;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, other, other.transform.position, other.transform.rotation, out var dir, out float dist))
                    {
                        if (Mathf.Abs(dir.y) > 0.72f) continue;
                        if (dist > worstClip) { worstClip = dist; clipWith = other.name; }
                    }
                }
            }
            return true;
        }

        static bool FindClearSpot(GameObject go, Bounds origBounds, int groundMask, float maxRadius, float maxSlopeSpan,
            out Vector3 bestPos, out float bestGroundY, out Vector3 bestNormal, bool narrowBase = false)
        {
            Vector3 origPos = go.transform.position;
            bestPos = origPos;
            bestGroundY = origBounds.min.y;
            bestNormal = Vector3.up;
            float bestCost = float.MaxValue;
            bool found = false;

            float[] radii = { 0f, 0.5f, 1.0f, 1.6f, 2.3f, 3.1f, 4.0f, 5.2f, 6.5f, 7.5f };
            foreach (float r in radii)
            {
                if (r > maxRadius + 0.01f) break;
                int steps = r < 0.01f ? 1 : 16;
                for (int s = 0; s < steps; s++)
                {
                    float ang = s * Mathf.PI * 2f / steps;
                    Vector3 delta = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    go.transform.position = origPos + delta;
                    Physics.SyncTransforms();

                    if (!MeasurePlacement(go, groundMask, narrowBase, out var bTest, out _, out _, out float span, out _, out _, out float avgG, out var nrm))
                        continue;
                    if (span > maxSlopeSpan || nrm.y < 0.90f) continue;

                    // Seat vertically onto avgG, then re-test horizontal clipping!
                    Vector3 seatedPos = origPos + delta + Vector3.up * (avgG - bTest.min.y - 0.03f);
                    go.transform.position = seatedPos;
                    Physics.SyncTransforms();

                    if (!MeasurePlacement(go, groundMask, narrowBase, out _, out float gMax, out float gMin, out float span2, out float clip, out _, out float avgG2, out var nrm2))
                        continue;
                    if (span2 > maxSlopeSpan || clip > 0.05f || gMax > 0.16f || gMin < -0.22f) continue;

                    // Prefer smallest horizontal shift & smallest height jump from original level.
                    float dy = Mathf.Abs(avgG2 - origBounds.min.y);
                    float cost = r + dy * 1.4f + span2 * 5f + clip * 20f;
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestPos = seatedPos;
                        bestGroundY = avgG2;
                        bestNormal = nrm2;
                        found = true;
                    }
                }
                if (found && bestCost < 2.2f) break;
            }

            go.transform.position = origPos;
            Physics.SyncTransforms();
            return found;
        }
    }
}
