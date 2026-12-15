using System.Collections.Generic;
using Outpost.Enemy;
using Outpost.Player;
using Outpost.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Outpost.Final
{
    // Owned by FinalSession only. All run resources are reset by reloading the gameplay scene.
    internal sealed partial class SurvivalRun : MonoBehaviour
    {
        FinalSession session;
        WaveDirector wave;
        PlayerHealth player;
        FpsController motor;
        WeaponManager weapons;
        AllyBrain ally;
        AllyAction lastAction;
        ViperOrder lastOrder;
        Vector3 lastOrderPos;
        float nextRadio, nextDisplay, started, stopped = -1, recoveryEnd;
        float lastKill = -50, lastAssist = -50, lastCall, lastRescue;
        int score, chain, bestChain, completed, assists, saves, ordinal, medalCount;
        string medal = "", phase = "DEPLOYMENT";
        bool danger, secondWind, lostGrid, extracted;
        int best;
        const string BestKey = "Blackout.Survival.Best.";
        internal bool ReportVisible { get; private set; }
        internal int PopulationLimit => Mathf.RoundToInt(Mathf.Lerp(18, 34, session.Pressure));
        internal int BossCount => wave.CurrentWave >= 6 && session.Pressure >= .55f ? 2 : 1;
        internal float RepairBonus => 1f + ranks[(int)Perk.Engineer] * .15f;

        internal void Bind(FinalSession owner, WaveDirector director)
        {
            session = owner;
            wave = director;
            player = PlayerHealth.Instance;
            motor = player.GetComponent<FpsController>();
            baseSprint = motor.sprintSpeed;
            weapons = player.GetComponentInChildren<WeaponManager>();
            ally = FinalViperOrders.FindViper();
            started = Time.time;
            best = PlayerPrefs.GetInt(BestKey + FinalMode.SelectedMap, 0);
            wave.IntermissionSeconds = Mathf.Max(9f, wave.IntermissionSeconds);
            EnemyHealth.AnyDied += OnKill;
            BuildHud();
            SetupAudio();
            if (Endless) Radio("COMMAND", "No extraction tonight. Earn points, spend them at the armory.", "deploy_endless");
            else Radio("COMMAND", "Hold the grid. Extraction opens after wave three.", "deploy");
        }

        void OnDestroy()
        {
            EnemyHealth.AnyDied -= OnKill;
            if (grade != null) Destroy(grade);
            if (rainMaterial != null) Destroy(rainMaterial);
            if (ringMaterial != null) Destroy(ringMaterial);
            if (note != null) Destroy(note);
            if (pulse != null && pulse.clip != null) Destroy(pulse.clip);
        }

        internal void BeginRound(int number, WaveDirector.Wave def)
        {
            ordinal = 0;
            RemainingNormal = def.perSide * 2;
            phase = def.boss ? "SIEGE" : "CONTACT";
            StartMission(number, def.boss);
            if (number > 1)
                Radio("COMMAND", def.boss ? "Heavy signatures on approach." : "New contacts. Watch the perimeter.", def.boss ? "boss" : "contact");
        }

        internal void AssignRole(EnemyBrain brain)
        {
            if (Endless && brain.TryGetComponent<EnemyHealth>(out var target))
                target.OnDamaged += (amount, direction) => { if (EnemyBrain.DamageSource == null && session.Running) Earn(10); };
            if (brain.config.kind == EnemyKind.Boss) return;
            ordinal++;
            brain.Screamer = wave.CurrentWave >= 2 && ordinal == 3 + Mathf.Abs(session.Seed % 4);
            string type = brain.config.displayName.ToLowerInvariant();
            brain.Siege = !brain.Screamer && (type.Contains("bloater") || ordinal % (session.Pressure > .6f ? 4 : 6) == 0);
            brain.PursuitBias = brain.Siege ? -.35f : Mathf.Lerp(-.10f, .26f, session.Pressure);
            if (!brain.Siege && type.Contains("runner")) brain.PursuitBias += .12f;
            if (type.Contains("skinless")) brain.config.memoryTime *= 1.3f;
            if (brain.Screamer)
            {
                brain.config.tint = new Color(1f, .43f, .23f);
                brain.config.displayName = "Screamer";
            }
            if (brain.Siege) brain.config.displayName = "Breacher";
        }

        internal float SpawnDelay(int i, int count, float interval)
        {
            RemainingNormal = count - i - 1;
            float t = (i + 1f) / count;
            phase = t < .25f ? "CONTACT" : t < .7f ? "ESCALATION" : "PEAK";
            float cadence = t < .25f ? 1.25f : t < .7f ? 1f : .74f;
            return Mathf.Max(.16f, interval * cadence * Mathf.Max(.75f, 1f - (wave.CurrentWave - 1) * .015f));
        }

        internal void BossWarning() { phase = "BOSS"; Alert(Endless ? "Heavy contact. Keep moving." : "Heavy contact. Defend the grid."); }

        internal void Recover(int number, int remaining)
        {
            if (remaining == 0) completed++;
            phase = "RECOVERY";
            var window = session.Tracker.Current;
            if (remaining == 0)
            {
                Earn(500);
                if (player.Health <= player.maxHealth * .25f) Medal("SURVIVOR");
                else if (window.damageTaken == 0) Medal("UNTOUCHABLE");
                else if (!Endless && window.generatorLoss == 0) Medal("GUARDIAN");
                else if (window.allyKills > 0 && window.kills > 0) Medal("BROTHERS IN ARMS");
            }
            if (!Endless && number >= 3 && !exitOpen && NoLivingBoss()) OpenExit();
            EndMission();
            recoveryEnd = Time.time + wave.IntermissionSeconds;
            if (Endless)
            {
                Restock();
                if (Time.time > nextRadio) Radio("COMMAND", "Round clear. Resupply at the armory.", "recover");
                return;
            }
            Offer(number);
            ShowCards();
        }

        bool NoLivingBoss()
        {
            foreach (var e in EnemyHealth.Alive)
                if (e != null && !e.IsDead && e.config != null && e.config.kind == EnemyKind.Boss) return false;
            return true;
        }

        internal void CloseRecovery()
        {
            if (choosing) SelectPerk(0);
        }

        enum Perk { SecondWind, Engineer, Endurance, Scavenger, Medic, Brotherhood }
        static readonly string[] Names = { "SECOND WIND", "ENGINEER", "ENDURANCE", "SCAVENGER", "FIELD MEDIC", "BROTHERHOOD" };
        static readonly string[] Details = { "Survive one lethal hit", "+15% grid repairs", "+5% sprint speed",
            "+10% supply chance", "+15 max HP and heal", "VIPER assists heal you" };
        readonly int[] ranks = new int[6];
        readonly Perk[] options = new Perk[3];
        bool choosing;
        internal float SupplyBonus => .1f * ranks[(int)Perk.Scavenger];

        void Offer(int number)
        {
            var rng = new System.Random(unchecked(session.Seed ^ number * 104729));
            var bag = new List<Perk>();
            for (int i = 0; i < ranks.Length; i++)
            {
                var p = (Perk)i;
                if (p == Perk.SecondWind && secondWind || p != Perk.SecondWind && ranks[i] >= 3 ||
                    p == Perk.Brotherhood && ally == null) continue;
                int weight = 2;
                if (p == Perk.Engineer && session.Generator != null && session.Generator.Fraction < .7f) weight += 6;
                if ((p == Perk.SecondWind || p == Perk.Medic) && player.Health < player.maxHealth * .6f) weight += 5;
                if (p == Perk.Scavenger && session.Pressure < .45f) weight += 3;
                for (int j = 0; j < weight; j++) bag.Add(p);
            }
            for (int i = 0; i < 3; i++)
            {
                options[i] = bag.Count == 0 ? (Perk)(6 + i) : bag[rng.Next(bag.Count)];
                bag.RemoveAll(p => p == options[i]);
            }
            choosing = true;
        }

        void SelectPerk(int index)
        {
            if (!choosing || !session.Running) return;
            choosing = false;
            cards.gameObject.SetActive(false);
            var p = options[index];
            int id = (int)p;
            if (id < ranks.Length) ranks[id]++;
            switch (p)
            {
                case Perk.SecondWind: secondWind = true; break;
                case Perk.Medic: player.maxHealth += 15; player.Heal(50); break;
                case Perk.Scavenger: session.RefreshDrops(); break;
                case Perk.Endurance: motor.sprintSpeed += baseSprint * .05f; break;
                case Perk.Engineer: session.Generator?.Repair(45); break;
                case Perk.Brotherhood: player.Heal(20); break;
                default:
                    if (id == 6) player.Heal(60);
                    else if (id == 7) session.Generator?.Repair(150);
                    else Earn(1000);
                    break;
            }
            PlayBuySound(true);
            Alert(PerkTitle(id) + "   /   Confirmed");
        }

        float baseSprint, retryExit;
        internal int RemainingNormal { get; private set; }
        internal bool Survive()
        {
            if (!secondWind || !session.Running) return false;
            secondWind = false;
            Medal("LAST MAN STANDING");
            Alert("Second Wind used. Fall back.");
            return true;
        }

        void OnKill(EnemyHealth enemy)
        {
            if (!session.Running) return;
            if (EnemyBrain.DamageSource != null)
            {
                if (Time.time - enemy.LastPlayerDamage < 6f)
                {
                    assists++;
                    Earn(Endless ? 30 : 50);
                    player.Heal(3 * ranks[(int)Perk.Brotherhood]);
                    lastAssist = Time.time;
                }
                return;
            }
            chain = Time.time - lastKill < 3.5f ? chain + 1 : 1;
            lastKill = Time.time;
            bestChain = Mathf.Max(chain, bestChain);
            Earn(100 + Mathf.Min(10, chain - 1) * 20 + (Endless && enemy.LastHitWasHeadshot ? 50 : 0));
            if (enemy.config != null && enemy.config.kind == EnemyKind.Boss) Medal("GIANT SLAYER");
            else if (chain == 3 || chain == 5 || chain % 10 == 0) Medal(chain + "  /  KILL CHAIN");
            else if (player.Health < 25 && Time.time - lastCall > 5) { Medal("LAST STAND"); lastCall = Time.time; }
            if (chain >= 2) Cue(chain);
        }

        void Medal(string name)
        {
            medal = name;
            medalCount++;
            Earn(250);
            medalUntil = Time.time + 2.2f;
        }

        void Update()
        {
            if (session == null || wave == null) return;
            if (!session.Running)
            {
                if (stopped < 0)
                {
                    stopped = Time.unscaledTime;
                    runTime = Time.time - started;
                    live.gameObject.SetActive(false);
                    extracted = wave.CurrentPhase == WaveDirector.Phase.Victory;
                    lostGrid = !Endless && (session.Generator == null || !session.Generator.IsAlive);
                    EndMission();
                    if (pulse != null) pulse.Stop();
                    if (extracted) BeginEvacuation();
                }
                if (extracted) AnimateEvacuation(Time.unscaledTime - stopped);
                if (!ReportVisible && !wave.EndingCinematic && Time.unscaledTime - stopped > 2f) Report();
                return;
            }
            bool hidden = Time.timeScale <= 0 || (MinimapController.Instance != null && MinimapController.Instance.IsLarge);
            if (live.gameObject.activeSelf == hidden) live.gameObject.SetActive(!hidden);
            if (Time.timeScale <= 0) { if (pulse.isPlaying) pulse.Pause(); return; }
            if (!pulse.isPlaying) pulse.UnPause();
            var kb = hidden ? null : Keyboard.current;
            if (kb != null)
            {
                if (kb.f10Key.wasPressedThisFrame) dashboard.gameObject.SetActive(!dashboard.gameObject.activeSelf);
                if (kb.f12Key.wasPressedThisFrame) session.Forest.Enabled = !session.Forest.Enabled;
                if (choosing && !Endless)
                {
                    if (kb.digit4Key.wasPressedThisFrame) SelectPerk(0);
                    else if (kb.digit5Key.wasPressedThisFrame) SelectPerk(1);
                    else if (kb.digit6Key.wasPressedThisFrame) SelectPerk(2);
                }
            }
            UpdateMission(kb);
            if (Endless) UpdateArmory(kb);
            UpdateCompanion(kb);
            UpdateRadioBubble();
            bool critical = player.Health < player.maxHealth * .28f || session.Generator != null && session.Generator.Fraction < .23f;
            if (critical && !danger) Radio("VIPER", "Critical! Stay with me.", "critical");
            danger = critical;
            MixAudio();
            if (!Endless && !exitOpen && wave.CurrentWave >= 4 && Time.time >= nextDisplay && NoLivingBoss() && Time.time >= retryExit)
            {
                retryExit = Time.time + 10;
                OpenExit();
            }
            if (Time.time >= nextDisplay)
            {
                nextDisplay = Time.time + .12f;
                Draw();
            }
        }

        void UpdateCompanion(Keyboard kb)
        {
            if (ally == null) return;
            if (ally.Action == AllyAction.Down)
            {
                if (lastAction != AllyAction.Down) Radio("VIPER", "Help me! I'm down — get close and hold [V].", "down");
                if ((player.transform.position - ally.transform.position).sqrMagnitude < 10 && kb != null && kb.vKey.isPressed)
                {
                    lastRescue += Time.deltaTime;
                    if (lastRescue >= 1.5f)
                    {
                        ally.Rescue(); saves++; Medal("BROTHERS IN ARMS");
                        Radio("VIPER", "Back on my feet! Thanks.", "up");
                    }
                }
                else lastRescue = 0;
            }
            else
            {
                lastRescue = 0;
                bool orderMoved = ally.Order == ViperOrder.Hold && (ally.OrderPosition - lastOrderPos).sqrMagnitude > 0.25f;
                if (lastOrder != ally.Order || orderMoved)
                {
                    (string reply, string voiceKey) = ally.Order switch
                    {
                        ViperOrder.Hold   => ("Copy, holding that position.", "copy_hold"),
                        ViperOrder.Follow => ("Understood, right behind you.", "copy_follow"),
                        ViperOrder.Repair => ("Copy, patching the generator.", "copy_repair"),
                        _                 => ("Understood, engaging at will.", "copy_auto")
                    };
                    Radio("VIPER", reply, voiceKey);
                }
                else if (lastAction != ally.Action && Time.time > nextRadio)
                {
                    if (ally.Action == AllyAction.Support) Radio("VIPER", "Copy, moving to support you.", "support");
                    if (ally.Action == AllyAction.Repair) Radio("VIPER", "Restoring the generator now.", "repair");
                    if (ally.Action == AllyAction.Intercept) Radio("VIPER", "Contacts on the grid! Engaging.", "intercept");
                }
            }
            lastOrder = ally.Order;
            lastOrderPos = ally.OrderPosition;
            lastAction = ally.Action;
        }
    }
}
