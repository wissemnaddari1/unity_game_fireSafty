using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// The room's ceiling smoke layer, drawn as a stack of horizontal noise planes between the layer
    /// bottom and the ceiling (denser toward the ceiling, slowly scrolling so the smoke rolls), plus
    /// large soft smoke puffs inside the layer. Reads layer height and soot density from FireSystem.
    /// Quest tier uses fewer planes. Also previews in edit mode for screenshots.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(FireRoom))]
    public sealed class SmokeLayerVisual : MonoBehaviour
    {
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_BaseMapST = Shader.PropertyToID("_BaseMap_ST");

        [SerializeField] Material layerMaterial;
        [SerializeField] ParticleSystem puffs;
        [SerializeField] Color smokeColor = new Color(0.1f, 0.095f, 0.09f, 1f);
        [SerializeField] float maxAlpha = 0.9f;
        [SerializeField] float puffRate = 30f;
        [SerializeField] int planesHighTier = 7;
        [SerializeField] int planesLowTier = 3;
        [SerializeField] float tileMetres = 3f;
        [Header("Edit-mode preview")]
        [SerializeField] float previewDepth;
        [SerializeField] float previewDensity;

        FireRoom _room;
        MaterialPropertyBlock _mpb;
        Transform[] _planes = System.Array.Empty<Transform>();
        Renderer[] _renderers = System.Array.Empty<Renderer>();
        float _depth, _density, _scroll;
        static Mesh s_Quad;

        public void SetPreview(float depth, float density)
        {
            previewDepth = depth;
            previewDensity = density;
        }

        void OnEnable()
        {
            _room = GetComponent<FireRoom>();
            _mpb = new MaterialPropertyBlock();
            CreatePlanes();
            if (!Application.isPlaying) Apply(previewDepth, previewDensity);
            else Apply(0f, 0f);
        }

        void OnDisable()
        {
            for (int i = 0; i < _planes.Length; i++)
                if (_planes[i] != null) DestroyImmediateOrNot(_planes[i].gameObject);
            _planes = System.Array.Empty<Transform>();
            _renderers = System.Array.Empty<Renderer>();
        }

        static void DestroyImmediateOrNot(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        void CreatePlanes()
        {
            if (layerMaterial == null) return;
            if (s_Quad == null) s_Quad = BuildQuad();
            int n = Application.isPlaying && !FireQuality.HighTier ? planesLowTier : planesHighTier;
            _planes = new Transform[n];
            _renderers = new Renderer[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("SmokePlane" + i) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = s_Quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = layerMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _planes[i] = go.transform;
                _renderers[i] = r;
            }
        }

        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "SmokeLayerQuad", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.normals = new[] { Vector3.down, Vector3.down, Vector3.down, Vector3.down };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var fs = FireSystem.Instance;
            if (fs == null || fs.Sim == null || _room.Index < 0) return;
            float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
            _depth = Mathf.Lerp(_depth, fs.Sim.RoomLayerDepth(_room.Index), k);
            _density = Mathf.Lerp(_density, fs.Sim.RoomDensity(_room.Index), k);
            _scroll += Time.deltaTime * 0.02f;
            Apply(_depth, _density);
        }

        public void Apply(float depth, float density)
        {
            if (_room == null) _room = GetComponent<FireRoom>();
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            var b = _room.WorldBounds;
            bool visible = depth > 0.02f && density > 0.01f;
            float d = Mathf.Clamp(depth, 0.05f, b.size.y);
            int n = _planes.Length;
            for (int i = 0; i < n; i++)
            {
                var t = _planes[i];
                if (t == null) continue;
                t.gameObject.SetActive(visible);
                if (!visible) continue;
                float f = n > 1 ? i / (float)(n - 1) : 1f;          // 0 = layer bottom, 1 = ceiling
                float y = b.max.y - 0.03f - d * (1f - f) * 0.97f;
                t.SetPositionAndRotation(new Vector3(b.center.x, y, b.center.z), Quaternion.identity);
                var ps = transform.lossyScale;
                t.localScale = new Vector3(b.size.x / ps.x, 1f, b.size.z / ps.z);
                var c = smokeColor;
                c.a = Mathf.Clamp01(Mathf.Clamp01(density) * maxAlpha * Mathf.Lerp(0.3f, 1f, f) * (4.5f / Mathf.Max(2, n)));
                _renderers[i].GetPropertyBlock(_mpb);
                _mpb.SetColor(s_BaseColor, c);
                float tx = b.size.x / tileMetres, tz = b.size.z / tileMetres;
                float dir = (i & 1) == 0 ? 1f : -0.7f;
                _mpb.SetVector(s_BaseMapST, new Vector4(tx, tz, i * 0.37f + _scroll * dir, i * 0.21f + _scroll * 0.6f));
                _renderers[i].SetPropertyBlock(_mpb);
            }

            if (puffs != null)
            {
                var sh = puffs.shape;
                sh.scale = new Vector3(b.size.x * 0.9f, Mathf.Max(0.1f, d * 0.8f), b.size.z * 0.9f);
                puffs.transform.position = new Vector3(b.center.x, b.max.y - d * 0.5f, b.center.z);
                var em = puffs.emission;
                float area = Mathf.Clamp01(b.size.x * b.size.z / 30f + 0.3f);
                em.rateOverTimeMultiplier = visible ? puffRate * FireQuality.ParticleScale * Mathf.Clamp01(density * 1.5f) * area : 0f;
            }
        }
    }
}
