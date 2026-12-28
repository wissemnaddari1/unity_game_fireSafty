using System.Collections.Generic;
using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// "Confort" page of the VR wrist menu: locomotion teleport / smooth, walking speed, snap / smooth turn, snap angle, tunnelling
    /// vignette, seated / standing. Changes apply at once to the rig (<see cref="ComfortApplier"/>) and are kept for the session.
    /// </summary>
    public static class ComfortWristPage
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Register() => VRWristMenu.AddPage("comfort", "Confort", Items);

        static IList<VRWristMenu.Item> Items()
        {
            var s = ComfortSettings.Current;
            return new List<VRWristMenu.Item>
            {
                new VRWristMenu.Item { label = s.locomotion == LocomotionStyle.Teleport ? "Téléport" : "Fluide", action = () => { s.locomotion = s.locomotion == LocomotionStyle.Teleport ? LocomotionStyle.Smooth : LocomotionStyle.Teleport; Apply(); } },
                new VRWristMenu.Item { label = "Vitesse " + s.moveSpeed.ToString("0.0") + " m/s", action = () => { s.moveSpeed = ComfortSettings.NextMoveSpeed(s.moveSpeed); Apply(); } },
                new VRWristMenu.Item { label = s.turn == TurnStyle.Snap ? "Rotation " + s.snapTurnDegrees.ToString("0") + "°" : "Rotation fluide", action = () => { s.turn = s.turn == TurnStyle.Snap ? TurnStyle.Smooth : TurnStyle.Snap; Apply(); } },
                new VRWristMenu.Item { label = "Angle " + s.snapTurnDegrees.ToString("0") + "°", action = () => { s.snapTurnDegrees = s.snapTurnDegrees >= 90f ? 15f : s.snapTurnDegrees + 15f; Apply(); } },
                new VRWristMenu.Item { label = s.vignette ? "Vignette ✓" : "Vignette ✗", action = () => { s.vignette = !s.vignette; Apply(); } },
                new VRWristMenu.Item { label = s.seated ? "Assis" : "Debout", action = () => { s.seated = !s.seated; Apply(); } },
            };
        }

        static void Apply()
        {
            foreach (var a in Object.FindObjectsByType<ComfortApplier>()) a.Apply(ComfortSettings.Current);
        }
    }
}
