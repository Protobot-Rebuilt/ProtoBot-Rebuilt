using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Protobot.InputEvents;
using Protobot.SelectionSystem;
using Protobot.UI;
using Parts_List;

namespace Protobot.Tools {
    /// <summary>
    /// Measuring (#105).
    /// - Selecting a part shows its name and size in the bottom left corner.
    /// - Edit > Measure (or M) measures the distance between two clicked points. Clicking a hole uses the hole's center.
    /// - Units are picked with Preferences > Metric Units (mm); clicking the readout also switches them.
    /// </summary>
    public class MeasureTool : MonoBehaviour {
        public enum Units { Inches, Millimeters }

        // The "Metric Units" preference: a Setting saves its value in PlayerPrefs under its object name
        private const string UnitsSettingName = "Metric Units";
        [SerializeField] private Setting unitsSetting;
        [SerializeField] private Toggle unitsToggle;

        private static Units? units;

        public static Units CurrentUnits =>
            units ??= PlayerPrefs.GetString(UnitsSettingName) == bool.TrueString ? Units.Millimeters : Units.Inches;

        /// <summary>
        /// Called by the Metric Units preference
        /// </summary>
        public void SetMillimeters(bool millimeters) => units = millimeters ? Units.Millimeters : Units.Inches;

        public void SetUnits(Units newUnits) {
            bool millimeters = newUnits == Units.Millimeters;
            units = newUnits;

            if (unitsSetting != null) unitsSetting.SetValue(millimeters);
            else PlayerPrefs.SetString(UnitsSettingName, millimeters.ToString());

            if (unitsToggle != null) unitsToggle.SetIsOnWithoutNotify(millimeters);
        }

        public bool Measuring { get; private set; }
        public Vector3? FirstPoint { get; private set; }
        public Vector3? SecondPoint { get; private set; }
        public string DisplayedText => label != null && panel.gameObject.activeSelf ? label.text : "";

        private SelectionManager selection;
        private MouseCast mouseCast;

        private RectTransform panel;
        private Text label;
        private LineRenderer line;
        private GameObject[] markers;

        private static readonly Color MeasureColor = new Color(1f, 0.78f, 0.1f);

        private void Start() {
            selection = FindObjectsOfType<SelectionManager>().FirstOrDefault(m => m.name == "Primary Selection Manager");
            mouseCast = PivotCamera.Main != null ? PivotCamera.Main.GetComponentInChildren<MouseCast>() : null;
            if (mouseCast == null) mouseCast = FindObjectOfType<MouseCast>();

            CreatePanel();
            CreateLine();
        }

