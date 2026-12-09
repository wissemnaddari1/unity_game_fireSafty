using Project.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FS.XR
{
    /// <summary>
    /// VR face buttons → the shared interaction logic, per hand (desktop parity):
    /// A / X = Secondary (desktop Q: pull pin, open / close kit or AED, shock, next victim action, NPC "go to exit")
    /// on what that hand holds, else on what it points at / touches; B / Y = Primary (desktop E press on a non-grabbable:
    /// call point, isolator, valve, wall button, door, NPC "follow me", victim action) at what that hand points at.
    /// </summary>
    [RequireComponent(typeof(VRInputMap))]
    public sealed class VRActionRouter : MonoBehaviour
    {
        VRInputMap _map;

        public static int SecondaryCount { get; private set; }
        public static int PrimaryCount { get; private set; }

        void Awake() => _map = GetComponent<VRInputMap>();
        void OnEnable() { if (_map != null) _map.Pressed += OnPressed; }
        void OnDisable() { if (_map != null) _map.Pressed -= OnPressed; }

        void OnPressed(VRButton button, Handedness h)
        {
            var hand = VRHand.Get(h);
            if (hand == null || hand.GrabInteractor == null) return;
            var who = XRInteractableBridge.For(hand.GrabInteractor);
            if (button == VRButton.Secondary)
            {
                var go = Target(hand, true);
                var s = go != null ? go.GetComponentInParent<ISecondaryAction>() : null;
                if (s == null) return;
                s.Secondary(who);
                SecondaryCount++;
            }
            else if (button == VRButton.Primary)
            {
                var go = Target(hand, false);
                var ib = go != null ? go.GetComponentInParent<InteractableBehaviour>() : null;
                if (ib == null || ib.IsGrabbable || !ib.CanInteract(who)) return;
                ib.UseStarted(who);
                ib.UseEnded(who);
                PrimaryCount++;
            }
        }

        /// <summary>The item a hand acts on: held (if allowed), else the closest hovered one.</summary>
        static GameObject Target(VRHand hand, bool allowHeld)
        {
            var gi = hand.GrabInteractor;
            if (allowHeld && gi.hasSelection) return ((Component)gi.interactablesSelected[0]).gameObject;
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
}
