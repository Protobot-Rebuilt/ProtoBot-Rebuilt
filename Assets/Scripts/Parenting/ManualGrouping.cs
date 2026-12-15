using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Protobot.InputEvents;
using Protobot.SelectionSystem;
using Protobot.UI;

namespace Protobot {
    /// <summary>
    /// Lets the user group parts themselves (#74), for parts that the automatic screw/shaft grouping doesn't connect
    /// or that should just move together. Edit > Group Selection (Ctrl+L) and Edit > Ungroup Selection (Ctrl+Shift+L).
    /// (L for "link": G is already the grid toggle.)
    /// Groups are saved with the build.
    /// </summary>
    public class ManualGrouping : MonoBehaviour {
        private SelectionManager selection;
        private FeedbackDisplay feedback;

        private void Start() {
            selection = FindObjectsOfType<SelectionManager>().FirstOrDefault(m => m.name == "Primary Selection Manager");
            feedback = FindObjectOfType<FeedbackDisplay>(true);
        }

        private void Update() {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.lKey.wasPressedThisFrame || InputEvent.IsTypingInTextField()) return;

            bool modifier = AppPlatform.OnMac
                ? keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed
                : keyboard.ctrlKey.isPressed;
            if (!modifier) return;

            if (keyboard.shiftKey.isPressed) UngroupSelection();
            else GroupSelection();
        }

        /// <summary>
        /// Every part in the current selection, including the parts already connected to them
        /// </summary>
        public List<GameObject> GetSelectedParts() {
            var current = selection != null ? selection.current : null;
            if (current == null || current.gameObject == null) return new List<GameObject>();

            IEnumerable<GameObject> roots = current is MultiSelection multi
                ? multi.objs
                : new List<GameObject> { current.gameObject };

            return roots.Where(o => o != null)
                        .SelectMany(o => o.GetConnectedObjects(true, true))
                        .Where(o => o != null && !o.IsDeleted() && o.GetComponent<SavedObject>() != null)
                        .Distinct()
                        .ToList();
        }

        public void GroupSelection() {
            var parts = GetSelectedParts();

            if (parts.Count < 2) {
                Alert("Select two or more parts (Shift + click) to group them");
                return;
            }

            GroupManager.GroupManually(parts);
            selection.ClearCurrent();
            Success($"Grouped {parts.Count} parts");
        }

        public void UngroupSelection() {
            var parts = GetSelectedParts().Where(GroupManager.IsManuallyGrouped).ToList();

            if (parts.Count == 0) {
                Alert("The selection has no groups made with Group Selection");
                return;
            }

            GroupManager.UngroupManually(parts);
            selection.ClearCurrent();
            Success($"Ungrouped {parts.Count} parts");
        }

        private void Alert(string message) {
            if (feedback != null) feedback.ShowAlert(message);
        }

        private void Success(string message) {
            if (feedback != null) feedback.ShowSuccess(message);
        }
    }
}
