using System;
using System.Collections;
using System.Collections.Generic;
using Parts_List;
using Protobot;
using UnityEngine;
using UnityEngine.UIElements;

public class ShaftPartGenerator : PartGenerator {
    [SerializeField] private GameObject normalShaftInch;
    [SerializeField] private GameObject hsShaftInch;
    
    private List<string> Types => new List<string>(){"Normal", "High Strength"};
    public override List<string> GetParam1Options() => Types;

    public override List<string> GetParam2Options() => new List<string>{" "};

    public override Mesh GetMesh() {
        Mesh refMesh;

        // Both shaft types can be up to 24" long (#81). VEX only sells regular shafts up to 12", so longer
        // regular shafts show a warning when placed instead of being silently capped (the cap could be bypassed
        // anyway by typing the length while High Strength was selected).
        param2.customLimits.y = MaxLength;

        if (param1.value == "Normal")
            refMesh = normalShaftInch.GetComponent<MeshFilter>().sharedMesh;
        else
            refMesh = hsShaftInch.GetComponent<MeshFilter>().sharedMesh;

        Mesh mesh = new Mesh() {
            vertices = refMesh.vertices,
            triangles = refMesh.triangles,
            tangents = refMesh.tangents,
            normals = refMesh.normals
        };

        float zScale = float.Parse(param2.value);

        var vertices = new Vector3[mesh.vertexCount];

        for (int i = 0; i < mesh.vertexCount; i++) {
            var vert = mesh.vertices[i];
            vert.z *= zScale;

            vertices[i] = vert;
        }
        
        mesh.SetVertices(vertices);
        
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        
        return mesh;
    }

    public const float MaxLength = 24;
    public const float MaxLegalNormalLength = 12;
    private static float lastWarningTime = -10;

    public override GameObject Generate(Vector3 position, Quaternion rotation) {
        GameObject temp = normalShaftInch;
        if (param1.value == "High Strength") 
        {
            temp = hsShaftInch;
        }

        // scale the new shaft, not the template (scaling the template changed the prefab asset in the editor)
        GameObject newObj = Instantiate(temp, position, rotation);
        Vector3 scale = temp.transform.localScale;
        scale.z = float.Parse(param2.value);
        newObj.transform.localScale = scale;

        if (param1.value == "Normal" && scale.z > MaxLegalNormalLength)
            WarnLongNormalShaft();
        string shaftType;
        var partList = newObj.AddComponent<PartName>();

        if(param1.value == "High Strength") 
        { 
            shaftType = "\" HS Shaft"; 
            partList.weightInGrams = float.Parse(param2.value) * 6.5f;
        } else 
        { 
            shaftType = "\" Shaft"; 
            partList.weightInGrams = float.Parse(param2.value) * 1.9f;
        }

        partList.name = float.Parse(param2.value) + shaftType;

        SetId(newObj);
        RemoveDataScripts(newObj);

        return newObj;
    }

    /// <summary>
    /// Regular VEX shafts are only sold up to 12" (#81). Warn instead of blocking so longer shafts can still be modeled.
    /// Throttled so opening a build with several long shafts only shows the message once.
    /// </summary>
    private static void WarnLongNormalShaft() {
        if (Time.unscaledTime - lastWarningTime < 3) return;
        lastWarningTime = Time.unscaledTime;

        var feedback = FindObjectOfType<Protobot.UI.FeedbackDisplay>();
        if (feedback != null)
            feedback.ShowAlert("Regular shafts only come up to 12\" long, use a High Strength shaft for longer lengths");
    }
}
