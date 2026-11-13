using System;
using Project.Core;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>
    /// ST4: calling the emergency services (Tunisia: 198 Protection civile – fire &amp; rescue; 190 SAMU;
    /// 197 police). The message must contain: location, what happened, number of victims, their state,
    /// actions taken, call-back number. A correct call dispatches the ambulance (arrival after a delay).
    /// </summary>
    public sealed class EmergencyCall : MonoBehaviour
    {
        public enum Item { Location, WhatHappened, VictimCount, VictimState, ActionsTaken, CallbackNumber }

        [SerializeField] Ambulance ambulance;
        [SerializeField] float dispatchDelay = 45f;

        public static EmergencyCall Instance { get; private set; }
        public string Dialled { get; private set; }
        public bool Connected { get; private set; }
        public bool Completed { get; private set; }
        readonly bool[] _items = new bool[6];

        public event Action Changed;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Dial(string number)
        {
            Dialled = number;
            bool ok = number == "198" || number == "190";
            Connected = ok;
            DecisionLog.Shared.Add(ok ? "FA_CALL_" + number : "FA_CALL_WRONG", number, ok ? DecisionSeverity.Good : DecisionSeverity.Error, "Call");
            Changed?.Invoke();
        }

        public void Give(Item item)
        {
            if (!Connected || Completed) return;
            _items[(int)item] = true;
            DecisionLog.Shared.Add("FA_CALL_INFO", item.ToString(), DecisionSeverity.Info, "Call");
            Changed?.Invoke();
        }

        public bool Has(Item i) => _items[(int)i];

        public int ItemsGiven
        {
            get { int n = 0; foreach (bool b in _items) if (b) n++; return n; }
        }

        public void HangUp()
        {
            if (!Connected || Completed) return;
            Completed = true;
            int n = ItemsGiven;
            DecisionLog.Shared.Add("FA_CALL_DONE", n + "/6 items", n >= 5 ? DecisionSeverity.Good : n >= 3 ? DecisionSeverity.Warning : DecisionSeverity.Error, "Call");
            if (ambulance != null) ambulance.Dispatch(dispatchDelay);
            Changed?.Invoke();
        }
    }
}
