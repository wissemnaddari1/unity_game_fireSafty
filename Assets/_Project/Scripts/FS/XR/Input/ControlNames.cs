using Project.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Project.FS.XR
{
    /// <summary>What the player wants to do, whatever the platform.</summary>
    public enum GameControl { Move, Grab, Use, Pin, Look }

    /// <summary>
    /// The name of a control as it is printed on what the player has in hand now: the key of their own keyboard layout
    /// (AZERTY: the pin key reads A, not Q), the headset's controller button, or the simulator's key. Read from the live
    /// bindings: a text on screen never names a key by hand.
    /// </summary>
    public static class ControlNames
    {
        static DesktopInput s_Desktop;

        public static string For(GameControl c)
        {
            if (PlayerLocator.IsVR && !PlayerModeController.SimulatorActive)
                switch (c)
                {
                    case GameControl.Move: return Pick("Joystick gauche", "Left stick", "العصا اليسرى");
                    case GameControl.Grab: return "Grip";
                    case GameControl.Use: return Pick("Gâchette", "Trigger", "الزناد");
                    case GameControl.Look: return null; // one simply turns the head
                    default: return "A / X";
                }
            if (c == GameControl.Move) return Key("w") + " " + Key("a") + " " + Key("s") + " " + Key("d");
            if (c == GameControl.Look) return PlayerModeController.SimulatorActive ? Pick("Clic droit + souris", "Right button + mouse", "الزر الأيمن + الفأرة") : Pick("Souris", "Mouse", "الفأرة");
            if (PlayerModeController.SimulatorActive)
                return Simulator(c == GameControl.Grab ? "Grip Latch" : c == GameControl.Use ? "Trigger Hold" : "A/X Button");
            if (c == GameControl.Use) return Pick("Clic gauche", "Left click", "النقر الأيسر");
            if (s_Desktop == null) s_Desktop = Object.FindAnyObjectByType<DesktopInput>(FindObjectsInactive.Include);
            string path = s_Desktop != null ? s_Desktop.PathOf(c) : null;
            return path != null ? FromPath(path) : c == GameControl.Grab ? Key("e") : Key("q");
        }

        /// <summary>The label of a key given by its place on a US keyboard ("q" reads A on AZERTY).</summary>
        public static string Key(string usName)
        {
            // The digit row types & é " on AZERTY without shift, but the digit is printed on the key: name the digit.
            if (usName.Length == 1 && char.IsDigit(usName[0])) return usName;
            var kb = Keyboard.current;
            var k = kb != null ? kb.TryGetChildControl<KeyControl>(usName) : null;
            string n = k != null ? k.displayName : null;
            return (string.IsNullOrEmpty(n) ? usName : n).ToUpperInvariant();
        }

        static string FromPath(string path) => Key(path.Substring(path.LastIndexOf('/') + 1));

        static string Simulator(string action)
        {
            var sim = VRSimulatorHands.Instance;
            if (sim != null)
                foreach (var a in sim.Actions)
                    if (a.name == action && a.bindings.Count > 0) return FromPath(a.bindings[0].effectivePath);
            return "?";
        }

        static string Pick(string fr, string en, string ar) => Loc.Current == Lang.EN ? en : Loc.Current == Lang.AR ? ArabicShaper.Shape(ar) : fr;
    }
}
