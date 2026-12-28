using Project.Core;
using Project.Fire;
using Project.FirstAid;
using Project.FS.Environment;
using Project.FS.Evaluation;
using Project.FS.Scenario;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.Campaign
{
    /// <summary>
    /// Demo Mode (B8): runs the 60-second "Show me" segment of one official task. Shows the segment's beats
    /// on screen, opens that task's debug panel, and drives a short autopilot so the professor sees the
    /// feature even without playing (alarm for FS-T2, report for FS-T3, fire + smoke + tour for FS-T4,
    /// examination / gestures / call for ST1-ST4). The trainee can still take over at any time.
    /// </summary>
    public sealed class DemoDirector : MonoBehaviour
    {
        DemoSegmentDefinition _seg;
        float _t;
        int _beat = -1;
        TextMeshProUGUI _text;
        readonly bool[] _done = new bool[16];

        void Start()
        {
            string task = GameSession.PendingDemoTask;
            if (string.IsNullOrEmpty(task)) { enabled = false; return; }
            GameSession.PendingDemoTask = null;
            _seg = Resources.Load<DemoSegmentDefinition>("Demo/Demo_" + task);
            if (_seg == null) { enabled = false; return; }
            if (task == "FS-T3") GameSession.Mode = TrainingMode.Evaluation;
            var canvas = UiKit.Canvas("DemoOverlay", false, 40);
            canvas.transform.SetParent(transform, false);
            var box = UiKit.Box(UiKit.SafeRoot(canvas), "Beat", new Vector2(0.25f, 1f), new Vector2(0.75f, 1f), new Vector2(0f, -230f), new Vector2(0f, -140f), new Color(0.35f, 0.2f, 0.02f, 0.85f));
            _text = UiKit.Text(box.transform, "T", 24f, TextAlignmentOptions.Center, Color.white, true);
            foreach (var p in DebugPanel.All) p.Visible = p.TaskCode == task;
            DebrisSpot.DisarmAll(); // nobody there to clear a passage
            DecisionLog.Shared.Add("DEMO_START", task + " " + _seg.title, DecisionSeverity.Info, "Demo");
        }

        void Update()
        {
            if (_seg == null) return;
            _t += Time.deltaTime;
            int n = _seg.beats != null ? _seg.beats.Length : 0;
            int beat = n > 0 ? Mathf.Min(n - 1, (int)(_t / (_seg.durationSeconds / n))) : -1;
            if (beat != _beat && beat >= 0)
            {
                _beat = beat;
                _text.text = "<color=#ffb347>DEMO " + _seg.taskCode + " – " + Mathf.CeilToInt(_seg.durationSeconds - _t) + " s</color>\n" + _seg.beats[beat];
            }
            Autopilot(_seg.taskCode);
            if (_t > _seg.durationSeconds + 6f && Application.CanStreamedLevelBeLoaded("MainMenu")) SceneManager.LoadScene("MainMenu");
        }

        bool At(int i, float time)
        {
            if (_done[i] || _t < time) return false;
            _done[i] = true;
            return true;
        }

        void Autopilot(string task)
        {
            var dir = BuildingDirectory.Instance;
            var fa = FirstAidDirector.Instance;
            switch (task)
            {
                case "FS-T1":
                    if (At(0, 0.5f) && PlayerModeController.Instance != null) PlayerModeController.Instance.Warp(new Vector3(9.4f, 0f, 5.6f), -90f);
                    break;
                case "FS-T2":
                    if (At(0, 8f) && AlarmSystem.Instance != null) AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "demo");
                    break;
                case "FS-T3":
                    if (At(0, 50f) && ScenarioRunner.Instance != null) ScenarioRunner.Instance.Stop("Demo: end of the 60 s segment (report shown)");
                    break;
                case "FS-T4":
                    if (At(0, 2f))
                    {
                        var archive = GameObject.Find("Fire_F3_ArchiveShelf");
                        if (archive != null && FireSystem.Instance != null) FireSystem.Instance.IgniteFuel(archive.GetComponent<FuelObject>(), 0.6f);
                    }
                    Tour(dir, 1, 12f, "Spawn_Reception");
                    Tour(dir, 2, 24f, "Spawn_Office");
                    Tour(dir, 3, 36f, "Spawn_Corridor");
                    Tour(dir, 4, 48f, "Spawn_Outside");
                    break;
                case "ST2":
                    if (fa != null && fa.SmokeVictim != null)
                    {
                        if (At(0, 4f)) fa.SmokeVictim.Perform(FirstAidAction.CheckResponse);
                        if (At(1, 8f)) fa.SmokeVictim.Perform(FirstAidAction.CheckBreathing);
                    }
                    if (fa != null && fa.BurnVictim != null && At(2, 22f)) fa.BurnVictim.Perform(FirstAidAction.AssessBurn);
                    break;
                case "ST3":
                    if (fa != null && fa.SmokeVictim != null)
                    {
                        if (At(0, 3f)) fa.SmokeVictim.Perform(FirstAidAction.CheckResponse);
                        if (At(1, 5f)) fa.SmokeVictim.Perform(FirstAidAction.CheckBreathing);
                        if (At(2, 17f)) fa.SmokeVictim.Perform(FirstAidAction.RecoveryPosition);
                    }
                    if (fa != null && fa.BurnVictim != null && At(3, 24f)) fa.BurnVictim.Perform(FirstAidAction.CoolBurn);
                    break;
                case "ST4":
                    var call = EmergencyCall.Instance;
                    if (call != null && At(0, 3f))
                    {
                        call.Dial("198");
                        for (int i = 0; i < 6; i++) call.Give((EmergencyCall.Item)i);
                        call.HangUp();
                    }
                    break;
            }
        }

        void Tour(BuildingDirectory dir, int i, float time, string anchor)
        {
            if (!At(i, time) || dir == null || PlayerModeController.Instance == null) return;
            var a = dir.Anchor(anchor);
            if (a != null) PlayerModeController.Instance.Warp(a);
        }
    }
}
