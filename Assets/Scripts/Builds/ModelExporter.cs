using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SFB;
using UnityEngine;
using UnityEngine.InputSystem;
using Protobot.InputEvents;
using Protobot.UI;
using Parts_List;

namespace Protobot.Builds {
    /// <summary>
    /// Exports the build as a 3D model (#56, #83): File > Export 3D Model... (Ctrl+E).
    /// STL (binary) for 3D printing / CAD, or OBJ with an .mtl file that keeps the part colors.
    /// Models are written in millimeters with Z up, which is what slicers and most CAD programs expect.
    /// </summary>
    public class ModelExporter : MonoBehaviour {
        private const float InchesToMillimeters = 25.4f;

        private void Update() {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.eKey.wasPressedThisFrame || InputEvent.IsTypingInTextField()) return;

            bool modifier = AppPlatform.OnMac
                ? keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed
                : keyboard.ctrlKey.isPressed;

            if (modifier) ExportWithDialog();
        }

        public void ExportWithDialog() {
            var buildsManager = FindObjectOfType<BuildsManager>();
            string name = buildsManager != null ? Path.GetFileNameWithoutExtension(buildsManager.GetFileName()) : "";
            if (string.IsNullOrEmpty(name)) name = "Protobot Build";

            var extensions = new[] {
                new ExtensionFilter("STL (3D printing / CAD)", "stl"),
                new ExtensionFilter("OBJ with colors", "obj"),
            };

            string path = StandaloneFileBrowser.SaveFilePanel("Export 3D Model", "", name, extensions);
            if (string.IsNullOrEmpty(path)) return;

            var feedback = FindObjectOfType<FeedbackDisplay>(true);
            try {
                var result = Export(path);
                if (feedback != null) {
                    if (result.parts == 0) feedback.ShowAlert("There are no parts to export");
                    else feedback.ShowSuccess($"Exported {result.parts} parts to {Path.GetFileName(path)}");
                }
            }
            catch (Exception ex) {
                Debug.LogException(ex);
                if (feedback != null) feedback.ShowAlert("Could not export the model: " + ex.Message);
            }
        }

        public struct ExportResult {
            public int parts;
            public int triangles;
            public int skippedMeshes;
        }

        private struct MeshPart {
            public string name;
            public Color color;
            public List<Vector3> vertices; // already converted to millimeters, Z up
            public List<int> triangles;
        }

        /// <summary>
        /// Writes every part in the scene to path. The format is picked from the extension (.obj, otherwise STL).
        /// </summary>
        public static ExportResult Export(string path) {
            var result = new ExportResult();
            var meshParts = CollectMeshes(ref result);

            if (Path.GetExtension(path).Equals(".obj", StringComparison.OrdinalIgnoreCase))
                WriteObj(path, meshParts);
            else
                WriteStl(path, meshParts);

            result.triangles = meshParts.Sum(m => m.triangles.Count / 3);
            return result;
        }

        // Unity is left-handed, Y up, inches. Exports are right-handed, Z up, millimeters:
        // swapping Y and Z converts between the two and flips handedness, so triangle winding is reversed too.
        private static Vector3 ToExportSpace(Vector3 unityPoint) =>
            new Vector3(unityPoint.x, unityPoint.z, unityPoint.y) * InchesToMillimeters;

