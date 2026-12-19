using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Outpost.Enemy;
using Outpost.Player;

namespace Outpost.Final
{
    public enum AllyAction { Defend, Intercept, Support, Repair, Retreat, Down }
    internal enum ViperOrder { Auto, Hold, Repair, Follow }

    /// <summary>
    /// NPC sekutu "Defender" — Utility AI.
    /// Tiap 0,3 detik lima aksi diberi skor dari kondisi dunia (HP player, HP generator, ancaman, HP sendiri),
    /// aksi dengan skor tertinggi dipilih (+hysteresis). Bobot dasar dari FinalProfile, digeser DDA.
    /// Lapisan tembak berjalan paralel: target = zombie dengan skor ancaman tertinggi yang terlihat.
    /// Zombie bisa menyerang sekutu lewat EnemyBrain.Allies (IAllyTarget).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class AllyBrain : MonoBehaviour, IAllyTarget
    {
        public static readonly List<AllyBrain> All = new List<AllyBrain>();
        public static readonly string[] ActionNames = { "DEFEND", "INTERCEPT", "SUPPORT", "REPAIR", "RETREAT", "DOWN" };
        const float RepairRange = 2.2f;
        const float DefaultStopDistance = 0.6f;
        const float FollowStopDistance = 2.75f;
        const float FollowRepathDistance = 1f;

        public string Callsign { get; private set; }
        internal ViperOrder Order { get; private set; }
        internal Vector3 OrderPosition { get; private set; }
        public AllyAction Action { get; private set; }
        public readonly float[] Scores = new float[5];
        public float Health { get; private set; }
        public float MaxHealth { get { return profile != null ? profile.allyHealth : 100f; } }
        public EnemyHealth Target { get; private set; }
        public TacticalPoint HoldPoint { get; private set; }
        public int Ammo { get; private set; }
        public bool Reloading { get { return Time.time < reloadEnd; } }
        public int Kills { get; set; }
        public float Repaired { get; private set; }
        public Vector3 Destination { get; private set; }

        public Transform TargetTransform { get { return transform; } }
        public bool IsTargetable { get { return isActiveAndEnabled && Action != AllyAction.Down && Health > 0f; } }

        FinalProfile profile;
        FinalSession session;
        NavMeshAgent agent;
        NavMeshPath orderPath;
        AllyBody visual;
        AudioSource sfx;
        AudioClip shootClip, reloadClip;
        GameObject impactPrefab;
        float nextThink, nextScan, nextFire, reloadEnd, downUntil, lastHurt = -99f, nextNoise;
        static readonly int ShootMask = ~((1 << 8) | (1 << 14) | (1 << 2) | (1 << 5));

        public void Init(FinalProfile p, FinalSession s, AllyBody body, int agentTypeId, string callsign)
        {
            profile = p; session = s; visual = body; Callsign = callsign;
            agent = GetComponent<NavMeshAgent>();
            agent.agentTypeID = agentTypeId;
            agent.speed = p.allyMoveSpeed; agent.acceleration = 14f; agent.angularSpeed = 0f;
            agent.updateRotation = false; agent.stoppingDistance = DefaultStopDistance; agent.radius = 0.35f; agent.height = 1.8f;
            agent.avoidancePriority = 10;
            Health = MaxHealth; Ammo = p.allyMagazine;
            if (GetComponent<AllyTag>() == null) gameObject.AddComponent<AllyTag>();
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.spatialBlend = 1f; sfx.minDistance = 4f; sfx.maxDistance = 70f; sfx.dopplerLevel = 0f; sfx.playOnAwake = false;
            var player = PlayerHealth.Instance;
            var manager = player != null ? player.GetComponentInChildren<WeaponManager>(true) : null;
            if (manager != null && manager.weapons != null)
                foreach (var w in manager.weapons)
                    if (w != null && w.kind == WeaponKind.Rifle) { shootClip = w.shootClip; reloadClip = w.reloadClip; impactPrefab = w.enemyImpactPrefab; break; }
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); if (!EnemyBrain.Allies.Contains(this)) EnemyBrain.Allies.Add(this); }
        void OnDisable() { All.Remove(this); EnemyBrain.Allies.Remove(this); if (HoldPoint != null && HoldPoint.owner == this) HoldPoint.owner = null; }

        // ---------------------------------------------------------------- IAllyTarget

