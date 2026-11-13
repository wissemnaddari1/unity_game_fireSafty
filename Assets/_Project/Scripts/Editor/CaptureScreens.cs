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
                if (scene.name == "FireBuilding") count += CloseUps(dir);
            }
            return count;
        }

        /// <summary>
        /// Edit mode does not tick Animators: drive each humanoid's real Animator (same controller, clip import and
        /// root orientation as in play) to its work pose: seated people on their seat anchor (pelvis settled on the
        /// seat), victims lying, others idle / talking. Feet/hand IK only runs in play (PlayMode close-ups).
        /// </summary>
        static bool PoseCharacters()
        {
            bool any = false;
            foreach (var a in Object.FindObjectsByType<Animator>())
            {
                if (!a.isHuman || a.runtimeAnimatorController == null) continue;
                int action = 0;
                Project.AI.SeatAnchor seat = null;
                var npc = a.GetComponent<Project.AI.NpcAgent>();
                if (npc != null)
                {
                    var so = new SerializedObject(npc);
                    int pers = so.FindProperty("personality").enumValueIndex;
                    action = pers == (int)Project.AI.NpcPersonality.Victim ? (int)Project.AI.CharAction.LieDown : so.FindProperty("workAction").intValue;
                    seat = action == (int)Project.AI.CharAction.Sit ? npc.Seat : null;
                }
                float phase = (Mathf.Abs(a.name.GetHashCode()) % 97) / 97f;
                Pose(a, action, seat, 0f, phase);
                Debug.Log($"[CaptureScreens] posed {a.name} action {(Project.AI.CharAction)action}{(seat != null ? " on seat" : "")}");
                any = true;
            }
            return any;
        }

        /// <summary>Animator-driven pose (edit mode). speed &gt; 0 = locomotion blend; seat = pelvis on the seat.</summary>
        public static void Pose(Animator a, int action, Project.AI.SeatAnchor seat, float speed, float phaseSeconds, bool rebind = true)
        {
            var legL = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var legR = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            System.Func<Vector3> pelvisPoint = () => (legL.position + legR.position) * 0.5f;
            float pelvis = 0f;
            if (seat != null && legL != null) pelvis = Project.AI.Seating.PelvisOffsetFor(pelvisPoint().y - a.transform.position.y);
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (rebind) { a.Rebind(); a.Update(0f); }
            a.SetInteger("Action", action);
            a.SetInteger("Stance", 0);
            a.SetFloat("Speed", speed);
            for (int i = 0; i < 12; i++) a.Update(0.1f);
            if (phaseSeconds > 0f) a.Update(phaseSeconds);
            if (action == (int)Project.AI.CharAction.LieDown) { a.Play("LieDown", 0, 1f); a.Update(0f); }
            if (seat != null && legL != null)
            {
                Vector3 f = seat.transform.forward; f.y = 0f;
                a.transform.rotation = Quaternion.LookRotation(f.normalized);
                for (int k = 0; k < 4; k++)
                {
                    a.transform.position += seat.transform.position + Vector3.up * pelvis - pelvisPoint();
                    a.Update(0f);
                }
            }
        }

        /// <summary>FireBuilding close-ups: a seated colleague from the side (with and without the debug arrows) and
        /// a colleague walking, seen from the side at t = 0, 1 and 2 s (moving in the facing direction).</summary>
        static int CloseUps(string dir)
        {
            int count = 0;
            Project.AI.NpcAgent seated = null;
            foreach (var n in Object.FindObjectsByType<Project.AI.NpcAgent>())
                if (n.Seat != null && n.Seat.Desk != null) { seated = n; break; }
            var cam = new GameObject("~CloseupPoint").transform;
            try
            {
                if (seated != null)
                {
                    var seat = seated.Seat.transform;
                    Vector3 side = Vector3.Cross(Vector3.up, seat.forward);
                    Vector3 target = seat.position + Vector3.up * 0.25f + seat.forward * 0.25f;
                    cam.position = target + side * 2.2f + Vector3.up * 0.45f;
                    cam.LookAt(target);
                    Render(cam, Path.Combine(dir, "FireBuilding_Closeup_Seated.png")); count++;
                    var giz = Project.AI.CharacterDebugGizmos.DrawNow();
                    Render(cam, Path.Combine(dir, "FireBuilding_Closeup_Seated_Gizmos.png")); count++;
                    Object.DestroyImmediate(giz);
                }
                var prefab = CharacterBuilder.NpcPrefab("Man_Suit");
                var spawn = GameObject.Find("Spawn_Outside");
                if (prefab != null && spawn != null)
                {
                    Vector3 start = spawn.transform.position, walk = Vector3.zero;
                    for (int k = 0; k < 16 && walk == Vector3.zero; k++)
                    {
                        var d = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
                        if (!UnityEngine.AI.NavMesh.Raycast(start, start + d * 4f, out _, UnityEngine.AI.NavMesh.AllAreas)) walk = d;
                    }
                    if (walk == Vector3.zero) walk = Vector3.right;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    var a = go.GetComponent<Animator>();
                    Vector3 side = Vector3.Cross(Vector3.up, walk);
                    Vector3 mid = start + walk * 1.35f + Vector3.up * 0.9f;
                    cam.position = mid + side * 5f + Vector3.up * 0.2f;
                    cam.LookAt(mid);
                    a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    a.Rebind(); a.Update(0f);
                    for (int t = 0; t <= 2; t++)
                    {
                        go.transform.SetPositionAndRotation(start + walk * (1.35f * t), Quaternion.LookRotation(walk));
                        Pose(a, 0, null, 1.35f, 0f, false);
                        var giz = Project.AI.CharacterDebugGizmos.DrawNow(new System.Collections.Generic.Dictionary<Animator, Vector3> { { a, walk * 1.35f } });
                        Render(cam, Path.Combine(dir, "FireBuilding_Closeup_Walk_t" + t + ".png")); count++;
                        Object.DestroyImmediate(giz);
                    }
                    Object.DestroyImmediate(go);
                }
                // Office overview with the debug arrows on.
                var office = GameObject.Find("CapturePoint_Office_3");
                if (office != null)
                {
                    var giz = Project.AI.CharacterDebugGizmos.DrawNow();
                    Render(office.transform, Path.Combine(dir, "FireBuilding_Office_3_Gizmos.png")); count++;
                    Object.DestroyImmediate(giz);
                }
            }
            finally { Object.DestroyImmediate(cam.gameObject); }
            return count;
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
