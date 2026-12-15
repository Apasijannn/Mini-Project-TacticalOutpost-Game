using Outpost.Player;
using Outpost.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Outpost.Final
{
    [DefaultExecutionOrder(80)]
    internal sealed class FinalViperOrders : MonoBehaviour
    {
        const float PingRange = 35f;
        static readonly Color CommandColor = new Color(0.22f, 0.90f, 1f);
        int pingMask;
        LineRenderer holdMarker;
        Material markerMaterial;

        void Awake() { pingMask = ~LayerMask.GetMask("Player", "Enemy", "Marker", "Ignore Raycast", "UI"); }

        internal static AllyBrain FindViper()
        {
            foreach (var ally in AllyBrain.All)
                if (ally.Callsign == "VIPER") return ally;
            return null;
        }

        void Update()
        {
            var session = FinalSession.Instance;
            var player = PlayerHealth.Instance;
            var viper = FindViper();
            bool running = session != null && session.Running && player != null && !player.IsDead;
            DrawHold(running && viper != null && viper.Order == ViperOrder.Hold, viper);
            if (!running || Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked
                || MinimapController.Instance != null && MinimapController.Instance.IsLarge) return;

            var keys = Keyboard.current;
            if (keys == null) return;
            bool hold = keys.gKey.wasPressedThisFrame;
            bool repair = keys.hKey.wasPressedThisFrame;
            bool auto = keys.jKey.wasPressedThisFrame;
            bool follow = keys.kKey.wasPressedThisFrame;
            if (!hold && !repair && !auto && !follow) return;
            var controller = player.GetComponent<FpsController>();
            if (!controller.InputEnabled) return;
            if (viper == null || !viper.IsTargetable)
            {
                HudEvents.ShowToast("VIPER UNAVAILABLE", HudStyle.Amber);
                return;
            }

            if (auto)
            {
                viper.ResumeUtility();
                HudEvents.ShowToast("VIPER  //  AUTONOMOUS", CommandColor);
            }
            else if (repair && session.Endless)
            {
                if (viper.TryOrderFollow(player.transform.position)) HudEvents.ShowToast("VIPER  //  REGROUP ON YOU", CommandColor);
                else HudEvents.ShowToast("VIPER  //  NO PATH TO YOUR POSITION", HudStyle.Amber);
            }
            else if (repair)
            {
                var gen = session.Generator;
                if (gen == null || !gen.IsAlive || gen.Health >= gen.maxHealth)
                    HudEvents.ShowToast("VIPER  //  NO REPAIR NEEDED", HudStyle.Amber);
                else if (viper.TryOrderRepair(gen))
                    HudEvents.ShowToast("VIPER  //  REPAIR GENERATOR", CommandColor);
                else HudEvents.ShowToast("VIPER  //  NO PATH TO GENERATOR", HudStyle.Amber);
            }
            else if (follow)
            {
                if (viper.TryOrderFollow(player.transform.position))
                    HudEvents.ShowToast("VIPER  //  FOLLOWING YOU", CommandColor);
                else HudEvents.ShowToast("VIPER  //  NO PATH TO YOUR POSITION", HudStyle.Amber);
            }
            else
            {
                var view = controller.playerCamera.transform;
                if (Physics.Raycast(view.position, view.forward, out var hit, PingRange, pingMask, QueryTriggerInteraction.Ignore)
                    && hit.normal.y >= 0.52f && viper.TryOrderHold(hit.point))
                    HudEvents.ShowToast("VIPER  //  HOLD MARKED POSITION", CommandColor);
                else HudEvents.ShowToast("VIPER  //  AIM AT REACHABLE GROUND", HudStyle.Amber);
            }
        }

        void DrawHold(bool visible, AllyBrain viper)
        {
            if (!visible)
            {
                if (holdMarker != null) holdMarker.enabled = false;
                return;
            }
            if (holdMarker == null)
            {
                var marker = new GameObject("VIPER hold marker");
                marker.transform.SetParent(transform, false);
                marker.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                holdMarker = marker.AddComponent<LineRenderer>();
                markerMaterial = new Material(Shader.Find("Sprites/Default"));
                holdMarker.sharedMaterial = markerMaterial;
                holdMarker.useWorldSpace = false;
                holdMarker.loop = true;
                holdMarker.alignment = LineAlignment.TransformZ;
                holdMarker.widthMultiplier = 0.065f;
                holdMarker.startColor = holdMarker.endColor = CommandColor;
                holdMarker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                holdMarker.receiveShadows = false;
                holdMarker.positionCount = 32;
                for (int i = 0; i < holdMarker.positionCount; i++)
                {
                    float angle = i * 2f * Mathf.PI / holdMarker.positionCount;
                    holdMarker.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.65f);
                }
            }
            holdMarker.transform.position = viper.OrderPosition + Vector3.up * 0.08f;
            holdMarker.enabled = true;
        }

        void OnDestroy()
        {
            if (markerMaterial != null) Destroy(markerMaterial);
        }
    }
}
