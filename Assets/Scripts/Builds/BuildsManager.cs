using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
using UnityEngine;
using UnityEngine.UI;
using SFB;

using Protobot.UI;
using Protobot.InputEvents;
using UnityEngine.SceneManagement;

namespace Protobot.Builds {
    public class BuildsManager : MonoBehaviour {
        [SerializeField] private InputEvent saveInput;

        [SerializeField] private UnsavedChangesUI unsavedChangesMenu;
        
        /// <summary>
        /// Stores the path where the current build is located
        /// </summary>
        public string buildPath = "";
        
        /// <summary>
        /// Stores the currently saved data for the loaded build
        /// </summary>
        private BuildData savedBuildData;

        private string attemptPath = "";
        private BuildData attemptData;
        
        public BuildDataUnityEvent OnLoadBuild;
        public BuildDataUnityEvent OnSaveBuild;

        private bool avoidingQuit = false;
        private bool forceQuit = false;

        private bool IsNotSaved => buildPath == "";

        private void Awake() {
            saveInput.performed += Save;
        }

        public void Start() {
            buildPath = "";
            
            SceneBuild.OnGenerateBuild += (data) => {
                OnLoadBuild.Invoke(data);
            };
            

            Application.wantsToQuit += () => {
                avoidingQuit = HasUnsavedChanges() && !forceQuit;
                if (avoidingQuit) {
                    unsavedChangesMenu.Enable(IsNotSaved);
                }

                return !avoidingQuit;
            };

            unsavedChangesMenu.OnPressDiscard += () => {
                if (avoidingQuit) 
                    Quit();
                else
                    LoadAttempt();
            };

            unsavedChangesMenu.OnPressSave += () => {
                if (avoidingQuit)
                    SaveAndQuit();
                else
                    SaveAndLoadAttempt();
            };
            
            string[] arguments = Environment.GetCommandLineArgs();
            string initPath = arguments[0];
            var initData = ParsePath(initPath);

            if (initData != null)
                AttemptLoad(initData, initPath);
        }

        public string GetFileName() => PathToFileName(buildPath);
        
        // Path.GetFileName handles both '\' and '/' separators; splitting on '\' only showed the whole path on macOS (#60)
        public static string PathToFileName(string path) => string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path.Replace('\\', '/'));
        
        public void Save() {
            if (buildPath == "") {
                SaveAs();
                return;
            }

            var sceneBuildData = SceneBuild.ToBuildData();

            // Keep the previous version as a backup before it gets overwritten (#82)
            BackupExistingFile(buildPath);
            
            WriteBuildFile(buildPath, sceneBuildData);

            savedBuildData = sceneBuildData;
            OnSaveBuild?.Invoke(sceneBuildData);
            autoBackupTimer = 0;
        }

        #region Backups
        public const int MaxBackupsPerBuild = 20;
        public const float AutoBackupIntervalSeconds = 300f;
        public const string BackupFolderName = "Protobot Backups";
        private float autoBackupTimer;

        private void Update() {
            autoBackupTimer += Time.unscaledDeltaTime;
            if (autoBackupTimer < AutoBackupIntervalSeconds) return;

            autoBackupTimer = 0;
            AutoBackup();
        }

        /// <summary>
        /// Writes the current scene to the backup folder if it has unsaved changes. Never touches the build file itself.
        /// </summary>
        private void AutoBackup() {
            try {
                if (!HasUnsavedChanges()) return;

                var data = SceneBuild.ToBuildData();
                if (data.parts == null || data.parts.Length == 0) return;

                string dir = GetBackupDirectory(buildPath);
                Directory.CreateDirectory(dir);
                WriteBuildFile(Path.Combine(dir, BackupFileName(buildPath, "autosave")), data);
                PruneBackups(dir);
            }
            catch (Exception ex) {
                Debug.LogException(ex);
            }
        }

        /// <summary>
        /// Folder that holds the backups of a build: "Protobot Backups/[build name]" next to the build file,
        /// or the app data folder for builds that were never saved.
        /// </summary>
        public static string GetBackupDirectory(string path) {
            if (string.IsNullOrEmpty(path))
                return Path.Combine(Application.persistentDataPath, BackupFolderName, "Untitled");

            string folder = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(folder)) folder = ".";

