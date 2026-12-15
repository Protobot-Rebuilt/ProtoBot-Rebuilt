using UnityEngine;
using UnityEngine.EventSystems;

namespace Protobot.UI {
    /// <summary>
    /// Lets a sliding side menu (moved by <see cref="UIMovement"/>) be dragged to a new spot by holding this handle (#87).
    /// The open position follows the drag, the closed position keeps sliding off the same screen edge at the new height,
    /// and the position is remembered between sessions.
    /// </summary>
    public class DraggableMenuHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler {
        [SerializeField] private UIMovement menu;
        [SerializeField] private string saveKey = "PartsMenuPosition";

        private RectTransform menuRect;
        private Canvas rootCanvas;

        private bool MenuOpen => menu.targetPos == menu.activePos;

        private void Start() {
            menuRect = menu.GetComponent<RectTransform>();
            rootCanvas = GetComponentInParent<Canvas>().rootCanvas;

            if (PlayerPrefs.HasKey(saveKey + "X") && PlayerPrefs.HasKey(saveKey + "Y")) {
                var saved = new Vector2(PlayerPrefs.GetFloat(saveKey + "X"), PlayerPrefs.GetFloat(saveKey + "Y"));
                MoveTo(saved, true);
            }
        }

        public void OnBeginDrag(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData) {
            float scale = rootCanvas != null ? rootCanvas.scaleFactor : 1;
            MoveTo(menu.activePos + eventData.delta / scale, false);
        }

        public void OnEndDrag(PointerEventData eventData) {
            PlayerPrefs.SetFloat(saveKey + "X", menu.activePos.x);
            PlayerPrefs.SetFloat(saveKey + "Y", menu.activePos.y);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Resets the menu back to where it was originally placed
        /// </summary>
        public void ResetPosition() {
            PlayerPrefs.DeleteKey(saveKey + "X");
            PlayerPrefs.DeleteKey(saveKey + "Y");
            MoveTo(menu.initPos, true);
        }

        private void MoveTo(Vector2 newActivePos, bool instant) {
            bool open = MenuOpen;

            // while closed only the height can change, the menu stays tucked against the screen edge
            if (!open)
                newActivePos.x = menu.activePos.x;

            newActivePos = Clamp(newActivePos);

            menu.activePos = newActivePos;
            menu.inactivePos = new Vector2(menu.inactivePos.x, newActivePos.y);

            Vector2 target = open ? menu.activePos : menu.inactivePos;
            menuRect.anchoredPosition = instant ? target : new Vector2(open ? target.x : menuRect.anchoredPosition.x, target.y);

            if (open) menu.SetActivePos();
            else menu.SetInactivePos();
        }

        /// <summary>
        /// Keeps the open menu inside the screen
        /// </summary>
        private Vector2 Clamp(Vector2 activePos) {
            if (rootCanvas == null || menuRect == null) return activePos;

            var canvasRect = rootCanvas.GetComponent<RectTransform>();
            Vector2 offset = activePos - menuRect.anchoredPosition;

            // menu corners in canvas space if it were at activePos
            var corners = new Vector3[4];
            menuRect.GetWorldCorners(corners);
            Vector2 min = canvasRect.InverseTransformPoint(corners[0]);
            Vector2 max = canvasRect.InverseTransformPoint(corners[2]);
            min += offset;
            max += offset;

            Rect bounds = canvasRect.rect;
            Vector2 correction = Vector2.zero;
            if (min.x < bounds.xMin) correction.x = bounds.xMin - min.x;
            else if (max.x > bounds.xMax) correction.x = bounds.xMax - max.x;
            if (min.y < bounds.yMin) correction.y = bounds.yMin - min.y;
            else if (max.y > bounds.yMax) correction.y = bounds.yMax - max.y;

            return activePos + correction;
        }
    }
}
