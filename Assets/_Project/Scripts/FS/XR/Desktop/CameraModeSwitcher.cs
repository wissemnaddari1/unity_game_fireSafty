using Project.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.FS.XR
{
    /// <summary>
    /// Desktop first/third person switch (key V). Enables the matching Cinemachine camera
    /// object (the brain blends between them), shows the full avatar in third person and the
    /// first-person arms in first person, and moves the hand anchor between the FP hand mount
    /// and the avatar's right hand so held equipment follows the visible hand.
    /// </summary>
    public sealed class CameraModeSwitcher : MonoBehaviour
    {
        [SerializeField] DesktopInput input;
        [SerializeField] GameObject firstPersonCamera;
        [SerializeField] GameObject thirdPersonCamera;
        [SerializeField] Renderer[] avatarRenderers;
        [SerializeField] GameObject firstPersonArms;
        [SerializeField] Transform handAnchor;
        [SerializeField] Transform firstPersonHandMount;
        [SerializeField] Transform thirdPersonHandMount;
        [SerializeField] ViewMode initialView = ViewMode.FirstPerson;

        [SerializeField] float hideBodyDistance = 0.9f;

        CameraModeState _state;
        bool _bodyHidden;

        public CameraModeState State
        {
            get
            {
                if (_state == null)
                {
                    _state = new CameraModeState(PlatformMode.Desktop, initialView);
                    _state.Changed += Apply;
                }
                return _state;
            }
        }

        public ViewMode View => State.View;

        void Start() => Apply(State.View);

        void Update()
        {
            if (input != null && input.GameplayEnabled && input.ToggleViewPressed && State.Toggle())
                DecisionLog.Shared.Add("CAMERA", State.View == ViewMode.FirstPerson ? "FirstPerson" : "ThirdPerson");
        }

        void LateUpdate()
        {
            if (State.View == ViewMode.FirstPerson || avatarRenderers == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 chest = transform.position + Vector3.up * 1.3f;
            bool hide = (cam.transform.position - chest).sqrMagnitude < hideBodyDistance * hideBodyDistance;
            if (hide == _bodyHidden) return;
            _bodyHidden = hide;
            for (int i = 0; i < avatarRenderers.Length; i++)
                if (avatarRenderers[i] != null) avatarRenderers[i].shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        public void SetPlatform(PlatformMode platform) => State.SetPlatform(platform);

        public void Apply(ViewMode view)
        {
            bool fp = view == ViewMode.FirstPerson;
            _bodyHidden = fp;
            if (firstPersonCamera != null) firstPersonCamera.SetActive(fp);
            if (thirdPersonCamera != null) thirdPersonCamera.SetActive(!fp);
            if (avatarRenderers != null)
            {
                for (int i = 0; i < avatarRenderers.Length; i++)
                {
                    var r = avatarRenderers[i];
                    if (r != null) r.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }
            if (firstPersonArms != null) firstPersonArms.SetActive(fp);
            Transform mount = fp ? firstPersonHandMount : thirdPersonHandMount;
            if (handAnchor != null && mount != null)
            {
                handAnchor.SetParent(mount, false);
                handAnchor.localPosition = Vector3.zero;
                handAnchor.localRotation = Quaternion.identity;
            }
        }
    }
}
