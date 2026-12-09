using Project.Core;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.FS.XR
{
    /// <summary>
    /// Prepares the loaded level for VR hands (runs once in VR; every level and scene gets it without a rebuild):
    /// every XR grab interactable is tuned (instantaneous follow with light smoothing = no jitter, throw on release,
    /// continuous collision so nothing falls through the floor, no dynamic attach) and gets a <see cref="VRGrabPose"/>
    /// from the hand-pose library chosen by what the item is.
    /// </summary>
    public sealed class VRRigSetup : MonoBehaviour
    {
        public static int Prepared { get; private set; }

        void Start() => PrepareAll();

        public static void PrepareAll()
        {
            Prepared = 0;
            foreach (var e in FindObjectsByType<Extinguisher>(FindObjectsInactive.Include)) AddHoseGrip(e);
            foreach (var g in FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include)) Prepare(g);
        }

        /// <summary>Second-hand grip on the extinguisher hose / nozzle (VR): a grip collider on the nozzle.</summary>
        public static ExtinguisherHose AddHoseGrip(Extinguisher e)
        {
            if (e == null || e.HoseGrip != null || e.NozzlePivot == null) return e != null ? e.HoseGrip : null;
            var go = new GameObject("HoseGrip");
            go.SetActive(false);
            go.transform.SetParent(e.NozzlePivot, false);
            go.layer = e.gameObject.layer;
            int interactable = LayerMask.NameToLayer("Interactable");
            if (interactable >= 0) go.layer = interactable;
            var col = go.AddComponent<CapsuleCollider>();
            col.direction = 2; col.radius = 0.035f; col.height = 0.16f; col.center = new Vector3(0f, 0f, 0.02f);
            // Solid (the near-grab caster ignores triggers); part of the extinguisher's own compound body.
            var hose = go.AddComponent<ExtinguisherHose>();
            // A flexible hose never shoves its extinguisher around: own kinematic body (out of the extinguisher's
            // compound collider), no contact with the extinguisher itself.
            var hrb = go.AddComponent<Rigidbody>();
            hrb.isKinematic = true;
            hrb.useGravity = false;
            foreach (var ec in e.GetComponentsInChildren<Collider>(true)) if (ec != col) Physics.IgnoreCollision(col, ec, true);
            hose.SetLabel(e.DisplayName + " – tuyau / hose", "Tenez le tuyau de l'autre main et visez la base des flammes.");
            Transform root = e.transform.Find("HoseRoot");
            hose.Bind(e, root, 0.75f);
            var simple = go.AddComponent<XRSimpleInteractable>();
            simple.colliders.Clear();
            simple.colliders.Add(col);
            go.AddComponent<XRInteractableBridge>();
            var pose = go.AddComponent<VRGrabPose>();
            pose.Configure(HandPoseLibrary.Get("Hose"), e.NozzlePivot);
            e.SetHoseGrip(hose);
            go.SetActive(true);
            return hose;
        }

        public static void Prepare(XRGrabInteractable g)
        {
            if (g == null) return;
            g.movementType = XRBaseInteractable.MovementType.Instantaneous;
            g.smoothPosition = true; g.smoothPositionAmount = 24f; g.tightenPosition = 0.6f;
            g.smoothRotation = true; g.smoothRotationAmount = 24f; g.tightenRotation = 0.6f;
            g.throwOnDetach = true;
            g.throwVelocityScale = 1.2f;
            g.useDynamicAttach = false;
            g.retainTransformParent = true;
            g.trackScale = false;
            g.farAttachMode = UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near;
            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = rb.isKinematic ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            }
            var pose = g.GetComponent<VRGrabPose>();
            if (pose == null)
            {
                pose = g.gameObject.AddComponent<VRGrabPose>();
                string kind = HandPoseLibrary.KindOf(g.gameObject);
                pose.Configure(HandPoseLibrary.Get(kind), g.attachTransform != null ? g.attachTransform : PreferredFrame(g));
            }
            if (kindIsMulti(g)) g.selectMode = InteractableSelectMode.Multiple;
            if (!s_Hooked.Contains(g))
            {
                s_Hooked.Add(g);
                g.selectEntered.AddListener(_ => IgnoreBody(g, true));
                g.selectExited.AddListener(a => OnReleased(g, a));
            }
            Prepared++;
        }

        static readonly HashSet<XRGrabInteractable> s_Hooked = new HashSet<XRGrabInteractable>();
        static readonly Collider[] s_Overlap = new Collider[24];

        /// <summary>Raised when the last hand lets go of a grabbable (not when a socket takes it).</summary>
        public static event System.Action<XRGrabInteractable> Released;

        static void OnReleased(XRGrabInteractable g, SelectExitEventArgs a)
        {
            if (g == null || g.isSelected) return;
            if (a.isCanceled) { IgnoreBody(g, false); return; }
            // Pushed out of furniture and its throw clamped to the hand's real motion once XRI has detached it.
            float handSpeed = 0f;
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null && h.GrabInteractor != null && ReferenceEquals(h.GrabInteractor, a.interactorObject)) handSpeed = h.Velocity.magnitude;
            s_Depen[g] = new Pending { frame = Time.frameCount, maxSpeed = handSpeed * 1.5f + 0.5f };
            if (!s_Clearing.Contains(g)) s_Clearing.Add(g); // body collisions come back once it is clear of the body
            Released?.Invoke(g);
        }

        static readonly List<XRGrabInteractable> s_Clearing = new List<XRGrabInteractable>();

        static Collider[] BodyColliders()
        {
            var body = PlayerLocator.Body;
            if (body == null) return System.Array.Empty<Collider>();
            var all = body.root.GetComponentsInChildren<Collider>(true);
            var list = new List<Collider>(all.Length);
            foreach (var c in all) if (!c.isTrigger) list.Add(c);
            return list.ToArray();
        }

        /// <summary>
        /// A held item never collides with the player's own body capsule (it would shove the player while carried and
        /// be shot out of the capsule when let go close to the body).
        /// </summary>
        public static void IgnoreBody(XRGrabInteractable g, bool ignore)
        {
            if (g == null) return;
            if (!ignore) s_Clearing.Remove(g);
            var body = BodyColliders();
            foreach (var c in g.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger) continue;
                foreach (var b in body) if (b != null) Physics.IgnoreCollision(c, b, ignore);
            }
        }

        static bool Overlaps(XRGrabInteractable g, Collider[] body)
        {
            foreach (var c in g.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                foreach (var b in body) if (b != null && b.enabled && c.bounds.Intersects(b.bounds)) return true;
            }
            return false;
        }

        struct Pending { public int frame; public float maxSpeed; }
        static readonly Dictionary<XRGrabInteractable, Pending> s_Depen = new Dictionary<XRGrabInteractable, Pending>();
        static readonly List<XRGrabInteractable> s_Done = new List<XRGrabInteractable>();

        void FixedUpdate()
        {
            if (s_Depen.Count > 0)
            {
                s_Done.Clear();
                foreach (var kv in s_Depen)
                {
                    if (kv.Key == null || kv.Key.isSelected) { s_Done.Add(kv.Key); continue; }
                    if (Time.frameCount < kv.Value.frame + 2) continue;
                    var rb = kv.Key.GetComponent<Rigidbody>();
                    if (rb != null && !rb.isKinematic)
                    {
                        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, kv.Value.maxSpeed);
                        rb.angularVelocity = Vector3.ClampMagnitude(rb.angularVelocity, 2f + kv.Value.maxSpeed * 4f);
                    }
                    Depenetrate(kv.Key);
                    s_Done.Add(kv.Key);
                }
                foreach (var g in s_Done) s_Depen.Remove(g);
            }
            if (s_Clearing.Count == 0) return;
            var body = BodyColliders();
            for (int i = s_Clearing.Count - 1; i >= 0; i--)
            {
                var g = s_Clearing[i];
                if (g == null) { s_Clearing.RemoveAt(i); continue; }
                if (g.isSelected) { s_Clearing.RemoveAt(i); continue; }
                if (!Overlaps(g, body)) IgnoreBody(g, false);
            }
        }

        /// <summary>
        /// A held item follows the hand and can end up inside a desk or wall the hand itself stopped at; let go there,
        /// physics would shoot it out. Push it out of the static / kinematic geometry it overlaps first (≤ 4 passes).
        /// </summary>
        public static int Depenetrate(XRGrabInteractable g)
        {
            var cols = g.GetComponentsInChildren<Collider>();
            var rb = g.GetComponent<Rigidbody>();
            Transform rigRoot = PlayerLocator.Body != null ? PlayerLocator.Body.root : null;
            int moved = 0;
            for (int iter = 0; iter < 4; iter++)
            {
                Vector3 push = Vector3.zero;
                foreach (var c in cols)
                {
                    if (c == null || !c.enabled || c.isTrigger || (rb != null && c.attachedRigidbody != rb)) continue;
                    Bounds b = c.bounds;
                    int n = Physics.OverlapBoxNonAlloc(b.center, b.extents, s_Overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var o = s_Overlap[i];
                        if (o == null || o.transform.IsChildOf(g.transform) || (rigRoot != null && o.transform.IsChildOf(rigRoot))) continue;
                        var orb = o.attachedRigidbody;
                        if (orb != null && !orb.isKinematic) continue;
                        if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out Vector3 dir, out float dist))
                        {
                            Vector3 d = dir * dist;
                            if (Mathf.Abs(d.x) > Mathf.Abs(push.x)) push.x = d.x;
                            if (Mathf.Abs(d.y) > Mathf.Abs(push.y)) push.y = d.y;
                            if (Mathf.Abs(d.z) > Mathf.Abs(push.z)) push.z = d.z;
                        }
                    }
                }
                if (push.sqrMagnitude < 1e-8f) break;
                g.transform.position += push * 1.02f;
                if (rb != null) { rb.position = g.transform.position; rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, 3f); }
                Physics.SyncTransforms();
                moved++;
            }
            return moved;
        }

        static bool kindIsMulti(XRGrabInteractable g) => g.GetComponent<FireBlanket>() != null;

        static Transform PreferredFrame(XRGrabInteractable g)
        {
            var ib = g.GetComponent<InteractableBehaviour>();
            return ib != null ? ib.GripPoint : g.transform;
        }
    }
}
