using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>What the guide card says now: one thing to do, with the one control that does it.</summary>
    public struct Advice
    {
        /// <summary>Control to press (null: nothing to press).</summary>
        public string key;
        public string text;
        /// <summary>Something is going wrong (too close, wrong extinguisher, empty): orange.</summary>
        public bool warn;
        /// <summary>Object to go to instead of the step's own (null: the step's).</summary>
        public string target;
        /// <summary>No walking now (fighting the fire, waiting): no arrow, no floor trail.</summary>
        public bool stay;
        /// <summary>Extinguisher steps: 0 none, else bits 1 pin, 2 aim, 4 squeeze, 8 sweep done; see <see cref="coach"/>.</summary>
        public int done;
        /// <summary>Show the pin / aim / squeeze / sweep chips.</summary>
        public bool coach;
    }

    /// <summary>
    /// Turns the current step and what is happening right now into one short instruction. It looks at the real state
    /// (what is in the player's hands, distance to the fire, pin, lever, where the jet lands), so it always tells the
    /// next thing to do, never the whole procedure at once.
    /// </summary>
    public sealed class GuideAdvice
    {
        Extinguisher[] _ext = new Extinguisher[0];
        FireBlanket[] _blankets = new FireBlanket[0];
        float _refresh = -1f;

        /// <summary>Closer than this to an object, the card says what to press instead of where to walk.</summary>
        public const float Near = 2.2f;

        static string T(string fr, string en, string ar) => UiKit.Pick(fr, en, ar);

        public Extinguisher Held()
        {
            if (Time.unscaledTime > _refresh)
            {
                _refresh = Time.unscaledTime + 3f;
                _ext = Object.FindObjectsByType<Extinguisher>();
                _blankets = Object.FindObjectsByType<FireBlanket>();
            }
            foreach (var e in _ext) if (e != null && e.IsHeld) return e;
            return null;
        }

        FireBlanket HeldBlanket()
        {
            foreach (var b in _blankets) if (b != null && b.IsHeld) return b;
            return null;
        }

        static Advice Walk(string text) => new Advice { key = ControlNames.For(GameControl.Move), text = text };
        static Advice Press(GameControl c, string text) => new Advice { key = ControlNames.For(c), text = text };
        static Advice Wait(string text) => new Advice { text = text, stay = true };

        /// <param name="distance">Distance on foot to the target.</param>
        /// <param name="fire">The fuel of a "put it out" step (null otherwise).</param>
        public Advice For(ScenarioDefinition def, int step, float distance, FuelObject fire)
        {
            var s = def.steps[step];
            bool near = distance < Near;
            var ext = Held();
            string follow = T("Suivez les flèches au sol", "Follow the arrows on the floor", "اتبع الأسهم على الأرض");
            switch (s.condition)
            {
                case StepCondition.AlarmRaised:
                case StepCondition.CallPointUsed:
                    return near ? Press(GameControl.Grab, T("Regardez le boîtier rouge et appuyez", "Look at the red box and press", "انظر إلى الصندوق الأحمر واضغط"))
                                : Walk(T("Allez au boîtier rouge d'alarme : suivez les flèches", "Go to the red alarm box: follow the arrows", "اذهب إلى صندوق الإنذار الأحمر: اتبع الأسهم"));
                case StepCondition.ExtinguisherTaken:
                    if (ext != null) return new Advice { key = ControlNames.For(GameControl.Grab), warn = true, text = T("Pas le bon extincteur pour ce feu : posez-le et prenez l'autre", "Not the right one for this fire: put it down and take the other", "ليست المطفأة المناسبة لهذا الحريق: ضعها وخذ الأخرى") };
                    return near ? Press(GameControl.Grab, T("Regardez l'extincteur et prenez-le", "Look at the extinguisher and take it", "انظر إلى المطفأة وخذها"))
                                : Walk(T("Allez à l'extincteur : suivez les flèches", "Go to the extinguisher: follow the arrows", "اذهب إلى المطفأة: اتبع الأسهم"));
                case StepCondition.FuelOut:
                    return Fight(def, step, ext, fire, distance);
                case StepCondition.GasIsolated:
                    return near ? Press(GameControl.Grab, T("Regardez le levier rouge et tournez-le", "Look at the red lever and turn it", "انظر إلى الذراع الأحمر وأدره")) : Walk(follow);
                case StepCondition.PowerCut:
                    return near ? Press(GameControl.Grab, T("Regardez l'interrupteur général et coupez-le", "Look at the main switch and turn it off", "انظر إلى القاطع الرئيسي وأطفئه")) : Walk(follow);
                case StepCondition.BlanketApplied:
                    if (HeldBlanket() != null)
                    {
                        const string pan = "Fire_F2_FryingPan";
                        var a = !near ? Walk(T("Approchez-vous de la poêle", "Go to the pan", "اقترب من المقلاة"))
                              : PlayerLocator.IsVR ? Press(GameControl.Grab, T("Couverture au-dessus de la poêle : lâchez-la", "Blanket over the pan: let go", "البطانية فوق المقلاة: اتركها"))
                              : Press(GameControl.Use, T("Regardez la poêle et posez la couverture", "Look at the pan and lay the blanket", "انظر إلى المقلاة وضع البطانية"));
                        a.target = pan;
                        return a;
                    }
                    return near ? Press(GameControl.Grab, T("Regardez la couverture et prenez-la", "Look at the blanket and take it", "انظر إلى البطانية وخذها")) : Walk(follow);
                case StepCondition.ColleaguesInstructed:
                    int left = ScenarioRunner.WaitingForWord();
                    var me = PlayerLocator.Body;
                    bool gone = me != null && BuildingDirectory.Instance != null && BuildingDirectory.Instance.IsOutside(me.position);
                    if (gone) return Wait(T("Restez dehors, vos collègues sortent", "Stay outside, your colleagues are coming out", "ابق في الخارج، زملاؤك يخرجون"));
                    if (left == 0) return Wait(T("Vos collègues sortent déjà", "Your colleagues are already leaving", "زملاؤك يخرجون الآن"));
                    if (!near) return Walk(T("Allez vers le collègue qui vous attend. À prévenir", "Go to the colleague who waits for you. Still to tell", "اذهب إلى الزميل الذي ينتظرك. المتبقون") + " : " + left);
                    if (PlayerLocator.IsVR) return PlayerModeController.SimulatorActive
                        ? new Advice { key = "1", text = T("Regardez votre collègue, puis « Suivez-moi »", "Look at your colleague, then \"Follow me\"", "انظر إلى زميلك ثم اختر «اتبعني»") }
                        : new Advice { text = T("Regardez votre collègue et touchez « Suivez-moi »", "Look at your colleague and touch \"Follow me\"", "انظر إلى زميلك والمس «اتبعني»") };
                    return Press(GameControl.Grab, T("Regardez votre collègue et dites-lui de vous suivre", "Look at your colleague and tell them to follow you", "انظر إلى زميلك واطلب منه أن يتبعك"));
                case StepCondition.DoorChecked:
                    return near ? new Advice { text = PlayerLocator.IsVR && !PlayerModeController.SimulatorActive
                                    ? T("Approchez le dos de la main de la porte, 1 seconde", "Hold the back of your hand to the door for 1 second", "قرّب ظهر يدك من الباب ثانية واحدة")
                                    : T("Regardez la porte 1 seconde pour sentir la chaleur", "Look at the door for 1 second to feel the heat", "انظر إلى الباب ثانية واحدة لتتحسس الحرارة") }
                                : Walk(follow);
                case StepCondition.DoorKeptClosed:
                    return Wait(T("Laissez cette porte fermée", "Leave this door shut", "أبق هذا الباب مغلقا"));
                case StepCondition.PlayerOutside:
                    return Walk(T("Sortez par l'issue de secours : suivez les flèches", "Leave by the emergency exit: follow the arrows", "اخرج من مخرج الطوارئ: اتبع الأسهم"));
                case StepCondition.PlayerAtAssembly:
                    return Walk(T("Rejoignez le panneau vert : suivez les flèches", "Go to the green sign: follow the arrows", "توجه إلى اللوحة الخضراء: اتبع الأسهم"));
                case StepCondition.HeadcountComplete:
                    int all = 0, late = 0;
                    string names = "";
                    foreach (var a in EvacuationRegistry.All)
                    {
                        if (a.Personality == NpcPersonality.Victim) continue;
                        all++;
                        if (a.State == NpcState.AtAssembly || ++late > 3) continue;
                        names += (names.Length > 0 ? ", " : "") + a.DisplayName;
                    }
                    var h = Wait(T("Restez ici, vos collègues arrivent", "Stay here, your colleagues are coming", "ابق هنا، زملاؤك قادمون") + " : " + EvacuationRegistry.CountAtAssembly() + " / " + all
                                 + (late > 0 && late <= 3 ? "\n" + T("On attend encore", "Still expected", "ننتظر") + " : " + names : ""));
                    var body = PlayerLocator.Body;
                    if (body != null && AssemblyPoint.Instance != null && !AssemblyPoint.Instance.Contains(body.position))
                        h = Walk(T("Revenez au panneau vert", "Come back to the green sign", "عد إلى اللوحة الخضراء"));
                    return h;
                default:
                    return FirstAid(s, near);
            }
        }

        /// <summary>Extinguisher in hand: pin, distance, aim, squeeze, sweep, one at a time, from what it really does.</summary>
        Advice Fight(ScenarioDefinition def, int step, Extinguisher e, FuelObject fire, float distance)
        {
            var fs = FireSystem.Instance;
            bool burning = false;
            if (fs != null && fs.Sim != null && fire != null && fire.FirstNode >= 0)
                for (int k = 0; k < fire.NodeCount; k++) burning |= fs.Sim.State(fire.FirstNode + k) == NodeState.Burning;
            // Under the blanket, or just put out: watch it.
            if (step > 0 && def.steps[step - 1].condition == StepCondition.BlanketApplied)
                return Wait(T("Laissez la couverture en place, le feu s'étouffe", "Leave the blanket in place, the fire is smothering", "اترك البطانية في مكانها، النار تختنق"));
            if (!burning) return Wait(T("Surveillez quelques secondes que le feu ne reprend pas", "Watch for a few seconds that it does not start again", "راقب بضع ثوان حتى لا تشتعل النار من جديد"));
            if (e == null)
            {
                string again = null;
                for (int i = step - 1; i >= 0 && again == null; i--) if (def.steps[i].condition == StepCondition.ExtinguisherTaken) again = def.steps[i].highlight;
                var a = distance < Near ? Press(GameControl.Grab, T("Reprenez l'extincteur", "Take the extinguisher again", "خذ المطفأة من جديد"))
                                        : Walk(T("Allez reprendre l'extincteur", "Go and get the extinguisher", "اذهب لأخذ المطفأة"));
                a.target = again;
                return a;
            }
            var r = new Advice { coach = true };
            float min = e.Definition != null ? e.Definition.minSafeDistance : 1.2f, max = (e.Definition != null ? e.Definition.range : 4f) * 0.8f;
            Vector3 basePos = fire.transform.position;
            float d = Vector2.Distance(new Vector2(basePos.x, basePos.z), new Vector2(PlayerLocator.Head.position.x, PlayerLocator.Head.position.z));
            bool atBase = e.HasTarget && e.TargetAimHeight01 <= 0.45f;
            bool swept = e.Pass.SweepReversals >= 2;
            r.done = (e.PinPulled ? 1 : 0) | (atBase ? 2 : 0) | (e.IsDischarging ? 4 : 0) | (swept ? 8 : 0);
            if (e.Charge01 <= 0.001f)
            {
                r.warn = true; r.key = ControlNames.For(GameControl.Grab);
                r.text = T("Extincteur vide : posez-le et prenez-en un autre", "Extinguisher empty: put it down and take another", "المطفأة فارغة: ضعها وخذ أخرى");
                return r;
            }
            if (!e.PinPulled)
            {
                r.key = ControlNames.For(GameControl.Pin);
                r.text = T("Retirez la goupille de sécurité", "Pull out the safety pin", "اسحب مسمار الأمان");
                r.warn = e.LeverPressed;
                return r;
            }
            if (d > max) { r.key = ControlNames.For(GameControl.Move); r.text = T("Approchez-vous à 2 m du feu", "Go up to 2 m from the fire", "اقترب إلى مترين من النار"); return r; }
            r.stay = true;
            if (d < min) { r.warn = true; r.key = ControlNames.For(GameControl.Move); r.text = T("Trop près : reculez d'un pas", "Too close: take a step back", "قريب جدا: تراجع خطوة"); return r; }
            r.key = ControlNames.For(GameControl.Use);
            if (!e.LeverPressed)
                r.text = T("Visez le bas du feu et maintenez pour projeter", "Aim at the bottom of the fire and hold to spray", "صوّب نحو أسفل النار وواصل الضغط للرش");
            else if (!atBase)
                r.text = T("Visez plus bas : la base du feu, pas les flammes", "Aim lower: the base of the fire, not the flames", "صوّب أسفل: قاعدة النار وليس اللهب");
            else if (!swept)
                r.text = T("Très bien ! Balayez de gauche à droite", "Very good! Sweep from side to side", "جيد جدا! حرّك من اليسار إلى اليمين");
            else
                r.text = T("Continuez jusqu'à la dernière flamme", "Keep going until the last flame is out", "واصل حتى آخر شعلة");
            return r;
        }

        static Advice FirstAid(StepDefinition s, bool near)
        {
            string text = UiKit.Pick(s.instructionFR, s.instructionEN, s.instructionAR);
            // "(touche 4)" in the texts: shown as the key instead (a headset does it with the hands or the wrist menu).
            var m = System.Text.RegularExpressions.Regex.Match(s.instructionFR ?? "", "touche ([0-9])");
            text = System.Text.RegularExpressions.Regex.Replace(text ?? "", " *[(](touche|key) [0-9][)]", "");
            bool keys = !PlayerLocator.IsVR;
            string key = null;
            if (s.target == EquipCodes.GlovesOn) key = near ? ControlNames.For(GameControl.Grab) : null;
            else if (keys && m.Success) key = m.Groups[1].Value;
            else if (keys && s.target == "FA_CALL_DONE") key = "P";
            else if (keys && s.target == "FA_HANDOVER") key = "H";
            return new Advice { key = key, text = text };
        }
    }
}
