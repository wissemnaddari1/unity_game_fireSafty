using Project.Core;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.FirstAid
{
    /// <summary>
    /// VR defibrillator by hand: lift the lid (or A / X), press ON, peel the two pads off the face and lay each one on
    /// the victim's bare chest where its drawing shows — under the right collarbone and on the left side below the
    /// armpit (swapped pads work but are logged), then press the flashing orange button when the AED asks — hands off
    /// the victim (touching during the shock is logged). Same AED voice, logs and report as the desktop actions.
    /// </summary>
    [RequireComponent(typeof(AedUnit))]
    public sealed class VRAedHands : MonoBehaviour
    {
        public const float SiteTolerance = 0.12f;
        public const float SnapRange = 0.35f;

        AedUnit _aed;
        VRPokeButton _on, _shock;
        readonly AedPad[] _pads = new AedPad[2];
        Renderer _padA, _padB;
        Victim _attachedTo;

        public VRPokeButton OnButton => _on;
        public VRPokeButton ShockButton => _shock;
        public AedPad Pad(int i) => _pads[i];

        public sealed class AedPad
        {
            public XRGrabInteractable grab;
            public int site;      // the site drawn on it: 0 = right under the collarbone, 1 = left side
            public int placedOn = -1;
            public Vector3 releasedAt;
            public Victim victim;
        }

        void Awake() => _aed = GetComponent<AedUnit>();

        void OnEnable() => VRRigSetup.Released += OnReleased;
        void OnDisable() => VRRigSetup.Released -= OnReleased;

        void Start()
        {
            var onT = transform.Find("OnButton");
            var shockT = transform.Find("ShockButton");
            var t = transform.Find("PadA"); if (t != null) _padA = t.GetComponent<Renderer>();
            t = transform.Find("PadB"); if (t != null) _padB = t.GetComponent<Renderer>();
            _on = Button("VR_OnButton", "Marche / ON", onT != null ? onT.localPosition : new Vector3(-0.08f, 0.125f, 0.06f), 0.034f, onT);
            _on.Enabled = () => _aed.IsOpen;
            _on.Pressed += (_, who) => _aed.PowerOn(who);
            _shock = Button("VR_ShockButton", "CHOC", shockT != null ? shockT.localPosition : new Vector3(0.07f, 0.125f, 0.02f), 0.05f, shockT);
            _shock.Enabled = () => _aed.IsOpen && _aed.ShockReady;
            _shock.Pressed += (_, who) => Shock(who);
            VRRigSetup.AddLidHandle(_aed);
        }

        VRPokeButton Button(string name, string label, Vector3 local, float size, Transform visual)
        {
            var b = VRPokeButton.Create(transform, name, label, local + Vector3.up * 0.002f, new Vector2(size, size), 0.008f, Color.white);
            b.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); // front face = top of the AED
            if (visual != null) b.UseVisual(visual);
            return b;
        }

        void Update()
        {
            if (_aed.IsOpen && _pads[0] == null) SpawnPads();
        }

        // ------------------------------------------------------------------ pads

        void SpawnPads()
        {
            _pads[0] = MakePad(_padA, 0, "AED_Pad_RightChest", "Sous la clavicule droite");
            _pads[1] = MakePad(_padB, 1, "AED_Pad_LeftSide", "Côté gauche, sous l'aisselle");
        }

        AedPad MakePad(Renderer face, int site, string name, string drawing)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) go.layer = layer;
            Transform at = face != null ? face.transform : transform;
            go.transform.SetPositionAndRotation(at.position + Vector3.up * 0.004f, at.rotation);
            go.transform.localScale = new Vector3(0.08f, 0.006f, 0.05f);
            go.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Lit(new Color(0.95f, 0.95f, 0.95f));
            if (face != null) face.enabled = false;
            var label = new GameObject("Drawing");
            label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            label.transform.localScale = new Vector3(1f / 0.08f, 1f / 0.05f, 1f) * 0.01f;
            var tmp = label.AddComponent<TextMeshPro>();
            tmp.rectTransform.sizeDelta = new Vector2(7f, 4f);
            tmp.fontSize = 6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.8f, 0.1f, 0.1f);
            tmp.text = (site == 0 ? "♥ 1" : "♥ 2") + "\n<size=60%>" + drawing + "</size>";
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
            rb.constraints = RigidbodyConstraints.FreezeAll; // stuck on the AED face until peeled off
            foreach (var ac in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(go.GetComponent<Collider>(), ac, true);
            go.transform.SetParent(transform, true);
            var grab = go.AddComponent<XRGrabInteractable>();
            grab.colliders.Clear();
            grab.colliders.Add(go.GetComponent<Collider>());
            VRRigSetup.Prepare(grab);
            var pad = new AedPad { grab = grab, site = site };
            grab.selectEntered.AddListener(_ => { pad.placedOn = -1; pad.victim = null; });
            return pad;
        }

        /// <summary>Pad site on a victim: 0 = right under the collarbone, 1 = left side below the armpit.</summary>
        public static Vector3 Site(Victim v, int i) { Sites(v, out var a, out var b, out _, out _); return i == 0 ? a : b; }

        /// <summary>Out of the victim's chest (the way a pad faces).</summary>
        public static Vector3 Anterior(Victim v) { Sites(v, out _, out _, out var n, out _); return n; }

        static void Sites(Victim v, out Vector3 rightChest, out Vector3 leftSide, out Vector3 anterior, out Transform chestBone)
        {
            var root = v.transform.parent != null ? v.transform.parent : v.transform; // victim volume under the colleague
            var anim = root.GetComponentInChildren<Animator>();
            Transform B(HumanBodyBones b) => anim != null && anim.isHuman ? anim.GetBoneTransform(b) : null;
            Transform chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? v.transform;
            Transform rs = B(HumanBodyBones.RightUpperArm), ls = B(HumanBodyBones.LeftUpperArm), hips = B(HumanBodyBones.Hips), neck = B(HumanBodyBones.Neck);
            Vector3 c = chest.position;
            Vector3 r = rs != null ? rs.position : c + v.transform.right * 0.18f;
            Vector3 l = ls != null ? ls.position : c - v.transform.right * 0.18f;
            Vector3 h = hips != null ? hips.position : c - v.transform.up * 0.4f;
            Vector3 n = neck != null ? neck.position : c + v.transform.up * 0.2f;
            anterior = Vector3.Cross(r - l, n - h).normalized;
            if (anterior.sqrMagnitude < 0.5f) anterior = Vector3.up;
            rightChest = Vector3.Lerp(c, r, 0.55f) + (n - c) * 0.25f + anterior * 0.1f;
            leftSide = Vector3.Lerp(l, h, 0.3f) + anterior * 0.06f;
            chestBone = chest;
        }

        void OnReleased(XRGrabInteractable g)
        {
            AedPad pad = null;
            foreach (var p in _pads) if (p != null && p.grab == g) pad = p;
            if (pad == null) return;
            // Hold it where the hand let go (no free fall during the detach frames); Settle decides stick or drop.
            pad.releasedAt = g.transform.position;
            StartCoroutine(Settle(pad));
        }

        /// <summary>Two frames after the release (XRI has detached it): stuck on the victim, or free to fall.</summary>
        System.Collections.IEnumerator Settle(AedPad pad)
        {
            yield return null;
            yield return null;
            var g = pad.grab;
            if (g == null || g.isSelected) yield break;
            var rb = g.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            g.transform.position = pad.releasedAt;
            if (!Place(pad)) { g.transform.SetParent(null, true); rb.constraints = RigidbodyConstraints.None; }
        }

        bool Place(AedPad pad)
        {
            var g = pad.grab;
            Victim best = null; float bd = SnapRange;
            foreach (var v in FindObjectsByType<Victim>())
            {
                Sites(v, out var a, out var b, out _, out _);
                float d = Mathf.Min(Vector3.Distance(a, g.transform.position), Vector3.Distance(b, g.transform.position));
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) return false;
            Sites(best, out var rc, out var lsd, out var ant, out var bone);
            float dr = Vector3.Distance(rc, g.transform.position), dl = Vector3.Distance(lsd, g.transform.position);
            int site = dr <= dl ? 0 : 1;
            Vector3 at = site == 0 ? rc : lsd;
            if (Mathf.Min(dr, dl) > SiteTolerance)
            {
                DecisionLog.Shared.Add("FA_AED_PAD_MISPLACED", g.name, DecisionSeverity.Warning, "AED");
                _aed.Voice("DAE : « Placez l'électrode comme sur le dessin. »");
                return false;
            }
            // Stuck on the skin at the site, following the body.
            var rb = g.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.constraints = RigidbodyConstraints.FreezeAll;
            foreach (var vc in best.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(g.GetComponent<Collider>(), vc, true);
            g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(bone.up, ant).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(bone.up, ant) : Vector3.forward, ant) * Quaternion.Euler(90f, 0f, 0f));
            g.transform.SetParent(bone, true);
            pad.placedOn = site;
            pad.victim = best;
            Check(best);
            return true;
        }

        void Check(Victim v)
        {
            if (_attachedTo == v) return;
            var a = _pads[0]; var b = _pads[1];
            if (a == null || b == null || a.victim != v || b.victim != v || a.placedOn < 0 || b.placedOn < 0) return;
            if (a.placedOn == b.placedOn)
            {
                DecisionLog.Shared.Add("FA_AED_PAD_MISPLACED", "both pads on the same side", DecisionSeverity.Warning, "AED");
                _aed.Voice("DAE : « Placez l'électrode comme sur le dessin. »");
                return;
            }
            if (a.placedOn != a.site)
                DecisionLog.Shared.Add("FA_AED_PADS_SWAPPED", "pads inverted (still works — follow the drawings)", DecisionSeverity.Warning, "AED");
            _attachedTo = v;
            v.Perform(FirstAidAction.AttachAED);
        }

        // ------------------------------------------------------------------ shock

        static readonly (HumanBodyBones a, HumanBodyBones b)[] s_Limbs =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Spine), (HumanBodyBones.Spine, HumanBodyBones.Chest), (HumanBodyBones.Chest, HumanBodyBones.Neck),
            (HumanBodyBones.Neck, HumanBodyBones.Head),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg), (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm), (HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg),
        };

        /// <summary>A palm on the victim's skin or clothes: within a limb's thickness of a body segment (chest, arms, legs, head).</summary>
        public static bool TouchesBody(Victim v, Vector3 palm)
        {
            var root = v.transform.parent != null ? v.transform.parent : v.transform;
            var anim = root.GetComponentInChildren<Animator>();
            if (anim == null || !anim.isHuman)
            {
                Sites(v, out var rc, out var lsd, out _, out _);
                return Vector3.Distance(palm, (rc + lsd) * 0.5f) < 0.3f;
            }
            foreach (var (ba, bb) in s_Limbs)
            {
                Transform ta = anim.GetBoneTransform(ba), tb = anim.GetBoneTransform(bb);
                if (ta == null || tb == null) continue;
                bool torso = ba == HumanBodyBones.Hips || ba == HumanBodyBones.Spine || ba == HumanBodyBones.Chest ||
                             (ba == HumanBodyBones.LeftUpperArm && bb == HumanBodyBones.RightUpperArm) || (ba == HumanBodyBones.LeftUpperLeg && bb == HumanBodyBones.RightUpperLeg);
                Vector3 ab = tb.position - ta.position;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(palm - ta.position, ab) / ab.sqrMagnitude) : 0f;
                if (Vector3.Distance(palm, ta.position + ab * t) < (torso ? 0.2f : 0.12f)) return true;
            }
            return false;
        }

        void Shock(IInteractor who)
        {
            var v = _aed.Patient;
            if (v != null)
            {
                foreach (var h in new[] { VRHand.Left, VRHand.Right })
                    if (h != null && TouchesBody(v, h.PalmPosition))
                    {
                        DecisionLog.Shared.Add("FA_AED_TOUCHING", "touching the victim during the shock", DecisionSeverity.Error, "AED");
                        break;
                    }
            }
            _aed.Secondary(who);
        }
    }
}
