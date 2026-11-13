using Project.AI;
using Project.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Project.FirstAid
{
    /// <summary>
    /// Protection civile ambulance (ST4): after a correct call it drives in from the road to the bay with
    /// blue beacons (1.5 Hz) and siren, two rescuers walk to the victims; talking to the team leader opens the
    /// hand-over (MIST: mechanism, injuries, signs, treatment) logged for the report.
    /// </summary>
    public sealed class Ambulance : MonoBehaviour
    {
        [SerializeField] Transform road;
        [SerializeField] Transform bay;
        [SerializeField] Light[] beacons;
        [SerializeField] AudioSource siren;
        [SerializeField] NavMeshAgent[] rescuers;
        [SerializeField] Transform victimArea;

        float _arriveAt = -1f;
        float _t;
        public bool Dispatched { get; private set; }
        public bool Arrived { get; private set; }
        public bool HandedOver { get; private set; }
        public float Eta => _arriveAt < 0f ? -1f : Mathf.Max(0f, _arriveAt - Time.time);

        public static Ambulance Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            if (road != null) transform.SetPositionAndRotation(road.position, road.rotation);
            foreach (var r in rescuers) if (r != null) r.gameObject.SetActive(false);
            SetBeacons(false);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Dispatch(float delay)
        {
            if (Dispatched) return;
            Dispatched = true;
            _arriveAt = Time.time + delay;
            DecisionLog.Shared.Add("FA_AMBULANCE_DISPATCHED", "ETA " + Mathf.RoundToInt(delay) + " s", DecisionSeverity.Info, "Call");
        }

        void Update()
        {
            if (!Dispatched || Arrived) { Beacons(); return; }
            float left = _arriveAt - Time.time;
            if (left > 12f) return;
            if (siren != null && !siren.isPlaying) siren.Play();
            // Last 12 s: drive from the road to the bay.
            _t = Mathf.Clamp01(1f - left / 12f);
            float e = _t * _t * (3f - 2f * _t);
            if (road != null && bay != null)
                transform.SetPositionAndRotation(Vector3.Lerp(road.position, bay.position, e), Quaternion.Slerp(road.rotation, bay.rotation, e));
            Beacons();
            if (_t >= 1f) Arrive();
        }

        void Arrive()
        {
            Arrived = true;
            if (siren != null) siren.Stop();
            DecisionLog.Shared.Add("FA_AMBULANCE_ARRIVED", "Protection civile on scene", DecisionSeverity.Info, "Call");
            for (int i = 0; i < rescuers.Length; i++)
            {
                var r = rescuers[i];
                if (r == null) continue;
                r.gameObject.SetActive(true);
                r.enabled = true;
                r.Warp(transform.position + transform.right * (1.5f + i));
                if (victimArea != null) r.SetDestination(victimArea.position + Vector3.right * (i * 1.2f - 0.6f));
                var ca = r.GetComponent<CharacterAnimator>();
                if (ca != null) ca.SetAction(CharAction.None);
            }
        }

        void LateUpdate()
        {
            foreach (var r in rescuers)
            {
                if (r == null || !r.gameObject.activeSelf) continue;
                var ca = r.GetComponent<CharacterAnimator>();
                if (ca == null) continue;
                ca.SetSpeed(r.velocity.magnitude);
                if (!r.pathPending && r.remainingDistance < 0.5f && ca.Action == CharAction.None) ca.SetAction(CharAction.Kneel);
            }
        }

        void Beacons()
        {
            SetBeacons(Dispatched && Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f);
        }

        void SetBeacons(bool on)
        {
            if (beacons == null) return;
            foreach (var b in beacons) if (b != null) b.enabled = on;
        }

        /// <summary>Hand-over to the team leader: completeness of the MIST report (0-4 items).</summary>
        public void HandOver(int mistItems, string summary)
        {
            if (!Arrived || HandedOver) return;
            HandedOver = true;
            DecisionLog.Shared.Add("FA_HANDOVER", mistItems + "/4 MIST – " + summary, mistItems >= 4 ? DecisionSeverity.Good : mistItems >= 2 ? DecisionSeverity.Warning : DecisionSeverity.Error, "Handover");
        }
    }
}
