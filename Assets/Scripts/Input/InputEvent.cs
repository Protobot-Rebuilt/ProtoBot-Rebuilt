using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using System;

namespace Protobot.InputEvents {
    public class InputEvent : MonoBehaviour {
        public InputAction defaultAction;
        public RebindAction rebindAction;

        public Action performed;
        public Action canceled;
        public bool IsPressed = false;

        private bool prevPressStatus = false;

        public void Awake() {
            //performed += () => Debug.Log("Performed " + name + " input event!");

            //on Mac, default ctrl bindings become command bindings
            if (AppPlatform.OnMac) {
                for (int i = 0; i < defaultAction.bindings.Count; i++) {
                    string path = defaultAction.bindings[i].path;
                    if (string.IsNullOrEmpty(path)) continue;

                    string macPath = path.Replace("/ctrl", "/leftCommand")
                                         .Replace("/leftCtrl", "/leftCommand")
                                         .Replace("/rightCtrl", "/rightCommand");

                    if (macPath != path)
                        defaultAction.ApplyBindingOverride(i, macPath);
                }
            }

            rebindAction = new RebindAction(name);

            rebindAction.OnCompleteRebind += () => defaultAction.Disable();
            rebindAction.OnSaveRebinds += () => defaultAction.Disable();

            rebindAction.OnResetRebinds += () => defaultAction.Enable();

            rebindAction.OnLoadRebinds += hasRebinds => {
                if (hasRebinds) {
                    defaultAction.Disable();
                }
            };

            if (rebindAction.IsEmpty) {
                defaultAction.Enable();
            }
        }

        public void Update() {
            if (RebindAction.Rebinding) return;
            
            IsPressed = defaultAction.AllControlsPressed() || rebindAction.action.AllControlsPressed();

            // Keyboard shortcuts must not fire while the user is typing into a text box,
            // e.g. typing "2" as a shaft length was switching tools (#53). Mouse bindings keep working.
            if (IsPressed && IsTypingInTextField() && UsesKeyboard())
                IsPressed = false;

            if (IsPressed != prevPressStatus) {
                if (IsPressed)
                    performed?.Invoke();
                else
                    canceled?.Invoke();
            }

            prevPressStatus = IsPressed;
        }

        public void OnDisable() {
            defaultAction.Disable();
        }

        private static int typingCheckFrame = -1;
        private static bool typingInTextField;

        /// <summary>
        /// True while a UI text field (legacy or TextMeshPro) has keyboard focus. Cached once per frame.
        /// </summary>
        public static bool IsTypingInTextField() {
            if (typingCheckFrame == Time.frameCount) return typingInTextField;
            typingCheckFrame = Time.frameCount;
            typingInTextField = false;

            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;

            if (selected.TryGetComponent(out UnityEngine.UI.InputField inputField))
                typingInTextField = inputField.isFocused;
            else if (selected.TryGetComponent(out TMPro.TMP_InputField tmpInputField))
                typingInTextField = tmpInputField.isFocused;

            return typingInTextField;
        }

        private bool UsesKeyboard() => ActionUsesKeyboard(defaultAction) || ActionUsesKeyboard(rebindAction.action);

        private static bool ActionUsesKeyboard(InputAction action) {
            if (action == null) return false;

            foreach (var control in action.controls) {
                if (control.device is Keyboard)
                    return true;
            }

            return false;
        }
        
        public string GetCurrentKeybind()
        {
            return defaultAction.GetBindingDisplayString();
        }
        
        public bool IsKeyPressed(string keyName)
        {
            var key = Keyboard.current.FindKeyOnCurrentKeyboardLayout(keyName);
            if (key == null) print("Key not found: " + keyName);
            return key != null && key.isPressed;
        }
        //i have no idea what im doing
        public void Rebind(string newBinding)
        {
            if (defaultAction != null)
            {
                defaultAction.ApplyBindingOverride(newBinding);
                Debug.Log($"Rebound to {newBinding}");
            }
            else
            {
                Debug.LogError("inputAction is null! Cannot rebind.");
            }
        }
    }
}