using System.Collections;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.FirstAid;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.Tests
{
    /// <summary>
    /// V4 interaction parity, VR inputs only (scripted hand poses, grip / trigger, fingertip pokes): doors (back-of-hand
    /// heat check, grip the handle and swing, palm push), the phone (dial 198, six call items, hang up), the AED
    /// (lid, ON, pads on the chest incl. swapped pads, shock), victim gestures (response, breathing, pulse, recovery
    /// position, two-hand CPR), dragging a victim, and the colleague radial menu.
    /// </summary>
    public class VRInteractionTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static bool Logged(string code)
        {
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++) if (log[i].Code == code) return true;
            return false;
        }

        static IEnumerator Settle()
        {
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase != ScenarioPhase.Idle, 3f);
            yield return VRTestRig.Wait(0.4f);
        }

        /// <summary>Stand <paramref name="distance"/> m from a point, on the side the player is on, facing it.</summary>
        static IEnumerator StandFacing(Vector3 target, float distance, float tolerance = 0.3f)
        {
            Vector3 from = VRTestRig.Head.position - target; from.y = 0f;
            if (from.sqrMagnitude < 1e-3f) from = Vector3.back;
            Vector3 p = target + from.normalized * distance;
            float floor = VRTestRig.FloorUnder(new Vector3(p.x, target.y + 0.5f, p.z));
            if (float.IsNegativeInfinity(floor)) floor = VRTestRig.Body.transform.position.y;
            var trace = new System.Text.StringBuilder();
            {
                Vector3 fwd = -from; float yaw = Quaternion.LookRotation(fwd.normalized).eulerAngles.y;
                VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
                VRTestRig.Body.WarpHeadTo(new Vector3(p.x, floor, p.z), yaw);
                trace.Append(" warp→").Append(VRTestRig.Head.position.ToString("F2"));
                for (int f = 0; f < 14; f++)
                {
                    yield return null;
                    trace.Append(" f").Append(f).Append(':').Append(VRTestRig.Head.position.ToString("F2")).Append(" push").Append(VRTestRig.Body.LastPushBack.ToString("F2"))
                         .Append(VRTestRig.Body.LastPushedBy != null ? " by " + VRTestRig.Path(VRTestRig.Body.LastPushedBy.transform) : "");
                }
            }
            yield return VRTestRig.Wait(0.2f);
            Vector3 h = VRTestRig.Head.position;
            // Nudged by furniture: still look straight at the target.
            Vector3 look = target - h; look.y = 0f;
            if (look.sqrMagnitude > 1e-4f)
            {
                Vector3 hf = VRTestRig.Head.forward; hf.y = 0f;
                float turn = Vector3.SignedAngle(hf, look, Vector3.up);
                VRTestRig.SetHead(VRTestRig.Head.localPosition, new Vector3(0f, VRTestRig.Head.localEulerAngles.y + turn, 0f));
            }
            if (new Vector2(h.x - p.x, h.z - p.z).magnitude >= tolerance)
            {
                var sb = new System.Text.StringBuilder();
                Vector3 f0 = new Vector3(p.x, floor + 0.3f, p.z), f1 = new Vector3(p.x, floor + 1.5f, p.z);
                foreach (var c in Physics.OverlapCapsule(f0, f1, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                    sb.Append(' ').Append(VRTestRig.Path(c.transform)).Append(" L").Append(c.gameObject.layer).Append(c.attachedRigidbody != null ? (c.attachedRigidbody.isKinematic ? "(kin)" : "(dyn)") : "");
                Assert.Fail("could not stand at " + p.ToString("F2") + " (floor " + floor.ToString("F2") + "): head ended at " + h.ToString("F2") +
                            ", rig at " + VRTestRig.Body.transform.position.ToString("F2") + "; colliders there:" + sb + " | trace" + trace);
            }
        }

        /// <summary>Screenshot with the head turned to look at a point (the player glancing down at the work), then turned back.</summary>
        internal static IEnumerator ShotLooking(string name, Vector3 at)
        {
            var head = VRTestRig.Head;
            Quaternion keep = head.localRotation;
            Vector3 dir = at - head.position;
            if (dir.sqrMagnitude > 1e-4f)
            {
                Vector3 local = head.parent != null ? head.parent.InverseTransformDirection(dir) : dir;
                head.localRotation = Quaternion.LookRotation(local, Vector3.up);
            }
            yield return null;
            yield return ScenarioPlayTests.Shot(name, VRTestRig.Origin.Camera);
            head.localRotation = keep;
            yield return null;
        }

        /// <summary>Moves a hand (pointing pose) so its index fingertip comes from 3 cm in front of a button and presses it.</summary>
        internal static IEnumerator PokeButton(VRHand hand, VRPokeButton b)
        {
            hand.GripOverride = 1f;
            hand.TriggerOverride = 0f;
            Vector3 n = b.transform.forward;
            Vector3 face = b.Face;
            int before = b.Presses;
            Vector3 startFace = face;
            for (int f = 0; f <= 24 && b.Presses == before; f++)
            {
                float d = Mathf.Lerp(0.03f, -0.004f, f / 20f);
                hand.Tracked.rotation = Quaternion.LookRotation(-n, Vector3.up);
                Vector3 offset = hand.IndexTip.position - hand.transform.position;
                hand.Tracked.position = face + n * d - offset;
                hand.SnapToTracked();
                yield return null;
            }
            // Back off so the next key starts from its front again.
            hand.Tracked.position += n * 0.04f;
            hand.SnapToTracked();
            yield return null;
            Assert.Greater(b.Presses, before, "fingertip did not press " + b.name + " (enabled=" + (b.Enabled == null || b.Enabled()) + ") blocked=" + hand.Blocked +
                " tip→face " + Vector3.Distance(hand.IndexTip.position, b.Face).ToString("F3") + " face moved " + Vector3.Distance(startFace, b.Face).ToString("F3") +
                " tipLocal " + b.transform.InverseTransformPoint(hand.IndexTip.position).ToString("F3") + " hand→tracked " + Vector3.Distance(hand.transform.position, hand.Tracked.position).ToString("F3"));
        }

        /// <summary>Holds a hand still with its palm at <paramref name="p"/> (grip closed or open).</summary>
        static void PalmAt(VRHand hand, Vector3 p, Quaternion rot, bool grip)
        {
            hand.Tracked.rotation = rot;
            hand.Tracked.position += p - hand.PalmPosition;
            hand.SnapToTracked();
            hand.GripOverride = grip ? 1f : 0f;
        }

        static IEnumerator Hold(System.Action perFrame, float seconds)
        {
            float t = 0f;
            while (t < seconds) { perFrame(); t += Time.deltaTime; yield return null; }
        }

        // ------------------------------------------------------------------ doors

        static FireDoor ClosedDoorNear(Vector3 p)
        {
            FireDoor best = null; float bd = float.MaxValue;
            foreach (var d in Object.FindObjectsByType<FireDoor>())
            {
                if (d.IsOpen || d.Hinge == null || d.Handle == null) continue;
                float dist = (d.transform.position - p).sqrMagnitude;
                if (dist < bd) { bd = dist; best = d; }
            }
            return best;
        }

        [UnityTest]
        public IEnumerator Door_BackOfHandHeatCheck_GripHandleSwing_PalmPush()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var door = ClosedDoorNear(VRTestRig.Head.position);
            Assert.IsNotNull(door, "no closed door with a handle");
            Vector3 handle = door.Handle.position;
            yield return StandFacing(handle, 0.55f);
            var right = VRHand.Right;
            Assert.IsNotNull(right.GetComponent<VRDoorHands>(), "VR hands have no door behaviour");

            // 1. Back of the hand on the leaf for 1 s (never pointing a ray at it).
            // Aim at the leaf itself (the handle sits off the leaf face), on the player's side, a hand above the handle.
            Collider leaf = null;
            foreach (var c in door.GetComponentsInChildren<Collider>()) if (!c.isTrigger && (leaf == null || c.name == "Leaf")) leaf = c;
            Assert.IsNotNull(leaf, "door has no solid leaf collider");
            Vector3 eye = VRTestRig.Head.position; eye.y = handle.y + 0.25f;
            Vector3 spot = Vector3.zero, into = Vector3.forward;
            System.Action aim = () =>
            {
                // Middle of the leaf face on the player's side (clear of the frame and the wall), a hand above the handle.
                Vector3 n = leaf.transform.forward, c = leaf.bounds.center; float half = 0.02f;
                if (leaf is BoxCollider bc)
                {
                    Vector3 sz = Vector3.Scale(bc.size, leaf.transform.lossyScale);
                    int axis = sz.x <= sz.y && sz.x <= sz.z ? 0 : sz.y <= sz.z ? 1 : 2;
                    n = axis == 0 ? leaf.transform.right : axis == 1 ? leaf.transform.up : leaf.transform.forward;
                    c = leaf.transform.TransformPoint(bc.center);
                    half = Mathf.Abs(sz[axis]) * 0.5f;
                }
                n.y = 0f; n.Normalize();
                if (Vector3.Dot(eye - c, n) < 0f) n = -n;            // toward the player
                spot = new Vector3(c.x, handle.y + 0.25f, c.z) + n * half;
                into = -n;
            };
            yield return Hold(() =>
            {
                aim();                                                 // the leaf may still be settling on its closer
                right.GripOverride = 0f;
                right.Tracked.rotation = Quaternion.FromToRotation(right.BackOfHand, into) * right.Tracked.rotation;
                Vector3 palmOffset = right.PalmPosition - right.transform.position;
                right.Tracked.position = spot - into * 0.03f - palmOffset;
                right.SnapToTracked();
            }, 1.3f);
            if (!door.CheckedRecently)
            {
                var sb = new System.Text.StringBuilder();
                Vector3 pp = right.PalmPosition + right.BackOfHand * 0.03f;
                foreach (var c in Physics.OverlapSphere(pp, 0.2f, ~0, QueryTriggerInteraction.Collide))
                    sb.Append(' ').Append(c.name).Append(c.isTrigger ? "(trig)" : "").Append(c.GetComponentInParent<FireDoor>() != null ? "(door)" : "")
                      .Append(" d=").Append(Vector3.Distance(c.ClosestPoint(pp), pp).ToString("F3"));
                var doorCols = new System.Text.StringBuilder();
                foreach (var c in door.GetComponentsInChildren<Collider>(true))
                    doorCols.Append(' ').Append(c.name).Append(c.enabled ? "" : "(off)").Append(c.isTrigger ? "(trig)" : "").Append(" L").Append(c.gameObject.layer)
                      .Append(" d=").Append(Vector3.Distance(c.ClosestPoint(pp), pp).ToString("F3"));
                Assert.Fail("back of the hand on the door did not check its heat: palm " + right.PalmPosition + " tracked " + right.Tracked.position +
                            " back " + right.BackOfHand + " into " + into + " spot " + spot + " held=" + (right.Held != null) + " blocked=" + right.Blocked +
                            " near:" + sb + " | door cols:" + doorCols + " | leaf " + leaf.GetType().Name + " bounds " + leaf.bounds.center.ToString("F2") + "/" + leaf.bounds.size.ToString("F2") +
                            " leafT " + leaf.transform.position.ToString("F2") + " open=" + door.IsOpen + " eye " + eye.ToString("F2"));
            }
            Assert.IsTrue(Logged(EquipCodes.DoorChecked));

            // 2. Grip the handle and swing the leaf open around the hinge.
            yield return VRTestRig.GrabWith(right, door, door.Handle, () => door.DriverHand != null);
            Vector3 hinge = door.Hinge.position;
            float sign = Mathf.Sign(door.OpenAngleSigned);
            Vector3 start = right.Tracked.position;
            for (int f = 1; f <= 40; f++)
            {
                Vector3 r = Quaternion.AngleAxis(sign * 45f * f / 40f, door.Hinge.up) * (start - hinge);
                right.Tracked.position = hinge + r;
                yield return null;
            }
            yield return VRTestRig.Wait(0.2f);
            Assert.IsTrue(door.IsOpen, "swinging the handle did not open the door (open " + door.OpenAmount01.ToString("F2") + ")");
            Assert.Greater(door.OpenAmount01, 0.3f, "leaf did not follow the hand");
            VRTestRig.Grip(right, false);
            right.GripOverride = 0f;
            yield return VRTestRig.Wait(0.3f);
            Assert.IsNull(door.DriverHand, "door still driven after letting go");

            // 3. Push: a palm push the way the leaf swings opens a closed door; pulling does not.
            var other = ClosedDoorNear(VRTestRig.Head.position);
            Assert.IsNotNull(other);
            var who = XRInteractableBridge.For(right.GrabInteractor);
            other.PushOpen(who, -other.SwingDirection);
            Assert.IsFalse(other.IsOpen, "a pull-side push opened the door");
            other.PushOpen(who, other.SwingDirection);
            Assert.IsTrue(other.IsOpen, "palm push did not open the door");
        }

        // ------------------------------------------------------------------ phone

        [UnityTest]
        public IEnumerator Phone_FromChestPocket_Dial198_GiveSixItems_HangUp()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var phone = VRPhone.Instance;
            Assert.IsNotNull(phone, "no VR phone");
            Assert.IsTrue(phone.Grab.isSelected, "phone not in the chest pocket");
            var call = EmergencyCall.Instance;
            Assert.IsNotNull(call);

            // Left hand takes it from the pocket and holds it up, screen to the eyes.
            var left = VRHand.Left; var right = VRHand.Right;
            VRTestRig.PlaceGrabPoint(left, phone.Grab.attachTransform.position, left.Tracked.rotation);
            yield return VRTestRig.Until(() => left.GrabInteractor.IsHovering(phone.Grab), 1f);
            VRTestRig.Grip(left, true);
            yield return VRTestRig.Until(() => phone.Grab.isSelected && phone.Grab.firstInteractorSelecting == (UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)left.GrabInteractor, 1.5f);
            Assert.AreSame(left.GrabInteractor, phone.Grab.firstInteractorSelecting, "left hand did not take the phone");
            var head = VRTestRig.Head;
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            left.Tracked.position = head.position + f * 0.32f - Vector3.up * 0.18f - Vector3.Cross(Vector3.up, f) * 0.05f;
            yield return VRTestRig.Wait(0.3f);
            // Turn the phone so the keypad faces the eyes (rotate the hand around the grip).
            for (int i = 0; i < 10; i++)
            {
                Vector3 toEye = (head.position - phone.transform.position).normalized;
                left.Tracked.rotation = Quaternion.FromToRotation(phone.transform.forward, toEye) * left.Tracked.rotation;
                yield return null;
            }
            yield return VRTestRig.Wait(0.2f);

            yield return PokeButton(right, phone.Key("1"));
            yield return PokeButton(right, phone.Key("9"));
            yield return PokeButton(right, phone.Key("8"));
            Assert.AreEqual("198", phone.Number, "keypad digits");
            yield return PokeButton(right, phone.CallKey);
            Assert.IsTrue(call.Connected, "198 not connected");
            Assert.AreEqual("198", call.Dialled);
            Assert.IsTrue(Logged("FA_CALL_198"));
            StringAssert.Contains("haut-parleur", phone.ScreenText);
            for (int i = 1; i <= 6; i++) yield return PokeButton(right, phone.Key(i.ToString()));
            Assert.AreEqual(6, call.ItemsGiven, "call items given by keypad");
            yield return VRTestRig.Wait(0.2f);
            yield return ScenarioPlayTests.Shot("VR_Phone", VRTestRig.Origin.Camera);
            yield return PokeButton(right, phone.HangKey);
            Assert.IsTrue(call.Completed, "hang-up key did not end the call");
            Assert.IsTrue(Logged("FA_CALL_DONE"));
        }

        // ------------------------------------------------------------------ AED

        static IEnumerator OpenAedWithPads(AedUnit aed, Victim v)
        {
            // AED on the floor beside the victim's chest.
            var hands = aed.GetComponent<VRAedHands>();
            Assert.IsNotNull(hands, "AED has no VR hands behaviour");
            var lid = aed.GetComponentInChildren<VRLidHandle>(true);
            Assert.IsNotNull(lid, "AED lid has no grip");
            Vector3 chest = VRAedHands.Site(v, 0);
            yield return StandFacing(chest, 0.55f);
            Vector3 side = Vector3.Cross(Vector3.up, (chest - VRTestRig.Head.position)).normalized;
            var rb = aed.GetComponent<Rigidbody>();
            float floor = VRTestRig.FloorUnder(chest + Vector3.up * 0.3f);
            aed.transform.SetPositionAndRotation(new Vector3(chest.x, floor, chest.z) + side * 0.45f - (chest - VRTestRig.Head.position).normalized * 0.25f, Quaternion.LookRotation(-side));
            if (rb != null) { rb.position = aed.transform.position; rb.linearVelocity = Vector3.zero; }
            Vector3 placed = aed.transform.position;
            yield return VRTestRig.Wait(0.4f);
            var lidCol = lid.GetComponent<Collider>();
            Assert.Less(Vector3.Distance(lidCol.bounds.center, aed.transform.position), 0.6f,
                "AED lid grip is away from the AED: aed " + aed.transform.position + " (placed " + placed + ", kinematic=" + (rb != null && rb.isKinematic) +
                ") lid " + lid.transform.position + " collider " + lidCol.bounds.center + " enabled=" + lidCol.enabled + " head " + VRTestRig.Head.position +
                " chest " + chest + " floor " + floor + " parent " + VRTestRig.Path(aed.transform));

            // Lift the lid by its front edge.
            var right = VRHand.Right;
            var lidXr = lid.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
            yield return VRTestRig.GrabWith(right, null, lid.transform, () => lidXr.isSelected);
            for (int f = 1; f <= 10; f++) { right.Tracked.position += Vector3.up * 0.01f; yield return null; }
            yield return VRTestRig.Wait(0.2f);
            Assert.IsTrue(aed.IsOpen, "lifting the lid did not open the AED");
            VRTestRig.Grip(right, false);
            yield return VRTestRig.Wait(0.3f);
            yield return PokeButton(right, hands.OnButton);
            Assert.IsTrue(Logged("FA_AED_POWER") || Logged("FA_AED_OPENED"));
            yield return VRTestRig.Until(() => hands.Pad(0) != null, 0.5f);
            Assert.IsNotNull(hands.Pad(0), "no pads to peel off");
        }

        static IEnumerator LayPad(VRHand hand, VRAedHands.AedPad pad, Vector3 site, Vector3 anterior)
        {
            var g = pad.grab;
            VRTestRig.PlaceGrabPoint(hand, g.transform.position, hand.Tracked.rotation);
            yield return VRTestRig.Until(() => hand.GrabInteractor.IsHovering(g), 1f);
            VRTestRig.Grip(hand, true);
            yield return VRTestRig.Until(() => g.isSelected, 1f);
            Assert.IsTrue(g.isSelected, "could not peel " + g.name);
            Vector3 off = g.transform.position - hand.GripAttach.position;
            for (int f = 1; f <= 20; f++)
            {
                hand.Tracked.position += ((site + anterior * 0.02f) - off - hand.GripAttach.position) * 0.35f;
                yield return null;
            }
            yield return VRTestRig.Wait(0.2f);
            VRTestRig.Grip(hand, false);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreNotEqual(-1, pad.placedOn, g.name + " did not stick on the chest (" + Vector3.Distance(g.transform.position, site).ToString("F2") + " m from the site): pad " +
                g.transform.position.ToString("F2") + " site " + site.ToString("F2") + " grip " + hand.GripAttach.position.ToString("F2") + " tracked " + hand.Tracked.position.ToString("F2") +
                " palm " + hand.PalmPosition.ToString("F2") + " blocked=" + hand.Blocked + " selected=" + g.isSelected + " kinematic=" + (g.GetComponent<Rigidbody>() != null && g.GetComponent<Rigidbody>().isKinematic));
            hand.Tracked.position += Vector3.up * 0.25f;
            yield return null;
        }

        static void Arrest(Victim v)
        {
            v.Vitals.Rhythm = Rhythm.VentricularFibrillation;
            v.Vitals.Consciousness = Avpu.Unresponsive;
            v.Vitals.RespRate = 0f;
        }

        [UnityTest]
        public IEnumerator Aed_LidOnPadsByHand_ShockByPoke()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var v = FirstAidDirector.Instance.SmokeVictim;
            Arrest(v);
            var aed = Object.FindAnyObjectByType<AedUnit>();
            Assert.IsNotNull(aed);
            yield return OpenAedWithPads(aed, v);
            var hands = aed.GetComponent<VRAedHands>();
            var left = VRHand.Left; var right = VRHand.Right;
            yield return LayPad(right, hands.Pad(0), VRAedHands.Site(v, 0), VRAedHands.Anterior(v));
            yield return LayPad(left, hands.Pad(1), VRAedHands.Site(v, 1), VRAedHands.Anterior(v));
            Assert.IsTrue(v.AedAttached, "both pads on: AED not attached");
            Assert.IsFalse(Logged("FA_AED_PADS_SWAPPED"), "correct pads flagged as swapped");
            yield return ShotLooking("VR_AED", (VRAedHands.Site(v, 0) + aed.transform.position) * 0.5f);
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => aed.ShockReady, 10f);
            Time.timeScale = 1f;
            Assert.IsTrue(aed.ShockReady, "AED did not advise a shock for VF");
            // Hands off the victim (the left one still rests on its pad), then press the flashing button.
            left.GripOverride = 0f;
            VRTestRig.PlaceHand(left, new Vector3(-0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
            yield return null;
            Assert.IsFalse(VRAedHands.TouchesBody(v, left.PalmPosition), "left hand still on the victim at " + left.PalmPosition.ToString("F2"));
            yield return PokeButton(right, hands.ShockButton);
            Assert.IsTrue(Logged("FA_AED_SHOCK"), "poke did not deliver the shock");
            Assert.IsFalse(Logged("FA_AED_TOUCHING"), "pressing from beside the AED counted as touching the victim: left " + left.PalmPosition.ToString("F2") +
                           " right " + right.PalmPosition.ToString("F2"));
        }

        [UnityTest]
        public IEnumerator Aed_SwappedPads_WorkButAreLogged()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var v = FirstAidDirector.Instance.SmokeVictim;
            Arrest(v);
            var aed = Object.FindAnyObjectByType<AedUnit>();
            yield return OpenAedWithPads(aed, v);
            var hands = aed.GetComponent<VRAedHands>();
            yield return LayPad(VRHand.Right, hands.Pad(0), VRAedHands.Site(v, 1), VRAedHands.Anterior(v));
            yield return LayPad(VRHand.Left, hands.Pad(1), VRAedHands.Site(v, 0), VRAedHands.Anterior(v));
            Assert.IsTrue(v.AedAttached, "swapped pads must still let the AED analyse");
            Assert.IsTrue(Logged("FA_AED_PADS_SWAPPED"), "swapped pads not logged");
        }

        // ------------------------------------------------------------------ victim gestures

        static Transform Bone(Victim v, HumanBodyBones b)
        {
            var root = v.transform.parent != null ? v.transform.parent : v.transform;
            var a = root.GetComponentInChildren<Animator>();
            Assert.IsTrue(a != null && a.isHuman, v.name + " has no humanoid Animator");
            return a.GetBoneTransform(b);
        }

        [UnityTest]
        public IEnumerator Victim_ResponseBreathingPulse_RecoveryPosition_ByHands()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var v = FirstAidDirector.Instance.SmokeVictim;
            Assert.IsNotNull(v.GetComponent<VictimVRGestures>(), "victim has no VR gestures");
            v.Vitals.Consciousness = Avpu.Pain; v.Vitals.Rhythm = Rhythm.Sinus; v.Vitals.RespRate = 12f;
            Vector3 chest = Bone(v, HumanBodyBones.Chest).position;
            yield return StandFacing(chest, 0.5f);
            var left = VRHand.Left; var right = VRHand.Right;
            var down = Quaternion.LookRotation(Vector3.down, VRTestRig.Head.forward);

            // Shake a shoulder.
            var sh = Bone(v, HumanBodyBones.RightUpperArm);
            yield return Hold(() => PalmAt(right, sh.position, down, true), 0.7f);
            Assert.IsTrue(v.ResponseChecked, "gripping the shoulder did not check the response");
            right.GripOverride = 0f;

            // Lean over the face (look, listen, feel).
            var face = Bone(v, HumanBodyBones.Head);
            VRTestRig.SetHead(VRTestRig.Origin.CameraFloorOffsetObject.transform.InverseTransformPoint(face.position + Vector3.up * 0.25f), new Vector3(80f, 0f, 0f));
            yield return VRTestRig.Wait(1.4f);
            Assert.IsTrue(Logged("FA_ORDER") || v.CheckProgress > 0f || v.BreathingChecked || v.AirwayOpen, "leaning over the face did not start the breathing check");
            VRTestRig.SetHead(new Vector3(0f, 1.1f, 0f), new Vector3(40f, 0f, 0f));
            yield return VRTestRig.Wait(0.2f);

            // Two fingers on the wrist: pulse.
            var wrist = Bone(v, HumanBodyBones.LeftHand);
            yield return Hold(() =>
            {
                right.GripOverride = 1f; right.TriggerOverride = 0f; // pointing
                right.Tracked.position += wrist.position - right.IndexTip.position;
                right.SnapToTracked();
            }, 2.4f);
            Assert.IsTrue(Logged("FA_PULSE"), "fingertip on the wrist did not take the pulse");
            right.GripOverride = 0f;

            // Recovery position: far shoulder + hip, pull toward you.
            var far = Bone(v, HumanBodyBones.LeftUpperArm);
            var hip = Bone(v, HumanBodyBones.Hips);
            if ((far.position - VRTestRig.Head.position).sqrMagnitude < (sh.position - VRTestRig.Head.position).sqrMagnitude) far = sh;
            Vector3 toMe = VRTestRig.Head.position - hip.position; toMe.y = 0f; toMe.Normalize();
            Vector3 a0 = far.position, b0 = hip.position;
            yield return Hold(() => { PalmAt(left, a0, down, true); PalmAt(right, b0, down, true); }, 0.3f);
            for (int f = 1; f <= 20; f++)
            {
                PalmAt(left, a0 + toMe * 0.25f * f / 20f, down, true);
                PalmAt(right, b0 + toMe * 0.25f * f / 20f, down, true);
                yield return null;
            }
            yield return VRTestRig.Wait(0.2f);
            if (!v.InRecoveryPosition)
            {
                string H(VRHand h) => h.name + " grip=" + h.Grip.ToString("F2") + " held=" + (h.Held != null ? h.Held.transform.name : "-") + " palm=" + h.PalmPosition.ToString("F2") +
                    " dSh=" + Mathf.Min(Vector3.Distance(h.PalmPosition, Bone(v, HumanBodyBones.LeftUpperArm).position), Vector3.Distance(h.PalmPosition, Bone(v, HumanBodyBones.RightUpperArm).position)).ToString("F2") +
                    " dHip=" + Vector3.Distance(h.PalmPosition, Bone(v, HumanBodyBones.Hips).position).ToString("F2");
                Assert.Fail("shoulder + hip pull did not roll the victim into the recovery position: " + H(left) + " | " + H(right) +
                            " breathing=" + v.Vitals.Breathing + " avpu=" + v.Vitals.Consciousness + " a0=" + a0.ToString("F2") + " b0=" + b0.ToString("F2") +
                            " hipNow=" + hip.position.ToString("F2") + " head=" + VRTestRig.Head.position.ToString("F2") + " dragging=" + v.GetComponent<VictimVRGestures>().Dragging);
            }
            Assert.IsTrue(Logged("FA_RECOVERY_POSITION"));
        }

        [UnityTest]
        public IEnumerator Victim_TwoHandCPR_CompressionsFromHandMotion()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var v = FirstAidDirector.Instance.SmokeVictim;
            Arrest(v);
            v.Perform(FirstAidAction.CheckResponse);
            v.Perform(FirstAidAction.CheckBreathing);
            Time.timeScale = 6f;
            yield return VRTestRig.Until(() => v.BreathingChecked, 14f);
            Time.timeScale = 1f;
            Assert.IsTrue(v.Available(FirstAidAction.CPR), "CPR not available");
            Vector3 chest = Bone(v, HumanBodyBones.Chest).position;
            yield return StandFacing(chest, 0.45f);
            var left = VRHand.Left; var right = VRHand.Right;
            var down = Quaternion.LookRotation(Vector3.down, VRTestRig.Head.forward);
            Vector3 top = chest + Vector3.up * 0.06f;
            yield return Hold(() => { PalmAt(left, top + Vector3.up * 0.01f, down, false); PalmAt(right, top, down, false); }, 0.5f);
            Assert.IsTrue(v.CprActive, "both palms on the chest did not start CPR");
            // 12 pushes, 5 cm deep, ~110 / min.
            for (int i = 0; i < 12; i++)
            {
                for (int f = 0; f < 8; f++)
                {
                    float y = Mathf.Sin(f / 8f * Mathf.PI) * -0.05f;
                    PalmAt(left, top + Vector3.up * (0.01f + y), down, false);
                    PalmAt(right, top + Vector3.up * y, down, false);
                    yield return new WaitForSeconds(0.55f / 16f);
                }
            }
            Assert.GreaterOrEqual(v.Compressions, 10, "hand pushes did not count as compressions");
        }

        [UnityTest]
        public IEnumerator Victim_DragToSafety_BothHandsOnShoulders()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            var v = FirstAidDirector.Instance.SmokeVictim;
            var g = v.GetComponent<VictimVRGestures>();
            Vector3 head = Bone(v, HumanBodyBones.Head).position;
            yield return StandFacing(head, 0.5f);
            var left = VRHand.Left; var right = VRHand.Right;
            var down = Quaternion.LookRotation(Vector3.down, VRTestRig.Head.forward);
            Transform ls = Bone(v, HumanBodyBones.LeftUpperArm), rs = Bone(v, HumanBodyBones.RightUpperArm);
            Transform root = v.transform.parent != null ? v.transform.parent : v.transform;
            Vector3 start = root.position;
            yield return Hold(() => { PalmAt(left, ls.position, down, true); PalmAt(right, rs.position, down, true); }, 0.5f);
            Assert.IsTrue(g.Dragging, "two-hand shoulder grip did not start the drag");
            Vector3 back = VRTestRig.Head.position - head; back.y = 0f; back.Normalize();
            Vector3 l0 = left.PalmPosition, r0 = right.PalmPosition;
            for (int f = 1; f <= 40; f++)
            {
                PalmAt(left, l0 + back * 0.8f * f / 40f, down, true);
                PalmAt(right, r0 + back * 0.8f * f / 40f, down, true);
                yield return null;
            }
            left.GripOverride = 0f; right.GripOverride = 0f;
            yield return VRTestRig.Wait(0.2f);
            float moved = Vector3.Distance(new Vector3(root.position.x, 0f, root.position.z), new Vector3(start.x, 0f, start.z));
            Assert.Greater(moved, 0.5f, "victim did not follow the hands");
            Assert.IsFalse(g.Dragging);
        }

        // ------------------------------------------------------------------ colleagues

        [UnityTest]
        public IEnumerator Npc_RadialMenu_FollowMe_ByFingertip()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            NpcInteraction npc = null;
            foreach (var n in Object.FindObjectsByType<NpcInteraction>()) if (n.CanInteract(null)) { npc = n; break; }
            Assert.IsNotNull(npc, "no colleague to talk to");
            var agent = npc.GetComponent<NpcAgent>();
            yield return StandFacing(npc.transform.position + Vector3.up * 1.2f, 0.9f, 0.8f);
            // Hands down at the sides, rays at the floor: the radial follows the gaze, not a stray ray on another colleague.
            System.Action handsDown = () =>
            {
                VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
                VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
                VRHand.Left.SnapToTracked(); VRHand.Right.SnapToTracked();
            };
            float waited = 0f;
            System.Func<bool> ready = () => VRNpcRadial.Instance != null && VRNpcRadial.Instance.Visible && VRNpcRadial.Instance.Target != null &&
                                            Vector3.Distance(VRNpcRadial.Instance.Target.transform.position, npc.transform.position) < 2.5f;
            while (waited < 3f && !ready()) { handsDown(); waited += Time.deltaTime; yield return null; }
            var radial = VRNpcRadial.Instance;
            Assert.IsNotNull(radial, "no colleague radial");
            Assert.IsTrue(radial.Visible, "radial did not appear when facing a colleague");
            // Colleagues stand in groups: the radial targets whoever is closest in view, which must be one near the one we faced.
            Assert.IsNotNull(radial.Target);
            Assert.Less(Vector3.Distance(radial.Target.transform.position, npc.transform.position), 2.5f, "radial targets a colleague we are not facing: " + radial.Target.name +
                " at " + radial.Target.transform.position.ToString("F2") + " hovered=" + radial.Target.IsHovered + " by " + (radial.Target.HoverInteractor != null ? radial.Target.HoverInteractor.Kind.ToString() : "-") +
                "; faced " + npc.name + " at " + npc.transform.position.ToString("F2") + "; head " + VRTestRig.Head.position.ToString("F2") + " fwd " + VRTestRig.Head.forward.ToString("F2"));
            agent = radial.Target.GetComponent<NpcAgent>();
            yield return ShotLooking("VR_NpcRadial", radial.FollowButton.transform.position);
            yield return PokeButton(VRHand.Right, radial.FollowButton);
            yield return VRTestRig.Wait(0.3f);
            Assert.IsTrue(agent.WasInstructed, "radial 'follow me' did not instruct the colleague");
        }
    }
}