            return Path.Combine(folder, BackupFolderName, Path.GetFileNameWithoutExtension(path));
        }

        private static string BackupFileName(string path, string kind) {
            string name = string.IsNullOrEmpty(path) ? "Untitled" : Path.GetFileNameWithoutExtension(path);
            return $"{name} {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff} {kind}.pbb";
        }

        /// <summary>
        /// Copies the build file that is about to be overwritten into its backup folder. Failing to back up never blocks saving.
        /// </summary>
        public static void BackupExistingFile(string path) {
            try {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

                string dir = GetBackupDirectory(path);
                Directory.CreateDirectory(dir);
                File.Copy(path, Path.Combine(dir, BackupFileName(path, "save")), true);
                PruneBackups(dir);
            }
            catch (Exception ex) {
                Debug.LogException(ex);
            }
        }

        /// <summary>
        /// Deletes the oldest backups so at most <see cref="MaxBackupsPerBuild"/> are kept per build
        /// </summary>
        private static void PruneBackups(string dir) {
            var backups = new DirectoryInfo(dir).GetFiles("*.pbb");
            if (backups.Length <= MaxBackupsPerBuild) return;

            Array.Sort(backups, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            for (int i = MaxBackupsPerBuild; i < backups.Length; i++)
                backups[i].Delete();
        }
        #endregion

        /// <summary>
        /// Serializes the build to a temporary file first and only then swaps it into place,
        /// so a failure part-way through saving can never leave a truncated/empty build file behind.
        /// </summary>
        public static void WriteBuildFile(string path, BuildData data) {
            string tempPath = path + ".tmp";

            BinaryFormatter bf = new BinaryFormatter();
            using (FileStream file = File.Create(tempPath)) {
                bf.Serialize(file, data);
            }

            if (File.Exists(path)) {
                File.Copy(tempPath, path, true);
                File.Delete(tempPath);
            }
            else {
                File.Move(tempPath, path);
            }
        }

        public void SaveAs() {
            var path = StandaloneFileBrowser.SaveFilePanel("Save Build File", "", "", "pbb");

            if (path == "") return;

            buildPath = path;
            Save();
        }

        public void SaveAndQuit() {
            Save();
            Quit();
        }

        public void Quit() {
            forceQuit = true;
            Application.Quit();
        }

        public void AttemptQuit() {
            Application.Quit();
        }

        private bool HasUnsavedChanges() {
            var sceneBuild = SceneBuild.ToBuildData();
            
            if (IsNotSaved) {
                return sceneBuild.parts.Length > 0;
            }

            return !sceneBuild.CompareData(savedBuildData);
        }

        public void OpenBuild() {
            var paths = StandaloneFileBrowser.OpenFilePanel("Open Build File", "", "pbb", false);

            if (paths.Length == 0 || paths[0] == "") return;

            var path = paths[0];

            var build = ParsePath(path);
            if (build == null) return;

            AttemptLoad(build, path);
        }
        
        /// <summary>
        /// Converts a given file path to BuildData
        /// </summary>
        public static BuildData ParsePath(string filePath) {
            if (!File.Exists(filePath) || !filePath.Contains(".pbb")) return null;
            
            try {
                BinaryFormatter bf = new BinaryFormatter();
                using (FileStream file = File.Open(filePath, FileMode.Open, FileAccess.Read)) {
                    return (BuildData)bf.Deserialize(file);
                }
            }
            catch (Exception ex) {
                Debug.LogException(ex);

                var feedback = FindObjectOfType<FeedbackDisplay>();
                if (feedback != null)
                    feedback.ShowAlert("Could not open \"" + Path.GetFileName(filePath) + "\", the file is damaged");

                return null;
            }
        }
        
        /// <summary>
        /// Sets the attempt variables to be ready once a load call is given
        /// </summary>
        /// <param name="newData"></param>
        /// <param name="newPath"></param>
        public void AttemptLoad(BuildData newData, string newPath) {
            attemptData = newData;
            attemptPath = newPath;

            if (HasUnsavedChanges()) {
                unsavedChangesMenu.Enable(IsNotSaved);
            }
            else {
                LoadAttempt();
            }
        }

        public void SaveAndLoadAttempt() {
            Save();
            LoadAttempt();
        }

        public void LoadAttempt() {
            savedBuildData = attemptData;
            buildPath = attemptPath;
            SceneBuild.GenerateBuild(attemptData);

            // Call OutputPartsList to update the weight display after placing a part
                PartListOutput partListOutput = FindObjectOfType<PartListOutput>();
                if (partListOutput != null) {
                    partListOutput.CalculatePartsList(); // Recalculate and notify weight update
                }
        }

        /// <summary>
        /// Loads an empty build with an Untitled
        /// </summary>
        public void CreateNewBuild() {
            AttemptLoad(SceneBuild.DefaultBuild, "");
        }
    }
}