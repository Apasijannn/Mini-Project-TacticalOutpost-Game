using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Outpost.UI;

namespace Outpost.Player
{
    /// <summary>Pesan singkat di HUD (mis. "+60 AMUNISI"). Dipanggil dari pickup dsb.</summary>
    public static class HudEvents
    {
        public static event Action<string, Color> Toast;
        public static void ShowToast(string text, Color color) { if (Toast != null) Toast(text, color); }
    }

    /// <summary>HUD lewat kode: crosshair, hit marker, daftar slot senjata (kanan bawah), amunisi, darah, layar damage, pesan gugur.</summary>
    public class FpsHud : MonoBehaviour
    {
        public WeaponManager manager;
        public PlayerHealth health;
        public FpsController controller;

        [Header("Skin (sprite dari aset 2D GUI Shooter, diisi builder)")]
        public Sprite sprSlotBg;
        public Sprite sprSlotFrame;
        public Sprite sprCross;
        public Sprite sprHitCross;
        public Sprite sprHeadCross;
        public Sprite sprBarBg;
        public Sprite sprBarFill;
        public Sprite sprAmmo;
        public Sprite sprHealth;

        FpsWeapon weapon { get { return manager != null ? manager.Current : null; } }

        Canvas canvas;
        Image[] cross = new Image[4];
        Image[] hitMark = new Image[4];
        Image healthFill, healthTrail, deathPanel, dot, crossImg, hitImg, headImg, blastFlash;
        HudFade damageFlash;
        float headUntil;
        TMP_Text ammoText, healthText, msgText, deathText, nameText, toastText;
        MilitaryText promptTyping, toastTyping, deathTyping;
        HudFade toastPanel, promptPanel;
        HudCompass compass;
        CanvasGroup visibility;
        GameObject viper;
        TMP_Text viperText, viperState;
        Image viperFill;
        string lastAction;
        int lastAllyHp, lastHealth = -1, lastMax = -1, lastAmmo = -1, lastReserve = -1;
        bool lastWasGrenade;
        FpsWeapon lastWeapon;
        float trail = 1f;
        bool deathShown;
        float hitUntil, flashAlpha, blastFlashAlpha, toastUntil;
        float spreadVis;

        class Slot { public Image bg, accent, icon; public RawImage glow; public TMP_Text num; public float t; }
        Slot[] slots;

        void Awake()
        {
            if (manager == null) manager = GetComponentInChildren<WeaponManager>(true);
            if (health == null) health = GetComponent<PlayerHealth>();
            if (controller == null) controller = GetComponent<FpsController>();
            Build();
        }

        void OnEnable()
        {
            if (health != null) { health.OnDamaged += OnDamaged; health.OnDied += OnDied; }
            if (manager != null && manager.weapons != null) foreach (var w in manager.weapons) if (w != null) w.OnHit += OnHit;
            FragGrenadeProjectile.OnAnyHit += OnHit;
            FragGrenadeProjectile.OnAnyDetonated += OnBlastDetonated;
            HudEvents.Toast += OnToast;
        }
        void OnDisable()
        {
            if (health != null) { health.OnDamaged -= OnDamaged; health.OnDied -= OnDied; }
            if (manager != null && manager.weapons != null) foreach (var w in manager.weapons) if (w != null) w.OnHit -= OnHit;
            FragGrenadeProjectile.OnAnyHit -= OnHit;
            FragGrenadeProjectile.OnAnyDetonated -= OnBlastDetonated;
            HudEvents.Toast -= OnToast;
        }

