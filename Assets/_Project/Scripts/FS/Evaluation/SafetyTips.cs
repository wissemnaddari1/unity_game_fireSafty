using System;
using System.Collections.Generic;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// One short piece of advice per decision code, in the player's language: shown at once when it happens (toast) and
    /// again in the end report ("à retenir"). Says what to do, never "failed". A code without advice returns null.
    /// </summary>
    public static class SafetyTips
    {
        static readonly Dictionary<string, string[]> s_Tips = new Dictionary<string, string[]>(StringComparer.Ordinal);

        static void Add(string fr, string en, string ar, params string[] codes)
        {
            var t = new[] { fr, en, ar };
            foreach (var c in codes) s_Tips[c] = t;
        }

        static SafetyTips()
        {
            Add("Donnez l'alarme avant d'attaquer le feu", "Raise the alarm before you fight the fire", "أطلق الإنذار قبل مكافحة النار", "ORDER_ALARM_FIRST");
            Add("Suivez l'ordre des étapes : l'objectif affiché d'abord", "Follow the order of the steps: the objective shown comes first", "اتبع ترتيب الخطوات: الهدف المعروض أولا", "ORDER_VIOLATION");
            Add("Jamais l'ascenseur pendant une alarme incendie : prenez une sortie de secours", "Never use the lift during a fire alarm: take an emergency exit", "لا تستعمل المصعد أثناء إنذار الحريق: استعمل مخرج الطوارئ", "EVAC_LIFT", "ELEVATOR_USED", "NPC_AT_LIFT");
            Add("Une porte chaude cache un feu : touchez-la d'abord et n'ouvrez pas", "A hot door hides a fire: feel it first and do not open", "الباب الساخن وراءه حريق: تحسسه أولا ولا تفتحه", "HAZARD_BACKDRAFT", "FIRE_BACKDRAFT", "DOOR_OPENED_HOT", "DOOR_OPENED_HOT_UNCHECKED");
            Add("Une fois dehors, ne retournez jamais à l'intérieur", "Once outside, never go back in", "بعد الخروج لا تعد إلى الداخل أبدا", "EVAC_REENTRY");
            Add("Trop près du feu : gardez environ 2 m de distance", "Too close to the fire: keep about 2 m away", "قريب جدا من النار: ابق على بعد مترين", "HAZARD_TOO_CLOSE", "HEAT_DAMAGE");
            Add("Dans la fumée, baissez-vous : l'air est meilleur près du sol", "In smoke, get low: the air is better near the floor", "في الدخان انحن: الهواء أفضل قرب الأرض", "HAZARD_SMOKE", "SMOKE_EXPOSURE");
            Add("Mauvais extincteur pour ce feu : lisez les classes A, B, C sur l'étiquette", "Wrong extinguisher for this fire: read the classes A, B, C on the label", "مطفأة غير مناسبة لهذا الحريق: اقرأ الفئات على الملصق", "EXT_WRONG_AGENT", "FIRE_FLAREUP");
            Add("Retirez la goupille avant de presser la poignée", "Pull the pin before you squeeze the lever", "اسحب المسمار قبل الضغط على المقبض", "EXT_SQUEEZE_PIN_IN");
            Add("Extincteur vide : prenez-en un autre ou évacuez", "Extinguisher empty: take another one or get out", "المطفأة فارغة: خذ أخرى أو أخل المكان", "EXT_EMPTY");
            Add("Laissez la couverture en place : retirée trop tôt, le feu reprend", "Leave the blanket in place: lifted too early, the fire starts again", "اترك البطانية في مكانها حتى لا تشتعل النار من جديد", "BLANKET_LIFTED_EARLY");
            Add("La couverture étouffe un petit feu : couvrez-le entièrement et coupez le gaz", "A blanket smothers a small fire: cover it completely and shut the gas", "البطانية تخنق حريقا صغيرا: غطه كليا وأغلق الغاز", "BLANKET_INEFFECTIVE");
            Add("Coupez le courant avant d'attaquer un feu électrique, et jamais d'eau", "Cut the power before you fight an electrical fire, and never use water", "اقطع الكهرباء قبل مكافحة حريق كهربائي ولا تستعمل الماء", "FIRE_ELECTRICAL_HAZARD");
            Add("Fermez le gaz avant d'éteindre la flamme", "Shut the gas before you put out the flame", "أغلق الغاز قبل إطفاء اللهب", "FIRE_GAS_HAZARD");
            Add("Le feu peut reprendre : continuez à la base et surveillez", "The fire can start again: keep aiming at the base and watch it", "قد تشتعل النار من جديد: واصل نحو القاعدة وراقب", "FIRE_REIGNITED");
            Add("Le feu s'est éteint tout seul : attaquez-le plus tôt la prochaine fois", "The fire went out by itself: tackle it sooner next time", "انطفأت النار وحدها: كافحها أبكر في المرة القادمة", "FIRE_BURNED_OUT");
            Add("Feu déjà éteint : la couverture n'est plus utile", "Fire already out: the blanket is no longer needed", "انطفأت النار: لم تعد البطانية ضرورية", "FIRE_ALREADY_OUT");
            Add("Des collègues manquent : signalez-les aux pompiers, ne retournez pas les chercher", "Colleagues are missing: report them to the fire brigade, do not go back for them", "زملاء مفقودون: أبلغ رجال الإطفاء ولا تعد للبحث عنهم", "HEADCOUNT_MISSING", "HEADCOUNT_REPORTED");
            Add("Éloignez vos collègues du feu : parlez-leur pour qu'ils sortent", "Get your colleagues away from the fire: talk to them so they leave", "أبعد زملاءك عن النار: كلمهم ليخرجوا", "NPC_BURNED", "NPC_CASUALTY");
            Add("Avant de sortir, parlez à chaque collègue qui attend", "Before you leave, talk to every colleague who waits", "قبل الخروج كلم كل زميل ينتظر", "NPC_NOT_TOLD");
            Add("Électrodes du défibrillateur : suivez les dessins, une de chaque côté", "Defibrillator pads: follow the drawings, one on each side", "لاصقات الجهاز: اتبع الرسوم، واحدة في كل جهة", "FA_AED_PADS_SWAPPED", "FA_AED_PAD_MISPLACED");
            Add("Personne ne touche la victime pendant le choc", "Nobody touches the victim during the shock", "لا أحد يلمس المصاب أثناء الصدمة", "FA_AED_TOUCHING");
            Add("Au téléphone, donnez tout : lieu, quoi, nombre, état, gestes, numéro", "On the phone, say it all: place, what, how many, state, actions, number", "في الهاتف أعط كل شيء: المكان والحدث والعدد والحالة والرقم", "FA_CALL_DONE");
            Add("Transmission complète : mécanisme, lésions, signes, traitement", "Complete hand-over: mechanism, injuries, signs, treatment", "تسليم كامل: الآلية والإصابات والعلامات والعلاج", "FA_HANDOVER");
            Add("Compressions : gardez un rythme de 100 à 120 par minute", "Compressions: keep a rate of 100 to 120 per minute", "الضغطات: حافظ على 100 إلى 120 في الدقيقة", "FA_CPR_CYCLE");
            Add("Ne percez jamais les cloques", "Never pop blisters", "لا تفقأ الفقاعات أبدا", "FA_ERR_BLISTERS");
            Add("Ne retirez pas un vêtement collé à la brûlure", "Do not remove clothing stuck to the burn", "لا تنزع الملابس الملتصقة بالحرق", "FA_ERR_CLOTHING");
            Add("Jamais de glace sur une brûlure : eau courante tempérée", "Never put ice on a burn: use cool running water", "لا ثلج على الحرق: ماء جار فاتر", "FA_ERR_ICE");
            Add("Ne donnez pas à boire à une victime mal consciente", "Give nothing to drink to a drowsy victim", "لا تعط الماء لمصاب غير واع تماما", "FA_ERR_DRINK", "FA_DRINK");
            Add("Gestes dans l'ordre : conscience, respiration, puis les soins", "Actions in order: response, breathing, then care", "الترتيب: الوعي ثم التنفس ثم العلاج", "FA_ORDER");
            Add("Victime qui ne respire pas : massage cardiaque, pas la position latérale", "Not breathing: chest compressions, not the recovery position", "لا يتنفس: ضغطات على الصدر وليس الوضعية الجانبية", "FA_WRONG_PLS");
        }

        public static bool Has(string code) => code != null && s_Tips.ContainsKey(code);

        /// <summary>The advice for a decision code in the current language, or null.</summary>
        public static string For(string code)
        {
            if (code == null || !s_Tips.TryGetValue(code, out var t)) return null;
            return UiKit.Pick(t[0], t[1], t[2]);
        }

        /// <summary>Identity of an advice (several codes share one): used to list it once.</summary>
        public static object Key(string code) => code != null && s_Tips.TryGetValue(code, out var t) ? t : null;
    }
}
