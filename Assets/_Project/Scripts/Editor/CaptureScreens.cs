using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Capture Screens: opens every scene in Build Settings and renders each
    /// "CapturePoint_*" transform to Screenshots/&lt;scene&gt;_&lt;point&gt;.png (1600x900, URP post).
    /// Needs a graphics device: run batch mode WITHOUT -nographics.
    /// </summary>
    public static class CaptureScreens
    {
        const int Width = 1600, Height = 900;

        [MenuItem("Tools/Capture Screens", priority = 40)]
        public static void CaptureAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Screenshots");
            Directory.CreateDirectory(dir);
            int count = 0;
            bool asyncWas = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false; // no placeholder/half-compiled shaders in captures
            try
            {
                count = CaptureBuildScenes(dir);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncWas;
            }
            Debug.Log($"[CaptureScreens] {count} screenshots written to {dir}");
        }

        static int CaptureBuildScenes(string dir)
        {
            int count = 0;
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (!s.enabled || !File.Exists(s.path)) continue;
                // Optional filter (iteration): CAPTURE_SCENE=FireBuilding captures only matching scenes.
                string only = System.Environment.GetEnvironmentVariable("CAPTURE_SCENE");
                if (!string.IsNullOrEmpty(only) && !s.path.Contains(only)) continue;
                var scene = EditorSceneManager.OpenScene(s.path, OpenSceneMode.Single);
                // Edit mode does not simulate particles: pre-warm fire/smoke so captures show them.
                foreach (var ps in Object.FindObjectsByType<ParticleSystem>())
                {
                    if (ps.main.playOnAwake && ps.emission.enabled && ps.emission.rateOverTimeMultiplier > 0f)
                        ps.Simulate(3f, false, true, true);
                }
                bool posed = PoseCharacters();
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (!t.name.StartsWith("CapturePoint_")) continue;
                        string file = Path.Combine(dir, scene.name + "_" + t.name.Substring("CapturePoint_".Length) + ".png");
                        Render(t, file);
                        count++;
                    }
                }
            }
            return count;
        }

        /// <summary>
        /// Edit mode does not run Animators: sample each character's current clip (NPC work action:
        /// sitting, talking, phone...; idle otherwise) so captures show real poses, not the bind pose.
        /// </summary>
        static bool PoseCharacters()
        {
            var anims = Object.FindObjectsByType<Animator>();
            bool any = false;
            foreach (var a in anims)
            {
                var ac = a.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
                if (ac == null || !a.isHuman) continue;
                string state = "Locomotion";
                var npc = a.GetComponent<Project.AI.NpcAgent>();
                if (npc != null)
                {
                    var so = new SerializedObject(npc);
                    int pers = so.FindProperty("personality").enumValueIndex;
                    int act = so.FindProperty("workAction").intValue;
                    state = pers == (int)Project.AI.NpcPersonality.Victim ? "LieDown" : ((Project.AI.CharAction)act).ToString();
                }
                AnimationClip clip = null;
                foreach (var st in ac.layers[0].stateMachine.states)
                {
                    if (st.state.name != state) continue;
                    clip = st.state.motion as AnimationClip;
                    if (clip == null && st.state.motion is UnityEditor.Animations.BlendTree bt && bt.children.Length > 0) clip = bt.children[0].motion as AnimationClip;
                }
                if (clip == null) continue;
                float t = state == "LieDown" ? clip.length : (Mathf.Abs(a.name.GetHashCode() + a.transform.position.GetHashCode()) % 97) / 97f * clip.length;
                // Direct humanoid sampling (proven to retarget in edit mode; Animator.Update is culled without a view).
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                clip.SampleAnimation(a.gameObject, t);
                Debug.Log($"[CaptureScreens] posed {a.name} with {clip.name} @ {t:0.00}s");
                any = true;
            }
            return any;
        }

        static void Render(Transform point, string file)
        {
            var go = new GameObject("~CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetPositionAndRotation(point.position, point.rotation);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 400f;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true; // soft particles (smoke)
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            cam.Render(); // warm-up: probes, shadows, post history
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
