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
    /// </summary>
    [InitializeOnLoad]
    static class StartSceneOpener
    {
        public const string MainMenuPath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string FireBuildingPath = "Assets/_Project/Scenes/FireBuilding.unity";
        const string SessionKey = "ER_StartSceneChecked";

        static StartSceneOpener()
        {
            if (Application.isBatchMode || SessionState.GetBool(SessionKey, false)) return;
            SessionState.SetBool(SessionKey, true);
            EditorApplication.delayCall += Check;
        }

        static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            CleanBuildList();
            if (SceneManager.sceneCount != 1 || !IsEmptyUntitled(SceneManager.GetActiveScene())) return;
            if (!File.Exists(MainMenuPath)) return;
            EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Single);
            Debug.Log("[Project] Opened Scenes/MainMenu. Press Play to start (Tools > Demo > Jump to Level N for a level).");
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
