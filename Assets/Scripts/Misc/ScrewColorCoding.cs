using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Protobot.UI;

namespace Protobot {
    /// <summary>
    /// Color-codes screws by length (#69, #83) using the Robosource color-coded star drive screw colors, which makes it
    /// easy to see which screw goes where. Toggled from Edit > Color-Code Screws and remembered between sessions.
    /// While it is on, new screws get their color automatically. Turning it off returns screws to the default color.
    /// </summary>
    public class ScrewColorCoding : MonoBehaviour {
        private const string PrefKey = "ColorCodeScrews";

        public static bool Enabled {
            get => PlayerPrefs.GetInt(PrefKey, 0) == 1;
            private set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        // Robosource colors by screw length (inches)
        private static readonly Dictionary<string, Color> ColorsByLength = new() {
            { "1/4", Hex("F5D21F") },  // yellow
            { "3/8", Hex("F28C28") },  // orange
            { "1/2", Hex("D7263D") },  // red
            { "5/8", Hex("8BD450") },  // light green
            { "3/4", Hex("1E7B34") },  // dark green
            { "7/8", Hex("6EC6F0") },  // light blue
            { "1.00", Hex("1F3FA8") }, // dark blue
            { "1.25", Hex("F49AC2") }, // pink
            { "1.50", Hex("7B3FA0") }, // purple
            { "1.75", Hex("F2F2F2") }, // white
            { "2.00", Hex("1A1A1A") }, // black
            { "2.25", Hex("D9C3A0") }, // beige
            { "2.50", Hex("7A4A26") }, // brown
        };

        // parsed by hand: ColorUtility can't be used from a static initializer of a MonoBehaviour
        private static Color Hex(string hex) {
            int rgb = System.Convert.ToInt32(hex, 16);
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        /// <summary>
        /// The color for a screw part id such as "SCRW-1.50in", or null if it isn't a known screw length
        /// </summary>
        public static Color? GetColor(string partId) {
            if (string.IsNullOrEmpty(partId) || !partId.StartsWith("SCRW-")) return null;

            string length = partId.Substring("SCRW-".Length).Split('-')[0].Replace("in", "");
            return ColorsByLength.TryGetValue(length, out Color color) ? color : (Color?)null;
        }

        // screws that are color-coded: renderer instance id -> the color the screw had before (null = default color)
        private static readonly Dictionary<int, Color?> originalColors = new();
        private float nextCheck;

        /// <summary>
        /// The color to save for a part. Color-coding is only a view setting, so a color-coded screw is saved with the
        /// color it had before (unless it was painted with the color tool after being color-coded).
        /// </summary>
        public static Color GetColorToSave(Renderer renderer) {
            Color current = RendererColorUtility.GetTintColor(renderer);
            if (renderer == null || !originalColors.TryGetValue(renderer.GetInstanceID(), out Color? original))
                return current;

            var saved = renderer.GetComponent<SavedObject>();
            Color? coded = saved != null ? GetColor(saved.id) : null;
            if (coded == null || current != coded.Value)
                return current; // painted by the user since

            return original ?? DefaultColor(renderer);
        }

        private static Color DefaultColor(Renderer renderer) {
            var material = renderer.sharedMaterial;
            if (material != null && material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
            if (material != null && material.HasProperty("_Color")) return material.GetColor("_Color");
            return Color.white;
        }

        private void Update() {
            if (!Enabled || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.2f;

            // color screws as they are placed / loaded
            foreach (var screw in FindObjectsOfType<Screw>()) {
                var renderer = screw.GetComponent<Renderer>();
                if (renderer != null && !originalColors.ContainsKey(renderer.GetInstanceID()))
                    Apply(screw.gameObject);
            }
        }

        public void ToggleColorCoding() {
            Enabled = !Enabled;

            foreach (var screw in FindObjectsOfType<Screw>(true)) {
                if (Enabled) Apply(screw.gameObject);
                else Reset(screw.gameObject);
            }

            var feedback = FindObjectOfType<FeedbackDisplay>(true);
            if (feedback != null)
                feedback.ShowSuccess(Enabled ? "Screws are color-coded by length" : "Screw color-coding is off");
        }

        private static void Apply(GameObject screw) {
            var renderer = screw.GetComponent<Renderer>();
            if (renderer == null) return;

            var saved = screw.GetComponent<SavedObject>();
            var color = saved != null ? GetColor(saved.id) : null;

            if (!originalColors.ContainsKey(renderer.GetInstanceID())) {
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                originalColors[renderer.GetInstanceID()] = block.isEmpty ? (Color?)null : RendererColorUtility.GetTintColor(renderer);
            }

            if (color != null)
                RendererColorUtility.SetTintColor(renderer, color.Value);
        }

        private static void Reset(GameObject screw) {
            var renderer = screw.GetComponent<Renderer>();
            if (renderer == null || !originalColors.TryGetValue(renderer.GetInstanceID(), out Color? original)) return;

            // keep colors painted with the color tool while color-coding was on
            Color toRestore = GetColorToSave(renderer);
            if (original == null && toRestore == DefaultColor(renderer)) renderer.SetPropertyBlock(null);
            else RendererColorUtility.SetTintColor(renderer, toRestore);

            originalColors.Remove(renderer.GetInstanceID());
        }
    }
}
