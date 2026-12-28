using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.Fire;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.Tests
{
    /// <summary>
    /// V3 equipment by hand, VR inputs only (scripted controller poses + XRI grip / trigger + A/X): call point by
    /// fingertip poke and by punch, extinguisher PASS (bracket, pin pulled by the other hand, hose in the second hand,
    /// squeeze, sweep), wrong agent penalty, two-corner fire blanket, kit lid lifted by hand, gloves pulled on, belt
    /// socket, A/X secondary, and every grabbable dropped never falls through the floor.
    /// </summary>
    public class VREquipmentTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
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

        static IEnumerator Burning(FuelObject fuel, float seconds)
        {
            Time.timeScale = 4f;
            var r = ScenarioRunner.Instance;
            yield return VRTestRig.Until(() => r.Phase == ScenarioPhase.Running, 20f);
            var fs = FireSystem.Instance;
            yield return VRTestRig.Until(() => fs.Sim.State(fuel.FirstNode) == NodeState.Burning, seconds);
            Time.timeScale = 1f;
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(fuel.FirstNode), fuel.name + " did not ignite");
        }

        static FuelObject Fuel(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name + " missing");
            return go.GetComponent<FuelObject>();
        }

        /// <summary>Stand <paramref name="distance"/> m from a point, on the side the player is on, facing it.</summary>
        static IEnumerator StandFacing(Vector3 target, float distance)
        {
            Vector3 from = VRTestRig.Head.position - target; from.y = 0f;
            if (from.sqrMagnitude < 1e-3f) from = Vector3.back;
            Vector3 p = target + from.normalized * distance;
            float floor = VRTestRig.FloorUnder(new Vector3(p.x, target.y + 0.5f, p.z));
            if (float.IsNegativeInfinity(floor)) floor = VRTestRig.Body.transform.position.y;
            yield return VRTestRig.StandAt(new Vector3(p.x, floor, p.z), -from);
            yield return VRTestRig.Wait(0.2f);
        }

        /// <summary>Moves a hand so its index fingertip (poke point) goes through <paramref name="target"/> along <paramref name="dir"/>.</summary>
        static IEnumerator PokeThrough(VRHand hand, Vector3 target, Vector3 dir)
        {
            Transform tip = hand.PokeInteractor.attachTransform;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
            // From 10 cm in front of the control to its back face (XRI selects when the tip has pushed through the
            // collider's depth along the poke axis), then hold a few frames.
            float back = 0.02f;
            var hits = Physics.RaycastAll(target + dir * 0.3f, -dir, 0.35f, ~0, QueryTriggerInteraction.Collide);
            foreach (var h in hits) back = Mathf.Max(back, 0.3f - h.distance > 0f && h.collider.bounds.Contains(target) ? Vector3.Dot(h.collider.bounds.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z))) + 0.01f : back);
            for (int f = 0; f <= 40; f++)
            {
                float d = Mathf.Lerp(-0.1f, back, Mathf.Min(1f, f / 30f));
                hand.Tracked.rotation = rot;
                Vector3 offset = tip.position - hand.transform.position;
                hand.Tracked.position = target + dir * d - offset;
                yield return null;
            }
        }

        // ------------------------------------------------------------------ call point

        [UnityTest]
        public IEnumerator CallPoint_IndexPoke_ThenPunch()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var cp = Object.FindAnyObjectByType<CallPoint>();
            Assert.IsNotNull(cp);
            yield return VRTestRig.StandInFrontOf(cp.transform, 0.45f);
            Assert.IsNotNull(cp.GetComponent<UnityEngine.XR.Interaction.Toolkit.Filtering.XRPokeFilter>(), "call point has no poke filter");
            Vector3 into = (cp.GetComponentInChildren<Collider>().bounds.center - VRTestRig.Head.position); into.y = 0f; into.Normalize();
            var right = VRHand.Right;
            right.GripOverride = 1f; // pointing pose
            yield return PokeThrough(right, cp.GetComponentInChildren<Collider>().bounds.center, into);
            yield return VRTestRig.Until(() => cp.Activated, 0.5f);
            {
                var pk = right.PokeInteractor;
                var col = cp.GetComponentInChildren<Collider>();
                Vector3 tip = pk.attachTransform.position;
                var hov = new System.Text.StringBuilder();
                foreach (var h in pk.interactablesHovered) hov.Append(((Component)h).name).Append(' ');
                Assert.IsTrue(cp.Activated, "index poke did not break the glass: tip->surface " + Vector3.Distance(tip, col.ClosestPoint(tip)).ToString("F3") +
                    " inside=" + (col.ClosestPoint(tip) == tip) + " blocked=" + right.Blocked + " handToTracked=" + Vector3.Distance(right.transform.position, right.Tracked.position).ToString("F3") +
                    " pokeHover=[" + hov + "] pokeEnabled=" + pk.isActiveAndEnabled + " col=" + col.name + " trig=" + col.isTrigger + " layer=" + LayerMask.LayerToName(col.gameObject.layer));
            }
            Assert.IsTrue(Logged(EquipCodes.CallPoint));

            // Punch (left fist, 3 m/s).
            cp.ResetPoint();
            var left = VRHand.Left;
            left.GripOverride = 1f;
            Vector3 c = cp.GetComponentInChildren<Collider>().bounds.center;
            left.Tracked.SetPositionAndRotation(c - into * 0.35f, Quaternion.LookRotation(into));
            left.SnapToTracked();
            yield return null;
            for (int f = 0; f < 12 && !cp.Activated; f++)
            {
                left.Tracked.position = c - into * Mathf.Lerp(0.35f, -0.02f, f / 8f);
                yield return new WaitForFixedUpdate();
                yield return null;
            }
            Assert.IsTrue(cp.Activated, "punch did not break the glass (hand speed " + left.Velocity.magnitude.ToString("F2") + ")");
        }

        /// <summary>Walking or running up to a call point with a hand held out is not a punch; the arm's own speed still is.</summary>
        [UnityTest]
        public IEnumerator CallPoint_RunningIntoItWithAHandOut_IsNotAPunch()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var cp = Object.FindAnyObjectByType<CallPoint>();
            yield return VRTestRig.StandInFrontOf(cp.transform, 1.6f);
            var body = VRTestRig.Body;
            Vector3 c = cp.GetComponentInChildren<Collider>().bounds.center;
            Vector3 into = c - VRTestRig.Head.position; into.y = 0f; into.Normalize();
            var left = VRHand.Left;
            left.GripOverride = 1f;
            left.PokeInteractor.enabled = false; // the fist only, no fingertip
            foreach (float speed in new[] { 2.5f, 4f })
            {
                Vector3 start = body.transform.position;
                left.Tracked.SetPositionAndRotation(c - into * 1f, Quaternion.LookRotation(into));
                left.SnapToTracked();
                yield return VRTestRig.Wait(0.2f);
                float gone = 0f;
                while (gone < 1.02f)
                {
                    float step = Mathf.Min(speed * Time.deltaTime, 0.1f);
                    body.transform.position += into * step; // the stick moves the rig: head and hands together
                    gone += step;
                    yield return null;
                    Assert.IsFalse(cp.Activated, "moving at " + speed + " m/s with a hand out broke the glass");
                }
                Assert.Less(Vector3.Distance(left.transform.position, c), 0.2f, "the hand never reached the call point");
                yield return VRTestRig.Wait(0.2f);
                Assert.IsFalse(cp.Activated, "broken after stopping (" + speed + " m/s)");
                body.transform.position = start;
                yield return VRTestRig.Wait(0.2f);
            }
            // Same fist, standing still, the arm at 3 m/s: a punch.
            body.transform.position += into * 0.8f;
            left.Tracked.SetPositionAndRotation(c - into * 0.35f, Quaternion.LookRotation(into));
            left.SnapToTracked();
            yield return VRTestRig.Wait(0.2f);
            for (float d = 0.35f; d > -0.02f && !cp.Activated; d -= Mathf.Min(3f * Time.deltaTime, 0.05f))
            {
                left.Tracked.position = c - into * d;
                yield return null;
            }
            Assert.IsTrue(cp.Activated, "a real punch no longer breaks the glass");
        }

        // ------------------------------------------------------------------ extinguisher PASS

        static Extinguisher Water()
        {
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
                if (e.Agent == ExtinguishingAgent.Water && e.Definition != null && !e.Definition.unlimited && e.GetComponent<XRGrabInteractable>() != null) return e;
            return null;
        }

        /// <summary>Right hand carries <paramref name="ext"/> to <paramref name="fire"/>; left pulls the pin then holds the hose.</summary>
        static IEnumerator ArmAndAim(Extinguisher ext, Vector3 fire, float distance)
        {
            var right = VRHand.Right; var left = VRHand.Left;
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return VRTestRig.GrabWith(right, ext, ext.GripPoint);
            yield return StandFacing(fire, distance);
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(20f, 0f, 0f));
            VRTestRig.PlaceHand(right, new Vector3(0.22f, -0.55f, 0.25f), Vector3.zero);
            yield return VRTestRig.Wait(0.3f);

            // P: the other hand takes the ring and pulls it out.
            var pin = ext.PinPart;
            Assert.IsNotNull(pin, "no pin");
            yield return VRTestRig.GrabWith(left, pin, pin.transform);
            Assert.IsFalse(ext.PinPulled, "the pin came out without being pulled");
            Vector3 start = left.Tracked.position;
            for (int f = 1; f <= 20 && !ext.PinPulled; f++)
            {
                left.Tracked.position = start + (-VRTestRig.Head.right * 0.004f + Vector3.up * 0.002f) * f;
                yield return null;
            }
            Assert.IsTrue(ext.PinPulled, "pulling the ring 4+ cm did not pull the pin");
            yield return VRTestRig.Release(left, pin);
            yield return VRTestRig.Wait(0.3f);

            // Second hand on the hose.
            yield return VRTestRig.GrabWith(left, ext.HoseGrip, ext.HoseGrip.transform);
            VRTestRig.PlaceHand(left, new Vector3(-0.05f, -0.35f, 0.5f), Vector3.zero);
            yield return VRTestRig.Wait(0.3f);
        }

        /// <summary>A: turn the hose hand until the nozzle points at <paramref name="target"/>.</summary>
        static void AimHose(Extinguisher ext, Vector3 target)
        {
            var left = VRHand.Left;
            Vector3 want = (target - ext.Nozzle.position).normalized;
            Quaternion fix = Quaternion.FromToRotation(ext.Nozzle.forward, want);
            left.Tracked.rotation = Quaternion.Slerp(Quaternion.identity, fix, 0.5f) * left.Tracked.rotation;
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Extinguisher_PASS_ByHand_PutsOutTheBin()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var bin = Fuel("Fire_F1_WasteBin");
            yield return Burning(bin, 15f);
            var fs = FireSystem.Instance;
            var ext = Water();
            Assert.IsNotNull(ext, "no water extinguisher");
            Vector3 fireBase = bin.transform.position + Vector3.up * 0.15f;
            yield return ArmAndAim(ext, fireBase, 2.2f);

            // S: squeeze the lever (right trigger), S: sweep with the hose hand.
            var right = VRHand.Right;
            VRTestRig.Trigger(right, true);
            float t = 0f;
            bool shot = false;
            while (t < 40f && fs.Sim.State(bin.FirstNode) == NodeState.Burning)
            {
                Vector3 side = Vector3.Cross(Vector3.up, (fireBase - VRTestRig.Head.position).normalized);
                AimHose(ext, fireBase + side * Mathf.Sin(t * 3f) * 0.2f);
                if (!shot && t > 0.35f) { shot = true; yield return ScenarioPlayTests.Shot("VR_PASS", VRTestRig.Origin.Camera); }
                t += Time.deltaTime;
                yield return null;
            }
            Assert.IsTrue(Logged(EquipCodes.Discharge), "squeezing the trigger did not discharge");
            VRTestRig.Trigger(right, false);
            Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode), $"PASS by hand did not put out the bin (hasTarget {ext.HasTarget} aimH {ext.TargetAimHeight01:0.00} dist {ext.TargetDistance:0.0})");
            Assert.IsFalse(Logged(EquipCodes.SqueezePinIn), "squeezed with the pin in");
            yield return VRTestRig.Release(VRHand.Left, ext.HoseGrip);
            yield return VRTestRig.Release(right, ext);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Extinguisher_WaterOnElectricalFire_IsPenalised()
        {
            yield return VRTestRig.Load("F2", TrainingMode.Evaluation);
            yield return Settle();
            var board = Fuel("Fire_F2_Microwave");
            yield return Burning(board, 40f);
            var ext = Water();
            Assert.IsNotNull(ext, "no water extinguisher");
            Vector3 target = FireSystem.Instance.Sim.Position(board.FirstNode);
            yield return ArmAndAim(ext, target, 2.0f);
            VRTestRig.Trigger(VRHand.Right, true);
            float t = 0f;
            while (t < 6f && !Logged(EquipCodes.WrongAgent)) { AimHose(ext, target); t += Time.deltaTime; yield return null; }
            VRTestRig.Trigger(VRHand.Right, false);
            Assert.IsTrue(Logged(EquipCodes.WrongAgent), "water on the electrical board was not penalised");
        }

        // ------------------------------------------------------------------ fire blanket

        [UnityTest, Timeout(240000)]
        public IEnumerator FireBlanket_TwoCorners_SmothersThePan()
        {
            yield return VRTestRig.Load("F2", TrainingMode.Evaluation);
            yield return Settle();
            var pan = Fuel("Fire_F2_FryingPan");
            yield return Burning(pan, 40f);
            var blanket = Object.FindAnyObjectByType<FireBlanket>();
            Assert.IsNotNull(blanket);
            var grab = blanket.GetComponent<XRGrabInteractable>();
            var pose = VRGrabPose.For(grab);
            Assert.AreEqual(InteractableSelectMode.Multiple, grab.selectMode, "blanket not two-handed");
            yield return VRTestRig.StandInFrontOf(blanket.transform, 0.55f);
            var right = VRHand.Right; var left = VRHand.Left;
            yield return VRTestRig.GrabWith(right, blanket, blanket.GripPoint);
            Assert.IsTrue(blanket.IsDeployed, "pulling the tab did not unfold the blanket");
            VRTestRig.PlaceHand(right, new Vector3(0.3f, -0.25f, 0.4f), Vector3.zero);
            yield return VRTestRig.Wait(0.3f);
            // Left hand takes the other corner.
            VRTestRig.PlaceGrabPoint(left, pose.AttachLeft.position, right.Tracked.rotation);
            yield return null;
            VRTestRig.Grip(left, true);
            yield return VRTestRig.Until(() => grab.interactorsSelecting.Count == 2, 1.5f);
            Assert.AreEqual(2, grab.interactorsSelecting.Count, "second hand could not take the other corner");
            Assert.IsTrue(blanket.IsHeld);
            VRTestRig.PlaceHand(right, new Vector3(0.45f, -0.2f, 0.4f), Vector3.zero);
            VRTestRig.PlaceHand(left, new Vector3(-0.45f, -0.2f, 0.4f), Vector3.zero);
            yield return VRTestRig.Wait(0.5f);
            Assert.Greater(Vector3.Distance(pose.AttachRight.position, pose.AttachLeft.position), 0.9f, "corners not spread between the hands");

            // Walk to the pan, lay it over (hands above the pan), let go with one hand then the other.
            Vector3 p = FireSystem.Instance.Sim.Position(pan.FirstNode);
            yield return StandFacing(p, 0.7f);
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(35f, 0f, 0f));
            Vector3 side = Vector3.Cross(Vector3.up, (p - VRTestRig.Head.position).normalized);
            right.Tracked.position = p + Vector3.up * 0.45f - side * 0.35f;
            left.Tracked.position = p + Vector3.up * 0.45f + side * 0.35f;
            yield return VRTestRig.Wait(0.4f);
            yield return ScenarioPlayTests.Shot("VR_Blanket", VRTestRig.Origin.Camera);
            string trail = "overPan " + Vector3.Distance(blanket.transform.position, p).ToString("F2");
            VRTestRig.Grip(left, false);
            yield return VRTestRig.Wait(0.2f);
            trail += " oneHand " + Vector3.Distance(blanket.transform.position, p).ToString("F2") + " rightHand " + Vector3.Distance(right.transform.position, p).ToString("F2");
            Assert.IsTrue(blanket.IsHeld, "letting go with one hand dropped the blanket");
            yield return VRTestRig.Release(right, blanket);
            trail += " released " + Vector3.Distance(blanket.transform.position, p).ToString("F2");
            Debug.Log("[VREquipmentTests] blanket " + trail);
            yield return VRTestRig.Wait(0.5f);
            Assert.IsTrue(blanket.IsSmothering, "blanket released over the pan did not smother it: ineffective=" + Logged(EquipCodes.BlanketIneffective) +
                " dist=" + Vector3.Distance(blanket.transform.position, p).ToString("F2") + " pan=" + FireSystem.Instance.Sim.State(pan.FirstNode) +
                " docked=" + Logged(EquipCodes.Docked) + " held=" + blanket.IsHeld + " deployed=" + blanket.IsDeployed);
            Assert.IsTrue(Logged(EquipCodes.BlanketApplied));
        }

        // ------------------------------------------------------------------ kit, gloves, belt, A/X

        [UnityTest, Timeout(240000)]
        public IEnumerator Kit_LidLiftedByHand_GlovesPulledOn_ItemOnBelt_AXParity()
        {
            yield return VRTestRig.Load("FA", TrainingMode.Guided);
            yield return Settle();
            EquipmentCase kit = null;
            foreach (var c in Object.FindObjectsByType<EquipmentCase>())
                if (c.Lid != null && c.GetComponentInChildren<VRLidHandle>(true) != null) { kit = c; break; }
            Assert.IsNotNull(kit, "no first-aid kit with a lid handle");
            yield return VRTestRig.StandInFrontOf(kit.transform, 0.55f);
            var lid = kit.GetComponentInChildren<VRLidHandle>(true);
            var right = VRHand.Right; var left = VRHand.Left;
            yield return VRTestRig.GrabWith(right, null, lid.transform, () => right.GrabInteractor.hasSelection);
            Vector3 s = right.Tracked.position;
            for (int f = 1; f <= 15 && !kit.IsOpen; f++) { right.Tracked.position = s + Vector3.up * 0.006f * f; yield return null; }
            Assert.IsTrue(kit.IsOpen, "lifting the lid did not open the kit");
            Assert.IsTrue(Logged(EquipCodes.KitOpened));
            VRTestRig.Grip(right, false);
            yield return VRTestRig.Wait(0.3f);

            // A/X on the hovered kit closes / reopens it (desktop Q parity).
            VRTestRig.PlaceGrabPoint(right, kit.GripPoint.position, right.Tracked.rotation);
            yield return VRTestRig.Until(() => right.GrabInteractor.interactablesHovered.Count > 0, 1f);
            bool before = kit.IsOpen;
            VRInputMap.Instance.Simulate(VRButton.Secondary, Handedness.Right);
            Assert.AreNotEqual(before, kit.IsOpen, "A / X did not toggle the kit");
            if (!kit.IsOpen) VRInputMap.Instance.Simulate(VRButton.Secondary, Handedness.Right);
            yield return VRTestRig.Wait(0.3f);

            // Gloves: pull them on with the other hand.
            var gloves = Object.FindAnyObjectByType<Gloves>();
            Assert.IsNotNull(gloves, "no gloves in the kit");
            yield return VRTestRig.GrabWith(right, gloves, gloves.GripPoint);
            VRTestRig.PlaceHand(right, new Vector3(0.1f, -0.35f, 0.35f), Vector3.zero);
            VRTestRig.PlaceHand(left, new Vector3(-0.1f, -0.35f, 0.35f), Vector3.zero);
            yield return VRTestRig.Wait(0.2f);
            left.Tracked.position = gloves.transform.position;
            yield return VRTestRig.Until(() => Gloves.Worn, 1f);
            Assert.IsTrue(Gloves.Worn, "bringing the gloves to the other hand did not put them on");
            VRTestRig.Grip(right, false);
            yield return VRTestRig.Wait(0.3f);

            // Belt: a small item released at the hip stays there.
            XRGrabInteractable small = null;
            foreach (var g in Object.FindObjectsByType<XRGrabInteractable>())
                if ((g.interactionLayers.value & VRBeltSockets.BeltMask) != 0 && g.isActiveAndEnabled && g.GetComponent<Gloves>() == null) { small = g; break; }
            Assert.IsNotNull(small, "no belt-able small item");
            var smallIb = small.GetComponent<InteractableBehaviour>();
            yield return VRTestRig.GrabWith(right, smallIb, small.attachTransform != null ? small.attachTransform : small.transform, () => small.isSelected);
            var belt = VRTestRig.Body.GetComponent<VRBeltSockets>();
            Assert.IsNotNull(belt);
            var hip = belt.Sockets[1];
            right.Tracked.position = hip.transform.position;
            yield return VRTestRig.Wait(0.3f);
            VRTestRig.Grip(right, false);
            yield return VRTestRig.Until(() => hip.hasSelection, 1.5f);
            Assert.IsTrue(hip.hasSelection, "item released at the hip did not go into the belt");
            VRTestRig.PlaceHand(right, new Vector3(0.3f, -0.3f, 0.4f), Vector3.zero);
            yield return VRTestRig.Wait(1f);
            Assert.IsTrue(hip.hasSelection, "belt item fell out");
        }

        // ------------------------------------------------------------------ carrying against the body

        [UnityTest, Timeout(120000)]
        public IEnumerator Extinguisher_HeldAgainstTheBody_NeverPushesThePlayer()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            yield return Settle();
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return VRTestRig.GrabWith(VRHand.Right, ext, ext.GripPoint);
            Vector3 start = VRTestRig.Body.transform.position;
            // Hug it: the valve head (pin, hose nozzle on their own bodies) right against the chest / belly.
            foreach (var at in new[] { new Vector3(0.05f, -0.45f, 0.12f), new Vector3(-0.1f, -0.35f, 0.05f), new Vector3(0.15f, -0.6f, 0.0f) })
            {
                VRTestRig.PlaceHand(VRHand.Right, at, Vector3.zero);
                yield return VRTestRig.Wait(0.6f);
            }
            float moved = Vector3.Distance(VRTestRig.Body.transform.position, start);
            Assert.Less(moved, 0.15f, "holding the extinguisher against the body pushed the player " + moved.ToString("F2") + " m");
            yield return VRTestRig.Release(VRHand.Right, ext);
        }

        // ------------------------------------------------------------------ every grabbable: drop never through the floor

        [UnityTest, Timeout(300000)]
        public IEnumerator EveryGrabbable_DroppedInTheRoom_LandsOnTheFloor()
        {
            foreach (var scenario in new[] { "F1", "FA" })
            {
                yield return VRTestRig.Load(scenario, TrainingMode.Guided);
                yield return Settle();
                foreach (var npc in Object.FindObjectsByType<Project.AI.NpcAgent>()) npc.gameObject.SetActive(false); // nobody kicks the items
                Vector3 spawn = VRTestRig.Body.transform.position; // the scenario start: an open floor area
                var seen = new System.Collections.Generic.HashSet<string>();
                var all = Object.FindObjectsByType<XRGrabInteractable>();
                int tested = 0;
                foreach (var g in all)
                {
                    if (g == null || !g.isActiveAndEnabled || g.GetComponent<ExtinguisherPin>() != null) continue;
                    var ib = g.GetComponent<InteractableBehaviour>();
                    if (ib == null || ib.IsHeld) continue;
                    string kind = ib.GetType().Name + ":" + (ib.Definition != null ? ib.Definition.name : g.name);
                    if (!seen.Add(kind)) continue;
                    yield return VRTestRig.StandInFrontOf(g.transform, 0.6f);
                    yield return VRTestRig.GrabWith(VRHand.Right, ib, g.attachTransform != null ? g.attachTransform : g.transform);
                    float floor = VRTestRig.Body.transform.position.y;
                    var b = new Bounds(g.transform.position, Vector3.zero);
                    var body = g.GetComponent<Rigidbody>(); // (renderer bounds would include the discharge particles)
                    foreach (var c in g.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger && (body == null || c.attachedRigidbody == body)) b.Encapsulate(c.bounds);
                    Vector3 dropSize = Vector3.Max(b.size, new Vector3(0.2f, 0.2f, 0.2f));
                    var spot = VRTestRig.ClearDropSpot(floor, dropSize, VRTestRig.BracketPoints(), 1.3f, g.transform);
                    // Next to its own station every reachable spot is by a bracket (it would dock): step back into the room.
                    Vector3 from0 = VRTestRig.Body.transform.position;
                    Vector3 back = -Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up).normalized;
                    for (int step = 0; !spot.HasValue && step < 33; step++)
                    {
                        float ring = 1.0f + (step / 8) * 0.7f;
                        Vector3 to = step == 32 ? spawn : from0 + Quaternion.Euler(0f, (step % 8) * 45f, 0f) * back * ring;
                        if (step == 32)
                        {
                            // Last resort: teleport back to the scenario start with the item in hand (teleport locomotion).
                            yield return VRTestRig.StandAt(spawn, VRTestRig.Head.forward);
                            yield return VRTestRig.Wait(0.3f);
                            floor = VRTestRig.Body.transform.position.y; // the start may be on another storey
                            spot = VRTestRig.ClearDropSpot(floor, dropSize, VRTestRig.BracketPoints(), 1.3f, g.transform);
                            break;
                        }
                        float fl = VRTestRig.FloorUnder(to + Vector3.up * 0.5f);
                        if (float.IsNegativeInfinity(fl) || Mathf.Abs(fl - floor) > 0.1f) continue;
                        if (VRTestRig.Blocked(from0 + Vector3.up * 1f, new Vector3(to.x, fl + 1f, to.z), g.transform)) continue;
                        yield return VRTestRig.StandAt(new Vector3(to.x, fl, to.z), VRTestRig.Head.forward);
                        yield return VRTestRig.Wait(0.3f);
                        spot = VRTestRig.ClearDropSpot(floor, dropSize, VRTestRig.BracketPoints(), 1.3f, g.transform);
                    }
                    Assert.IsTrue(spot.HasValue, "no clear floor spot to drop " + g.name + " in " + scenario + ": " + VRTestRig.LastSpotWhy);
                    VRHand.Right.Tracked.position = spot.Value + Vector3.up * 1.0f;
                    yield return VRTestRig.Wait(0.3f);
                    float released = g.transform.position.y;
                    yield return VRTestRig.Release(VRHand.Right, ib);
                    yield return VRTestRig.DropWatch(ib, floor, released, 2.5f);
                    VRTestRig.AssertAboveFloor(ib, floor);
                    tested++;
                }
                Debug.Log("[VREquipmentTests] " + scenario + ": dropped " + tested + " kinds: " + string.Join(", ", seen));
                Assert.Greater(tested, 0);
            }
        }
    }
}