        void OnHit()
        {
            hitUntil = Time.time + 0.14f;
            if (Time.time - Outpost.Enemy.EnemyHealth.LastHeadshotTime < 0.08f)
            {
                headUntil = Time.time + 0.28f;
                OnToast("HEADSHOT", new Color(1f, 0.82f, 0.25f, 1f));
            }
        }
        void OnDamaged(Vector3 d) { flashAlpha = Mathf.Min(0.55f, flashAlpha + 0.35f); }
        void OnBlastDetonated(Vector3 center, float radius)
        {
            Camera cam = controller != null ? controller.playerCamera : Camera.main;
            if (cam == null) return;
            Vector3 toBlast = center - cam.transform.position;
            float dist = toBlast.magnitude;
            const float maxRange = 28f;
            if (dist >= maxRange) return;
            float prox = 1f - dist / maxRange;
            float look = dist > 0.01f ? Mathf.Clamp01(Vector3.Dot(cam.transform.forward, toBlast / dist)) : 1f;
            float intensity = prox * prox * (0.45f + 0.55f * look);
            blastFlashAlpha = Mathf.Max(blastFlashAlpha, Mathf.Clamp(intensity * 0.38f, 0.06f, 0.38f));
        }
        void OnToast(string s, Color c) { if (toastText == null) return; toastTyping.Speak(s); toastText.color = c; toastUntil = Time.time + 1.6f; }
        void OnDied()
        {
            var view = GetComponent<PlayerDeathView>();
            if (view != null)
            {
                view.Begin();
                foreach (Transform child in canvas.transform) if (child != deathPanel.transform && child != deathText.transform) child.gameObject.SetActive(false);
                deathPanel.color = new Color(0, 0, 0, .13f);
                var rect = (RectTransform)deathText.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, .16f); rect.anchoredPosition = Vector2.zero;
            }
            else ShowDeath();
            if (controller != null) controller.InputEnabled = false;
            FpsController.LockCursor(false);
        }
        void ShowDeath()
        {
            if (deathShown) return;
            deathShown = true; deathPanel.enabled = true; deathText.enabled = true;
            deathTyping.Speak("DEAD\n<size=28>Get back in the fight. Press ENTER to try again.</size>");
        }

