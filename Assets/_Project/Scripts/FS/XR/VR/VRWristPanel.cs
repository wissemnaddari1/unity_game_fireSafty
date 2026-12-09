using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// The VR wrist panel (objective, timers, health / air, evacuation map): a flat world-space canvas riding on the
    /// visible left hand, ~12 cm wide, lying over the back of the wrist and tilted 30° toward the face, readable from
    /// the face side (never mirrored). It fades in only while the player looks at the wrist (watch check: panel face
    /// toward the eyes, within arm's reach) and fades out otherwise. Desktop: hidden.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public sealed class VRWristPanel : MonoBehaviour
    {
        /// <summary>Panel width in the world (m).</summary>
        public const float Width = 0.12f;
        /// <summary>Tilt of the panel face from straight up toward the player (degrees).</summary>
        public const float Tilt = 30f;
        /// <summary>Panel centre in the left hand's frame (controller grip: +Z fingers, +Y up): over the back of the wrist.</summary>
        public static readonly Vector3 LocalPosition = new Vector3(-0.035f, 0.05f, -0.125f);
        /// <summary>Watch check: the face must point within ~53° of the eyes, closer than this (m).</summary>
        public const float FacingDot = 0.6f, MaxDistance = 0.75f;
        const float FadeSpeed = 8f;

        /// <summary>Tests and screenshots: show the panel whatever the wrist pose.</summary>
        public static bool ForceVisible;

        public static VRWristPanel Instance { get; private set; }

        CanvasGroup _group;
        Canvas _canvas;
        float _alpha;

        /// <summary>Current fade (0 hidden .. 1 shown).</summary>
        public float Alpha => _alpha;
        /// <summary>The look-at-wrist gate is open this frame.</summary>
        public bool Facing { get; private set; }
        public RectTransform Rect => (RectTransform)transform;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ForceVisible = false; Instance = null; }

        /// <summary>Local rotation on the hand: face (canvas -Z) up and tilted toward the elbow / eyes, text up = toward the fingers.</summary>
        public static Quaternion LocalRotation
        {
            get
            {
                float t = Tilt * Mathf.Deg2Rad;
                Vector3 face = new Vector3(0f, Mathf.Cos(t), -Mathf.Sin(t));   // toward the viewer
                Vector3 up = new Vector3(0f, Mathf.Sin(t), Mathf.Cos(t));      // top of the text: away from the viewer
                return Quaternion.LookRotation(-face, up);                    // uGUI reads from the -Z side
            }
        }

        void Awake()
        {
            Instance = this;
            _canvas = GetComponent<Canvas>();
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>World width of the panel (m), from its rect and scale.</summary>
        public float WorldWidth => Rect.rect.width * transform.lossyScale.x;

        void LateUpdate()
        {
            var hand = VRHand.Left;
            bool vr = PlayerLocator.IsVR && hand != null;
            if (vr && transform.parent != hand.transform)
            {
                transform.SetParent(hand.transform, false);
                float scale = Width / Mathf.Max(1f, Rect.rect.width);
                transform.localScale = Vector3.one * scale;
            }
            if (vr)
            {
                transform.localPosition = LocalPosition;
                transform.localRotation = LocalRotation;
            }

            Facing = false;
            var head = PlayerLocator.Head;
            if (vr && head != null)
            {
                Vector3 toHead = head.position - transform.position;
                float d = toHead.magnitude;
                Facing = d < MaxDistance && d > 1e-4f && Vector3.Dot(-transform.forward, toHead / d) > FacingDot;
            }
            float target = vr && (Facing || ForceVisible) ? 1f : 0f;
            _alpha = ForceVisible && vr ? 1f : Mathf.MoveTowards(_alpha, target, FadeSpeed * Time.unscaledDeltaTime);
            _group.alpha = _alpha;
            if (_canvas.enabled != _alpha > 0.001f) _canvas.enabled = _alpha > 0.001f;
        }
    }
}
