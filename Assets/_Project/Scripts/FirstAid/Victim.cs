using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using UnityEngine;

namespace Project.FirstAid
{
    public enum FirstAidAction
    {
        CheckResponse, CheckBreathing, AssessBurn, OpenAirway, RecoveryPosition, CoolBurn, CoverBurn, KeepWarm,
        CPR, AttachAED, Reassure,
        // Traps (common mistakes): logged as errors.
        ApplyIce, PopBlisters, RemoveStuckClothing, GiveDrink
    }

    /// <summary>
    /// A fire victim (fire → first-aid link). Owns the vitals model, reacts to actions (ST2 exam, ST3
    /// gestures), is a fire-blanket target when the clothes burn (stop-drop-roll / blanket), and logs every
    /// action with FA_* codes for the scenario steps and the report. Uses the shared humanoid animation.
    /// </summary>
    public sealed class Victim : MonoBehaviour, IBlanketTarget, ITickable
    {
        public string displayName = "Victim";
        [System.NonSerialized] public VitalSigns Vitals = new VitalSigns();

        CharacterAnimator _anim;
        CharacterLife _life;
        Transform _anchor;
        float _breathCheck = -1f;
        float _lastCompression = -1f;
        float _compressionRate;
        float _rateWindow;
        int _compressions;
        bool _wasArrest;

        public bool ResponseChecked { get; private set; }
        public bool BreathingChecked { get; private set; }
        public bool BurnAssessed { get; private set; }
        public bool InRecoveryPosition { get; private set; }
        public bool AirwayOpen { get; private set; }
        public bool Cooling { get; private set; }
        public bool Covered { get; private set; }
        public bool KeptWarm { get; private set; }
        public bool CprActive { get; private set; }
        public bool AedAttached { get; private set; }
        public float CompressionRate => _compressionRate;
        public int Compressions => _compressions;
        public float CheckProgress => _breathCheck < 0f ? 0f : Mathf.Clamp01(_breathCheck / 10f);
        public Transform BlanketAnchor => _anchor != null ? _anchor : transform;
        public bool NeedsBlanket => Vitals.ClothesOnFire;

        public static event System.Action<Victim, string> Message;

        void Awake()
        {
            _anim = GetComponentInParent<CharacterAnimator>();
            _life = GetComponentInParent<CharacterLife>();
            _anchor = transform;
        }

        void OnEnable() => TickHub.Register(this);
        void OnDisable() => TickHub.Unregister(this);

        void Say(string text) => Message?.Invoke(this, text);

        void Log(string code, DecisionSeverity sev, string detail = null)
        {
            DecisionLog.Shared.Add(code, displayName + (detail != null ? ": " + detail : ""), sev, "FirstAid");
            EquipmentEvents.Raise(code, displayName, transform.position);
        }

        public void Tick(float dt)
        {
            var dir = BuildingDirectory.Instance;
            var fs = FireSystem.Instance;
            bool fresh = dir == null || dir.IsOutside(transform.position);
            if (!fresh && fs != null)
            {
                int room = fs.RoomIndexAt(transform.position);
                fresh = room < 0 || fs.Sim.RoomDensity(room) < 0.05f;
            }
            if (Cooling && !WaterSource.Near(transform.position)) { Cooling = false; Say("Plus d'eau à proximité / No water source in reach"); }
            var ctx = new CareContext
            {
                FreshAir = fresh, RecoveryPosition = InRecoveryPosition, AirwayOpened = AirwayOpen, Cooling = Cooling,
                Covered = Covered, CompressionRate = CprActive ? _compressionRate : 0f, KeptWarm = KeptWarm
            };
            Vitals.Tick(dt, ctx);
            if (Vitals.InArrest && !_wasArrest) { Log("FA_CARDIAC_ARREST", DecisionSeverity.Warning, "no breathing"); _anim?.SetAction(CharAction.LieDown); }
            if (!Vitals.InArrest && _wasArrest && Vitals.Rosc) Log("FA_ROSC", DecisionSeverity.Good, "breathing again");
            _wasArrest = Vitals.InArrest;
            if (Cooling && Vitals.CoolingComplete) { Cooling = false; Log("FA_COOLING_DONE", DecisionSeverity.Good, "20 min equivalent"); }
            if (_breathCheck >= 0f)
            {
                _breathCheck += dt;
                if (_breathCheck >= 10f)
                {
                    _breathCheck = -1f;
                    BreathingChecked = true;
                    Log("FA_BREATHING_CHECKED", DecisionSeverity.Good, Vitals.Breathing ? Mathf.RoundToInt(Vitals.RespRate) + "/min" : "NOT breathing");
                    Say(Vitals.Breathing ? "Respire : " + Mathf.RoundToInt(Vitals.RespRate) + "/min" : "NE RESPIRE PAS → 198 + RCP + DAE");
                }
            }
            // CPR rate decays when compressions stop.
            if (CprActive && Time.time - _lastCompression > 2f) _compressionRate = Mathf.Max(0f, _compressionRate - 20f * dt);
            // Body: unconscious lie; conscious sit; recovery = rolled on the side.
            if (_anim != null)
            {
                bool lying = Vitals.Consciousness >= Avpu.Pain || Vitals.InArrest;
                _anim.SetAction(lying ? CharAction.LieDown : CharAction.Sit);
            }
            if (_life != null) _life.Stress = Vitals.PainLevel / 10f;
        }