        #region UI
        private void CreatePanel() {
            var canvas = GameObject.Find("Build Canvas");
            var feedback = FindObjectOfType<FeedbackDisplay>(true);

            var panelObj = new GameObject("Measure Panel", typeof(RectTransform), typeof(Image), typeof(Button));
            panel = panelObj.GetComponent<RectTransform>();
            panel.SetParent(canvas.transform, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
            panel.anchoredPosition = new Vector2(10, 10);

            // match the look of the feedback popup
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

            panelObj.GetComponent<Button>().onClick.AddListener(ToggleUnits);

            var textObj = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var textRect = textObj.GetComponent<RectTransform>();
            textRect.SetParent(panel, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10, 6);
            textRect.offsetMax = new Vector2(-10, -6);

            label = textObj.GetComponent<Text>();
            label.font = feedback != null && feedback.displayText != null ? feedback.displayText.font : Resources.GetBuiltinResource<Font>("Arial.ttf");
            label.fontSize = 14;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;

            panelObj.SetActive(false);
        }

        private void CreateLine() {
            var material = new Material(Shader.Find("Sprites/Default")) { color = MeasureColor };

            var lineObj = new GameObject("Measure Line");
            line = lineObj.AddComponent<LineRenderer>();
            line.material = material;
            line.startWidth = line.endWidth = 0.03f;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.enabled = false;

            markers = new GameObject[2];
            for (int i = 0; i < 2; i++) {
                markers[i] = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                markers[i].name = "Measure Point";
                Destroy(markers[i].GetComponent<Collider>());
                markers[i].transform.localScale = Vector3.one * 0.09f;
                markers[i].GetComponent<Renderer>().material = material;
                markers[i].SetActive(false);
            }
        }

        private void Show(string text) {
            label.text = text;
            panel.sizeDelta = new Vector2(label.preferredWidth + 20, label.preferredHeight + 12);
            panel.gameObject.SetActive(true);
        }

        private void Hide() => panel.gameObject.SetActive(false);
        #endregion

        public void ToggleUnits() => SetUnits(CurrentUnits == Units.Inches ? Units.Millimeters : Units.Inches);

        public static string Format(float inches) {
            return CurrentUnits == Units.Inches
                ? $"{inches:0.###} in"
                : $"{inches * 25.4f:0.##} mm";
        }

        public void ToggleMeasuring() {
            if (Measuring) StopMeasuring();
            else StartMeasuring();
        }

        public void StartMeasuring() {
            Measuring = true;
            FirstPoint = SecondPoint = null;
        }

        public void StopMeasuring() {
            Measuring = false;
            FirstPoint = SecondPoint = null;
        }

        /// <summary>
        /// Adds a measuring point. Returns false if nothing is under the point.
        /// </summary>
        public bool AddPoint(Vector3 point) {
            if (FirstPoint == null || SecondPoint != null) {
                FirstPoint = point;
                SecondPoint = null;
            }
            else {
                SecondPoint = point;
            }
            return true;
        }

        private bool TryGetMousePoint(out Vector3 point) {
            point = Vector3.zero;
            if (mouseCast == null) return false;

            RaycastHit hit = mouseCast.hit;
            if (hit.collider == null) return false;

            // clicking a hole measures from the hole's center
            point = hit.collider.TryGetComponent(out HoleCollider hole) ? hole.transform.position : hit.point;
            return true;
        }

        private void Update() {
            var keyboard = Keyboard.current;
            bool typing = InputEvent.IsTypingInTextField();

            if (keyboard != null && !typing) {
                if (keyboard.mKey.wasPressedThisFrame && !keyboard.ctrlKey.isPressed) ToggleMeasuring();
                if (Measuring && keyboard.escapeKey.wasPressedThisFrame) StopMeasuring();
            }

            var mouse = Mouse.current;
            if (Measuring && mouse != null && mouse.leftButton.wasPressedThisFrame && !MouseInput.overUI && TryGetMousePoint(out Vector3 point))
                AddPoint(point);

            UpdateDisplay();
        }

        private void UpdateDisplay() {
            bool hasFirst = Measuring && FirstPoint != null;
            bool hasBoth = hasFirst && SecondPoint != null;

            markers[0].SetActive(hasFirst);
            markers[1].SetActive(hasBoth);
            line.enabled = hasBoth;

            if (hasFirst) markers[0].transform.position = FirstPoint.Value;
            if (hasBoth) {
                markers[1].transform.position = SecondPoint.Value;
                line.SetPosition(0, FirstPoint.Value);
                line.SetPosition(1, SecondPoint.Value);
            }

            if (Measuring) {
                if (!hasFirst) Show("Measure: click the first point  (Esc to stop)");
                else if (!hasBoth) Show("Measure: click the second point");
                else {
                    Vector3 d = SecondPoint.Value - FirstPoint.Value;
                    Show($"Distance: {Format(d.magnitude)}\n" +
                         $"X {Format(Mathf.Abs(d.x))}   Y {Format(Mathf.Abs(d.y))}   Z {Format(Mathf.Abs(d.z))}");
                }
                return;
            }

            string selectionText = GetSelectionText();
            if (selectionText != null) Show(selectionText);
            else Hide();
        }

        /// <summary>
        /// Name and size of the selected part, or the overall size of a selected group
        /// </summary>
        public string GetSelectionText() {
            var obj = selection != null && selection.current != null ? selection.current.gameObject : null;
            if (obj == null) return null;

            var saved = obj.GetComponentInParent<SavedObject>();
            if (saved != null) {
                var part = saved.gameObject;
                var meshFilter = part.GetComponent<MeshFilter>();
                if (meshFilter == null || meshFilter.sharedMesh == null) return null;

                Vector3 size = Vector3.Scale(meshFilter.sharedMesh.bounds.size, part.transform.lossyScale);
                var dims = new[] { Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z) }.OrderByDescending(v => v).ToArray();
                var partName = part.GetComponent<PartName>();
                string name = partName != null && !string.IsNullOrEmpty(partName.name) ? partName.name : saved.id;

                return $"{name}\n{Format(dims[0])} x {Format(dims[1])} x {Format(dims[2])}";
            }

            // groups / multi-selections: overall size
            var renderers = obj.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToList();
            var connected = obj.GetConnectedObjects(true, true);
            renderers.AddRange(connected.Where(o => o != null).Select(o => o.GetComponent<MeshRenderer>()).Where(r => r != null));
            if (renderers.Count == 0) return null;

            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            int count = connected.Count(o => o != null && o.GetComponent<SavedObject>() != null);

            return $"{count} parts\n{Format(bounds.size.x)} x {Format(bounds.size.y)} x {Format(bounds.size.z)}";
        }
    }
}
