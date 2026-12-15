using System;
using UnityEngine;
using Outpost.Audio;
using UnityEngine.InputSystem;

namespace Outpost.Player
{
    /// <summary>
    /// Mengelola slot senjata (1 = AK-47, 2 = Pistol, 3 = MK2 Frag Grenade), scroll mouse, atau Q (senjata sebelumnya).
    /// </summary>
    public class WeaponManager : MonoBehaviour
    {
        public FpsController controller;
        public FpsWeapon[] weapons;
        public FpsGrenade grenade;
        public int startIndex = 0;

        public int CurrentIndex { get; private set; }
        public FpsWeapon Current { get { return (weapons != null && CurrentIndex >= 0 && CurrentIndex < weapons.Length) ? weapons[CurrentIndex] : null; } }
        public bool GrenadeActive => grenade != null && grenade.IsActive;
        public int TotalSlotCount => (weapons != null ? weapons.Length : 0) + (grenade != null ? 1 : 0);
        public int ActiveSlotIndex => GrenadeActive ? (weapons != null ? weapons.Length : 0) : CurrentIndex;
        public event Action<FpsWeapon, int> OnWeaponChanged;

        int lastIndex = -1;
        int pending = -1;
        bool pendingGrenade;
        float nextScroll;
        bool started;

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<FpsController>();
            if (grenade == null) grenade = GetComponentInChildren<FpsGrenade>(true);
            if (grenade == null && controller != null) grenade = controller.GetComponentInChildren<FpsGrenade>(true);
            if (grenade == null)
            {
                grenade = gameObject.AddComponent<FpsGrenade>();
                grenade.controller = controller;
                grenade.manager = this;
                grenade.weaponsParent = transform;
            }
            CurrentIndex = -1;
            if (weapons == null) return;
            for (int i = 0; i < weapons.Length; i++) if (weapons[i] != null) weapons[i].gameObject.SetActive(false);
        }

        void Start()
        {
            started = true;
            Equip(Mathf.Clamp(startIndex, 0, weapons.Length - 1));
        }

        void Update()
        {
            if (!started || weapons == null || weapons.Length == 0 || Time.deltaTime <= 0f) return;

            if (pendingGrenade)
            {
                if (Current == null || !Current.Holstering) pendingGrenade = false;
                else if (Current.Stowed) FinishEquipGrenade();
                else return;
            }
            else if (pending >= 0)
            {
                if (!Current.Holstering) pending = -1;
                else if (Current.Stowed) Equip(pending);
                else return;
            }

            var kb = Keyboard.current; var mouse = Mouse.current;
            bool active = controller != null && controller.InputEnabled && Cursor.lockState == CursorLockMode.Locked;
            if (!active) return;

            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) Select(0);
                else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) Select(1);
                else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) SelectGrenade();
                else if (kb.qKey.wasPressedThisFrame)
                {
                    if (GrenadeActive) { if (grenade.CanSwitchAway) ReturnFromGrenade(); }
                    else if (lastIndex >= 0) Select(lastIndex);
                }
            }
            if (mouse != null)
            {
                float sc = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.1f && Time.unscaledTime >= nextScroll)
                {
                    nextScroll = Time.unscaledTime + 0.12f;
                    // scroll ke atas = slot berikutnya, ke bawah = slot sebelumnya (termasuk slot 3 granat bila ada stok)
                    int gunCount = weapons.Length;
                    bool canGrenade = grenade != null && (grenade.Count > 0 || grenade.IsActive);
                    int n = gunCount + (canGrenade ? 1 : 0);
                    int cur = GrenadeActive ? gunCount : CurrentIndex;
                    int next = ((cur + (sc > 0f ? 1 : -1)) % n + n) % n;
                    if (next == gunCount) SelectGrenade();
                    else Select(next);
                }
            }
        }

        public void Select(int index)
        {
            if (weapons == null || index < 0 || index >= weapons.Length || weapons[index] == null) return;
            if (GrenadeActive)
            {
                if (!grenade.CanSwitchAway) return;
                grenade.ForceStow();
                Equip(index);
                return;
            }
            if (index == CurrentIndex) return;
            if (!Current || !Current.isActiveAndEnabled) return;
            pendingGrenade = false;
            pending = index;
            Current.Holster();
        }

        public void SelectGrenade()
        {
            if (grenade == null || GrenadeActive) return;
            if (grenade.Count <= 0)
            {
                grenade.TryEquip(); // triggers empty toast without stowing gun
                return;
            }
            if (Current != null && Current.isActiveAndEnabled)
            {
                pending = -1;
                pendingGrenade = true;
                Current.Holster();
            }
            else
            {
                FinishEquipGrenade();
            }
        }

        void FinishEquipGrenade()
        {
            pendingGrenade = false;
            pending = -1;
            if (Current != null) Current.gameObject.SetActive(false);
            if (grenade != null && !grenade.TryEquip())
                ReturnFromGrenade();
        }

        internal void ReturnFromGrenade()
        {
            if (grenade != null && grenade.IsActive) grenade.ForceStow();
            int target = CurrentIndex >= 0 && CurrentIndex < weapons.Length ? CurrentIndex : 0;
            if (weapons != null && target < weapons.Length && weapons[target] != null)
            {
                weapons[target].gameObject.SetActive(true);
                OutpostAudio.Switch();
                if (OnWeaponChanged != null) OnWeaponChanged(weapons[target], target);
            }
        }

        void Equip(int index)
        {
            bool first = CurrentIndex < 0;
            pending = -1;
            pendingGrenade = false;
            if (Current != null) Current.gameObject.SetActive(false);
            lastIndex = CurrentIndex;
            CurrentIndex = index;
            weapons[index].gameObject.SetActive(true);
            if (!first) OutpostAudio.Switch();                    // bunyi ganti senjata (bukan saat pertama muncul)
            if (OnWeaponChanged != null) OnWeaponChanged(weapons[index], index);
        }

        /// <summary>Tambah amunisi cadangan ke semua senjata api (plus 1 granat bila slot granat belum penuh).</summary>
        public int GiveAmmoPickup()
        {
            int total = 0;
            foreach (var w in weapons) if (w != null) total += w.AddAmmo(w.ammoPerPickup);
            if (grenade != null && grenade.NeedsAmmo) grenade.AddGrenades(grenade.countPerAmmoPickup);
            return total;
        }

        public bool NeedsAmmo
        {
            get
            {
                foreach (var w in weapons) if (w != null && w.NeedsAmmo) return true;
                return grenade != null && grenade.NeedsAmmo;
            }
        }

        public void RefillAll()
        {
            foreach (var w in weapons) if (w != null) w.Refill();
            grenade?.Refill();
        }
    }
}
