using Project.Core;
using Project.FS.Evaluation;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Project.Campaign
{
    /// <summary>
    /// Main menu (B8): safety / comfort warning first (training simulation, not a certificate; flashing
    /// limited to 3 Hz; take breaks), then campaign (F1 → F2 → F3 → FA), single levels, Guided vs Evaluation,
    /// language FR / EN / AR, comfort options, and Demo Mode with one "Show me" button per official task
    /// (FS-T1..FS-T4, ST1..ST4), each a 60-second segment. Built from code with the shared UI kit.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] string gameScene = "FireBuilding";
        [SerializeField] DemoSegmentDefinition[] segments;

        RectTransform _root, _page;
        TextMeshProUGUI _status;

        static void Strings()
        {
            Loc.Add("MM_TITLE", "INTERVENTION D'URGENCE", "EMERGENCY RESPONSE", "الاستجابة للطوارئ");
            Loc.Add("MM_SUB", "Incendie + Premiers secours", "Fire + First Aid", "الحريق + الإسعافات الأولية");
            Loc.Add("MM_WARN", "Simulation de formation : ne vaut pas certificat. Les protocoles doivent être validés par votre formateur.\nAlarmes et gyrophares limités à 3 Hz. En VR : téléportation et rotation par paliers par défaut ; faites des pauses, arrêtez en cas de malaise.",
                "Training simulation: not a certificate. Protocols must be validated by your instructor.\nAlarms and beacons are limited to 3 Hz. In VR: teleport + snap turn by default; take breaks, stop if you feel unwell.",
                "محاكاة تدريبية وليست شهادة. يجب أن يصادق المدرب على البروتوكولات. الأضواء الوامضة محدودة بـ3 هرتز. خذ فترات راحة.");
            Loc.Add("MM_OK", "J'ai compris", "I understand", "فهمت");
            Loc.Add("MM_CAMPAIGN", "Campagne complète", "Full campaign", "الحملة الكاملة");
            Loc.Add("MM_LEVELS", "Niveaux", "Levels", "المستويات");
            Loc.Add("MM_DEMO", "Mode Démo (professeur)", "Demo Mode (teacher)", "وضع العرض");
            Loc.Add("MM_SHOW", "Montre-moi", "Show me", "أرني");
            Loc.Add("MM_BACK", "Retour", "Back", "رجوع");
            Loc.Add("MM_QUIT", "Quitter", "Quit", "خروج");
            Loc.Add("MM_MODE", "Mode", "Mode", "الوضع");
            Loc.Add("MM_LANG", "Langue", "Language", "اللغة");
            Loc.Add("MM_COMFORT", "Confort VR", "VR comfort", "الراحة");
            Loc.Add("MM_PLATFORM", "Plateforme", "Platform", "المنصة");
        }

        void Start()
        {
            Strings();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var canvas = UiKit.Canvas("MainMenu", false, 50);
            canvas.transform.SetParent(transform, false);
            if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem));
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }
            _root = (RectTransform)canvas.transform;
            if (s_SkipWarning) { s_SkipWarning = false; Home(); }
            else Warning();
        }

        static bool s_SkipWarning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_SkipWarning = false; }

        void Clear()
        {
            if (_page != null) Destroy(_page.gameObject);
            _page = UiKit.Rect(_root, "Page", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var title = UiKit.Text(UiKit.Rect(_page, "Title", new Vector2(0.05f, 0.78f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero), "T", 64f, TextAlignmentOptions.Center, Color.white, true);
            title.text = Loc.T("MM_TITLE") + "\n<size=55%><color=#ffb347>" + Loc.T("MM_SUB") + "</color></size>";
            _status = UiKit.Text(UiKit.Rect(_page, "Status", new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.07f), Vector2.zero, Vector2.zero), "S", 22f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.75f));
            _status.text = Loc.T("MM_MODE") + " : " + GameSession.Mode + "   •   " + Loc.T("MM_LANG") + " : " + Loc.Current +
                           "   •   " + (ComfortSettings.Current.locomotion == LocomotionStyle.Teleport ? "Teleport" : "Smooth") + " / " + (ComfortSettings.Current.turn == TurnStyle.Snap ? "Snap" : "Smooth");
        }

        void Warning()
        {
            Clear();
            var box = UiKit.Box(_page, "Warn", new Vector2(0.18f, 0.25f), new Vector2(0.82f, 0.72f), Vector2.zero, Vector2.zero, UiKit.Panel);
            var t = UiKit.Text(box.transform, "T", 28f, TextAlignmentOptions.Center, Color.white);
            t.text = "<size=140%><color=#ffb347><b>!</b></color></size>\n" + Loc.T("MM_WARN");
            UiKit.Button(_page, "Ok", Loc.T("MM_OK"), new Vector2(0.4f, 0.12f), new Vector2(0.6f, 0.2f), Home, UiKit.Good);
        }

        void Home()
        {
            Clear();
            float y = 0.75f;
            void Row(string label, System.Action a, Color? c = null) { UiKit.Button(_page, label, label, new Vector2(0.35f, y - 0.065f), new Vector2(0.65f, y), a, c); y -= 0.08f; }
            Row(Loc.T("MM_CAMPAIGN"), () => { GameSession.CampaignActive = true; GameSession.CampaignIndex = 0; Play(GameSession.CampaignOrder[0]); }, UiKit.Good);
            Row(Loc.T("MM_LEVELS"), Levels);
            Row(Loc.T("MM_MODE") + " : " + (GameSession.Mode == TrainingMode.Guided ? "Guidé / Guided" : "Évaluation"), () =>
            {
                GameSession.Mode = GameSession.Mode == TrainingMode.Guided ? TrainingMode.Evaluation : TrainingMode.Guided;
                Home();
            });
            Row(Loc.T("MM_LANG") + " : FR / EN / " + ArabicShaper.Shape("ع"), () => { Loc.Current = (Lang)(((int)Loc.Current + 1) % 3); Home(); });
            Row(Loc.T("MM_COMFORT"), () =>
            {
                var c = ComfortSettings.Current;
                if (c.locomotion == LocomotionStyle.Teleport && c.turn == TurnStyle.Snap) c.turn = TurnStyle.Smooth;
                else if (c.locomotion == LocomotionStyle.Teleport) { c.locomotion = LocomotionStyle.Smooth; c.turn = TurnStyle.Snap; }
                else { c.locomotion = LocomotionStyle.Teleport; c.turn = TurnStyle.Snap; }
                Home();
            });
            Row(Loc.T("MM_PLATFORM") + " : " + PlatformLabel(), () =>
            {
                var c = Project.FS.XR.HeadsetDetector.MenuChoice;
                Project.FS.XR.HeadsetDetector.MenuChoice = c == null ? Project.FS.XR.StartupPlatform.Desktop
                    : c == Project.FS.XR.StartupPlatform.Desktop ? Project.FS.XR.StartupPlatform.VR : (Project.FS.XR.StartupPlatform?)null;
                // The rig (VR or flat menu camera) is chosen when the scene loads: reload so the choice shows at once.
                s_SkipWarning = true;
                SceneManager.LoadScene(gameObject.scene.buildIndex);
            });
            Row(Loc.T("MM_DEMO"), Demo, new Color(1f, 0.7f, 0.25f));
            Row(Loc.T("MM_QUIT"), Application.Quit, UiKit.PanelLight);
        }

        static string PlatformLabel()
        {
            var c = Project.FS.XR.HeadsetDetector.MenuChoice;
            if (c == Project.FS.XR.StartupPlatform.Desktop) return "PC (clavier/souris)";
            if (c == Project.FS.XR.StartupPlatform.VR) return "VR (casque)";
            if (Project.FS.XR.HeadsetDetector.HeadsetRunning()) return "Auto (casque détecté)";
            return Project.FS.XR.HeadsetDetector.DevSimulatorFlag ? "Auto (simulateur VR)" : "Auto (pas de casque)";
        }

        void Levels()
        {
            Clear();
            string[] ids = { "F1", "F2", "F3", "FA" };
            string[] names = { "F1  Feu de bureau / Office fire", "F2  Cuisine : huile + électricité", "F3  Évacuation enfumée / Smoke", "FA  Premiers secours / First aid" };
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                UiKit.Button(_page, id, names[i], new Vector2(0.3f, 0.6f - i * 0.1f), new Vector2(0.7f, 0.68f - i * 0.1f), () => { GameSession.CampaignActive = false; Play(id); });
            }
            UiKit.Button(_page, "Back", Loc.T("MM_BACK"), new Vector2(0.4f, 0.12f), new Vector2(0.6f, 0.19f), Home, UiKit.PanelLight);
        }

        void Demo()
        {
            Clear();
            if (segments == null) return;
            for (int i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (seg == null) continue;
                int col = i < 4 ? 0 : 1, row = i % 4;
                float x0 = col == 0 ? 0.08f : 0.52f;
                float y1 = 0.72f - row * 0.13f;
                var card = UiKit.Box(_page, seg.taskCode, new Vector2(x0, y1 - 0.11f), new Vector2(x0 + 0.4f, y1), Vector2.zero, Vector2.zero, UiKit.Panel);
                var t = UiKit.Text(card.transform, "T", 22f, TextAlignmentOptions.Left, Color.white);
                t.rectTransform.anchorMax = new Vector2(0.68f, 1f);
                t.text = "<b><color=#5cd>" + seg.taskCode + "</color></b>  " + seg.title;
                UiKit.Button(card.transform, "Show", "▶ " + Loc.T("MM_SHOW"), new Vector2(0.7f, 0.15f), new Vector2(0.97f, 0.85f), () =>
                {
                    GameSession.PendingDemoTask = seg.taskCode;
                    GameSession.CampaignActive = false;
                    Play(string.IsNullOrEmpty(seg.startStepId) ? "F1" : seg.startStepId);
                }, new Color(1f, 0.7f, 0.25f));
            }
            UiKit.Button(_page, "Back", Loc.T("MM_BACK"), new Vector2(0.4f, 0.1f), new Vector2(0.6f, 0.17f), Home, UiKit.PanelLight);
        }

        void Play(string scenario)
        {
            GameSession.PendingScenario = scenario;
            SceneManager.LoadScene(gameScene);
        }
    }
}