        public void TakeHit(float damage, Vector3 direction)
        {
            if (!IsTargetable) return;
            Health = Mathf.Max(0f, Health - damage); lastHurt = Time.time;
            if (Health <= 0f) GoDown();
            else visual.ReactToHit();
        }

        void GoDown()
        {
            Action = AllyAction.Down; Target = null;
            ResumeUtility();
            reloadEnd = 0f;
            downUntil = Time.time + profile.allyRespawnDelay;
            if (agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
            visual.down = true;
            if (HoldPoint != null && HoldPoint.owner == this) HoldPoint.owner = null;
            HoldPoint = null;
            session.Log(Callsign + " is down. Back in " + profile.allyRespawnDelay.ToString("0") + "s.");
        }

        internal void Rescue()
        {
            if (Action == AllyAction.Down && session.Running) Revive(true);
        }

        void Revive(bool inPlace = false)
        {
            Vector3 p = session.GroundCenter + Random.insideUnitSphere * 4f; p.y = session.GroundCenter.y;
            NavMeshHit hit;
            if ((!inPlace || !agent.isOnNavMesh) && NavMesh.SamplePosition(p, out hit, 6f, new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas })) agent.Warp(hit.position);
            Health = MaxHealth; Ammo = profile.allyMagazine; visual.down = false;
            Action = AllyAction.Defend; agent.isStopped = true; nextThink = 0f;
            waitingForStand = true;
            session.Log(Callsign + " is back in the fight.");
        }

        // ---------------------------------------------------------------- loop

        bool waitingForStand;

        void Update()
        {
            visual.Velocity = agent.enabled && IsTargetable && session.Running ? Flat(agent.velocity) : Vector3.zero;
            visual.RepairPoint = null;
            visual.ReloadProgress = 0f;
            if (Action == AllyAction.Down) { if (Time.time >= downUntil && session.Running) Revive(); return; }
            if (waitingForStand)
            {
                if (visual.Rising) return;
                waitingForStand = false;
                if (agent.isOnNavMesh) agent.isStopped = false;
            }
            if (!session.Running) { if (agent.isOnNavMesh) agent.isStopped = true; visual.RelaxAim(); return; }

            if (Time.time - lastHurt > 4f) Health = Mathf.Min(MaxHealth, Health + profile.allyRegenPerSecond * Time.deltaTime);
            if (Time.time >= nextScan) { nextScan = Time.time + 0.2f; ScanTarget(); }
            if (Time.time >= nextThink) { nextThink = Time.time + 0.3f; Think(); }

            if (Action == AllyAction.Repair) DoRepair();
            Face();
            Shoot();
            if (Reloading) visual.ReloadProgress = Mathf.Clamp01(1f - (reloadEnd - Time.time) / profile.allyReloadTime);
        }

        // ---------------------------------------------------------------- Player orders

        internal bool TryOrderHold(Vector3 point)
        {
            if (!IsTargetable || !agent.isOnNavMesh || !ReachableOrderPoint(point, out var target)) return false;
            SetOrder(ViperOrder.Hold, target);
            return true;
        }

        internal bool TryOrderRepair(GeneratorHealth gen)
        {
            if (!IsTargetable || !agent.isOnNavMesh || gen.Body == null) return false;
            Vector3 start = agent.nextPosition;
            if (WithinRepairRange(gen, start))
            {
                SetOrder(ViperOrder.Repair, start);
                return true;
            }

            float bestDistance = float.MaxValue;
            Vector3 bestPoint = default;
            foreach (var point in gen.AttackPoints)
            {
                if (point == null || !ReachableOrderPoint(point.position, out var target) || !WithinRepairRange(gen, target)) continue;
                float distance = (target - start).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                bestPoint = target;
            }
            if (bestDistance == float.MaxValue) return false;
            SetOrder(ViperOrder.Repair, bestPoint);
            return true;
        }

        internal bool TryOrderFollow(Vector3 point)
        {
            if (!IsTargetable || !agent.isOnNavMesh || !ReachableOrderPoint(point, out var target) || !agent.SetPath(orderPath)) return false;
            SetOrder(ViperOrder.Follow, target);
            Destination = target;
            agent.isStopped = false;
            return true;
        }

        internal void ResumeUtility()
        {
            Order = ViperOrder.Auto;
            agent.stoppingDistance = DefaultStopDistance;
            nextThink = 0f;
        }

