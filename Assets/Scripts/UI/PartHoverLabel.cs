using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Protobot.InputEvents;
using Protobot.UI;
using Parts_List;

namespace Protobot.UI {
    /// <summary>
    /// Shows the name of the part under the mouse after hovering over it for a moment (#56: tooltip on hover for parts,
    /// e.g. to tell screw lengths apart without opening the parts list).
    /// </summary>
    public class PartHoverLabel : MonoBehaviour {
        [SerializeField] private float hoverDelay = 0.6f;

        public string CurrentText => label != null && panel.gameObject.activeSelf ? label.text : "";

        private MouseCast mouseCast;
        private RectTransform panel;
        private RectTransform canvasRect;
        private Camera canvasCamera;
        private Text label;

        private GameObject hoveredPart;
        private Vector2 lastMousePosition;
        private float stillTime;

        private void Start() {
            mouseCast = PivotCamera.Main != null ? PivotCamera.Main.GetComponentInChildren<MouseCast>() : null;
            if (mouseCast == null) mouseCast = FindObjectOfType<MouseCast>();
            CreateLabel();
        }

        private void CreateLabel() {
            var canvas = GameObject.Find("Build Canvas");
            canvasRect = canvas.GetComponent<RectTransform>();
            var canvasComponent = canvas.GetComponent<Canvas>();
            canvasCamera = canvasComponent.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvasComponent.worldCamera;
            var feedback = FindObjectOfType<FeedbackDisplay>(true);

            var panelObj = new GameObject("Part Hover Label", typeof(RectTransform), typeof(Image));
            panel = panelObj.GetComponent<RectTransform>();
            panel.SetParent(canvas.transform, false);
            panel.anchorMin = panel.anchorMax = Vector2.zero;
            panel.pivot = new Vector2(0, 1);

            var background = panelObj.GetComponent<Image>();
            var feedbackImage = feedback != null ? feedback.GetComponent<Image>() : null;
            if (feedbackImage != null) {
                background.sprite = feedbackImage.sprite;
                background.type = feedbackImage.type;
                background.pixelsPerUnitMultiplier = feedbackImage.pixelsPerUnitMultiplier;
                background.color = feedbackImage.color;
            }
            else {
                background.color = new Color(0.1f, 0.1f, 0.1f, 0.9f);
            }
            background.raycastTarget = false;

            var textObj = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var textRect = textObj.GetComponent<RectTransform>();
            textRect.SetParent(panel, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(8, 3);
            textRect.offsetMax = new Vector2(-8, -3);

            label = textObj.GetComponent<Text>();
            label.font = feedback != null && feedback.displayText != null ? feedback.displayText.font : Resources.GetBuiltinResource<Font>("Arial.ttf");
            label.fontSize = 13;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;

            panelObj.SetActive(false);
        }

        private void Update() {
            var mouse = Mouse.current;
            if (mouse == null || mouseCast == null) return;

            Vector2 mousePosition = mouse.position.ReadValue();
            bool busy = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed
                        || MouseInput.overUI || InputEvent.IsTypingInTextField();

            GameObject part = null;
            if (!busy && mouseCast.overObj) {
                var saved = mouseCast.gameObject.GetComponentInParent<SavedObject>();
                if (saved != null) part = saved.gameObject;
            }

            if (part != hoveredPart || (mousePosition - lastMousePosition).sqrMagnitude > 4) {
                // the label only appears once the mouse rests on a part
                stillTime = 0;
                hoveredPart = part;
                panel.gameObject.SetActive(false);
            }
            else if (part != null) {
                stillTime += Time.unscaledDeltaTime;
                if (stillTime >= hoverDelay && !panel.gameObject.activeSelf)
                    Show(part, mousePosition);
            }

            lastMousePosition = mousePosition;
        }

        public static string GetPartName(GameObject part) {
            var partName = part.GetComponent<PartName>();
            if (partName != null && !string.IsNullOrEmpty(partName.name)) return partName.name;

            var saved = part.GetComponent<SavedObject>();
            return saved != null ? saved.id : part.name;
        }

        private void Show(GameObject part, Vector2 mousePosition) {
            label.text = GetPartName(part);
            panel.sizeDelta = new Vector2(label.preferredWidth + 16, label.preferredHeight + 6);

            // just below and to the right of the cursor, kept on screen
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, mousePosition, canvasCamera, out Vector2 local);
            Vector2 position = local - canvasRect.rect.min + new Vector2(14, -14);
            position.x = Mathf.Min(position.x, canvasRect.rect.width - panel.sizeDelta.x);
            position.y = Mathf.Max(position.y, panel.sizeDelta.y);
            panel.anchoredPosition = position;

            panel.SetAsLastSibling();
            panel.gameObject.SetActive(true);
        }
    }
}
