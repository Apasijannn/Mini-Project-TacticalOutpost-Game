using UnityEngine;

namespace Outpost.UI
{
    // Runs without scaled time, including while paused or on the results screen.
    [RequireComponent(typeof(CanvasGroup))]
    internal sealed class HudReveal : MonoBehaviour
    {
        RectTransform rect;
        CanvasGroup group;
        Vector2 rest;
        float start;
        internal float delay;
        internal Vector2 offset = new Vector2(-44,0);
        void OnEnable()
        {
            rect = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            rest = rect.anchoredPosition;
            start = Time.unscaledTime;
            group.alpha = 0;
        }
        void Update()
        {
            if (group.alpha >= 1) return;
            float t = Mathf.Clamp01((Time.unscaledTime-start-delay)/.26f);
            rect.anchoredPosition = rest + offset * Mathf.Pow(1-t,3);
            group.alpha = t;
        }
        void OnDisable()
        {
            if(rect != null) rect.anchoredPosition = rest;
        }
    }
}
