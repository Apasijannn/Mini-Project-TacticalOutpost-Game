using Outpost.Enemy;
using Outpost.Env;
using Outpost.Player;
using Outpost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Outpost.Final
{
    [DefaultExecutionOrder(80)]
    internal sealed class FinalGridFuses : MonoBehaviour
    {
        const float ServiceRange = 3f;
        static readonly Color Success = new Color(0.55f, 1f, 0.65f);

        FinalSession session;
        WaveDirector director;
        DynamicBlackoutSystem grid;
        HudFade panel;
        TMP_Text status, actions;
        int shownSpares = -1, shownSeconds = -1;
        LaneId shownCircuit, shownAim;
        bool shownNearby, shownFull;

        internal int Spares { get; private set; }

        internal void Bind(FinalSession owner, WaveDirector wave, DynamicBlackoutSystem blackout, Transform hud)
        {
            session = owner;
            director = wave;
            grid = blackout;
            grid.ConfigureLaneCircuits(session.Generator, director.SpawnPoints);
            director.IntermissionSeconds = session.Profile.fuseIntermissionSeconds;
            director.OnIntermission += IssueFuse;

            var bottom = new Vector2(0.5f, 0f);
            panel = HudStyle.Fade("Fuse panel", hud, bottom, new Vector2(0f, 33f), new Vector2(654f, 68f));
            status = HudStyle.Text("Fuse stock", hud, 20, TextAnchor.MiddleCenter, bottom, new Vector2(0f, 63f), new Vector2(560f, 25f), true);
            actions = HudStyle.Text("Fuse actions", hud, 17, TextAnchor.MiddleCenter, bottom, new Vector2(0f, 38f), new Vector2(560f, 25f), true);
            status.color = HudStyle.Amber;
            actions.color = HudStyle.Ivory;
        }

        void OnDestroy()
        {
            if (director != null) director.OnIntermission -= IssueFuse;
        }

        void IssueFuse()
        {
            Spares++;
            HudEvents.ShowToast("SPARE FUSE ISSUED  //  USE AT GENERATOR", HudStyle.Amber);
        }

        void Update()
        {
            var player = PlayerHealth.Instance;
            if (session == null || panel == null) return;
            bool visible = session.Running && player != null && !player.IsDead
                && (MinimapController.Instance == null || !MinimapController.Instance.IsLarge);
            if (!visible) { panel.enabled = status.enabled = actions.enabled = false; return; }

            var gen = session.Generator;
            Vector3 center = player.transform.position + Vector3.up;
            bool nearby = gen != null && gen.IsAlive && gen.Body != null
                && (gen.Body.ClosestPoint(center) - center).sqrMagnitude <= ServiceRange * ServiceRange;
            LaneId aimed = LaneId.None;
            bool full = false;
            if (nearby)
            {
                var controller = player.GetComponent<FpsController>();
                aimed = grid.AimedLane(controller.playerCamera.transform.forward);
                var kb = Keyboard.current;
                if (kb != null && controller.InputEnabled && Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0f)
                {
                    if (kb.eKey.wasPressedThisFrame) Repair(gen);
                    else if (kb.fKey.wasPressedThisFrame) Power(aimed);
                }
                full = gen.Health >= gen.maxHealth;
            }

            panel.enabled = status.enabled = actions.enabled = nearby || Spares > 0 || grid.FuseLane != LaneId.None;
            Refresh(nearby, full, aimed, grid.FuseLane, Mathf.CeilToInt(grid.PowerSecondsRemaining));
        }

        void Repair(GeneratorHealth gen)
        {
            if (!HasFuse()) return;
            if (gen.Health >= gen.maxHealth)
            {
                HudEvents.ShowToast("GENERATOR ALREADY FULL", HudStyle.Amber);
                return;
            }
            float before = gen.Health;
            gen.Repair(session.Profile.fuseRepairAmount * session.RepairBonus);
            Spares--;
            HudEvents.ShowToast($"FUSE USED  //  GENERATOR +{gen.Health - before:0} HP", Success);
        }

        void Power(LaneId lane)
        {
            if (!HasFuse()) return;
            if (grid.FuseLane != LaneId.None)
            {
                HudEvents.ShowToast("A LANE FUSE IS ALREADY INSTALLED", HudStyle.Amber);
                return;
            }
            if (lane == LaneId.None)
            {
                HudEvents.ShowToast("FACE THE NORTH, WEST OR SOUTH APPROACH", HudStyle.Amber);
                return;
            }
            if (!grid.TryArmLaneFuse(lane, session.Profile.fusePowerSeconds))
            {
                HudEvents.ShowToast($"{LaneLabel(lane)} CIRCUIT UNAVAILABLE", HudStyle.Amber);
                return;
            }
            Spares--;
            HudEvents.ShowToast($"{LaneLabel(lane)} FUSE INSTALLED", Success);
        }

        bool HasFuse()
        {
            if (Spares > 0) return true;
            HudEvents.ShowToast("NO SPARE FUSE", HudStyle.Amber);
            return false;
        }

        void Refresh(bool nearby, bool full, LaneId aimed, LaneId circuit, int remaining)
        {
            if (Spares == shownSpares && nearby == shownNearby && full == shownFull && aimed == shownAim
                && circuit == shownCircuit && remaining == shownSeconds) return;
            shownSpares = Spares;
            shownNearby = nearby;
            shownFull = full;
            shownAim = aimed;
            shownCircuit = circuit;
            shownSeconds = remaining;
            status.text = circuit == LaneId.None ? $"SPARE FUSES  {Spares}"
                : remaining == 0 ? $"SPARE FUSES  {Spares}    |    {LaneLabel(circuit)} FUSE ON STANDBY"
                : $"SPARE FUSES  {Spares}    |    {LaneLabel(circuit)} POWER  {remaining}s";
            if (Spares == 0) actions.text = "ONE FUSE ISSUED BETWEEN WAVES";
            else if (!nearby) actions.text = "MOVE TO THE GENERATOR TO USE A FUSE";
            else
            {
                string repair = full ? "GENERATOR FULL" : $"[E] REPAIR +{session.Profile.fuseRepairAmount * session.RepairBonus:0} HP";
                string power = circuit != LaneId.None ? "LANE FUSE INSTALLED"
                    : aimed == LaneId.None ? "FACE AN APPROACH TO ARM IT" : $"[F] ARM {LaneLabel(aimed)}  {session.Profile.fusePowerSeconds:0}s";
                actions.text = repair + "    |    " + power;
            }
        }

        static string LaneLabel(LaneId lane) => lane switch
        {
            LaneId.North => "NORTH",
            LaneId.West => "WEST",
            LaneId.South => "SOUTH",
            _ => ""
        };
    }
}
