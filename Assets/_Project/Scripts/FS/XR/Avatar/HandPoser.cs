using UnityEngine;

namespace Project.FS.XR
{
    public enum HandPose { Open, Relaxed, Grip, GripHandle, Pinch, Point }

    /// <summary>
    /// Finger poses for a rigged hand (XR Hands model: Wrist, Palm, and Metacarpal / Proximal / Intermediate /
    /// Distal / Tip per finger). Each joint flexes about its own axis, found from the rest pose (toward the palm
    /// for the four fingers, across the palm for the thumb), so the same code drives the left and the right hand.
    /// Poses: open, relaxed, grip (kit, AED, blanket case), grip on a handle (extinguisher), pinch (blanket tab,
    /// pin), point. <see cref="SetPose"/> blends smoothly; <see cref="Squeeze"/> tightens the grip (trigger).
    /// </summary>
    public sealed class HandPoser : MonoBehaviour
    {
        [SerializeField] Transform frame;          // hand frame: +Z fingers, +Y back of the hand, +X right
        [SerializeField] bool rightHand = true;
        [SerializeField] Transform[] thumb = new Transform[3];
        [SerializeField] Transform[] index = new Transform[3];
        [SerializeField] Transform[] middle = new Transform[3];
        [SerializeField] Transform[] ring = new Transform[3];
        [SerializeField] Transform[] little = new Transform[3];
        [SerializeField] float blendSpeed = 14f;

        // Flexion in degrees for (proximal, intermediate, distal): thumb, index, middle, ring, little.
        static readonly float[][] s_Poses =
        {
            /* Open       */ new[] { 4f, 4f, 4f,   4f, 4f, 3f,   4f, 4f, 3f,   4f, 4f, 3f,   4f, 4f, 3f },
            /* Relaxed    */ new[] { 8f, 6f, 8f,   9f, 13f, 7f,   12f, 16f, 9f,   15f, 19f, 10f,   18f, 22f, 12f },
            /* Grip       */ new[] { 26f, 28f, 34f,   62f, 76f, 48f,   66f, 80f, 50f,   68f, 82f, 52f,   70f, 84f, 54f },
            /* GripHandle */ new[] { 20f, 24f, 28f,   48f, 64f, 40f,   52f, 68f, 42f,   54f, 70f, 44f,   56f, 72f, 46f },
            /* Pinch      */ new[] { 24f, 22f, 26f,   42f, 46f, 26f,   30f, 36f, 20f,   34f, 40f, 22f,   38f, 44f, 24f },
            /* Point      */ new[] { 26f, 26f, 28f,   4f, 4f, 3f,   66f, 80f, 50f,   68f, 82f, 52f,   70f, 84f, 54f },
        };

        // Full fist (curl = 1) per joint; curl 0 = Open. Used by the continuous (VR) finger curls.
        static readonly float[] s_Fist = { 34f, 36f, 44f,   80f, 95f, 62f,   82f, 97f, 64f,   84f, 98f, 66f,   86f, 100f, 68f };

        readonly float[] _curls = new float[5];
        bool _useCurls;

        Transform[] _joints;
        Quaternion[] _rest;
        Vector3[] _axis;
        readonly float[] _current = new float[15];
        HandPose _target = HandPose.Relaxed;
        bool _ready;

        public HandPose Pose => _target;
        public float Squeeze { get; set; }
        public int JointCount { get { Init(); return _joints.Length; } }
        public Transform IndexTip => index != null && index.Length == 3 && index[2] != null && index[2].childCount > 0 ? index[2].GetChild(0) : null;
        public Transform Frame => frame;

        public void Configure(Transform handFrame, bool right, Transform[] t, Transform[] i, Transform[] m, Transform[] r, Transform[] l)
        {
            frame = handFrame; rightHand = right; thumb = t; index = i; middle = m; ring = r; little = l;
            _ready = false;
        }

        void Awake() => Init();

        void Init()
        {
            if (_ready) return;
            _joints = new Transform[15];
            var groups = new[] { thumb, index, middle, ring, little };
            for (int g = 0; g < 5; g++)
                for (int k = 0; k < 3; k++) _joints[g * 3 + k] = groups[g] != null && k < groups[g].Length ? groups[g][k] : null;
            _rest = new Quaternion[15];
            _axis = new Vector3[15];
            Vector3 up = frame != null ? frame.up : Vector3.up, right = frame != null ? frame.right : Vector3.right;
            // Where a fingertip goes when the finger closes: into the palm; the thumb also sweeps across the palm.
            Vector3 fingerClose = -up;
            Vector3 thumbClose = (right * (rightHand ? 0.6f : -0.6f) - up * 0.8f).normalized;
            for (int j = 0; j < 15; j++)
            {
                var t = _joints[j];
                if (t == null) continue;
                _rest[j] = t.localRotation;
                Vector3 dir = t.childCount > 0 ? (t.GetChild(0).position - t.position).normalized : (frame != null ? frame.forward : Vector3.forward);
                Vector3 worldAxis = Vector3.Cross(dir, j < 3 ? thumbClose : fingerClose).normalized;
                _axis[j] = Quaternion.Inverse(t.rotation) * worldAxis;
            }
            _ready = true;
            for (int j = 0; j < 15; j++) _current[j] = s_Poses[(int)_target][j];
        }

        public void SetPose(HandPose pose) { _target = pose; _useCurls = false; }

        /// <summary>Continuous finger curls (0 open .. 1 fist): thumb, index, middle, ring, little. VR controllers / grab poses.</summary>
        public void SetCurls(float thumb, float index, float middle, float ring, float little)
        {
            _curls[0] = Mathf.Clamp01(thumb); _curls[1] = Mathf.Clamp01(index); _curls[2] = Mathf.Clamp01(middle);
            _curls[3] = Mathf.Clamp01(ring); _curls[4] = Mathf.Clamp01(little);
            _useCurls = true;
        }

        public bool UsingCurls => _useCurls;

        /// <summary>Current flexion (degrees) of a joint, 0..14 (finger * 3 + phalanx). Tests read it.</summary>
        public float JointAngle(int j) => _current[j];

        /// <summary>Target flexion for a joint from the curls (pure, testable).</summary>
        public static float CurlAngle(int joint, float curl) => Mathf.Lerp(s_Poses[(int)HandPose.Open][joint], s_Fist[joint], Mathf.Clamp01(curl));

        /// <summary>Jump to a pose now (edit mode, tests, first frame).</summary>
        public void ApplyImmediate(HandPose pose)
        {
            Init();
            _target = pose;
            for (int j = 0; j < 15; j++) _current[j] = s_Poses[(int)pose][j];
            Write();
        }

        void LateUpdate()
        {
            Init();
            float k = 1f - Mathf.Exp(-blendSpeed * Time.deltaTime);
            var target = s_Poses[(int)_target];
            for (int j = 0; j < 15; j++)
            {
                float baseAngle = _useCurls ? CurlAngle(j, _curls[j / 3]) : target[j];
                float goal = baseAngle + (j >= 3 ? Squeeze * 10f : Squeeze * 4f);
                _current[j] = Mathf.Lerp(_current[j], goal, k);
            }
            Write();
        }

        void Write()
        {
            for (int j = 0; j < 15; j++)
                if (_joints[j] != null) _joints[j].localRotation = _rest[j] * Quaternion.AngleAxis(_current[j], _axis[j]);
        }
    }
}
