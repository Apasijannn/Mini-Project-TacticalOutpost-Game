using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Outpost.UI
{
    // The pointer and keyboard share one selection, so they cannot highlight two entries.
    public sealed class MenuChoice : Button
    {
        public System.Action<bool> ShowFocus;
        public bool Pinned { get; set; }

        public override void OnPointerEnter(PointerEventData data)
        {
            base.OnPointerEnter(data);
            if (IsInteractable() && EventSystem.current != null && !EventSystem.current.alreadySelecting)
                Select();
        }

        public override void OnSelect(BaseEventData data)
        {
            base.OnSelect(data);
            ShowFocus?.Invoke(true);
        }

        public override void OnDeselect(BaseEventData data)
        {
            base.OnDeselect(data);
            ShowFocus?.Invoke(Pinned);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            ShowFocus?.Invoke(false);
        }
    }
}
