using System.Linq;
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
        private RectTransform topBar;
        private Vector2Int lastScreenSize;
        private const float TopBarMargin = 4;

        private bool MenuOpen => menu.targetPos == menu.activePos;

        private void Start() {
            menuRect = menu.GetComponent<RectTransform>();
            rootCanvas = GetComponentInParent<Canvas>().rootCanvas;

            var topBarObj = rootCanvas.transform.Find("Top Bar");
            if (topBarObj != null) topBar = (RectTransform)topBarObj;
            lastScreenSize = Vector2Int.zero; // fit the menu to the window on the first frame

            if (PlayerPrefs.HasKey(saveKey + "X") && PlayerPrefs.HasKey(saveKey + "Y")) {
                var saved = new Vector2(PlayerPrefs.GetFloat(saveKey + "X"), PlayerPrefs.GetFloat(saveKey + "Y"));
                MoveTo(saved, true);
            }
        }

        private void Update() {
            // On wide/short windows (e.g. ultrawide monitors) the menu's tab ended up under the top bar, so once the
            // menu was closed it could not be clicked to open again (#96). Re-fit the menu whenever the window changes.
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize == lastScreenSize) return;

            lastScreenSize = screenSize;
            Canvas.ForceUpdateCanvases();
            MoveTo(menu.activePos, true);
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

        private RectTransform[] visibleRects;

        private RectTransform[] VisibleRects() {
            if (visibleRects == null) {
                var tab = menuRect.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Toggle Button");
                visibleRects = new[] { menuRect, tab, (RectTransform)transform }.Where(r => r != null).ToArray();
            }
            return visibleRects;
        }

        /// <summary>
        /// Keeps the open menu, including its tab and drag handle, inside the screen and below the top bar
        /// </summary>
        private Vector2 Clamp(Vector2 activePos) {
            if (rootCanvas == null || menuRect == null) return activePos;

            var canvasRect = rootCanvas.GetComponent<RectTransform>();
            Vector2 offset = activePos - menuRect.anchoredPosition;

            // bounds of the menu plus its tab and this handle, which stick out of the menu, if it were at activePos
            // (not all children: the scrolling parts list inside the menu is much taller than what is visible)
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            var corners = new Vector3[4];
            foreach (var rect in VisibleRects()) {
                rect.GetWorldCorners(corners);
                foreach (var corner in corners) {
                    Vector2 local = canvasRect.InverseTransformPoint(corner);
                    min = Vector2.Min(min, local);
                    max = Vector2.Max(max, local);
                }
            }
            float canvasPerAnchored = menuRect.lossyScale.x / canvasRect.lossyScale.x;
            min += offset * canvasPerAnchored;
            max += offset * canvasPerAnchored;

            Rect bounds = canvasRect.rect;

            if (topBar != null) {
                var topCorners = new Vector3[4];
                topBar.GetWorldCorners(topCorners);
                float topBarBottom = canvasRect.InverseTransformPoint(topCorners[0]).y;
                bounds.yMax = Mathf.Min(bounds.yMax, topBarBottom - TopBarMargin);
            }

            Vector2 correction = Vector2.zero;
            if (min.x < bounds.xMin) correction.x = bounds.xMin - min.x;
            else if (max.x > bounds.xMax) correction.x = bounds.xMax - max.x;
            if (min.y < bounds.yMin) correction.y = bounds.yMin - min.y;
            else if (max.y > bounds.yMax) correction.y = bounds.yMax - max.y;

            return activePos + correction / canvasPerAnchored;
        }
    }
}