        Image MakeImage(string n, Transform parent, Color c, Vector2 size, Vector2 pos, Vector2 anchor)
        {
            var go = new GameObject(n, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor;
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            var im = go.GetComponent<Image>(); im.color = c; im.raycastTarget = false;
            return im;
        }

        static Sprite disc;
        /// Anti-aliased white disc for the round badges (built once, no asset needed).
        static Sprite Disc()
        {
            if (disc != null) return disc;
            const int n = 64; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), Vector2.one * n * .5f);
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(n * .5f - d)));
                }
            t.Apply();
            return disc = Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one * .5f, 100);
        }

        /// Framed portrait (Resources/Portraits/name) with a round numbered badge on its lower-left corner.
        void Portrait(Transform parent, string name, Vector2 at, float size, string number, Color color)
        {
            var bl = Vector2.zero;
            var frame = HudStyle.Box(name + " frame", parent, bl, at, new Vector2(size, size), new Color(0, 0, 0, .75f));
            var face = new GameObject(name + " portrait", typeof(RectTransform), typeof(RawImage));
            face.transform.SetParent(frame.transform, false);
            var rt = (RectTransform)face.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.one * 2; rt.offsetMax = -Vector2.one * 2;
            var img = face.GetComponent<RawImage>(); img.raycastTarget = false;
            img.texture = Resources.Load<Texture2D>("Portraits/" + name);
            if (img.texture == null) img.color = new Color(.1f, .12f, .15f, 1);
            HudStyle.Box(name + " rim", frame.transform, bl, new Vector2(0, size - 2), new Vector2(size, 2), color);
            float b = Mathf.Round(size * .36f);
            var ring = HudStyle.Box(name + " badge ring", frame.transform, bl, new Vector2(-b * .3f - 3, -b * .3f - 3), new Vector2(b + 6, b + 6), new Color(0, 0, 0, .85f));
            var badge = HudStyle.Box(name + " badge", frame.transform, bl, new Vector2(-b * .3f, -b * .3f), new Vector2(b, b), color);
            ring.sprite = badge.sprite = Disc();
            var n = MakeText(name + " number", badge.transform, Mathf.RoundToInt(b * .62f), TextAnchor.MiddleCenter, bl, Vector2.zero, new Vector2(b, b), true);
            n.text = number; n.color = GameMenu.Ink; n.fontStyle = TMPro.FontStyles.Bold;
        }

        TMP_Text MakeText(string n, Transform parent, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box, bool mono = false)
        {
            return HudStyle.Text(n, parent, size, align, anchor, pos, box, mono);
        }

        void Build()
        {
            var cg = new GameObject("PlayerHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cg.transform.SetParent(transform, false);
            canvas = cg.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var sc = cg.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            visibility = cg.AddComponent<CanvasGroup>();
            var root = cg.transform;
            var mid = new Vector2(0.5f, 0.5f);

            damageFlash = HudStyle.Fade("DamageFlash", root, mid, Vector2.zero, Vector2.zero);
            damageFlash.edgeOnly = true;
            damageFlash.color = Color.clear;
            var fr = (RectTransform)damageFlash.transform; fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;

            blastFlash = MakeImage("BlastFlash", root, Color.clear, Vector2.zero, Vector2.zero, mid);
            var bfr = (RectTransform)blastFlash.transform; bfr.anchorMin = Vector2.zero; bfr.anchorMax = Vector2.one; bfr.offsetMin = bfr.offsetMax = Vector2.zero;

            Color cc = new Color(1f, 1f, 1f, 0.9f);
            for (int i = 0; i < 4; i++)
            {
                bool horiz = i < 2;
                cross[i] = MakeImage("Cross" + i, root, cc, horiz ? new Vector2(14, 2) : new Vector2(2, 14), Vector2.zero, mid);
                hitMark[i] = MakeImage("Hit" + i, root, new Color(1f, 0.25f, 0.2f, 0f), new Vector2(14, 2.5f), Vector2.zero, mid);
                hitMark[i].transform.localRotation = Quaternion.Euler(0, 0, i % 2 == 0 ? 45f : -45f);
            }
            dot = MakeImage("Dot", root, new Color(1, 1, 1, 0.85f), new Vector2(3, 3), Vector2.zero, mid);
            if (sprCross != null)
            {
                crossImg = MakeImage("CrossSprite", root, new Color(1f, 1f, 1f, 0.9f), new Vector2(48, 48), Vector2.zero, mid); crossImg.sprite = sprCross;
                for (int i = 0; i < 4; i++) cross[i].enabled = false;
                dot.enabled = false;
            }
            if (sprHitCross != null) { hitImg = MakeImage("HitSprite", root, new Color(1f, 1f, 1f, 0f), new Vector2(64, 64), Vector2.zero, mid); hitImg.sprite = sprHitCross; for (int i = 0; i < 4; i++) hitMark[i].enabled = false; }
            if (sprHeadCross != null) { headImg = MakeImage("HeadSprite", root, new Color(1f, 1f, 1f, 0f), new Vector2(84, 84), Vector2.zero, mid); headImg.sprite = sprHeadCross; }

            compass = new HudCompass(root);
            promptPanel = HudStyle.Fade("Prompt panel", root, new Vector2(.5f, .39f), Vector2.zero, new Vector2(520, 45));
            toastPanel = HudStyle.Fade("Message panel", root, new Vector2(.5f, .365f), Vector2.zero, new Vector2(850, 40));
            promptPanel.enabled = toastPanel.enabled = false;
            msgText = MakeText("Msg", promptPanel.transform, 23, TextAnchor.MiddleCenter, mid, Vector2.zero, new Vector2(496, 44), true);
            toastText = MakeText("Toast", toastPanel.transform, 21, TextAnchor.MiddleCenter, mid, Vector2.zero, new Vector2(700, 40), false);
            promptTyping = msgText.gameObject.AddComponent<MilitaryText>();
            toastTyping = toastText.gameObject.AddComponent<MilitaryText>();

            // A single horizontal strip keeps the lower right clear above the readout.
            int gunCount = manager != null && manager.weapons != null ? manager.weapons.Length : 0;
            int n = manager != null ? manager.TotalSlotCount : gunCount;
            slots = new Slot[n];
            var br = Vector2.right;
            float loadoutWidth = 530f + Mathf.Max(0, n - 2) * 118f;
            var loadout = HudStyle.Fade("Loadout", root, br, new Vector2(-48, 44), new Vector2(loadoutWidth, 108)).transform;
            loadout.localRotation = Quaternion.Euler(0,0,-1.55f);
            HudStyle.Box("Loadout seam",loadout,br,new Vector2(-191,18),new Vector2(1,72),HudStyle.Rule);
            HudStyle.Box("Weapon panel orange edge", loadout, br, Vector2.zero, new Vector2(4, 108), HudStyle.Amber);
            nameText = MakeText("WeaponName", loadout, 23, TextAnchor.MiddleRight, br, new Vector2(-24, 8), new Vector2(220,32));
            nameText.characterSpacing = 8;
            ammoText = MakeText("Ammo", loadout, 58, TextAnchor.MiddleRight, br, new Vector2(-22,37), new Vector2(240,68), true);
            for (int i = 0; i < n; i++)
            {
                var s = slots[i] = new Slot();
                float x = -205 - (n - i - 1) * 118;
                s.bg = HudStyle.Box("Slot" + (i + 1), loadout, br, new Vector2(x, 17), new Vector2(112, 75), Color.clear);
                s.glow = HudStyle.Glow(s.bg.transform, .85f);
                s.glow.canvasRenderer.SetAlpha(0);
                s.accent = HudStyle.Box("Selection", s.bg.transform, br, Vector2.zero, new Vector2(112, 3), HudStyle.Amber);
                s.num = MakeText("Num", s.bg.transform, 17, TextAnchor.MiddleCenter, br, new Vector2(-3, 4), new Vector2(22, 20), true);
                s.num.text = (i + 1).ToString();
                s.icon = HudStyle.Box("Icon", s.bg.transform, mid, new Vector2(0, 7), new Vector2(102, 44), HudStyle.Ivory);
                s.icon.preserveAspect = true;
                if (i < gunCount)
                {
                    var w = manager.weapons[i];
                    if (w != null && w.icon != null) s.icon.sprite = w.icon; else s.icon.enabled = false;
                }
                else if (manager != null && manager.grenade != null)
                {
                    var sp = manager.grenade.icon != null ? manager.grenade.icon : Resources.Load<Sprite>("Final/GrenadeIcon");
                    if (sp != null) s.icon.sprite = sp; else s.icon.enabled = false;
                }
                else s.icon.enabled = false;
            }

            var bl = Vector2.zero;
            // Squad list in the corner: one card per fighter, portrait with a numbered badge, name, and a slim health bar.
            var vitals = HudStyle.Fade("Vitals", root, bl, new Vector2(44, 40), new Vector2(470, 112)).transform;
            HudStyle.Box("Health accent", vitals, bl, Vector2.zero, new Vector2(3, 112), HudStyle.Amber);
            Portrait(vitals, "Player", new Vector2(14, 10), 92, "1", HudStyle.Amber);
            var you = MakeText("Name", vitals, 19, TextAnchor.MiddleLeft, bl, new Vector2(124, 78), new Vector2(200, 26), true);
            you.text = "YOU"; you.color = HudStyle.Amber; you.characterSpacing = 6;
            healthText = MakeText("HP", vitals, 44, TextAnchor.MiddleLeft, bl, new Vector2(122, 28), new Vector2(330, 56));
            var track = HudStyle.Box("Health track", vitals, bl, new Vector2(124, 16), new Vector2(330, 10), new Color(1,1,1,.16f));
            healthTrail = HudStyle.Box("Recent damage", track.transform, bl, Vector2.zero, new Vector2(330,10), new Color(1f,.93f,.86f,.85f));
            healthFill = HudStyle.Box("HealthFill", track.transform, bl, Vector2.zero, new Vector2(330,10), HudStyle.Ivory);
            for (int i = 1; i < 5; i++)
                HudStyle.Box("Division", track.transform, bl, new Vector2(66 * i - 1.5f, 0), new Vector2(3,10), GameMenu.Ink);

            var squad = HudStyle.Fade("Squad", root, bl, new Vector2(44, 160), new Vector2(380, 70));
            viper = squad.gameObject;
            HudStyle.Box("Ally accent", squad.transform, bl, Vector2.zero, new Vector2(3, 70), HudStyle.Ally);
            Portrait(squad.transform, "Viper", new Vector2(14, 8), 54, "2", HudStyle.Ally);
            viperText = MakeText("Ally name", squad.transform, 21, TextAnchor.MiddleLeft, bl, new Vector2(82, 34), new Vector2(150, 30));
            viperText.text = "VIPER"; viperText.color = Color.white; viperText.characterSpacing = 4;
            viperState = MakeText("Ally status", squad.transform, 16, TextAnchor.MiddleRight, bl, new Vector2(214, 34), new Vector2(150, 30), true);
            var allyTrack = HudStyle.Box("Ally track", squad.transform, bl, new Vector2(84, 16), new Vector2(280, 7), new Color(1,1,1,.16f));
            viperFill = HudStyle.Box("Ally fill", allyTrack.transform, bl, Vector2.zero, new Vector2(280, 7), HudStyle.Ally);
            viper.SetActive(false);

            deathPanel = MakeImage("DeathPanel", root, new Color(0.1f, 0f, 0f, 0.65f), Vector2.zero, Vector2.zero, mid);
            var dr = (RectTransform)deathPanel.transform; dr.anchorMin = Vector2.zero; dr.anchorMax = Vector2.one; dr.offsetMin = dr.offsetMax = Vector2.zero;
            deathText = MakeText("DeathText", root, 54, TextAnchor.MiddleCenter, mid, Vector2.zero, new Vector2(1200, 200));
            deathText.text = "DEAD\n<size=28>Get back in the fight. Press ENTER to try again.</size>";
            deathTyping = deathText.gameObject.AddComponent<MilitaryText>();
            deathPanel.enabled = false; deathText.enabled = false;
        }

        void UpdateSlots()
        {
            if (slots == null || manager == null) return;
            int gunCount = manager.weapons != null ? manager.weapons.Length : 0;
            int activeSlot = manager.ActiveSlotIndex;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i]; if (s == null) continue;
                bool on = i == activeSlot;
                s.t = Mathf.MoveTowards(s.t, on ? 1f : 0f, 8f * Time.deltaTime);
                s.glow.canvasRenderer.SetAlpha(s.t);
                s.bg.color = Color.Lerp(new Color(0,0,0,.25f), new Color(1f,.49f,.12f,.95f), s.t);
                s.accent.color = new Color(HudStyle.Amber.r, HudStyle.Amber.g, HudStyle.Amber.b, Mathf.Lerp(.3f, 1, s.t));
                s.icon.color = Color.Lerp(new Color(1f, 1f, 1f, 0.8f), GameMenu.Ink, s.t);
                s.num.color = Color.Lerp(HudStyle.Muted, GameMenu.Ink, s.t);
                if (i < gunCount)
                {
                    var w = manager.weapons[i];
                    // slot yang kehabisan amunisi total diredupkan merah
                    if (w != null && w.Ammo == 0 && w.Reserve == 0) s.icon.color = Color.Lerp(s.icon.color, new Color(1f, 0.3f, 0.3f, 0.7f), 0.7f);
                }
                else if (manager.grenade != null)
                {
                    if (s.icon.sprite == null && manager.grenade.icon != null) { s.icon.sprite = manager.grenade.icon; s.icon.enabled = true; }
                    if (manager.grenade.Count == 0) s.icon.color = Color.Lerp(s.icon.color, new Color(1f, 0.3f, 0.3f, 0.7f), 0.7f);
                }
            }
        }

        void Update()
        {
            bool mapOpen = MinimapController.Instance != null && MinimapController.Instance.IsLarge;
            visibility.alpha = mapOpen && !deathShown ? 0 : 1;
            if (controller != null && controller.playerCamera != null && !mapOpen)
                compass.SetHeading(controller.playerCamera.transform.eulerAngles.y);
            if (health != null && !health.IsDead)
            {
                var ally = Outpost.Final.FinalViperOrders.FindViper();
                if (viper.activeSelf != (ally != null)) viper.SetActive(ally != null);
                if (ally != null)
                {
                    var action = ally.Order != Outpost.Final.ViperOrder.Auto && ally.IsTargetable
                        ? ally.Order.ToString().ToUpperInvariant() : Outpost.Final.AllyBrain.ActionNames[(int)ally.Action];
                    int hp = Mathf.CeilToInt(ally.Health);
                    var tone = ally.IsTargetable ? HudStyle.Ally : HudStyle.Danger;
                    viperFill.rectTransform.sizeDelta = new Vector2(280 * Mathf.Clamp01(ally.Health / Mathf.Max(1, ally.MaxHealth)), 7);
                    viperFill.color = tone;
                    if (lastAction != action || hp != lastAllyHp)
                    {
                        viperText.text = ally.Callsign;
                        viperState.text = $"<color=#FFFFFF>{hp} HP</color>   {action}";
                        viperState.color = tone;
                        lastAction = action;
                        lastAllyHp = hp;
                    }
                }
            }
            UpdateSlots();
            bool grenadeOn = manager != null && manager.GrenadeActive;
            var wp = weapon;
            if (grenadeOn)
            {
                var gr = manager.grenade;
                if (!lastWasGrenade || gr.Count != lastAmmo || gr.MaxCount != lastReserve)
                {
                    nameText.text = gr.displayName.ToUpperInvariant();
                    lastWasGrenade = true;
                    lastWeapon = null;
                    lastAmmo = gr.Count;
                    lastReserve = gr.MaxCount;
                    ammoText.text = lastAmmo + "<size=26><color=#FFA14A> / </color><color=#E1E7EB>" + lastReserve + "</color></size>";
                    ammoText.color = lastAmmo == 0 ? HudStyle.Danger : lastAmmo == 1 ? HudStyle.Amber : HudStyle.Ivory;
                }
                string hint = gr.IsAiming ? "Release LMB throw / RMB cancel"
                    : gr.CurrentState == FpsGrenade.State.Ready ? "Hold LMB to aim" : "";
                promptTyping.Speak(hint);
                promptPanel.enabled = msgText.text.Length > 0;

                // Minimal unobtrusive reticle while throwing / aiming trajectory.
                float a = mapOpen ? 0f : gr.IsAiming ? 0.22f : 0.65f;
                spreadVis = Mathf.Lerp(spreadVis, gr.IsAiming ? 3f : 9f, 14f * Time.deltaTime);
                Vector2[] offs = { new Vector2(-spreadVis - 7, 0), new Vector2(spreadVis + 7, 0), new Vector2(0, spreadVis + 7), new Vector2(0, -spreadVis - 7) };
                for (int i = 0; i < 4; i++)
                {
                    ((RectTransform)cross[i].transform).anchoredPosition = offs[i];
                    cross[i].color = new Color(1f, 1f, 1f, a);
                }
                if (crossImg != null)
                {
                    float sz = 30f + spreadVis * 2.2f;
                    crossImg.rectTransform.sizeDelta = new Vector2(sz, sz);
                    crossImg.color = new Color(1f, 1f, 1f, a);
                }
                dot.color = new Color(1f, 1f, 1f, mapOpen ? 0f : 0.85f);
            }
            else if (wp != null)
            {
                if (lastWasGrenade || wp != lastWeapon || wp.Ammo != lastAmmo || wp.Reserve != lastReserve)
                {
                    if (lastWasGrenade || wp != lastWeapon) nameText.text = wp.displayName.ToUpperInvariant();
                    lastWasGrenade = false;
                    lastWeapon = wp;
                    lastAmmo = wp.Ammo;
                    lastReserve = wp.Reserve;
                    ammoText.text = lastAmmo + "<size=26><color=#FFA14A> / </color><color=#E1E7EB>" + lastReserve + "</color></size>";
                    ammoText.color = lastAmmo == 0 ? HudStyle.Danger : lastAmmo <= wp.magazineSize * .2f ? HudStyle.Amber : HudStyle.Ivory;
                }
                promptTyping.Speak((!wp.IsReloading && wp.Ammo == 0 && wp.Reserve > 0) ? "Press R to reload" :
                               (!wp.IsReloading && wp.Ammo == 0 && wp.Reserve == 0) ? "Out of ammo. Find a resupply." : "");
                promptPanel.enabled = msgText.text.Length > 0;

                // crosshair melebar saat bergerak/menembak
                float target = 8f;
                if (controller != null) target += controller.HorizontalVelocity.magnitude * 1.6f + (controller.IsGrounded ? 0f : 10f);
                target += wp.RecoilFraction * 6f;
                if (wp.IsAiming) target = 3f + wp.RecoilFraction * 2f;
                spreadVis = Mathf.Lerp(spreadVis, target, 14f * Time.deltaTime);
                float a = MinimapController.Instance != null && MinimapController.Instance.IsLarge ? 0 : wp.IsAiming ? .35f : .9f;
                Vector2[] offs = { new Vector2(-spreadVis - 7, 0), new Vector2(spreadVis + 7, 0), new Vector2(0, spreadVis + 7), new Vector2(0, -spreadVis - 7) };
                for (int i = 0; i < 4; i++)
                {
                    ((RectTransform)cross[i].transform).anchoredPosition = offs[i];
                    cross[i].color = new Color(1f, 1f, 1f, a);
                }
                if (crossImg != null)
                {
                    float sz = 30f + spreadVis * 2.6f;
                    crossImg.rectTransform.sizeDelta = new Vector2(sz, sz);
                    crossImg.color = new Color(1f, 1f, 1f, a);
                }
                dot.color = new Color(1, 1, 1, a);
            }
            bool hit = Time.time < hitUntil;
            if (hitImg != null) hitImg.color = new Color(1f, 1f, 1f, hit ? 1f : 0f);
            if (headImg != null) headImg.color = new Color(1f, 1f, 1f, Mathf.Clamp01((headUntil - Time.time) / 0.28f));
            for (int i = 0; i < 4; i++)
            {
                Vector2[] hd = { new Vector2(-9, 9), new Vector2(9, 9), new Vector2(-9, -9), new Vector2(9, -9) };
                ((RectTransform)hitMark[i].transform).anchoredPosition = hd[i];
                hitMark[i].color = new Color(1f, 0.25f, 0.2f, hit ? 1f : 0f);
            }
            if (toastText != null)
            {
                float left = toastUntil - Time.time;
                var c = toastText.color; c.a = Mathf.Clamp01(left / 0.5f); toastText.color = c;
                toastPanel.enabled = left > 0;
                toastPanel.color = new Color(.018f, .026f, .04f, .85f * c.a);
            }
            if (health != null)
            {
                float f = Mathf.Clamp01(health.Health / Mathf.Max(1, health.maxHealth));
                trail = Mathf.MoveTowards(Mathf.Max(trail, f), f, Time.deltaTime * .54f);
                healthTrail.rectTransform.sizeDelta = new Vector2(330 * trail, 10);
                healthFill.rectTransform.sizeDelta = new Vector2(330 * f, 10);
                healthText.color = healthFill.color = f < .3f ? HudStyle.Danger : HudStyle.Ivory;
                int hp = Mathf.CeilToInt(health.Health), max = Mathf.CeilToInt(health.maxHealth);
                if (lastHealth != hp || lastMax != max)
                {
                    lastHealth = hp;
                    lastMax = max;
                    healthText.text = hp + " <size=20><color=#D7E0E6>/ " + max + " HP</color></size>";
                }
                if (health.IsDead)
                {
                    var view = GetComponent<PlayerDeathView>();
                    if (view != null && view.Settled) ShowDeath();
                    var kb = Keyboard.current;
                    if (Outpost.Enemy.WaveDirector.Instance == null && (view == null || view.Settled) && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                        SceneManager.LoadScene(gameObject.scene.buildIndex);
                }
            }
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, 0.8f * Time.deltaTime);
            float critical = health != null && health.Health < health.maxHealth * .3f ? .22f : 0;
            damageFlash.color = new Color(.85f, .012f, 0, Mathf.Max(critical, flashAlpha * 1.5f));
            if (blastFlash != null)
            {
                blastFlashAlpha = Mathf.MoveTowards(blastFlashAlpha, 0f, 1.15f * Time.deltaTime);
                blastFlash.color = new Color(1f, 0.84f, 0.58f, blastFlashAlpha);
            }
        }
    }
}
