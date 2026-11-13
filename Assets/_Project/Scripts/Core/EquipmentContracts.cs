using System;
using UnityEngine;

namespace Project.Core
{
    /// <summary>Something a fire blanket can be wrapped around (a person whose clothes are on fire).</summary>
    public interface IBlanketTarget
    {
        Transform BlanketAnchor { get; }
        bool NeedsBlanket { get; }
        void BlanketApplied(bool on);
    }

    /// <summary>
    /// Global equipment events (no scene references needed). Scenario (FS-T2), evaluation (FS-T3) and
    /// first aid listen here; equipment (FS-T1) raises them. Codes match DecisionLog codes.
    /// </summary>
    public static class EquipmentEvents
    {
        /// <summary>(code, equipment display name, world position)</summary>
        public static event Action<string, string, Vector3> Raised;

        public static void Raise(string code, string equipment, Vector3 position) => Raised?.Invoke(code, equipment, position);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Raised = null;
    }

    /// <summary>Well-known equipment event codes.</summary>
    public static class EquipCodes
    {
        public const string PinPulled = "EXT_PIN_PULLED";
        public const string SqueezePinIn = "EXT_SQUEEZE_PIN_IN";
        public const string Discharge = "EXT_DISCHARGE";
        public const string WrongAgent = "EXT_WRONG_AGENT";
        public const string Empty = "EXT_EMPTY";
        public const string PassResult = "EXT_PASS";
        public const string BlanketApplied = "BLANKET_APPLIED";
        public const string BlanketLifted = "BLANKET_LIFTED_EARLY";
        public const string BlanketIneffective = "BLANKET_INEFFECTIVE";
        public const string CallPoint = "CALLPOINT_ACTIVATED";
        public const string DoorChecked = "DOOR_CHECKED";
        public const string DoorOpenedHot = "DOOR_OPENED_HOT";
        public const string DoorOpenedUnchecked = "DOOR_OPENED_HOT_UNCHECKED";
        public const string DoorClosed = "DOOR_CLOSED";
        public const string DoorOpened = "DOOR_OPENED";
        public const string PowerCut = "POWER_CUT";
        public const string GasIsolated = "GAS_ISOLATED";
        public const string Elevator = "ELEVATOR_USED";
        public const string KitOpened = "FIRSTAID_KIT_OPENED";
        public const string GlovesOn = "GLOVES_ON";
        public const string Docked = "EQUIP_DOCKED";
    }
}
