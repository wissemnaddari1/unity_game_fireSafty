using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FS.XR
{
    /// <summary>
    /// VR belt: hip left / hip right / chest sockets that follow the body (height scales with the real eye height, so
    /// they stay at the hips when crouching). Small items (gloves, dressings, scissors, phone, CPR mask, pads) carry the
    /// belt interaction layer and snap in when released near one; grabbing them takes them back out.
    /// </summary>
    public sealed class VRBeltSockets : MonoBehaviour
    {
        /// <summary>Interaction layer bit used only by belt sockets and belt-able items.</summary>
        public const int BeltLayerBit = 30;

        static readonly (string name, Vector3 local, float heightFactor)[] s_Slots =
        {
            ("Belt_HipL", new Vector3(-0.2f, 0f, 0.04f), 0.57f),
            ("Belt_HipR", new Vector3(0.2f, 0f, 0.04f), 0.57f),
            ("Belt_Chest", new Vector3(-0.1f, 0f, 0.12f), 0.8f),
        };

        VRBodyController _body;
        readonly Transform[] _slots = new Transform[3];

        public XRSocketInteractor[] Sockets { get; private set; }

        public static int BeltMask => 1 << BeltLayerBit;

        void Start()
        {
            _body = GetComponent<VRBodyController>();
            if (_body == null) { enabled = false; return; }
            Sockets = new XRSocketInteractor[s_Slots.Length];
            for (int i = 0; i < s_Slots.Length; i++)
            {
                var go = new GameObject(s_Slots[i].name);
                go.SetActive(false);
                go.transform.SetParent(_body.BodyAnchor, false);
                int player = LayerMask.NameToLayer("Player");
                if (player >= 0) go.layer = player;
                var col = go.AddComponent<SphereCollider>();
                col.isTrigger = true;
                col.radius = 0.12f;
                var socket = go.AddComponent<XRSocketInteractor>();
                socket.interactionLayers = BeltMask;
                socket.showInteractableHoverMeshes = false;
                socket.recycleDelayTime = 0.6f;
                socket.socketSnappingRadius = 0.12f;
                go.SetActive(true);
                _slots[i] = go.transform;
                Sockets[i] = socket;
            }
            LateUpdate();
        }

        void LateUpdate()
        {
            if (_body == null || Sockets == null) return;
            float eye = Mathf.Max(0.4f, _body.HeadHeight);
            for (int i = 0; i < _slots.Length; i++)
            {
                var s = s_Slots[i];
                _slots[i].localPosition = new Vector3(s.local.x, eye * s.heightFactor, s.local.z);
            }
        }
    }
}
