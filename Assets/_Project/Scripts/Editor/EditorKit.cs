using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Project.EditorTools
{
    /// <summary>
    /// Helpers shared by every builder: folders, URP Lit materials, multi-part primitive builds,
    /// serialized-field wiring, and reflection access for package APIs that change between
    /// versions (Cinemachine), so builders keep compiling across package updates.
    /// </summary>
    public static class EditorKit
    {
        public const string MaterialDir = "Assets/_Project/Art/Generated/Materials";

        public static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        static Shader LitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null && GraphicsSettings.defaultRenderPipeline != null && GraphicsSettings.defaultRenderPipeline.defaultMaterial != null)
                s = GraphicsSettings.defaultRenderPipeline.defaultMaterial.shader;
            return s != null ? s : Shader.Find("Standard");
        }

        /// <summary>Creates or updates a URP Lit material asset.</summary>
        public static Material Mat(string name, Color color, float smoothness = 0.35f, float metallic = 0f, Color? emission = null)
        {
            EnsureFolder(MaterialDir);
            string path = MaterialDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(LitShader()) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Transform Pivot(string name, Transform parent, Vector3 localPos, Vector3? localEuler = null)
        {
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(localEuler ?? Vector3.zero);
            return t;
        }

        /// <summary>Primitive part; collider removed unless keepCollider.</summary>
        public static GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale,
            Material mat, Vector3? localEuler = null, bool keepCollider = false, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(localEuler ?? Vector3.zero);
            t.localScale = localScale;
            if (!keepCollider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null) Object.DestroyImmediate(c);
            }
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // ---------- serialized wiring ----------

        public static void Wire(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[EditorKit] {target.GetType().Name}.{field} not found"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void WireArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null || !p.isArray) { Debug.LogWarning($"[EditorKit] array {target.GetType().Name}.{field} not found"); return; }
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) return;
            p.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) return;
            p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) return;
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- reflection (version-tolerant package access) ----------

        public static Type FindType(string fullName)
        {
            // TypeCache only knows loaded, live assemblies (AppDomain may list unloaded ones).
            foreach (var t in UnityEditor.TypeCache.GetTypesDerivedFrom<UnityEngine.Object>())
                if (t.FullName == fullName) return t;
            foreach (var t in UnityEditor.TypeCache.GetTypesDerivedFrom<object>())
                if (t.FullName == fullName) return t;
            return null;
        }

        public static Component AddByName(GameObject go, string fullTypeName)
        {
            var t = FindType(fullTypeName);
            if (t == null) { Debug.LogWarning("[EditorKit] Type not found: " + fullTypeName); return null; }
            var existing = go.GetComponent(t);
            return existing != null ? existing : go.AddComponent(t);
        }

        /// <summary>Sets a field/property by dotted path, handling nested structs (e.g. "Lens.FieldOfView").</summary>
        public static bool SetMember(object target, string path, object value)
        {
            if (target == null) return false;
            int dot = path.IndexOf('.');
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = target.GetType();
            if (dot < 0) return Assign(target, type, path, value, F);

            string head = path.Substring(0, dot);
            string rest = path.Substring(dot + 1);
            var fi = type.GetField(head, F);
            var pi = fi == null ? type.GetProperty(head, F) : null;
            object child = fi != null ? fi.GetValue(target) : pi != null && pi.CanRead ? pi.GetValue(target) : null;
            if (child == null) { Debug.LogWarning($"[EditorKit] member {type.Name}.{head} not found"); return false; }
            bool ok = SetMember(child, rest, value);
            // write back (structs are copies)
            if (fi != null) fi.SetValue(target, child);
            else if (pi != null && pi.CanWrite) pi.SetValue(target, child);
            return ok;
        }

        static bool Assign(object target, Type type, string name, object value, BindingFlags f)
        {
            var fi = type.GetField(name, f);
            if (fi != null) { fi.SetValue(target, Convert(value, fi.FieldType)); return true; }
            var pi = type.GetProperty(name, f);
            if (pi != null && pi.CanWrite) { pi.SetValue(target, Convert(value, pi.PropertyType)); return true; }
            Debug.LogWarning($"[EditorKit] member {type.Name}.{name} not found");
            return false;
        }

        static object Convert(object value, Type to)
        {
            if (value == null || to.IsInstanceOfType(value)) return value;
            if (to == typeof(LayerMask) && value is int i) return (LayerMask)i;
            if (to.IsEnum && value is int e) return Enum.ToObject(to, e);
            return System.Convert.ChangeType(value, to);
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
        }
    }
}
