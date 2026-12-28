namespace Project.FS.XR
{
    /// <summary>
    /// Every Desktop control and its VR twin (the parity test scans the runtime scripts for keyboard / mouse reads and
    /// fails if one is missing here or if its VR handler type does not exist). <c>desktop</c> is the control as the
    /// scan finds it: a key name (Key enum) or an input binding path.
    /// </summary>
    public static class DesktopActionCatalog
    {
        public struct Entry
        {
            public string desktop, action, vr, handler;
            /// <summary>Non-empty: deliberately no VR equivalent, and why (logged in Docs/Decisions.md).</summary>
            public string exempt;
        }

        const string Wrist = "Project.FS.XR.VRWristMenu";

        public static readonly Entry[] All =
        {
            // ---- DesktopInput (movement, view, interaction)
            new Entry { desktop = "<Keyboard>/w", action = "Move", vr = "Left stick: teleport (default) or smooth move; walk physically", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/upArrow", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/a", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/s", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/d", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/downArrow", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/leftArrow", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/rightArrow", action = "Move", vr = "Left stick", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Mouse>/delta", action = "Look", vr = "Head tracking + right stick snap / smooth turn", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/leftShift", action = "Sprint", vr = "Smooth move speed follows stick deflection, its maximum is on the wrist menu › Confort › Vitesse; teleport covers distance at once", handler = "UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider" },
            new Entry { desktop = "<Keyboard>/c", action = "Crouch", vr = "Crouch physically; left stick click (seated)", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/x", action = "Crawl", vr = "Kneel / crawl physically; right stick click (seated)", handler = "Project.FS.XR.VRBodyController" },
            new Entry { desktop = "<Keyboard>/v", action = "First / third person", vr = "-", handler = "Project.FS.XR.VRBodyController",
                        exempt = "VR is always first person: a third-person camera in a headset causes motion sickness." },
            new Entry { desktop = "<Keyboard>/e", action = "Grab / press", vr = "Grip near an item; B / Y on a control; fingertip on buttons", handler = "Project.FS.XR.VRActionRouter" },
            new Entry { desktop = "<Mouse>/leftButton", action = "Use (squeeze, spray, press)", vr = "Trigger", handler = "Project.FS.XR.XRInteractableBridge" },
            new Entry { desktop = "<Keyboard>/q", action = "Secondary (pin, open, shock, next action, NPC exit)", vr = "A / X", handler = "Project.FS.XR.VRActionRouter" },
            new Entry { desktop = "<Keyboard>/escape", action = "Free the mouse cursor / close dialog", vr = "UI is always pointable (finger or ray); wrist 'Close'", handler = "Project.FS.XR.VRUIButtonProxy" },

            // ---- debug panels
            new Entry { desktop = "F1", action = "Debug panel 1", vr = "Wrist menu › Debug › F1", handler = Wrist },
            new Entry { desktop = "F2", action = "Debug panel 2", vr = "Wrist menu › Debug › F2", handler = Wrist },
            new Entry { desktop = "F3", action = "Debug panel 3", vr = "Wrist menu › Debug › F3", handler = Wrist },
            new Entry { desktop = "F4", action = "Debug panel 4", vr = "Wrist menu › Debug › F4", handler = Wrist },
            new Entry { desktop = "F5", action = "Debug panel 5", vr = "Wrist menu › Debug › F5", handler = Wrist },
            new Entry { desktop = "F6", action = "Debug panel 6", vr = "Wrist menu › Debug › F6", handler = Wrist },
            new Entry { desktop = "F7", action = "Debug panel 7", vr = "Wrist menu › Debug › F7", handler = Wrist },
            new Entry { desktop = "F8", action = "Debug panel 8", vr = "Wrist menu › Debug › F8", handler = Wrist },
            new Entry { desktop = "F9", action = "Debug panel 9", vr = "Wrist menu › Debug › F9", handler = Wrist },
            new Entry { desktop = "F10", action = "Character gizmos", vr = "Wrist menu › Debug › F10", handler = Wrist },
            new Entry { desktop = "F11", action = "Extinguisher debug overlay (held, pin, lever, aim, PASS)", vr = "Wrist menu › Debug › F11", handler = Wrist },
            new Entry { desktop = "F12", action = "XR simulator cheat sheet (its real key bindings)", vr = "-", handler = "Project.FS.XR.VRSimulatorCheatSheet" },
            new Entry { desktop = "M", action = "Evaluation debug: guided / evaluation", vr = "Wrist menu › Debug › M", handler = Wrist },

            // ---- first aid
            new Entry { desktop = "P", action = "Phone call dialog", vr = "Phone in the chest pocket: dial 198 with the fingertip", handler = "Project.FirstAid.VRPhone" },
            new Entry { desktop = "H", action = "MIST hand-over to the ambulance", vr = "Wrist menu › MIST", handler = Wrist },
            new Entry { desktop = "Space", action = "Chest compression", vr = "Both palms stacked on the chest, push 4-6 cm", handler = "Project.FirstAid.VictimVRGestures" },
            new Entry { desktop = "Digit1", action = "Victim action 1 / dial 190 / give item / MIST M", vr = "Hand gestures; wrist menu › Victime; phone keys", handler = Wrist },
            new Entry { desktop = "Digit2", action = "Victim action 2 / dial 197 / give item / MIST I", vr = "Hand gestures; wrist menu › Victime; phone keys", handler = Wrist },
            new Entry { desktop = "Digit3", action = "Victim action 3 / dial 198 / give item / MIST S", vr = "Hand gestures; wrist menu › Victime; phone keys", handler = Wrist },
            new Entry { desktop = "Digit4", action = "Victim action 4 / give item / MIST T", vr = "Hand gestures; wrist menu › Victime; phone keys", handler = Wrist },
            new Entry { desktop = "Digit5", action = "Victim action 5 / give item", vr = "Running water / wrist menu › Victime; phone keys", handler = Wrist },
            new Entry { desktop = "Digit6", action = "Victim action 6 / give item", vr = "Dressing laid on the burn / wrist menu; phone keys", handler = Wrist },
            new Entry { desktop = "Digit7", action = "Victim action 7", vr = "Foil blanket laid on the victim / wrist menu", handler = Wrist },
            new Entry { desktop = "Digit8", action = "Victim action 8 (CPR)", vr = "Stacked palms on the chest / wrist menu", handler = Wrist },
            new Entry { desktop = "Digit9", action = "Victim action 9 (AED)", vr = "Pads placed by hand / wrist menu", handler = Wrist },
            new Entry { desktop = "Digit0", action = "Victim action 10", vr = "Wrist menu › Victime", handler = Wrist },
            new Entry { desktop = "I", action = "Victim action 11 (ice)", vr = "Ice pack laid on the burn / wrist menu", handler = Wrist },
            new Entry { desktop = "B", action = "Victim action 12 (blisters)", vr = "Wrist menu › Victime", handler = Wrist },
            new Entry { desktop = "R", action = "Victim action 13 (stuck clothing)", vr = "Wrist menu › Victime", handler = Wrist },
            new Entry { desktop = "D", action = "Victim action 14 (drink)", vr = "Bottle given to the victim / wrist menu", handler = Wrist },
            new Entry { desktop = "Enter", action = "Hang up / send hand-over", vr = "Phone red key; wrist menu › MIST › Transmettre", handler = Wrist },
            new Entry { desktop = "Escape", action = "Close the first-aid dialog", vr = "Wrist menu › MIST › Fermer", handler = Wrist },
        };

        public static Entry? Find(string desktop)
        {
            foreach (var e in All) if (string.Equals(e.desktop, desktop, System.StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }
    }
}
