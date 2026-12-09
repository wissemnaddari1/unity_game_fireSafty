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
            float lastY = item.transform.position.y;
            var cols = item.GetComponentsInChildren<Collider>();
            while (t < seconds)
            {
                foreach (var c in cols) if (c != null && c.enabled && !c.isTrigger) lowest = Mathf.Min(lowest, c.bounds.min.y);
                var rbx = item.GetComponent<Rigidbody>();
                var xsel = item.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
                string who = xsel != null && xsel.isSelected ? xsel.firstInteractorSelecting.transform.name : "-";
                if (who != lastWho) { events.Append(Time.frameCount).Append("[sel=").Append(who).Append("] "); trace.Append("[sel=").Append(who).Append(" kin=").Append(item.GetComponent<Rigidbody>()?.isKinematic).Append(" grav=").Append(item.GetComponent<Rigidbody>()?.useGravity).Append("] "); lastWho = who; }
                if (trace.Length > 2500) trace.Length = 0;
                trace.Append(Time.frameCount).Append(':').Append(item.transform.position.ToString("F2")).Append(rbx != null && rbx.isKinematic ? "K" : "").Append(rbx != null ? rbx.linearVelocity.ToString("F1") : "").Append(' ');
                if (Mathf.Abs(item.transform.position.y - lastY) > 0.2f && t > 0f) events.Append(Time.frameCount).Append("[JUMP ").Append(lastY.ToString("F2")).Append("->").Append(item.transform.position.y.ToString("F2")).Append(" parent=").Append(Path(item.transform.parent)).Append(" kin=").Append(rbx != null && rbx.isKinematic).Append("] ");
                lastY = item.transform.position.y;
                if (item.transform.position.y > highest + 0.3f && t > 0f) trace.Append(" <<JUMP parent=").Append(Path(item.transform.parent)).Append(">> ");
                if (item.transform.position.y > highest) { highest = item.transform.position.y; peak = item.transform.position; peakT = t; peakVel = item.GetComponent<Rigidbody>() != null ? item.GetComponent<Rigidbody>().linearVelocity : Vector3.zero; }
                t += Time.deltaTime;
                yield return null;
            }
            Assert.GreaterOrEqual(lowest, floorY - 0.03f, item.name + " went through the floor (lowest " + lowest.ToString("F3") + ")");
            Assert.LessOrEqual(highest, releasedY + 0.1f, item.name + " was launched upward on release: from " + start.ToString("F2") + " peak " + peak.ToString("F2") +
                " at t=" + peakT.ToString("F2") + " vel " + peakVel.ToString("F1") + " now " + item.transform.position.ToString("F2") + " parent " + Path(item.transform.parent) + " EVENTS " + events + " | " + (trace.Length > 3000 ? trace.ToString(0, 3000) : trace.ToString()));
            Assert.Less(item.transform.position.y, releasedY - 0.02f, item.name + " did not fall");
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
        public static Vector3? ClearDropSpot(float floorY, Vector3 size, Vector3[] avoid = null, float avoidRadius = 0f)
        {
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
                    if (near) continue;
                    Vector3 half = size * 0.5f + new Vector3(0.08f, 0.04f, 0.08f);
                    Vector3 c = p + Vector3.up * (half.y + 0.03f); // bottom 3 cm above the floor slab
                    if (Physics.CheckBox(c, half, Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) continue;
                    Vector3 hand = new Vector3(p.x, floorY + 0.95f, p.z);
                    if (Physics.Linecast(head, hand, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(c, Vector3.down, size.y, ~0, QueryTriggerInteraction.Ignore)) continue; // real floor under it
                    return p;
                }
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

        /// <summary>Floor height under a point (ignores the player, NPCs and triggers).</summary>
        public static float FloorUnder(Vector3 p)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 4f, Body.EnvironmentMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(Body.transform)) continue;
                var rb = h.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                if (h.point.y > best && h.point.y <= p.y + 0.4f) best = h.point.y;
            }
            return best;
        }
    }
}
