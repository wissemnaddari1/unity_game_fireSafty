using Project.Core;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Handedness = Project.Core.Handedness;

namespace Project.FirstAid
{
    /// <summary>
    /// VR first aid with the hands (no menu needed), on every victim; every gesture calls the same Victim actions as the
    /// desktop keys, so steps, logs and the report are identical:
    /// <list type="bullet">
    /// <item>Check response: a hand gripping a shoulder (tap / shake) for 0.4 s.</item>
    /// <item>Check breathing: lean the head over the face (≤ 35 cm) for 1 s — look, listen, feel.</item>
    /// <item>Open airway: one hand on the forehead and the other at the chin for 0.5 s.</item>
    /// <item>Recovery position (PLS): one hand grips the far shoulder, the other the hip / knee, then pull the body
    /// toward you (≥ 15 cm).</item>
    /// <item>CPR: both palms stacked on the chest starts it; each real push down (≥ 4 cm) and back up = one compression
    /// (rate shown by the HUD, target 100-120 / min).</item>
    /// <item>Pulse: the index fingertip on the wrist or neck for 2 s reads the pulse.</item>
    /// <item>Drag to safety: both hands grip the shoulders / armpits for 0.3 s, then walk backward — the body follows
    /// the hands along the floor (never through walls) until a hand lets go.</item>
    /// <item>Items released on the victim: dressing / cling film = cover the burn, survival blanket = keep warm, ice =
    /// apply ice (trap), drink / bottle = give a drink (trap); the defibrillator pads: <see cref="VRAedHands"/>.</item>
    /// </list>
    /// Actions without a natural gesture (assess the burn, reassure, the remaining traps) use B / Y + A / X on the
    /// victim, exactly like E + Q on desktop.
    /// </summary>
    [RequireComponent(typeof(Victim))]
    public sealed class VictimVRGestures : MonoBehaviour
    {
        public const float CompressionDepth = 0.04f;

        Victim _victim;
        Animator _anim;
        Transform _head, _chest, _shoulderL, _shoulderR, _hips, _kneeL, _kneeR, _wristL, _wristR, _neck;
        float _shoulderT, _breathT, _airwayT, _pulseT, _chestT;
        bool _plsArmed;
        Vector3 _plsStart;
        bool _down;
        float _dragT;
        bool _dragging;
        Vector3 _dragHands0, _dragBody0, _dragFrom;
        public bool Dragging => _dragging;
        public float DraggedDistance { get; private set; }
        float _topY = float.NegativeInfinity, _bottomY = float.PositiveInfinity;

        public static event System.Action<Victim, string> Message;

        void Awake()
        {
            _victim = GetComponent<Victim>();
            // The victim volume is a child of the colleague; the humanoid Animator sits under the colleague's model.
            var root = transform.parent != null ? transform.parent : transform;
            _anim = root.GetComponentInChildren<Animator>();
        }

        void OnEnable() { VRRigSetup.Released += OnItemReleased; }
        void OnDisable() { VRRigSetup.Released -= OnItemReleased; }

        Transform Bone(HumanBodyBones b) => _anim != null && _anim.isHuman ? _anim.GetBoneTransform(b) : null;

        void Resolve()
        {
            if (_chest != null) return;
            _head = Bone(HumanBodyBones.Head) ?? transform;
            _neck = Bone(HumanBodyBones.Neck) ?? _head;
            _chest = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest) ?? transform;
            _shoulderL = Bone(HumanBodyBones.LeftUpperArm) ?? _chest;
            _shoulderR = Bone(HumanBodyBones.RightUpperArm) ?? _chest;
            _hips = Bone(HumanBodyBones.Hips) ?? transform;
            _kneeL = Bone(HumanBodyBones.LeftLowerLeg) ?? _hips;
            _kneeR = Bone(HumanBodyBones.RightLowerLeg) ?? _hips;
            _wristL = Bone(HumanBodyBones.LeftHand) ?? _hips;
            _wristR = Bone(HumanBodyBones.RightHand) ?? _hips;
        }

        static bool Near(VRHand h, Transform t, float r) => h != null && t != null && (h.PalmPosition - t.position).sqrMagnitude <= r * r;
        /// <summary>Hand closed on the body (holding nothing else; gripping the victim itself counts).</summary>
        bool Gripping(VRHand h) => h != null && h.Grip > 0.5f && (h.Held == null || h.Held.transform.IsChildOf(Root));

