using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>Small helpers shared by every editor automation script.</summary>
    public static class EditorUtil
    {
        public const string ProjectRoot = "Assets/_Project";
        public const string ImportedRoot = ProjectRoot + "/Art/Imported";
        public const string MaterialsRoot = ProjectRoot + "/Art/Materials";
        public const string PrefabsRoot = ProjectRoot + "/Prefabs";
        public const string DataRoot = ProjectRoot + "/Data";

        /// <summary>Creates every missing folder of an "Assets/..." path.</summary>
        public static void EnsureFolder(string assetFolder)
        {
            assetFolder = assetFolder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
        }

        /// <summary>Asset paths under <paramref name="folder"/> matching an AssetDatabase filter ("t:Model").</summary>
        public static List<string> FindPaths(string filter, string folder)
        {
            var result = new List<string>();
            if (!AssetDatabase.IsValidFolder(folder)) return result;
            foreach (string guid in AssetDatabase.FindAssets(filter, new[] { folder }))
                result.Add(AssetDatabase.GUIDToAssetPath(guid));
            result.Sort(System.StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>Loads the asset at path or creates it with <paramref name="factory"/>.</summary>
        public static T GetOrCreate<T>(string path, System.Func<T> factory) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            EnsureFolder(Path.GetDirectoryName(path));
            asset = factory();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static string SafeName(string name)
        {
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' && chars[i] != '-') chars[i] = '_';
            return new string(chars);
        }

        /// <summary>"Assets/_Project/Art/Imported/Kenney/CarKit/x.fbx" → source "Kenney", pack "CarKit".</summary>
        public static bool TrySplitImportedPath(string assetPath, out string source, out string pack)
        {
            source = pack = null;
            if (!assetPath.StartsWith(ImportedRoot + "/")) return false;
            string[] parts = assetPath.Substring(ImportedRoot.Length + 1).Split('/');
            if (parts.Length < 2) return false;
            source = parts[0];
            // Poly Haven keeps one folder per asset below Models/ and Textures/; Mixamo files may sit at the root.
            pack = parts.Length >= 3 ? parts[1] : parts[0];
            return true;
        }
    }
}
