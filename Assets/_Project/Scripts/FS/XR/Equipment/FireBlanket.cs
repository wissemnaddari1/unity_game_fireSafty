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

        readonly Collider[] _overlap = new Collider[16];
        Vector3[] _verts;
        Mesh _mesh;
        State _state = State.Folded;
        int _smotherNode = -1;
        IBlanketTarget _person;
        float _time;
        float _drapeTop = 0.15f;

        public bool IsDeployed => _state != State.Folded;
        public bool IsSmothering => _smotherNode >= 0 || _person != null;

        protected override void Awake()
        {
            base.Awake();
            BuildMesh();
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
            if (docked) { SetState(State.Folded); return; }
            if (!TryApply()) { SetState(State.Dropped); ShapeDropped(); Commit(); }
        }

        bool TryApply()
        {
            Vector3 p = transform.position;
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

        void ShapeHeld(float time)
        {
            if (_verts == null) return;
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
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                transform.SetPositionAndRotation(hit.point, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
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
