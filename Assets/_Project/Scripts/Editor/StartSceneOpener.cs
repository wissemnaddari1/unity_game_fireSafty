using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.EditorTools
{
    /// <summary>
    /// When the Editor starts on an empty "Untitled" scene (fresh clone, no last-opened scene), open the game's
    /// main menu instead, so Play starts the campaign. Also drops build-list entries whose scene file is gone
    /// (the template's SampleScene). Never touches a scene the user saved or edited.
    /// Pressing Play on such an empty scene starts the main menu as well (there is nothing else to play in it).
    /// </summary>
    [InitializeOnLoad]
    public static class StartSceneOpener
    {
        public const string MainMenuPath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string FireBuildingPath = "Assets/_Project/Scenes/FireBuilding.unity";
        const string SessionKey = "ER_StartSceneChecked";

        static StartSceneOpener()
        {
            if (Application.isBatchMode) return;
            EditorApplication.playModeStateChanged += OnPlayMode;
            if (!SessionState.GetBool(SessionKey, false)) EditorApplication.delayCall += Check;
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode && !SessionState.GetBool(SessionKey, false)) EditorApplication.delayCall += Check;
            if (change != PlayModeStateChange.ExitingEditMode || SceneManager.sceneCount != 1 || !IsEmptyUntitled(SceneManager.GetActiveScene()) || !File.Exists(MainMenuPath)) return;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                OpenMainMenu();
                EditorApplication.isPlaying = true;
            };
        }

        static void OpenMainMenu()
        {
            EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Single);
            Debug.Log("[Project] Opened Scenes/MainMenu. Press Play to start (Tools > Demo > Jump to Level N for a level).");
        }

        static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return; // again once Play stops
            // Marked as done here, not when it is scheduled: scripts compiled during startup reload the domain, which
            // drops the scheduled call, and the empty scene stayed open for the whole session.
            SessionState.SetBool(SessionKey, true);
            CleanBuildList();
            if (SceneManager.sceneCount != 1 || !IsEmptyUntitled(SceneManager.GetActiveScene())) return;
            if (!File.Exists(MainMenuPath)) return;
            OpenMainMenu();
        }

        /// <summary>Unsaved scene holding nothing but the default camera / light.</summary>
        static bool IsEmptyUntitled(Scene s)
        {
            if (!string.IsNullOrEmpty(s.path)) return false;
            foreach (var go in s.GetRootGameObjects())
            {
                if (go.transform.childCount > 0) return false;
                var comps = go.GetComponents<Component>();
                bool defaultCam = go.GetComponent<Camera>() != null && go.name == "Main Camera";
                bool defaultLight = go.GetComponent<Light>() != null && go.name == "Directional Light";
                if (!defaultCam && !defaultLight) return false;
                if (comps.Length > 4) return false;
            }
            return true;
        }

        static void CleanBuildList()
        {
            var list = new List<EditorBuildSettingsScene>();
            bool changed = false;
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (File.Exists(s.path)) list.Add(s);
                else changed = true;
            }
            if (changed) EditorBuildSettings.scenes = list.ToArray();
        }

        [MenuItem("Tools/Open Scene/Main Menu", priority = 40)]
        static void OpenMenu() => OpenSaved(MainMenuPath);

        [MenuItem("Tools/Open Scene/Fire Building", priority = 41)]
        static void OpenBuilding() => OpenSaved(FireBuildingPath);

        static void OpenSaved(string path)
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }
    }
}
