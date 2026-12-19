using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Outpost.Player;

namespace Outpost.Enemy
{
    /// <summary>
    /// Otak zombie: persepsi (lihat + dengar + ingat) -> pilih target (player atau generator, berbasis skor utility)
    /// -> bergerak lewat NavMeshAgent -> menyerang. Semua angka ada di EnemyConfig.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(EnemyHealth))]
    public class EnemyBrain : MonoBehaviour
    {
        public enum State { Spawning, Advance, Chase, AttackPlayer, AttackGenerator, Stagger, Dead }
        enum TargetType { None, Player, Generator, Ally }

        public EnemyConfig config;
        internal float PursuitBias;
        internal bool Screamer;
        internal bool Siege;
        bool called;
        internal string Role => Screamer ? "SCREAMER" : Siege ? "BREACHER" : config.kind == EnemyKind.Boss ? "BOSS" : "HUNTER";
        public Animator animator;

        public State CurrentState { get { return state; } }
        public string DebugTarget { get { return targetType == TargetType.Player ? "Player" : targetType == TargetType.Generator ? "Generator" : targetType == TargetType.Ally ? "Ally" : "None"; } }
        public bool IsAware { get { return Time.time - lastSeen < (config != null ? config.memoryTime : 8f); } }

        // reservasi titik serang generator: 1 titik = 1 zombie
        static readonly Dictionary<Transform, EnemyBrain> reserved = new Dictionary<Transform, EnemyBrain>();
        static readonly List<EnemyBrain> active = new List<EnemyBrain>();
        static readonly List<EnemyBrain> playerCandidates = new List<EnemyBrain>();
        static float nextAllocation = -1f;
        static int blockMask = -1;

        AfterEnemy after;
        bool legacyMelee;
        NavMeshAgent agent;
        NavMeshQueryFilter NavigationFilter { get { return new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask }; } }
        NavMeshPath navigationPath;
        EnemyHealth health;
        State state = State.Advance;
        TargetType targetType = TargetType.None;
        GeneratorHealth targetGen;
        Transform attackPoint;
        Vector3 lastDest = new Vector3(1e6f, 0, 0);

        Vector3 lastKnownPos;
        float lastSeen = -999f;
        bool playerVisible;

        float nextThink, stateTimer, nextAttackTime, hitTime;
        bool pendingHit;
        float speedParam;
        bool enraged;
        float cooldownMul = 1f, speedMul = 1f;
        PlayerHealth playerHp;
        Transform playerTr;
        GeneratorHealth decisionGen;
        GeneratorHealth committedGenerator;
        bool wantsPlayer, closeThreat, assignedPlayer;
        float provokedUntil = -1f, lastHeard = -999f, playerDistance;
        long playerRequestOrder;
        static long nextPlayerRequestOrder;

        // ---- Final Project hook: NPC sekutu. Daftar kosong di Mini Project/PCG/Dungeon, jadi perilaku lama tidak berubah.
        /// <summary>Sekutu yang boleh diserang zombie (diisi mode Final).</summary>
        public static readonly List<IAllyTarget> Allies = new List<IAllyTarget>();
        /// <summary>Penembak saat ini bila bukan player (diisi sekutu tepat sebelum TakeDamage, lalu dikosongkan).</summary>
        public static IAllyTarget DamageSource;
        /// <summary>Endless survival (Final Operation, city): no objective to defend, every zombie always knows where the player is.</summary>
        public static bool Hunt;
        IAllyTarget allyTarget, provokedAlly;
        float allyProvokedUntil = -1f, allyShotUntil = -1f;

        static readonly int pSpeed = Animator.StringToHash("Speed");
        static readonly int pAttack = Animator.StringToHash("Attack");
        static readonly int pScream = Animator.StringToHash("Scream");
        static readonly int pDie = Animator.StringToHash("Die");
        static readonly int pDeathType = Animator.StringToHash("DeathType");
        static readonly int pAltWalk = Animator.StringToHash("AltWalk");
        static readonly int pThrow = Animator.StringToHash("Throw");

        // ---- ranged zombies (config.throwProjectile set)
        Transform hand;
        RockProjectile heldRock;
        Transform throwAt;
        bool throwing, hasThrowTrigger;
        float nextThrow;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            navigationPath = new NavMeshPath();
            health = GetComponent<EnemyHealth>();
            if (config == null) config = health.config;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (blockMask < 0)
                blockMask = ~((1 << 9) | (1 << 8) | (1 << 14) | (1 << 2) | (1 << 5));   // abaikan Enemy, Player, Marker, IgnoreRaycast, UI

