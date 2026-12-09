using System;
using Project.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FS.XR
{
    /// <summary>
    /// A physical VR button (phone keys, AED shock, menus, radial items, report / death panels): pressed by either
    /// index fingertip coming from the front face (local +Z), or from afar by pointing the hand ray at it and pulling
    /// the trigger / grip. The cap sinks while touched; haptic tick on press. It never blocks the hands.
    /// Size is in metres on an unscaled transform (the visual cap may be scaled).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class VRPokeButton : MonoBehaviour
    {
        public const float Tolerance = 0.005f;

        [SerializeField] string label;
        [SerializeField] Transform cap;
        [SerializeField] float travel = 0.004f;

        BoxCollider _box;
        XRSimpleInteractable _xr;
        readonly bool[] _front = new bool[2];
        readonly bool[] _down = new bool[2];
        Vector3 _capRest;
        Vector3 _sinkDir = Vector3.back; // in the cap's parent space
        float _sink;

        /// <summary>Hand (or ray) pressed it. The interactor is the pressing hand's bridge proxy (may be null in tests).</summary>
        public event Action<VRPokeButton, IInteractor> Pressed;

        /// <summary>Optional gate (e.g. AED shock only when ready); a disabled button ignores presses.</summary>
        public Func<bool> Enabled;

        /// <summary>Optional: a hand holding this item cannot press (the phone's own holding hand).</summary>
        public XRGrabInteractable IgnoreHolderOf;

        public string Label { get => label; set => label = value; }
        public int Presses { get; private set; }
        public Transform Cap => cap;
        public Vector3 Face => transform.TransformPoint(_box.center + Vector3.forward * _box.size.z * 0.5f);

        public static VRPokeButton Create(Transform parent, string name, string label, Vector3 localPos, Vector2 size, float depth, Color color)
        {
            var go = new GameObject(name);
            int ui = LayerMask.NameToLayer("UI");
            go.layer = ui >= 0 ? ui : parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(size.x, size.y, depth);
            var capGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            capGo.name = "Cap";
            UnityEngine.Object.DestroyImmediate(capGo.GetComponent<Collider>());
            capGo.layer = go.layer;
            capGo.transform.SetParent(go.transform, false);
            capGo.transform.localScale = new Vector3(size.x * 0.92f, size.y * 0.92f, depth);
            var r = capGo.GetComponent<Renderer>();
            r.sharedMaterial = RuntimeMaterials.Lit(color);
            var b = go.AddComponent<VRPokeButton>();
            b.label = label;
            b.cap = capGo.transform;
            b.Init();
            return b;
        }

        void Awake() => Init();

        void Init()
        {
            if (_box != null) return;
            _box = GetComponent<BoxCollider>();
            if (cap != null) _capRest = cap.localPosition;
            _sinkDir = Vector3.back;
            _xr = GetComponent<XRSimpleInteractable>();
            if (_xr == null) _xr = gameObject.AddComponent<XRSimpleInteractable>();
            _xr.activated.AddListener(OnRay);
            _xr.selectEntered.AddListener(OnRaySelect);
        }

        /// <summary>Uses an existing model part as the moving cap (its own cube is removed).</summary>
        public void UseVisual(Transform visual)
        {
            if (cap != null && cap != visual && cap.IsChildOf(transform)) Destroy(cap.gameObject);
            cap = visual;
            _capRest = visual.localPosition;
            _sinkDir = visual.parent != null ? visual.parent.InverseTransformDirection(-transform.forward) : -transform.forward;
        }

        void OnDestroy()
        {
            if (_xr == null) return;
            _xr.activated.RemoveListener(OnRay);
            _xr.selectEntered.RemoveListener(OnRaySelect);
        }

        void OnRay(ActivateEventArgs a) => FromRay(a.interactorObject);
        void OnRaySelect(SelectEnterEventArgs a) => FromRay(a.interactorObject);

        void FromRay(IXRInteractor who)
        {
            // Far presses only: a near grab is handled by the fingertip.
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null && ReferenceEquals(h.GrabInteractor, who) && Vector3.Distance(h.PalmPosition, Face) < 0.25f) return;
            Press(who is IXRSelectInteractor si ? XRInteractableBridge.For(si) : null, null);
        }

        /// <summary>Presses the button (tests, keyboard parity).</summary>
        public void Press(IInteractor who, VRHand hand)
        {
            if (Enabled != null && !Enabled()) return;
            Presses++;
            _sink = 1f;
            if (hand != null) hand.Haptic(0.35f, 0.04f);
            else who?.SendHaptic(0.35f, 0.04f);
            Pressed?.Invoke(this, who);
        }

        void LateUpdate()
        {
            Poke(VRHand.Left, 0);
            Poke(VRHand.Right, 1);
            if (cap != null)
            {
                bool touched = _down[0] || _down[1];
                _sink = Mathf.MoveTowards(_sink, touched ? 1f : 0f, Time.deltaTime * 12f);
                cap.localPosition = _capRest + _sinkDir * travel * _sink;
            }
        }

        void Poke(VRHand h, int i)
        {
            if (h == null || h.IndexTip == null || !h.isActiveAndEnabled)
            {
                _down[i] = false; _front[i] = false;
                return;
            }
            if (IgnoreHolderOf != null && h.Held != null && ReferenceEquals(h.Held, IgnoreHolderOf)) { _down[i] = false; _front[i] = false; return; }
            Vector3 lp = transform.InverseTransformPoint(h.IndexTip.position) - _box.center;
            Vector3 half = _box.size * 0.5f;
            bool inXY = Mathf.Abs(lp.x) <= half.x + Tolerance && Mathf.Abs(lp.y) <= half.y + Tolerance;
            bool touching = inXY && lp.z <= half.z + Tolerance && lp.z >= -half.z - 0.03f;
            if (!_down[i])
            {
                if (touching && _front[i])
                {
                    _down[i] = true;
                    Press(XRInteractableBridge.For(h.GrabInteractor), h);
                }
                _front[i] = inXY ? lp.z > half.z + Tolerance : lp.z > -half.z; // must come from the front face
                if (!inXY && lp.z > 0f) _front[i] = true;
            }
            else if (!inXY || lp.z > half.z + 0.012f)
            {
                _down[i] = false;
                _front[i] = lp.z > half.z;
            }
        }
    }
}
