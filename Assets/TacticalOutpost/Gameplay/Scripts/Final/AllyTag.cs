using Outpost.UI;
using UnityEngine;

namespace Outpost.Final
{
    /// <summary>VIPER's name plate: name and a blue health bar over the head; when down, a revive hint under the bar.</summary>
    [DisallowMultipleComponent]
    public sealed class AllyTag : MonoBehaviour
    {
        AllyBrain ally;
        OverheadTag plate;
        Camera cam;

        void Start()
        {
            ally = GetComponent<AllyBrain>();
            plate = new OverheadTag(transform, ally.Callsign, HudStyle.Ally, .95f);
        }

        void LateUpdate()
        {
            if (plate == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Vector3 top = transform.position + Vector3.up * 2.05f;
            float d = (cam.transform.position - top).magnitude;
            plate.Enabled = d < 70f && Vector3.Dot(cam.transform.forward, top - cam.transform.position) > 0f;
            if (!plate.Enabled) return;
            plate.Place(top, cam);
            bool down = ally.Action == AllyAction.Down;
            plate.Set(ally.Health / ally.MaxHealth, 1f, down ? HudStyle.Danger : (Color?)null, down ? "DOWN  /  HOLD [V] TO REVIVE" : "");
        }
    }
}
