using System.Collections.Generic;
using Project.Fire;
using Project.FS.Scenario;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Scenarios > Build Library (FS-T2): F1 office fire, F2 kitchen oil + electrical fire,
    /// F3 smoke-logged evacuation. FR / EN / AR texts, ordered steps, fire timeline, blocked exits.
    /// (FA, the first-aid level, is added by the First Aid builder in B8.)
    /// </summary>
    public static class ScenarioLibraryBuilder
    {
        public const string Dir = "Assets/_Project/Data/Scenarios";

        static StepDefinition Step(string id, int order, StepCondition c, string target, int ip, string en, string fr, string ar,
            string ien, string ifr, string iar, string highlight = null, float expected = 45f, int points = 10, bool optional = false, float fp = 0f) =>
            new StepDefinition
            {
                id = id, order = order, condition = c, target = target, intParam = ip, floatParam = fp, titleEN = en, titleFR = fr, titleAR = ar,
                instructionEN = ien, instructionFR = ifr, instructionAR = iar, highlight = highlight, expectedSeconds = expected, points = points, optional = optional
            };

        static ScenarioDefinition Make(string id)
        {
            EditorKit.EnsureFolder(Dir);
            string path = Dir + "/Scenario_" + id + ".asset";
            var d = AssetDatabase.LoadAssetAtPath<ScenarioDefinition>(path);
            if (d == null) { d = ScriptableObject.CreateInstance<ScenarioDefinition>(); AssetDatabase.CreateAsset(d, path); }
            d.id = id;
            return d;
        }

        static StepDefinition[] Evacuate(int start) => new[]
        {
            Step("EVAC1", start, StepCondition.PlayerOutside, null, -1, "Leave by the nearest safe exit", "Sortir par l'issue sûre la plus proche", "اخرج من أقرب مخرج آمن",
                "Follow the green exit signs. Never use the lift. Close doors behind you.", "Suivre les panneaux verts. Jamais l'ascenseur. Refermer les portes derrière soi.",
                "اتبع اللافتات الخضراء. لا تستعمل المصعد. أغلق الأبواب خلفك.", "EXIT", 60f, 15),
            Step("EVAC2", start + 1, StepCondition.PlayerAtAssembly, null, -1, "Go to the assembly point", "Rejoindre le point de rassemblement", "توجه إلى نقطة التجمع",
                "South car park, green sign. Do not go back inside.", "Parking Sud, panneau vert. Ne pas retourner à l'intérieur.", "موقف السيارات الجنوبي. لا تعد إلى الداخل.",
                "AssemblyPoint", 40f, 10),
            Step("EVAC3", start + 2, StepCondition.HeadcountComplete, null, -1, "Headcount: everyone is out", "Appel : tout le monde est sorti", "التعداد: الجميع في الخارج",
                "Check that every colleague reached the assembly point; report anyone missing to the fire brigade.", "Vérifier que chaque collègue est au point de rassemblement ; signaler les absents aux pompiers.",
                "تأكد أن كل زميل وصل إلى نقطة التجمع وأبلغ الحماية المدنية عن أي مفقود.", "AssemblyPoint", 90f, 15),
        };

        [MenuItem("Tools/Scenarios/Build Library", priority = 30)]
        public static List<ScenarioDefinition> Build()
        {
            var list = new List<ScenarioDefinition>();

            // ---------------- F1: office waste-bin fire (class A) ----------------
            var f1 = Make("F1");
            f1.titleEN = "Office fire"; f1.titleFR = "Feu de bureau"; f1.titleAR = "حريق في المكتب";
            f1.briefingEN = "A waste-paper bin catches fire in the open office. Raise the alarm, tackle the small fire with the right extinguisher if it is safe, make sure your colleagues get out, and gather at the assembly point.";
            f1.briefingFR = "Une corbeille à papier prend feu dans l'open space. Donnez l'alarme, attaquez le petit feu avec le bon extincteur si c'est sans danger, faites évacuer vos collègues et rejoignez le point de rassemblement.";
            f1.briefingAR = "اشتعلت النار في سلة المهملات في المكتب. أطلق الإنذار، أطفئ الحريق الصغير بالمطفأة المناسبة إن كان ذلك آمنا، ساعد زملاءك على الخروج وتوجه إلى نقطة التجمع.";
            f1.spawnAnchor = "Spawn_Office";
            f1.fires = new[] { new FireSetup { fuel = "Fire_F1_WasteBin", delay = 2f, intensity = 0.35f } };
            f1.blockedExits = new string[0];
            f1.detectorDelay = 30f;
            f1.timeLimit = 420f;
            f1.criticalClasses = new FireClass[0];
            var s1 = new List<StepDefinition>
            {
                Step("F1-1", 1, StepCondition.AlarmRaised, null, -1, "Raise the alarm", "Donner l'alarme", "أطلق الإنذار",
                    "Shout \"FIRE!\" and break the glass of the nearest manual call point.", "Crier « AU FEU ! » et briser la vitre du déclencheur manuel le plus proche.", "اصرخ «حريق!» واكسر زجاج زر الإنذار الأقرب.", "CallPoint", 30f, 15),
                Step("F1-2", 2, StepCondition.ExtinguisherTaken, null, -1, "Take a suitable extinguisher", "Prendre un extincteur adapté", "خذ مطفأة مناسبة",
                    "Paper = class A: water or foam (powder works). CO2 is weak on paper.", "Papier = classe A : eau ou mousse (la poudre convient). Le CO2 est peu efficace.", "الورق = فئة أ: ماء أو رغوة.", "EXT_Water", 30f, 10),
                Step("F1-3", 3, StepCondition.FuelOut, "Fire_F1_WasteBin", -1, "Put out the bin fire (PASS)", "Éteindre la corbeille (PASS)", "أطفئ حريق السلة",
                    "Pull the pin, Aim at the base, Squeeze, Sweep. Stay 2 m away, keep your exit behind you.", "Goupille, viser la base, presser, balayer. Rester à 2 m, sortie dans le dos.", "اسحب، صوّب نحو القاعدة، اضغط، حرّك. ابق على بعد مترين.", "Fire_F1_WasteBin", 40f, 20),
                Step("F1-4", 4, StepCondition.ColleaguesInstructed, null, 1, "Tell your colleagues to evacuate", "Faire évacuer les collègues", "اطلب من زملائك الإخلاء",
                    "Some colleagues wait or freeze: talk to them (use) so they follow you out.", "Certains attendent ou sont paralysés : parlez-leur (utiliser) pour qu'ils vous suivent.", "بعض الزملاء ينتظرون: كلمهم ليتبعوك.", "NPC", 60f, 10),
            };
            s1.AddRange(Evacuate(5));
            f1.steps = s1.ToArray();
            EditorUtility.SetDirty(f1);
            list.Add(f1);

            // ---------------- F2: kitchen oil pan (class F, gas) + microwave (electrical) ----------------
            var f2 = Make("F2");
            f2.titleEN = "Kitchen fire: oil and electrical"; f2.titleFR = "Feu en cuisine : huile et électricité"; f2.titleAR = "حريق المطبخ: زيت وكهرباء";
            f2.briefingEN = "A pan of oil ignites on the gas hob, then the microwave starts burning. Never use water on oil or live electrics: isolate the gas, smother the pan with the fire blanket, cut the power, then use CO2.";
            f2.briefingFR = "Une poêle d'huile s'enflamme sur la gazinière, puis le micro-ondes prend feu. Jamais d'eau sur l'huile ni sur l'électricité : couper le gaz, étouffer la poêle avec la couverture, couper le courant, puis le CO2.";
            f2.briefingAR = "اشتعلت مقلاة زيت على موقد الغاز ثم اشتعل الميكروويف. لا ماء على الزيت أو الكهرباء: أغلق الغاز، غطّ المقلاة بالبطانية، اقطع الكهرباء ثم استعمل ثاني أكسيد الكربون.";
            f2.spawnAnchor = "Spawn_Kitchen";
            f2.fires = new[]
            {
                new FireSetup { fuel = "Fire_F2_FryingPan", delay = 2f, intensity = 0.45f },
                new FireSetup { fuel = "Fire_F2_Microwave", delay = 30f, intensity = 0.3f },
            };
            f2.detectorDelay = 30f;
            f2.timeLimit = 480f;
            f2.criticalClasses = new[] { FireClass.F_Kitchen, FireClass.C_Electrical };
            var s2 = new List<StepDefinition>
            {
                Step("F2-1", 1, StepCondition.AlarmRaised, null, -1, "Raise the alarm", "Donner l'alarme", "أطلق الإنذار",
                    "Call point by the east exit, or shout so a colleague does it.", "Déclencheur près de la sortie Est, ou crier pour qu'un collègue le fasse.", "زر الإنذار قرب المخرج الشرقي.", "CallPoint", 30f, 10),
                Step("F2-2", 2, StepCondition.GasIsolated, null, 0, "Isolate the gas", "Couper le gaz", "أغلق الغاز",
                    "Yellow pipe, red lever: turn it across the pipe.", "Tuyau jaune, levier rouge : le mettre en travers du tuyau.", "الأنبوب الأصفر، الذراع الأحمر: اجعله عرضيا.", "GasValve", 25f, 15),
                Step("F2-3", 3, StepCondition.BlanketApplied, null, -1, "Smother the pan with the fire blanket", "Étouffer la poêle avec la couverture", "غطّ المقلاة ببطانية الحريق",
                    "Pull both tabs, protect your hands behind it, lay it over the pan. NEVER water.", "Tirer les deux languettes, se protéger les mains, poser sur la poêle. JAMAIS d'eau.", "اسحب الشريطين، احم يديك، ضعها فوق المقلاة. لا ماء أبدا.", "FireBlanket", 40f, 20),
                Step("F2-4", 4, StepCondition.FuelOut, "Fire_F2_FryingPan", -1, "Pan fire out (leave the blanket on)", "Feu de poêle éteint (laisser la couverture)", "انطفأ حريق المقلاة",
                    "Leave the blanket in place: lifting it too early re-ignites the oil.", "Laisser la couverture : la retirer trop tôt rallume l'huile.", "اترك البطانية في مكانها.", "Fire_F2_FryingPan", 30f, 10),
                Step("F2-5", 5, StepCondition.PowerCut, null, 2, "Cut the power (electrical room)", "Couper le courant (local électrique)", "اقطع الكهرباء",
                    "Main isolator on the distribution board in the electrical room: turn to 0.", "Coupure générale sur le tableau du local électrique : position 0.", "القاطع الرئيسي في غرفة الكهرباء.", "MainIsolator", 50f, 15),
                Step("F2-6", 6, StepCondition.ExtinguisherTaken, "CO2", -1, "Take the CO2 extinguisher", "Prendre l'extincteur CO2", "خذ مطفأة ثاني أكسيد الكربون",
                    "Black band, horn nozzle: for electrical fires. Hold the handle, never the horn.", "Bande noire, diffuseur : feux électriques. Tenir la poignée, jamais le diffuseur.", "الحزام الأسود: للكهرباء.", "EXT_CO2", 40f, 10),
                Step("F2-7", 7, StepCondition.FuelOut, "Fire_F2_Microwave", -1, "Put out the microwave fire", "Éteindre le micro-ondes", "أطفئ الميكروويف",
                    "Short bursts at the base, sweep. Watch for re-ignition.", "Jets courts à la base, balayer. Surveiller la reprise.", "دفعات قصيرة نحو القاعدة.", "Fire_F2_Microwave", 40f, 15),
            };
            s2.AddRange(Evacuate(8));
            f2.steps = s2.ToArray();
            EditorUtility.SetDirty(f2);
            list.Add(f2);

            // ---------------- F3: smoke-logged evacuation (archive fire behind a closed door) ----------------
            var f3 = Make("F3");
            f3.titleEN = "Smoke evacuation"; f3.titleFR = "Évacuation enfumée"; f3.titleAR = "إخلاء في الدخان";
            f3.briefingEN = "A fire has started in the archive behind a closed door and smoke is spreading into the corridor. The main entrance is out of use. Do not fight this fire: check doors before opening, stay low under the smoke, take your colleagues out through another exit.";
            f3.briefingFR = "Un feu s'est déclaré dans les archives derrière une porte fermée, la fumée envahit le couloir. L'entrée principale est inutilisable. Ne pas attaquer ce feu : tâter les portes, rester bas sous la fumée, faire sortir les collègues par une autre issue.";
            f3.briefingAR = "اندلع حريق في الأرشيف خلف باب مغلق والدخان ينتشر في الممر. المدخل الرئيسي غير صالح. لا تكافح هذا الحريق: تحسس الأبواب، ابق منخفضا تحت الدخان، أخرج زملاءك من مخرج آخر.";
            f3.spawnAnchor = "Spawn_Corridor";
            f3.fires = new[] { new FireSetup { fuel = "Fire_F3_ArchiveShelf", delay = 0f, intensity = 0.6f } };
            f3.blockedExits = new[] { "EXIT_MAIN" };
            f3.sprinklers = false;
            f3.detectorDelay = 45f;
            f3.timeLimit = 360f;
            var s3 = new List<StepDefinition>
            {
                Step("F3-1", 1, StepCondition.AlarmRaised, null, -1, "Raise the alarm", "Donner l'alarme", "أطلق الإنذار",
                    "Nearest call point: stair door or east exit.", "Déclencheur le plus proche : porte d'escalier ou sortie Est.", "أقرب زر إنذار: باب الدرج أو المخرج الشرقي.", "CallPoint", 30f, 10),
                Step("F3-2", 2, StepCondition.DoorChecked, "Door_Archive", -1, "Check the archive door (back of the hand)", "Tâter la porte des archives (dos de la main)", "تحسس باب الأرشيف بظهر اليد",
                    "Hold the back of your hand near the door and the handle. Hot = do NOT open.", "Approcher le dos de la main de la porte et de la poignée. Chaude = NE PAS ouvrir.", "قرّب ظهر يدك من الباب والمقبض. ساخن = لا تفتح.", "Door_Archive", 30f, 15),
                Step("F3-3", 3, StepCondition.DoorKeptClosed, "Door_Archive", -1, "Keep the fire door closed", "Garder la porte coupe-feu fermée", "أبق باب الحريق مغلقا",
                    "A closed door holds fire and smoke back for 30 minutes or more.", "Une porte fermée retient le feu et la fumée 30 minutes ou plus.", "الباب المغلق يحجز النار والدخان.", "Door_Archive", 5f, 10),
                Step("F3-4", 4, StepCondition.ColleaguesInstructed, null, 2, "Get the colleagues who wait / freeze to follow you", "Faire suivre les collègues qui attendent / sont paralysés", "اجعل الزملاء المترددين يتبعونك",
                    "Talk to them clearly: \"Fire! Follow me, stay low!\"", "Leur parler clairement : « Au feu ! Suivez-moi, restez bas ! »", "«حريق! اتبعوني وابقوا منخفضين!»", "NPC", 60f, 15),
            };
            s3.AddRange(Evacuate(5));
            f3.steps = s3.ToArray();
            EditorUtility.SetDirty(f3);
            list.Add(f3);

            AssetDatabase.SaveAssets();
            Debug.Log("[Scenarios] Library: F1, F2, F3 in " + Dir);
            return list;
        }

        public static ScenarioDefinition[] All()
        {
            var l = new List<ScenarioDefinition>();
            foreach (var g in AssetDatabase.FindAssets("t:ScenarioDefinition", new[] { Dir }))
                l.Add(AssetDatabase.LoadAssetAtPath<ScenarioDefinition>(AssetDatabase.GUIDToAssetPath(g)));
            l.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            return l.ToArray();
        }
    }
}
