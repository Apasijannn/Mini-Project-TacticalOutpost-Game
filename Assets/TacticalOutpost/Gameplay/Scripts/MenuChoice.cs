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
            if (!IsInteractable()) return;
            if (EventSystem.current != null && !EventSystem.current.alreadySelecting)
            {
                if (EventSystem.current.currentSelectedGameObject == gameObject)
                    GameMenu.Instance?.PlayHover();
                else
                    Select();
            }
            else
            {
                GameMenu.Instance?.PlayHover();
            }
        }

        public override void OnSelect(BaseEventData data)
        {
            base.OnSelect(data);
            ShowFocus?.Invoke(true);
            GameMenu.Instance?.PlayHover();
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

    /// <summary>Plays tactical electronic UI hover feedback and prevents UGUI sticky Selected state from blocking hover.</summary>
    public sealed class MenuHoverSound : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, ISelectHandler
    {
        public float volumeScale = 0.85f;
        public float pitchScale = 1.06f;

        void ClearStickyButtonSelection()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject != gameObject) return;
            if (TryGetComponent<Button>(out _) && !TryGetComponent<MenuChoice>(out _))
                EventSystem.current.SetSelectedGameObject(null);
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (TryGetComponent<Selectable>(out var sel) && !sel.IsInteractable()) return;
            ClearStickyButtonSelection();
            GameMenu.Instance?.PlayHover(volumeScale, pitchScale);
        }

        public void OnPointerExit(PointerEventData data)
        {
            ClearStickyButtonSelection();
        }

        public void OnPointerClick(PointerEventData data)
        {
            ClearStickyButtonSelection();
        }

        public void OnSelect(BaseEventData data)
        {
            if (TryGetComponent<Selectable>(out var sel) && !sel.IsInteractable()) return;
            GameMenu.Instance?.PlayHover(volumeScale, pitchScale);
        }
    }
}