        void Update()
        {
            if (!PlayerLocator.IsVR || _victim == null) return;
            var l = VRHand.Left; var r = VRHand.Right;
            if (l == null || r == null) return;
            Resolve();
            float dt = Time.deltaTime;
            var head = PlayerLocator.Head;

            // Check response: grip a shoulder.
            bool shoulder = (Gripping(l) && (Near(l, _shoulderL, 0.15f) || Near(l, _shoulderR, 0.15f))) ||
                            (Gripping(r) && (Near(r, _shoulderL, 0.15f) || Near(r, _shoulderR, 0.15f)));
            if (Tick(ref _shoulderT, shoulder && !_victim.ResponseChecked, 0.4f, dt)) _victim.Perform(FirstAidAction.CheckResponse);

            // Check breathing: head over the face.
            bool lean = head != null && _head != null && (head.position - _head.position).sqrMagnitude < 0.35f * 0.35f;
            if (Tick(ref _breathT, lean && _victim.Available(FirstAidAction.CheckBreathing), 1f, dt)) _victim.Perform(FirstAidAction.CheckBreathing);

            // Open airway: forehead + chin.
            bool airway = (Near(l, _head, 0.13f) && Near(r, _neck, 0.14f)) || (Near(r, _head, 0.13f) && Near(l, _neck, 0.14f));
            if (Tick(ref _airwayT, airway && !_victim.AirwayOpen, 0.5f, dt)) _victim.Perform(FirstAidAction.OpenAirway);

            // Pulse: fingertip on a wrist or the neck.
            bool pulse = Tip(l, _wristL, _wristR, _neck) || Tip(r, _wristL, _wristR, _neck);
            if (Tick(ref _pulseT, pulse, 2f, dt))
            {
                string text = "Pouls : " + Mathf.RoundToInt(_victim.Vitals.HeartRate) + " /min";
                Message?.Invoke(_victim, text);
                DecisionLog.Shared.Add("FA_PULSE", _victim.displayName + " " + text, DecisionSeverity.Info, "VR");
            }

            Drag(l, r, dt);
            if (_dragging) return;
            Recovery(l, r);
            Cpr(l, r, dt);
        }

        static bool Tip(VRHand h, params Transform[] spots)
        {
            if (h == null || h.IndexTip == null || h.Held != null) return false;
            foreach (var s in spots) if (s != null && (h.IndexTip.position - s.position).sqrMagnitude < 0.05f * 0.05f) return true;
            return false;
        }

        /// <summary>Accumulates while <paramref name="on"/>; true once, when <paramref name="need"/> seconds are reached.</summary>
        static bool Tick(ref float t, bool on, float need, float dt)
        {
            if (!on) { t = 0f; return false; }
            float before = t;
            t += dt;
            return before < need && t >= need;
        }

        Transform Root => transform.parent != null ? transform.parent : transform;

        void Drag(VRHand l, VRHand r, float dt)
        {
            bool both = Gripping(l) && Gripping(r) &&
                        (Near(l, _shoulderL, 0.2f) || Near(l, _shoulderR, 0.2f)) && (Near(r, _shoulderL, 0.2f) || Near(r, _shoulderR, 0.2f));
            if (!_dragging)
            {
                if (Tick(ref _dragT, both, 0.3f, dt))
                {
                    _dragging = true;
                    _dragHands0 = (l.PalmPosition + r.PalmPosition) * 0.5f;
                    _dragBody0 = Root.position;
                    _dragFrom = Root.position;
                }
                return;
            }
            if (!Gripping(l) || !Gripping(r))
            {
                _dragging = false; _dragT = 0f;
                float moved = Vector3.Distance(Root.position, _dragFrom);
                DraggedDistance += moved;
                if (moved > 0.5f) DecisionLog.Shared.Add("FA_VICTIM_MOVED", _victim.displayName + " " + moved.ToString("0.0") + " m", DecisionSeverity.Info, "VR");
                return;
            }
            Vector3 hands = (l.PalmPosition + r.PalmPosition) * 0.5f;
            Vector3 delta = hands - _dragHands0; delta.y = 0f;
            Vector3 target = _dragBody0 + delta;
            Vector3 step = target - Root.position; step.y = 0f;
            if (step.sqrMagnitude < 1e-6f) return;
            // Never through walls: a low sphere sweep at knee height ahead of the body.
            Vector3 from = Root.position + Vector3.up * 0.25f;
            if (Physics.SphereCast(from, 0.15f, step.normalized, out var hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore) &&
                !hit.collider.transform.IsChildOf(Root) && hit.collider.attachedRigidbody == null && hit.collider.GetComponentInParent<VRHand>() == null &&
                hit.collider.GetComponent<CharacterController>() == null)
            {
                step = step.normalized * Mathf.Max(0f, hit.distance - 0.02f);
            }
            Vector3 p = Root.position + step;
            var agent = Root.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(p);
            else Root.position = p;
        }