        // ------------------------------------------------------------------ actions

        public bool Available(FirstAidAction a)
        {
            switch (a)
            {
                case FirstAidAction.CheckBreathing: return ResponseChecked && _breathCheck < 0f;
                case FirstAidAction.RecoveryPosition: return Vitals.Consciousness >= Avpu.Pain && Vitals.Breathing && !InRecoveryPosition;
                case FirstAidAction.CPR: return BreathingChecked && Vitals.InArrest;
                case FirstAidAction.AttachAED: return Vitals.InArrest && !AedAttached;
                case FirstAidAction.CoolBurn: return Vitals.BurnPercent > 0f && !Vitals.CoolingComplete;
                case FirstAidAction.CoverBurn: return Vitals.BurnPercent > 0f && !Covered;
                default: return true;
            }
        }

        public void Perform(FirstAidAction a)
        {
            switch (a)
            {
                case FirstAidAction.CheckResponse:
                    ResponseChecked = true;
                    Log("FA_RESPONSE_CHECKED", DecisionSeverity.Good, Vitals.Consciousness.ToString());
                    Say(Vitals.Consciousness == Avpu.Alert ? "« J'ai mal au bras… »" : Vitals.Consciousness == Avpu.Voice ? "Répond aux ordres simples" : "Ne répond pas");
                    break;
                case FirstAidAction.CheckBreathing:
                    if (!ResponseChecked) Log("FA_ORDER", DecisionSeverity.Warning, "breathing before response");
                    _breathCheck = 0f;
                    AirwayOpen = true;
                    Say("Libérer les voies aériennes, regarder-écouter-sentir 10 s…");
                    break;
                case FirstAidAction.AssessBurn:
                    BurnAssessed = true;
                    Log("FA_BURN_ASSESSED", DecisionSeverity.Good, Vitals.BurnPercent.ToString("0.#") + " % deg " + Vitals.BurnDegree);
                    Say($"Brûlure ≈ {Vitals.BurnPercent:0.#} % (paume = 1 %), {(Vitals.BurnDegree >= 2 ? "cloques (2e degré)" : "rougeur")}");
                    break;
                case FirstAidAction.OpenAirway:
                    AirwayOpen = true;
                    Log("FA_AIRWAY", DecisionSeverity.Good);
                    break;
                case FirstAidAction.RecoveryPosition:
                    if (!Vitals.Breathing) { Log("FA_WRONG_PLS", DecisionSeverity.Error, "not breathing: CPR, not recovery position"); return; }
                    InRecoveryPosition = true;
                    transform.parent.rotation = Quaternion.Euler(0f, transform.parent.eulerAngles.y, 80f);
                    Log("FA_RECOVERY_POSITION", DecisionSeverity.Good);
                    break;
                case FirstAidAction.CoolBurn:
                    if (!WaterSource.Near(transform.position)) { Say("Il faut de l'eau courante (RIA, bouteilles, robinet)"); return; }
                    Cooling = true;
                    Log("FA_COOLING_STARTED", DecisionSeverity.Good, "cool running water");
                    Say("Refroidir 20 min à l'eau tempérée (accéléré ×" + Vitals.CoolingCompression + ")");
                    break;
                case FirstAidAction.CoverBurn:
                    if (!Vitals.CoolingComplete) Log("FA_ORDER", DecisionSeverity.Warning, "covered before 20 min cooling");
                    Covered = true;
                    Log("FA_DRESSING", DecisionSeverity.Good, "clean non-stick dressing / cling film");
                    break;
                case FirstAidAction.KeepWarm:
                    KeptWarm = true;
                    Log("FA_KEEP_WARM", DecisionSeverity.Good, "foil blanket");
                    break;
                case FirstAidAction.CPR:
                    CprActive = !CprActive;
                    if (CprActive) { Log("FA_CPR_STARTED", DecisionSeverity.Good); Say("30 compressions (5-6 cm, 100-120/min) — Espace / mains"); }
                    break;
                case FirstAidAction.AttachAED:
                    if (!AedUnit.Near(transform.position)) { Say("Allez chercher le DAE (accueil)"); return; }
                    AedAttached = true;
                    Log("FA_AED_PADS", DecisionSeverity.Good);
                    AedUnit.Nearest(transform.position)?.Analyse(this);
                    break;
                case FirstAidAction.Reassure:
                    Vitals.PainLevel = Mathf.Max(0f, Vitals.PainLevel - 1f);
                    Log("FA_REASSURE", DecisionSeverity.Info);
                    break;
                case FirstAidAction.ApplyIce:
                    Log("FA_ERR_ICE", DecisionSeverity.Error, "ice / iced water damages tissue (use cool running water)");
                    Say("Erreur : jamais de glace, eau tempérée 15-25 °C");
                    break;
                case FirstAidAction.PopBlisters:
                    Log("FA_ERR_BLISTERS", DecisionSeverity.Error, "never pop blisters (infection)");
                    Say("Erreur : ne jamais percer les cloques");
                    break;
                case FirstAidAction.RemoveStuckClothing:
                    Log("FA_ERR_CLOTHING", DecisionSeverity.Error, "never remove clothing stuck to the burn");
                    Say("Erreur : ne pas retirer ce qui colle à la brûlure");
                    break;
                case FirstAidAction.GiveDrink:
                    bool err = Vitals.Consciousness != Avpu.Alert;
                    Log(err ? "FA_ERR_DRINK" : "FA_DRINK", err ? DecisionSeverity.Critical : DecisionSeverity.Warning, err ? "nothing by mouth if not fully conscious" : "small sips only");
                    break;
            }
        }

