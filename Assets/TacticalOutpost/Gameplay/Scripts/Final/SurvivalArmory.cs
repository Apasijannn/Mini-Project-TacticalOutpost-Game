using System.Collections.Generic;
using Outpost.Enemy;
using Outpost.Player;
using Outpost.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Outpost.Final
{
    /// <summary>
    /// Endless survival (Dead District): no generator to hold. Points come from hits, kills, medals and relays;
    /// they are spent at the armory in the plaza. Upgrades stack in ranks and get dearer each rank.
    /// </summary>
    internal sealed partial class SurvivalRun
    {
        enum Upgrade { Armor, Firepower, SpeedLoader, MaxAmmo, SecondWind, Stamina, TraumaKit, Scavenger, Brotherhood }
        static readonly string[] UpgradeNames = { "ARMOR PLATING", "HOLLOW POINTS", "SPEED LOADER", "MAX AMMO", "SECOND WIND", "STAMINA", "TRAUMA KIT", "SCAVENGER", "BROTHERHOOD" };
        static readonly string[] UpgradeDetails = { "+25 max HP, full heal", "+15% weapon damage", "-18% reload time", "Refill every magazine", "Survive one lethal hit",
            "+8% sprint speed", "Heal to full", "+10% supply drops", "VIPER assists heal you" };
        static readonly int[] UpgradeCost = { 1500, 2000, 1500, 1000, 2000, 1000, 750, 1250, 1000 };
        static readonly int[] UpgradeStep = { 1000, 1500, 1000, 0, 0, 750, 0, 750, 750 };
        static readonly int[] UpgradeMax = { 4, 3, 2, 99, 99, 3, 99, 3, 3 };
        static readonly int[] UpgradeSymbol = { 0, 2, 1, 3, 0, 2, 6, 3, 5 };
        const float ArmoryRadius = 4.2f;

        internal bool Endless => session.Endless;
        int points, spent, bought, rolls;
        readonly int[] levels = new int[9];
        readonly Upgrade[] stock = new Upgrade[3];
        bool atArmory;
        float shopFlash;

        void Earn(int amount)
        {
            score += amount;
            points += amount;
        }

        int Cheapest()
        {
            int best = int.MaxValue;
            for (int i = 0; i < levels.Length; i++) if (Available((Upgrade)i)) best = Mathf.Min(best, Price((Upgrade)i));
            return best;
        }

        int Price(Upgrade u) => UpgradeCost[(int)u] + UpgradeStep[(int)u] * levels[(int)u];

        bool Available(Upgrade u)
        {
            if (levels[(int)u] >= UpgradeMax[(int)u]) return false;
            switch (u)
            {
                case Upgrade.SecondWind: return !secondWind;
                case Upgrade.TraumaKit: return player.Health < player.maxHealth;
                case Upgrade.MaxAmmo: return weapons != null && weapons.NeedsAmmo;
                case Upgrade.Brotherhood: return ally != null;
            }
            return true;
        }

        /// <summary>Three different upgrades; what the player is short of is weighted up.</summary>
        void Restock()
        {
            var rng = new System.Random(unchecked(session.Seed ^ (wave.CurrentWave + 1) * 7919 ^ ++rolls * 104729));
            var bag = new List<Upgrade>();
            for (int i = 0; i < levels.Length; i++)
            {
                var u = (Upgrade)i;
                if (!Available(u)) continue;
                int weight = 3;
                float health = player.Health / player.maxHealth;
                if ((u == Upgrade.TraumaKit || u == Upgrade.Armor) && health < .6f) weight += 6;
                if (u == Upgrade.MaxAmmo && LowAmmo()) weight += 8;
                if (u == Upgrade.Firepower && wave.CurrentWave >= 4) weight += 3;
                for (int j = 0; j < weight; j++) bag.Add(u);
            }
            for (int i = 0; i < 3; i++)
            {
                stock[i] = bag.Count == 0 ? Upgrade.TraumaKit : bag[rng.Next(bag.Count)];
                bag.RemoveAll(u => u == stock[i]);
            }
            if (atArmory) ShowArmory();
        }

        bool LowAmmo()
        {
            if (weapons == null) return false;
            foreach (var w in weapons.weapons) if (w != null && w.reserveAmmo < w.maxReserve * .35f) return true;
            return false;
        }

        void UpdateArmory(Keyboard kb)
        {
            bool near = (player.transform.position - session.GroundCenter).sqrMagnitude <= ArmoryRadius * ArmoryRadius;
            if (near != atArmory)
            {
                atArmory = near;
                if (near) { Restock(); ShowArmory(); }
                else cards.gameObject.SetActive(false);
            }
            if (!near || kb == null || !motor.InputEnabled) return;
            int pick = kb.digit4Key.wasPressedThisFrame ? 0 : kb.digit5Key.wasPressedThisFrame ? 1 : kb.digit6Key.wasPressedThisFrame ? 2 : -1;
            if (pick >= 0) Buy(pick);
        }

        void Buy(int slot)
        {
            var u = stock[slot];
            int price = Price(u);
            if (!Available(u)) { Restock(); return; }
            if (points < price) { PlayBuySound(false); Alert("Not enough points   /   " + price.ToString("N0") + " needed"); shopFlash = Time.time; return; }
            points -= price; spent += price; bought++;
            levels[(int)u]++;
            switch (u)
            {
                case Upgrade.Armor: player.maxHealth += 25; player.Heal(player.maxHealth); break;
                case Upgrade.Firepower: foreach (var w in player.GetComponentsInChildren<FpsWeapon>(true)) w.damage *= 1.15f; break;
                case Upgrade.SpeedLoader: foreach (var w in player.GetComponentsInChildren<FpsWeapon>(true)) w.reloadTime *= .82f; break;
                case Upgrade.MaxAmmo: weapons.RefillAll(); break;
                case Upgrade.SecondWind: secondWind = true; break;
                case Upgrade.Stamina: motor.sprintSpeed += baseSprint * .08f; break;
                case Upgrade.TraumaKit: player.Heal(player.maxHealth); break;
                case Upgrade.Scavenger: ranks[(int)Perk.Scavenger]++; session.RefreshDrops(); break;
                case Upgrade.Brotherhood: ranks[(int)Perk.Brotherhood]++; player.Heal(20); break;
            }
            Alert(UpgradeNames[(int)u] + (UpgradeMax[(int)u] < 99 ? "  " + Roman(levels[(int)u]) : "") + "   /   -" + price.ToString("N0"));
            PlayBuySound(true);
            Restock();
        }

        static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => n.ToString() };

        void ShowArmory()
        {
            offerTitle.text = "ARMORY";
            remaining.text = $"POINTS   <color=#FFFFFF>{points:N0}</color>";
            if (cardsHint != null) cardsHint.text = "press [4] / [5] / [6] to buy";
            for (int i = 0; i < 3; i++)
            {
                var u = stock[i];
                int price = Price(u);
                badges[i].SetSymbol(UpgradeSymbol[(int)u]);
                perkTitle[i].text = UpgradeNames[(int)u] + (UpgradeMax[(int)u] < 99 && levels[(int)u] > 0 ? " " + Roman(levels[(int)u] + 1) : "");
                string cost = points >= price ? $"<color=#FF983F>{price:N0}</color>" : $"<color=#E0503C>{price:N0}</color>";
                perkDesc[i].text = $"{cost}   {UpgradeDetails[(int)u]}";
            }
            cards.gameObject.SetActive(true);
        }
    }
}