            agent.speed = config.walkSpeed;
            agent.acceleration = config.acceleration;
            agent.angularSpeed = config.angularSpeed;
            agent.stoppingDistance = Mathf.Max(0.2f, config.attackRange * 0.6f);
            agent.autoBraking = true;
            agent.avoidancePriority = Random.Range(30, 70);

            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.speed = config.animSpeed;
                animator.SetBool(pAltWalk, Random.value < 0.5f);
                foreach (var p in animator.parameters) if (p.nameHash == pThrow) hasThrowTrigger = true;
            }
            if (config.throwProjectile != null)
            {
                hand = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                if (hand == null)
                    foreach (var t in GetComponentsInChildren<Transform>())
                        if (t.name.EndsWith("RightHand") || t.name.EndsWith("Hand_R") || t.name.EndsWith("R Hand")) { hand = t; break; }
                if (hand == null) hand = transform;
                nextThrow = Time.time + Random.Range(1.5f, 3f);
            }
            after = AfterEnemy.Create(this, health);
            if (after != null && !after.Valid) after = null;
            ApplyTint();
        }

        void ApplyTint()
        {
            if (config.tint == Color.white) return;
            var mpb = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", config.tint);
                r.SetPropertyBlock(mpb);
            }
        }

        void OnEnable()
        {
            if (!health.IsDead && !active.Contains(this)) active.Add(this);
            nextAllocation = -1f;
            health.OnDamaged += OnDamaged;
            health.OnDied += OnDied;
            FpsWeapon.NoiseEmitted += OnNoise;
        }

        void OnDisable()
        {
            active.Remove(this); playerRequestOrder = 0; nextAllocation = -1f;
            health.OnDamaged -= OnDamaged;
            health.OnDied -= OnDied;
            FpsWeapon.NoiseEmitted -= OnNoise;
            ReleaseTarget();
        }

        void Start()
        {
            if (health.IsDead) return;
            if (!agent.isOnNavMesh)
            {
                NavMeshHit hit;
                if (NavMesh.SamplePosition(transform.position, out hit, 1.5f, NavigationFilter)) agent.Warp(hit.position);
                else { Debug.LogWarning("[Enemy] " + name + " tidak berada di NavMesh, dinonaktifkan."); enabled = false; return; }
            }
            nextThink = Time.time + Random.Range(0f, 0.2f);
            if (config.screamOnSpawn) EnterSpawning(config.screamDuration);
            else state = State.Advance;
        }

        // ---------------------------------------------------------------- loop

        void Update()
        {
            if (heldRock != null && (!throwing || !pendingHit || state != State.AttackPlayer)) DropRock();
            if (state == State.Dead || !agent.enabled || !agent.isOnNavMesh) return;
            var deathView = PlayerDeathView.Instance;
            if (deathView != null && deathView.IsActive) { WatchFallenPlayer(deathView.transform); return; }
            AllocatePlayerTargets();
            UpdateAnimatorSpeed();

            switch (state)
            {
                case State.Spawning:
                case State.Stagger:
                    stateTimer -= Time.deltaTime;
                    if (stateTimer <= 0f) { agent.isStopped = false; state = State.Advance; nextThink = 0f; }
                    break;

                case State.AttackPlayer:
                case State.AttackGenerator:
                    TickAttack();
                    break;

                default:
                    if (Time.time >= nextThink) { nextThink = Time.time + 0.15f; Think(); }
                    break;
            }
        }

        void UseAnimator()
        {
            after?.Reset();
            if (animator && !animator.enabled) animator.enabled = true;
        }

        void LateUpdate()
        {
            if (state == State.Dead)
            {
                contact?.Fit(Time.time - contactStart);
                return;
            }
            if (after == null || state == State.Spawning || !agent.enabled) return;
            if (legacyMelee && (state == State.AttackGenerator || state == State.AttackPlayer)) return;
            if (animator && animator.enabled) animator.enabled = false;
            after.Tick(agent.velocity.magnitude, heldRock, Time.deltaTime);
        }

        void WatchFallenPlayer(Transform corpse)
        {
            pendingHit = false;
            float distance = Flat(corpse.position - transform.position).magnitude;
            SetTargetPlayer();
            if (distance > 8f) { agent.isStopped = true; if (animator && animator.enabled) animator.SetFloat(pSpeed, 0); return; }
            if (distance > config.attackRange)
            {
                state = State.Chase; agent.isStopped = false; MoveTo(corpse.position, false); UpdateAnimatorSpeed(); return;
            }
            state = State.AttackPlayer; agent.isStopped = true;
            var direction = Flat(corpse.position - transform.position);
            if (direction.sqrMagnitude > .01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 180 * Time.deltaTime);
            if (after != null && !after.Throws)
            {
                if (Time.time >= nextAttackTime)
                {
                    after.Attack(1);
                    nextAttackTime = Time.time + config.attackCooldown;
                }
            }
            else if (animator != null)
            {
                if (!animator.enabled) UseAnimator();
                legacyMelee = true;
                animator.SetFloat(pSpeed, 0);
                if (Time.time >= nextAttackTime) { animator.SetTrigger(pAttack); nextAttackTime = Time.time + config.attackCooldown; }
            }
        }

        void UpdateAnimatorSpeed()
        {
            if (animator == null || !animator.enabled) return;
            float v = agent.enabled ? agent.velocity.magnitude : 0f;
            float walk = Mathf.Max(0.1f, config.walkSpeed), run = Mathf.Max(walk + 0.1f, config.runSpeed);
            // petakan kecepatan nyata ke ambang blend tree: 0 / 1.2 (jalan) / 3.4 (lari)
            float s = v <= walk ? v / walk * 1.2f : 1.2f + (v - walk) / (run - walk) * (3.4f - 1.2f);
            speedParam = Mathf.Lerp(speedParam, s, 10f * Time.deltaTime);
            animator.SetFloat(pSpeed, speedParam);
        }

        // ---------------------------------------------------------------- persepsi

        void FindPlayer()
        {
            if (playerHp == null) { playerHp = PlayerHealth.Instance; playerTr = playerHp != null ? playerHp.transform : null; }
        }

        void UpdatePerception()
        {
            FindPlayer();
            playerVisible = false;
            if (playerHp == null || playerHp.IsDead) return;
            Vector3 eye = transform.position + Vector3.up * (1.6f * config.visualScale * transform.localScale.y);
            Vector3 chest = playerTr.position + Vector3.up * 1.2f;
            Vector3 to = chest - eye;
            float dist = to.magnitude;
            if (dist > config.sightRadius) return;
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            bool inCone = dist <= config.closeSenseRadius || Vector3.Angle(transform.forward, flat) <= config.sightFov * 0.5f;
            if (!inCone) return;
            if (Physics.Linecast(eye, chest, blockMask, QueryTriggerInteraction.Ignore)) return;
            playerVisible = true;
            lastKnownPos = playerTr.position;
            lastSeen = Time.time;
        }

        void OnNoise(Vector3 pos, float radius)
        {
            if (state == State.Dead || config == null) return;
            if ((pos - transform.position).magnitude > radius * config.hearingMultiplier) return;
            HearGunfire(pos);
        }

        void HearGunfire(Vector3 pos)
        {
            Vector2 j = Random.insideUnitCircle * 2f;
            lastKnownPos = pos + new Vector3(j.x, 0f, j.y);
            lastSeen = Mathf.Max(lastSeen, Time.time - config.memoryTime * 0.4f);   // ingatan suara lebih lemah dari melihat langsung
            lastHeard = Time.time;
            nextAllocation = -1f;
        }

        // ---------------------------------------------------------------- keputusan

        static void AllocatePlayerTargets()
        {
            if (Time.time < nextAllocation) return;
            nextAllocation = Time.time + .15f;
            playerCandidates.Clear();
            foreach (var brain in active)
            {
                brain.UpdatePerception(); brain.ChooseTargets(); brain.assignedPlayer = false;
                if (brain.wantsPlayer) playerCandidates.Add(brain);
                else brain.playerRequestOrder = 0;
            }
            playerCandidates.Sort((a, b) =>
            {
                if (a.playerRequestOrder != b.playerRequestOrder)
                {
                    if (a.playerRequestOrder == 0) return 1;
                    if (b.playerRequestOrder == 0) return -1;
                    return a.playerRequestOrder.CompareTo(b.playerRequestOrder);
                }
                int hit = (Time.time < b.provokedUntil).CompareTo(Time.time < a.provokedUntil); if (hit != 0) return hit;
                int heard = (Time.time - b.lastHeard < 2f).CompareTo(Time.time - a.lastHeard < 2f); if (heard != 0) return heard;
                int distance = a.playerDistance.CompareTo(b.playerDistance);
                return distance != 0 ? distance : a.GetInstanceID().CompareTo(b.GetInstanceID());
            });
            var session = Outpost.Final.FinalSession.Instance;
            float quota = session != null ? Mathf.Lerp(.32f, .72f, session.Pressure) : .5f;
            int slots = Mathf.CeilToInt(active.Count * quota);
            foreach (var brain in playerCandidates) if (brain.closeThreat) slots--;
            for (int i = 0; i < playerCandidates.Count; i++)
            {
                var brain = playerCandidates[i];
                if (brain.playerRequestOrder == 0) brain.playerRequestOrder = ++nextPlayerRequestOrder;
                // Melee threats count toward the quota, but may exceed it until the player retreats.
                brain.assignedPlayer = brain.closeThreat || brain.decisionGen == null || slots > 0;
                if (brain.assignedPlayer && !brain.closeThreat) slots--;
            }
            foreach (var brain in active)
            {
                bool redirect = brain.targetType == TargetType.Player && !brain.assignedPlayer && brain.decisionGen != null;
                bool engage = brain.targetType == TargetType.Generator && brain.assignedPlayer;
                if (!redirect && !engage) continue;
                brain.pendingHit = false; brain.ReleaseTarget(); brain.nextThink = 0f;
                if (brain.state == State.Chase || brain.state == State.AttackPlayer || brain.state == State.AttackGenerator)
                {
                    brain.state = State.Advance;
                    if (brain.agent.enabled && brain.agent.isOnNavMesh) brain.agent.isStopped = false;
                }
            }
        }

        void ChooseTargets()
        {

            float playerScore = 0f;
            float memAge = Time.time - lastSeen;
            bool mem = memAge < config.memoryTime;
            float dPlayer = playerTr != null ? Vector3.Distance(transform.position, playerTr.position) : 999f;
            bool playerAlive = playerHp != null && !playerHp.IsDead;
            playerDistance = dPlayer;
            closeThreat = playerAlive && playerVisible && Flat(playerTr.position - transform.position).magnitude <= config.attackRange + .6f
                && Mathf.Abs(playerTr.position.y - transform.position.y) < 1.8f;
            if (playerAlive)
            {
                if (playerVisible) playerScore = 0.6f + 0.4f * Mathf.Clamp01(1f - dPlayer / config.sightRadius);
                else if (mem) playerScore = 0.5f * (1f - memAge / config.memoryTime);
                if (dPlayer < 5f) playerScore = 1f;
                if (Time.time - lastHeard < 2f) playerScore = Mathf.Max(playerScore, 1.1f);
                if (Time.time < provokedUntil) playerScore = Mathf.Max(playerScore, 1.1f);
                if (config.kind == EnemyKind.Boss && (playerVisible || mem || dPlayer < 5f)) playerScore += 0.2f;
            }

            GeneratorHealth bestGen = null; float bestGenScore = -1f;
            foreach (var g in GeneratorHealth.All)
            {
                if (g == null || !g.IsAlive) continue;
                float d = Vector3.Distance(transform.position, g.transform.position);
                float s = 0.45f + 0.3f / (1f + d / 25f) + 0.25f * (1f - g.Fraction) - 0.12f * (g.attackers - (g == targetGen ? 1 : 0));
                if (g == targetGen) s += 0.08f;                              // hysteresis supaya tidak plin-plan
                if (s > bestGenScore) { bestGenScore = s; bestGen = g; }
            }

            bool playerKnown = playerAlive && (playerVisible || mem || dPlayer < 5f || Hunt);
            if (Hunt && playerAlive && !playerVisible) lastKnownPos = playerTr.position;
            if (Screamer && !called && playerVisible && playerAlive)
            {
                called = true;
                foreach (var other in active)
                {
                    if (other == null || other == this || (transform.position - other.transform.position).sqrMagnitude > 225f) continue;
                    other.lastSeen = Time.time;
                    other.lastKnownPos = playerTr.position;
                    other.nextThink = 0;
                }
                WaveDirector.Instance?.Survival?.Alert("SCREAMER   /   Nearby hostiles alerted.");
            }
            if (playerKnown) playerScore += PursuitBias;
            if (state == State.Chase && targetType == TargetType.Player) playerScore += 0.08f;
            if (committedGenerator != null && !committedGenerator.IsAlive) committedGenerator = null;
            if (committedGenerator != null) bestGen = committedGenerator;
            decisionGen = bestGen;
            if (Hunt)
            {
                // The ally wins only when it is closer, in melee, or has just shot this zombie.
                allyTarget = Allies.Count > 0 ? PickAlly(Mathf.Lerp(.55f, 1f, Mathf.Clamp01(1f - dPlayer / 30f))) : null;
                wantsPlayer = closeThreat || playerKnown && allyTarget == null;
                return;
            }
            wantsPlayer = closeThreat || committedGenerator == null && playerKnown && (playerRequestOrder > 0 || playerScore > bestGenScore || bestGen == null);
            allyTarget = Allies.Count > 0 ? PickAlly(bestGen != null ? bestGenScore : 0f) : null;
        }

        /// <summary>Skor utility sekutu dibandingkan skor generator. Jarak melee selalu menang; zombie yang sudah terkunci di generator hanya bereaksi ke melee.</summary>
        IAllyTarget PickAlly(float generatorScore)
        {
            IAllyTarget best = null; float bestScore = 0f;
            foreach (var a in Allies)
            {
                if (a == null || !a.IsTargetable) continue;
                Vector3 p = a.TargetTransform.position;
                float d = Vector3.Distance(transform.position, p);
                bool melee = Flat(p - transform.position).magnitude <= config.attackRange + .6f && Mathf.Abs(p.y - transform.position.y) < 1.8f;
                float s;
                if (melee) s = 1.3f;
                else if (committedGenerator != null) continue;
                else if (a == provokedAlly && Time.time < allyShotUntil) s = 0.95f + 0.2f * Mathf.Clamp01(1f - d / config.sightRadius);
                else if (a == provokedAlly && Time.time < allyProvokedUntil) s = 0.7f + 0.25f * Mathf.Clamp01(1f - d / config.sightRadius);
                else if (d <= config.sightRadius * .5f) s = 0.5f + 0.35f * Mathf.Clamp01(1f - d / (config.sightRadius * .5f));
                else continue;
                if (a == allyTarget) s += .08f;                                  // hysteresis
                if (s > bestScore) { bestScore = s; best = a; }
            }
            return best != null && (bestScore >= 1.3f || bestScore > generatorScore) ? best : null;
        }

        /// <summary>Suara tembakan sekutu: zombie dalam radius menoleh ke sekutu selama 2 detik.</summary>
        public static void AllyNoise(IAllyTarget ally, Vector3 pos, float radius)
        {
            foreach (var b in active)
            {
                if (b.state == State.Dead || b.config == null) continue;
                if ((pos - b.transform.position).magnitude > radius * b.config.hearingMultiplier) continue;
                if (b.provokedAlly != ally && Time.time < b.allyShotUntil) continue;    // tidak menimpa sekutu lain yang menembaknya
                b.provokedAlly = ally; b.allyProvokedUntil = Mathf.Max(b.allyProvokedUntil, Time.time + 2f);
            }
        }

        void ChaseAlly()
        {
            if (targetType != TargetType.Ally) { ReleaseTarget(); targetType = TargetType.Ally; }
            Vector3 p = allyTarget.TargetTransform.position;
            if (TryThrow(allyTarget.TargetTransform, 1.1f) || Hold(allyTarget.TargetTransform, 1.1f)) return;
            MoveTo(p, true);
            state = State.Chase;
            if (Flat(p - transform.position).magnitude <= config.attackRange && Mathf.Abs(p.y - transform.position.y) < 1.8f && Time.time >= nextAttackTime)
                BeginAttack(TargetType.Ally);
        }

        void Think()
        {
            var bestGen = decisionGen;
            bool mem = Time.time - lastSeen < config.memoryTime;
            float dPlayer = playerDistance;

            if (assignedPlayer)
            {
                SetTargetPlayer();
                Vector3 dest = playerVisible ? playerTr.position : (mem ? lastKnownPos : playerTr.position);
                if (!playerVisible && mem && Flat(dest - transform.position).magnitude < 1.6f) lastSeen = -999f;   // tiba di titik terakhir, tidak ada apa-apa
                if (TryThrow(playerTr, 1.15f) || Hold(playerTr, 1.15f)) return;
                MoveTo(dest, true);
                state = State.Chase;
                // serang bila dalam jangkauan
                if (playerVisible || dPlayer < config.attackRange + 0.6f)
                {
                    float flatD = Flat(playerTr.position - transform.position).magnitude;
                    if (flatD <= config.attackRange && Mathf.Abs(playerTr.position.y - transform.position.y) < 1.8f && Time.time >= nextAttackTime) BeginAttack(TargetType.Player);
                }
            }
            else if (allyTarget != null) ChaseAlly();
            else if (bestGen != null)
            {
                SetTargetGenerator(bestGen);
                if (attackPoint == null) PickAttackPoint();
                Vector3 dest = attackPoint != null ? attackPoint.position : bestGen.transform.position;
                MoveTo(dest, playerVisible || IsAware);
                state = State.Advance;
                if (targetGen.Body != null)
                {
                    Vector3 cp = targetGen.Body.ClosestPoint(transform.position);
                    if (Flat(cp - transform.position).magnitude <= config.attackRange + 0.5f)
                    {
                        committedGenerator = targetGen;
                        if (Time.time >= nextAttackTime) BeginAttack(TargetType.Generator);
                    }
                }
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void MoveTo(Vector3 dest, bool run)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return;
            if (agent.isStopped && config.keepDistance > 0f) agent.isStopped = false;     // leaving a ranged hold
            float speed = (run ? config.runSpeed : config.walkSpeed) * speedMul;
            float range = config.attackRange;
            bool closing = after != null && targetType != TargetType.Generator &&
                Flat(dest - transform.position).sqrMagnitude < (range + 2.5f) * (range + 2.5f);
            // Leave room for the baked forward lunge. Do not change the
            // generator approach or allow a stale destination outside melee reach.
            float stop = range * (closing ? (config.kind == EnemyKind.Boss ? .90f : .78f) : .60f);
            agent.stoppingDistance = Mathf.Max(.2f, stop);
            if (closing)
            {
                float remaining = Mathf.Max(0, Flat(dest - transform.position).magnitude - stop);
                float approach = Mathf.Sqrt(2f * agent.acceleration * remaining);
                speed = Mathf.Min(speed, Mathf.Max(.55f, approach));
            }
            agent.speed = speed;
            if ((dest - lastDest).sqrMagnitude > (closing ? .01f : .25f))
            {
                lastDest = dest;
                NavMeshHit hit;
                if (NavMesh.SamplePosition(dest, out hit, 3f, NavigationFilter)) agent.SetDestination(hit.position);
                else agent.SetDestination(dest);
            }
        }

        void SetTargetPlayer()
        {
            if (targetType == TargetType.Generator) ReleaseTarget();
            targetType = TargetType.Player;
        }

        void SetTargetGenerator(GeneratorHealth g)
        {
            if (targetGen != g) { ReleaseTarget(); targetGen = g; g.attackers++; }
            targetType = TargetType.Generator;
        }

        void ReleaseTarget()
        {
            if (targetGen != null) { targetGen.attackers = Mathf.Max(0, targetGen.attackers - 1); targetGen = null; }
            if (attackPoint != null) { EnemyBrain o; if (reserved.TryGetValue(attackPoint, out o) && o == this) reserved.Remove(attackPoint); attackPoint = null; }
            targetType = TargetType.None;
        }

        void PickAttackPoint()
        {
            var cands = new List<Transform>(targetGen.AttackPoints);
            Transform best = null; float bd = float.MaxValue;
            foreach (var t in cands)
            {
                if (t == null) continue;
                EnemyBrain o;
                if (reserved.TryGetValue(t, out o) && o != null && o != this && o.state != State.Dead) continue;
                float d = (t.position - transform.position).sqrMagnitude;
                if (!NavMesh.SamplePosition(t.position, out NavMeshHit hit, 1.5f, NavigationFilter) ||
                    !agent.CalculatePath(hit.position, navigationPath) || navigationPath.status != NavMeshPathStatus.PathComplete) continue;
                if (d < bd) { bd = d; best = t; }
            }
            if (best != null) { attackPoint = best; reserved[best] = this; }
        }

        // ---------------------------------------------------------------- serangan

        void BeginAttack(TargetType type)
        {
            state = type == TargetType.Generator ? State.AttackGenerator : State.AttackPlayer;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            nextAttackTime = Time.time + config.attackCooldown * cooldownMul;
            hitTime = Time.time + config.attackHitDelay / Mathf.Max(0.1f, config.animSpeed);
            pendingHit = true;
            stateTimer = Mathf.Min(config.attackCooldown * cooldownMul, 1.0f / Mathf.Max(0.1f, config.animSpeed)) ;
            // Female and Ghoul have a baked throw only. Keep their melee clips at close range.
            legacyMelee = after != null && after.Throws;
            if (after != null && !legacyMelee)
            {
                float delay = after.Attack(enraged ? 1.15f : 1f);
                hitTime = Time.time + delay;
                stateTimer = Mathf.Max(stateTimer, delay + .15f);
            }
            else if (animator != null)
            {
                UseAnimator();
                animator.SetTrigger(pAttack);
            }
        }

        void TickAttack()
        {
            // menghadap target
            Vector3 targetPos = throwing && throwAt != null ? throwAt.position
                : targetType == TargetType.Ally && allyTarget != null ? allyTarget.TargetTransform.position
                : state == State.AttackPlayer && playerTr != null ? playerTr.position
                : (targetGen != null ? targetGen.transform.position : transform.position + transform.forward);
            Vector3 dir = Flat(targetPos - transform.position);
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), config.angularSpeed * 1.5f * Time.deltaTime);

            if (pendingHit && Time.time >= hitTime) { pendingHit = false; ApplyHit(); }

            stateTimer -= Time.deltaTime;
            if (stateTimer <= 0f && !pendingHit)
            {
                agent.isStopped = false;
                state = State.Advance;
                nextThink = 0f;
            }
        }

        // ---------------------------------------------------------------- lemparan

        /// <summary>Between min and max range, with a clear line from the hand: stop, wind up, and pick a rock.</summary>
        bool TryThrow(Transform target, float height)
        {
            if (config.throwProjectile == null || Time.time < nextThrow || target == null) return false;
            Vector3 aim = target.position + Vector3.up * height;
            float d = Flat(aim - transform.position).magnitude;
            if (d < config.throwMinRange || d > config.throwRange || Mathf.Abs(aim.y - transform.position.y) > 6f) return false;
            Vector3 from = hand.position;
            if (Physics.Linecast(from, aim, blockMask, QueryTriggerInteraction.Ignore)) { nextThrow = Time.time + .4f; return false; }

            nextThrow = Time.time + config.throwCooldown * cooldownMul * Random.Range(.85f, 1.25f);
            throwAt = target; throwing = true;
            state = State.AttackPlayer;
            agent.isStopped = true; agent.velocity = Vector3.zero;
            legacyMelee = false;
            float delay = after != null && after.Throws ? after.Attack(1) : config.throwRelease / Mathf.Max(.1f, config.animSpeed);
            hitTime = Time.time + delay;
            stateTimer = delay + .5f;
            pendingHit = true;
            nextAttackTime = Mathf.Max(nextAttackTime, Time.time + stateTimer);
            if (animator != null && after == null) animator.SetTrigger(hasThrowTrigger ? pThrow : pAttack);
            var rocks = config.throwVariety;
            var shape = rocks != null && rocks.Length > 0 && Random.value > 1f / (rocks.Length + 1) ? rocks[Random.Range(0, rocks.Length)] : config.throwProjectile;
            heldRock = RockProjectile.Hold(shape != null ? shape : config.throwProjectile, hand, config.throwRockScale * (after != null ? 1f : Random.Range(.85f, 1.15f)));
            return true;
        }

        /// <summary>Ranged zombies keep their distance: with a clear line inside keepDistance they stand and face the target between throws.</summary>
        bool Hold(Transform target, float height)
        {
            if (config.throwProjectile == null || config.keepDistance <= 0f || target == null || !agent.enabled || !agent.isOnNavMesh) return false;
            Vector3 aim = target.position + Vector3.up * height;
            Vector3 dir = Flat(aim - transform.position);
            float d = dir.magnitude;
            if (d < config.throwMinRange || d > config.keepDistance || Physics.Linecast(hand.position, aim, blockMask, QueryTriggerInteraction.Ignore)) return false;
            agent.isStopped = true; agent.velocity = Vector3.zero;
            if (d > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), .5f);
            state = State.Chase;
            return true;
        }

        void ReleaseRock()
        {
            throwing = false;
            if (heldRock == null) return;
            var rock = heldRock; heldRock = null;
            if (throwAt == null || !throwAt.gameObject.activeInHierarchy) { rock.Drop(); return; }
            if (after != null && after.Throws) rock.Follow(after.Release, 1);
            Vector3 from = rock.transform.position;
            Vector3 aim = throwAt.position + Vector3.up * (throwAt == playerTr ? 1.15f : 1.1f);
            Vector2 miss = Random.insideUnitCircle * config.throwSpread * Flat(aim - from).magnitude / 10f;
            aim += new Vector3(miss.x, miss.y * .5f, miss.y);
            // Ballistic arc with a fixed flat speed: time of flight from the flat distance, vertical speed from the drop.
            Vector3 flat = Flat(aim - from);
            float time = Mathf.Max(.15f, flat.magnitude / Mathf.Max(1f, config.throwSpeed));
            Vector3 v = flat / time + Vector3.up * ((aim.y - from.y) / time - .5f * Physics.gravity.y * time);
            rock.Launch(v, config.throwDamage);
        }

        void DropRock()
        {
            if (heldRock != null) heldRock.Drop();
            heldRock = null; throwing = false;
        }

        bool WithinReach(Transform target, float distance)
        {
            if (after == null) return distance <= config.attackRange * 1.4f;
            // A small tolerance for a moving victim, but never strike through cover.
            if (distance > config.attackRange + .1f) return false;
            Vector3 shoulder = transform.position + Vector3.up * config.visualScale;
            return !Physics.Linecast(shoulder, target.position + Vector3.up, blockMask, QueryTriggerInteraction.Ignore);
        }

        void ApplyHit()
        {
            if (throwing) { ReleaseRock(); return; }
            if (targetType == TargetType.Ally)
            {
                if (allyTarget == null || !allyTarget.IsTargetable) return;
                Vector3 to = Flat(allyTarget.TargetTransform.position - transform.position);
                if (WithinReach(allyTarget.TargetTransform, to.magnitude)) allyTarget.TakeHit(config.attackDamage, to.normalized);
                return;
            }
            if (state == State.AttackPlayer)
            {
                if (playerHp == null || playerHp.IsDead || playerTr == null) return;
                float d = Flat(playerTr.position - transform.position).magnitude;
                if (WithinReach(playerTr, d))
                {
                    Vector3 dir = Flat(playerTr.position - transform.position).normalized;
                    playerHp.TakeDamage(config.attackDamage, playerTr.position + Vector3.up, dir);
                }
            }
            else if (state == State.AttackGenerator && targetGen != null && targetGen.IsAlive && targetGen.Body != null)
            {
                Vector3 cp = targetGen.Body.ClosestPoint(transform.position);
                if (Flat(cp - transform.position).magnitude <= config.attackRange + 1f)
                    targetGen.Damage(config.attackDamage * config.generatorDamageMultiplier);
            }
        }

        // ---------------------------------------------------------------- reaksi

        void EnterSpawning(float duration)
        {
            UseAnimator();
            state = State.Spawning; stateTimer = duration;
            agent.isStopped = true; agent.velocity = Vector3.zero;
            if (animator != null) animator.SetTrigger(pScream);
        }

        void OnDamaged(float amount, Vector3 dir)
        {
            if (state == State.Dead) return;
            var shooter = DamageSource;
            if (shooter != null)
            {
                // ditembak sekutu (mode Final): incar sekutu itu, zombie sekitar ikut menoleh
                provokedAlly = shooter; allyShotUntil = allyProvokedUntil = Time.time + config.memoryTime; nextAllocation = -1f;
                foreach (var other in active)
                    if (other != this && (other.transform.position - transform.position).sqrMagnitude <= 64f && Time.time >= other.allyShotUntil)
                    { other.provokedAlly = shooter; other.allyProvokedUntil = Mathf.Max(other.allyProvokedUntil, Time.time + 2f); }
            }
            else
            {
                // ditembak: langsung tahu posisi player
                FindPlayer();
                if (playerTr != null) { lastKnownPos = playerTr.position; lastSeen = Time.time; }
                provokedUntil = Time.time + config.memoryTime; nextAllocation = -1f;
                if (playerTr != null)
                    foreach (var other in active)
                        if (other != this && (other.transform.position - transform.position).sqrMagnitude <= 64f)
                            other.HearGunfire(playerTr.position);
            }

            if (config.kind == EnemyKind.Boss && !enraged && health.Fraction <= config.enrageHealthFraction)
            {
                WaveDirector.Instance?.Survival?.Alert("BOSS   /   Phase two. Keep moving.");
                enraged = true; speedMul = config.enrageSpeedMultiplier; cooldownMul = config.enrageCooldownMultiplier;
                if (animator != null) animator.speed = config.animSpeed * 1.15f;
                pendingHit = false;
                EnterSpawning(config.screamDuration);
                return;
            }

            if (config.canStagger && state != State.Spawning && amount >= config.staggerThreshold * health.MaxHealth)
            {
                pendingHit = false;
                after?.Reset();
                state = State.Stagger; stateTimer = config.staggerDuration;
                agent.isStopped = true; agent.velocity = Vector3.zero;
            }
        }

        void OnDied(EnemyHealth h)
        {
            active.Remove(this); nextAllocation = -1f;
            UseAnimator();
            state = State.Dead;
            pendingHit = false;
            DropRock();
            ReleaseTarget();
            if (agent.enabled) { agent.isStopped = true; agent.enabled = false; }
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (animator != null)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                bool shotFromFront = Vector3.Dot(h.LastHitDirection, transform.forward) < 0f;   // peluru datang dari depan -> jatuh ke belakang
                animator.SetInteger(pDeathType, shotFromFront ? 0 : 1);
                animator.SetTrigger(pDie);
                animator.speed = 1f;
            }
            var corpse = h.BlastDeathVelocity != Vector3.zero ? LaunchCorpse(h.BlastDeathVelocity) : null;
            StartCoroutine(FinishDeath(corpse));
        }

        Rigidbody LaunchCorpse(Vector3 velocity)
        {
            // Reuse the root capsule; keep the existing death animation instead of simulating a skeleton.
            var capsule = GetComponent<CapsuleCollider>();
            int corpseLayer = LayerMask.NameToLayer("Ignore Raycast");
            gameObject.layer = corpseLayer;
            capsule.excludeLayers |= (1 << corpseLayer) | (1 << LayerMask.NameToLayer("Player")) | (1 << LayerMask.NameToLayer("Enemy"));
            capsule.enabled = true;
            var body = gameObject.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearDamping = 0.65f;
            body.linearVelocity = velocity;
            return body;
        }

        CorpseContact contact;
        float contactStart;

        IEnumerator FinishDeath(Rigidbody corpse)
        {
            float died = Time.time;
            if (corpse)
            {
                // Let the swept rigidbody handle flight before fitting the final pose.
                yield return new WaitForSeconds(.25f);
                while (corpse.linearVelocity.sqrMagnitude > .04f && Time.time - died < 4f) yield return null;
                corpse.detectCollisions = false;
                corpse.isKinematic = true;
            }
            contactStart = died;
            contact = new CorpseContact(transform, config.visualScale * transform.lossyScale.y);
            yield return new WaitForSeconds(Mathf.Max(.4f, 2.8f - (Time.time - died)));
            contact.Fit(Time.time - died, true);
            contact.Dispose();
            contact = null;
            yield return new WaitForSeconds(Mathf.Max(0f, config.corpseTime - (Time.time - died)));
            Destroy(gameObject);
        }

        void OnDestroy() => contact?.Dispose();
    }
}
