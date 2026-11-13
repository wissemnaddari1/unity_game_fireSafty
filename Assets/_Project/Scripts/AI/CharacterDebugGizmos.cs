using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Project.AI
{
    /// <summary>
    /// Debug arrows that render in the game camera (so they show in screenshots), toggled with F10:
    /// blue = visual forward of each humanoid (from its shoulder line), green = movement direction,
    /// orange = forward of each seat anchor. Edit-mode captures call <see cref="DrawNow"/>.
    /// </summary>
    public sealed class CharacterDebugGizmos : MonoBehaviour
    {
        public static readonly Color Visual = new Color(0.15f, 0.45f, 1f);
        public static readonly Color Movement = new Color(0.1f, 0.85f, 0.2f);
        public static readonly Color SeatForward = new Color(1f, 0.55f, 0.05f);

        public static bool Enabled { get; set; }

        static Material s_Mat;
        GameObject _root;
        readonly Dictionary<Animator, Vector3> _lastPos = new Dictionary<Animator, Vector3>();
        readonly List<Animator> _anims = new List<Animator>();
        float _rescan;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f10Key.wasPressedThisFrame) Enabled = !Enabled;
            if (!Enabled) { if (_root != null) { Destroy(_root); _root = null; } return; }
            if (_root != null) Destroy(_root);
            if ((_rescan -= Time.deltaTime) <= 0f)
            {
                _rescan = 1f;
                _anims.Clear();
                foreach (var a in FindObjectsByType<Animator>()) if (a.isHuman) _anims.Add(a);
            }
            _root = new GameObject("~DebugGizmos");
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            foreach (var a in _anims)
            {
                if (a == null || !a.isActiveAndEnabled) continue;
                Vector3 p = a.transform.position;
                Vector3 move = Vector3.zero;
                var agent = a.GetComponent<NavMeshAgent>();
                if (agent != null && agent.enabled) move = agent.velocity;
                else if (_lastPos.TryGetValue(a, out var last)) move = (p - last) / dt;
                _lastPos[a] = p;
                AddCharacter(_root.transform, a, move);
            }
            AddSeats(_root.transform);
        }

        void OnDisable() { if (_root != null) Destroy(_root); }

        /// <summary>Build the arrows once for the current poses (edit-mode captures). Returns the root to destroy.</summary>
        public static GameObject DrawNow(IDictionary<Animator, Vector3> movement = null)
        {
            var root = new GameObject("~DebugGizmos");
            foreach (var a in FindObjectsByType<Animator>())
            {
                if (!a.isHuman) continue;
                Vector3 move = Vector3.zero;
                if (movement != null) movement.TryGetValue(a, out move);
                AddCharacter(root.transform, a, move);
            }
            AddSeats(root.transform);
            return root;
        }

        static void AddCharacter(Transform root, Animator a, Vector3 move)
        {
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (l == null || r == null) return;
            Vector3 f = Vector3.Cross(r.position - l.position, Vector3.up); f.y = 0f;
            Vector3 chest = (l.position + r.position) * 0.5f;
            Arrow(root, chest + Vector3.up * 0.15f, f.normalized, 0.8f, Visual);
            move.y = 0f;
            if (move.sqrMagnitude > 0.01f) Arrow(root, new Vector3(a.transform.position.x, chest.y - 0.25f, a.transform.position.z), move.normalized, 0.8f, Movement);
        }

        static void AddSeats(Transform root)
        {
            foreach (var s in FindObjectsByType<SeatAnchor>())
                Arrow(root, s.transform.position + Vector3.up * 0.03f, s.transform.forward, 0.5f, SeatForward);
        }

        public static void Arrow(Transform parent, Vector3 from, Vector3 dir, float length, Color c)
        {
            if (dir.sqrMagnitude < 1e-6f) return;
            if (s_Mat == null) s_Mat = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
            var go = new GameObject("Arrow");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = s_Mat;
            lr.startColor = lr.endColor = c;
            lr.widthMultiplier = 0.03f;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Vector3 tip = from + dir * length;
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized * 0.07f;
            lr.positionCount = 5;
            lr.SetPositions(new[] { from, tip, tip - dir * 0.14f + side, tip, tip - dir * 0.14f - side });
        }
    }
}
