using System.Text;
using Project.Core;
using Project.FS.Evaluation;
using Project.FS.Scenario;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FirstAid
{
    /// <summary>
    /// First-aid interface (ST2-ST4): the nearest victim's card (vitals revealed only by the matching check:
    /// AVPU after the response check, breathing after the 10 s check, burn % after assessment), action list
    /// with keys, CPR rate feedback (Space or VR push gesture), AED and victim prompts as subtitles, the
    /// emergency call dialog (P: 190 / 197 / 198 + the 6 message items) and the MIST hand-over (H).
    /// </summary>
    public sealed class FirstAidHUD : MonoBehaviour
    {
        enum Dialog { None, Call, Handover }

        Canvas _canvas;
        TextMeshProUGUI _card, _actions, _prompt, _dialog;
        RectTransform _cardBox, _dialogBox;
        float _promptUntil;
        Dialog _dialogMode;
        readonly bool[] _mist = new bool[4];

        /// <summary>Open dialog: None, Call or Handover (VR wrist menu pages).</summary>
        public string OpenDialog => _dialogMode.ToString();
        public bool[] Mist => _mist;
        readonly StringBuilder _sb = new StringBuilder(512);
        Victim _near;
        Transform _rightCtl, _leftCtl;
        float _prevHandY;
        bool _handDown;

        static readonly string[] s_ActionKeys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "I", "B", "R", "D" };

        void Start()
        {
            _canvas = UiKit.Canvas("HUD_FirstAid", false, 25);
            _canvas.transform.SetParent(transform, false);
            Transform root = UiKit.SafeRoot(_canvas);
            _cardBox = UiKit.Box(root, "Card", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-446f, -300f), new Vector2(0f, 230f), UiKit.Panel).rectTransform;
            _card = UiKit.Text(_cardBox, "Text", 21f, TextAlignmentOptions.TopLeft, Color.white);
            var pr = UiKit.Box(root, "Prompt", new Vector2(0.2f, 0f), new Vector2(0.8f, 0f), new Vector2(0f, 118f), new Vector2(0f, 184f), new Color(0.1f, 0.25f, 0.4f, 0.85f));
            _prompt = UiKit.Text(pr.transform, "Text", 24f, TextAlignmentOptions.Center, Color.white, true);
            pr.gameObject.SetActive(false);
            _dialogBox = UiKit.Box(root, "Dialog", new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.75f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.04f, 0.07f, 0.95f)).rectTransform;
            _dialog = UiKit.Text(_dialogBox, "Text", 24f, TextAlignmentOptions.TopLeft, Color.white);
            _dialogBox.gameObject.SetActive(false);
            _actions = _card;
            Victim.Message += OnVictimMessage;
            AedUnit.Prompt += Prompt;
            _canvas.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            AedUnit.Prompt -= Prompt;
            Victim.Message -= OnVictimMessage;
        }

        void OnVictimMessage(Victim v, string t) => Prompt(v.displayName + " : " + t);

        void Prompt(string text)
        {
            if (_prompt == null) return;
            _prompt.transform.parent.gameObject.SetActive(true);
            _prompt.text = text;
            _promptUntil = Time.unscaledTime + 5f;
        }

        bool Active()
        {
            var r = ScenarioRunner.Instance;
            // Hidden once the report is up (it owns the screen).
            return r != null && r.Current != null && r.Current.id == "FA" && r.Phase != ScenarioPhase.Completed && r.Phase != ScenarioPhase.Failed;
        }

        void Update()
        {
            bool on = Active();
            if (_canvas.gameObject.activeSelf != on) _canvas.gameObject.SetActive(on);
            if (!on) return;
            if (_prompt.transform.parent.gameObject.activeSelf && Time.unscaledTime > _promptUntil) _prompt.transform.parent.gameObject.SetActive(false);
            _near = NearestVictim(3f);
            HandleInput();
            CprGesture();
            Render();
        }

        static Victim NearestVictim(float max)
        {
            var body = PlayerLocator.Body;
            var d = FirstAidDirector.Instance;
            if (body == null || d == null) return null;
            Victim best = null; float bd = max * max;
            foreach (var v in new[] { d.BurnVictim, d.SmokeVictim })
            {
                if (v == null) continue;
                float sq = (v.transform.position - body.position).sqrMagnitude;
                if (sq < bd) { bd = sq; best = v; }
            }
            return best;
        }

        void HandleInput()
        {
            var kb = Keyboard.current;
            if (_dialogMode == Dialog.Call) { CallInput(kb); return; }
            if (_dialogMode == Dialog.Handover) { HandoverInput(kb); return; }
            if (KeyInput.Down(Key.P)) { _dialogMode = Dialog.Call; return; }
            if (KeyInput.Down(Key.H) && Ambulance.Instance != null && Ambulance.Instance.Arrived) { _dialogMode = Dialog.Handover; return; }
            if (_near == null) return;
            if (KeyInput.Down(Key.Space)) _near.Compress();
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.I, Key.B, Key.R, Key.D };
            for (int i = 0; i < keys.Length && i < VictimInteraction.Actions.Length; i++)
                if (KeyInput.Down(keys[i])) _near.Perform(VictimInteraction.Actions[i]);
        }

        void CallInput(Keyboard kb)
        {
            var call = EmergencyCall.Instance;
            if (KeyInput.Down(Key.Escape) || call == null) { _dialogMode = Dialog.None; return; }
            if (!call.Connected)
            {
                if (KeyInput.Down(Key.Digit1)) call.Dial("190");
                if (KeyInput.Down(Key.Digit2)) call.Dial("197");
                if (KeyInput.Down(Key.Digit3)) call.Dial("198");
                return;
            }
            Key[] items = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
            for (int i = 0; i < items.Length; i++) if (KeyInput.Down(items[i])) call.Give((EmergencyCall.Item)i);
            if (KeyInput.Down(Key.Enter)) { call.HangUp(); _dialogMode = Dialog.None; }
        }

        void HandoverInput(Keyboard kb)
        {
            if (KeyInput.Down(Key.Escape)) { _dialogMode = Dialog.None; return; }
            Key[] items = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
            for (int i = 0; i < 4; i++) if (KeyInput.Down(items[i])) _mist[i] = !_mist[i];
            if (KeyInput.Down(Key.Enter))
            {
                int n = 0; foreach (bool b in _mist) if (b) n++;
                var d = FirstAidDirector.Instance;
                string summary = (d?.BurnVictim != null ? d.BurnVictim.Summary() : "") + " | " + (d?.SmokeVictim != null ? d.SmokeVictim.Summary() : "");
                Ambulance.Instance?.HandOver(n, summary);
                _dialogMode = Dialog.None;
            }
        }

        /// <summary>VR: a downward push of the right hand near the victim's chest counts as one compression.</summary>
        void CprGesture()
        {
            if (!PlayerLocator.IsVR || _near == null || !_near.CprActive) return;
            if (_rightCtl == null) { var g = GameObject.Find("Right Controller"); if (g != null) _rightCtl = g.transform; }
            if (_rightCtl == null) return;
            float y = _rightCtl.position.y;
            float v = (y - _prevHandY) / Mathf.Max(0.001f, Time.deltaTime);
            _prevHandY = y;
            if (!_handDown && v < -0.35f) { _handDown = true; _near.Compress(); }
            else if (_handDown && v > 0.2f) _handDown = false;
        }

        void Render()
        {
            _dialogBox.gameObject.SetActive(_dialogMode != Dialog.None);
            if (_dialogMode == Dialog.Call) RenderCall();
            else if (_dialogMode == Dialog.Handover) RenderHandover();

            _sb.Clear();
            if (_near == null)
            {
                _sb.Append("<b>PREMIERS SECOURS / FIRST AID</b>\nApprochez-vous d'une victime (< 3 m).\n\n[P] Appeler les secours (198)\n");
                if (Ambulance.Instance != null && Ambulance.Instance.Dispatched && !Ambulance.Instance.Arrived) _sb.Append("Ambulance : ").Append(Mathf.RoundToInt(Ambulance.Instance.Eta)).Append(" s\n");
                if (Ambulance.Instance != null && Ambulance.Instance.Arrived) _sb.Append("[H] Transmettre le bilan (MIST)\n");
                _card.text = _sb.ToString();
                return;
            }
            var v = _near.Vitals;
            _sb.Append("<b><size=120%>").Append(_near.displayName).Append("</size></b>\n");
            _sb.Append("Conscience : ").Append(_near.ResponseChecked ? AvpuText(v.Consciousness) : "<color=#888>? (1)</color>").Append('\n');
            _sb.Append("Respiration : ");
            if (_near.CheckProgress > 0f) _sb.Append("contrôle… ").Append(Mathf.RoundToInt(_near.CheckProgress * 10f)).Append("/10 s\n");
            else _sb.Append(_near.BreathingChecked ? (v.Breathing ? Mathf.RoundToInt(v.RespRate) + "/min" : "<color=#f55>AUCUNE</color>") : "<color=#888>? (2)</color>").Append('\n');
            if (v.BurnPercent > 0f)
            {
                _sb.Append("Brûlure : ").Append(_near.BurnAssessed ? v.BurnPercent.ToString("0.#") + " %, " + v.BurnDegree + "e degré" : "<color=#888>? (3)</color>").Append('\n');
                float min = v.CooledSeconds / 60f;
                _sb.Append("Refroidissement : ").Append(min.ToString("0")).Append(" / 20 min ").Append(_near.Cooling ? "<color=#5cf>▶ eau</color>" : "").Append('\n');
            }
            if (_near.CprActive)
            {
                float rate = _near.CompressionRate;
                string col = rate >= 100f && rate <= 120f ? "#5f5" : "#fb4";
                _sb.Append("RCP : <color=").Append(col).Append('>').Append(Mathf.RoundToInt(rate)).Append("/min</color>  (").Append(_near.Compressions).Append(")  [Espace]\n");
            }
            if (Ambulance.Instance != null && Ambulance.Instance.Arrived)
                _sb.Append("<color=#9cf>Moniteur : SpO2 ").Append(Mathf.RoundToInt(v.SpO2)).Append("%  FC ").Append(Mathf.RoundToInt(v.HeartRate)).Append("</color>\n");
            _sb.Append("\n<size=85%>");
            var acts = VictimInteraction.Actions;
            for (int i = 0; i < acts.Length && i < s_ActionKeys.Length; i++)
            {
                bool ok = _near.Available(acts[i]);
                _sb.Append(ok ? "" : "<color=#777>").Append('[').Append(s_ActionKeys[i]).Append("] ").Append(ActionName(acts[i])).Append(ok ? "" : "</color>").Append('\n');
            }
            _sb.Append("[P] Appeler 198   [H] Bilan aux secours</size>");
            _card.text = _sb.ToString();
        }

        void RenderCall()
        {
            var c = EmergencyCall.Instance;
            _sb.Clear();
            _sb.Append("<b>APPEL D'URGENCE / EMERGENCY CALL</b>\n\n");
            if (c == null) { _dialog.text = "No phone"; return; }
            if (!c.Connected)
            {
                _sb.Append("Composer / dial :\n[1] 190  SAMU\n[2] 197  Police\n[3] 198  Protection civile (pompiers)\n");
                if (!string.IsNullOrEmpty(c.Dialled)) _sb.Append("\n<color=#f66>").Append(c.Dialled).Append(" : mauvais service</color>");
            }
            else
            {
                _sb.Append("En ligne avec le ").Append(c.Dialled).Append(". Donnez :\n");
                string[] items = { "Adresse exacte", "Ce qui s'est passé (incendie)", "Nombre de victimes", "État des victimes", "Gestes effectués", "Numéro de rappel" };
                for (int i = 0; i < items.Length; i++)
                    _sb.Append(c.Has((EmergencyCall.Item)i) ? "<color=#5f5>✓</color> " : "   ").Append('[').Append(i + 1).Append("] ").Append(items[i]).Append('\n');
                _sb.Append("\n[Entrée] raccrocher quand on vous le dit");
            }
            _dialog.text = _sb.ToString();
        }

        void RenderHandover()
        {
            _sb.Clear();
            _sb.Append("<b>BILAN AUX SECOURS (MIST)</b>\n\n");
            string[] items = { "M – Mécanisme : incendie, fumées, brûlure", "I – Lésions : brûlure avant-bras 2e degré / intoxication fumées", "S – Signes : conscience, respiration, évolution", "T – Traitement : refroidissement 20 min, PLS / RCP, DAE" };
            for (int i = 0; i < 4; i++) _sb.Append(_mist[i] ? "<color=#5f5>✓</color> " : "   ").Append('[').Append(i + 1).Append("] ").Append(items[i]).Append('\n');
            _sb.Append("\n[Entrée] transmettre");
            _dialog.text = _sb.ToString();
        }

        static string AvpuText(Avpu a)
        {
            switch (a)
            {
                case Avpu.Alert: return "<color=#5f5>A – alerte</color>";
                case Avpu.Voice: return "<color=#fd5>V – répond à la voix</color>";
                case Avpu.Pain: return "<color=#fa5>P – répond à la douleur</color>";
                default: return "<color=#f55>U – inconscient</color>";
            }
        }

        public static string ActionName(FirstAidAction a)
        {
            switch (a)
            {
                case FirstAidAction.CheckResponse: return "Vérifier la conscience (taper, appeler)";
                case FirstAidAction.CheckBreathing: return "Libérer VA + vérifier la respiration (10 s)";
                case FirstAidAction.AssessBurn: return "Évaluer la brûlure (règle des 9 / paume)";
                case FirstAidAction.OpenAirway: return "Libérer les voies aériennes";
                case FirstAidAction.RecoveryPosition: return "Position latérale de sécurité";
                case FirstAidAction.CoolBurn: return "Refroidir à l'eau courante (20 min)";
                case FirstAidAction.CoverBurn: return "Couvrir (pansement stérile / film)";
                case FirstAidAction.KeepWarm: return "Couverture de survie";
                case FirstAidAction.CPR: return "RCP : compressions thoraciques";
                case FirstAidAction.AttachAED: return "Poser les électrodes du DAE";
                case FirstAidAction.Reassure: return "Rassurer, surveiller";
                case FirstAidAction.ApplyIce: return "Mettre de la glace";
                case FirstAidAction.PopBlisters: return "Percer les cloques";
                case FirstAidAction.RemoveStuckClothing: return "Retirer les vêtements collés";
                case FirstAidAction.GiveDrink: return "Donner à boire";
            }
            return a.ToString();
        }
    }
}
