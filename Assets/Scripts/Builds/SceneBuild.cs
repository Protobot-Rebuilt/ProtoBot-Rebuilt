using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
using UnityEditor;

namespace Protobot.Builds
{
    public static class SceneBuild
    {
        public static Action<BuildData> OnGenerateBuild;

        public static BuildData DefaultBuild => new BuildData
        {
            name = "DefaultBuild",
            camera = new CameraData
            {
                xPos = 0,
                yPos = 0,
                zPos = 0,
                xRot = 30,
                yRot = 45,
                zRot = 0,
                zoom = -15,
                isOrtho = false
            },
            lastWriteTime = DateTime.Now.ToString("MMMM dd, yyyy h:mm tt")
        };

        /// <summary>
        /// Generates all the objects into the scene using given BuildData
        /// </summary>
        public static void GenerateBuild(BuildData buildData)
        {
            Debug.Log("Generating a build with " +
                      (buildData.parts == null ? 0 : buildData.parts.Length) + " parts");

            PartsManager.DestroyLoadedObjects();

            //Camera Data
            CameraData camData = buildData.camera;

            Vector3 savedCamPos = new Vector3((float)camData.xPos, (float)camData.yPos, (float)camData.zPos);
            Vector3 savedCamAngle = new Vector3((float)camData.xRot, (float)camData.yRot, (float)camData.zRot);

            PivotCamera.Main.SetTransform(savedCamPos, savedCamAngle, (float)camData.zoom);

            var projectionSwitcher = PivotCamera.Main.GetComponent<ProjectionSwitcher>();

            if (camData.isOrtho)
                projectionSwitcher.SwitchToOrtho(0);
            else
                projectionSwitcher.SwitchToPers(0);

            //Parts
            UnloadedParts.Clear();

            // generated part for each entry of buildData.parts (null if it couldn't be generated), used to restore groups
            var generatedParts = new GameObject[buildData.parts?.Length ?? 0];

            if (buildData.parts != null)
            {
                List<int> connectingObjects = new();

                for (int index = 0; index < buildData.parts.Length; index++)
                {
                    ObjectData part = buildData.parts[index];
                    if (part == null || part.partId == "Error") continue; //this is jank but I'm avoiding editing main scene

                    PartType partType = null;
                    try
                    {
                        partType = PartsManager.GetPartType(part.partId);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                    }

                    if (partType == null)
                    {
                        // Unknown id (e.g. removed or renamed part). Keep it so it is not lost on the next save.
                        UnloadedParts.Add(part);
                        Debug.LogWarning("Could not load part with unknown id \"" + part.partId + "\"");
                        continue;
                    }

                    if (partType.connectingPart)
                        connectingObjects.Add(index);
                    else
                        generatedParts[index] = TryGenerateObject(part, buildData);
                }

                foreach (int index in connectingObjects)
                    generatedParts[index] = TryGenerateObject(buildData.parts[index], buildData);

                RestoreManualGroups(buildData, generatedParts);
            }

            if (UnloadedParts.Count > 0)
            {
                Debug.LogWarning(UnloadedParts.Count + " part(s) in this build could not be loaded; they will be kept in the file when it is saved.");

                var feedback = UnityEngine.Object.FindObjectOfType<Protobot.UI.FeedbackDisplay>();
                if (feedback != null)
                    feedback.ShowAlert(UnloadedParts.Count + " part(s) could not be loaded and will be kept in the file");
            }

            OnGenerateBuild?.Invoke(buildData);

            if (AppPlatform.OnMac)
            {
                try
                {
                    GameObject.Find("Mac Support Check").GetComponent<MacRebind>().RebindCheck();
                }
                catch (Exception ex)
                {
                    Debug.LogError("An error occurred while performing Mac rebind check: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Parts from the last loaded build that could not be generated (unknown ids, invalid parameters, generator errors).
        /// They are written back by <see cref="ToBuildData"/> so a single bad part can never wipe the rest of a save.
        /// </summary>
        public static readonly List<ObjectData> UnloadedParts = new();

        /// <summary>
        /// Re-creates the groups made with Edit > Group Selection (#74)
        /// </summary>
        private static void RestoreManualGroups(BuildData buildData, GameObject[] generatedParts)
        {
            if (buildData.groups == null) return;

            foreach (int[] group in buildData.groups)
            {
                if (group == null) continue;

                var parts = group.Where(i => i >= 0 && i < generatedParts.Length && generatedParts[i] != null)
                                 .Select(i => generatedParts[i])
                                 .ToList();

                if (parts.Count > 1)
                    GroupManager.GroupManually(parts);
            }
        }

        /// <summary>
        /// Generates one part, isolating failures so that one bad part does not abort loading the whole build
        /// (previously an exception here stopped the loop and every remaining part silently disappeared).
        /// </summary>
        private static GameObject TryGenerateObject(ObjectData objectData, BuildData buildData)
        {
            GameObject generatedObject = null;

            try
            {
                generatedObject = GenerateObject(objectData, buildData);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }

            if (generatedObject == null)
            {
                UnloadedParts.Add(objectData);
                Debug.LogWarning("Could not load part \"" + objectData.partId + "\"");
            }

            return generatedObject;
        }

        private static GameObject GenerateObject(ObjectData objectData, BuildData buildData)
        {
            GameObject generatedObject = PartsManager.GeneratePart(objectData.partId, objectData.GetPos(), objectData.GetRot());
            if (generatedObject == null)
                return null;

            //there are only 2 versions of Protobot legacy publicly released that I could find most before Beta 1.3.1 are just guesses
            string[] versionsNoColor = new string[] { "1.0", "1.1", "1.1.1", "Beta 1.2", "Beta 1.3", "Beta 1.3.1", "1.3.2", "1.3.3", "1.3.4" };
            //Debug.Log(buildData.version);    
            if (!versionsNoColor.Contains(buildData.version) && buildData.version != null)
            {
                RendererColorUtility.SetTintColor(generatedObject.GetComponent<Renderer>(), objectData.GetColor());
            }
            return generatedObject;
        }



        /// <summary>
        /// Generates an empty build with default camera data into the scene
        /// </summary>
        public static BuildData GenerateDefault(string buildName)
        {
            var newBuild = DefaultBuild;
            newBuild.name = buildName;

            var invalidChars = System.IO.Path.GetInvalidFileNameChars();
            newBuild.fileName = new string(buildName.Where(m => !invalidChars.Contains(m)).ToArray<char>());

            GenerateBuild(newBuild);

            return newBuild;
        }

        /// <summary>
        /// Converts scene objects into BuildData
        /// </summary>
        /// <remarks>Does not contain lastWriteTime, createTime, fileName, or name</remarks>
        public static BuildData ToBuildData()
        {
            //Camera
            PivotCamera cam = PivotCamera.Main;
            ProjectionSwitcher projectionSwitcher = cam.GetComponent<ProjectionSwitcher>();

            CameraData newCameraData = new CameraData
            {
                xPos = cam.focusPosition.x,
                yPos = cam.focusPosition.y,
                zPos = cam.focusPosition.z,

                xRot = cam.lookAngle.x,
                yRot = cam.lookAngle.y,
                zRot = cam.lookAngle.z,

                zoom = cam.focusDistance,

                isOrtho = projectionSwitcher.isOrtho
            };

            //Parts
            List<GameObject> sceneObjs = PartsManager.FindLoadedObjects();

            ObjectData[] newParts = new ObjectData[sceneObjs.Count];

            for (int i = 0; i < newParts.Length; i++)
            {
                Transform tForm = sceneObjs[i].transform;
                SavedObject savedData = tForm.GetComponent<SavedObject>();
                Renderer savedColor = tForm.GetComponent<Renderer>();
                Color tintColor = RendererColorUtility.GetTintColor(savedColor);

                var position = tForm.position;
                var eulerAngles = tForm.eulerAngles;
                newParts[i] = new ObjectData
                {
                    partId = savedData.id,
                    states = savedData.state,

                    xPos = position.x,
                    yPos = position.y,
                    zPos = position.z,

                    xRot = eulerAngles.x,
                    yRot = eulerAngles.y,
                    zRot = eulerAngles.z,

                    rColor = tintColor.r,
                    bColor = tintColor.b,
                    gColor = tintColor.g,
                };
            }


            // Parts that failed to load are carried over unchanged so saving never drops them
            if (UnloadedParts.Count > 0)
                newParts = newParts.Concat(UnloadedParts).ToArray();

            // Groups made with Edit > Group Selection, as indexes into the saved parts (#74)
            var partIndexes = new Dictionary<GameObject, int>();
            for (int i = 0; i < sceneObjs.Count; i++)
                partIndexes[sceneObjs[i]] = i;

            int[][] groups = GroupManager.GetManualGroups()
                .Select(group => group.Where(partIndexes.ContainsKey).Select(o => partIndexes[o]).ToArray())
                .Where(group => group.Length > 1)
                .ToArray();

            return new BuildData
            {
                camera = newCameraData,
                parts = newParts,
                groups = groups,
            };
        }
    }
}