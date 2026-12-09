using Project.AI;
using Project.Core;
using Project.FS.Environment;
using Project.FS.Scenario;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>
    /// Fire → First Aid link (B8). When the FA level starts (after the evacuation), the fire brigade has
    /// brought two victims out to the first-aid point: one with a forearm burn + mild smoke inhalation
    /// (conscious), one unconscious from smoke who will deteriorate without the recovery position (then
    /// cardiac arrest → CPR + AED). Everybody else waits at the assembly point. Also used by the fire
    /// levels: a colleague whose clothes catch fire in F2 can be smothered with the blanket.
    /// </summary>
    public sealed class FirstAidDirector : MonoBehaviour
    {
        [SerializeField] string burnVictim = "NPC_Mehdi";
        [SerializeField] string smokeVictim = "NPC_Ines";

        public Victim BurnVictim { get; private set; }
        public Victim SmokeVictim { get; private set; }
        public static FirstAidDirector Instance { get; private set; }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            var r = ScenarioRunner.Instance;
            if (r == null) return;
            r.Started += OnScenario;
            if (r.Current != null) OnScenario(r.Current);
        }

        void OnScenario(ScenarioDefinition def)
        {
            if (def == null || def.id != "FA") return;
            var dir = BuildingDirectory.Instance;
            var station = dir != null ? dir.Anchor("FirstAid_Station") : null;
            Vector3 basePos = station != null ? station.position : new Vector3(8f, 0f, -14f);
            int slot = 0;
            foreach (var a in EvacuationRegistry.All)
            {
                if (a.name == burnVictim) BurnVictim = MakeVictim(a, basePos + new Vector3(-1.2f, 0f, 0f), 90f, v => v.SetBurnVictim(4.5f, 2, false));
                else if (a.name == smokeVictim) SmokeVictim = MakeVictim(a, basePos + new Vector3(1.4f, 0f, 0.4f), 0f, v => v.SetSmokeVictim(0.7f));
                else if (AssemblyPoint.Instance != null)
                {
                    Vector3 p = AssemblyPoint.Instance.Slot(slot++);
                    a.TeleportTo(p, Random.Range(0f, 360f));
                    a.ForceAtAssembly();
                }
            }
            DecisionLog.Shared.Add("FA_SCENE", "2 victims at the first-aid point", DecisionSeverity.Info, "FirstAid");
        }

        static Victim MakeVictim(NpcAgent npc, Vector3 pos, float yaw, System.Action<Victim> setup)
        {
            npc.TeleportTo(pos, yaw);
            npc.SetVictim(true);
            var talk = npc.GetComponent<NpcInteraction>();
            if (talk != null) talk.enabled = false;
            var go = new GameObject("FirstAid");
            go.transform.SetParent(npc.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.layer = LayerMask.NameToLayer("Interactable");
            var box = go.AddComponent<BoxCollider>();
            float s = Mathf.Max(0.01f, npc.transform.lossyScale.y);
            box.size = new Vector3(0.8f, 0.6f, 1.9f) / s;
            box.center = new Vector3(0f, 0.3f, 0f) / s;
            // Lying on the ground: the colleague's upright capsule and the victim box are not the body; VR hands and the VR body
            // reach in to kneel beside the chest.
            if (npc.GetComponent<PassThroughVolume>() == null) npc.gameObject.AddComponent<PassThroughVolume>();
            var v = go.AddComponent<Victim>();
            v.displayName = npc.DisplayName;
            setup(v);
            var vi = go.AddComponent<VictimInteraction>();
            vi.SetLabel(npc.DisplayName, "Q: choose the action  •  E / trigger: do it  •  1-9: direct action  •  Space: compressions");
            // VR: the victim is made after the rig prepared the level, so it gets its hand gestures here.
            if (PlayerLocator.IsVR) go.AddComponent<VictimVRGestures>();
            return v;
        }
    }
}
