using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// VR doors, per hand (on each VRHand):
    /// <list type="bullet">
    /// <item>Heat check: the BACK of the hand held against the door leaf (≤ 7 cm, facing it) for 0.8 s → the door's heat
    /// check (haptic pulse scaled by the surface temperature, glow, DOOR_CHECKED log) — same check as the desktop hover.</item>
    /// <item>Grab the handle (grip) and swing: the leaf follows the hand around the hinge; opening past 25° counts as
    /// opening it (hot-door logs, NPC passage), closing below 5° as closing it; let go and the closer takes over.</item>
    /// <item>Push: the palm pressing the leaf (hand held back by it ≥ 4 cm) pushes it open.</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(VRHand))]
    public sealed class VRDoorHands : MonoBehaviour
    {
        public const float CheckSeconds = 0.8f;
        public const float CheckDistance = 0.07f;

        VRHand _hand;
        FireDoor _checkDoor;
        float _checkT;
        FireDoor _pushDoor;
        float _push;
        readonly Collider[] _near = new Collider[12];

        public FireDoor DrivenDoor { get; private set; }

        void Awake() => _hand = GetComponent<VRHand>();

        void LateUpdate()
        {
            if (_hand.GrabInteractor == null) return;
            var who = XRInteractableBridge.For(_hand.GrabInteractor);
            float dt = Time.deltaTime;

            // Heat check with the back of the hand (not while holding something).
            FireDoor door = null;
            if (_hand.Held == null)
            {
                Vector3 back = _hand.BackOfHand;
                Vector3 p = _hand.PalmPosition + back * 0.03f;
                int n = Physics.OverlapSphereNonAlloc(p, CheckDistance, _near, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n && door == null; i++)
                {
                    var d = _near[i].GetComponentInParent<FireDoor>();
                    if (d == null) continue;
                    Vector3 toDoor = _near[i].ClosestPoint(p) - p;
                    if (toDoor.sqrMagnitude < 1e-6f || Vector3.Dot(toDoor.normalized, back) > 0.3f) door = d;
                }
            }
            if (door != null && door == _checkDoor) _checkT += dt; else { _checkDoor = door; _checkT = 0f; }
            if (_checkDoor != null && _checkT >= CheckSeconds && _checkT - dt < CheckSeconds) _checkDoor.CheckHeat(who);

            // Palm push: the hand is held back by a closed door leaf.
            FireDoor pushed = null;
            if (_hand.Blocked && _hand.Held == null)
            {
                Vector3 deficit = _hand.Tracked.position - _hand.transform.position;
                int n = Physics.OverlapSphereNonAlloc(_hand.PalmPosition, 0.08f, _near, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n && pushed == null; i++) pushed = _near[i].GetComponentInParent<FireDoor>();
                if (pushed != null && !pushed.IsOpen && pushed.DriverHand == null)
                {
                    _push = pushed == _pushDoor ? _push : 0f;
                    if (deficit.magnitude >= 0.04f) pushed.PushOpen(who, deficit);
                }
            }
            _pushDoor = pushed;
        }
    }
}
