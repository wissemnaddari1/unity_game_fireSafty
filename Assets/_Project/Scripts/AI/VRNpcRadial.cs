using System.Collections.Generic;
using Project.Core;
using Project.FS.XR;
using TMPro;
using UnityEngine;

namespace Project.AI
{
    /// <summary>
    /// VR talk menu for colleagues: point a hand ray at a colleague (or stand within 1.5 m, facing them) and a small radial appears
    /// beside their head, facing you — "Suivez-moi" (= desktop E / trigger) and "Sortie !" (= desktop Q / A-X).
    /// Press an item with the ray (trigger) or the index fingertip. Same NpcInteraction path, logs and haptics.
    /// </summary>
    public sealed class VRNpcRadial : MonoBehaviour
    {
        public const float ShowAfter = 0.25f, HideAfter = 2.5f, NearRange = 1.5f;

        static VRNpcRadial s_Instance;
        public static VRNpcRadial Instance => s_Instance;

        readonly List<NpcInteraction> _npcs = new List<NpcInteraction>(32);
        float _refresh;
        NpcInteraction _target, _candidate;
        float _candidateT, _lastSeen;
        Transform _panel;
        VRPokeButton _follow, _exit;
        TextMeshPro _title;

        public NpcInteraction Target => _target;
        public bool Visible => _panel != null && _panel.gameObject.activeSelf;
        public VRPokeButton FollowButton => _follow;
        public VRPokeButton ExitButton => _exit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook()
        {
            VRRigSetup.LevelPrepared -= Ensure;
            VRRigSetup.LevelPrepared += Ensure;
        }

        public static void Ensure()
        {
            if (s_Instance != null) return;
            new GameObject("VR_NpcRadial").AddComponent<VRNpcRadial>();
        }

        void Awake()
        {
            s_Instance = this;
            _panel = new GameObject("Panel").transform;
            _panel.SetParent(transform, false);
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "Back";
            Object.DestroyImmediate(back.GetComponent<Collider>());
            back.transform.SetParent(_panel, false);
            back.transform.localPosition = new Vector3(0f, 0f, -0.004f);
            back.transform.localScale = new Vector3(0.34f, 0.16f, 1f);
            back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            back.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Glow(new Color(0.03f, 0.05f, 0.08f));
            _title = Text(_panel, "Title", new Vector3(0f, 0.055f, 0.002f), 0.32f, 0.04f, 0.28f);
            _follow = VRPokeButton.Create(_panel, "Npc_Follow", "Suivez-moi", new Vector3(-0.08f, -0.02f, 0f), new Vector2(0.14f, 0.07f), 0.01f, new Color(0.1f, 0.55f, 0.25f));
            Text(_follow.transform, "Label", new Vector3(0f, 0f, 0.0065f), 0.13f, 0.06f, 0.3f).text = "Suivez-moi";
            _follow.Pressed += (_, who) => Act(who, true);
            _exit = VRPokeButton.Create(_panel, "Npc_Exit", "Sortie", new Vector3(0.08f, -0.02f, 0f), new Vector2(0.14f, 0.07f), 0.01f, new Color(0.75f, 0.45f, 0.05f));
            Text(_exit.transform, "Label", new Vector3(0f, 0f, 0.0065f), 0.13f, 0.06f, 0.3f).text = "Sortie !";
            _exit.Pressed += (_, who) => Act(who, false);
            _panel.gameObject.SetActive(false);
        }

        void OnDestroy() { if (s_Instance == this) s_Instance = null; }

        static TextMeshPro Text(Transform parent, string name, Vector3 local, float w, float h, float size)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            t.rectTransform.sizeDelta = new Vector2(w, h);
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.color = Color.white;
            return t;
        }

        void Act(IInteractor who, bool follow)
        {
            if (_target == null) return;
            if (follow) { _target.UseStarted(who); _target.UseEnded(who); }
            else _target.Secondary(who);
            _lastSeen = Time.time - HideAfter + 0.6f; // fades shortly after the order
        }

        NpcInteraction Pick()
        {
            var head = PlayerLocator.Head;
            NpcInteraction best = null; float bd = float.MaxValue;
            foreach (var n in _npcs)
            {
                if (n == null || !n.isActiveAndEnabled) continue;
                if (n.IsHovered && n.HoverInteractor != null && n.HoverInteractor.Kind == InteractorKind.XRController) return n;
                if (head == null || !n.CanInteract(null)) continue;
                // Reach is measured on the floor plan (head height vs. the colleague's feet must not count).
                Vector3 to = n.transform.position - head.position; to.y = 0f;
                float d = to.sqrMagnitude;
                if (d < NearRange * NearRange && d < bd)
                {
                    Vector3 f = head.forward; f.y = 0f;
                    if (Vector3.Angle(to, f) < 35f) { bd = d; best = n; }
                }
            }
            return best;
        }

        void Update()
        {
            if (!PlayerLocator.IsVR) { if (Visible) _panel.gameObject.SetActive(false); return; }
            if ((_refresh -= Time.deltaTime) <= 0f)
            {
                _refresh = 2f;
                _npcs.Clear();
                _npcs.AddRange(FindObjectsByType<NpcInteraction>());
            }
            var seen = Pick();
            if (seen != null && seen == _candidate) _candidateT += Time.deltaTime;
            else { _candidate = seen; _candidateT = 0f; }
            if (_candidate != null && _candidateT >= ShowAfter) { _target = _candidate; _lastSeen = Time.time; }
            // Walked away (and not pointing at them): drop the colleague at once instead of after the linger time.
            if (_target != null && !(_target.IsHovered && _target.HoverInteractor != null && _target.HoverInteractor.Kind == InteractorKind.XRController)
                && PlayerLocator.Head != null)
            {
                Vector3 away = _target.transform.position - PlayerLocator.Head.position; away.y = 0f;
                if (away.sqrMagnitude > (NearRange * 1.6f) * (NearRange * 1.6f)) _target = null;
            }
            // Keep it while a hand reaches toward it.
            if (_target != null && Visible)
                foreach (var h in new[] { VRHand.Left, VRHand.Right })
                    if (h != null && (h.IndexTip.position - _panel.position).sqrMagnitude < 0.3f * 0.3f) _lastSeen = Time.time;
            bool show = _target != null && Time.time - _lastSeen < HideAfter && _target.CanInteract(null);
            if (show != Visible) _panel.gameObject.SetActive(show);
            if (!show) return;
            Place();
        }

        void Place()
        {
            var head = PlayerLocator.Head;
            var anim = _target.GetComponentInChildren<Animator>();
            Transform hb = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            Vector3 npcHead = hb != null ? hb.position : _target.transform.position + Vector3.up * 1.6f;
            Vector3 toPlayer = head.position - npcHead; toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 1e-4f) toPlayer = -head.forward;
            toPlayer.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
            Vector3 pos = npcHead + toPlayer * 0.6f + side * 0.25f + Vector3.up * 0.05f; // clear of the colleague, within reach
            pos.y = Mathf.Clamp(pos.y, head.position.y - 0.45f, head.position.y + 0.1f);
            Vector3 face = head.position - pos;
            _panel.SetPositionAndRotation(pos, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : toPlayer, Vector3.up));
            _title.text = _target.DisplayName;
        }
    }
}
