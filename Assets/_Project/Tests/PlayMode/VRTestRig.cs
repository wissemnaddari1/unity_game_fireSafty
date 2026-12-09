using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.FS.XR;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.Tests
{
    /// <summary>
    /// Scripted fake XR input for PlayMode tests: the game scene in VR mode (no headset in batch mode), the head's
    /// TrackedPoseDriver switched off so the test writes the head pose itself (exactly what tracking would write),
    /// and the controller transforms driven the same way.
    /// </summary>
    internal static class VRTestRig
    {
        public static VRBodyController Body => PlayerModeController.Instance != null ? PlayerModeController.Instance.VRBody : null;
        public static XROrigin Origin => Body != null ? Body.Origin : null;
        public static Transform Head => Body != null ? Body.Head : null;

        public static IEnumerator Load(string scenario, TrainingMode mode = TrainingMode.Guided)
        {
            PlayerModeController.Override = StartupPlatform.VR;
            GameSession.PendingScenario = scenario;
            GameSession.Mode = mode;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            Assert.IsTrue(PlayerLocator.IsVR, "VR mode expected");
            Assert.IsNotNull(Body, "VRBodyController missing on the XR Origin");
            TakeOverTracking();
            SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            yield return null;
        }

        public static void TakeOverTracking()
        {
            foreach (var tpd in Object.FindObjectsByType<UnityEngine.InputSystem.XR.TrackedPoseDriver>()) tpd.enabled = false;
        }

        public static void SetHead(Vector3 localPos, Vector3 euler)
        {
            Head.localPosition = localPos;
            Head.localRotation = Quaternion.Euler(euler);
        }

        public static void Cleanup()
        {
            PlayerModeController.Override = null;
            Time.timeScale = 1f;
        }

        public static IEnumerator Wait(float seconds)
        {
            float t = 0f;
            while (t < seconds) { t += Time.deltaTime; yield return null; }
        }

        public static IEnumerator Until(System.Func<bool> c, float seconds)
        {
            float t = 0f;
            while (t < seconds && !c()) { t += Time.deltaTime; yield return null; }
        }

        // ------------------------------------------------------------------ hands

        /// <summary>Puts a controller (tracked transform) so its near-grab caster sits on <paramref name="target"/>.</summary>
        public static void PlaceGrabPoint(VRHand hand, Vector3 target, Quaternion rotation)
        {
            hand.Tracked.rotation = rotation;
            Transform caster = null;
            if (hand.GrabInteractor is UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor nf && nf.nearInteractionCaster != null)
                caster = nf.nearInteractionCaster.castOrigin;
            Vector3 offset = caster != null ? caster.position - hand.Tracked.position : Vector3.zero;
            hand.Tracked.position = target - offset;
            hand.SnapToTracked();
        }

        /// <summary>Puts a controller at a pose relative to the head's yaw (x right, y up, z forward; pitch ignored).</summary>
        public static void PlaceHand(VRHand hand, Vector3 headLocal, Vector3 euler)
        {
            var yaw = Quaternion.Euler(0f, Head.eulerAngles.y, 0f);
            hand.Tracked.SetPositionAndRotation(Head.position + yaw * headLocal, yaw * Quaternion.Euler(euler));
        }

        /// <summary>Presses / releases the grip (select) of a hand through its XRI input reader (manual value).</summary>
        public static void Grip(VRHand hand, bool pressed)
        {
            var reader = hand.GrabInteractor.selectInput;
            reader.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
            reader.QueueManualState(pressed, pressed ? 1f : 0f, pressed, !pressed);
            hand.GripOverride = pressed ? 1f : 0f;
        }

        /// <summary>Presses / releases the trigger (activate) of a hand.</summary>
        public static void Trigger(VRHand hand, bool pressed)
        {
            var reader = hand.GrabInteractor.activateInput;
            reader.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
            reader.QueueManualState(pressed, pressed ? 1f : 0f, pressed, !pressed);
            hand.TriggerOverride = pressed ? 1f : 0f;
        }

        /// <summary>Moves the rig so the head stands on the floor at <paramref name="floorPoint"/> facing <paramref name="forward"/>.</summary>
        public static IEnumerator StandAt(Vector3 floorPoint, Vector3 forward)
        {
            forward.y = 0f;
            float yaw = Quaternion.LookRotation(forward.normalized).eulerAngles.y;
            SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            Body.WarpHeadTo(floorPoint, yaw);
            yield return null;
            yield return null;
        }

        /// <summary>
        /// Watches a released item for <paramref name="seconds"/>: never below the floor at any frame, never launched
        /// upward, and at the end resting on something (floor, desk, chair) under it.
        /// </summary>
        public static IEnumerator DropWatch(Component item, float floorY, float releasedY, float seconds)
        {
            float t = 0f, lowest = float.MaxValue, highest = float.MinValue, peakT = 0f;
            Vector3 peak = Vector3.zero, peakVel = Vector3.zero, start = item.transform.position;
            var trace = new System.Text.StringBuilder();
            string lastWho = null;
            var events = new System.Text.StringBuilder();
            string first = null;
            bool rose = false;
            float lastY = item.transform.position.y;
            var itemBody = item.GetComponent<Rigidbody>();
            // Only the item's own body (the hose nozzle / pin ride on separate kinematic bodies).
            var cols = System.Array.FindAll(item.GetComponentsInChildren<Collider>(), c => itemBody == null || c.attachedRigidbody == itemBody);
            while (t < seconds)
            {
                foreach (var c in cols) if (c != null && c.enabled && !c.isTrigger) lowest = Mathf.Min(lowest, c.bounds.min.y);
                var rbx = item.GetComponent<Rigidbody>();
                var xsel = item.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
                string who = xsel != null && xsel.isSelected ? xsel.firstInteractorSelecting.transform.name : "-";
                if (who != lastWho) { events.Append(Time.frameCount).Append("[sel=").Append(who).Append("] "); trace.Append("[sel=").Append(who).Append(" kin=").Append(item.GetComponent<Rigidbody>()?.isKinematic).Append(" grav=").Append(item.GetComponent<Rigidbody>()?.useGravity).Append("] "); lastWho = who; }
                if (trace.Length > 2500) { if (first == null) first = trace.ToString(0, 1500); trace.Length = 0; }
                trace.Append(Time.frameCount).Append(':').Append(item.transform.position.ToString("F2")).Append(rbx != null && rbx.isKinematic ? "K" : "").Append(rbx != null ? rbx.linearVelocity.ToString("F1") : "").Append(' ');
                if (Mathf.Abs(item.transform.position.y - lastY) > 0.2f && t > 0f) events.Append(Time.frameCount).Append("[JUMP ").Append(lastY.ToString("F2")).Append("->").Append(item.transform.position.y.ToString("F2")).Append(" parent=").Append(Path(item.transform.parent)).Append(" kin=").Append(rbx != null && rbx.isKinematic).Append("] ");
                if (item.transform.position.y > releasedY + 0.05f && !rose) { rose = true; events.Append(OverlapInfo(item, cols)); }
                lastY = item.transform.position.y;
                if (item.transform.position.y > highest + 0.3f && t > 0f) trace.Append(" <<JUMP parent=").Append(Path(item.transform.parent)).Append(">> ");
                if (item.transform.position.y > highest) { highest = item.transform.position.y; peak = item.transform.position; peakT = t; peakVel = item.GetComponent<Rigidbody>() != null ? item.GetComponent<Rigidbody>().linearVelocity : Vector3.zero; }
                t += Time.deltaTime;
                yield return null;
            }
            Assert.GreaterOrEqual(lowest, floorY - 0.03f, item.name + " went through the floor (lowest " + lowest.ToString("F3") + ")");
            Assert.LessOrEqual(highest, releasedY + 0.1f, item.name + " was launched upward on release: from " + start.ToString("F2") + " peak " + peak.ToString("F2") +
                " at t=" + peakT.ToString("F2") + " vel " + peakVel.ToString("F1") + " now " + item.transform.position.ToString("F2") + " parent " + Path(item.transform.parent) + " EVENTS " + events + " | FIRST " + first + " ... LAST " + (trace.Length > 3000 ? trace.ToString(0, 3000) : trace.ToString()));
            bool onSurface = false; // let go just above a counter / desk: lying on it is a correct landing
            foreach (var h in Physics.RaycastAll(item.transform.position + Vector3.up * 0.05f, Vector3.down, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(item.transform) && h.collider.GetComponentInParent<VRHand>() == null && h.collider.gameObject.layer != LayerMask.NameToLayer("Player")) { onSurface = true; break; }
            if (item.transform.position.y >= releasedY - 0.02f && !onSurface)
            {
                var rb0 = item.GetComponent<Rigidbody>();
                string under = "none";
                foreach (var h in Physics.RaycastAll(item.transform.position + Vector3.up * 0.2f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                    under += " | " + Path(h.collider.transform) + " @" + h.point.y.ToString("F2") + " L" + LayerMask.LayerToName(h.collider.gameObject.layer);
                var ib0 = item.GetComponent<Project.FS.XR.InteractableBehaviour>();
                Assert.Fail(item.name + " did not fall: y " + item.transform.position.y.ToString("F3") + " released " + releasedY.ToString("F3") + " kin=" + (rb0 != null && rb0.isKinematic) +
                    " held=" + (ib0 != null && ib0.IsHeld) + " parent=" + Path(item.transform.parent) + " under: " + under + " EVENTS " + events);
            }
            Bounds b = default; bool any = false;
            foreach (var c in cols) if (c != null && c.enabled && !c.isTrigger) { if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds); }
            bool supported = false;
            foreach (var h in Physics.RaycastAll(b.center, Vector3.down, b.extents.y + 0.3f, ~0, QueryTriggerInteraction.Ignore))
                if (System.Array.IndexOf(cols, h.collider) < 0) { supported = true; break; }
            if (!supported && b.min.y >= floorY + 0.05f)
            {
                var rb = item.GetComponent<Rigidbody>();
                string below = "none";
                if (Physics.Raycast(b.center, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Collide)) below = Path(hit.collider.transform) + " @" + hit.distance.ToString("F2") + (hit.collider.isTrigger ? " (trigger)" : "");
                Assert.Fail(item.name + " is floating: bounds " + b + " floor " + floorY.ToString("F3") + " rb kin=" + (rb != null && rb.isKinematic) +
                            " vel=" + (rb != null ? rb.linearVelocity.ToString("F2") : "-") + " sleeping=" + (rb != null && rb.IsSleeping()) + " parent=" + Path(item.transform.parent) + " below=" + below);
            }
        }

        static string OverlapInfo(Component item, Collider[] cols)
        {
            var irb = item.GetComponent<Rigidbody>();
            var ov = new System.Text.StringBuilder(" OVERLAPS@").Append(Time.frameCount).Append(':');
            foreach (var c in cols)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                foreach (var o in Physics.OverlapBox(c.bounds.center, c.bounds.extents + Vector3.one * 0.01f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (o == c || (o.attachedRigidbody != null && o.attachedRigidbody == c.attachedRigidbody)) continue;
                    bool pen = Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out var pd, out var pdist);
                    ov.Append(' ').Append(c.name).Append('>').Append(Path(o.transform)).Append(" L").Append(LayerMask.LayerToName(o.gameObject.layer))
                      .Append(" ign=").Append(Physics.GetIgnoreCollision(c, o)).Append(" kinO=").Append(o.attachedRigidbody != null ? o.attachedRigidbody.isKinematic.ToString() : "static")
                      .Append(pen ? " pen=" + pdist.ToString("F3") + pd.ToString("F1") : "");
                }
            }
            ov.Append(" kin=").Append(irb != null && irb.isKinematic).Append(" interp=").Append(irb != null ? irb.interpolation.ToString() : "-").Append(" hand=").Append(VRHand.Right != null ? VRHand.Right.transform.position.ToString("F2") : "-").Append(' ');
            return ov.ToString();
        }

        public static string Path(Transform t)
        {
            var sb = new System.Text.StringBuilder();
            for (; t != null; t = t.parent) sb.Insert(0, "/" + t.name + (t.gameObject.activeSelf ? "" : "(off)"));
            return sb.ToString();
        }

        /// <summary>
        /// A free spot around the head (8 directions, 0.5-0.9 m) where a box of <paramref name="size"/> standing on the
        /// floor touches nothing and the hand can reach it in a straight line from the head; null if none.
        /// </summary>
        static readonly Collider[] s_Box = new Collider[32];

        /// <summary>True if the line hits anything but the player and <paramref name="ignore"/> (the held item).</summary>
        public static bool Blocked(Vector3 a, Vector3 b, Transform ignore)
        {
            int mask = ~(1 << LayerMask.NameToLayer("Player"));
            foreach (var h in Physics.RaycastAll(a, b - a, Vector3.Distance(a, b), mask, QueryTriggerInteraction.Ignore))
                if (ignore == null || !h.collider.transform.IsChildOf(ignore)) return true;
            return false;
        }

        public static string LastSpotWhy = "";

        public static Vector3? ClearDropSpot(float floorY, Vector3 size, Vector3[] avoid = null, float avoidRadius = 0f, Transform ignore = null)
        {
            var why = new System.Text.StringBuilder();
            var head = Head.position;
            Vector3 fwd = Vector3.ProjectOnPlane(Head.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.5f) fwd = Vector3.forward;
            int mask = ~(1 << LayerMask.NameToLayer("Player"));
            foreach (float dist in new[] { 0.6f, 0.75f, 0.9f, 0.5f, 1.1f })
                for (int i = 0; i < 8; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, 180f + i * 45f, 0f) * fwd;
                    Vector3 p = head + dir * dist; p.y = floorY;
                    bool near = false;
                    if (avoid != null) foreach (var av in avoid) { Vector3 a = av - p; a.y = 0f; if (a.magnitude < avoidRadius) near = true; }
                    if (near) { why.Append("B "); continue; }
                    Vector3 half = size * 0.5f + new Vector3(0.08f, 0.04f, 0.08f);
                    half.y = Mathf.Max(half.y, 0.5f); // the whole fall from the hand (~1 m): no counter / desk in the way
                    Vector3 c = p + Vector3.up * (half.y + 0.03f); // bottom 3 cm above the floor slab
                    int n = Physics.OverlapBoxNonAlloc(c, half, s_Box, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                    bool hit = false;
                    for (int k = 0; k < n; k++) if (ignore == null || !s_Box[k].transform.IsChildOf(ignore)) { hit = true; why.Append("box:").Append(s_Box[k].name).Append(' '); break; }
                    if (hit) continue;
                    Vector3 hand = new Vector3(p.x, floorY + 0.95f, p.z);
                    if (Blocked(head, hand, ignore)) { why.Append("los "); continue; }
                    if (!Physics.Raycast(c, Vector3.down, half.y + 0.15f, ~0, QueryTriggerInteraction.Ignore)) { why.Append("nofloor "); continue; } // real floor under it
                    return p;
                }
            LastSpotWhy = "head " + head.ToString("F2") + " size " + size.ToString("F2") + ": " + why;
            return null;
        }

        /// <summary>Every equipment bracket snap point (a released item docks into any free one in range).</summary>
        public static Vector3[] BracketPoints()
        {
            var all = Object.FindObjectsByType<EquipmentBracket>();
            var pts = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++) pts[i] = all[i].SnapPoint.position;
            return pts;
        }


        public static Extinguisher NearestExtinguisher()
        {
            Extinguisher best = null; float bd = float.MaxValue;
            Vector3 p = Head.position;
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
            {
                if (!e.isActiveAndEnabled || e.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() == null) continue;
                float d = (e.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        /// <summary>Stands <paramref name="distance"/> m in front of an item (its +Z side), facing it.</summary>
        public static IEnumerator StandInFrontOf(Transform item, float distance = 0.6f)
        {
            Vector3 f = item.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            f.Normalize();
            Vector3 p = item.position + f * distance;
            float floor = FloorUnder(new Vector3(p.x, item.position.y + 0.3f, p.z));
            if (float.IsNegativeInfinity(floor) || floor > item.position.y + 0.05f) floor = FloorUnder(new Vector3(p.x, item.position.y + 1.2f, p.z));
            if (float.IsNegativeInfinity(floor)) floor = Body.transform.position.y;
            yield return StandAt(new Vector3(p.x, floor, p.z), -f);
            yield return Wait(0.3f);
        }

        /// <summary>Reaches <paramref name="at"/> with a hand (near-grab caster on it), waits for hover, presses the grip.</summary>
        public static IEnumerator GrabWith(VRHand hand, InteractableBehaviour item, Transform at, System.Func<bool> done = null)
        {
            PlaceGrabPoint(hand, at.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(Head.forward, Vector3.up), Vector3.up));
            var xi = at.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
            if (item != null) xi = item.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
            yield return Until(() => xi != null && hand.GrabInteractor.IsHovering(xi), 1f);
            Grip(hand, true);
            System.Func<bool> ok = done ?? (() => item != null && item.IsHeld);
            yield return Until(ok, 1.5f);
            if (!ok())
            {
                var gi = hand.GrabInteractor;
                var hovered = new System.Text.StringBuilder();
                foreach (var h in gi.interactablesHovered) hovered.Append(((Component)h).name).Append(' ');
                Assert.Fail(hand.name + " could not grab " + (item != null ? item.name : at.name) + ": hovered=[" + hovered + "] selectActive=" + gi.isSelectActive +
                            " itemLayer=" + LayerMask.LayerToName(at.gameObject.layer) + " xi=" + (xi != null ? xi.name + (xi.isActiveAndEnabled ? "" : "(off)") : "null") +
                            " handEnabled=" + gi.isActiveAndEnabled + " path=" + Path(at) + " " + ColliderInfo(xi, hand));
            }
        }

        static string ColliderInfo(UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable xi, VRHand hand)
        {
            if (xi == null) return "";
            var sb = new System.Text.StringBuilder("cols:");
            var caster = hand.GrabInteractor.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.SphereInteractionCaster>();
            Vector3 o = caster != null && caster.castOrigin != null ? caster.castOrigin.position : hand.PalmPosition;
            foreach (var c in xi.colliders)
            {
                if (c == null) { sb.Append(" null"); continue; }
                bool mapped = xi.interactionManager != null && xi.interactionManager.TryGetInteractableForCollider(c, out var mi) && ReferenceEquals(mi, xi);
                sb.Append(' ').Append(c.name).Append(c.enabled ? "" : "(off)").Append(c.isTrigger ? "(trig)" : "").Append(" d=").Append(Vector3.Distance(o, c.ClosestPoint(o)).ToString("F3")).Append(mapped ? "" : "(UNMAPPED)");
            }
            sb.Append(" origin=").Append(o.ToString("F2")).Append(" palm=").Append(hand.PalmPosition.ToString("F2")).Append(" hand=").Append(hand.transform.position.ToString("F2"))
              .Append(" tracked=").Append(hand.Tracked.position.ToString("F2")).Append(" grip=").Append(hand.GripAttach.position.ToString("F2"));
            foreach (var c in xi.colliders) if (c != null) sb.Append(" colCenter=").Append(c.bounds.center.ToString("F2")).Append(" colT=").Append(c.transform.position.ToString("F2"));
            if (caster != null) sb.Append(" casterR=").Append(caster.castRadius.ToString("F3")).Append(" mask=").Append(caster.physicsLayerMask.value);
            sb.Append(" layers=").Append(xi.interactionLayers.value).Append('/').Append(hand.GrabInteractor.interactionLayers.value);
            sb.Append(" selecting=[");
            foreach (var sel in hand.GrabInteractor.interactablesSelected) sb.Append(((Component)sel).name).Append(' ');
            sb.Append("] hoverActive=").Append(hand.GrabInteractor.isHoverActive).Append(" xiHovered=").Append(xi.isHovered).Append(" xiSelected=").Append(xi.isSelected);
            sb.Append(" handBlocked=").Append(hand.Blocked).Append(" handToTracked=").Append(Vector3.Distance(hand.transform.position, hand.Tracked.position).ToString("F3"));
            return sb.ToString();
        }

        public static IEnumerator Release(VRHand hand, InteractableBehaviour item)
        {
            Grip(hand, false);
            yield return Until(() => item == null || !item.IsHeld, 1f);
            Assert.IsTrue(item == null || !item.IsHeld, "release failed");
        }

        public static void AssertAboveFloor(Component item, float floorY)
        {
            float lowest = float.MaxValue;
            var body = item.GetComponent<Rigidbody>();
            string low = "";
            foreach (var c in item.GetComponentsInChildren<Collider>())
            {
                // Parts on their own kinematic body (hose nozzle) follow the item and may rest on the floor slab.
                if (!c.enabled || c.isTrigger || (body != null && c.attachedRigidbody != body)) continue;
                if (c.bounds.min.y < lowest) { lowest = c.bounds.min.y; low = c.name; }
            }
            if (lowest == float.MaxValue) lowest = item.transform.position.y;
            Assert.GreaterOrEqual(lowest, floorY - 0.03f, item.name + " fell through the floor (" + low + " at " + lowest.ToString("F3") + ")");
        }

        /// <summary>Floor height under a point (ignores the player, NPCs and triggers).</summary>
        public static float FloorUnder(Vector3 p)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 4f, Body.EnvironmentMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(Body.transform)) continue;
                if (h.collider.GetComponentInParent<PassThroughVolume>() != null) continue;
                var rb = h.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                if (h.point.y > best && h.point.y <= p.y + 0.4f) best = h.point.y;
            }
            return best;
        }
    }
}
