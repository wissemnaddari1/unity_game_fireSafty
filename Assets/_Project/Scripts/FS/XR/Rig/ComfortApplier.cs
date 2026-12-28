using System.Reflection;
using Project.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace Project.FS.XR
{
    /// <summary>
    /// Applies ComfortSettings to the XR Origin: teleport + snap turn by default, stick walking speed, tunnelling
    /// vignette, seated/standing tracking. The XRI Starter Assets input manager lives in an
    /// imported sample assembly, so its two toggles are set by name (once, at start).
    /// </summary>
    public sealed class ComfortApplier : MonoBehaviour
    {
        [SerializeField] XROrigin origin;

        void Start() => Apply(ComfortSettings.Current);

        public void Apply(ComfortSettings s)
        {
            if (s == null) return;
            if (origin == null) origin = GetComponentInChildren<XROrigin>(true);

            var body = GetComponentInChildren<VRBodyController>(true);
            if (body != null) body.ApplyTrackingMode(s.seated);
            else if (origin != null)
            {
                if (s.seated)
                {
                    origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
                    origin.CameraYOffset = 1.2f + s.seatedHeightOffset;
                }
                else
                {
                    origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                }
            }

            var snaps = GetComponentsInChildren<SnapTurnProvider>(true);
            for (int i = 0; i < snaps.Length; i++) snaps[i].turnAmount = s.snapTurnDegrees;

            var moves = GetComponentsInChildren<ContinuousMoveProvider>(true);
            for (int i = 0; i < moves.Length; i++) moves[i].moveSpeed = s.moveSpeed;

            var vignettes = GetComponentsInChildren<TunnelingVignetteController>(true);
            for (int i = 0; i < vignettes.Length; i++) vignettes[i].gameObject.SetActive(s.vignette);

            // XRI Starter Assets: ControllerInputActionManager.smoothMotionEnabled / smoothTurnEnabled.
            var behaviours = GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var b = behaviours[i];
                if (b == null || b.GetType().Name != "ControllerInputActionManager") continue;
                SetBool(b, "smoothMotionEnabled", s.locomotion == LocomotionStyle.Smooth);
                SetBool(b, "smoothTurnEnabled", s.turn == TurnStyle.Smooth);
            }
        }

        static void SetBool(object target, string property, bool value)
        {
            var p = target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public);
            if (p != null && p.CanWrite && p.PropertyType == typeof(bool)) p.SetValue(target, value);
        }
    }
}
