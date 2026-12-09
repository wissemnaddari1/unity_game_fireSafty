using Project.Core;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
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

        /// <summary>Raised after the level is prepared for VR (first aid, NPC and other modules add their VR parts).</summary>
        public static event System.Action LevelPrepared;

        public static void PrepareAll()
        {
            Prepared = 0;
            foreach (var e in FindObjectsByType<Extinguisher>(FindObjectsInactive.Include)) AddHoseGrip(e);
            foreach (var g in FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include)) Prepare(g);
            foreach (var s in FindObjectsByType<XRSimpleInteractable>(FindObjectsInactive.Include)) PreparePressable(s);
            foreach (var c in FindObjectsByType<EquipmentCase>(FindObjectsInactive.Include)) AddLidHandle(c);
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null && h.GetComponent<VRDoorHands>() == null) h.gameObject.AddComponent<VRDoorHands>();
            LevelPrepared?.Invoke();
        }

        public static int Pressables { get; private set; }

        /// <summary>
        /// Wall controls (call point, isolator, gas valve, buttons): pressed by the index fingertip (poke, toward the wall
        /// they are mounted on), by a punch (call point), by gripping them, or by B / Y while pointing at them.
        /// </summary>
        public static void PreparePressable(XRSimpleInteractable s)
        {
            if (s == null || s.GetComponent<XRPokeFilter>() != null) return;
            var ib = s.GetComponent<InteractableBehaviour>();
            if (ib == null || ib.IsGrabbable || ib is ExtinguisherHose || s.GetComponent<VRLidHandle>() != null) return;
            if (s.gameObject.layer == LayerMask.NameToLayer("NPC") || s.GetComponentInParent<FireDoor>() != null) return;
            var col = s.GetComponentInChildren<Collider>();
            if (col == null) return;
            var f = s.gameObject.AddComponent<XRPokeFilter>();
            var data = f.pokeConfiguration.Value;
            data.pokeDirection = IntoSurface(col);
            data.enablePokeAngleThreshold = false;
            data.interactionDepthOffset = 0f;
            f.pokeConfiguration = f.pokeConfiguration; // re-runs the filter setup with the new data
            Pressables++;
        }

        /// <summary>The local axis that points from the control into the wall / desk it is mounted on.</summary>
        static PokeAxis IntoSurface(Collider col)
        {
            Transform t = col.transform;
            Vector3 c = col.bounds.center;
            var axes = new (Vector3 dir, PokeAxis axis)[]
            {
                (t.forward, PokeAxis.Z), (-t.forward, PokeAxis.NegativeZ), (t.right, PokeAxis.X), (-t.right, PokeAxis.NegativeX),
                (t.up, PokeAxis.Y), (-t.up, PokeAxis.NegativeY),
            };
            float best = float.MaxValue; PokeAxis pick = PokeAxis.NegativeZ;
            var hits = new RaycastHit[8];
            foreach (var a in axes)
            {
                int n = Physics.RaycastNonAlloc(c, a.dir, hits, 0.5f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (hits[i].collider.GetComponentInParent<InteractableBehaviour>() == col.GetComponentInParent<InteractableBehaviour>()) continue;
                    if (hits[i].distance < best) { best = hits[i].distance; pick = a.axis; }
                }
            }
            return pick;
        }

        /// <summary>Kit / AED case lid: a grip volume on the lid's front edge (VRLidHandle) so the hand lifts it open.</summary>
        public static VRLidHandle AddLidHandle(ILidOwner c)
        {
            var mb = c as MonoBehaviour;
            if (mb == null || c.Lid == null || mb.GetComponentInChildren<VRLidHandle>(true) != null) return null;
            var lidR = c.Lid.GetComponentInChildren<Renderer>();
            Bounds b = lidR != null ? lidR.bounds : new Bounds(c.Lid.position, Vector3.one * 0.1f);
            var go = new GameObject("LidGrip");
            go.SetActive(false);
            go.transform.SetParent(c.Lid, false);
            int interactable = LayerMask.NameToLayer("Interactable");
            go.layer = interactable >= 0 ? interactable : mb.gameObject.layer;
            // Front edge of the lid (away from the hinge = away from the lid pivot).
            Vector3 front = b.center + (b.center - c.Lid.position).normalized * 0.5f * Mathf.Min(b.size.x, b.size.z);
            front.y = b.max.y;
            go.transform.position = front;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(0.12f, 0.04f, 0.06f);
            var simple = go.AddComponent<XRSimpleInteractable>();
            simple.colliders.Clear();
            simple.colliders.Add(box);
            var lid = go.AddComponent<VRLidHandle>();
            lid.Bind(c);
            go.SetActive(true);
            return lid;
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
            // Parts that are interactables of their own (extinguisher pin, hose grip) must not also be colliders of
            // the item: the hand would hover the (held) item instead of the part.
            int removed = g.colliders.RemoveAll(c => c == null || c.GetComponentInParent<XRBaseInteractable>() != g);
            if (removed > 0 && g.interactionManager != null && g.isActiveAndEnabled)
            {
                g.interactionManager.UnregisterInteractable((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable)g);
                g.interactionManager.RegisterInteractable((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable)g);
            }
            var pose = g.GetComponent<VRGrabPose>();
            if (pose == null)
            {
                pose = g.gameObject.AddComponent<VRGrabPose>();
                string kind = HandPoseLibrary.KindOf(g.gameObject);
                pose.Configure(HandPoseLibrary.Get(kind), g.attachTransform != null ? g.attachTransform : PreferredFrame(g));
            }
            // Near targets are ranked by distance to the collider surface, not its pivot (an extinguisher's pivot is
            // at its base, so the pin at the valve head used to win over the carry handle the hand is on).
            g.distanceCalculationMode = XRBaseInteractable.DistanceCalculationMode.ColliderVolume;
            // The pin leaves the extinguisher for good once pulled (XRI must not put it back under the valve).
            if (g.GetComponent<ExtinguisherPin>() != null) g.retainTransformParent = false;
            string k = HandPoseLibrary.KindOf(g.gameObject);
            if (k == "SmallItem" || k == "Phone") g.interactionLayers = g.interactionLayers.value | VRBeltSockets.BeltMask;
            if (kindIsMulti(g)) { g.selectMode = InteractableSelectMode.Multiple; AddCornerGrips(g, pose); }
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
                if (h != null && h.GrabInteractor != null && ReferenceEquals(h.GrabInteractor, a.interactorObject)) handSpeed = h.TrackedVelocity.magnitude;
            s_Depen[g] = new Pending { frame = Time.frameCount, time = Time.time, maxSpeed = handSpeed * 1.5f + 0.5f };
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

        struct Pending { public int frame; public float time; public float maxSpeed; public bool depenetrated; }
        static readonly Dictionary<XRGrabInteractable, Pending> s_Depen = new Dictionary<XRGrabInteractable, Pending>();
        static readonly List<XRGrabInteractable> s_Done = new List<XRGrabInteractable>();
        static readonly List<(XRGrabInteractable, Pending)> s_Upd = new List<(XRGrabInteractable, Pending)>();

        void FixedUpdate()
        {
            if (s_Depen.Count > 0)
            {
                s_Done.Clear();
                s_Upd.Clear();
                foreach (var kv in s_Depen)
                {
                    if (kv.Key == null || kv.Key.isSelected) { s_Done.Add(kv.Key); continue; }
                    // Clamp the throw on every physics step for a short while: XRI applies its (frame-rate dependent,
                    // sometimes huge) throw velocity when it detaches, which may be before or after this step.
                    var rb = kv.Key.GetComponent<Rigidbody>();
                    if (rb != null && !rb.isKinematic)
                    {
                        Vector3 fall = rb.useGravity ? Physics.gravity * Mathf.Max(0f, Time.time - kv.Value.time) : Vector3.zero; // gravity is not "throw"
                        rb.linearVelocity = fall + Vector3.ClampMagnitude(rb.linearVelocity - fall, kv.Value.maxSpeed);
                        rb.angularVelocity = Vector3.ClampMagnitude(rb.angularVelocity, 2f + kv.Value.maxSpeed * 4f);
                    }
                    if (!kv.Value.depenetrated && Time.frameCount > kv.Value.frame)
                    {
                        Depenetrate(kv.Key);
                        var p = kv.Value; p.depenetrated = true; s_Upd.Add((kv.Key, p));
                    }
                    if (Time.time - kv.Value.time > 0.15f && kv.Value.depenetrated) s_Done.Add(kv.Key);
                }
                foreach (var u in s_Upd) s_Depen[u.Item1] = u.Item2;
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

        /// <summary>
        /// Fire blanket: a grip collider at each top corner (where the left / right hand attaches) while it is unfolded
        /// and held, so the second hand can take the other corner; off when folded (they would stick out of the pack).
        /// </summary>
        static void AddCornerGrips(XRGrabInteractable g, VRGrabPose pose)
        {
            if (pose == null || g.transform.Find("CornerGrip_L") != null) return;
            var cols = new List<Collider>(2);
            foreach (var at in new[] { pose.AttachLeft, pose.AttachRight })
            {
                if (at == null) continue;
                var go = new GameObject(at == pose.AttachLeft ? "CornerGrip_L" : "CornerGrip_R");
                go.layer = g.gameObject.layer;
                go.transform.SetParent(at.parent, false);
                go.transform.localPosition = at.localPosition;
                var sc = go.AddComponent<SphereCollider>();
                sc.radius = 0.07f;
                sc.enabled = false;
                cols.Add(sc);
            }
            if (cols.Count == 0) return;
            var mgr = g.interactionManager;
            if (mgr != null && g.isActiveAndEnabled) mgr.UnregisterInteractable((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable)g);
            g.colliders.AddRange(cols);
            if (mgr != null && g.isActiveAndEnabled) mgr.RegisterInteractable((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable)g);
            var blanket = g.GetComponent<FireBlanket>();
            var toggle = g.gameObject.AddComponent<VRCornerGrips>();
            toggle.Bind(blanket, cols.ToArray());
            foreach (var c in cols) foreach (var o in g.GetComponentsInChildren<Collider>(true)) if (o != c) Physics.IgnoreCollision(c, o, true);
        }

        static bool kindIsMulti(XRGrabInteractable g) => g.GetComponent<FireBlanket>() != null;

        static Transform PreferredFrame(XRGrabInteractable g)
        {
            var ib = g.GetComponent<InteractableBehaviour>();
            return ib != null ? ib.GripPoint : g.transform;
        }
    }
}
