using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Outpost.Player
{
    /// <summary>Live camera in front of the player, used behind the pause menu and the after action report.</summary>
    public static class FrontView
    {
        static Camera view, player;
        static FpsBody portrait;
        static Transform eye;
        static Vector3 eyePosition;
        static Quaternion eyeRotation;
        static readonly List<Renderer> shown = new List<Renderer>(), hidden = new List<Renderer>();
        static readonly List<GameObject> muted = new List<GameObject>();

        public static void Show()
        {
            if (view != null || PlayerHealth.Instance == null) return;
            shown.Clear(); hidden.Clear(); muted.Clear();
            var root = PlayerHealth.Instance.transform;
            var motor = root.GetComponent<FpsController>();
            var body = root.GetComponent<FpsBody>();
            if (motor == null || motor.playerCamera == null) return;
            player = motor.playerCamera;

            // The death and extraction cameras move the eye; the body pose follows it, so put it back.
            eye = player.transform; eyePosition = eye.localPosition; eyeRotation = eye.localRotation;
            if (PlayerDeathView.Instance != null && PlayerDeathView.Instance.IsActive || !motor.enabled)
                eye.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            if (body != null)
            {
                // First person hides the head with a shadow-only body and draws separate camera arms.
                if (body.body != null)
                    foreach (var r in body.body.GetComponentsInChildren<Renderer>())
                        if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { r.shadowCastingMode = ShadowCastingMode.On; shown.Add(r); }
                foreach (var part in new Component[] { body.viewArms, body.viewLegs })
                    if (part != null)
                        foreach (var r in part.GetComponentsInChildren<Renderer>())
                            if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            var grade = root.Find("Death post processing");
            if (grade != null && grade.gameObject.activeSelf) { grade.gameObject.SetActive(false); muted.Add(grade.gameObject); }
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.renderMode == RenderMode.WorldSpace && canvas.gameObject.activeSelf) { canvas.gameObject.SetActive(false); muted.Add(canvas.gameObject); }

            // Square on, operator on the right third so the menu reads on the left.
            Vector3 forward = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized;
            Vector3 chest = root.position + Vector3.up * 1.38f;
            Vector3 offset = forward * 2.7f + root.right * .3f + Vector3.up * .08f;
            float reach = offset.magnitude;
            if (Physics.SphereCast(chest, .2f, offset, out var hit, reach, ~((1 << 8) | (1 << 9) | (1 << 14)), QueryTriggerInteraction.Ignore))
                reach = Mathf.Max(.8f, hit.distance);

            // Zombies between the lens and the operator would block the portrait.
            foreach (var enemy in Object.FindObjectsByType<Outpost.Enemy.EnemyHealth>(FindObjectsSortMode.None))
            {
                Vector3 to = enemy.transform.position - root.position;
                if (to.magnitude < reach + 1.5f)
                    foreach (var r in enemy.GetComponentsInChildren<Renderer>())
                        if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            view = new GameObject("Front view").AddComponent<Camera>();
            portrait = body;
            if (portrait) portrait.BeginPortrait();
            view.CopyFrom(player);
            view.fieldOfView = 30;
            view.nearClipPlane = .05f;
            view.transform.SetPositionAndRotation(chest + offset.normalized * reach, Quaternion.LookRotation(-forward + Vector3.down * .05f));
            var source = player.GetUniversalAdditionalCameraData();
            var data = view.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = source.antialiasing;
            data.volumeLayerMask = source.volumeLayerMask;
            data.renderShadows = true;
            var key = view.gameObject.AddComponent<Light>();
            key.type = LightType.Spot; key.spotAngle = 26; key.range = 7; key.intensity = 1.5f;
            key.color = new Color(1f, .9f, .8f); key.shadows = LightShadows.None;
            player.enabled = false;
        }

        public static void Hide()
        {
            if (portrait) portrait.EndPortrait();
            portrait = null;
            if (view == null) return;
            Object.Destroy(view.gameObject);
            view = null;
            if (player != null) player.enabled = true;
            if (eye != null) eye.SetLocalPositionAndRotation(eyePosition, eyeRotation);
            foreach (var r in shown) if (r != null) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            foreach (var r in hidden) if (r != null) r.enabled = true;
            foreach (var go in muted) if (go != null) go.SetActive(true);
            shown.Clear(); hidden.Clear(); muted.Clear();
        }
    }
}