        void SetOrder(ViperOrder order, Vector3 position)
        {
            Claim(null);
            Order = order;
            OrderPosition = position;
            agent.stoppingDistance = order == ViperOrder.Follow ? FollowStopDistance : DefaultStopDistance;
            nextThink = 0f;
        }

        bool ReachableOrderPoint(Vector3 point, out Vector3 position)
        {
            position = default;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!NavMesh.SamplePosition(point, out var hit, 1.1f, filter)) return false;
            orderPath ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(agent.nextPosition, hit.position, filter, orderPath) || orderPath.status != NavMeshPathStatus.PathComplete) return false;
            position = hit.position;
            return true;
        }

        static bool WithinRepairRange(GeneratorHealth gen, Vector3 from) =>
            Flat(gen.Body.ClosestPoint(from) - from).sqrMagnitude <= RepairRange * RepairRange;

        bool ExecuteOrder(GeneratorHealth gen)
        {
            if (Order == ViperOrder.Hold)
            {
                SetAction(AllyAction.Defend);
                MoveTo(OrderPosition);
                return true;
            }
            if (Order == ViperOrder.Follow)
            {
                var player = PlayerHealth.Instance;
                if (player == null || player.IsDead)
                {
                    ResumeUtility();
                    return false;
                }

                SetAction(AllyAction.Support);
                Vector3 point = player.transform.position;
                if (agent.isOnNavMesh && (point - OrderPosition).sqrMagnitude > FollowRepathDistance * FollowRepathDistance
                    && ReachableOrderPoint(point, out var target) && agent.SetPath(orderPath))
                    OrderPosition = Destination = target;
                return true;
            }
            if (Order != ViperOrder.Repair) return false;

            if (gen == null || !gen.IsAlive || gen.Health >= gen.maxHealth)
            {
                ResumeUtility();
                if (gen != null && gen.IsAlive) HudEvents.ShowToast("VIPER  //  REPAIRS COMPLETE, AUTONOMOUS", new Color(0.22f, 0.90f, 1f));
                return false;
            }
            SetAction(AllyAction.Repair);
            if (agent.isOnNavMesh && WithinRepairRange(gen, agent.nextPosition)) agent.isStopped = true;
            else MoveTo(OrderPosition);
            return true;
        }

        // ---------------------------------------------------------------- Utility AI

        float playerAlarm, gridAlarm;
        void Think()
        {
            var gen = session.Generator;
            if (ExecuteOrder(gen)) return;
            var o = session.DdaOut;
            var player = PlayerHealth.Instance;
            float playerFrac = player != null && !player.IsDead ? player.Health / player.maxHealth : 1f;
            float genFrac = gen != null ? gen.Fraction : 1f;
            float selfFrac = Health / MaxHealth;
            int nearGen = 0, nearPlayer = 0, nearSelf = 0;
            foreach (var e in EnemyHealth.Alive)
            {
                if (e == null || e.IsDead) continue;
                Vector3 p = e.transform.position;
                if (gen != null && Flat(p - gen.transform.position).magnitude < 9f) nearGen++;
                if (player != null && Flat(p - player.transform.position).magnitude < 8f) nearPlayer++;
                if (Flat(p - transform.position).magnitude < 6f) nearSelf++;
            }

            Scores[(int)AllyAction.Defend] = profile.defendWeight + (nearGen + nearPlayer == 0 ? 0.15f : 0f);
            Scores[(int)AllyAction.Intercept] = o.interceptWeight * Mathf.Clamp01(nearGen / 4f);
            Scores[(int)AllyAction.Support] = player == null || player.IsDead ? 0f
                : o.supportWeight * (Mathf.Pow(1f - playerFrac, 1.5f) * 0.9f + Mathf.Clamp01(nearPlayer / 4f) * 0.6f);
            Scores[(int)AllyAction.Repair] = genFrac > 0.97f ? 0f : o.repairWeight * (1f - genFrac) * 1.6f * (nearGen == 0 ? 1f : 0.15f);
            Scores[(int)AllyAction.Retreat] = selfFrac >= 0.45f ? 0f
                : profile.retreatWeight * (1f - selfFrac / 0.45f) * 1.2f * (nearSelf > 0 ? 1f : 0.5f);

            // Remember danger between decisions, even when sight is momentarily lost.
            playerAlarm = Mathf.Max(playerAlarm * .90f, Mathf.Clamp01(nearPlayer / 3f));
            gridAlarm = Mathf.Max(gridAlarm * .90f, Mathf.Clamp01(nearGen / 3f));
            if (player != null && !player.IsDead)
                Scores[(int)AllyAction.Support] += playerAlarm * o.supportWeight * .35f;
            Scores[(int)AllyAction.Intercept] += gridAlarm * o.interceptWeight * .25f;
            int best = (int)Action < Scores.Length ? (int)Action : 0;
            float bestScore = Scores[best] + 0.1f;                                   // hysteresis supaya tidak plin-plan
            for (int i = 0; i < Scores.Length; i++) if (Scores[i] > bestScore) { best = i; bestScore = Scores[i]; }
            SetAction((AllyAction)best);
            Execute(player, gen);
        }

        void SetAction(AllyAction next)
        {
            if (next == Action) return;
            session.Log(Callsign + ": " + ActionNames[(int)Action] + " → " + ActionNames[(int)next]);
            Action = next;
        }

        void Execute(PlayerHealth player, GeneratorHealth gen)
        {
            Vector3 dest = transform.position;
            switch (Action)
            {
                case AllyAction.Defend when session.Endless && player != null && !player.IsDead:
                case AllyAction.Intercept when session.Endless && player != null && !player.IsDead:
                    // Endless city: nothing to guard but the player. Cover them from a few metres away.
                    Claim(null);
                    Vector3 away = Flat(transform.position - player.transform.position);
                    dest = player.transform.position + (away.sqrMagnitude > 0.1f ? away.normalized : -player.transform.forward) * 5f;
                    break;
                case AllyAction.Defend:
                    Claim(session.BestPoint(this, false));
                    dest = HoldPoint != null ? HoldPoint.position : session.GroundCenter;
                    break;
                case AllyAction.Intercept:
                    Claim(session.BestPoint(this, true));
                    dest = HoldPoint != null ? HoldPoint.position : session.GroundCenter;
                    break;
                case AllyAction.Support:
                    if (player != null)
                    {
                        Vector3 side = Flat(transform.position - player.transform.position);
                        dest = player.transform.position + (side.sqrMagnitude > 0.1f ? side.normalized : -player.transform.forward) * 3f;
                    }
                    break;
                case AllyAction.Repair:
                    if (gen != null && gen.Body != null) dest = gen.Body.ClosestPoint(transform.position);
                    break;
                case AllyAction.Retreat:
                    Claim(session.SafestPoint(this));
                    dest = HoldPoint != null ? HoldPoint.position : session.GroundCenter;
                    break;
            }
            MoveTo(dest);
        }

        void Claim(TacticalPoint p)
        {
            if (HoldPoint == p) return;
            if (HoldPoint != null && HoldPoint.owner == this) HoldPoint.owner = null;
            HoldPoint = p;
            if (p != null) p.owner = this;
        }

        void MoveTo(Vector3 dest)
        {
            if (!agent.isOnNavMesh) return;
            Destination = dest;
            NavMeshHit hit;
            if (NavMesh.SamplePosition(dest, out hit, 2.5f, new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas }))
                dest = hit.position;
            agent.isStopped = false;
            if ((agent.destination - dest).sqrMagnitude > 0.25f) agent.SetDestination(dest);
        }

        void DoRepair()
        {
            var gen = session.Generator;
            if (gen == null || gen.Body == null || !gen.IsAlive) return;
            if (!WithinRepairRange(gen, transform.position)) return;
            float before = gen.Health;
            gen.Repair(profile.allyRepairPerSecond * session.RepairBonus * Time.deltaTime);
            float repaired = gen.Health - before;
            Repaired += repaired;
            if (repaired > 0f)
                visual.RepairPoint = gen.Body.ClosestPoint(transform.position + Vector3.up * 0.98f);
        }

        // ---------------------------------------------------------------- tembak

        void ScanTarget()
        {
            Target = null;
            var gen = session.Generator;
            var player = PlayerHealth.Instance;
            Vector3 eye = visual.aim != null ? visual.aim.position : transform.position + Vector3.up * 1.5f;
            var candidates = new List<KeyValuePair<float, EnemyHealth>>();
            foreach (var e in EnemyHealth.Alive)
            {
                if (e == null || e.IsDead) continue;
                float d = Vector3.Distance(transform.position, e.transform.position);
                if (d > profile.allyRange) continue;
                // At high pressure VIPER covers urgent threats and leaves distant stragglers to the player.
                if (session.Pressure > .68f && Order == ViperOrder.Auto && Action == AllyAction.Defend &&
                    d > profile.allyRange * .75f && gen != null && Vector3.Distance(e.transform.position,gen.transform.position) > 12f &&
                    player != null && Vector3.Distance(e.transform.position,player.transform.position) > 8f) continue;
                float threat = 0.3f * (1f - d / profile.allyRange);
                if (gen != null)
                {
                    float dg = Flat(e.transform.position - gen.transform.position).magnitude;
                    threat += 0.4f * Mathf.Clamp01(1f - dg / 40f) + (dg < 4.5f ? 0.4f : 0f);
                }
                if (player != null && Flat(e.transform.position - player.transform.position).magnitude < 5f) threat += 0.35f;
                if (d < 4f) threat += 0.5f;                                           // bela diri
                if (e.config != null && e.config.kind == EnemyKind.Boss) threat += 0.25f;
                candidates.Add(new KeyValuePair<float, EnemyHealth>(threat, e));
            }
            candidates.Sort((a, b) => b.Key.CompareTo(a.Key));
            for (int i = 0; i < candidates.Count && i < 6; i++)
            {
                var e = candidates[i].Value;
                Vector3 chest = Chest(e);
                RaycastHit hit;
                if (Physics.Raycast(eye, (chest - eye).normalized, out hit, profile.allyRange + 2f, ShootMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<EnemyHealth>() == e) { Target = e; return; }
            }
        }

        static Vector3 Chest(EnemyHealth e)
        {
            float sc = (e.config != null ? e.config.visualScale : 1f) * e.transform.localScale.y;
            return e.transform.position + Vector3.up * 1.2f * sc;
        }

        void Face()
        {
            bool repairing = visual.RepairPoint.HasValue;
            Vector3 look;
            if (repairing)
            {
                look = Flat(visual.RepairPoint.Value - transform.position);
                if (look.sqrMagnitude < 0.01f) look = Flat(session.GeneratorPosition - transform.position);
            }
            else
                look = Flat(Target != null ? Target.transform.position - transform.position
                    : agent.velocity.sqrMagnitude > 0.2f ? agent.velocity : transform.forward);
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 420f * Time.deltaTime);
            if (!repairing && Target != null) visual.AimAt(Chest(Target)); else visual.RelaxAim();
        }

        void Shoot()
        {
            if (Reloading) return;
            if (Ammo <= 0 || Target == null && Ammo < profile.allyMagazine / 2) { if (Ammo < profile.allyMagazine) StartReload(); return; }
            if (Target == null || Action == AllyAction.Repair || Time.time < nextFire) return;
            Vector3 to = Flat(Target.transform.position - transform.position);
            if (Vector3.Angle(transform.forward, to) > 25f) return;                 // tunggu badan menghadap target
            nextFire = Time.time + 60f / profile.allyRoundsPerMinute;
            Ammo--;
            Vector3 eye = visual.aim.position;
            Vector3 dir = Quaternion.Euler(Random.Range(-1f, 1f) * profile.allySpread, Random.Range(-1f, 1f) * profile.allySpread, 0f) * (Chest(Target) - eye).normalized;
            Vector3 end = eye + dir * profile.allyRange;
            RaycastHit hit;
            if (Physics.Raycast(eye, dir, out hit, profile.allyRange, ShootMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
                if (enemy != null && !enemy.IsDead)
                {
                    EnemyBrain.DamageSource = this;
                    try { enemy.TakeDamage(profile.allyDamage, hit.point, dir); }
                    finally { EnemyBrain.DamageSource = null; }
                    if (enemy.IsDead) Kills++;
                    if (impactPrefab != null) Destroy(Instantiate(impactPrefab, hit.point, Quaternion.LookRotation(hit.normal)), 2f);
                }
            }
            visual.Flash(end);
            if (shootClip != null) { sfx.volume = Outpost.UI.GameOptions.ActiveSfxVolume; sfx.PlayOneShot(shootClip, 0.55f); }
            if (Time.time >= nextNoise) { nextNoise = Time.time + 0.5f; EnemyBrain.AllyNoise(this, transform.position, profile.allyNoiseRadius); }
        }

        void StartReload()
        {
            reloadEnd = Time.time + profile.allyReloadTime; Ammo = profile.allyMagazine;
            if (reloadClip != null) { sfx.volume = Outpost.UI.GameOptions.ActiveSfxVolume; sfx.PlayOneShot(reloadClip, 0.6f); }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
