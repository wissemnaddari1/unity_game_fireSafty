using System.Collections.Generic;
using Project.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Project.FS.XR
{
    /// <summary>
    /// Render settings for the headset, applied while VR is on and undone on Desktop (nothing is written to assets):
    /// 4x MSAA instead of the desktop's post-process SMAA (post AA smears text and thin edges in a headset), and no
    /// screen-space lens vignette (a flat-screen look that darkens the lens edges; the comfort tunnelling vignette is
    /// the VR one). Without a headset (XR Interaction Simulator, batch screenshots) the eye camera gets a headset-like
    /// field of view: the camera default (60°) makes everything near the eyes, hands first, look oversized.
    /// </summary>
    public sealed class VRRenderSettings : MonoBehaviour
    {
        public const int VrMsaa = 4;

        /// <summary>Vertical field of view of the eye camera when no headset drives it (~106° horizontal at 16:9).</summary>
        public const float NoHeadsetFov = 75f;

        static VRRenderSettings s_Instance;
        public static VRRenderSettings Instance => s_Instance;

        /// <summary>VR settings are in force.</summary>
        public bool Applied { get; private set; }
        /// <summary>The global volume that turns the lens vignette off in VR (null on Desktop).</summary>
        public Volume Volume => _volume;
        /// <summary>The pipeline's own (desktop) MSAA sample count, as found when VR was applied; -1 before.</summary>
        public int DesktopMsaa { get; private set; } = -1;

        Volume _volume;
        VolumeProfile _profile;
        UniversalRenderPipelineAsset _asset;
        int _desktopMsaa = -1;
        readonly Dictionary<UniversalAdditionalCameraData, AntialiasingMode> _cameras = new Dictionary<UniversalAdditionalCameraData, AntialiasingMode>();
        Camera[] _camBuffer = new Camera[8];
        float _nextCameraScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null) return;
            var go = new GameObject("VRRenderSettings");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<VRRenderSettings>();
        }

        void Update()
        {
            bool vr = PlayerLocator.IsVR;
            if (vr && !Applied) Apply();
            else if (!vr && Applied) Restore();
            // Cameras of a newly loaded level (the rig is rebuilt with each scene).
            if (Applied && Time.unscaledTime >= _nextCameraScan) { _nextCameraScan = Time.unscaledTime + 0.5f; CatchCameras(); }
            if (Applied && !UnityEngine.XR.XRSettings.isDeviceActive)
            {
                var head = PlayerLocator.Head;
                var cam = head != null ? head.GetComponent<Camera>() : null;
                if (cam != null && cam.fieldOfView != NoHeadsetFov) cam.fieldOfView = NoHeadsetFov; // the VR rig's own camera: no desktop restore needed
            }
        }

        void Apply()
        {
            Applied = true;
            _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_asset != null) { _desktopMsaa = _asset.msaaSampleCount; DesktopMsaa = _desktopMsaa; _asset.msaaSampleCount = VrMsaa; }

            if (_profile == null)
            {
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _profile.name = "VR_NoLensVignette";
                var v = _profile.Add<Vignette>(true);
                v.intensity.Override(0f);
            }
            var go = new GameObject("VR_PostOverrides");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 1000f;
            _volume.sharedProfile = _profile;
            CatchCameras();
        }

        void CatchCameras()
        {
            int n = Camera.allCamerasCount;
            if (_camBuffer.Length < n) _camBuffer = new Camera[n * 2];
            n = Camera.GetAllCameras(_camBuffer);
            for (int i = 0; i < n; i++)
            {
                var cam = _camBuffer[i];
                if (cam == null || cam.targetTexture != null) continue; // screenshots / mirrors render to textures: theirs
                var data = cam.GetUniversalAdditionalCameraData();
                if (data == null || _cameras.ContainsKey(data)) continue;
                _cameras[data] = data.antialiasing;
                data.antialiasing = AntialiasingMode.None;
            }
            for (int i = 0; i < _camBuffer.Length; i++) _camBuffer[i] = null;
        }

        void Restore()
        {
            Applied = false;
            if (_asset != null && _desktopMsaa > 0) _asset.msaaSampleCount = _desktopMsaa;
            _desktopMsaa = -1;
            if (_volume != null) Destroy(_volume.gameObject);
            _volume = null;
            foreach (var kv in _cameras)
            {
                if (kv.Key == null) continue;
                kv.Key.antialiasing = kv.Value;
            }
            _cameras.Clear();
        }

        void OnDisable()
        {
            // Leaving play mode in the editor: the pipeline asset must not keep the VR sample count.
            if (_asset != null && _desktopMsaa > 0) _asset.msaaSampleCount = _desktopMsaa;
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
            if (_profile != null) Destroy(_profile);
        }
    }
}
