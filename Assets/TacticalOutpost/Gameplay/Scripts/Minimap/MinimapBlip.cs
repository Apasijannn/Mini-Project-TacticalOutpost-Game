using UnityEngine;
using MiniMapModular;
using Outpost.Dungeon;
using Outpost.Enemy;
using Outpost.Pickups;

namespace Outpost.UI
{
    /// <summary>
    /// Menampilkan enemy dan pickup di radar/minimap (aset Minimap Modular Radar), lalu menyembunyikan blip enemy saat mati.
    /// </summary>
    public class MinimapBlip : MonoBehaviour
    {
        public Sprite icon;
        public Color color = Color.white;
        public float sizeAdd = 0f;
        public bool edgeArrow = false;           // tampilkan panah di tepi radar bila di luar jangkauan
        public Sprite arrowSprite;
        public int layerIconView = 1;            // 0 bawah, 1 tengah, 2 atas
        public GameObject iconPrefab, arrowPrefab, arrowIconPrefab;

        Aux_MP aux;
        EnemyHealth enemy;
        PickupItem pickup;
        bool dungeonMode;
        static Sprite ammoPickupIcon, healthPickupIcon, zombieIcon;
        static bool dungeonIconsLoaded;

        void Awake()
        {
            dungeonMode = DungeonSession.Instance != null;
            enemy = GetComponent<EnemyHealth>();
            pickup = GetComponent<PickupItem>();
            if (enemy != null)
            {
                bool boss = enemy.config != null && enemy.config.kind == EnemyKind.Boss;
                color = boss ? new Color(1f, 0.12f, 0.08f) : new Color(1f, 0.85f, 0.1f);
                sizeAdd = Mathf.Max(sizeAdd, boss ? 0.9f : 0.45f);
                edgeArrow = true;
            }
            else if (pickup != null && dungeonMode)
            {
                color = Color.white;
                sizeAdd = 0f;
            }
            if (GameObject.Find("Cam_Map") == null || iconPrefab == null) { enabled = false; return; }
            if (dungeonMode) LoadDungeonIcons();
            if (enemy != null && dungeonMode && zombieIcon != null) icon = zombieIcon;
            else if (pickup != null && dungeonMode)
            {
                var pickupIcon = pickup.kind == PickupKind.Ammo ? ammoPickupIcon : healthPickupIcon;
                if (pickupIcon != null) icon = pickupIcon;
            }
            aux = gameObject.AddComponent<Aux_MP>();
            UpdateMarkerSize();
            aux.Icon = iconPrefab; aux.Icon_Arrow = arrowPrefab; aux.Arrow_Icon = arrowIconPrefab;
            aux.Sprite_Me = icon; aux.Icon_C = color; aux.SizeIconAdd = sizeAdd;
            aux.Arrow = edgeArrow && arrowPrefab != null ? 1 : 0; aux.Icon_Dir = 0; aux.HiddenIcon = 0; aux.RotIconMe = 0;
            aux.LayerIconView = layerIconView;
            aux.Sprite_Arrow = arrowSprite; aux.Arrow_C = color;
        }

        void Start()
        {
            var h = GetComponent<EnemyHealth>();
            if (h != null) h.OnDied += OnDied;
        }

        void LateUpdate() { UpdateMarkerSize(); }

        void UpdateMarkerSize()
        {
            if (aux == null) return;
            bool large = MinimapController.Instance != null && MinimapController.Instance.IsLarge;
            if (pickup != null && dungeonMode)
            {
                aux.IconSizeMultiplier = large ? 0.8f : 0.9f;
                return;
            }
            if (enemy == null) return;
            bool boss = enemy.config != null && enemy.config.kind == EnemyKind.Boss;
            float normalSize = large ? (dungeonMode ? 0.24f : 0.20f) : (dungeonMode ? 0.29f : 0.24f);
            aux.IconSizeMultiplier = boss ? (large ? 0.245f : 0.29f) : normalSize;
            aux.ArrowSizeMultiplier = large ? 0.32f : 0.42f;
        }

        static void LoadDungeonIcons()
        {
            if (dungeonIconsLoaded) return;
            dungeonIconsLoaded = true;
            zombieIcon = SvgSprite("minimap-zombie");
            ammoPickupIcon = SvgSprite("minimap-ammo");
            healthPickupIcon = SvgSprite("minimap-health");
        }

        static Sprite SvgSprite(string name)
        {
            var texture = Resources.Load<Texture2D>("Dungeon/Icons/minimap-" + name);
            if (texture == null)
            {
                Debug.LogError("Could not load Dungeon minimap SVG texture: " + name);
                return null;
            }
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }

        void OnDied(EnemyHealth h) { Hide(); }

        void OnDestroy() { if (enemy != null) enemy.OnDied -= OnDied; }

        public void Hide() { if (aux != null) aux.enabled = false; }
    }
}
