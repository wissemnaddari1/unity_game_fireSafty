using System;
using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// VR face buttons and trigger → the shared interaction logic, per hand (desktop parity):
    /// <list type="bullet">
    /// <item>A / X = Secondary (desktop Q: pull pin, open / close kit or AED, shock, next victim action, NPC "go to
    /// exit") on what that hand holds, else on what it points at / touches; with the simulator's one-hand assist, else on
    /// what the other hand holds (the pin of the extinguisher held in the other hand).</item>
    /// <item>B / Y = Primary (desktop E press on a non-grabbable: call point, isolator, valve, wall button, door, victim
    /// action) at what that hand points at; a colleague opens the talk menu instead (<see cref="PrimaryIntercept"/>).</item>
    /// <item>Trigger with an empty hand = click on what its ray points at: a VR button, or a control that is not
    /// grabbed (XRI only sends activate to a selected item, so without this a ray + trigger did nothing).</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(VRInputMap))]
    public sealed class VRActionRouter : MonoBehaviour
    {
        public const float TriggerOn = 0.6f, TriggerOff = 0.35f;

        VRInputMap _map;
        readonly bool[] _trig = new bool[2];

        public static int SecondaryCount { get; private set; }
        public static int PrimaryCount { get; private set; }
        public static int TriggerClicks { get; private set; }

        /// <summary>B / Y: (hand, pointed object or null) → handled. The talk menu opens on a colleague / closes.</summary>
        public static Func<VRHand, GameObject, bool> PrimaryIntercept;
        /// <summary>Trigger click on a pointed object → handled (talk menu on a colleague).</summary>
        public static Func<VRHand, GameObject, bool> TriggerIntercept;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { PrimaryIntercept = null; TriggerIntercept = null; SecondaryCount = PrimaryCount = TriggerClicks = 0; }

        void Awake() => _map = GetComponent<VRInputMap>();
        void OnEnable() { if (_map != null) _map.Pressed += OnPressed; }
        void OnDisable() { if (_map != null) _map.Pressed -= OnPressed; }

        void Update()
        {
            Edge(VRHand.Left, 0);
            Edge(VRHand.Right, 1);
        }

        void Edge(VRHand hand, int i)
        {
            if (hand == null || !hand.isActiveAndEnabled) { _trig[i] = false; return; }
            float t = hand.Trigger;
            if (!_trig[i] && t >= TriggerOn) { _trig[i] = true; TriggerClick(hand); }
            else if (_trig[i] && t <= TriggerOff) _trig[i] = false;
        }

        void TriggerClick(VRHand hand)
        {
            var gi = hand.GrabInteractor;
            if (gi == null || gi.hasSelection) return; // holding: the trigger uses the held item (XRI activate)
            // The ray is on a uGUI canvas: the XR UI Input Module clicks the element under the ray itself (one click,
            // the right one). Without that module, press the proxy of exactly that button, never a neighbour the
            // ray's cone also hovers.
            if (gi is UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor nf && nf.TryGetCurrentUIRaycastResult(out var ui) && ui.gameObject != null)
            {
                if (VRUIInput.IsXRModuleActive()) return;
                var uiButton = ui.gameObject.GetComponentInParent<UnityEngine.UI.Button>();
                var proxy = VRUIButtonProxy.For(uiButton);
                if (proxy != null && proxy.Poke != null && proxy.Poke.PressFromRay(XRInteractableBridge.For(gi), hand)) TriggerClicks++;
                return;
            }
            var go = Target(hand, false);
            if (go == null) return;
            if (TriggerIntercept != null && TriggerIntercept(hand, go)) { TriggerClicks++; return; }
            var who = XRInteractableBridge.For(gi);
            var button = go.GetComponentInParent<VRPokeButton>();
            if (button != null)
            {
                if (button.PressFromRay(who, hand)) TriggerClicks++;
                return;
            }
            var ib = go.GetComponentInParent<InteractableBehaviour>();
            if (ib == null || ib.IsGrabbable || !ib.CanInteract(who)) return;
            ib.UseStarted(who);
            ib.UseEnded(who);
            TriggerClicks++;
        }

        void OnPressed(VRButton button, Handedness h)
        {
            var hand = VRHand.Get(h);
            if (hand == null || hand.GrabInteractor == null) return;
            var who = XRInteractableBridge.For(hand.GrabInteractor);
            if (button == VRButton.Secondary)
            {
                var go = Target(hand, true);
                var s = go != null ? go.GetComponentInParent<ISecondaryAction>() : null;
                if (s == null && VRAssist.OneHand)
                {
                    // One-hand assist: the other hand holds the item (extinguisher pin, kit lid, AED shock).
                    var other = VRHand.Get(h == Handedness.Left ? Handedness.Right : Handedness.Left);
                    var held = other != null && other.GrabInteractor != null && other.GrabInteractor.hasSelection
                        ? ((Component)other.GrabInteractor.interactablesSelected[0]).gameObject : null;
                    s = held != null ? held.GetComponentInParent<ISecondaryAction>() : null;
                    if (s != null) who = XRInteractableBridge.For(other.GrabInteractor);
                }
                if (s == null) return;
                s.Secondary(who);
                SecondaryCount++;
            }
            else if (button == VRButton.Primary)
            {
                var go = Target(hand, false);
                if (PrimaryIntercept != null && PrimaryIntercept(hand, go)) { PrimaryCount++; return; }
                var ib = go != null ? go.GetComponentInParent<InteractableBehaviour>() : null;
                if (ib == null || ib.IsGrabbable || !ib.CanInteract(who)) return;
                ib.UseStarted(who);
                ib.UseEnded(who);
                PrimaryCount++;
            }
        }

        /// <summary>The item a hand acts on: held (if allowed), else the closest hovered one.</summary>
        static readonly System.Collections.Generic.List<UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable> s_Valid = new();

        public static GameObject Target(VRHand hand, bool allowHeld)
        {
            var gi = hand.GrabInteractor;
            if (gi == null) return null;
            if (allowHeld && gi.hasSelection) return ((Component)gi.interactablesSelected[0]).gameObject;
            // XRI's own ranking first (best target of the ray / near cast): the far ray is a cone that can hover
            // several buttons at once, and "nearest to the palm" picked the lowest one, not the one aimed at.
            s_Valid.Clear();
            gi.GetValidTargets(s_Valid);
            foreach (var v in s_Valid)
                if (v is Component vc && vc != null && v is UnityEngine.XR.Interaction.Toolkit.Interactables.IXRHoverInteractable hv && gi.IsHovering(hv)) return vc.gameObject;
            GameObject best = null; float bd = float.MaxValue;
            Vector3 p = hand.PalmPosition;
            foreach (var h in gi.interactablesHovered)
            {
                var c = h as Component;
                if (c == null) continue;
                float d = (c.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = c.gameObject; }
            }
            return best;
        }
    }

    /// <summary>
    /// Mouse + keyboard play of VR through the XR Interaction Simulator. <see cref="OneHand"/> (on while the simulator
    /// runs) lets one simulated controller do what a player does with two hands: A / X pulls the pin of the
    /// extinguisher held in the other hand, the nozzle follows the holding controller, keys 1 / 2 / 3 choose in the
    /// colleague menu, trigger clicks what the ray points at, wrist menu › Secours › Téléphone en main.
    /// </summary>
    public static class VRAssist
    {
        public static bool OneHand { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => OneHand = false;
    }
}
