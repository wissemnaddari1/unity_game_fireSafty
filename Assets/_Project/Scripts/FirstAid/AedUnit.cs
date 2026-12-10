using System.Collections.Generic;
using Project.Core;
using Project.FS.XR;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>
    /// Automated external defibrillator (AED / DAE): carried to the victim, lid opens, voice prompts
    /// (subtitles), analysis (nobody touches), shock button flashes (1.5 Hz, below the 3 Hz limit) when a
    /// shockable rhythm is found; pressing it delivers the shock (logged). Same interaction code VR/desktop.
    /// </summary>
    public sealed class AedUnit : InteractableBehaviour, ISecondaryAction, Project.FS.XR.ILidOwner, IDebugState
    {
        public string DebugTitle => "DAE";
        public IEnumerable<(bool ok, string label)> DebugLines
        {
            get
            {
                yield return (IsHeld, "tenu");
                yield return (_open, "ouvert / allumé");
                var hands = FindAnyObjectByType<VRAedHands>();
                int placed = 0;
                if (hands != null) for (int i = 0; i < 2; i++) if (hands.Pad(i) != null && hands.Pad(i).placedOn >= 0) placed++;
                yield return (placed == 2 || (_victim != null && _victim.AedAttached), "électrodes posées " + placed + "/2");
                yield return (_shockReady, "choc prêt");
                yield return (_victim != null, "patient " + (_victim != null ? _victim.name : "-"));
            }
        }

        static readonly List<AedUnit> s_All = new List<AedUnit>(2);
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Transform lid;
        [SerializeField] Renderer shockButton;
        [SerializeField] AudioSource voice;
        [SerializeField] AudioClip beep;

        Victim _victim;
        float _analyseEnd = -1f;
        bool _shockReady;
        bool _open;
        float _lidT;
        MaterialPropertyBlock _mpb;

        public string SecondaryLabel => _shockReady ? "SHOCK" : _open ? "Close" : "Open";
        public bool IsOpen => _open;
        public bool ShockReady => _shockReady;
        public Transform Lid => lid;
        public Victim Patient => _victim;
        bool _powerLogged;

        /// <summary>AED voice prompt (screen subtitle + beep).</summary>
        public void Voice(string fr) => Say(fr);

        /// <summary>VR ON button: opens / powers the AED; once on, repeats the instructions.</summary>
        public void PowerOn(IInteractor interactor)
        {
            if (!_open) { Secondary(interactor); return; }
            if (!_powerLogged) { _powerLogged = true; DecisionLog.Shared.Add("FA_AED_POWER", DisplayName, DecisionSeverity.Good, "AED"); }
            interactor?.SendHaptic(0.2f, 0.05f);
            if (_victim == null) Say("DAE : « Collez les électrodes sur la poitrine nue, comme sur le dessin. »");
        }
        public static event System.Action<string> Prompt;

        protected override void Awake()
        {
            base.Awake();
            _mpb = new MaterialPropertyBlock();
        }

        void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        protected override void OnDisable() { base.OnDisable(); s_All.Remove(this); }

        public static bool Near(Vector3 p) => Nearest(p) != null;

        public static AedUnit Nearest(Vector3 p)
        {
            AedUnit best = null; float bd = 2.5f * 2.5f;
            foreach (var a in s_All) { float d = (a.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = a; } }
            return best;
        }

        void Say(string fr) { Prompt?.Invoke(fr); if (voice != null && beep != null) voice.PlayOneShot(beep); }

        public void Secondary(IInteractor interactor)
        {
            if (_shockReady) { Shock(interactor); return; }
            _open = !_open;
            if (_open) { Say("DAE : « Appelez les secours. Dénudez la poitrine. Collez les électrodes. »"); DecisionLog.Shared.Add("FA_AED_OPENED", DisplayName, DecisionSeverity.Good, "AED"); }
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (_shockReady) Shock(interactor);
        }

        public void Analyse(Victim v)
        {
            _victim = v;
            _open = true;
            _analyseEnd = Time.time + 5f;
            Say("DAE : « Analyse en cours. Ne touchez pas la victime. »");
            if (v.CprActive) v.Perform(FirstAidAction.CPR); // pause CPR during analysis
        }

        void Shock(IInteractor interactor)
        {
            _shockReady = false;
            interactor?.SendHaptic(1f, 0.3f);
            bool rosc = _victim != null && _victim.Vitals.Shock();
            DecisionLog.Shared.Add("FA_AED_SHOCK", rosc ? "ROSC" : "no ROSC", DecisionSeverity.Good, "AED");
            Say(rosc ? "DAE : « Choc délivré. Vérifiez la respiration. »" : "DAE : « Choc délivré. Reprenez la RCP immédiatement. »");
            _analyseEnd = Time.time + 120f; // re-analyse after 2 minutes of CPR
        }

        void Update()
        {
            _lidT = Mathf.MoveTowards(_lidT, _open ? 1f : 0f, Time.deltaTime * 3f);
            if (lid != null) lid.localRotation = Quaternion.Euler(-100f * _lidT, 0f, 0f);
            if (_analyseEnd > 0f && Time.time > _analyseEnd && _victim != null)
            {
                _analyseEnd = -1f;
                if (_victim.Vitals.Shockable) { _shockReady = true; Say("DAE : « Choc recommandé. Écartez-vous. Appuyez sur le bouton orange clignotant. »"); }
                else if (_victim.Vitals.InArrest) Say("DAE : « Choc non recommandé. Commencez la RCP. »");
                else Say("DAE : « Choc non recommandé. »");
            }
            if (shockButton != null)
            {
                float on = _shockReady && Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f ? 1f : 0.1f;
                shockButton.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_Emission, new Color(2.5f, 1.1f, 0.1f) * on);
                shockButton.SetPropertyBlock(_mpb);
            }
        }
    }
}
