using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Outpost.Env;
using Outpost.PCG;

namespace Outpost.Final
{
    /// <summary>
    /// Scene references of Assets/Scenes/Final/BlackoutCity.unity plus the part of the map that PCG owns:
    /// which flanks are open and where the street barricades stand. Streets, buildings and dressing are authored.
    /// Layout = seed + wave + DDA difficulty, accepted only when every lane still has a complete NavMesh path.
    /// </summary>
    public sealed class CityMap : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/Final/BlackoutCity.unity";

        [Serializable]
        public sealed class Lane
        {
            public LaneId lane;
            public Vector3 gate, inward;
            public Transform[] street;        // spawn points on the avenue
            public Transform[] flank;         // spawn points behind the side gate
            public GameObject flankGate;      // closed unless PCG opens this flank
        }

        public Transform generator, playerSpawn, layoutRoot;      // generator = the armory in the plaza (field name kept for the scene data)
        public Lane[] lanes;
        public Transform[] slots;
        public GameObject[] kits;
        public Transform rain;
        public Transform beacons;
        public Renderer[] windows;
        public Vector2 playMin = new Vector2(-98, -86), playMax = new Vector2(63, 90);
        public float spacing = 7f, personalSpace = 8f, groundY;

        sealed class Placed { public GameObject go; public Transform slot; }
        readonly List<Placed> placed = new List<Placed>();
        NavMeshPath path;

        public int LayoutWave { get; private set; } = -1;
        public float LayoutDifficulty { get; private set; } = -1;
        public int Attempts { get; private set; }
        public int Requested { get; private set; }
        public int Kept { get; private set; }
        public bool Valid { get; private set; }
        public bool Fallback { get; private set; }
        public string Rejections { get; private set; } = "none";
        public IReadOnlyCollection<LaneId> OpenFlanks => openFlanks;
        public int Barricades => placed.Count;
        readonly List<LaneId> openFlanks = new List<LaneId>();

        // ---------------------------------------------------------------- difficulty to layout

        public static int BarricadeCount(float d) => Mathf.RoundToInt(Mathf.Lerp(9, 5, d));
        public static int FlankCount(float d) => d < .3f ? 0 : d < .75f ? 1 : d < .9f ? 2 : 3;
        public static int SupplyCount(float d) => Mathf.RoundToInt(Mathf.Lerp(4, 2, d));

        public string Summary()
        {
            return "City layout W" + LayoutWave + "  D " + LayoutDifficulty.ToString("0.00") + "  barricades " + placed.Count + "/" + Requested + " (kept " + Kept + ")  flanks "
                + (openFlanks.Count == 0 ? "closed" : string.Join("+", openFlanks)) + "  attempts " + Attempts + (Valid ? "  paths OK" : "  PATH FAIL") + (Fallback ? "  fallback" : "") + "  rejected: " + Rejections;
        }