        void Recovery(VRHand l, VRHand r)
        {
            bool sh(VRHand h) => Gripping(h) && (Near(h, _shoulderL, 0.18f) || Near(h, _shoulderR, 0.18f));
            bool hip(VRHand h) => Gripping(h) && (Near(h, _hips, 0.2f) || Near(h, _kneeL, 0.2f) || Near(h, _kneeR, 0.2f));
            if (_victim.InRecoveryPosition) { _plsArmed = false; return; }
            Vector3 mid = (l.PalmPosition + r.PalmPosition) * 0.5f;
            if (!_plsArmed)
            {
                // Arm on shoulder + hip grips; then the pull only needs both hands to keep their grip (the body only
                // turns once the pull is done, so the hands necessarily leave the bones while pulling).
                bool hold = (sh(l) && hip(r)) || (sh(r) && hip(l));
                if (hold) { _plsArmed = true; _plsStart = mid; }
                return;
            }
            if (!Gripping(l) || !Gripping(r)) { _plsArmed = false; return; }
            var head = PlayerLocator.Head;
            Vector3 toPlayer = head != null ? head.position - _plsStart : -transform.forward;
            toPlayer.y = 0f;
            if (Vector3.Dot(mid - _plsStart, toPlayer.normalized) >= 0.15f)
            {
                _plsArmed = false;
                _victim.Perform(FirstAidAction.RecoveryPosition);
            }
        }

        void Cpr(VRHand l, VRHand r, float dt)
        {
            bool stacked = l.Held == null && r.Held == null && Near(l, _chest, 0.16f) && Near(r, _chest, 0.16f) &&
                           (l.PalmPosition - r.PalmPosition).sqrMagnitude < 0.12f * 0.12f;
            if (!stacked) { _chestT = 0f; _topY = float.NegativeInfinity; _bottomY = float.PositiveInfinity; _down = false; return; }
            if (!_victim.CprActive)
            {
                if (Tick(ref _chestT, _victim.Available(FirstAidAction.CPR), 0.3f, dt)) _victim.Perform(FirstAidAction.CPR);
                return;
            }
            float y = (l.PalmPosition.y + r.PalmPosition.y) * 0.5f;
            if (!_down)
            {
                _topY = Mathf.Max(_topY, y);
                if (_topY - y >= CompressionDepth) { _down = true; _bottomY = y; _victim.Compress(); }
            }
            else
            {
                _bottomY = Mathf.Min(_bottomY, y);
                if (y - _bottomY >= CompressionDepth * 0.75f) { _down = false; _topY = y; }
            }
        }

        // ------------------------------------------------------------------ items laid on the victim

        void OnItemReleased(XRGrabInteractable item)
        {
            if (item == null || _victim == null) return;
            Resolve();
            if ((item.transform.position - _chest.position).sqrMagnitude > 0.45f * 0.45f) return;
            string n = item.name.ToLowerInvariant();
            if (n.Contains("dressing") || n.Contains("compress") || n.Contains("pansement") || n.Contains("cling") || n.Contains("bandage")) _victim.Perform(FirstAidAction.CoverBurn);
            else if (n.Contains("survival") || n.Contains("survie") || n.Contains("foil")) _victim.Perform(FirstAidAction.KeepWarm);
            else if (n.Contains("ice") || n.Contains("glace")) _victim.Perform(FirstAidAction.ApplyIce);
            else if (n.Contains("bottle") || n.Contains("bouteille") || n.Contains("drink")) _victim.Perform(FirstAidAction.GiveDrink);
        }
    }
}
