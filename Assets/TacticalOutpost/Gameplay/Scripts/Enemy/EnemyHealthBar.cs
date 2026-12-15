using UnityEngine;
using Outpost.UI;

namespace Outpost.Enemy
{
    /// <summary>
    /// Bar darah melayang di atas kepala musuh: nama dan bar merah (OverheadTag), world-space, selalu menghadap kamera.
    /// barBackground/barFill tetap disimpan untuk prefab lama tetapi tidak dipakai lagi.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyHealthBar : MonoBehaviour
    {
        public EnemyHealth health;
        public Sprite barBackground;
        public Sprite barFill;
        public float width = 0.9f;             // meter
        public float heightAboveHead = 0.42f;  // meter (dikali visualScale)
        public float visibleDistance = 30f;
        public bool showName;                  // boss: tampilkan nama di atas bar
        public string label;

        OverheadTag plate;
        Transform follow;
        float shown;                           // 0..1 fade
        Camera cam;

        void Awake()
        {
            if (health == null) health = GetComponent<EnemyHealth>();
            string title = string.IsNullOrEmpty(label) ? (showName ? "Boss" : "Zombie") : label;
            plate = new OverheadTag(transform, title, HudStyle.Danger, showName ? width * 1.5f : width);
            follow = health != null && health.headBone != null ? health.headBone : transform;
        }

        void LateUpdate()
        {
            if (health == null || plate == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;

            float sc = (health.config != null ? health.config.visualScale : 1f) * health.transform.localScale.y;
            Vector3 head = follow != null ? follow.position : transform.position + Vector3.up * 1.7f * sc;
            float dist = (cam.transform.position - head).magnitude;
            bool visible = !health.IsDead && dist <= visibleDistance;
            shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, 5f * Time.deltaTime);
            plate.Enabled = shown > 0.01f;
            if (!plate.Enabled) return;
            plate.Place(new Vector3(head.x, Mathf.Max(head.y, transform.position.y + 1.2f * sc) + heightAboveHead * sc, head.z), cam);
            plate.Set(health.Fraction, shown);
        }
    }
}
