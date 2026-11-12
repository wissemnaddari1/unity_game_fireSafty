using System.Text;
using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>FS-T1 debug panel (F1): platform, camera mode, locomotion, interaction, comfort, FPS.</summary>
    public sealed class XRDebugPanel : DebugPanel
    {
        [SerializeField] PlayerModeController mode;
        [SerializeField] DesktopPlayerController desktop;
        [SerializeField] CameraModeSwitcher cameraMode;
        [SerializeField] DesktopInteractor interactor;

        float _fpsAvg = 60f;

        protected override void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f) _fpsAvg = Mathf.Lerp(_fpsAvg, 1f / dt, 0.05f);
            base.Update();
        }

        protected override void BuildText(StringBuilder sb)
        {
            if (mode == null) mode = PlayerModeController.Instance;
            sb.Append("FPS: ").Append(Mathf.RoundToInt(_fpsAvg)).Append('\n');
            if (mode != null)
            {
                sb.Append("Platform: ").Append(mode.Platform == PlatformMode.VR ? "VR" : "Desktop");
                if (mode.UsingSimulator) sb.Append(" (XR Device Simulator)");
                sb.Append("\nXR loader: ").Append(mode.ActiveLoaderName).Append('\n');
            }
            if (cameraMode != null)
                sb.Append("Camera: ").Append(cameraMode.View == ViewMode.FirstPerson ? "First person" : "Third person").Append("  [V]\n");
            if (desktop != null && desktop.isActiveAndEnabled)
            {
                sb.Append("Stance: ").Append(desktop.Stance == Stance.Stand ? "Stand" : desktop.Stance == Stance.Crouch ? "Crouch [C]" : "Crawl [X]")
                  .Append("  eye ").Append(desktop.EyeHeight.ToString("0.00")).Append(" m\n");
                sb.Append("Speed: ").Append(desktop.PlanarSpeed.ToString("0.0")).Append(" m/s")
                  .Append(desktop.IsSprinting ? " (sprint)" : string.Empty).Append('\n');
                sb.Append("Grounded: ").Append(desktop.IsGrounded ? "yes" : "no").Append('\n');
            }
            if (interactor != null)
            {
                sb.Append("Hover: ").Append(interactor.Hovered != null ? interactor.Hovered.DisplayName : "-").Append('\n');
                sb.Append("Held: ").Append(interactor.Held != null ? interactor.Held.DisplayName : "-").Append('\n');
            }
            var c = ComfortSettings.Current;
            sb.Append("Comfort: ").Append(c.locomotion == LocomotionStyle.Teleport ? "teleport" : "smooth")
              .Append(" / ").Append(c.turn == TurnStyle.Snap ? "snap " : "smooth ").Append(c.snapTurnDegrees).Append("deg")
              .Append(c.vignette ? " / vignette" : string.Empty).Append(c.seated ? " / seated" : " / standing").Append('\n');
            sb.Append("Decisions logged: ").Append(DecisionLog.Shared.TotalAdded).Append('\n');
            if (DecisionLog.Shared.Count > 0)
            {
                var last = DecisionLog.Shared[DecisionLog.Shared.Count - 1];
                sb.Append("Last: ").Append(last.Code).Append(' ').Append(last.Detail).Append('\n');
            }
            sb.Append("\nKeys: WASD, mouse, Shift, C, X, V, E grab, LMB use, Esc cursor");
        }
    }
}
