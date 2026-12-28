using Project.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Guided mode: soft chevrons on the floor along the walkable way to the current target, a few metres ahead of the
    /// player only, fading out near the goal. Also gives the guide card the way to go (next corner) and the distance on
    /// foot, so its arrow never points through a wall.
    /// </summary>
    public sealed class GuideTrail : MonoBehaviour
    {
        const int Count = 12;
        const float Spacing = 0.65f, First = 1.4f, Lift = 0.03f;

        const float Size = 0.42f;

        Mesh _mesh;
        MeshRenderer _renderer;
        Material _mat;
        readonly Vector3[] _verts = new Vector3[Count * 4];
        readonly Color[] _colors = new Color[Count * 4];
        readonly Vector3[] _corners = new Vector3[48];
        NavMeshPath _path, _probe;
        int _cornerCount;
        Transform _target;
        Vector3 _targetAt, _goal;
        bool _hasGoal;
        float _next, _alpha;

        /// <summary>The chevrons may show (the card hides them while fighting the fire, waiting, or in Evaluation mode).</summary>
        public bool Show { get; set; }
        public bool HasPath => _cornerCount > 1;
        /// <summary>Chevrons drawn now.</summary>
        public int Drawn { get; private set; }
        /// <summary>Distance on foot to the target (m), straight line when there is no way on the floor.</summary>
        public float Distance { get; private set; }
        /// <summary>The next point to walk to.</summary>
        public Vector3 Next { get; private set; }

        /// <summary>The point of the way that many metres ahead (its end when shorter).</summary>
        public Vector3 Ahead(float metres)
        {
            if (_cornerCount < 2) return Next;
            return Along(metres, out var p, out _) ? p : _corners[_cornerCount - 1];
        }

        void Awake()
        {
            _path = new NavMeshPath(); _probe = new NavMeshPath();
            // One mesh of flat quads, vertex colours .
            var uv = new Vector2[Count * 4];
            var tri = new int[Count * 6];
            for (int i = 0; i < Count; i++)
            {
                int v = i * 4, t = i * 6;
                uv[v] = new Vector2(0f, 0f); uv[v + 1] = new Vector2(0f, 1f); uv[v + 2] = new Vector2(1f, 1f); uv[v + 3] = new Vector2(1f, 0f);
                tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2; tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
            }
            _mesh = new Mesh { name = "GuideTrail", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts; _mesh.uv = uv; _mesh.colors = _colors; _mesh.triangles = tri;
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            _mat = new Material(sh) { name = "GuideTrail", hideFlags = HideFlags.DontSave, mainTexture = UiKit.Chevron.texture };
            _renderer.sharedMaterial = _mat;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mat != null) Destroy(_mat);
        }

        public void SetTarget(Transform t)
        {
            if (t == _target) return;
            _target = t;
            _hasGoal = false;
            _cornerCount = 0;
            _next = 0f;
        }

        void Update()
        {
            var body = PlayerLocator.Body;
            if (_target == null || body == null) { _cornerCount = 0; Distance = 0f; Draw(default, false); return; }
            if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 0.4f; Find(body.position); }
            Draw(body.position, Show && HasPath);
        }

        void Find(Vector3 from)
        {
            Vector3 t = _target.position;
            _cornerCount = 0;
            Next = t;
            Vector3 flat = t - from; flat.y = 0f;
            float straight = Distance = flat.magnitude;
            if (!NavMesh.SamplePosition(from, out var start, 1.5f, NavMesh.AllAreas)) return;
            if (!_hasGoal || (t - _targetAt).sqrMagnitude > 0.25f) FindGoal(start.position, t);
            if (!_hasGoal || !NavMesh.CalculatePath(start.position, _goal, NavMesh.AllAreas, _path) || _path.status == NavMeshPathStatus.PathInvalid) return;
            _cornerCount = _path.GetCornersNonAlloc(_corners);
            if (_cornerCount < 2) return;
            float d = 0f;
            for (int i = 1; i < _cornerCount; i++) d += Vector3.Distance(_corners[i - 1], _corners[i]);
            // Right in front of it (over a counter, across a desk): no detour.
            Distance = straight < 1.6f && Mathf.Abs(t.y - from.y) < 2.2f ? Mathf.Min(d, straight) : d;
            Next = _corners[_cornerCount - 1];
            for (int i = 1; i < _cornerCount; i++)
                if ((_corners[i] - from).sqrMagnitude > 0.8f * 0.8f) { Next = _corners[i]; break; }
        }

        /// <summary>
        /// The floor in front of the target. An item on a wall is as close to the floor of the next room as to its own:
        /// of the floor points around it, the one that sees it and is the shortest walk away.
        /// </summary>
        void FindGoal(Vector3 from, Vector3 target)
        {
            _hasGoal = false;
            _targetAt = target;
            float best = float.MaxValue;
            for (int i = 0; i < 9; i++)
            {
                Vector3 off = i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 0.75f;
                Vector3 p = target + off; p.y = Mathf.Min(target.y, from.y + 0.2f) + 0.1f;
                if (!NavMesh.SamplePosition(p, out var hit, i == 0 ? 0.6f : 0.35f, NavMesh.AllAreas)) continue;
                if (!NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, _probe) || _probe.status != NavMeshPathStatus.PathComplete) continue;
                Vector3 eye = hit.position; eye.y = target.y;
                float cost = 0f;
                var c = _probe.corners;
                for (int k = 1; k < c.Length; k++) cost += Vector3.Distance(c[k - 1], c[k]);
                if (Physics.Linecast(eye, target, out var wall, LayerMask.GetMask("Default", "Environment"), QueryTriggerInteraction.Ignore)
                    && !wall.collider.transform.IsChildOf(_target) && !_target.IsChildOf(wall.collider.transform)) cost += 30f; // behind a wall
                if (cost < best) { best = cost; _goal = hit.position; _hasGoal = true; }
            }
            // Out of reach on the floor (outside the mesh): the nearest floor.
            if (!_hasGoal && NavMesh.SamplePosition(target, out var any, 3f, NavMesh.AllAreas)) { _goal = any.position; _hasGoal = true; }
        }

        void Draw(Vector3 from, bool on)
        {
            _alpha = Mathf.MoveTowards(_alpha, on ? 1f : 0f, Time.unscaledDeltaTime * 2.5f);
            Drawn = 0;
            if (_alpha <= 0f || _cornerCount < 2) { _renderer.enabled = false; return; }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // vertices in world space
            float total = 0f;
            for (int i = 1; i < _cornerCount; i++) total += Vector3.Distance(_corners[i - 1], _corners[i]);
            for (int i = 0; i < Count; i++)
            {
                float at = First + i * Spacing;
                int v = i * 4;
                if (at > total - 0.5f || !Along(at, out var p, out var dir))
                {
                    _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = from;
                    continue;
                }
                Drawn++;
                Vector3 up = dir * (Size * 0.5f), side = Vector3.Cross(Vector3.up, dir) * (Size * 0.5f);
                p += Vector3.up * Lift;
                _verts[v] = p - side - up; _verts[v + 1] = p - side + up; _verts[v + 2] = p + side + up; _verts[v + 3] = p + side - up;
                // A slow wave running towards the goal (well under any flicker limit), fading with distance.
                float wave = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 3f - i * 0.8f);
                float fade = 1f - 0.7f * i / Count;
                var c = UiKit.Accent; c.a = _alpha * fade * wave;
                _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = c;
            }
            _mesh.vertices = _verts;
            _mesh.colors = _colors;
            _mesh.RecalculateBounds();
            _renderer.enabled = Drawn > 0;
        }

        bool Along(float at, out Vector3 p, out Vector3 dir)
        {
            for (int i = 1; i < _cornerCount; i++)
            {
                Vector3 seg = _corners[i] - _corners[i - 1];
                float l = seg.magnitude;
                if (at <= l && l > 1e-3f)
                {
                    dir = seg; dir.y = 0f;
                    dir = dir.sqrMagnitude > 1e-5f ? dir.normalized : Vector3.forward;
                    p = _corners[i - 1] + seg * (at / l);
                    return true;
                }
                at -= l;
            }
            p = dir = default;
            return false;
        }
    }
}
