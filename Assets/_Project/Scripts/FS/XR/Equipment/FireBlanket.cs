using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Fire blanket pulled from its wall case by the tabs. Held: an unfolded sheet you hold up as a
    /// shield. Released (VR) or used (desktop click) over a small fire (pan, bin) or a person whose
    /// clothes burn: it drapes over the target and smothers it. Lifting it again too early lets the
    /// fire re-ignite (simulation). The sheet is a runtime-deformed mesh (allocation-free updates).
    /// </summary>
    public sealed class FireBlanket : InteractableBehaviour
    {
        enum State { Folded, Held, Draped, Dropped }

        const int Res = 13;

        [SerializeField] GameObject foldedVisual;
        [SerializeField] MeshFilter clothFilter;
        [SerializeField] MeshRenderer clothRenderer;
        [SerializeField] float size = 1.2f;
        [SerializeField] float reach = 1.3f;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip unfoldClip;
        [SerializeField] AudioClip smotherClip;
        [Header("Grab area (local): in its wall case the hand can take it anywhere on the case, not only by the tabs")]
        [SerializeField] Vector3 caseGrabCenter = new Vector3(0f, 0.12f, -0.025f);
        [SerializeField] Vector3 caseGrabSize = new Vector3(0.34f, 0.46f, 0.15f);

        readonly Collider[] _overlap = new Collider[16];
        Vector3[] _verts;
        Mesh _mesh;
        State _state = State.Folded;
        int _smotherNode = -1;
        IBlanketTarget _person;
        float _time;
        float _drapeTop = 0.15f;
        BoxCollider _pack;
        Vector3 _packCenter, _packSize;

        public bool IsDeployed => _state != State.Folded;
        public bool IsSmothering => _smotherNode >= 0 || _person != null;

        protected override void Awake()
        {
            base.Awake();
            BuildMesh();
            _pack = GetComponent<BoxCollider>();
            if (_pack != null) { _packCenter = _pack.center; _packSize = _pack.size; }
            SetState(State.Folded);
        }

        void BuildMesh()
        {
            if (clothFilter == null) return;
            _mesh = new Mesh { name = "FireBlanketCloth" };
            _mesh.MarkDynamic();
            _verts = new Vector3[Res * Res];
            var uv = new Vector2[Res * Res];
            var tris = new int[(Res - 1) * (Res - 1) * 12];
            int t = 0;
            for (int y = 0; y < Res; y++)
                for (int x = 0; x < Res; x++)
                {
                    int i = y * Res + x;
                    uv[i] = new Vector2(x / (Res - 1f), y / (Res - 1f));
                    if (x == Res - 1 || y == Res - 1) continue;
                    int a = i, b = i + 1, c = i + Res, d = i + Res + 1;
                    // double-sided
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                    tris[t++] = a; tris[t++] = b; tris[t++] = c;
                    tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
            ShapeHeld(0f);
            _mesh.vertices = _verts;
            _mesh.uv = uv;
            _mesh.triangles = tris;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            clothFilter.sharedMesh = _mesh;
        }

        void SetState(State s)
        {
            _state = s;
            if (foldedVisual != null) foldedVisual.SetActive(s == State.Folded);
            if (clothRenderer != null) clothRenderer.enabled = s != State.Folded;
            if (_pack != null)
            {
                bool inCase = s == State.Folded;
                _pack.center = inCase ? caseGrabCenter : _packCenter;
                _pack.size = inCase ? caseGrabSize : _packSize;
            }
        }

        // ---------------------------------------------------------------- interaction

        protected override void OnGrabbed(IInteractor interactor)
        {
            if (_smotherNode >= 0 || _person != null) Lift();
            if (_state == State.Folded && audioSource != null && unfoldClip != null) audioSource.PlayOneShot(unfoldClip);
            SetState(State.Held);
            _time = 0f;
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            // Desktop: click = throw it over the fire in front of you (release path places it).
            var di = DesktopInteractor.Active;
            if (di != null && ReferenceEquals(Holder, di)) di.Release();
        }

        protected override void OnAfterRelease(bool docked)
        {
            if (_edgeSet && _state == State.Held && _mesh != null) { ShapeHeld(_time); Commit(); } // cloth where the hands left it
            _edgeSet = false;
            if (docked) { SetState(State.Folded); return; }
            if (!TryApply()) { SetState(State.Dropped); ShapeDropped(); Commit(); }
        }

        bool TryApply()
        {
            // Where the cloth is (held by a corner, the pivot can be a metre away from it).
            Vector3 p = clothRenderer != null && clothRenderer.enabled ? clothRenderer.bounds.center : transform.position;
            // 1. A person whose clothes are on fire (first aid link).
            int n = Physics.OverlapSphereNonAlloc(p, reach, _overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var target = _overlap[i].GetComponentInParent<IBlanketTarget>();
                if (target == null || !target.NeedsBlanket) continue;
                _person = target;
                Place(target.BlanketAnchor.position, 0.25f);
                target.BlanketApplied(true);
                Log(EquipCodes.BlanketApplied, DecisionSeverity.Good, "person");
                return true;
            }
            // 2. A burning fuel node (pan of oil, bin...).
            var fs = FireSystem.Instance;
            if (fs == null) return false;
            int node = fs.NearestBurningNode(p, reach);
            if (node < 0) return false;
            var outcome = fs.Smother(node, true);
            if (outcome == AgentOutcome.Ineffective)
            {
                fs.Smother(node, false);
                Log(EquipCodes.BlanketIneffective, DecisionSeverity.Warning, "fire too large");
                return false;
            }
            _smotherNode = node;
            var fo = fs.OwnerOf(node);
            float r = fo != null && fo.fuelType != null ? fo.fuelType.flameRadius : 0.2f;
            Place(fs.Sim.Position(node) + Vector3.up * 0.04f, r);
            if (audioSource != null && smotherClip != null) audioSource.PlayOneShot(smotherClip);
            Log(EquipCodes.BlanketApplied, DecisionSeverity.Good, fo != null ? fo.name : "fire");
            return true;
        }

        void Place(Vector3 topCenter, float radius)
        {
            var rb = Body;
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            transform.SetPositionAndRotation(topCenter, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            _drapeTop = Mathf.Max(0.08f, radius);
            SetState(State.Draped);
            ShapeDraped();
            Commit();
        }

        void Lift()
        {
            var fs = FireSystem.Instance;
            if (_smotherNode >= 0 && fs != null)
            {
                float temp = fs.Sim.Temperature(_smotherNode);
                bool stillHot = fs.Sim.State(_smotherNode) == NodeState.Burning || temp > fs.Sim.Fuel(_smotherNode).ignitionTemp * 0.8f;
                fs.Smother(_smotherNode, false);
                if (stillHot) Log(EquipCodes.BlanketLifted, DecisionSeverity.Warning, Mathf.RoundToInt(temp) + " °C");
            }
            if (_person != null) _person.BlanketApplied(false);
            _smotherNode = -1;
            _person = null;
        }

        void Log(string code, DecisionSeverity sev, string detail)
        {
            DecisionLog.Shared.Add(code, DisplayName + ": " + detail, sev, "Blanket");
            EquipmentEvents.Raise(code, DisplayName, transform.position);
        }

        // ---------------------------------------------------------------- cloth shapes

        void Update()
        {
            if (_state != State.Held || _mesh == null) return;
            _time += Time.deltaTime;
            ShapeHeld(_time);
            Commit();
        }

        bool _edgeSet;
        Vector3 _edgeA, _edgeB;

        /// <summary>
        /// Held by two corners (VR, one hand each): the top edge runs from hand to hand, with a little slack, and the
        /// cloth hangs straight down from it. Call every frame while both hands hold it; <see cref="ReleaseEdge"/> after.
        /// </summary>
        public void HoldEdge(Vector3 worldA, Vector3 worldB)
        {
            _edgeA = worldA; // world: converted when shaping (the item moves between the hands' update and the mesh's)
            _edgeB = worldB;
            _edgeSet = true;
        }

        public void ReleaseEdge() => _edgeSet = false;

        Transform ClothSpace => clothFilter != null ? clothFilter.transform : transform;

        void ShapeHeldTwoHands(float time)
        {
            var space = ClothSpace; // the mesh lives in the cloth renderer's local space
            Vector3 a = space.InverseTransformPoint(_edgeA), b = space.InverseTransformPoint(_edgeB);
            Vector3 down = space.InverseTransformVector(Vector3.down).normalized;
            Vector3 across = b - a;
            float span = across.magnitude;
            float slack = Mathf.Max(0f, size - span) * 0.5f; // a shorter span lets the top edge sag between the hands
            Vector3 outward = Vector3.Cross(across.normalized, down).normalized;
            for (int y = 0; y < Res; y++)
                for (int x = 0; x < Res; x++)
                {
                    float u = x / (Res - 1f), v = y / (Res - 1f);
                    Vector3 top = Vector3.Lerp(a, b, u) + down * (Mathf.Sin(u * Mathf.PI) * slack);
                    float wave = Mathf.Sin(time * 2.1f + u * 5f + v * 3f) * 0.025f * v;
                    float belly = Mathf.Sin(u * Mathf.PI) * 0.05f * v;
                    _verts[y * Res + x] = top + down * (v * size) + outward * (wave + belly);
                }
        }

        void ShapeHeld(float time)
        {
            if (_verts == null) return;
            if (_edgeSet && _state == State.Held) { ShapeHeldTwoHands(time); return; }
            float half = size * 0.5f;
            for (int y = 0; y < Res; y++)
                for (int x = 0; x < Res; x++)
                {
                    float u = x / (Res - 1f), v = y / (Res - 1f);
                    float px = (u - 0.5f) * size;
                    float py = -v * size;                       // hangs down from the grip (top edge)
                    float sag = Mathf.Sin(u * Mathf.PI) * 0.06f * (1f - v * 0.3f);
                    float wave = Mathf.Sin(time * 2.1f + u * 5f + v * 3f) * 0.025f * v;
                    _verts[y * Res + x] = new Vector3(px * (1f - v * 0.08f), py + sag * 0.3f, 0.12f + sag + wave + half * 0f);
                }
        }

        void ShapeDraped()
        {
            float top = _drapeTop;
            for (int y = 0; y < Res; y++)
                for (int x = 0; x < Res; x++)
                {
                    float u = x / (Res - 1f) - 0.5f, v = y / (Res - 1f) - 0.5f;
                    float px = u * size, pz = v * size;
                    float r = Mathf.Sqrt(px * px + pz * pz);
                    float yv = r <= top ? 0f : -Mathf.Min((r - top) * 1.6f, 0.45f);
                    float fold = Mathf.Sin(Mathf.Atan2(pz, px) * 6f) * 0.03f * Mathf.Clamp01((r - top) * 3f);
                    float pull = r > top ? Mathf.Min((r - top) * 0.35f, 0.15f) : 0f; // cloth hangs inward
                    float k = r > 0.001f ? (r - pull) / r : 1f;
                    _verts[y * Res + x] = new Vector3(px * k + fold, yv, pz * k);
                }
        }

        void ShapeDropped()
        {
            for (int y = 0; y < Res; y++)
                for (int x = 0; x < Res; x++)
                {
                    float u = x / (Res - 1f) - 0.5f, v = y / (Res - 1f) - 0.5f;
                    float ripple = Mathf.Sin(u * 9f + v * 4f) * 0.015f;
                    _verts[y * Res + x] = new Vector3(u * size * 0.8f, 0.02f + ripple, v * size * 0.8f);
                }
            // Lie on the floor.
            // (Not its own collider, nor the player's body / hands that just let go of it.)
            int player = LayerMask.NameToLayer("Player");
            int mask = player >= 0 ? ~(1 << player) : ~0;
            var hits = Physics.RaycastAll(transform.position + Vector3.up * 0.2f, Vector3.down, 6f, mask, QueryTriggerInteraction.Ignore);
            Transform rig = PlayerLocator.Body != null ? PlayerLocator.Body.root : null;
            float best = float.MaxValue; Vector3 ground = transform.position;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform) || h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
                if (rig != null && h.collider.transform.IsChildOf(rig) || h.collider.GetComponentInParent<VRHand>() != null) continue; // the hand that let go
                if (h.collider.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() != null) continue;
                if (h.distance < best) { best = h.distance; ground = h.point; }
            }
            if (best < float.MaxValue)
            {
                transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
                // Its grab collider (the pack) is centred on the pivot: raise it so it rests on the ground, not in it.
                Physics.SyncTransforms();
                float low = float.MaxValue;
                foreach (var c in GetComponentsInChildren<Collider>())
                    if (c.enabled && !c.isTrigger) low = Mathf.Min(low, c.bounds.min.y);
                if (low < ground.y) transform.position += Vector3.up * (ground.y - low + 0.002f);
            }
            var rb = Body;
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
        }

        void Commit()
        {
            if (_mesh == null) return;
            _mesh.vertices = _verts;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }
    }
}
