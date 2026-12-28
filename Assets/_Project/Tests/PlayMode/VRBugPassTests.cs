using System.Collections;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FirstAid;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Project.Tests
{
    /// <summary>
    /// VR interaction bug pass, driven by scripted XR input (XRI input readers, hand poses, VR buttons):
    /// colleague menu by hand ray + trigger and by fingertip, B / look-away close, simulator keys; ray + trigger on a
    /// control that is not grabbed (call point); extinguisher lever before pin gives no jet; one-hand PASS (A/X pin,
    /// trigger lever, controller aim + sweep) puts out the class A bin with a full PASS; hand wrist fade, no black bar
    /// (pocketed phone), poke indicator; simulator cheat sheet from the real bindings. Screenshots of each state.
    /// </summary>
    public class VRBugPassTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ExtinguisherDebugOverlay.Shown = false;
            foreach (var h in VRHand.Both)
            {
                if (h == null) continue;
                h.GripOverride = -1f; h.TriggerOverride = -1f;
                if (h.GrabInteractor is NearFarInteractor nf) Manual(nf.uiPressInput, false);
            }
            VRTestRig.Cleanup();
            yield return null;
        }

        static IEnumerator Settle()
        {
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase != ScenarioPhase.Idle, 3f);
            yield return VRTestRig.Wait(0.4f);
        }

        static bool Logged(string code)
        {
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++) if (log[i].Code == code) return true;
            return false;
        }

        static void Manual(XRInputButtonReader r, bool pressed)
        {
            if (r == null) return;
            r.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            r.QueueManualState(pressed, pressed ? 1f : 0f, pressed, !pressed);
        }

        /// <summary>Trigger as a real controller sends it: activate, UI press and the hand's trigger value.</summary>
        static void Trigger(VRHand hand, bool pressed)
        {
            VRTestRig.Trigger(hand, pressed);
            if (hand.GrabInteractor is NearFarInteractor nf) Manual(nf.uiPressInput, pressed);
        }

        static IEnumerator Click(VRHand hand)
        {
            Trigger(hand, true);
            yield return null; yield return null; yield return null;
            Trigger(hand, false);
            yield return null; yield return null;
        }

        /// <summary>Turns a controller so its far ray (cast origin forward) goes through <paramref name="target"/>.</summary>
        static void AimRay(VRHand hand, Vector3 target)
        {
            Transform o = hand.Tracked;
            if (hand.GrabInteractor is NearFarInteractor nf && nf.farInteractionCaster != null && nf.farInteractionCaster.castOrigin != null)
                o = nf.farInteractionCaster.castOrigin;
            for (int i = 0; i < 4; i++)
            {
                Vector3 want = (target - o.position).normalized;
                hand.Tracked.rotation = Quaternion.FromToRotation(o.forward, want) * hand.Tracked.rotation;
            }
            hand.SnapToTracked();
        }

        static void HandsDown()
        {
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
            VRHand.Left.SnapToTracked(); VRHand.Right.SnapToTracked();
        }

        /// <summary>Stand on the floor <paramref name="distance"/> m from a point (flat), facing it.</summary>
        static IEnumerator StandFacing(Vector3 target, float distance)
        {
            Vector3 from = VRTestRig.Head.position - target; from.y = 0f;
            if (from.sqrMagnitude < 1e-3f) from = Vector3.back;
            Vector3 p = target + from.normalized * distance;
            float floor = VRTestRig.FloorUnder(new Vector3(p.x, target.y + 0.5f, p.z));
            if (float.IsNegativeInfinity(floor)) floor = VRTestRig.Body.transform.position.y;
            yield return VRTestRig.StandAt(new Vector3(p.x, floor, p.z), -from);
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            yield return VRTestRig.Wait(0.2f);
        }

        static NpcInteraction Colleague()
        {
            NpcInteraction best = null;
            foreach (var n in Object.FindObjectsByType<NpcInteraction>())
                if (n.CanInteract(null) && (best == null || string.CompareOrdinal(n.name, best.name) < 0)) best = n;
            return best;
        }

        static Vector3 Chest(NpcInteraction n) => Bone(n, HumanBodyBones.Chest, 1.1f);

        static Vector3 Bone(NpcInteraction n, HumanBodyBones bone, float fallbackHeight)
        {
            var anim = n.GetComponentInChildren<Animator>();
            var b = anim != null && anim.isHuman ? anim.GetBoneTransform(bone) : null;
            return b != null ? b.position : n.transform.position + Vector3.up * fallbackHeight;
        }

        /// <summary>The hand ray is on a button: its VR proxy is hovered, or the XR UI module reports the ray on it.</summary>
        static bool RayOn(VRHand hand, Button b, VRPokeButton proxy)
        {
            if (proxy != null && proxy.Hovered) return true;
            return hand.GrabInteractor is NearFarInteractor nf && nf.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null && r.gameObject.transform.IsChildOf(b.transform);
        }

        static Vector3 Center(Button b)
        {
            var c = new Vector3[4];
            ((RectTransform)b.transform).GetWorldCorners(c);
            return (c[0] + c[2]) * 0.5f;
        }

        /// <summary>Points the right ray at a colleague until XRI hovers them (3 m away: the menu does not open by itself).</summary>
        static IEnumerator PointAt(NpcInteraction npc)
        {
            var right = VRHand.Right;
            // Chest, then head, then hips: a seated colleague's chest can be behind a desk screen.
            for (int f = 0; f < 120; f++)
            {
                var bone = f < 40 ? HumanBodyBones.Chest : f < 80 ? HumanBodyBones.Head : HumanBodyBones.Hips;
                VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
                VRTestRig.PlaceHand(right, new Vector3(0.18f, -0.3f, 0.3f), Vector3.zero);
                AimRay(right, Bone(npc, bone, 1.1f));
                yield return null;
                if (npc.IsHovered && npc.HoverInteractor != null && npc.HoverInteractor.Kind == InteractorKind.XRController) yield break;
            }
            Assert.Fail("the right hand ray does not hover " + npc.name);
        }

        static void AssertMenuPlaced(VRNpcRadial menu)
        {
            var canvas = menu.Canvas;
            var head = VRTestRig.Head;
            Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode);
            Assert.IsNotNull(canvas.worldCamera, "no event camera");
            Assert.AreEqual(head.GetComponent<Camera>(), canvas.worldCamera, "event camera is not the head");
            Assert.IsNotNull(canvas.GetComponent<TrackedDeviceGraphicRaycaster>(), "no tracked-device graphic raycaster");
            Assert.IsTrue(VRUIInput.IsXRModuleActive(), "the EventSystem does not run the XR UI Input Module in VR");
            foreach (var g in canvas.GetComponentsInChildren<Graphic>())
                if (g.raycastTarget) Assert.IsNotNull(g.GetComponent<Button>(), "invisible raycast target blocks the buttons: " + g.name);
            Vector3 to = canvas.transform.position - head.position;
            Assert.That(to.magnitude, Is.InRange(0.7f, 0.95f), "menu not ~0.8 m in front");
            Assert.Greater(Vector3.Dot(canvas.transform.up, Vector3.up), 0.995f, "menu tilted / rotated");
            Vector3 flat = to; flat.y = 0f;
            Assert.Greater(Vector3.Dot(canvas.transform.forward, flat.normalized), 0.99f, "menu not square to the player (or mirrored)");
        }

        // ------------------------------------------------------------------ colleague menu

        [UnityTest, Timeout(180000)]
        public IEnumerator NpcMenu_RayTriggerOpens_Upright_RayClickFollowMe_Once()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var npc = Colleague();
            Assert.IsNotNull(npc, "no colleague");
            var agent = npc.GetComponent<NpcAgent>();
            yield return StandFacing(npc.transform.position, 3f);
            var menu = VRNpcRadial.Instance;
            Assert.IsNotNull(menu);
            Assert.IsFalse(menu.Visible, "menu open 3 m away without asking");

            // Ray on the colleague + trigger: the menu opens in front of the player.
            yield return PointAt(npc);
            yield return Click(VRHand.Right);
            Assert.IsTrue(menu.Visible, "ray + trigger on a colleague did not open the menu");
            Assert.AreSame(npc, menu.Target);
            AssertMenuPlaced(menu);
            Assert.IsFalse(agent.WasInstructed, "opening the menu must not give an order");

            // Ray on "Suivez-moi": hover highlight and a visible thin ray, then one trigger click = one order.
            var right = VRHand.Right;
            Vector3 c = Center(menu.FollowUI);
            for (int f = 0; f < 40 && !RayOn(right, menu.FollowUI, menu.FollowButton); f++)
            {
                VRTestRig.PlaceHand(right, new Vector3(0.15f, -0.3f, 0.3f), Vector3.zero);
                AimRay(right, c);
                yield return null;
            }
            yield return null; yield return null; yield return null; yield return null;
            Assert.IsTrue(RayOn(right, menu.FollowUI, menu.FollowButton), "the ray does not hover 'Suivez-moi'");
            Assert.Greater(menu.FollowUI.targetGraphic.canvasRenderer.GetColor().r, 1.02f, "no hover highlight on 'Suivez-moi'");
            // XRI draws its line in Application.onBeforeRender, which a batch run (no frames presented) never fires:
            // run the visual's own update once, as a rendered frame would.
            // (the line grows over a few frames, so run it for a while)
            for (int f = 0; f < 90; f++)
            {
                AimRay(right, c);
                foreach (var mb in right.Tracked.GetComponentsInChildren<MonoBehaviour>())
                    if (mb != null && mb.GetType().Name == "CurveVisualController")
                        mb.GetType().GetMethod("UpdateLineVisual", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(mb, null);
                yield return null;
            }
            LineRenderer ray = null;
            foreach (var lr in right.Tracked.GetComponentsInChildren<LineRenderer>())
                if (lr.enabled && lr.gameObject.activeInHierarchy && lr.positionCount >= 2 && lr.sharedMaterial != null) ray = lr;
            Assert.IsNotNull(ray, "no visible ray line while aiming at the menu");
            var rp = new Vector3[ray.positionCount]; ray.GetPositions(rp);
            Assert.Greater(Vector3.Distance(rp[0], rp[rp.Length - 1]), 0.3f, "the ray line has no length");
            var nfRay = (NearFarInteractor)right.GrabInteractor;
            Assert.IsTrue(nfRay.TryGetCurrentUIRaycastResult(out var uiHit), "the ray is not on the menu canvas");
            Assert.Less(Vector3.Distance(rp[rp.Length - 1], uiHit.worldPosition), 0.05f, "the ray line does not reach the button it clicks");
            Assert.IsFalse(ray.sharedMaterial.shader.name.StartsWith("Legacy"), "ray drawn with a legacy shader URP cannot draw: " + ray.sharedMaterial.shader.name);
            Assert.Greater(ray.colorGradient.Evaluate(0.5f).a, 0.5f, "ray line transparent while on UI");
            Assert.LessOrEqual(ray.widthMultiplier * ray.widthCurve.Evaluate(0f), 0.006f, "ray line not thin");
            yield return VRInteractionTests.ShotLooking("VR_NpcMenu_Ray", Vector3.Lerp(c, right.transform.position, 0.3f));
            for (int f = 0; f < 10; f++) { AimRay(right, c); yield return null; }
            int before = menu.Choices;
            yield return Click(right);
            yield return VRTestRig.Wait(0.4f);
            Assert.AreEqual(before + 1, menu.Choices, "one trigger click must give exactly one order");
            Assert.AreEqual(VRNpcRadial.Option.Follow, menu.LastChoice);
            Assert.IsTrue(agent.WasInstructed, "the colleague did not get the order");
            Assert.IsTrue(Logged("NPC_INSTRUCTED"), "order not logged for the evaluation");
            Assert.IsFalse(menu.Visible, "menu still open after the order");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator NpcMenu_BYOpensAndCloses_LookAwayCloses_FingertipGoToExit()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var npc = Colleague();
            var agent = npc.GetComponent<NpcAgent>();
            yield return StandFacing(npc.transform.position, 3f);
            var menu = VRNpcRadial.Instance;
            var map = VRInputMap.Instance;
            Assert.IsNotNull(map);

            yield return PointAt(npc);
            map.Simulate(VRButton.Primary, Handedness.Right); // B
            yield return null;
            Assert.IsTrue(menu.Visible, "B on a colleague did not open the menu");
            Assert.IsFalse(agent.WasInstructed, "B must open the menu, not order");
            map.Simulate(VRButton.Primary, Handedness.Right);
            yield return null;
            Assert.IsFalse(menu.Visible, "B did not close the menu");

            // Looking away closes it.
            Assert.IsTrue(menu.Open(npc));
            yield return null;
            var head = VRTestRig.Head;
            head.localRotation = Quaternion.Euler(0f, head.localEulerAngles.y + 100f, 0f);
            yield return VRTestRig.Wait(1f);
            Assert.IsFalse(menu.Visible, "looking away did not close the menu");
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            yield return null;

            // Index fingertip on "Sortie !".
            Assert.IsTrue(menu.Open(npc));
            HandsDown();
            yield return null; yield return null;
            yield return VRInteractionTests.ShotLooking("VR_NpcMenu", menu.Canvas.transform.position);
            Assert.IsTrue(menu.Visible);
            yield return VRInteractionTests.PokeButton(VRHand.Right, menu.ExitButton);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(VRNpcRadial.Option.Exit, menu.LastChoice, "fingertip did not choose 'Sortie !'");
            Assert.IsTrue(agent.WasInstructed, "the colleague was not sent to the exit");
            Assert.IsFalse(menu.Visible);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator NpcMenu_SimulatorKeys123_ChooseWithoutFiringAXOrB()
        {
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
                yield return Settle();
                var npc = Colleague();
                var agent = npc.GetComponent<NpcAgent>();
                yield return StandFacing(npc.transform.position, 3f);
                var menu = VRNpcRadial.Instance;
                Assert.IsTrue(menu.Open(npc));
                yield return null;
                int secondary = VRActionRouter.SecondaryCount;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit1));
                yield return null;
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null; yield return null;
                Assert.AreEqual(VRNpcRadial.Option.Follow, menu.LastChoice, "key 1 did not choose 'Suivez-moi'");
                Assert.IsTrue(agent.WasInstructed);
                Assert.AreEqual(secondary, VRActionRouter.SecondaryCount, "key 1 also fired A/X");
                Assert.IsFalse(menu.Visible);
            }
            finally
            {
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
                InputSystem.settings.backgroundBehavior = background;
            }
        }

        // ------------------------------------------------------------------ ray + trigger on a control

        [UnityTest, Timeout(120000)]
        public IEnumerator CallPoint_HandRayAndTrigger_RaisesTheAlarm()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            var cp = Object.FindAnyObjectByType<CallPoint>();
            Assert.IsNotNull(cp);
            Vector3 c = cp.GetComponentInChildren<Collider>().bounds.center;
            yield return VRTestRig.StandInFrontOf(cp.transform, 1.4f);
            var right = VRHand.Right;
            bool hovered = false;
            for (int f = 0; f < 60 && !hovered; f++)
            {
                VRTestRig.PlaceHand(right, new Vector3(0.18f, -0.25f, 0.3f), Vector3.zero);
                AimRay(right, c);
                yield return null;
                hovered = cp.IsHovered;
            }
            Assert.IsTrue(hovered, "the ray does not hover the call point");
            Assert.IsFalse(cp.Activated);
            yield return Click(right);
            yield return VRTestRig.Until(() => cp.Activated, 0.5f);
            Assert.IsTrue(cp.Activated, "ray + trigger did not press the call point");
            Assert.IsTrue(Logged(EquipCodes.CallPoint));
        }

        // ------------------------------------------------------------------ extinguisher

        static Extinguisher Water()
        {
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
                if (e.Agent == ExtinguishingAgent.Water && e.Definition != null && !e.Definition.unlimited && e.GetComponent<XRGrabInteractable>() != null) return e;
            return null;
        }

        static IEnumerator GrabFromBracket(Extinguisher ext)
        {
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return VRTestRig.GrabWith(VRHand.Right, ext, ext.GripPoint);
            Assert.IsTrue(ext.IsHeld, "grip did not take the extinguisher off its bracket");
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(30f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.2f, -0.5f, 0.3f), Vector3.zero);
            HandsDownLeft();
            yield return VRTestRig.Wait(0.4f);
        }

        static void HandsDownLeft()
        {
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.25f, -0.65f, 0.1f), new Vector3(85f, 0f, 0f));
            VRHand.Left.SnapToTracked();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Extinguisher_LeverBeforePin_NoJet()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            yield return Settle();
            var ext = Water();
            Assert.IsNotNull(ext);
            float scale = 0f;
            foreach (var r in ext.GetComponentsInChildren<MeshRenderer>()) scale = Mathf.Max(scale, r.bounds.max.y - ext.transform.position.y);
            Assert.That(scale, Is.InRange(0.45f, 0.7f), "extinguisher not at real size (~50-60 cm)");
            yield return GrabFromBracket(ext);
            Assert.IsFalse(ext.PinPulled);
            Quaternion rest = ext.Lever != null ? ext.Lever.localRotation : Quaternion.identity;
            Trigger(VRHand.Right, true);
            yield return VRTestRig.Wait(0.6f);
            Assert.IsTrue(ext.LeverPressed, "trigger did not press the lever");
            Assert.IsFalse(ext.IsDischarging, "jet with the pin still in");
            Assert.Less(ext.LeverTravel, 0.2f, "the lever moved past the pin");
            Assert.IsTrue(Logged(EquipCodes.SqueezePinIn), "squeeze with the pin in not logged");
            Assert.IsFalse(Logged(EquipCodes.Discharge));
            Assert.IsTrue(ext.AimLine != null && ext.AimLine.enabled, "no aim line in Guided mode");
            Assert.IsTrue(ext.GaugeLabel != null && ext.GaugeLabel.gameObject.activeSelf, "no pressure / charge label on the held extinguisher");
            StringAssert.Contains("Pression", ext.GaugeLabel.text);
            yield return ScenarioPlayTests.Shot("VR_Ext_LeverBlocked", VRTestRig.Origin.Camera);
            Trigger(VRHand.Right, false);
            yield return VRTestRig.Wait(0.3f);
            if (ext.Lever != null) Assert.Less(Quaternion.Angle(rest, ext.Lever.localRotation), 1f, "lever did not spring back");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Extinguisher_OneHand_AXPin_TriggerLever_AimSweep_PutsOutClassA_FullPASS()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            yield return Settle();
            VRAssist.OneHand = true;
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            var fs = FireSystem.Instance;
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 20f);
            yield return VRTestRig.Until(() => fs.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            Time.timeScale = 1f;
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(bin.FirstNode), "bin did not ignite");
            Assert.AreEqual(FireClass.A, fs.ClassOf(bin.FirstNode), "the bin is not a class A fire");

            var ext = Water();
            yield return GrabFromBracket(ext);
            yield return ScenarioPlayTests.Shot("VR_Ext_Held", VRTestRig.Origin.Camera);
            var right = VRHand.Right;

            // P: A/X on the empty left controller pulls the pin of the extinguisher held in the right.
            VRInputMap.Instance.Simulate(VRButton.Secondary, Handedness.Left);
            yield return null;
            Assert.IsTrue(ext.PinPulled, "A/X did not pull the pin");
            var pin = ext.PinPart;
            Assert.IsNull(pin.transform.parent, "the pin did not come off");
            Assert.IsNotNull(pin.GetComponent<Rigidbody>(), "the pin is not a physics object");
            Assert.IsTrue(Logged(EquipCodes.PinPulled));

            Vector3 fireBase = bin.transform.position + Vector3.up * 0.15f;
            yield return StandFacing(fireBase, 2.4f);
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(20f, 0f, 0f));
            VRTestRig.PlaceHand(right, new Vector3(0.2f, -0.5f, 0.3f), Vector3.zero);
            HandsDownLeft();
            yield return VRTestRig.Wait(0.3f);

            int score = -1; PassFlags flags = PassFlags.None;
            System.Action<Extinguisher, int, PassFlags> onPass = (e, s, f) => { if (e == ext) { score = s; flags = f; } };
            Extinguisher.PassCompleted += onPass;
            try
            {
                // S: trigger squeezes the lever; A + S: the controller aims at the base and sweeps.
                Trigger(right, true);
                float t = 0f;
                bool shotJet = false, shotDebug = false;
                Quaternion leverRest = Quaternion.identity;
                while (t < 45f && fs.Sim.State(bin.FirstNode) == NodeState.Burning)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, (fireBase - VRTestRig.Head.position).normalized);
                    Vector3 aim = fireBase + side * Mathf.Sin(t * 7f) * 0.45f;
                    Transform attach = ext.Holder != null ? ext.Holder.AttachPoint : right.GripAttach;
                    Vector3 want = (aim - ext.Nozzle.position).normalized;
                    right.Tracked.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(attach.forward, want), 0.6f) * right.Tracked.rotation;
                    if (!shotJet && t > 0.5f)
                    {
                        shotJet = true;
                        Assert.IsTrue(ext.IsDischarging, "trigger with the pin out gave no jet");
                        Assert.Greater(ext.LeverTravel, 0.9f, "the lever did not go down");
                        Assert.IsTrue(ext.AimLine == null || !ext.AimLine.enabled, "aim line shown in Evaluation mode");
                        yield return ScenarioPlayTests.Shot("VR_Ext_Jet", VRTestRig.Origin.Camera);
                    }
                    if (!shotDebug && t > 0.8f)
                    {
                        shotDebug = true;
                        ExtinguisherDebugOverlay.Shown = true;
                        yield return null; yield return null; // keep sweeping: no pause while the fire burns
                        var overlay = ExtinguisherDebugOverlay.Instance;
                        Assert.IsNotNull(overlay);
                        StringAssert.Contains("goupille retirée", overlay.Text);
                        StringAssert.Contains("classe A", overlay.Text);
                        yield return ScenarioPlayTests.Shot("VR_Ext_Debug", VRTestRig.Origin.Camera);
                        ExtinguisherDebugOverlay.Shown = false;
                    }
                    t += Time.deltaTime;
                    yield return null;
                }
                Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode), $"one-hand PASS did not put out the bin (target {ext.HasTarget} aimH {ext.TargetAimHeight01:0.00} dist {ext.TargetDistance:0.0} flags {ext.Pass.Flags})");
                // Keep the jet on the base a moment after the flames are gone (steady squeeze, watch for re-ignition).
                for (float k = 0f; k < 3f && ext.Pass.DischargeTime < 2.3f; k += Time.deltaTime)
                {
                    Transform attach = ext.Holder != null ? ext.Holder.AttachPoint : right.GripAttach;
                    Vector3 want = (fireBase - ext.Nozzle.position).normalized;
                    right.Tracked.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(attach.forward, want), 0.6f) * right.Tracked.rotation;
                    yield return null;
                }
                Debug.Log($"[PASS] discharge {ext.Pass.DischargeTime:0.00}s squeezes {ext.Pass.Squeezes} reversals {ext.Pass.SweepReversals} base {ext.Pass.BaseAimRatio:0.00} out after {t:0.00}s");
                Trigger(right, false);
                yield return null;
                yield return VRTestRig.Release(right, ext);
                yield return null;
            }
            finally { Extinguisher.PassCompleted -= onPass; }
            Assert.GreaterOrEqual(score, 80, "PASS score " + score + " (" + flags + ")");
            Assert.IsTrue((flags & PassFlags.Pull) != 0, "PASS: pull missing (" + flags + ")");
            Assert.IsTrue((flags & PassFlags.Aim) != 0, "PASS: aim missing (" + flags + ")");
            Assert.IsTrue((flags & PassFlags.Sweep) != 0, "PASS: sweep missing (" + flags + ")");
        }

        // ------------------------------------------------------------------ hands, black bar

        [UnityTest, Timeout(120000)]
        public IEnumerator Hands_WristFades_NoDiscNoBlackBar_PokeIndicator()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1f);
            foreach (var h in VRHand.Both)
            {
                var smr = h.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.IsNotNull(smr);
                Assert.AreEqual("Project/HandSkin", smr.sharedMaterial.shader.name, "hand without the wrist-fade skin");
                Assert.IsTrue(smr.sharedMaterial.shader.isSupported, "hand shader not supported");
                var colors = smr.sharedMesh.colors;
                Assert.AreEqual(smr.sharedMesh.vertexCount, colors.Length, "no baked wrist fade");
                float min = 1f; int solid = 0;
                foreach (var c in colors) { min = Mathf.Min(min, c.a); if (c.a > 0.99f) solid++; }
                Assert.Less(min, 0.05f, "the wrist end does not fade out");
                Assert.Greater(solid, colors.Length * 0.8f, "the fade eats into the hand");
                foreach (var r in h.GetComponentsInChildren<Renderer>(true))
                    if (r != smr) Assert.AreEqual("PokeIndicator", r.name, "extra mesh on the hand (wrist disc / cap?): " + VRTestRig.Path(r.transform));
                Assert.IsNotNull(h.PokeIndicator, "no poke indicator");
                Assert.IsTrue(h.PokeIndicator.enabled, "poke indicator hidden with an empty hand");
                Assert.Less(h.PokeIndicator.bounds.size.magnitude, 0.02f, "poke indicator too big");
            }
            // Looking down at the body: nothing but the hands (the phone stays in its pocket unseen).
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(55f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.22f, -0.3f, 0.45f), new Vector3(20f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.22f, -0.3f, 0.45f), new Vector3(20f, 0f, 0f));
            VRHand.Left.SnapToTracked(); VRHand.Right.SnapToTracked();
            yield return VRTestRig.Wait(0.3f);
            var head = VRTestRig.Head;
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.GetComponentInParent<VRHand>() != null) continue;
                // The wrist menu rides on the left controller: it is a panel above the wrist, not on the body.
                if (r.transform.IsChildOf(VRHand.Left.Tracked) || r.transform.IsChildOf(VRHand.Right.Tracked)) continue;
                if (r.sharedMaterial != null && r.sharedMaterial.shader.name == "Project/ScreenFade") continue;
                Vector3 c = r.bounds.center - head.position;
                if (c.magnitude < 0.75f && c.y < -0.15f) Assert.Fail("something drawn on the body below the eyes (black bar?): " + VRTestRig.Path(r.transform) + " at " + c.ToString("F2"));
            }
            var phone = VRPhone.Instance;
            if (phone != null)
            {
                Assert.IsTrue(phone.InPocket, "phone not in its pocket");
                Assert.IsFalse(phone.Shown, "the pocketed phone is drawn (the black bar)");
            }
            yield return ScenarioPlayTests.Shot("VR_LookDown", VRTestRig.Origin.Camera);
            if (phone != null)
            {
                // A hand reaching for the pocket shows it.
                VRHand.Left.Tracked.position = phone.transform.position + Vector3.up * 0.08f;
                VRHand.Left.SnapToTracked();
                yield return null; yield return null;
                Assert.IsTrue(phone.Shown, "the phone does not show when the hand reaches the pocket");
            }
        }

        // ------------------------------------------------------------------ simulator

        [UnityTest, Timeout(120000)]
        public IEnumerator Simulator_CheatSheet_FromTheRealBindings_OneHandAssistOn()
        {
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            GameSession.PendingScenario = "F1";
            GameSession.Mode = TrainingMode.Guided;
            GameSession.PendingDemoTask = null;
            UnityEngine.SceneManagement.SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return VRTestRig.Wait(1.5f);
            Assert.IsTrue(VRAssist.OneHand, "one-hand assist off in the simulator");
            var sheet = VRSimulatorCheatSheet.Instance;
            Assert.IsNotNull(sheet, "no simulator cheat sheet");
            foreach (var a in new[] { "Select Left Hand", "Select Right Hand", "Grip Latch", "Trigger Hold", "A/X Button", "B/Y Button", "Menu Button", "One Hand Assist", "Toggle Mouse", "Reset" })
            {
                Assert.IsTrue(sheet.Bindings.ContainsKey(a), "cheat sheet misses the simulator action '" + a + "' (found: " + string.Join(", ", sheet.Bindings.Keys) + ")");
                StringAssert.Contains(sheet.Bindings[a], sheet.Text, "binding of '" + a + "' not shown");
            }
            var tmp = sheet.transform.Find("SimulatorCheatSheet/Box/Text").GetComponent<TMPro.TextMeshProUGUI>();
            float box = ((RectTransform)tmp.transform.parent).rect.height;
            Assert.GreaterOrEqual(box, tmp.preferredHeight, "the key help runs out of its box");
            Assert.Less(box, 1040f, "the key help is taller than the screen");
            Debug.Log("[CHEATSHEET] box " + box.ToString("F0") + " px\n" + sheet.Text);
        }
    }
}