        /// <summary>One chest compression (desktop key, VR push gesture). Tracks the rate (target 100-120/min).</summary>
        public void Compress()
        {
            if (!CprActive) return;
            _compressions++;
            float now = Time.time;
            if (_lastCompression > 0f)
            {
                float inst = 60f / Mathf.Max(0.2f, now - _lastCompression);
                _compressionRate = _compressionRate <= 0f ? inst : Mathf.Lerp(_compressionRate, inst, 0.3f);
            }
            _lastCompression = now;
            _rateWindow += 1f;
            if (_compressions % 30 == 0)
                Log("FA_CPR_CYCLE", _compressionRate >= 100f && _compressionRate <= 120f ? DecisionSeverity.Good : DecisionSeverity.Warning, Mathf.RoundToInt(_compressionRate) + "/min");
        }

        public void SetSmokeVictim(float dose)
        {
            Vitals = VitalSigns.SmokeVictim(dose);
        }

        public void SetBurnVictim(float percent, int degree, bool clothesOnFire)
        {
            Vitals = VitalSigns.BurnVictim(percent, degree);
            Vitals.ClothesOnFire = clothesOnFire;
        }

        // ------------------------------------------------------------------ IBlanketTarget (clothes on fire)

        public void BlanketApplied(bool on)
        {
            if (!on) return;
            if (Vitals.ClothesOnFire)
            {
                Vitals.ClothesOnFire = false;
                Log("FA_CLOTHES_FIRE_OUT", DecisionSeverity.Good, "stop, drop, roll + blanket");
            }
        }

        /// <summary>Hand-over summary (MIST) for the rescuers.</summary>
        public string Summary()
        {
            return $"{displayName}: AVPU {Vitals.Consciousness}, resp {(Vitals.Breathing ? Mathf.RoundToInt(Vitals.RespRate) + "/min" : "none")}, SpO2 {Mathf.RoundToInt(Vitals.SpO2)}%, " +
                   (Vitals.BurnPercent > 0f ? $"burn {Vitals.BurnPercent:0.#}% deg{Vitals.BurnDegree}, cooled {Mathf.RoundToInt(Vitals.CooledSeconds / 60f)} min, " : "") +
                   (InRecoveryPosition ? "recovery position, " : "") + (CprActive ? "CPR in progress, " : "") + (AedAttached ? "AED on" : "");
        }
    }
}