        private static List<MeshPart> CollectMeshes(ref ExportResult result) {
            var meshParts = new List<MeshPart>();

            foreach (var part in PartsManager.FindLoadedObjects()) {
                if (part == null || part.IsDeleted()) continue;

                bool exported = false;
                foreach (var filter in part.GetComponentsInChildren<MeshFilter>()) {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    var mesh = filter.sharedMesh;
                    if (renderer == null || !renderer.enabled || mesh == null) continue;

                    if (!mesh.isReadable) {
                        result.skippedMeshes++;
                        continue;
                    }

                    var matrix = filter.transform.localToWorldMatrix;
                    var vertices = mesh.vertices.Select(v => ToExportSpace(matrix.MultiplyPoint3x4(v))).ToList();

                    // a negative scale mirrors the mesh, which flips its winding as well
                    bool mirrored = matrix.determinant < 0;
                    var source = mesh.triangles;
                    var triangles = new List<int>(source.Length);
                    for (int i = 0; i < source.Length; i += 3) {
                        if (mirrored) triangles.AddRange(new[] { source[i], source[i + 1], source[i + 2] });
                        else triangles.AddRange(new[] { source[i], source[i + 2], source[i + 1] });
                    }

                    var partName = part.GetComponent<PartName>();
                    meshParts.Add(new MeshPart {
                        name = partName != null && !string.IsNullOrEmpty(partName.name) ? partName.name : part.name,
                        color = RendererColorUtility.GetTintColor(renderer),
                        vertices = vertices,
                        triangles = triangles,
                    });
                    exported = true;
                }

                if (exported) result.parts++;
            }

            return meshParts;
        }

        private static void WriteStl(string path, List<MeshPart> meshParts) {
            int triangleCount = meshParts.Sum(m => m.triangles.Count / 3);

            using var writer = new BinaryWriter(File.Create(path));
            var header = new byte[80];
            Encoding.ASCII.GetBytes("Protobot Rebuilt export, units: mm").CopyTo(header, 0);
            writer.Write(header);
            writer.Write((uint)triangleCount);

            foreach (var part in meshParts) {
                for (int i = 0; i < part.triangles.Count; i += 3) {
                    Vector3 a = part.vertices[part.triangles[i]];
                    Vector3 b = part.vertices[part.triangles[i + 1]];
                    Vector3 c = part.vertices[part.triangles[i + 2]];
                    Vector3 normal = Vector3.Cross(b - a, c - a).normalized;

                    WriteVector(writer, normal);
                    WriteVector(writer, a);
                    WriteVector(writer, b);
                    WriteVector(writer, c);
                    writer.Write((ushort)0);
                }
            }
        }

        private static void WriteVector(BinaryWriter writer, Vector3 v) {
            writer.Write(v.x);
            writer.Write(v.y);
            writer.Write(v.z);
        }

        private static void WriteObj(string path, List<MeshPart> meshParts) {
            var culture = CultureInfo.InvariantCulture;
            string mtlName = Path.GetFileNameWithoutExtension(path) + ".mtl";
            var materials = new Dictionary<string, Color>();

            var obj = new StringBuilder();
            obj.AppendLine("# Protobot Rebuilt export, units: mm");
            obj.AppendLine("mtllib " + mtlName);

            int vertexOffset = 1;
            for (int p = 0; p < meshParts.Count; p++) {
                var part = meshParts[p];
                string material = "color_" + ColorUtility.ToHtmlStringRGB(part.color);
                materials[material] = part.color;

                obj.AppendLine($"o {part.name.Replace(' ', '_')}_{p + 1}");
                obj.AppendLine("usemtl " + material);
                foreach (var v in part.vertices)
                    obj.AppendLine(string.Format(culture, "v {0:0.####} {1:0.####} {2:0.####}", v.x, v.y, v.z));
                for (int i = 0; i < part.triangles.Count; i += 3)
                    obj.AppendLine($"f {part.triangles[i] + vertexOffset} {part.triangles[i + 1] + vertexOffset} {part.triangles[i + 2] + vertexOffset}");

                vertexOffset += part.vertices.Count;
            }

            File.WriteAllText(path, obj.ToString());

            var mtl = new StringBuilder();
            foreach (var pair in materials) {
                mtl.AppendLine("newmtl " + pair.Key);
                mtl.AppendLine(string.Format(culture, "Kd {0:0.###} {1:0.###} {2:0.###}", pair.Value.r, pair.Value.g, pair.Value.b));
                mtl.AppendLine();
            }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path) ?? "", mtlName), mtl.ToString());
        }
    }
}
