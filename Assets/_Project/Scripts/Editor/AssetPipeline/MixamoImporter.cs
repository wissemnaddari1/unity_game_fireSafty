using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Mixamo drop folder. The student exports FBX files from mixamo.com ("FBX for Unity", With Skin for the
    /// character, Without Skin for extra animations) into Art/Imported/Mixamo. The postprocessor makes them
    /// Humanoid; this step extracts the embedded textures (so normal maps get the right import type) and
    /// reports what was found.
    /// </summary>
    public static class MixamoImporter
    {
        public const string Folder = EditorUtil.ImportedRoot + "/Mixamo";

        public struct Summary
        {
            public List<string> characters;   // FBX with a skinned mesh and a valid humanoid avatar
            public List<string> animationFiles;
            public int clips;
            public List<string> invalid;
        }

        [MenuItem("Tools/Assets/Process Mixamo Folder", priority = 40)]
        public static Summary Process()
        {
            EditorUtil.EnsureFolder(Folder);
            WriteReadme();

            var models = EditorUtil.FindPaths("t:Model", Folder);
            bool extracted = false;
            foreach (string path in models)
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                bool embedded = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture>().Any();
                if (!embedded) continue;
                string textureDir = Path.GetDirectoryName(path).Replace('\\', '/') + "/Textures_" + EditorUtil.SafeName(Path.GetFileNameWithoutExtension(path));
                EditorUtil.EnsureFolder(textureDir);
                if (importer.ExtractTextures(textureDir)) extracted = true;
            }
            if (extracted)
            {
                AssetDatabase.Refresh();
                foreach (string path in models) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            var summary = Scan();
            Debug.Log($"[Pipeline] Mixamo: {summary.characters.Count} characters, {summary.animationFiles.Count} animation files, " +
                      $"{summary.clips} clips" + (summary.invalid.Count > 0 ? $", {summary.invalid.Count} files WITHOUT a valid humanoid avatar: {string.Join(", ", summary.invalid)}" : "") +
                      (models.Count == 0 ? " (folder empty → CC0 fallback characters are used)" : ""));
            return summary;
        }

        public static Summary Scan()
        {
            var summary = new Summary { characters = new List<string>(), animationFiles = new List<string>(), invalid = new List<string>() };
            foreach (string path in EditorUtil.FindPaths("t:Model", Folder))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                var animator = prefab.GetComponent<Animator>();
                bool human = animator != null && animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman;
                if (!human) { summary.invalid.Add(Path.GetFileName(path)); continue; }
                int clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Count(c => !c.name.StartsWith("__preview__"));
                summary.clips += clips;
                if (prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) summary.characters.Add(path);
                else summary.animationFiles.Add(path);
            }
            return summary;
        }

        static void WriteReadme()
        {
            string path = Folder + "/README.txt";
            if (File.Exists(path)) return;
            File.WriteAllText(path,
                "Mixamo drop folder\n" +
                "==================\n" +
                "1. mixamo.com > choose a character > Download: Format 'FBX for Unity (.fbx)', Pose 'T-pose'.\n" +
                "   Name the file after the role it plays: Slim.fbx, Rim.fbx, Hamdi.fbx, Karray.fbx, Amine.fbx,\n" +
                "   Fathi.fbx, DrBenAmor.fbx, Police.fbx, Crowd_01.fbx ... Crowd_06.fbx (any other name becomes a crowd model).\n" +
                "2. Animations: Download with 'Without Skin', 30 fps, tick 'In Place' for walk/run loops.\n" +
                "   Suggested names: Idle, Walking, Running, Kneeling_Down, Kneeling_Idle, CPR, Talking, Texting,\n" +
                "   Sitting_Idle, Panic, Carry_Walk, Standing_Up.\n" +
                "3. In Unity: Tools > Assets > Run All. Rig = Humanoid, Avatars, clip names/loops, URP materials and\n" +
                "   character prefabs are generated automatically. Nothing to configure by hand.\n" +
                "Mixamo assets are free to use in projects but may not be redistributed as raw files: this folder's\n" +
                "FBX files are git-ignored.\n");
            AssetDatabase.ImportAsset(path);
        }
    }
}