        public int LayoutHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var f in openFlanks) h = h * 31 + (int)f;
                foreach (var p in placed) h = h * 31 + Mathf.RoundToInt(p.go.transform.position.x * 100) * 7 + Mathf.RoundToInt(p.go.transform.position.z * 100) + p.go.name.Length;
                return h;
            }
        }

        /// <summary>Generate and test. Barricades next to somebody, or in plain view, stay where they are.</summary>
        public IEnumerator Generate(int seed, int wave, float difficulty, NavMeshQueryFilter normal, NavMeshQueryFilter boss, IReadOnlyList<Vector3> people, Camera view)
        {
            var rng = new System.Random(unchecked(seed * 486187739 + wave * 7919 + Mathf.RoundToInt(difficulty * 20) * 131));
            LayoutWave = wave; LayoutDifficulty = difficulty; Requested = BarricadeCount(difficulty); Attempts = 0; Fallback = false;
            var reasons = new Dictionary<string, int>();
            void Reject(string why) { reasons.TryGetValue(why, out int n); reasons[why] = n + 1; }

            bool Frozen(Vector3 p) => people.Any(q => Flat(q - p).magnitude < personalSpace) || Seen(view, p);
            for (int i = placed.Count - 1; i >= 0; i--) if (!Frozen(placed[i].go.transform.position)) { Discard(placed[i].go); placed.RemoveAt(i); }
            var keep = placed.ToList(); Kept = keep.Count;

            openFlanks.Clear();
            openFlanks.AddRange(lanes.OrderBy(_ => rng.Next()).Take(FlankCount(difficulty)).Select(l => l.lane).OrderBy(l => l));
            foreach (var l in lanes) if (l.flankGate != null) l.flankGate.SetActive(!openFlanks.Contains(l.lane));

            const int limit = 12;
            for (Attempts = 1; Attempts <= limit + 1; Attempts++)
            {
                Fallback = Attempts > limit;
                if (!Fallback)
                    foreach (var slot in slots.OrderBy(_ => rng.Next()))
                    {
                        if (placed.Count >= Requested) break;
                        Vector3 at = slot.position + new Vector3(Signed(rng) * 1.1f, 0, Signed(rng) * 1.1f);
                        float yaw = slot.eulerAngles.y + Signed(rng) * 24f;
                        var kit = kits[rng.Next(kits.Length)];
                        if (placed.Any(p => p.slot == slot || Flat(p.go.transform.position - at).magnitude < spacing)) { Reject("Spacing"); continue; }
                        if (Frozen(at)) { Reject("NearPeople"); continue; }
                        // The jittered spot first, then the surveyed slot itself.
                        if (!Fits(kit, ref at, yaw, out string misfit))
                        {
                            at = slot.position; yaw = slot.eulerAngles.y;
                            if (!Fits(kit, ref at, yaw, out _)) { Reject(misfit); continue; }
                        }
                        placed.Add(new Placed { slot = slot, go = Build(kit, at, yaw) });
                    }
                Physics.SyncTransforms();
                yield return null; yield return null; yield return null;      // obstacles carve at the end of a frame
                Valid = Check(normal, boss, out string why);
                if (Valid || Fallback) break;
                Reject(why);
                foreach (var p in placed.Except(keep).ToList()) { Discard(p.go); placed.Remove(p); }
            }
            Rejections = reasons.Count == 0 ? "none" : string.Join(", ", reasons.Select(r => r.Key + " " + r.Value));
        }

        GameObject Build(GameObject kit, Vector3 at, float yaw)
        {
            var go = Instantiate(kit, at, Quaternion.Euler(0, yaw, 0), layoutRoot);
            go.name = kit.name; go.SetActive(true);
            Physics.SyncTransforms();                          // the next kit's overlap test must see this one
            return go;
        }

        const int Solid = 1 | 1 << 13;

        /// <summary>
        /// A kit stands only on flat, open street: every point of its footprint has ground within a few centimetres
        /// (no stairs, kerbs or ramps under it, so nothing hangs in the air) and its volume touches no wall, prop or
        /// other barricade. On success 'at' is moved down to the lowest ground point, so no part floats.
        /// </summary>
        public static bool Fits(GameObject kit, ref Vector3 at, float yaw, out string why)
        {
            var box = kit.GetComponent<NavMeshObstacle>();
            Vector3 size = box != null ? box.size : new Vector3(4, 1.2f, 2), center = box != null ? box.center : Vector3.up * .6f;
            var turn = Quaternion.Euler(0, yaw, 0);
            float low = float.MaxValue, high = float.MinValue;
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 1; j++)
                {
                    var p = at + turn * new Vector3(center.x + i * size.x * .24f, 0, center.z + j * size.z * .47f);
                    if (!Physics.Raycast(p + Vector3.up * 2.2f, Vector3.down, out var h, 4.5f, Solid, QueryTriggerInteraction.Ignore) || h.normal.y < .97f)
                    { why = "Uneven"; return false; }
                    low = Mathf.Min(low, h.point.y); high = Mathf.Max(high, h.point.y);
                }
            if (high - low > .09f) { why = "Uneven"; return false; }
            at.y = low;
            var middle = at + turn * new Vector3(center.x, 0, center.z) + Vector3.up * (.16f + size.y * .5f);
            if (Physics.CheckBox(middle, new Vector3(size.x * .5f + .25f, size.y * .5f, size.z * .5f + .25f), turn, Solid, QueryTriggerInteraction.Ignore))
            { why = "Blocked"; return false; }
            why = null; return true;
        }

        static void Discard(GameObject go) { go.SetActive(false); Destroy(go); }
        static float Signed(System.Random r) => (float)r.NextDouble() * 2 - 1;
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        static bool Seen(Camera cam, Vector3 p)
        {
            if (cam == null) return false;
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0 && v.z < 42 && v.x > -.12f && v.x < 1.12f && v.y > -.2f && v.y < 1.2f;
        }

        // ---------------------------------------------------------------- validation

        bool Check(NavMeshQueryFilter normal, NavMeshQueryFilter boss, out string why)
        {
            why = "PlayerPath";
            if (!Reaches(playerSpawn.position, normal)) return false;
            foreach (var l in lanes)
            {
                why = l.lane + "Path"; if (!l.street.All(s => Reaches(s.position, normal))) return false;
                why = l.lane + "Boss"; if (!Reaches(l.street[0].position, boss)) return false;
                why = l.lane + "Flank"; if (openFlanks.Contains(l.lane) && !Reaches(l.flank[0].position, normal)) return false;
            }
            why = null; return true;
        }

        public bool Reaches(Vector3 from, NavMeshQueryFilter filter)
        {
            path ??= new NavMeshPath();
            if (!NavMesh.SamplePosition(from, out var a, 2.5f, filter)) return false;
            Vector3 g = generator.position; g.y = groundY;      // pivot sits in the middle of the housing
            for (int i = 0; i < 4; i++)
            {
                var side = Quaternion.Euler(0, i * 90, 0) * Vector3.forward * (i % 2 == 0 ? 12f : 8.2f);
                if (!NavMesh.SamplePosition(g + side, out var b, 2.5f, filter)) continue;
                if (NavMesh.CalculatePath(a.position, b.position, filter, path) && path.status == NavMeshPathStatus.PathComplete) return true;
            }
            return false;
        }

        /// <summary>Seven entry points per lane; an open flank takes three of them.</summary>
        public List<Vector3> SpawnPositions(Lane l)
        {
            var list = l.street.Select(t => t.position).ToList();
            if (openFlanks.Contains(l.lane)) for (int i = 0; i < l.flank.Length && i < 3; i++) list[list.Count - 1 - i] = l.flank[i].position;
            return list;
        }

        public float GroundY(Vector3 p) => Physics.Raycast(new Vector3(p.x, 8.5f, p.z), Vector3.down, out var h, 20, 1 | 1 << 13) ? h.point.y : 0;

        // ---------------------------------------------------------------- living scenery

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        readonly List<KeyValuePair<Material, Color>> glass = new List<KeyValuePair<Material, Color>>();
        Light[] beaconLights; Renderer[] beaconLenses;
        MaterialPropertyBlock dark;
        float shownGrid = -1; bool beaconOn = true;
        AudioSource rainSound;

        void Awake()
        {
            // Private copies, so fading the city never edits the material assets.
            var copies = new Dictionary<Material, Material>();
            foreach (var r in windows)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.EndsWith(" lit")) continue;
                    if (!copies.TryGetValue(mats[i], out var c)) { copies[mats[i]] = c = new Material(mats[i]); glass.Add(new KeyValuePair<Material, Color>(c, c.GetColor(Emission))); }
                    mats[i] = c;
                }
                r.sharedMaterials = mats;
            }
            beaconLights = beacons != null ? beacons.GetComponentsInChildren<Light>() : new Light[0];
            beaconLenses = beacons != null ? beacons.GetComponentsInChildren<Renderer>() : new Renderer[0];
            dark = new MaterialPropertyBlock(); dark.SetColor(Emission, new Color(.06f, .02f, .004f));
            rainSound = gameObject.AddComponent<AudioSource>();
            rainSound.playOnAwake = false;
            rainSound.clip = RainLoop(); rainSound.loop = true; rainSound.spatialBlend = 0; rainSound.priority = 200;
            Outpost.UI.GameOptions.MarkManagedAudio(rainSound);
            Outpost.UI.GameOptions.OnAudioChanged += SyncRainAudio;
            SyncRainAudio();
            rainSound.Play();
            StartCoroutine(Storm());
        }

        void SyncRainAudio()
        {
            if (rainSound != null) rainSound.volume = .16f * Outpost.UI.GameOptions.ActiveSfxVolume;
        }

        void OnDestroy()
        {
            Outpost.UI.GameOptions.OnAudioChanged -= SyncRainAudio;
            foreach (var g in glass) Destroy(g.Key);
            if (rainSound != null && rainSound.clip != null) Destroy(rainSound.clip);
            if (thunder != null) Destroy(thunder);
            if (sky != null) Destroy(sky);
        }

        void LateUpdate()
        {
            float grid = DynamicBlackoutSystem.GlobalGridFactor;
            if (Mathf.Abs(grid - shownGrid) > .01f) { shownGrid = grid; foreach (var g in glass) g.Key.SetColor(Emission, g.Value * grid); }
            var cam = Camera.main;
            if (cam != null && rain != null) rain.position = cam.transform.position + Vector3.up * 8;
            bool on = Time.time % 1.1f < .55f;                                // battery powered: they outlive the grid
            if (on == beaconOn) return;
            beaconOn = on;
            foreach (var l in beaconLights) l.enabled = on;
            foreach (var r in beaconLenses) r.SetPropertyBlock(on ? null : dark);
        }

        AudioClip thunder; Material sky;

        /// <summary>Far lightning: for a blink the dead streets, and whatever walks in them, are visible. Thunder follows late.</summary>
        IEnumerator Storm()
        {
            var rng = new System.Random(); float Next(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            thunder = Thunder();
            sky = new Material(RenderSettings.skybox); RenderSettings.skybox = sky; float exposure = sky.GetFloat("_Exposure");
            // The name keeps DynamicBlackoutSystem from treating the flash as a lamp on the grid.
            var flash = new GameObject("Warm fire glow (lightning)").AddComponent<Light>(); flash.transform.SetParent(transform, false);
            flash.type = LightType.Directional; flash.color = new Color(.72f, .82f, 1f); flash.shadows = LightShadows.None; flash.enabled = false;
            yield return new WaitForSeconds(Next(9, 16));
            while (true)
            {
                flash.transform.rotation = Quaternion.Euler(Next(28, 50), Next(0, 360), 0);
                float power = Next(.55f, 1f); int pulses = rng.Next(2, 5);
                for (int i = 0; i < pulses; i++)
                {
                    float peak = power * Next(.45f, 1f), length = Next(.06f, .2f);
                    flash.enabled = true;
                    for (float t = 0; t < length; t += Time.deltaTime) { float k = peak * (1 - t / length); flash.intensity = 2.4f * k; sky.SetFloat("_Exposure", exposure * (1 + 5 * k)); yield return null; }
                    flash.enabled = false; sky.SetFloat("_Exposure", exposure);
                    yield return new WaitForSeconds(Next(.03f, .16f));
                }
                yield return new WaitForSeconds(Next(1.2f, 3.4f));
                rainSound.PlayOneShot(thunder, Mathf.Min(1, 3.2f * power));
                yield return new WaitForSeconds(Next(17, 42));
            }
        }

        static AudioClip Thunder()
        {
            const int rate = 22050, length = rate * 6; var data = new float[length]; var rng = new System.Random(31); float a = 0, b = 0, peak = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate, white = (float)rng.NextDouble() * 2 - 1;
                a += (white - a) * Mathf.Lerp(.09f, .012f, t / 2.5f); b += (a - b) * .06f;
                float roll = .55f + .45f * Mathf.Sin(t * 5.1f + 1.7f * Mathf.Sin(t * 2.3f));
                data[i] = b * roll * Mathf.Clamp01(t * 9) * Mathf.Exp(-t * .75f) * Mathf.Clamp01(6 - t); peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < length; i++) data[i] *= .9f / peak;
            var clip = AudioClip.Create("City thunder", length, 1, rate, false); clip.SetData(data, 0);
            return clip;
        }

        static AudioClip RainLoop()
        {
            const int rate = 22050, length = rate * 4, fade = rate / 2;
            var raw = new float[length + fade]; var rng = new System.Random(7); float low = 0, slow = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                float white = (float)rng.NextDouble() * 2 - 1;
                low += (white - low) * .32f; slow += (white - slow) * .02f;
                raw[i] = low * .5f + slow * .9f + (rng.NextDouble() > .9992 ? white * .35f : 0);
            }
            var data = new float[length];
            for (int i = 0; i < length; i++) data[i] = i < fade ? Mathf.Lerp(raw[length + i], raw[i], i / (float)fade) : raw[i];
            var clip = AudioClip.Create("City rain", length, 1, rate, false); clip.SetData(data, 0);
            return clip;
        }
    }
}
