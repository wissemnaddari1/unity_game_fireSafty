using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.Core
{
    /// <summary>
    /// Desktop key presses with a virtual twin: VR controls (wrist menu, debug page, hand-over panel) press the same
    /// keys through <see cref="Press"/>, so every desktop key handler also works in VR without a keyboard (Quest). A
    /// virtual press is seen by every reader during the frame after it was made, exactly once.
    /// </summary>
    public static class KeyInput
    {
        static readonly Dictionary<Key, int> s_Pressed = new Dictionary<Key, int>();

        /// <summary>Presses a key virtually (active for every reader during the next frame).</summary>
        public static void Press(Key k) => s_Pressed[k] = Time.frameCount + 1;

        public static int VirtualPresses { get; private set; }

        /// <summary>True on the frame the key went down, on the keyboard or virtually.</summary>
        public static bool Down(Key k)
        {
            var kb = Keyboard.current;
            if (kb != null && kb[k].wasPressedThisFrame) return true;
            if (s_Pressed.TryGetValue(k, out int f))
            {
                if (f == Time.frameCount) { VirtualPresses++; return true; }
                if (f < Time.frameCount) s_Pressed.Remove(k);
            }
            return false;
        }
    }
}
