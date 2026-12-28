using System.Collections.Generic;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.XR;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Build Fire Building (FS-T4). One-storey office building (30 × 16 m) used by every fire
    /// scenario: reception with lift, open-plan office, kitchen/break room, electrical room (TGBT),
    /// archive, meeting room, toilets, copy room, protected stairwell, main E–W escape corridor, three
    /// final exits and an outside assembly area with car park. Poly Haven PBR surfaces, Kenney /
    /// Quaternius / Poly Haven props auto-scaled and dropped, B3 equipment placed to code (extinguisher
    /// every ≤ 15 m of travel, call point at every exit, signage along the route), fire rooms + doors
    /// coupled to the simulation, NavMesh (doors excluded, carving fire obstacles), mixed lighting with
    /// reflection probes, ACES post, and 4 capture viewpoints per room.
    /// </summary>
    public static class BuildingBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/FireBuilding.unity";
        const float H = 2.8f;       // ceiling height
        const float WallT = 0.14f;  // interior partitions
        const float ExtT = 0.3f;    // exterior walls
        const float W = 30f, D = 16f;

        static Material _plaster, _plasterWarm, _facade, _facadeBase, _terrazzo, _tiles, _concreteFloor, _kitchenFloor, _asphalt, _pavement, _skirting,
            _glass, _frame, _wood, _screen, _rubber, _paperMat, _whiteboard, _grass, _roof, _lampMat;

        static Transform s_Root, s_Env, s_Props, s_Equip, s_Systems, s_Anchors, s_Outside;
        static readonly List<Transform> s_AnchorList = new List<Transform>();
        static readonly List<EmergencyExit> s_Exits = new List<EmergencyExit>();
        static readonly List<FireRoom> s_Rooms = new List<FireRoom>();
        static readonly List<ReflectionProbe> s_Probes = new List<ReflectionProbe>();
        static readonly Dictionary<int, List<Light>> s_CircuitLights = new Dictionary<int, List<Light>>();
        static readonly Dictionary<int, List<Renderer>> s_CircuitLamps = new Dictionary<int, List<Renderer>>();
        static readonly List<Light> s_Emergency = new List<Light>();

        // rooms
        static FireRoom rReception, rOffice, rKitchen, rCorridor, rMeeting, rElectrical, rArchive, rWC, rStair, rCopy;

        [MenuItem("Tools/Build Fire Building", priority = 5)]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Reset();
            Materials();
            s_Root = new GameObject("FireBuilding").transform;
            s_Env = Child(s_Root, "Architecture");
            s_Props = Child(s_Root, "Furniture");
            s_Equip = Child(s_Root, "SafetyEquipment");
            s_Systems = Child(s_Root, "Systems");
            s_Anchors = Child(s_Root, "Anchors");
            s_Outside = new GameObject("Outside").transform;
            FacilityKit.ResetCollections();

            Rooms();
            Shell();
            InteriorWalls();
            Physics.SyncTransforms();
            var doors = Doors();
            Ceilings();
            Physics.SyncTransforms();
            FurnishReception();
            FurnishOffice();
            FurnishKitchen();
            FurnishMeeting();
            FurnishElectrical();
            FurnishArchive();
            FurnishWC();
            FurnishCopyRoom();
            Stairwell();
            Corridor();
            Outside();
            Safety();
            Systems(doors);
            Lighting();
            PropSupport.Settle(s_Root);
            NavMesh();
            Seats();
            Anchors();
            Npcs();
            Directory();
            TrainingSystems();
            FirstAidSystems();
            ObstacleBuilder.Place(s_Root);
            Player();
            CapturePoints();
            var seatFails = SeatValidator.ValidateChairs(true);
            if (seatFails.Count > 0) throw new System.Exception("[Seats] " + seatFails.Count + " wrong chair(s):\n" + string.Join("\n", seatFails));
            Debug.Log("[Seats] " + s_Seats.Count + " seat anchors valid.");

            EditorKit.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            SandboxSceneBuilder.AddToBuildSettings(ScenePath);
            RetireLegacyScenes();
            Debug.Log($"[Building] Saved {ScenePath}: {s_Rooms.Count} rooms, {s_Exits.Count} exits, {CountProps()} props, {s_Probes.Count} probes.");
        }

        static void Reset()
        {
            s_AnchorList.Clear(); s_Exits.Clear(); s_Rooms.Clear(); s_Probes.Clear(); s_Seats.Clear(); s_PendingSeats.Clear();
            s_CircuitLights.Clear(); s_CircuitLamps.Clear(); s_Emergency.Clear();
        }

        static Transform Child(Transform p, string n) { var t = new GameObject(n).transform; t.SetParent(p, false); return t; }

        static int CountProps() => s_Props.GetComponentsInChildren<MeshRenderer>().Length;

        // ================================================================== materials

        static Material Surf(string id, Color fallback)
        {
            var m = MaterialLibraryBuilder.Surface(id);
            return m != null ? m : EditorKit.Mat("Fallback_" + id, fallback, 0.3f);
        }

        static void Materials()
        {
            _plaster = Surf("plastered_wall", new Color(0.88f, 0.87f, 0.84f));
            _plasterWarm = Surf("beige_wall_001", new Color(0.86f, 0.82f, 0.74f));
            _facade = Surf("beige_wall_001", new Color(0.86f, 0.82f, 0.74f));
            _facadeBase = Surf("rectangular_facade_tiles", new Color(0.5f, 0.5f, 0.5f));
            _terrazzo = Surf("terrazzo_tiles", new Color(0.8f, 0.78f, 0.75f));
            _tiles = Surf("interior_tiles", new Color(0.75f, 0.75f, 0.75f));
            _concreteFloor = Surf("concrete_floor_02", new Color(0.5f, 0.5f, 0.5f));
            _kitchenFloor = Surf("checkered_pavement_tiles", new Color(0.6f, 0.6f, 0.6f));
            _asphalt = Surf("asphalt_02", new Color(0.25f, 0.25f, 0.25f));
            _pavement = Surf("pavement_02", new Color(0.55f, 0.55f, 0.55f));
            _roof = Surf("concrete_tiles_02", new Color(0.5f, 0.5f, 0.5f));
            _skirting = EditorKit.Mat("Bld_Skirting", new Color(0.24f, 0.25f, 0.27f), 0.35f);
            _glass = EditorKit.Mat("Bld_WindowGlass", new Color(0.55f, 0.68f, 0.75f, 0.28f), 0.95f);
            MaterialLibraryBuilder.ApplyMode(_glass, MaterialLibraryBuilder.Mode.Glass);
            _frame = EditorKit.Mat("Bld_AluFrame", new Color(0.22f, 0.23f, 0.25f), 0.6f, 0.8f);
            _wood = EditorKit.Mat("Bld_OakVeneer", new Color(0.55f, 0.4f, 0.26f), 0.45f, 0f, Color.black);
            _screen = EditorKit.Mat("Bld_ScreenOn", new Color(0.05f, 0.07f, 0.1f), 0.9f, 0f, new Color(0.35f, 0.55f, 0.8f));
            _rubber = EditorKit.Mat("Ext_BlackRubber", new Color(0.015f, 0.015f, 0.015f), 0.2f);
            _paperMat = EditorKit.Mat("Bld_Paper", new Color(0.93f, 0.92f, 0.88f), 0.1f, 0f, Color.black);
            _whiteboard = EditorKit.Mat("Bld_Whiteboard", new Color(0.97f, 0.97f, 0.97f), 0.85f);
            _grass = EditorKit.Mat("Bld_Lawn", new Color(0.24f, 0.36f, 0.14f), 0.15f);
            _lampMat = EditorKit.Mat("Bld_EmergencyLamp", new Color(0.95f, 0.95f, 0.95f), 0.4f, 0f, new Color(0.4f, 0.4f, 0.4f));
        }

        // ================================================================== rooms (fire simulation volumes)

        static FireRoom Room(string name, float x0, float z0, float x1, float z1, bool escape = false, bool outside = false)
        {
            var go = new GameObject("Room_" + name);
            go.transform.SetParent(s_Root, false);
            go.transform.position = new Vector3((x0 + x1) * 0.5f, H * 0.5f, (z0 + z1) * 0.5f);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(x1 - x0, H, z1 - z0);
            var r = go.AddComponent<FireRoom>();
            r.roomName = name;
            r.isEscapeRoute = escape;
            r.isOutside = outside;
            go.layer = 2; // Ignore Raycast: triggers never block aiming or prop drops
            s_Rooms.Add(r);
            return r;
        }

        static void Rooms()
        {
            rReception = Room("Reception", 0f, 0f, 8f, 7f);
            rOffice = Room("Open office", 8f, 0f, 22f, 7f);
            rKitchen = Room("Kitchen", 22f, 0f, 30f, 7f);
            rCorridor = Room("Corridor", 0f, 7f, 30f, 9.4f, true);
            rMeeting = Room("Meeting room", 0f, 9.4f, 7f, D);
            rElectrical = Room("Electrical room", 7f, 9.4f, 11f, D);
            rArchive = Room("Archive", 11f, 9.4f, 17f, D);
            rWC = Room("Toilets", 17f, 9.4f, 21f, D);
            rStair = Room("Stairwell", 21f, 9.4f, 26f, D, true);
            rCopy = Room("Copy room", 26f, 9.4f, 30f, D);
        }

        // ================================================================== shell, floors, roof

        static void Shell()
        {
            // Floors per zone (different finishes), slab under everything.
            RoomKit.Slab(s_Env, "Slab", new Vector3(W * 0.5f, -0.16f, D * 0.5f), new Vector3(W + 0.6f, 0.3f, D + 0.6f), _concreteFloor, 2f);
            Floor("Floor_Reception", 0f, 0f, 8f, 7f, _terrazzo, 1.5f);
            Floor("Floor_Office", 8f, 0f, 22f, 7f, _tiles, 1.2f);
            Floor("Floor_Kitchen", 22f, 0f, 30f, 7f, _kitchenFloor, 1.6f);
            Floor("Floor_Corridor", 0f, 7f, 30f, 9.4f, _terrazzo, 1.5f);
            Floor("Floor_North", 0f, 9.4f, 21f, D, _tiles, 1.2f);
            Floor("Floor_Stair", 21f, 9.4f, 26f, D, _concreteFloor, 2f);
            Floor("Floor_Copy", 26f, 9.4f, 30f, D, _tiles, 1.2f);

            // Exterior walls with windows / door openings (measured from the start point).
            var southOpenings = new List<RoomKit.Opening>
            {
                RoomKit.Opening.Door(2f, 2.0f, 2.3f),                     // main entrance (double glass door)
                RoomKit.Opening.Window(4.8f, 2.4f, 0.9f, 1.6f),
                RoomKit.Opening.Window(9.0f, 2.4f, 0.9f, 1.6f), RoomKit.Opening.Window(12.2f, 2.4f, 0.9f, 1.6f),
                RoomKit.Opening.Window(15.4f, 2.4f, 0.9f, 1.6f), RoomKit.Opening.Window(18.6f, 2.4f, 0.9f, 1.6f),
            };
            ExteriorWall("Ext_South", new Vector3(0f, 0f, 0f), new Vector3(W, 0f, 0f), -Vector3.forward, southOpenings.ToArray());
            ExteriorWall("Ext_North", new Vector3(0f, 0f, D), new Vector3(W, 0f, D), Vector3.forward,
                RoomKit.Opening.Window(1.5f, 2.2f, 1.0f, 1.4f), RoomKit.Opening.Window(4.2f, 2.2f, 1.0f, 1.4f),
                RoomKit.Opening.Window(12.5f, 2.4f, 1.2f, 1.2f), RoomKit.Opening.Window(15.0f, 1.4f, 1.2f, 1.2f),
                RoomKit.Opening.Door(23f, 1.2f, 2.2f),                    // stairwell emergency exit
                RoomKit.Opening.Window(27.3f, 1.6f, 1.0f, 1.4f));
            ExteriorWall("Ext_West", new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, D), -Vector3.right,
                RoomKit.Opening.Window(2.0f, 3.0f, 0.9f, 1.6f), RoomKit.Opening.Window(10.5f, 3.0f, 1.0f, 1.4f));
            ExteriorWall("Ext_East", new Vector3(W, 0f, 0f), new Vector3(W, 0f, D), Vector3.right,
                RoomKit.Opening.Window(2.0f, 2.6f, 1.0f, 1.5f), RoomKit.Opening.Door(7.6f, 1.2f, 2.2f), // corridor emergency exit
                RoomKit.Opening.Window(11.5f, 2.2f, 1.0f, 1.4f));

            // Roof slab + parapet + façade base band.
            RoomKit.Slab(s_Env, "Roof", new Vector3(W * 0.5f, H + 0.45f, D * 0.5f), new Vector3(W + 0.6f, 0.3f, D + 0.6f), _roof, 2f);
            RoomKit.Slab(s_Env, "Parapet_S", new Vector3(W * 0.5f, H + 0.85f, -0.15f), new Vector3(W + 0.6f, 0.5f, 0.3f), _facade, 2f);
            RoomKit.Slab(s_Env, "Parapet_N", new Vector3(W * 0.5f, H + 0.85f, D + 0.15f), new Vector3(W + 0.6f, 0.5f, 0.3f), _facade, 2f);
            RoomKit.Slab(s_Env, "Parapet_W", new Vector3(-0.15f, H + 0.85f, D * 0.5f), new Vector3(0.3f, 0.5f, D), _facade, 2f);
            RoomKit.Slab(s_Env, "Parapet_E", new Vector3(W + 0.15f, H + 0.85f, D * 0.5f), new Vector3(0.3f, 0.5f, D), _facade, 2f);
            // Wall head between ceiling and roof (hidden services zone) closes the façade.
            RoomKit.Slab(s_Env, "Head_S", new Vector3(W * 0.5f, H + 0.15f, -0.15f), new Vector3(W + 0.6f, 0.3f, 0.3f), _facade, 2f);
            RoomKit.Slab(s_Env, "Head_N", new Vector3(W * 0.5f, H + 0.15f, D + 0.15f), new Vector3(W + 0.6f, 0.3f, 0.3f), _facade, 2f);
            RoomKit.Slab(s_Env, "Head_W", new Vector3(-0.15f, H + 0.15f, D * 0.5f), new Vector3(0.3f, 0.3f, D), _facade, 2f);
            RoomKit.Slab(s_Env, "Head_E", new Vector3(W + 0.15f, H + 0.15f, D * 0.5f), new Vector3(0.3f, 0.3f, D), _facade, 2f);
            // Entrance canopy.
            RoomKit.Slab(s_Env, "Canopy", new Vector3(3f, 2.75f, -1.1f), new Vector3(3.6f, 0.15f, 2.0f), _frame, 1f);
            TextKitSign(s_Env, "BuildingName", "MEDITECH SERVICES  •  " + ArabicShaper.Shape("ميديتك للخدمات"), new Vector3(3f, 3.15f, -0.32f), new Vector3(0f, 180f, 0f) * 0f, 0.22f, Color.white, 6f);
        }

        static void Floor(string name, float x0, float z0, float x1, float z1, Material m, float uv)
        {
            RoomKit.Slab(s_Env, name, new Vector3((x0 + x1) * 0.5f, 0.0f - 0.01f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.02f, z1 - z0), m, uv);
        }

        static void ExteriorWall(string name, Vector3 a, Vector3 b, Vector3 outward, params RoomKit.Opening[] openings)
        {
            // Exterior skin (façade) and interior skin (plaster) as two half-thickness layers.
            Vector3 off = outward * (ExtT * 0.25f);
            RoomKit.Wall(s_Env, name + "_Out", a + off + outward * 0f, b + off, H, ExtT * 0.5f, _facade, null, openings);
            RoomKit.Wall(s_Env, name + "_In", a - off, b - off, H, ExtT * 0.5f, _plaster, null, openings);
            // Plinth band outside.
            Vector3 dir = (b - a).normalized;
            bool alongX = Mathf.Abs(dir.x) > 0.5f;
            Plinth(s_Env, name, a, b, outward, _facadeBase, openings);
            // Windows: frame + glass + sill in each window opening.
            foreach (var o in openings)
            {
                if (o.bottom <= 0.01f) continue;
                Vector3 p0 = a + dir * (o.start + o.width * 0.5f) + Vector3.up * (o.bottom + o.height * 0.5f);
                Vector3 size = alongX ? new Vector3(o.width, o.height, 0.02f) : new Vector3(0.02f, o.height, o.width);
                var glass = RoomKit.Slab(s_Env, name + "_Glass", p0, size, _glass, 1f, true, false);
                glass.layer = LayerMask.NameToLayer("Environment");
                Vector3 frameSize = alongX ? new Vector3(o.width, 0.06f, ExtT) : new Vector3(ExtT, 0.06f, o.width);
                RoomKit.Slab(s_Env, name + "_FrameTop", p0 + Vector3.up * (o.height * 0.5f - 0.03f), frameSize, _frame, 1f, false);
                RoomKit.Slab(s_Env, name + "_Sill", p0 - Vector3.up * (o.height * 0.5f - 0.025f), alongX ? new Vector3(o.width + 0.1f, 0.05f, ExtT + 0.12f) : new Vector3(ExtT + 0.12f, 0.05f, o.width + 0.1f), _frame, 1f, false);
                int mullions = Mathf.Max(1, Mathf.RoundToInt(o.width / 1.2f));
                for (int i = 1; i < mullions; i++)
                {
                    Vector3 mp = a + dir * (o.start + o.width * i / mullions) + Vector3.up * (o.bottom + o.height * 0.5f);
                    RoomKit.Slab(s_Env, name + "_Mullion", mp, alongX ? new Vector3(0.05f, o.height, ExtT * 0.6f) : new Vector3(ExtT * 0.6f, o.height, 0.05f), _frame, 1f, false);
                }
                RoomKit.Slab(s_Env, name + "_Transom", p0 + Vector3.up * (o.height * 0.15f), alongX ? new Vector3(o.width, 0.04f, ExtT * 0.6f) : new Vector3(ExtT * 0.6f, 0.04f, o.width), _frame, 1f, false);
                // Blinds on office windows (half drawn) for interior depth.
                if (name == "Ext_South" && o.start > 8.5f && o.start < 20f)
                {
                    Vector3 bp = p0 - outward * (ExtT * 0.5f + 0.04f) + Vector3.up * (o.height * 0.3f);
                    RoomKit.Slab(s_Env, name + "_Blind", bp, alongX ? new Vector3(o.width - 0.1f, o.height * 0.38f, 0.01f) : new Vector3(0.01f, o.height * 0.38f, o.width - 0.1f),
                        EditorKit.Mat("Bld_Blind", new Color(0.85f, 0.84f, 0.8f), 0.25f), 1f, false, false);
                }
            }
        }

        /// <summary>
        /// Tiled band at the foot of the façade, broken at every doorway: in one piece it stood 50 cm high across the
        /// entrance and both emergency exits.
        /// </summary>
        static void Plinth(Transform parent, string name, Vector3 a, Vector3 b, Vector3 outward, Material mat, RoomKit.Opening[] openings)
        {
            Vector3 dir = (b - a).normalized;
            bool alongX = Mathf.Abs(dir.x) > 0.5f;
            void Piece(float x0, float x1)
            {
                if (x1 - x0 < 0.02f) return;
                Vector3 c = a + dir * ((x0 + x1) * 0.5f) + outward * (ExtT * 0.5f + 0.02f) + Vector3.up * 0.25f;
                RoomKit.Slab(parent, name + "_Plinth", c, alongX ? new Vector3(x1 - x0, 0.5f, 0.04f) : new Vector3(0.04f, 0.5f, x1 - x0), mat, 1f, false);
            }
            var doors = new List<RoomKit.Opening>();
            foreach (var o in openings) if (o.bottom <= 0.01f) doors.Add(o);
            doors.Sort((p, q) => p.start.CompareTo(q.start));
            float at = -0.3f;
            foreach (var d in doors) { Piece(at, d.start); at = d.start + d.width; }
            Piece(at, Vector3.Distance(a, b) + 0.3f);
        }

        /// <summary>The outside doorways, by wall: name, start and end of the wall, its outward side, the opening.</summary>
        public static readonly (string wall, Vector3 a, Vector3 b, Vector3 outward, RoomKit.Opening door)[] Doorways =
        {
            ("Ext_South", new Vector3(0f, 0f, 0f), new Vector3(W, 0f, 0f), -Vector3.forward, RoomKit.Opening.Door(2f, 2.0f, 2.3f)),
            ("Ext_North", new Vector3(0f, 0f, D), new Vector3(W, 0f, D), Vector3.forward, RoomKit.Opening.Door(23f, 1.2f, 2.2f)),
            ("Ext_East", new Vector3(W, 0f, 0f), new Vector3(W, 0f, D), Vector3.right, RoomKit.Opening.Door(7.6f, 1.2f, 2.2f)),
        };

        /// <summary>Saved building: cuts the façade band where it still runs across a doorway. Returns the walls corrected.</summary>
        public static int OpenPlinths(Transform building)
        {
            var env = building.Find("Architecture");
            int n = 0;
            foreach (var (wall, a, b, outward, door) in Doorways)
            {
                Vector3 mid = a + (b - a).normalized * (door.start + door.width * 0.5f);
                Renderer across = null;
                foreach (Transform t in env)
                {
                    if (t.name != wall + "_Plinth") continue;
                    var r = t.GetComponent<Renderer>();
                    if (r.bounds.SqrDistance(new Vector3(mid.x, r.bounds.center.y, mid.z)) < 0.1f) across = r;
                }
                if (across == null) continue;
                var mat = across.sharedMaterial;
                Object.DestroyImmediate(across.gameObject);
                Plinth(env, wall, a, b, outward, mat, new[] { door });
                n++;
            }
            return n;
        }

        // ================================================================== interior partitions

        static void InteriorWalls()
        {
            // Corridor south wall z=7 (doors: reception wide opening, office ×2, kitchen).
            Partition("Wall_Corridor_S", new Vector3(0f, 0f, 7f), new Vector3(W, 0f, 7f),
                new RoomKit.Opening(5f, 2.2f, 0f, 2.4f), RoomKit.Opening.Door(13.9f, 1.0f), RoomKit.Opening.Door(19.9f, 1.0f), RoomKit.Opening.Door(23.4f, 1.0f));
            // Corridor north wall z=9.4.
            Partition("Wall_Corridor_N", new Vector3(0f, 0f, 9.4f), new Vector3(W, 0f, 9.4f),
                RoomKit.Opening.Door(2.9f, 1.0f), RoomKit.Opening.Door(8.4f, 1.0f), RoomKit.Opening.Door(13.4f, 1.0f),
                RoomKit.Opening.Door(18.4f, 1.0f), RoomKit.Opening.Door(22.9f, 1.2f), RoomKit.Opening.Door(27.4f, 1.0f));
            // South rooms.
            Partition("Wall_Reception_Office", new Vector3(8f, 0f, 0f), new Vector3(8f, 0f, 7f), new RoomKit.Opening(1.2f, 4.2f, 1.0f, 1.3f));
            Partition("Wall_Office_Kitchen", new Vector3(22f, 0f, 0f), new Vector3(22f, 0f, 7f), RoomKit.Opening.Door(2.0f, 1.0f));
            // North rooms.
            foreach (float x in new[] { 7f, 11f, 17f, 21f, 26f })
                Partition("Wall_N_" + x, new Vector3(x, 0f, 9.4f), new Vector3(x, 0f, D));
            // Interior glazing between reception and office (borrowed light).
            var gp = new Vector3(8f, 1.65f, 1.2f + 2.1f);
            RoomKit.Slab(s_Env, "Glazing_Reception_Office", gp, new Vector3(0.02f, 1.3f, 4.2f), _glass, 1f, true, false);
            RoomKit.Slab(s_Env, "Glazing_Frame_Top", gp + Vector3.up * 0.66f, new Vector3(WallT, 0.04f, 4.2f), _frame, 1f, false);
            RoomKit.Slab(s_Env, "Glazing_Frame_Bot", gp - Vector3.up * 0.66f, new Vector3(WallT + 0.04f, 0.04f, 4.2f), _frame, 1f, false);
        }

        static void Partition(string name, Vector3 a, Vector3 b, params RoomKit.Opening[] openings)
        {
            RoomKit.Wall(s_Env, name, a, b, H, WallT, _plaster, null, openings);
            // Skirting both sides.
            Vector3 dir = (b - a).normalized;
            Vector3 n = new Vector3(-dir.z, 0f, dir.x);
            float cursor = 0f, len = Vector3.Distance(a, b);
            var list = new List<RoomKit.Opening>(openings);
            list.Sort((p, q) => p.start.CompareTo(q.start));
            foreach (var o in list)
            {
                if (o.bottom > 0.01f) continue;
                if (o.start > cursor + 0.05f)
                {
                    RoomKit.Skirting(s_Env, a + dir * cursor + n * WallT * 0.5f, a + dir * o.start + n * WallT * 0.5f, n, _skirting);
                    RoomKit.Skirting(s_Env, a + dir * cursor - n * WallT * 0.5f, a + dir * o.start - n * WallT * 0.5f, -n, _skirting);
                }
                cursor = o.start + o.width;
            }
            if (cursor < len - 0.05f)
            {
                RoomKit.Skirting(s_Env, a + dir * cursor + n * WallT * 0.5f, b + n * WallT * 0.5f, n, _skirting);
                RoomKit.Skirting(s_Env, a + dir * cursor - n * WallT * 0.5f, b - n * WallT * 0.5f, -n, _skirting);
            }
        }

        // ================================================================== doors

        struct DoorSet { public FireDoorLink officeA, officeB, kitchen, meeting, electrical, archive, wc, stair, copy, officeKitchen, stairExit, eastExit, mainEntrance; }

        static DoorSet Doors()
        {
            var d = new DoorSet();
            // Doors along z=7 (corridor south wall): hinge at the opening start, leaf closes along +X, opens into the room (yaw 0 -> leaf in wall plane).
            d.officeA = FacilityKit.Door(s_Env, "Door_Office_A", new Vector3(13.935f, 0f, 7f), 0f, 0.93f, rOffice, rCorridor, true);
            d.officeB = FacilityKit.Door(s_Env, "Door_Office_B", new Vector3(19.935f, 0f, 7f), 0f, 0.93f, rOffice, rCorridor, true, false, 2.1f, 70f);
            d.kitchen = FacilityKit.Door(s_Env, "Door_Kitchen", new Vector3(23.435f, 0f, 7f), 0f, 0.93f, rKitchen, rCorridor, true);
            d.meeting = FacilityKit.Door(s_Env, "Door_Meeting", new Vector3(2.935f, 0f, 9.4f), 0f, 0.93f, rMeeting, rCorridor, false, false, 2.1f, 0f, EditorKit.Mat("Door_LeafLight", new Color(0.86f, 0.84f, 0.8f), 0.45f, 0f, Color.black));
            d.electrical = FacilityKit.Door(s_Env, "Door_Electrical", new Vector3(8.435f, 0f, 9.4f), 0f, 0.93f, rElectrical, rCorridor, true);
            d.archive = FacilityKit.Door(s_Env, "Door_Archive", new Vector3(13.435f, 0f, 9.4f), 0f, 0.93f, rArchive, rCorridor, true);
            d.wc = FacilityKit.Door(s_Env, "Door_WC", new Vector3(18.435f, 0f, 9.4f), 0f, 0.93f, rWC, rCorridor, false);
            d.stair = FacilityKit.Door(s_Env, "Door_Stairwell", new Vector3(22.935f, 0f, 9.4f), 0f, 1.13f, rStair, rCorridor, true, true);
            d.copy = FacilityKit.Door(s_Env, "Door_Copy", new Vector3(27.435f, 0f, 9.4f), 0f, 0.93f, rCopy, rCorridor, false);
            d.officeKitchen = FacilityKit.Door(s_Env, "Door_Office_Kitchen", new Vector3(22f, 0f, 2.035f), -90f, 0.93f, rOffice, rKitchen, true);
            // Final exits (push bars, open outwards).
            d.stairExit = FacilityKit.Door(s_Env, "Door_Exit_North", new Vector3(23.05f, 0f, D), 0f, 1.13f, rStair, null, false, true);
            d.eastExit = FacilityKit.Door(s_Env, "Door_Exit_East", new Vector3(W, 0f, 7.65f), -90f, 1.13f, rCorridor, null, false, true);
            d.mainEntrance = GlassEntrance();
            return d;
        }

        /// <summary>Main entrance: double glass doors (two FireDoor leaves sharing one simulation link).</summary>
        static FireDoorLink GlassEntrance()
        {
            var link = FacilityKit.Door(s_Env, "Door_MainEntrance", new Vector3(2.05f, 0f, 0f), 0f, 0.95f, rReception, null, false, true, 2.25f, 0f, _glass);
            var second = FacilityKit.Door(s_Env, "Door_MainEntrance_R", new Vector3(3.95f, 0f, 0f), 180f, 0.95f, rReception, null, false, true, 2.25f, 0f, _glass);
            // The right leaf only animates; one simulation link per opening is enough.
            Object.DestroyImmediate(second);
            return link;
        }

        // ================================================================== ceilings & lights

        static void Ceilings()
        {
            Ceil("Ceil_Reception", 0.15f, 0.15f, 8f, 7f, 0, 3.0f);
            Ceil("Ceil_Office", 8f, 0.15f, 22f, 7f, 0, 2.8f);
            Ceil("Ceil_Kitchen", 22f, 0.15f, 29.85f, 7f, 2, 2.8f);
            Ceil("Ceil_Corridor", 0.15f, 7f, 29.85f, 9.4f, 0, 3.4f);
            Ceil("Ceil_Meeting", 0.15f, 9.4f, 7f, D - 0.15f, 0, 2.6f);
            Ceil("Ceil_Electrical", 7f, 9.4f, 11f, D - 0.15f, 3, 2.6f);
            Ceil("Ceil_Archive", 11f, 9.4f, 17f, D - 0.15f, 0, 3.0f);
            Ceil("Ceil_WC", 17f, 9.4f, 21f, D - 0.15f, 0, 2.6f);
            Ceil("Ceil_Copy", 26f, 9.4f, 29.85f, D - 0.15f, 1, 2.6f);
            // Stairwell: open to the roof, concrete soffit.
            RoomKit.Slab(s_Env, "Ceil_Stair", new Vector3(23.5f, H + 0.01f, (9.4f + D) * 0.5f), new Vector3(5f, 0.02f, D - 9.4f), _concreteFloor, 2f, true, false);
        }

        static void Ceil(string name, float x0, float z0, float x1, float z1, int circuit, float spacing)
        {
            var lights = RoomKit.Ceiling(s_Env, name, Rect.MinMaxRect(x0, z0, x1, z1), H, spacing, 1f);
            if (!s_CircuitLights.TryGetValue(circuit, out var l)) s_CircuitLights[circuit] = l = new List<Light>();
            if (!s_CircuitLamps.TryGetValue(circuit, out var r)) s_CircuitLamps[circuit] = r = new List<Renderer>();
            l.AddRange(lights);
            foreach (Transform t in s_Env) if (t.name == name + "_Panel") r.Add(t.GetComponent<Renderer>());
            // Emergency light (maintained bulkhead) per room.
            var e = new GameObject(name + "_EmergencyLight");
            e.transform.SetParent(s_Env, false);
            e.transform.position = new Vector3((x0 + x1) * 0.5f, H - 0.08f, z0 + 0.4f);
            EditorKit.Part("Box", PrimitiveType.Cube, e.transform, Vector3.zero, new Vector3(0.32f, 0.06f, 0.12f), _lampMat, null, false, false);
            var el = new GameObject("Light").AddComponent<Light>();
            el.transform.SetParent(e.transform, false);
            el.transform.localPosition = new Vector3(0f, -0.2f, 0.3f);
            el.type = LightType.Point; el.range = 7f; el.intensity = 1.1f; el.color = new Color(0.85f, 0.95f, 1f); el.enabled = false; el.shadows = LightShadows.None;
            s_Emergency.Add(el);
        }

        // ================================================================== furniture helpers

        static GameObject K(string id, Vector3 pos, float yaw, float size, bool byLength = false, bool drop = true, bool collider = true)
        {
            var go = RoomKit.Prop(s_Props, RoomKit.KenneyPath(id), pos, yaw, size, byLength, drop, collider);
            if (collider && (id.StartsWith("desk") || id.StartsWith("table"))) SeatBuilder.UseMeshColliders(go);
            return go;
        }

        /// <summary>
        /// Lateral offset (desk local X) of the middle of the widest free span under the desk on the sitter's side,
        /// from the desk triangles (legs, side panels and drawer units below the top occupy their X extent).
        /// </summary>
        static float KneeOffset(GameObject desk, Vector3 pos, Quaternion rot)
        {
            if (desk == null) return 0f;
            var b = RoomKit.Bounds(desk);
            float top = b.max.y, floor = b.min.y;
            var inv = Quaternion.Inverse(rot);
            const int Bins = 96; const float Half = 0.9f;
            var occupied = new bool[Bins];
            float xMin = float.MaxValue, xMax = float.MinValue;
            foreach (var mf in desk.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null) continue;
                var vs = m.vertices; var ts = m.triangles;
                var w = new Vector3[vs.Length];
                for (int k = 0; k < vs.Length; k++) { w[k] = inv * (mf.transform.TransformPoint(vs[k]) - pos); w[k].y += pos.y; xMin = Mathf.Min(xMin, w[k].x); xMax = Mathf.Max(xMax, w[k].x); }
                for (int t = 0; t < ts.Length; t += 3)
                {
                    Vector3 p0 = w[ts[t]], p1 = w[ts[t + 1]], p2 = w[ts[t + 2]];
                    float yLo = Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y)), yHi = Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y));
                    float zLo = Mathf.Min(p0.z, Mathf.Min(p1.z, p2.z)), zHi = Mathf.Max(p0.z, Mathf.Max(p1.z, p2.z));
                    // Only geometry in the leg zone (below the top slab, above the feet) on the sitter's half (local -Z).
                    if (yLo > top - 0.14f || yHi < floor + 0.2f || zLo > -0.03f) continue;
                    float x0 = Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x)), x1 = Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x));
                    int a0 = Mathf.Clamp(Mathf.FloorToInt((x0 + Half) / (2f * Half) * Bins), 0, Bins - 1), a1 = Mathf.Clamp(Mathf.FloorToInt((x1 + Half) / (2f * Half) * Bins), 0, Bins - 1);
                    for (int k = a0; k <= a1; k++) occupied[k] = true;
                }
            }
            float binW = 2f * Half / Bins, bestLen = 0f, bestMid = 0f;
            int start = -1;
            for (int k = 0; k <= Bins; k++)
            {
                float x = -Half + (k + 0.5f) * binW;
                bool free = k < Bins && !occupied[k] && x > xMin && x < xMax;
                if (free && start < 0) start = k;
                if (!free && start >= 0)
                {
                    float len = (k - start) * binW;
                    if (len > bestLen) { bestLen = len; bestMid = -Half + (start + k) * 0.5f * binW; }
                    start = -1;
                }
            }
            Debug.Log("[Seats] desk at " + pos.ToString("F1") + ": knee space " + bestLen.ToString("0.00") + " m, sitter offset " + bestMid.ToString("0.00"));
            return bestLen >= 0.45f ? bestMid : 0f;
        }

        static readonly List<SeatAnchor> s_Seats = new List<SeatAnchor>();

        /// <summary>A chair with its SeatAnchor (derived from the chair mesh), facing its desk / table when given.</summary>
        static GameObject Chair(string id, Vector3 pos, float yaw, float size, GameObject desk = null, GameObject keyboard = null)
        {
            var c = K(id, pos, yaw, size);
            if (c != null) s_PendingSeats.Add((c, desk, keyboard));
            return c;
        }

        static readonly List<(GameObject chair, GameObject desk, GameObject keyboard)> s_PendingSeats = new List<(GameObject, GameObject, GameObject)>();

        /// <summary>Seat anchors, once the NavMesh exists (stand points are checked against it).</summary>
        static void Seats()
        {
            int decorative = 0;
            foreach (var (chair, desk, keyboard) in s_PendingSeats)
            {
                var seat = SeatBuilder.Create(chair, desk != null ? desk.transform : null, keyboard != null ? keyboard.transform : null);
                if (seat != null) s_Seats.Add(seat); else decorative++;
            }
            Debug.Log("[Seats] " + s_Seats.Count + " seat anchors, " + decorative + " decorative chair(s) without one.");
            s_PendingSeats.Clear();
        }

        static GameObject PH(string id, Vector3 pos, float yaw, float size, bool byLength = false)
            => RoomKit.Prop(s_Props, RoomKit.PolyHavenPath(id), pos, yaw, size, byLength);

        static FuelObject Burnable(GameObject go, string fuel, float kg, FireRoom room, int circuit = -1, int gas = -1, params Vector3[] localPoints)
        {
            if (go == null) return null;
            var f = FireLabSceneBuilder.Fuel(go, fuel, kg, room, circuit, gas, localPoints);
            f.charRenderers = go.GetComponentsInChildren<Renderer>();
            // Carve the NavMesh while burning (NPCs route around fire).
            go.AddComponent<FireNavObstacle>();
            return f;
        }

        /// <summary>Workstation: desk, chair, monitor(s), keyboard, mouse, papers. Returns the desk.</summary>
        static GameObject Workstation(Vector3 pos, float yaw, FireRoom room, int idx)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var desk = K("desk", pos, yaw, 1.4f, true);
            Burnable(desk, "Wood", 25f, room);
            Physics.SyncTransforms();
            float top = desk != null ? RoomKit.Bounds(desk).max.y : 0.75f;
            // Sitter, chair, keyboard and screen are centred on the knee space (not on the desk centre).
            float knee = KneeOffset(desk, pos, rot);
            pos += rot * new Vector3(knee, 0f, 0f);
            Vector3 back = rot * new Vector3(0f, 0f, 0.18f);
            var screen = K("computerScreen", pos + back + Vector3.up * (top + 0.02f), yaw, 0.42f, false, false, false);
            if (screen != null) SetScreenOn(screen);
            var keyboard = K("computerKeyboard", pos + rot * new Vector3(0f, 0f, -0.12f) + Vector3.up * (top + 0.005f), yaw, 0.42f, true, false, false);
            K("computerMouse", pos + rot * new Vector3(0.3f, 0f, -0.12f) + Vector3.up * (top + 0.005f), yaw, 0.1f, true, false, false);
            if (idx % 3 == 0) K("laptop", pos + rot * new Vector3(-0.45f, 0f, 0f) + Vector3.up * (top + 0.005f), yaw - 20f, 0.33f, true, false, false);
            if (idx % 2 == 0) K("books", pos + rot * new Vector3(0.52f, 0f, 0.15f) + Vector3.up * (top + 0.005f), yaw, 0.28f, true, false, false);
            // Papers (fuel load) on the desk.
            var papers = EditorKit.Part("Papers", PrimitiveType.Cube, s_Props, pos + rot * new Vector3(-0.2f, 0f, -0.05f) + Vector3.up * (top + 0.012f), new Vector3(0.3f, 0.02f, 0.21f), _paperMat, new Vector3(0f, yaw + 8f, 0f));
            var chair = Chair("chairDesk", pos + rot * new Vector3(0f, 0f, -0.75f), yaw + 180f, 1.0f, desk, keyboard);
            Burnable(chair, "Upholstery", 8f, room);
            return desk;
        }

        static void SetScreenOn(GameObject screen)
        {
            // Replace the darkest material of the monitor with a lit screen (emissive desktop glow).
            foreach (var r in screen.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                int best = -1; float bestL = 9f;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].HasProperty("_BaseColor")) continue;
                    var c = mats[i].GetColor("_BaseColor");
                    float l = c.r + c.g + c.b;
                    if (l < bestL) { bestL = l; best = i; }
                }
                if (best >= 0 && mats.Length > 1) { mats[best] = _screen; r.sharedMaterials = mats; }
            }
        }

        static void WallItem(GameObject prefab, Vector3 pos, float yaw)
        {
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, s_Equip);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        }

        static void Whiteboard(Vector3 pos, float yaw, float width = 1.8f)
        {
            var go = new GameObject("Whiteboard");
            go.transform.SetParent(s_Props, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            EditorKit.Part("Board", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0.012f), new Vector3(width, 1.1f, 0.02f), _whiteboard);
            EditorKit.Part("Frame", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0.008f), new Vector3(width + 0.04f, 1.14f, 0.016f), _frame);
            EditorKit.Part("Tray", PrimitiveType.Cube, go.transform, new Vector3(0f, -0.57f, 0.05f), new Vector3(width * 0.9f, 0.025f, 0.06f), _frame);
            TextKit.Label(go.transform, "Notes", "PLAN D'ÉVACUATION – EXERCICE\n• Point de rassemblement : parking Sud\n• Serre-files : Sami, Leila\n• Ne pas utiliser l'ascenseur",
                new Vector3(-width * 0.05f, 0.1f, 0.024f), new Vector3(0f, 180f, 0f), 0.035f, new Color(0.1f, 0.25f, 0.6f), width * 0.85f, 0.8f, false, TMPro.TextAlignmentOptions.TopLeft);
        }

        static void Painting(Vector3 pos, float yaw, Color c)
        {
            var go = new GameObject("Artwork");
            go.transform.SetParent(s_Props, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            EditorKit.Part("Frame", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0.015f), new Vector3(0.9f, 0.65f, 0.03f), _frame);
            EditorKit.Part("Canvas", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0.032f), new Vector3(0.82f, 0.57f, 0.005f), EditorKit.Mat("Bld_Art_" + ColorUtility.ToHtmlStringRGB(c), c, 0.3f));
        }

        static void TextKitSign(Transform parent, string name, string text, Vector3 pos, Vector3 euler, float size, Color col, float width)
        {
            var t = TextKit.Label(parent, name, text, pos, euler, size, col, width, size * 2f);
            t.fontStyle = TMPro.FontStyles.Bold;
            t.overflowMode = TMPro.TextOverflowModes.Overflow; // the Arabic letters are taller than the box: they were cut off
        }

        // ================================================================== rooms: furniture

        static void FurnishReception()
        {
            // Reception counter (two desks in L) facing the entrance.
            var desk = K("deskCorner", new Vector3(5.6f, 0f, 3.2f), 180f, 1.8f, true);
            Burnable(desk, "Wood", 30f, rReception);
            K("desk", new Vector3(4.2f, 0f, 3.6f), 180f, 1.4f, true);
            Chair("chairDesk", new Vector3(5.2f, 0f, 4.3f), 0f, 1.0f, desk);
            var scr = K("computerScreen", new Vector3(5.4f, 0.78f, 3.45f), 180f, 0.42f, false, false, false); if (scr != null) SetScreenOn(scr);
            K("computerKeyboard", new Vector3(5.4f, 0.77f, 3.7f), 180f, 0.42f, true, false, false);
            K("radio", new Vector3(4.0f, 0.77f, 3.5f), 0f, 0.2f, true, false, false);
            K("lampSquareTable", new Vector3(3.7f, 0.77f, 3.4f), 0f, 0.45f, false, false, false);
            // Waiting area.
            K("rugRectangle", new Vector3(2.4f, 0.005f, 4.4f), 90f, 2.6f, true, false, false);
            var sofa = K("loungeSofa", new Vector3(1.0f, 0f, 4.4f), -90f, 2.0f, true); Burnable(sofa, "Upholstery", 30f, rReception);
            K("loungeChair", new Vector3(2.4f, 0f, 5.9f), 0f, 0.85f);
            K("loungeChair", new Vector3(3.5f, 0f, 5.9f), 0f, 0.85f);
            K("tableCoffeeGlass", new Vector3(2.4f, 0f, 4.4f), 90f, 1.0f, true);
            K("books", new Vector3(2.3f, 0.45f, 4.4f), 30f, 0.25f, true, false, false);
            K("pottedPlant", new Vector3(0.6f, 0f, 6.5f), 0f, 1.3f);
            K("pottedPlant", new Vector3(7.4f, 0f, 0.6f), 40f, 1.3f);
            K("pottedPlant", new Vector3(0.6f, 0f, 2.6f), 90f, 1.1f);
            K("plantSmall2", new Vector3(6.4f, 0.77f, 2.9f), 0f, 0.3f, false, false, false);
            K("coatRackStanding", new Vector3(4.62f, 0f, 6.6f), 0f, 1.8f);
            K("lampRoundFloor", new Vector3(0.6f, 0f, 5.6f), 0f, 1.6f);
            K("trashcan", new Vector3(6.6f, 0f, 4.4f), 0f, 0.42f);
            K("bookcaseOpenLow", new Vector3(7.5f, 0f, 3.6f), 90f, 0.9f);
            K("books", new Vector3(7.5f, 0.92f, 3.6f), -90f, 0.3f, true, false, false);
            PropSupport.TvShelf(s_Props, K("televisionModern", new Vector3(2.9f, 1.5f, 6.81f), 0f, 1.2f, true, false, false), Vector3.forward, 6.925f);
            // Lift lobby on the west wall (doors + call button).
            Lift(new Vector3(0.16f, 0f, 1.4f), 90f);
            Painting(new Vector3(7.92f, 1.6f, 5.98f), -90f, new Color(0.2f, 0.45f, 0.6f));
            Painting(new Vector3(1.4f, 1.6f, 6.92f), 180f, new Color(0.75f, 0.45f, 0.25f));
            TextKitSign(s_Props, "ReceptionSign", "ACCUEIL • RECEPTION • " + ArabicShaper.Shape("الاستقبال"), new Vector3(6.1f, 2.65f, 6.91f), new Vector3(0f, 0f, 0f), 0.06f, new Color(0.15f, 0.3f, 0.45f), 3f);
        }

        static void Lift(Vector3 wallPos, float yaw)
        {
            var go = new GameObject("Lift");
            go.transform.SetParent(s_Env, false);
            go.transform.SetPositionAndRotation(wallPos, Quaternion.Euler(0f, yaw, 0f));
            var steel = EditorKit.Mat("Lift_Steel", new Color(0.72f, 0.73f, 0.75f), 0.8f, 0.9f);
            EditorKit.Part("Surround", PrimitiveType.Cube, go.transform, new Vector3(0f, 1.1f, 0.02f), new Vector3(1.3f, 2.25f, 0.04f), _frame);
            var dl = EditorKit.Pivot("DoorL", go.transform, new Vector3(-0.26f, 1.05f, 0.05f));
            EditorKit.Part("Leaf", PrimitiveType.Cube, dl, Vector3.zero, new Vector3(0.52f, 2.1f, 0.03f), steel);
            var dr = EditorKit.Pivot("DoorR", go.transform, new Vector3(0.26f, 1.05f, 0.05f));
            EditorKit.Part("Leaf", PrimitiveType.Cube, dr, Vector3.zero, new Vector3(0.52f, 2.1f, 0.03f), steel);
            var button = new GameObject("CallButton");
            button.transform.SetParent(go.transform, false);
            button.transform.localPosition = new Vector3(0.85f, 1.1f, 0.03f);
            EditorKit.Part("Plate", PrimitiveType.Cube, button.transform, Vector3.zero, new Vector3(0.1f, 0.18f, 0.015f), steel);
            EditorKit.Part("Btn", PrimitiveType.Cylinder, button.transform, new Vector3(0f, 0.03f, 0.01f), new Vector3(0.035f, 0.006f, 0.035f), EditorKit.Mat("Lift_Btn", new Color(0.9f, 0.9f, 0.9f), 0.6f, 0f, new Color(0.5f, 0.6f, 0.8f)), new Vector3(90f, 0f, 0f));
            var col = button.AddComponent<BoxCollider>(); col.size = new Vector3(0.12f, 0.2f, 0.05f);
            var src = button.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 1f;
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Imported/Kenney/UIAudio/Audio/click1.ogg");
            var lift = button.AddComponent<Elevator>();
            EditorKit.SetString(lift, "displayName", "Lift");
            EditorKit.SetString(lift, "guidedTooltip", "Never use the lift in a fire: take the stairs / exits.");
            EditorKit.SetString(lift, "logCode", "EQUIP_LIFT");
            EditorKit.SetBool(lift, "grabbable", false);
            EditorKit.Wire(lift, "doorLeft", dl);
            EditorKit.Wire(lift, "doorRight", dr);
            EditorKit.Wire(lift, "audioSource", src);
            button.AddComponent<XRSimpleInteractable>();
            button.AddComponent<XRInteractableBridge>();
            FacilityKit.SetLayer(button, "Interactable");
            FacilityKit.WallSign(go.transform, "NoLiftSign", FacilityKit.SignKind.NoLift, new Vector3(0f, 2.45f, 0.03f), Quaternion.identity, 0.2f);
        }

        static readonly List<Vector3> s_DeskSpots = new List<Vector3>();
        static readonly List<float> s_DeskYaws = new List<float>();

        static void FurnishOffice()
        {
            s_DeskSpots.Clear();
            s_DeskYaws.Clear();
            int i = 0;
            // Two bands of back-to-back workstations running north-south (3 per side, 12 desks), so every desk
            // is reached from an aisle: west aisle ~1 m, centre aisle 1.2 m clear, east side open to the meeting
            // corner, north and south aisles ~1 m. (The earlier east-west rows left chairs touching between rows.)
            float[] bands = { 10.7f, 14.9f };
            float[] rowsZ = { 1.75f, 3.2f, 4.65f };
            foreach (float c in bands)
                foreach (float z in rowsZ)
                    for (int side = 0; side < 2; side++)
                    {
                        float yaw = side == 0 ? 90f : -90f;          // chair on the outside of the band
                        var pos = new Vector3(c + (side == 0 ? -0.5f : 0.5f), 0f, z);
                        Workstation(pos, yaw, rOffice, i);
                        s_DeskSpots.Add(pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -0.8f));
                        s_DeskYaws.Add(yaw);
                        i++;
                    }
            // F1 fire origin: waste paper bin at the south end of the first band, reachable from two aisles.
            var bin = K("trashcan", new Vector3(11.5f, 0f, 0.72f), 0f, 0.42f);
            var binFuel = Burnable(bin, "Paper", 2f, rOffice, -1, -1, new Vector3(0f, 0.4f, 0f));
            if (binFuel != null) binFuel.gameObject.name = "Fire_F1_WasteBin";
            if (bin != null)
            {
                var bb = RoomKit.Bounds(bin);
                for (int k = 0; k < 3; k++)
                {
                    var paper = EditorKit.Part("CrumpledPaper", PrimitiveType.Sphere, s_Props, new Vector3(bb.center.x + 0.06f * k - 0.06f, bb.max.y - 0.02f, bb.center.z + 0.03f * k), Vector3.one * 0.09f, _paperMat);
                    paper.transform.SetParent(bin.transform, true);
                }
            }
            // Storage along the north wall (z = 6.85), meeting corner, printer.
            for (int k = 0; k < 4; k++)
            {
                var bc = K(k % 2 == 0 ? "bookcaseClosed" : "bookcaseOpen", new Vector3(9.0f + k * 1.0f, 0f, 6.6f), 0f, 1.85f);
                Burnable(bc, "Paper", 40f, rOffice);
            }
            K("books", new Vector3(10.0f, 1.0f, 6.6f), 180f, 0.3f, true, false, false);
            K("books", new Vector3(12.0f, 1.4f, 6.6f), 180f, 0.3f, true, false, false);
            for (int k = 0; k < 4; k++)
            {
                var box = K(k % 2 == 0 ? "cardboardBoxClosed" : "cardboardBoxOpen", new Vector3(15.2f + k * 0.5f, 0f, 6.6f), 10f * k, 0.38f);
                Burnable(box, "Paper", 6f, rOffice);
            }
            // Printer / copier station (multi-part) — an electrical ignition source on the office sockets circuit.
            var printer = new GameObject("Printer");
            printer.transform.SetParent(s_Props, false);
            printer.transform.position = new Vector3(8.6f, 0f, 0.55f); // clear of the first chair in the west aisle
            var grey = EditorKit.Mat("Bld_PrinterGrey", new Color(0.82f, 0.82f, 0.83f), 0.45f, 0f, Color.black);
            printer.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.6f, 1.0f, 0.65f), 0.03f), "M_Copier");
            printer.AddComponent<MeshRenderer>().sharedMaterial = grey;
            printer.transform.position += Vector3.up * 0.5f;
            EditorKit.Part("Panel", PrimitiveType.Cube, printer.transform, new Vector3(0.12f, 0.52f, -0.2f), new Vector3(0.25f, 0.04f, 0.15f), _screen);
            printer.AddComponent<BoxCollider>().size = new Vector3(0.6f, 1.0f, 0.65f);
            Burnable(printer, "Electrical", 15f, rOffice, 1);
            // Meeting corner.
            var roundTable = K("tableRound", new Vector3(20.3f, 0f, 1.6f), 0f, 1.1f, true);
            for (int k = 0; k < 4; k++)
            {
                float a = k * 90f;
                Chair("chairModernCushion", new Vector3(20.3f, 0f, 1.6f) + Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 0.85f), a, 0.85f, roundTable);
            }
            K("pottedPlant", new Vector3(21.5f, 0f, 0.6f), 0f, 1.4f);
            K("pottedPlant", new Vector3(8.6f, 0f, 6.4f), 0f, 1.2f);
            K("pottedPlant", new Vector3(21.5f, 0f, 5.2f), 0f, 1.2f);
            K("lampSquareFloor", new Vector3(21.5f, 0f, 3.2f), 0f, 1.6f);
            K("coatRackStanding", new Vector3(18.3f, 0f, 6.5f), 180f, 1.8f);
            K("trashcan", new Vector3(17.0f, 0f, 5.9f), 0f, 0.42f);
            K("trashcan", new Vector3(18.2f, 0f, 1.1f), 0f, 0.42f);
            Whiteboard(new Vector3(17.2f, 1.5f, 6.92f), 180f);
            Painting(new Vector3(8.08f, 1.6f, 0.66f), 90f, new Color(0.3f, 0.5f, 0.35f));
        }

        static GameObject s_StoveGo;

        static void FurnishKitchen()
        {
            // Counter run along the south wall (x 22.4 → 28.6, z ≈ 0.45).
            float x = 22.5f;
            string[] run = { "kitchenCabinetDrawer", "kitchenCabinet", "kitchenSink", "kitchenCabinet", "kitchenStove", "kitchenCabinetDrawer", "kitchenCabinet" };
            foreach (var id in run)
            {
                var go = K(id, new Vector3(x + 0.3f, 0f, 0.5f), 180f, 0.92f);
                if (go == null) { x += 0.6f; continue; }
                var b = RoomKit.Bounds(go);
                float wdt = Mathf.Max(0.45f, b.size.x);
                go.transform.position += new Vector3(x + wdt * 0.5f - b.center.x, 0f, 0f);
                if (id == "kitchenStove") s_StoveGo = go;
                else Burnable(go, "Wood", 15f, rKitchen);
                x += wdt;
            }
            Physics.SyncTransforms();
            float counterTop = s_StoveGo != null ? RoomKit.Bounds(s_StoveGo).max.y : 0.92f;
            // Upper cabinets + hood.
            for (float ux = 22.6f; ux < 28.6f; ux += 0.85f)
            {
                if (s_StoveGo != null && Mathf.Abs(ux - RoomKit.Bounds(s_StoveGo).center.x) < 0.5f) continue;
                K("kitchenCabinetUpper", new Vector3(ux + 0.4f, 1.55f, 0.32f), 180f, 0.7f, false, false);
            }
            if (s_StoveGo != null)
            {
                var sc = RoomKit.Bounds(s_StoveGo).center;
                K("hoodModern", new Vector3(sc.x, 1.75f, 0.35f), 180f, 0.55f, false, false);
                // F2: pan of cooking oil on the front-left gas burner (gas line 0, kitchen circuit 2).
                var pan = new GameObject("Fire_F2_FryingPan");
                pan.transform.SetParent(s_Props, false);
                pan.transform.position = new Vector3(sc.x - 0.12f, counterTop + 0.005f, sc.z + 0.12f);
                pan.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
                {
                    new Vector2(0f, 0f), new Vector2(0.13f, 0f), new Vector2(0.15f, 0.05f), new Vector2(0.155f, 0.055f), new Vector2(0.142f, 0.055f), new Vector2(0.125f, 0.008f), new Vector2(0f, 0.008f)
                }, 28, false, false), "M_FryingPan");
                pan.AddComponent<MeshRenderer>().sharedMaterial = EditorKit.Mat("Bld_PanBlack", new Color(0.05f, 0.05f, 0.05f), 0.55f, 0.6f, Color.black);
                EditorKit.Part("Oil", PrimitiveType.Cylinder, pan.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.25f, 0.002f, 0.25f), EditorKit.Mat("Bld_Oil", new Color(0.55f, 0.4f, 0.08f), 0.95f));
                EditorKit.Part("Handle", PrimitiveType.Cube, pan.transform, new Vector3(0.24f, 0.045f, 0f), new Vector3(0.2f, 0.015f, 0.03f), _rubber);
                var pc = pan.AddComponent<BoxCollider>(); pc.size = new Vector3(0.32f, 0.06f, 0.32f); pc.center = new Vector3(0f, 0.03f, 0f);
                Burnable(pan, "CookingOil", 1.5f, rKitchen, 2, 0, new Vector3(0f, 0.04f, 0f));
                var burner = new GameObject("Fire_F2_GasBurner");
                burner.transform.SetParent(s_Props, false);
                burner.transform.position = new Vector3(sc.x + 0.15f, counterTop + 0.01f, sc.z - 0.1f);
                burner.AddComponent<BoxCollider>().size = new Vector3(0.15f, 0.02f, 0.15f);
                Burnable(burner, "Gas", 5f, rKitchen, -1, 0, Vector3.zero);
            }
            // Appliances.
            var fridge = K("kitchenFridgeLarge", new Vector3(29.4f, 0f, 1.0f), 90f, 1.9f);
            var micro = K("kitchenMicrowave", new Vector3(23.2f, counterTop + 0.01f, 0.45f), 180f, 0.5f, true, false);
            Burnable(micro, "Electrical", 5f, rKitchen, 2, -1, new Vector3(0f, 0.15f, 0f));
            if (micro != null) micro.name = "Fire_F2_Microwave";
            K("kitchenCoffeeMachine", new Vector3(27.6f, counterTop + 0.01f, 0.4f), 180f, 0.36f, false, false);
            var toaster = K("toaster", new Vector3(28.2f, counterTop + 0.01f, 0.42f), 180f, 0.28f, true, false);
            Burnable(toaster, "Electrical", 1f, rKitchen, 2);
            K("kitchenBlender", new Vector3(25.45f, counterTop + 0.01f, 0.4f), 180f, 0.33f, false, false);
            // Break area: two tables with chairs, bar stools at a high counter.
            for (int t = 0; t < 2; t++)
            {
                Vector3 c = new Vector3(24.0f + t * 2.8f, 0f, 4.4f);
                var table = K("table", c, 0f, 1.4f, true);
                Burnable(table, "Wood", 18f, rKitchen);
                for (int s = 0; s < 4; s++)
                {
                    Vector3 off = new Vector3(s < 2 ? -0.45f : 0.45f, 0f, s % 2 == 0 ? -0.65f : 0.65f);
                    Chair("chair", c + off, s % 2 == 0 ? 180f : 0f, 0.9f, table);
                }
                K("plantSmall1", c + Vector3.up * 0.8f, 0f, 0.25f, false, false, false);
            }
            K("trashcan", new Vector3(29.4f, 0f, 3.0f), 0f, 0.45f);
            K("trashcan", new Vector3(22.5f, 0f, 6.5f), 0f, 0.45f);
            K("pottedPlant", new Vector3(29.4f, 0f, 6.5f), 0f, 1.2f);
            K("speakerSmall", new Vector3(29.8f, 2.2f, 6.4f), -90f, 0.2f, false, false, false);
            Painting(new Vector3(29.845f, 1.6f, 5.6f), -90f, new Color(0.85f, 0.65f, 0.3f));
        }

        static void FurnishMeeting()
        {
            var table = K("tableCross", new Vector3(3.5f, 0f, 12.7f), 90f, 3.0f, true);
            PropSupport.SetHeight(table, 0.8f);
            Burnable(table, "Wood", 40f, rMeeting);
            for (int s = 0; s < 8; s++)
            {
                float zz = 11.35f + (s % 4) * 0.9f;   // 0.9 m apart: room to get in and out
                float xx = s < 4 ? 2.6f : 4.4f;
                Chair("chairModernCushion", new Vector3(xx, 0f, zz), s < 4 ? -90f : 90f, 0.85f, table);
            }
            PropSupport.TvShelf(s_Props, K("televisionModern", new Vector3(6.8f, 1.4f, 12.7f), 90f, 1.4f, true, false, false), Vector3.right, 6.925f);
            Whiteboard(new Vector3(0.18f, 1.5f, 14.75f), 90f, 2.2f);
            K("pottedPlant", new Vector3(6.5f, 0f, 15.4f), 0f, 1.3f);
            K("pottedPlant", new Vector3(0.6f, 0f, 9.9f), 0f, 1.2f);
            K("lampSquareFloor", new Vector3(6.5f, 0f, 10.0f), 0f, 1.6f);
            K("trashcan", new Vector3(6.6f, 0f, 12.0f), 0f, 0.4f);
            Painting(new Vector3(5.3f, 1.6f, 9.48f), 0f, new Color(0.4f, 0.3f, 0.55f));
        }

        static void FurnishElectrical()
        {
            // Main distribution board on the east wall (x = 10.93), server racks, cable trays.
            var boardPrefab = EquipmentBuilder.Prefab("DistributionBoard");
            if (boardPrefab != null)
            {
                var board = (GameObject)PrefabUtility.InstantiatePrefab(boardPrefab, s_Equip);
                board.transform.SetPositionAndRotation(new Vector3(10.93f, 0f, 12.6f), Quaternion.Euler(0f, -90f, 0f));
                FacilityKit.SetIsolatorCircuits(board, new[] { 1, 2, 3 });
                var fuelGo = new GameObject("Fire_F2_DistributionBoard");
                fuelGo.transform.SetParent(board.transform, false);
                fuelGo.transform.localPosition = new Vector3(0f, 1.4f, 0.25f);
                fuelGo.AddComponent<BoxCollider>().size = new Vector3(0.6f, 0.8f, 0.2f);
                Burnable(fuelGo, "Electrical", 12f, rElectrical, 3, -1, Vector3.zero);
            }
            var rackBody = EditorKit.Mat("Bld_RackBlack", new Color(0.06f, 0.06f, 0.07f), 0.5f, 0.3f, Color.black);
            var ledGreen = EditorKit.Mat("Bld_LedGreen", new Color(0.1f, 0.5f, 0.2f), 0.6f, 0f, new Color(0.2f, 2.5f, 0.6f));
            var ledAmber = EditorKit.Mat("Bld_LedAmber", new Color(0.6f, 0.4f, 0.1f), 0.6f, 0f, new Color(2.5f, 1.4f, 0.2f));
            for (int r = 0; r < 3; r++)
            {
                var rack = new GameObject("ServerRack_" + r);
                rack.transform.SetParent(s_Props, false);
                rack.transform.position = new Vector3(7.5f, 1.0f, 10.5f + r * 0.7f);
                rack.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                rack.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(0.6f, 2.0f, 0.9f), 0.01f), "M_Rack");
                rack.AddComponent<MeshRenderer>().sharedMaterial = rackBody;
                rack.AddComponent<BoxCollider>().size = new Vector3(0.6f, 2.0f, 0.9f);
                for (int u = 0; u < 12; u++)
                {
                    EditorKit.Part("Unit" + u, PrimitiveType.Cube, rack.transform, new Vector3(0f, -0.8f + u * 0.14f, -0.452f), new Vector3(0.5f, 0.1f, 0.006f), EditorKit.Mat("Bld_ServerFace", new Color(0.18f, 0.18f, 0.2f), 0.6f, 0.5f));
                    EditorKit.Part("Led" + u, PrimitiveType.Cube, rack.transform, new Vector3(0.2f, -0.8f + u * 0.14f, -0.456f), new Vector3(0.012f, 0.012f, 0.004f), (u + r) % 4 == 0 ? ledAmber : ledGreen, null, false, false);
                }
                Burnable(rack, "Electrical", 30f, rElectrical, 3);
            }
            var tray = EditorKit.Mat("Bld_CableTray", new Color(0.6f, 0.6f, 0.62f), 0.5f, 0.8f);
            RoomKit.Slab(s_Props, "CableTray", new Vector3(9f, 2.55f, 12.6f), new Vector3(0.3f, 0.06f, 6.0f), tray, 1f, false);
            PropSupport.CableTrayRods(s_Props);
            RoomKit.Slab(s_Props, "Cables", new Vector3(9f, 2.6f, 12.6f), new Vector3(0.22f, 0.05f, 5.9f), _rubber, 1f, false);
            var smallDesk = K("desk", new Vector3(9.6f, 0f, 15.45f), 0f, 1.2f, true);
            K("laptop", new Vector3(9.4f, 0.75f, 15.45f), -10f, 0.33f, true, false, false);
            K("radio", new Vector3(10.0f, 0.75f, 15.5f), 0f, 0.2f, true, false, false);
            Chair("chairDesk", new Vector3(9.6f, 0f, 14.7f), 180f, 1.0f, smallDesk);
            K("bookcaseOpen", new Vector3(10.6f, 0f, 10.2f), 90f, 1.8f);
            K("cardboardBoxClosed", new Vector3(10.6f, 1.25f, 10.2f), 0f, 0.3f, false, false);
            K("cardboardBoxOpen", new Vector3(10.6f, 0.65f, 10.2f), 20f, 0.28f, false, false);
            K("cardboardBoxClosed", new Vector3(10.2f, 0f, 15.3f), 15f, 0.4f);
            K("cardboardBoxClosed", new Vector3(10.4f, 0.4f, 15.3f), -10f, 0.35f, false, true);
            K("cardboardBoxOpen", new Vector3(9.4f, 0f, 15.4f), 25f, 0.35f);
            TextKitSign(s_Env, "ElecDoorSign", "LOCAL ÉLECTRIQUE • TGBT\nACCÈS RÉSERVÉ", new Vector3(9.0f, 2.25f, 9.31f), Vector3.zero, 0.035f, new Color(0.1f, 0.1f, 0.1f), 1.2f);
        }

        static void FurnishArchive()
        {
            // F3: dense paper storage behind a closed fire door (hot door + smoke into the corridor).
            for (int row = 0; row < 3; row++)
                for (int k = 0; k < 3; k++)
                {
                    var bc = K("bookcaseClosedWide", new Vector3(12.2f + k * 1.6f, 0f, 11.0f + row * 1.6f), 0f, 1.95f);
                    var f = Burnable(bc, "Paper", 60f, rArchive);
                    if (row == 1 && k == 1 && f != null) f.gameObject.name = "Fire_F3_ArchiveShelf";
                    if (bc == null) continue;
                    // Archive boxes and binders on every shelf (fuel load you can see).
                    var bb = RoomKit.Bounds(bc);
                    float[] levels = { 0.035f, 0.355f, 0.675f };
                    int seed = row * 7 + k * 3;
                    foreach (float lv in levels)
                    {
                        float y = bb.min.y + bb.size.y * lv + 0.01f;
                        for (int n = 0; n < 4; n++)
                        {
                            float xx = bb.min.x + 0.18f + n * (bb.size.x - 0.36f) / 3f;
                            bool binder = (seed + n) % 3 == 0;
                            var item = K(binder ? "books" : "cardboardBoxClosed", new Vector3(xx, y, bb.center.z), (seed * 13 + n * 29) % 20 - 10, binder ? 0.3f : 0.26f, binder, false, false);
                            if (item != null) item.transform.SetParent(bc.transform, true);
                        }
                    }
                }
            for (int k = 0; k < 10; k++)
            {
                var box = PH("cardboard_box_01", new Vector3(11.5f + (k % 5) * 1.1f, 0f, 15.2f + (k / 5) * -0.5f), k * 17f, 0.35f);
                Burnable(box, "Paper", 8f, rArchive);
            }
            Chair("chair", new Vector3(16.3f, 0f, 10.0f), 30f, 0.9f);
            K("desk", new Vector3(16.2f, 0f, 10.5f), -90f, 1.2f, true);
            K("lampSquareTable", new Vector3(16.3f, 0.75f, 10.8f), 0f, 0.4f, false, false, false);
            TextKitSign(s_Env, "ArchiveDoorSign", "ARCHIVES", new Vector3(14.0f, 2.25f, 9.31f), Vector3.zero, 0.04f, new Color(0.1f, 0.1f, 0.1f), 1.2f);
        }

        static void FurnishWC()
        {
            for (int k = 0; k < 2; k++)
            {
                K("toilet", new Vector3(17.7f + k * 1.4f, 0f, 15.3f), 90f, 0.75f);
                RoomKit.Slab(s_Props, "Cubicle", new Vector3(18.4f + k * 1.4f, 1.0f, 14.7f), new Vector3(0.04f, 2.0f, 1.5f), EditorKit.Mat("Bld_HPL", new Color(0.35f, 0.5f, 0.6f), 0.5f), 1f);
            }
            K("bathroomSink", new Vector3(20.6f, 0f, 11.0f), 90f, 0.9f);
            K("bathroomSink", new Vector3(20.6f, 0f, 12.0f), 90f, 0.9f);
            K("bathroomMirror", new Vector3(20.85f, 1.5f, 11.5f), 90f, 0.8f, false, false, false);
            K("trashcan", new Vector3(17.5f, 0f, 10.0f), 0f, 0.4f);
            TextKitSign(s_Env, "WCSign", "WC", new Vector3(19.0f, 2.25f, 9.31f), Vector3.zero, 0.05f, new Color(0.1f, 0.1f, 0.1f), 0.6f);
        }

        static void FurnishCopyRoom()
        {
            var archiveDesk = K("desk", new Vector3(28.0f, 0f, 15.2f), 0f, 1.4f, true);
            var scr = K("computerScreen", new Vector3(28.0f, 0.78f, 15.4f), 0f, 0.42f, false, false, false); if (scr != null) SetScreenOn(scr);
            Chair("chairDesk", new Vector3(28.0f, 0f, 14.4f), 180f, 1.0f, archiveDesk);
            K("bookcaseClosedDoors", new Vector3(29.5f, 0f, 12.0f), 90f, 1.9f);
            K("bookcaseClosedDoors", new Vector3(29.5f, 0f, 13.0f), 90f, 1.9f);
            for (int k = 0; k < 4; k++) K("cardboardBoxClosed", new Vector3(26.6f, 0f, 11.0f + k * 0.5f), k * 20f, 0.38f);
            K("trashcan", new Vector3(26.6f, 0f, 15.3f), 0f, 0.4f);
        }

        static void Stairwell()
        {
            // Protected stair on the east side (x 24.6-25.9): the ground route corridor door -> north exit (x ~23.6) stays clear.
            var conc = Surf("concrete_tiles_02", new Color(0.6f, 0.6f, 0.6f));
            var nosing = EditorKit.Mat("Bld_StairNosing", new Color(0.95f, 0.75f, 0.1f), 0.4f);
            float rise = 0.175f, going = 0.28f, x0 = 24.6f, x1 = 25.9f, cx = (x0 + x1) * 0.5f, wdt = x1 - x0;
            float z = 10.0f;
            for (int i = 0; i < 9; i++)
            {
                float top = rise * (i + 1);
                RoomKit.Slab(s_Env, "Step_A" + i, new Vector3(cx, top * 0.5f, z + going * (i + 0.5f)), new Vector3(wdt, top, going), conc, 1f);
                RoomKit.Slab(s_Env, "Nosing_A" + i, new Vector3(cx, top + 0.002f, z + going * i + 0.025f), new Vector3(wdt, 0.006f, 0.05f), nosing, 1f, false, false);
            }
            float landingZ0 = z + going * 9, landingZ1 = landingZ0 + 1.4f, lh = rise * 9;
            RoomKit.Slab(s_Env, "Landing", new Vector3(cx, lh * 0.5f, (landingZ0 + landingZ1) * 0.5f), new Vector3(wdt, lh, landingZ1 - landingZ0), conc, 2f);
            for (int i = 0; i < 5; i++)
            {
                float top = lh + rise * (i + 1);
                RoomKit.Slab(s_Env, "Step_B" + i, new Vector3(cx, top * 0.5f, landingZ1 + going * (i + 0.5f)), new Vector3(wdt, top, going), conc, 1f);
                RoomKit.Slab(s_Env, "Nosing_B" + i, new Vector3(cx, top + 0.002f, landingZ1 + going * i + 0.025f), new Vector3(wdt, 0.006f, 0.05f), nosing, 1f, false, false);
            }
            var rail = EditorKit.Mat("Bld_Handrail", new Color(0.2f, 0.2f, 0.22f), 0.6f, 0.8f);
            float rx = x0 - 0.04f;
            var railMesh = ProcMesh.Save(ProcMesh.Tube(new[]
            {
                new Vector3(rx, 0.9f, z - 0.2f), new Vector3(rx, 0.9f + lh, landingZ0), new Vector3(rx, 0.9f + lh, landingZ1), new Vector3(rx, 0.9f + lh + rise * 5, landingZ1 + going * 5)
            }, 0.022f, 10, 4), "M_StairRail");
            var railGo = new GameObject("Handrail");
            railGo.transform.SetParent(s_Env, false);
            railGo.AddComponent<MeshFilter>().sharedMesh = railMesh;
            railGo.AddComponent<MeshRenderer>().sharedMaterial = rail;
            for (int i = 0; i <= 6; i++)
            {
                float zz = Mathf.Lerp(z, landingZ1 + going * 5, i / 6f);
                float hh = zz < landingZ0 ? (zz - z) / (landingZ0 - z) * lh : zz < landingZ1 ? lh : lh + (zz - landingZ1) / (going * 5) * rise * 5;
                EditorKit.Part("Baluster", PrimitiveType.Cylinder, s_Env, new Vector3(rx, Mathf.Max(0f, hh) + 0.45f, zz), new Vector3(0.025f, 0.45f, 0.025f), rail);
            }
            // Lighting + emergency light (stairs are an escape route).
            for (int i = 0; i < 2; i++)
            {
                var l = new GameObject("Stair_Light").AddComponent<Light>();
                l.transform.SetParent(s_Env, false);
                l.transform.position = new Vector3(23.4f, H - 0.3f, 11.5f + i * 3f);
                l.type = LightType.Point; l.range = 6f; l.intensity = 1.8f; l.color = new Color(1f, 0.97f, 0.92f); l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Mixed;
                var fitting = EditorKit.Part("Stair_Fitting", PrimitiveType.Cube, s_Env, new Vector3(23.4f, H - 0.03f, 11.5f + i * 3f), new Vector3(1.2f, 0.05f, 0.15f),
                    EditorKit.Mat("Ceiling_LEDPanel", new Color(0.95f, 0.96f, 1f), 0.5f, 0f, new Color(2.4f, 2.35f, 2.2f)), null, false, false);
                s_CircuitLights[0].Add(l);
                s_CircuitLamps[0].Add(fitting.GetComponent<Renderer>());
            }
            var el = new GameObject("Stair_EmergencyLight").AddComponent<Light>();
            el.transform.SetParent(s_Env, false);
            el.transform.position = new Vector3(23.6f, H - 0.3f, 15.4f);
            el.type = LightType.Point; el.range = 7f; el.intensity = 1.1f; el.color = new Color(0.85f, 0.95f, 1f); el.enabled = false; el.shadows = LightShadows.None;
            s_Emergency.Add(el);
            TextKitSign(s_Env, "StairSign", "ESCALIER • STAIRS • " + ArabicShaper.Shape("درج") + "\nSORTIE NORD ↑", new Vector3(23.6f, 2.25f, 9.31f), Vector3.zero, 0.035f, new Color(0.05f, 0.45f, 0.25f), 1.6f);
        }

        static void Corridor()
        {
            // Benches, plants, notice boards and the evacuation plan (with "you are here").
            K("pottedPlant", new Vector3(0.6f, 0f, 9.0f), 0f, 1.2f);
            K("pottedPlant", new Vector3(16.0f, 0f, 9.05f), 0f, 1.2f);
            K("pottedPlant", new Vector3(29.3f, 0f, 9.05f), 0f, 1.2f);
            K("trashcan", new Vector3(21.5f, 0f, 9.1f), 0f, 0.42f);
            EvacuationPlan(new Vector3(6.0f, 1.55f, 9.33f), 180f, new Vector2(6.5f, 8.2f));
            EvacuationPlan(new Vector3(17.6f, 1.55f, 7.07f), 0f, new Vector2(17.6f, 7.8f));
            EvacuationPlan(new Vector3(25.2f, 1.55f, 9.33f), 180f, new Vector2(25.2f, 8.2f));
        }

        /// <summary>Evacuation plan board: floor plan drawn from the room list, exits in green, "vous êtes ici".</summary>
        static void EvacuationPlan(Vector3 pos, float yaw, Vector2 here)
        {
            var go = new GameObject("EvacuationPlan");
            go.transform.SetParent(s_Env, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            float pw = 0.84f, ph = 0.6f;
            EditorKit.Part("Board", PrimitiveType.Quad, go.transform, new Vector3(0f, 0f, 0.006f), new Vector3(pw, ph, 1f), EquipmentBuilder.TexMat("Bld_PlanPaper", SignArt.PlanPaper(), 0.3f), new Vector3(0f, 180f, 0f), false, false);
            EditorKit.Part("Frame", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0.002f), new Vector3(pw + 0.03f, ph + 0.03f, 0.004f), _frame, null, false, false);
            TextKit.Label(go.transform, "Title", "PLAN D'ÉVACUATION • EVACUATION PLAN • " + ArabicShaper.Shape("مخطط الإخلاء"), new Vector3(0f, ph * 0.455f, 0.008f), new Vector3(0f, 180f, 0f), 0.014f, Color.white, pw * 0.95f, 0.03f);
            // Map area: building 30 × 16 → 0.74 × 0.4 m.
            float sx = 0.74f / W, sz = 0.4f / D;
            Vector3 Map(float x, float z) => new Vector3(-(x - W * 0.5f) * sx * -1f, (z - D * 0.5f) * sz - 0.03f, 0.009f);
            var roomMat = EditorKit.Mat("Plan_Room", new Color(0.9f, 0.9f, 0.88f), 0.2f);
            var lineMat = EditorKit.Mat("Plan_Line", new Color(0.15f, 0.15f, 0.15f), 0.2f);
            var routeMat = EditorKit.Mat("Plan_Route", new Color(0.05f, 0.6f, 0.3f), 0.2f, 0f, new Color(0.02f, 0.25f, 0.12f));
            foreach (var r in s_Rooms)
            {
                var b = r.GetComponent<BoxCollider>();
                Vector3 c = r.transform.position;
                var q = EditorKit.Part("R_" + r.roomName, PrimitiveType.Quad, go.transform, Map(c.x, c.z), new Vector3(b.size.x * sx - 0.004f, b.size.z * sz - 0.004f, 1f),
                    r.isEscapeRoute ? routeMat : roomMat, new Vector3(0f, 180f, 0f), false, false);
                q.transform.localPosition += new Vector3(0f, 0f, 0.0005f);
                TextKit.Label(go.transform, "L_" + r.roomName, r.roomName, Map(c.x, c.z) + new Vector3(0f, 0f, 0.002f), new Vector3(0f, 180f, 0f), 0.0075f, new Color(0.2f, 0.2f, 0.2f), b.size.x * sx, 0.02f, false);
            }
            EditorKit.Part("Outline", PrimitiveType.Quad, go.transform, Map(W * 0.5f, D * 0.5f) - new Vector3(0f, 0f, -0.0002f), new Vector3(0.74f + 0.006f, 0.4f + 0.006f, 1f), lineMat, new Vector3(0f, 180f, 0f), false, false);
            foreach (var e in new[] { new Vector2(3f, -0.4f), new Vector2(W + 0.4f, 8.2f), new Vector2(23.6f, D + 0.4f) })
            {
                EditorKit.Part("Exit", PrimitiveType.Quad, go.transform, Map(e.x, e.y) + new Vector3(0f, 0f, 0.003f), new Vector3(0.03f, 0.03f, 1f), routeMat, new Vector3(0f, 180f, 0f), false, false);
            }
            var hereMat = EditorKit.Mat("Plan_Here", new Color(0.9f, 0.1f, 0.1f), 0.2f, 0f, new Color(0.6f, 0.05f, 0.05f));
            EditorKit.Part("YouAreHere", PrimitiveType.Sphere, go.transform, Map(here.x, here.y) + new Vector3(0f, 0f, 0.004f), new Vector3(0.022f, 0.022f, 0.004f), hereMat, null, false, false);
            TextKit.Label(go.transform, "Here", "VOUS ÊTES ICI", Map(here.x, here.y) + new Vector3(0f, 0.025f, 0.004f), new Vector3(0f, 180f, 0f), 0.009f, new Color(0.8f, 0.05f, 0.05f), 0.15f, 0.02f);
            TextKit.Label(go.transform, "Legend", "■ Itinéraire d'évacuation   ● Extincteur   ▲ Déclencheur manuel   Point de rassemblement : parking Sud",
                new Vector3(0f, -ph * 0.44f, 0.008f), new Vector3(0f, 180f, 0f), 0.0085f, new Color(0.15f, 0.15f, 0.15f), pw * 0.95f, 0.03f, false);
        }

        // ================================================================== outside

        /// <summary>
        /// The surrounding city: a street grid of blocks around the site (three Quaternius building models, varied
        /// in height, footprint and rotation), asphalt streets between the blocks, parked cars and trees on the
        /// nearest streets. The site itself (building, car park, assembly point, ambulance route) stays clear.
        /// Deterministic (no Random): the same city on every build.
        /// </summary>
        static void City(Transform outside)
        {
            var city = Child(outside, "City");
            string[] models = { "Building_Large_2", "Building_Medium_2_001", "Building_Small_1" };
            float[] baseHeight = { 24f, 17f, 12f };
            const float Pitch = 27f;
            // Site rectangle kept free of buildings (x, z in metres).
            const float SiteMinX = -31f, SiteMaxX = 80f, SiteMinZ = -36f, SiteMaxZ = 44f;
            int n = 0, k = 0;
            for (int ix = -5; ix <= 5; ix++)
                for (int iz = -5; iz <= 5; iz++)
                {
                    float x = 22f + ix * Pitch, z = 2f + iz * Pitch;
                    k++;
                    if (x > SiteMinX && x < SiteMaxX && z > SiteMinZ && z < SiteMaxZ) continue;
                    int h = (ix * 73856093) ^ (iz * 19349663) ^ (k * 83492791);
                    h = Mathf.Abs(h);
                    int m = h % 3;
                    float height = baseHeight[m] * (0.8f + (h / 7 % 9) * 0.07f);          // +-25 %
                    // Taller towards the outside: a skyline rather than a wall.
                    float ring = Mathf.Max(Mathf.Abs(ix), Mathf.Abs(iz));
                    if (ring >= 4 && m == 0) height *= 1.35f;
                    float yaw = 0f;
                    var pos = new Vector3(x + ((h / 11 % 5) - 2) * 0.8f, 0f, z + ((h / 13 % 5) - 2) * 0.8f);
                    // Colliders only on the first ring (reachable on foot); the rest is backdrop.
                    var b = RoomKit.Prop(city, RoomKit.QuaterniusPath("DowntownCityMegaKit", models[m]), pos, yaw, height, false, false, ring <= 3);
                    if (b == null) continue;
                    // Turn the detailed facade (windows, doors: the side with the most geometry) toward the site;
                    // the models have blank party walls on the other sides.
                    Vector3 front = FacadeDirection(b);
                    Vector3 want = new Vector3(22f, 0f, 2f) - pos; want.y = 0f;
                    want = Mathf.Abs(want.x) > Mathf.Abs(want.z) ? new Vector3(Mathf.Sign(want.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(want.z));
                    b.transform.RotateAround(RoomKit.Bounds(b).center, Vector3.up, Vector3.SignedAngle(front, want, Vector3.up));
                    // Keep every footprint inside its block (streets stay open).
                    var bb = RoomKit.Bounds(b);
                    float foot = Mathf.Max(bb.size.x, bb.size.z);
                    if (foot > Pitch - 8f) b.transform.localScale *= (Pitch - 8f) / foot;
                    n++;
                }
            // Streets: asphalt strips on the grid lines between the blocks (visual only).
            for (int g = -6; g <= 5; g++)
            {
                float c = g * Pitch + Pitch * 0.5f;
                RoomKit.Slab(city, "Street_NS", new Vector3(22f + c, -0.035f, 2f), new Vector3(8f, 0.01f, 12f * Pitch), _asphalt, 4f, false, false);
                RoomKit.Slab(city, "Street_EW", new Vector3(22f, -0.034f, 2f + c), new Vector3(12f * Pitch, 0.01f, 8f), _asphalt, 4f, false, false);
            }
            // Life on the nearest streets: parked cars and trees.
            string[] cars = { "NormalCar1", "SUV", "NormalCar2", "Taxi", "SportsCar", "SportsCar2", "Cop" };
            Vector3[] carSpots =
            {
                new Vector3(-36f, 0f, -20f), new Vector3(-36f, 0f, 6f), new Vector3(-36f, 0f, 30f), new Vector3(84f, 0f, 0f), new Vector3(84f, 0f, 26f),
                new Vector3(-10f, 0f, 48f), new Vector3(20f, 0f, 48f), new Vector3(52f, 0f, 48f), new Vector3(-12f, 0f, -40f), new Vector3(40f, 0f, -40f), new Vector3(66f, 0f, -40f),
            };
            for (int c = 0; c < carSpots.Length; c++)
                RoomKit.Prop(city, RoomKit.QuaterniusPath("Cars", cars[c % cars.Length]), carSpots[c], Mathf.Abs(carSpots[c].x) > 30f && Mathf.Abs(carSpots[c].z) < 36f ? 0f : 90f, 4.4f, true, false, false);
            string[] trees = { "CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5" };
            for (int t = 0; t < 22; t++)
            {
                float a = t / 22f * Mathf.PI * 2f;
                var tp = new Vector3(24f + Mathf.Cos(a) * (60f + (t % 3) * 5f), 0f, 4f + Mathf.Sin(a) * (46f + (t % 4) * 4f));
                RoomKit.Prop(city, RoomKit.QuaterniusPath("StylizedNatureMegaKit", trees[t % trees.Length]), tp, t * 51f, 6f + (t % 4), false, false, false);
            }
            Debug.Log("[Building] city: " + n + " buildings around the site.");
        }

        /// <summary>World direction (one of +-X, +-Z) of the side of a building with the most triangles.</summary>
        static Vector3 FacadeDirection(GameObject building)
        {
            var tally = new float[4];
            Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            foreach (var mf in building.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null) continue;
                var ns = m.normals;
                var tr = m.triangles;
                for (int t = 0; t < tr.Length; t += 3)
                {
                    Vector3 nrm = mf.transform.TransformDirection(ns[tr[t]]);
                    if (Mathf.Abs(nrm.y) > 0.5f) continue;
                    for (int d = 0; d < 4; d++) if (Vector3.Dot(nrm, dirs[d]) > 0.8f) tally[d] += 1f;
                }
            }
            int best = 0;
            for (int d = 1; d < 4; d++) if (tally[d] > tally[best]) best = d;
            return dirs[best];
        }

        static void Outside()
        {
            var outside = s_Outside;
            // Ground: car park (asphalt) south, pavement around the building, lawn strips.
            // Base ground under everything (the separate slabs left 1 m gaps showing the sky, and the backdrop
            // buildings stood beyond the edge of the ground, floating over the horizon).
            RoomKit.Slab(outside, "Ground_Base", new Vector3(15f, -0.09f, 0f), new Vector3(320f, 0.1f, 320f), _grass, 4f);
            // Car park + street: reaches the backdrop buildings and the ambulance's waiting spot.
            RoomKit.Slab(outside, "Ground_Asphalt", new Vector3(20f, -0.05f, -31f), new Vector3(110f, 0.1f, 54f), _asphalt, 4f);
            RoomKit.Slab(outside, "Ground_Pavement", new Vector3(15f, -0.03f, -2.5f), new Vector3(40f, 0.1f, 5f), _pavement, 2f);
            RoomKit.Slab(outside, "Ground_Pavement_E", new Vector3(W + 3f, -0.03f, 8f), new Vector3(6f, 0.1f, 26f), _pavement, 2f);
            RoomKit.Slab(outside, "Ground_Pavement_W", new Vector3(-3f, -0.03f, 8f), new Vector3(6f, 0.1f, 26f), _pavement, 2f);
            RoomKit.Slab(outside, "Ground_Pavement_N", new Vector3(15f, -0.03f, D + 3f), new Vector3(40f, 0.1f, 6f), _pavement, 2f);
            RoomKit.Slab(outside, "Ground_Lawn", new Vector3(15f, -0.06f, 30f), new Vector3(90f, 0.1f, 22f), _grass, 4f);
            RoomKit.Slab(outside, "Ground_LawnW", new Vector3(-22f, -0.06f, 2f), new Vector3(30f, 0.1f, 40f), _grass, 4f);
            RoomKit.Slab(outside, "Ground_LawnE", new Vector3(52f, -0.06f, 2f), new Vector3(30f, 0.1f, 40f), _grass, 4f);
            // Parking bays (white lines) and cars.
            var white = EditorKit.Mat("Out_LineWhite", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            for (int i = 0; i < 9; i++)
                RoomKit.Slab(outside, "BayLine", new Vector3(16f + i * 2.6f, 0.005f, -9.5f), new Vector3(0.1f, 0.01f, 5f), white, 1f, false, false);
            string[] cars = { "NormalCar1", "SUV", "NormalCar2", "Taxi", "NormalCar1", "SportsCar" };
            for (int i = 0; i < cars.Length; i++)
            {
                if (i == 3) continue;
                RoomKit.Prop(outside, RoomKit.QuaterniusPath("Cars", cars[i]), new Vector3(17.3f + i * 2.6f, 0f, -9.5f), 0f, 4.4f, true);
            }
            // Trees, bushes, planters along the pavement; street lamps; benches; hydrant; barriers.
            string[] trees = { "CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5" };
            Vector3[] treePos = { new Vector3(-4f, 0f, -4f), new Vector3(9f, 0f, -5.5f), new Vector3(36f, 0f, -4f), new Vector3(-5f, 0f, 14f), new Vector3(35f, 0f, 18f),
                                  new Vector3(5f, 0f, 22f), new Vector3(24f, 0f, 23f), new Vector3(-8f, 0f, -20f), new Vector3(40f, 0f, -22f) };
            for (int i = 0; i < treePos.Length; i++)
            {
                // Trunk-only collider (a canopy-sized box would carve the NavMesh around the building).
                var tree = RoomKit.Prop(outside, RoomKit.QuaterniusPath("StylizedNatureMegaKit", trees[i % trees.Length]), treePos[i], i * 47f, 6.5f + (i % 3), false, true, false);
                if (tree == null) continue;
                var cap = tree.AddComponent<CapsuleCollider>();
                float sc = tree.transform.lossyScale.y;
                cap.radius = 0.35f / sc; cap.height = 4f / sc;
                cap.center = tree.transform.InverseTransformPoint(treePos[i] + Vector3.up * 2f);
            }
            for (int i = 0; i < 9; i++)
                RoomKit.Prop(outside, RoomKit.KenneyPath(i % 3 == 0 ? "pottedPlant" : "plantSmall3"), new Vector3(7.2f + i * 2.4f, 0f, -0.9f), i * 33f, i % 3 == 0 ? 1.1f : 0.55f, false, true, false);
            for (int i = 0; i < 4; i++) LampPost(outside, new Vector3(-2f + i * 11f, 0f, -5.2f));
            RoomKit.Prop(outside, RoomKit.PolyHavenPath("painted_wooden_bench"), new Vector3(12f, 0f, -4.2f), 180f, 1.6f, true);
            RoomKit.Prop(outside, RoomKit.PolyHavenPath("fire_hydrant"), new Vector3(W + 1.5f, 0f, -1.5f), 0f, 0.8f);
            RoomKit.Prop(outside, RoomKit.PolyHavenPath("metal_trash_can"), new Vector3(-1.2f, 0f, -1.4f), 0f, 0.8f);
            RoomKit.Prop(outside, RoomKit.PolyHavenPath("planter_box_01"), new Vector3(0.6f, 0f, -1.3f), 0f, 0.6f, true);
            RoomKit.Prop(outside, RoomKit.PolyHavenPath("planter_box_01"), new Vector3(5.4f, 0f, -1.3f), 0f, 0.6f, true);
            for (int i = 0; i < 3; i++)
                RoomKit.Prop(outside, RoomKit.PolyHavenPath("concrete_road_barrier"), new Vector3(W + 4f, 0f, -6f - i * 2.2f), 90f, 2f, true);

            // Assembly point (south car park, 18 m from the façade).
            var ap = new GameObject("AssemblyPoint");
            ap.transform.SetParent(outside, false);
            ap.transform.position = new Vector3(6f, 0f, -16f);
            var apc = ap.AddComponent<AssemblyPoint>();
            apc.radius = 6f;
            ap.tag = "AssemblyPoint";
            var post = new GameObject("AssemblySignPost");
            post.transform.SetParent(ap.transform, false);
            post.transform.localPosition = Vector3.zero;
            EditorKit.Part("Pole", PrimitiveType.Cylinder, post.transform, new Vector3(0f, 1.2f, 0f), new Vector3(0.07f, 1.2f, 0.07f), EditorKit.Mat("Out_PoleGrey", new Color(0.55f, 0.56f, 0.58f), 0.5f, 0.7f));
            FacilityKit.WallSign(post.transform, "AssemblySign", FacilityKit.SignKind.Assembly, new Vector3(0f, 2.3f, 0.05f), Quaternion.Euler(0f, 0f, 0f), 0.55f);
            FacilityKit.WallSign(post.transform, "AssemblySignBack", FacilityKit.SignKind.Assembly, new Vector3(0f, 2.3f, -0.05f), Quaternion.Euler(0f, 180f, 0f), 0.55f);
            var paint = EditorKit.Mat("Out_AssemblyGreen", new Color(0.05f, 0.5f, 0.28f), 0.3f);
            RoomKit.Slab(outside, "AssemblyMarking", new Vector3(6f, 0.004f, -16f), new Vector3(10f, 0.008f, 7f), paint, 1f, false, false);
            RoomKit.Slab(outside, "AssemblyMarkingInner", new Vector3(6f, 0.006f, -16f), new Vector3(9.6f, 0.008f, 6.6f), _asphalt, 4f, false, false);
            TextKit.Label(outside, "AssemblyGroundText", "POINT DE RASSEMBLEMENT", new Vector3(6f, 0.012f, -12.9f), new Vector3(90f, 180f, 0f), 0.35f, Color.white, 9f, 0.6f);

            City(outside);
        }

        static void LampPost(Transform parent, Vector3 pos)
        {
            var go = new GameObject("LampPost");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var dark = EditorKit.Mat("Out_LampGrey", new Color(0.18f, 0.19f, 0.2f), 0.55f, 0.7f);
            go.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
            {
                new Vector2(0.11f, 0f), new Vector2(0.11f, 0.35f), new Vector2(0.06f, 0.45f), new Vector2(0.05f, 4.2f), new Vector2(0.035f, 4.6f), new Vector2(0f, 4.62f)
            }, 16, true, false), "M_LampPole");
            go.AddComponent<MeshRenderer>().sharedMaterial = dark;
            var arm = ProcMesh.Save(ProcMesh.Tube(new[] { new Vector3(0f, 4.4f, 0f), new Vector3(0f, 4.6f, 0.3f), new Vector3(0f, 4.6f, 0.9f) }, 0.03f, 8, 4), "M_LampArm");
            var armGo = new GameObject("Arm"); armGo.transform.SetParent(go.transform, false);
            armGo.AddComponent<MeshFilter>().sharedMesh = arm; armGo.AddComponent<MeshRenderer>().sharedMaterial = dark;
            EditorKit.Part("Head", PrimitiveType.Cube, go.transform, new Vector3(0f, 4.58f, 1.0f), new Vector3(0.22f, 0.07f, 0.5f), dark);
            EditorKit.Part("Lens", PrimitiveType.Cube, go.transform, new Vector3(0f, 4.54f, 1.0f), new Vector3(0.18f, 0.01f, 0.42f), EditorKit.Mat("Out_LampLens", new Color(0.95f, 0.92f, 0.85f), 0.8f, 0f, new Color(1.2f, 1.1f, 0.9f)), null, false, false);
            var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.12f; col.height = 4.6f; col.center = new Vector3(0f, 2.3f, 0f);
        }

        // ================================================================== safety installations

        static void Safety()
        {
            var cp = EquipmentBuilder.Prefab("CallPoint");
            // Call points at every final exit and storey exit (1.4 m).
            WallItem(cp, new Vector3(1.6f, 1.4f, 0.16f), 0f);              // main entrance (inside, beside door)
            WallItem(cp, new Vector3(29.84f, 1.4f, 7.3f), -90f);           // east exit
            WallItem(cp, new Vector3(22.6f, 1.4f, 15.84f), 180f);          // stair exit
            WallItem(cp, new Vector3(24.4f, 1.4f, 9.33f), 180f);           // stair door (corridor side)
            // Extinguishers: water + CO2 pairs at exits / corridor, specialist units near the risks.
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Water", new Vector3(7.2f, 0f, 9.33f), Quaternion.Euler(0f, 180f, 0f));
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_CO2", new Vector3(7.8f, 0f, 9.33f), Quaternion.Euler(0f, 180f, 0f), false);
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Water", new Vector3(15.2f, 0f, 7.07f), Quaternion.identity);
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Foam", new Vector3(26.0f, 0f, 7.07f), Quaternion.identity);
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_CO2", new Vector3(10.0f, 0f, 9.47f), Quaternion.identity);          // inside electrical room
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Powder", new Vector3(29.84f, 0f, 8.9f), Quaternion.Euler(0f, -90f, 0f));
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Water", new Vector3(21.9f, 0f, 5.5f), Quaternion.Euler(0f, -90f, 0f)); // office, near kitchen door
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_CO2", new Vector3(8.1f, 0f, 5.8f), Quaternion.Euler(0f, 90f, 0f));   // office west wall
            EquipmentBuilder.PlaceExtinguisherStation(s_Equip, "EXT_Water", new Vector3(4.4f, 0f, 0.16f), Quaternion.identity); // reception
            // Kitchen: fire blanket next to the cooker, gas valve, hose reel in the corridor.
            WallItem(EquipmentBuilder.Prefab("FireBlanketStation"), new Vector3(22.08f, 0f, 1.2f), 90f);
            WallItem(EquipmentBuilder.Prefab("GasValve"), new Vector3(28.9f, 0f, 0.16f), 0f);
            WallItem(EquipmentBuilder.Prefab("HoseReel"), new Vector3(12.0f, 0f, 9.33f), 180f);
            // First-aid point in reception (kit + gloves on the counter, sign).
            var kit = EquipmentBuilder.Prefab("FirstAidKit");
            if (kit != null)
            {
                var k = (GameObject)PrefabUtility.InstantiatePrefab(kit, s_Equip);
                k.transform.position = new Vector3(4.0f, 0.78f, 3.55f);
                k.transform.rotation = Quaternion.Euler(0f, 160f, 0f);
            }
            var gloves = EquipmentBuilder.Prefab("GlovesBox");
            if (gloves != null)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(gloves, s_Equip);
                g.transform.position = new Vector3(4.5f, 0.78f, 3.55f);
            }
            FacilityKit.WallSign(s_Equip, "FirstAidSign", FacilityKit.SignKind.FirstAid, new Vector3(4.0f, 2.05f, 6.92f), Quaternion.Euler(0f, 180f, 0f), 0.22f);
            FacilityKit.WallSign(s_Equip, "AedSign", FacilityKit.SignKind.AED, new Vector3(7.6f, 2.0f, 6.92f), Quaternion.Euler(0f, 180f, 0f), 0.22f);
            FacilityKit.WallSign(s_Equip, "CallPointSign", FacilityKit.SignKind.CallPoint, new Vector3(1.6f, 1.75f, 0.16f), Quaternion.identity, 0.15f, false);

            // Exit signs: above each final exit and hanging along the corridor pointing to the nearest exit.
            FacilityKit.WallSign(s_Equip, "ExitSign_Main", FacilityKit.SignKind.ExitDown, new Vector3(3f, 2.5f, 0.16f), Quaternion.identity, 0.2f);
            FacilityKit.WallSign(s_Equip, "ExitSign_East", FacilityKit.SignKind.ExitDown, new Vector3(29.84f, 2.45f, 8.2f), Quaternion.Euler(0f, -90f, 0f), 0.2f);
            FacilityKit.WallSign(s_Equip, "ExitSign_North", FacilityKit.SignKind.ExitDown, new Vector3(23.6f, 2.45f, 15.84f), Quaternion.Euler(0f, 180f, 0f), 0.2f);
            FacilityKit.WallSign(s_Equip, "ExitSign_StairDoor", FacilityKit.SignKind.ExitDown, new Vector3(23.6f, 2.45f, 9.47f), Quaternion.identity, 0.18f, false);
            float[] hangX = { 3f, 10f, 17f, 24f, 28f };
            foreach (float hx in hangX)
            {
                // Corridor: west part → main entrance through reception (left = -X), east part → east exit (+X).
                bool toWest = hx < 12f;
                FacilityKit.HangingExitSign(s_Equip, new Vector3(hx, 2.45f, 8.2f), Quaternion.Euler(0f, toWest ? 180f : 0f, 0f), false, H);
            }
            FacilityKit.HangingExitSign(s_Equip, new Vector3(15f, 2.4f, 4.0f), Quaternion.Euler(0f, 90f, 0f), false, H);  // office → corridor doors
            FacilityKit.HangingExitSign(s_Equip, new Vector3(26f, 2.4f, 4.5f), Quaternion.Euler(0f, 90f, 0f), true, H);   // kitchen → corridor
            FacilityKit.HangingExitSign(s_Equip, new Vector3(3f, 2.6f, 5.2f), Quaternion.Euler(0f, 180f, 0f), FacilityKit.SignKind.ExitDown, FacilityKit.SignKind.ExitDown, 3.0f); // reception: entrance straight ahead

            // Alarm sounders/beacons in the corridor, reception, office, kitchen.
            FacilityKit.AlarmSounder(s_Equip, new Vector3(9f, 2.45f, 9.33f), Quaternion.Euler(0f, 180f, 0f));
            FacilityKit.AlarmSounder(s_Equip, new Vector3(20f, 2.45f, 9.33f), Quaternion.Euler(0f, 180f, 0f));
            FacilityKit.AlarmSounder(s_Equip, new Vector3(0.16f, 2.45f, 5.5f), Quaternion.Euler(0f, 90f, 0f));
            FacilityKit.AlarmSounder(s_Equip, new Vector3(15f, 2.45f, 0.16f), Quaternion.identity);
            FacilityKit.AlarmSounder(s_Equip, new Vector3(26f, 2.45f, 6.93f), Quaternion.Euler(0f, 180f, 0f));
            // Detectors in every room, sprinklers in office + archive (switched on by scenarios).
            foreach (var r in s_Rooms)
            {
                var c = r.transform.position;
                var b = r.GetComponent<BoxCollider>().size;
                int n = Mathf.Max(1, Mathf.RoundToInt(b.x * b.z / 40f));
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) / n;
                    Vector3 p = b.x > b.z ? new Vector3(c.x - b.x * 0.5f + b.x * t, H - 0.01f, c.z + 0.3f) : new Vector3(c.x + 0.3f, H - 0.01f, c.z - b.z * 0.5f + b.z * t);
                    FacilityKit.Detector(s_Equip, p, r);
                }
            }
            for (int i = 0; i < 4; i++) FacilityKit.Sprinkler(s_Equip, new Vector3(10f + i * 3.5f, H - 0.01f, 3.5f), rOffice);
            for (int i = 0; i < 2; i++) FacilityKit.Sprinkler(s_Equip, new Vector3(13f + i * 2.5f, H - 0.01f, 12.7f), rArchive);
        }

        // ================================================================== systems

        static void Systems(DoorSet doors)
        {
            var powerGo = new GameObject("PowerSystem");
            powerGo.transform.SetParent(s_Systems, false);
            var power = powerGo.AddComponent<PowerSystem>();
            var pso = new SerializedObject(power);
            var circuits = pso.FindProperty("circuits");
            circuits.arraySize = 4;
            string[] names = { "Lighting", "Office sockets", "Kitchen", "Electrical room / servers" };
            for (int c = 0; c < 4; c++)
            {
                s_CircuitLights.TryGetValue(c, out var l);
                s_CircuitLamps.TryGetValue(c, out var r);
                FireLabSceneBuilder.SetCircuit(circuits.GetArrayElementAtIndex(c), names[c], l ?? new List<Light>(), r ?? new List<Renderer>());
            }
            var em = pso.FindProperty("emergencyLights");
            em.arraySize = s_Emergency.Count;
            for (int i = 0; i < s_Emergency.Count; i++) em.GetArrayElementAtIndex(i).objectReferenceValue = s_Emergency[i];
            pso.ApplyModifiedPropertiesWithoutUndo();

            var alarmGo = new GameObject("AlarmSystem");
            alarmGo.transform.SetParent(s_Systems, false);
            var alarm = alarmGo.AddComponent<AlarmSystem>();
            FacilityKit.WireAlarm(alarm, power);

            var fsGo = new GameObject("FireSystem");
            fsGo.transform.SetParent(s_Systems, false);
            var fs = fsGo.AddComponent<FireSystem>();
            EditorKit.Wire(fs, "visualPrefab", FireLabSceneBuilder.VisualPrefab());
            EditorKit.SetBool(fs, "igniteStartingFuels", false); // scenarios ignite

            var sensorGo = new GameObject("PlayerSmokeSensor");
            sensorGo.transform.SetParent(s_Systems, false);
            var sensor = sensorGo.AddComponent<PlayerSmokeSensor>();
            var smokeVol = sensorGo.AddComponent<Volume>();
            smokeVol.isGlobal = true; smokeVol.priority = 10f; smokeVol.weight = 0f;
            smokeVol.sharedProfile = FireLabSceneBuilder.SmokeProfile();
            EditorKit.Wire(sensor, "smokeVolume", smokeVol);

            // Smoke layers per room.
            var smokeLayerMat = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_SmokeLayer.mat");
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_Smoke_Soft.mat");
            foreach (var r in s_Rooms) FireLabSceneBuilder.SmokeLayer(r, smokeLayerMat, smokeMat);

            // Debug panels: fire (F9), environment (F4).
            var dbg = new GameObject("Debug_Fire").AddComponent<FireDebugPanel>();
            dbg.transform.SetParent(s_Systems, false);
            ConfigurePanel(dbg, "FIRE", "Fire simulation", Key.F9);
            var envDbg = new GameObject("Debug_FS-T4").AddComponent<EnvironmentDebugPanel>();
            envDbg.transform.SetParent(s_Systems, false);
            ConfigurePanel(envDbg, "FS-T4", "Simulation environment", Key.F4);

            // Exits.
            AddExit(doors.mainEntrance, "EXIT_MAIN", "Entrée principale", true, new Vector3(3f, 0f, -3f));
            AddExit(doors.eastExit, "EXIT_EAST", "Sortie de secours Est", false, new Vector3(W + 2.5f, 0f, 8.2f));
            AddExit(doors.stairExit, "EXIT_NORTH", "Sortie de secours Nord (escalier)", false, new Vector3(23.6f, 0f, D + 2.5f));
        }

        static void ConfigurePanel(DebugPanel p, string code, string title, Key key)
        {
            EditorKit.SetString(p, "taskCode", code);
            EditorKit.SetString(p, "title", title);
            var so = new SerializedObject(p);
            so.FindProperty("toggleKey").intValue = (int)key;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddExit(FireDoorLink door, string id, string fr, bool main, Vector3 outside)
        {
            if (door == null) return;
            var e = door.gameObject.AddComponent<EmergencyExit>();
            e.exitId = id; e.displayNameFR = fr; e.isMainEntrance = main;
            var o = new GameObject(id + "_Outside");
            o.transform.SetParent(door.transform, true);
            o.transform.position = outside;
            e.outsidePoint = o.transform;
            var blockGo = new GameObject("Blocker");
            blockGo.transform.SetParent(door.transform, false);
            blockGo.transform.localPosition = new Vector3(door.width * 0.5f, 1f, 0f);
            var ob = blockGo.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Box; ob.size = new Vector3(door.width + 0.4f, 2f, 1.2f); ob.carving = true;
            EditorKit.Wire(e, "blocker", ob);
            door.gameObject.tag = "Exit";
            s_Exits.Add(e);
        }

        // ================================================================== lighting / post / probes

        static void Lighting()
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(s_Systems, false);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2.2f; sun.color = new Color(1f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft; sun.lightmapBakeType = LightmapBakeType.Mixed;
            sunGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.sun = sun;
            // HDRI sky + ambient.
            var hdri = AssetDatabase.LoadAssetAtPath<Cubemap>(EditorUtil.ImportedRoot + "/PolyHaven/HDRI/kloppenheim_06_puresky_2k.hdr");
            if (hdri != null)
            {
                var sky = new Material(Shader.Find("Skybox/Cubemap")) { name = "Sky_Kloppenheim" };
                sky.SetTexture("_Tex", hdri);
                sky.SetFloat("_Exposure", 1.0f);
                string sp = "Assets/_Project/Art/Generated/Materials/Sky_Kloppenheim.mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(sp);
                if (existing != null) { EditorUtility.CopySerialized(sky, existing); sky = existing; } else AssetDatabase.CreateAsset(sky, sp);
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 1.0f;
            }
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            // Global post: ACES, bloom, slight contrast, SSAO from the renderer feature.
            var volGo = new GameObject("Global Volume");
            volGo.transform.SetParent(s_Systems, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = PostProfile();
            // Reflection probes per room (rendered once at start by ProbeRefresher).
            foreach (var r in s_Rooms)
            {
                var pg = new GameObject("Probe_" + r.roomName);
                pg.transform.SetParent(s_Systems, false);
                pg.transform.position = r.transform.position + Vector3.up * 0.2f;
                var probe = pg.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.size = r.GetComponent<BoxCollider>().size + new Vector3(0.2f, 0.4f, 0.2f);
                probe.boxProjection = true;
                probe.resolution = 128;
                probe.importance = 2;
                s_Probes.Add(probe);
            }
            var pr = new GameObject("ProbeRefresher").AddComponent<ProbeRefresher>();
            pr.transform.SetParent(s_Systems, false);
            EditorKit.WireArray(pr, "probes", s_Probes.ToArray());
            // Lightmap settings (Tools > Lighting > Bake does the bake; batch keeps it realtime for speed).
            Lightmapping.lightingSettings = LightingSettingsAsset();
        }

        static LightingSettings LightingSettingsAsset()
        {
            const string path = "Assets/_Project/Settings/FireBuildingLighting.lighting";
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (ls == null) { ls = new LightingSettings { name = "FireBuildingLighting" }; AssetDatabase.CreateAsset(ls, path); }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.mixedBakeMode = MixedLightingMode.Shadowmask;
            ls.lightmapResolution = 12f;
            ls.lightmapMaxSize = 2048;
            ls.directSampleCount = 16;
            ls.indirectSampleCount = 128;
            ls.filteringMode = LightingSettings.FilterMode.Auto;
            EditorUtility.SetDirty(ls);
            return ls;
        }

        static VolumeProfile PostProfile()
        {
            const string path = "Assets/_Project/Settings/BuildingPostProfile.asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (p != null) AssetDatabase.DeleteAsset(path);
            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bloom = p.Add<Bloom>(true); bloom.intensity.Override(0.35f); bloom.threshold.Override(1.1f); bloom.scatter.Override(0.6f);
            var ca = p.Add<ColorAdjustments>(true); ca.postExposure.Override(0.35f); ca.contrast.Override(8f); ca.saturation.Override(5f);
            var wb = p.Add<WhiteBalance>(true); wb.temperature.Override(4f);
            var vg = p.Add<Vignette>(true); vg.intensity.Override(0.18f); vg.smoothness.Override(0.5f);
            var sm = p.Add<ShadowsMidtonesHighlights>(true); sm.shadows.Override(new Vector4(1f, 1f, 1.03f, 0f));
            foreach (var c in p.components) AssetDatabase.AddObjectToAsset(c, p);
            EditorUtility.SetDirty(p);
            return p;
        }

        // ================================================================== navigation

        static void NavMesh()
        {
            SetAgentRadius(0.28f);
            var surfaceGo = new GameObject("NavMeshSurface");
            surfaceGo.transform.SetParent(s_Root, false);
            var surface = surfaceGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            Bake(surface);
        }

        /// <summary>Walkable floor. Everything that can burn (layer Fire: desks, chairs, shelves) is an obstacle like the rest.</summary>
        public static void Bake(NavMeshSurface surface)
        {
            int mask = ~0;
            foreach (var l in new[] { "Interactable", "NPC", "Player", "Smoke", "UI" })
            {
                int i = LayerMask.NameToLayer(l);
                if (i >= 0) mask &= ~(1 << i);
            }
            mask &= ~(1 << 2); // Ignore Raycast (room triggers)
            surface.layerMask = mask;
            surface.BuildNavMesh();
            if (surface.navMeshData != null)
            {
                string path = "Assets/_Project/Scenes/FireBuilding_NavMesh.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(surface.navMeshData, path);
                surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            }
        }

        static void SetAgentRadius(float r)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var settings = so.FindProperty("m_Settings");
            if (settings == null || settings.arraySize == 0) return;
            var s0 = settings.GetArrayElementAtIndex(0);
            s0.FindPropertyRelative("agentRadius").floatValue = r;
            s0.FindPropertyRelative("agentHeight").floatValue = 1.8f;
            s0.FindPropertyRelative("agentClimb").floatValue = 0.2f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ================================================================== anchors / directory / player

        static Transform Anchor(string name, Vector3 pos, float yaw = 0f)
        {
            var t = new GameObject(name).transform;
            t.SetParent(s_Anchors, false);
            t.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            s_AnchorList.Add(t);
            return t;
        }

        static void Anchors()
        {
            Anchor("Spawn_Office", new Vector3(17.5f, 0f, 5.6f), 200f);
            Anchor("Spawn_Kitchen", new Vector3(25.5f, 0f, 6.2f), 160f);
            Anchor("Spawn_Corridor", new Vector3(4.5f, 0f, 8.2f), 90f);
            Anchor("Spawn_Reception", new Vector3(3f, 0f, 2.0f), 0f);
            Anchor("Spawn_Outside", new Vector3(6f, 0f, -12f), 0f);
            for (int i = 0; i < s_DeskSpots.Count; i++) Anchor("Desk_" + i.ToString("00"), s_DeskSpots[i], s_DeskYaws[i]);
            Anchor("NPC_Kitchen_0", new Vector3(24.3f, 0f, 3.6f), 0f);
            Anchor("NPC_Kitchen_1", new Vector3(27.1f, 0f, 5.1f), 180f);
            Anchor("NPC_Reception", new Vector3(5.2f, 0f, 4.3f), 180f);
            Anchor("NPC_Meeting_0", new Vector3(2.6f, 0f, 12.4f), 90f);
            Anchor("NPC_Meeting_1", new Vector3(4.4f, 0f, 11.6f), -90f);
            Anchor("NPC_Copy", new Vector3(28.0f, 0f, 14.4f), 0f);
            Anchor("Victim_Kitchen", new Vector3(26.5f, 0f, 1.6f), 0f);
            Anchor("Victim_Corridor", new Vector3(16.5f, 0f, 8.2f), 90f);
            Anchor("FirstAid_Station", new Vector3(17f, 0f, -15.8f), 0f);
            Anchor("Ambulance_Bay", new Vector3(24f, 0f, -16f), 90f);
            foreach (var fuel in Object.FindObjectsByType<FuelObject>())
                if (fuel.name.StartsWith("Fire_")) s_AnchorList.Add(fuel.transform);
        }

        static readonly string[] s_Names = { "Sami", "Leila", "Karim", "Ines", "Youssef", "Amira", "Mehdi", "Sarra", "Nabil", "Rania", "Hichem", "Olfa" };

        /// <summary>Twelve colleagues with mixed evacuation behaviour (cooperative majority, one guideable,
        /// one freezer, one panicker per area) at desks, kitchen, reception, meeting room and copy room.</summary>
        static readonly HashSet<SeatAnchor> s_TakenSeats = new HashSet<SeatAnchor>();

        static void Npcs()
        {
            var root = Child(s_Root, "People");
            s_TakenSeats.Clear();
            Child(s_Systems, "DebugGizmos").gameObject.AddComponent<CharacterDebugGizmos>();
            var lift = Anchor("LiftLobby", new Vector3(1.2f, 0f, 1.4f), -90f);
            var spots = new List<(Vector3 pos, float yaw, CharAction act, NpcPersonality pers)>
            {
                (s_DeskSpots[0], s_DeskYaws[0], CharAction.Sit, NpcPersonality.Cooperative),
                (s_DeskSpots[3], s_DeskYaws[3], CharAction.Sit, NpcPersonality.Guideable),
                (s_DeskSpots[4], s_DeskYaws[4], CharAction.Sit, NpcPersonality.Cooperative),
                (s_DeskSpots[7], s_DeskYaws[7], CharAction.Sit, NpcPersonality.Freezer),
                (s_DeskSpots[8], s_DeskYaws[8], CharAction.Sit, NpcPersonality.Panicker),
                (s_DeskSpots[11], s_DeskYaws[11], CharAction.Sit, NpcPersonality.Cooperative),
                (new Vector3(23.6f, 0f, 2.3f), 80f, CharAction.Talk, NpcPersonality.Cooperative),
                (new Vector3(25.0f, 0f, 2.5f), -100f, CharAction.Phone, NpcPersonality.Guideable),
                (new Vector3(5.2f, 0f, 4.3f), 180f, CharAction.Sit, NpcPersonality.Cooperative),
                (new Vector3(2.6f, 0f, 12.35f), -90f, CharAction.Sit, NpcPersonality.Cooperative),
                (new Vector3(4.4f, 0f, 13.1f), 90f, CharAction.Sit, NpcPersonality.Cooperative),
                (new Vector3(27.4f, 0f, 12.6f), 90f, CharAction.FoldArms, NpcPersonality.Cooperative),
            };
            for (int i = 0; i < spots.Count; i++)
            {
                var prefab = CharacterBuilder.NpcPrefab(CharacterBuilder.Cast[i % CharacterBuilder.Cast.Length]);
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                go.name = "NPC_" + s_Names[i];
                go.transform.SetPositionAndRotation(spots[i].pos, Quaternion.Euler(0f, spots[i].yaw, 0f));
                var npc = go.GetComponent<NpcAgent>();
                SeatAnchor seat = null;
                if (spots[i].act == CharAction.Sit)
                {
                    float best = 1.1f;
                    foreach (var sa in s_Seats)
                    {
                        Vector3 d = sa.transform.position - spots[i].pos; d.y = 0f;
                        if (d.magnitude < best && !s_TakenSeats.Contains(sa)) { best = d.magnitude; seat = sa; }
                    }
                    if (seat == null) throw new System.Exception("[Seats] no chair within 1.1 m for seated NPC " + s_Names[i] + " at " + spots[i].pos);
                    s_TakenSeats.Add(seat);
                    Vector3 f = seat.transform.forward; f.y = 0f;
                    go.transform.SetPositionAndRotation(new Vector3(seat.transform.position.x, seat.Stand.position.y, seat.transform.position.z), Quaternion.LookRotation(f));
                }
                EditorKit.SetString(npc, "displayName", s_Names[i]);
                var so = new SerializedObject(npc);
                so.FindProperty("personality").enumValueIndex = (int)spots[i].pers;
                so.FindProperty("workAction").intValue = (int)spots[i].act;
                so.FindProperty("reactionDelay").floatValue = 1f + (i * 0.37f) % 2.5f;
                so.FindProperty("liftLobby").objectReferenceValue = lift;
                so.FindProperty("seat").objectReferenceValue = seat;
                so.ApplyModifiedPropertiesWithoutUndo();
                var talk = go.GetComponent<NpcInteraction>();
                if (talk != null) EditorKit.SetString(talk, "displayName", s_Names[i]);
                s_AnchorList.Add(go.transform);
            }
        }

        /// <summary>FS-T2 scenario runner + hazard zones, FS-T3 evaluation + HUD + guide marker, debug panels F2/F3.</summary>
        static void TrainingSystems()
        {
            var library = ScenarioLibraryBuilder.Build();
            var runnerGo = new GameObject("ScenarioRunner");
            runnerGo.transform.SetParent(s_Systems, false);
            var runner = runnerGo.AddComponent<Project.FS.Scenario.ScenarioRunner>();
            EditorKit.WireArray(runner, "library", library.ToArray());
            var dbg2 = new GameObject("Debug_FS-T2").AddComponent<Project.FS.Scenario.ScenarioDebugPanel>();
            dbg2.transform.SetParent(s_Systems, false);
            ConfigurePanel(dbg2, "FS-T2", "Scenario logic", Key.F2);

            // Hazard zones (authored): archive door while it burns, lift lobby during the alarm, cooker while the oil burns.
            Hazard("Hazard_ArchiveDoor", new Vector3(14f, 1f, 8.4f), new Vector3(1.6f, 2f, 1.6f), "HAZARD_HOT_DOOR",
                "Fire behind this door: do not open it, move on", "Feu derrière cette porte : ne pas ouvrir, continuer", Project.FS.Scenario.HazardZone.When.RoomBurning, rArchive);
            Hazard("Hazard_LiftLobby", new Vector3(1.3f, 1f, 1.4f), new Vector3(1.8f, 2f, 1.8f), "HAZARD_LIFT_LOBBY",
                "Lift lobby: never use the lift during a fire", "Palier ascenseur : jamais l'ascenseur en cas d'incendie", Project.FS.Scenario.HazardZone.When.AlarmRaised, null);
            Hazard("Hazard_Cooker", new Vector3(26f, 1f, 1.0f), new Vector3(1.6f, 2f, 1.2f), "HAZARD_COOKER",
                "Too close to the burning oil: protect yourself behind the blanket", "Trop près de l'huile en feu : se protéger derrière la couverture", Project.FS.Scenario.HazardZone.When.RoomBurning, rKitchen);

            var evalGo = new GameObject("Evaluation");
            evalGo.transform.SetParent(s_Systems, false);
            evalGo.AddComponent<Project.FS.Evaluation.EvaluationController>();
            var hud = evalGo.AddComponent<Project.FS.Evaluation.TrainingHUD>();
            const string ui = "Assets/_Project/Audio/Imported/Kenney/InterfaceSounds/Audio/";
            EditorKit.Wire(hud, "stepDoneClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "confirmation_002.ogg"));
            EditorKit.Wire(hud, "warningClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "error_004.ogg"));
            EditorKit.Wire(hud, "alarmCueClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "bong_001.ogg"));
            EditorKit.Wire(hud, "markerPrefab", GuideMarkerPrefab());
            var dbg3 = new GameObject("Debug_FS-T3").AddComponent<Project.FS.Evaluation.EvaluationDebugPanel>();
            dbg3.transform.SetParent(s_Systems, false);
            ConfigurePanel(dbg3, "FS-T3", "Guidance + evaluation", Key.F3);
        }

        static void Hazard(string name, Vector3 pos, Vector3 size, string code, string en, string fr, Project.FS.Scenario.HazardZone.When when, FireRoom room)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_Systems, false);
            go.transform.position = pos;
            go.layer = 2;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var z = go.AddComponent<Project.FS.Scenario.HazardZone>();
            z.code = code; z.messageEN = en; z.messageFR = fr; z.activeWhen = when; z.room = room;
            z.severity = DecisionSeverity.Warning;
        }

        static Project.FS.Evaluation.GuideMarker GuideMarkerPrefab()
        {
            const string path = "Assets/_Project/Prefabs/UI/GuideMarker.prefab";
            EditorKit.EnsureFolder("Assets/_Project/Prefabs/UI");
            var root = new GameObject("GuideMarker");
            try
            {
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var mat = EditorKit.Mat("Guide_Cyan", new Color(0.1f, 0.8f, 1f), 0.5f, 0f, new Color(0.3f, 1.6f, 2.2f));
                var cone = new GameObject("Chevron");
                cone.transform.SetParent(visual, false);
                cone.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
                cone.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.09f, 0f), new Vector2(0f, 0.16f) }, 4, true, false), "M_GuideChevron");
                cone.AddComponent<MeshRenderer>().sharedMaterial = mat;
                var l = new GameObject("Glow").AddComponent<Light>();
                l.transform.SetParent(root.transform, false);
                l.type = LightType.Point; l.range = 1.5f; l.intensity = 0.8f; l.color = new Color(0.3f, 0.85f, 1f); l.shadows = LightShadows.None;
                var gm = root.AddComponent<Project.FS.Evaluation.GuideMarker>();
                EditorKit.Wire(gm, "visual", visual);
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<Project.FS.Evaluation.GuideMarker>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>B8: first-aid point (table, kit, gloves, AED, water), AED cabinet in reception, ambulance with
        /// rescuers, emergency call, first-aid director + HUD, ST1-ST4 debug panels (F5-F8).</summary>
        static void FirstAidSystems()
        {
            var fa = Child(s_Root, "FirstAid");
            var station = s_AnchorList.Find(t => t.name == "FirstAid_Station");
            Vector3 c = station != null ? station.position : new Vector3(8f, 0f, -14f);
            Physics.SyncTransforms();
            var table = RoomKit.Prop(fa, RoomKit.KenneyPath("table"), c + new Vector3(0f, 0f, 1.6f), 0f, 1.2f, true);
            Physics.SyncTransforms();
            float top = table != null ? RoomKit.Bounds(table).max.y : 0.75f;
            void OnTable(string prefab, Vector3 off, float yaw)
            {
                var pf = EquipmentBuilder.Prefab(prefab);
                if (pf == null) return;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, fa);
                go.transform.SetPositionAndRotation(c + new Vector3(off.x, top + 0.005f, 1.6f + off.z), Quaternion.Euler(0f, yaw, 0f));
            }
            OnTable("FirstAidKit", new Vector3(-0.35f, 0f, 0f), 180f);
            OnTable("GlovesBox", new Vector3(0.15f, 0f, 0.1f), 170f);
            OnTable("AED", new Vector3(0.45f, 0f, -0.05f), 190f);
            FacilityKit.WallSign(fa, "FirstAidPointSign", FacilityKit.SignKind.FirstAid, c + new Vector3(0f, 2.1f, 2.3f), Quaternion.Euler(0f, 180f, 0f), 0.4f);
            EditorKit.Part("SignPole", PrimitiveType.Cylinder, fa, c + new Vector3(0f, 1.0f, 2.32f), new Vector3(0.06f, 1.0f, 0.06f), EditorKit.Mat("Out_PoleGrey", new Color(0.55f, 0.56f, 0.58f), 0.5f, 0.7f));
            // Water point: barrel + hose, cool running water within reach of both victims.
            var water = new GameObject("WaterStation");
            water.transform.SetParent(fa, false);
            water.transform.position = c + new Vector3(0f, 0f, -1.6f);
            var barrel = new GameObject("Barrel");
            barrel.transform.SetParent(water.transform, false);
            barrel.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Lathe(new[]
            {
                new Vector2(0.27f, 0f), new Vector2(0.3f, 0.05f), new Vector2(0.3f, 0.4f), new Vector2(0.31f, 0.45f), new Vector2(0.3f, 0.5f), new Vector2(0.3f, 0.85f), new Vector2(0.26f, 0.9f), new Vector2(0f, 0.9f)
            }, 28, true, false), "M_WaterBarrel");
            barrel.AddComponent<MeshRenderer>().sharedMaterial = EditorKit.Mat("FA_BarrelBlue", new Color(0.1f, 0.35f, 0.75f), 0.55f);
            barrel.AddComponent<CapsuleCollider>().radius = 0.3f;
            var hose = new GameObject("Hose");
            hose.transform.SetParent(water.transform, false);
            hose.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(ProcMesh.Tube(new[]
            {
                new Vector3(0.25f, 0.8f, 0f), new Vector3(0.5f, 0.6f, 0.2f), new Vector3(0.7f, 0.05f, 0.4f), new Vector3(1.2f, 0.03f, 0.9f), new Vector3(1.0f, 0.03f, 1.3f)
            }, 0.018f, 8, 5), "M_GardenHose");
            hose.AddComponent<MeshRenderer>().sharedMaterial = EditorKit.Mat("FA_HoseGreen", new Color(0.15f, 0.5f, 0.2f), 0.4f);
            for (int i = 0; i < 6; i++)
                EditorKit.Part("Bottle" + i, PrimitiveType.Cylinder, water.transform, new Vector3(-0.5f - (i % 3) * 0.1f, 0.15f, (i / 3) * 0.1f), new Vector3(0.08f, 0.15f, 0.08f),
                    EditorKit.Mat("FA_BottleBlue", new Color(0.6f, 0.8f, 0.95f, 0.6f), 0.9f));
            water.AddComponent<Project.FirstAid.WaterSource>().radius = 3.6f;
            TextKit.Label(water.transform, "Label", "EAU / WATER / " + ArabicShaper.Shape("ماء"), new Vector3(0f, 1.0f, -0.32f), Vector3.zero, 0.05f, Color.white, 1f, 0.12f);
            // Cooling with running water is also possible at the kitchen sink and the hose reel.
            AddWater(new Vector3(24.5f, 0.9f, 0.5f), 1.8f);
            AddWater(new Vector3(12f, 1f, 9.0f), 2.5f);
            // AED cabinet in reception (under the AED sign).
            RoomKit.Slab(fa, "AedShelf", new Vector3(7.6f, 1.0f, 6.78f), new Vector3(0.45f, 0.03f, 0.3f), EditorKit.Mat("FA_ShelfGreen", new Color(0.05f, 0.5f, 0.3f), 0.5f), 1f);
            var aedPf = EquipmentBuilder.Prefab("AED");
            if (aedPf != null)
            {
                var a = (GameObject)PrefabUtility.InstantiatePrefab(aedPf, fa);
                a.transform.SetPositionAndRotation(new Vector3(7.6f, 1.02f, 6.78f), Quaternion.Euler(0f, 180f, 0f));
            }

            // Ambulance + rescuers.
            var road = Anchor("Ambulance_Road", new Vector3(58f, 0f, -16f), -90f);
            var bay = s_AnchorList.Find(t => t.name == "Ambulance_Bay");
            var amb = new GameObject("Ambulance");
            amb.transform.SetParent(s_Outside, false);
            var model = RoomKit.Prop(amb.transform, EditorUtil.ImportedRoot + "/Kenney/CarKit/ambulance.fbx", Vector3.zero, 0f, 5.4f, true, false, false, false);
            var box = amb.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.2f, 0f); box.size = new Vector3(2.2f, 2.4f, 5.4f);
            var beacons = new List<Light>();
            foreach (float x in new[] { -0.6f, 0.6f })
            {
                var l = new GameObject("Beacon").AddComponent<Light>();
                l.transform.SetParent(amb.transform, false);
                l.transform.localPosition = new Vector3(x, 2.7f, 1.8f);
                l.type = LightType.Point; l.range = 9f; l.intensity = 4f; l.color = new Color(0.15f, 0.35f, 1f); l.shadows = LightShadows.None;
                beacons.Add(l);
            }
            TextKit.Label(amb.transform, "Livery", "PROTECTION CIVILE  198  " + ArabicShaper.Shape("الحماية المدنية"), new Vector3(1.12f, 1.4f, 0f), new Vector3(0f, -90f, 0f), 0.14f, new Color(0.75f, 0.1f, 0.08f), 4.5f, 0.4f);
            var siren = amb.AddComponent<AudioSource>();
            siren.clip = ProceduralMedia.SirenLoop();
            siren.loop = true; siren.playOnAwake = false; siren.spatialBlend = 1f; siren.minDistance = 6f; siren.maxDistance = 90f;
            var rescuers = new List<NavMeshAgent>();
            string[] crew = { "Man_Worker", "Woman_Worker" };
            for (int i = 0; i < crew.Length; i++)
            {
                var pf = CharacterBuilder.NpcPrefab(crew[i]);
                if (pf == null) continue;
                var r = (GameObject)PrefabUtility.InstantiatePrefab(pf, fa);
                PrefabUtility.UnpackPrefabInstance(r, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                r.name = "Rescuer_" + (i + 1);
                foreach (var comp in new System.Type[] { typeof(XRInteractableBridge), typeof(XRSimpleInteractable), typeof(NpcInteraction), typeof(NpcAgent) })
                {
                    var cmp = r.GetComponent(comp);
                    if (cmp != null) Object.DestroyImmediate(cmp);
                }
                r.transform.position = new Vector3(60f + i, 0f, -16f);
                rescuers.Add(r.GetComponent<NavMeshAgent>());
            }
            var ambComp = amb.AddComponent<Project.FirstAid.Ambulance>();
            EditorKit.Wire(ambComp, "road", road);
            EditorKit.Wire(ambComp, "bay", bay);
            EditorKit.WireArray(ambComp, "beacons", beacons.ToArray());
            EditorKit.Wire(ambComp, "siren", siren);
            EditorKit.WireArray(ambComp, "rescuers", rescuers.ToArray());
            EditorKit.Wire(ambComp, "victimArea", station);
            amb.transform.SetPositionAndRotation(road.position, road.rotation);

            var sys = new GameObject("FirstAidSystems");
            sys.transform.SetParent(s_Systems, false);
            var call = sys.AddComponent<Project.FirstAid.EmergencyCall>();
            EditorKit.Wire(call, "ambulance", ambComp);
            sys.AddComponent<Project.FirstAid.FirstAidDirector>();
            sys.AddComponent<Project.FirstAid.FirstAidHUD>();
            sys.AddComponent<Project.Campaign.DemoDirector>();
            var keys = new[] { Key.F5, Key.F6, Key.F7, Key.F8 };
            string[] titles = { "Scene safety + situation", "Examination + vitals", "Gestures + objects + validation", "Alert + Protection civile handover" };
            for (int i = 0; i < 4; i++)
            {
                var p = new GameObject("Debug_ST" + (i + 1)).AddComponent<Project.FirstAid.FirstAidDebugPanel>();
                p.transform.SetParent(s_Systems, false);
                ConfigurePanel(p, "ST" + (i + 1), titles[i], keys[i]);
                var so = new SerializedObject(p);
                so.FindProperty("task").enumValueIndex = i;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static void AddWater(Vector3 pos, float radius)
        {
            var w = new GameObject("WaterPoint");
            w.transform.SetParent(s_Systems, false);
            w.transform.position = pos;
            w.AddComponent<Project.FirstAid.WaterSource>().radius = radius;
        }

        static void Directory()
        {
            var go = new GameObject("BuildingDirectory");
            go.transform.SetParent(s_Systems, false);
            var d = go.AddComponent<BuildingDirectory>();
            EditorKit.WireArray(d, "exits", s_Exits.ToArray());
            EditorKit.WireArray(d, "rooms", s_Rooms.ToArray());
            EditorKit.WireArray(d, "anchors", s_AnchorList.ToArray());
            var so = new SerializedObject(d);
            var fp = so.FindProperty("footprint");
            fp.boundsValue = new Bounds(new Vector3(W * 0.5f, 1.5f, D * 0.5f), new Vector3(W + 0.4f, 3f, D + 0.4f));
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Player()
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigBuilder.PrefabPath);
            if (rigPrefab == null) rigPrefab = PlayerRigBuilder.Build();
            var spawn = s_AnchorList.Find(t => t.name == "Spawn_Office");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
        }

        static void CapturePoints()
        {
            void Cap(string room, int i, Vector3 p, Vector3 e) => new GameObject("CapturePoint_" + room + "_" + i).transform.SetPositionAndRotation(p, Quaternion.Euler(e));
            Cap("Reception", 1, new Vector3(0.8f, 1.65f, 0.8f), new Vector3(10f, 50f, 0f));
            Cap("Reception", 2, new Vector3(7.3f, 1.65f, 6.4f), new Vector3(10f, 225f, 0f));
            Cap("Reception", 3, new Vector3(3.0f, 1.65f, 6.6f), new Vector3(8f, 180f, 0f));
            Cap("Reception", 4, new Vector3(6.8f, 1.65f, 0.7f), new Vector3(8f, 300f, 0f));
            Cap("Office", 1, new Vector3(8.5f, 1.7f, 5.4f), new Vector3(14f, 120f, 0f));
            Cap("Office", 2, new Vector3(21.4f, 1.7f, 0.6f), new Vector3(12f, 300f, 0f));
            Cap("Office", 3, new Vector3(17.6f, 1.65f, 3.4f), new Vector3(10f, 270f, 0f));
            Cap("Office", 4, new Vector3(12.8f, 1.3f, 3.0f), new Vector3(22f, 205f, 0f));
            Cap("Kitchen", 1, new Vector3(22.6f, 1.7f, 6.4f), new Vector3(14f, 135f, 0f));
            Cap("Kitchen", 2, new Vector3(29.3f, 1.7f, 6.4f), new Vector3(14f, 215f, 0f));
            Cap("Kitchen", 3, new Vector3(26.0f, 1.6f, 2.4f), new Vector3(22f, 180f, 0f));
            Cap("Kitchen", 4, new Vector3(25.5f, 1.65f, 0.7f), new Vector3(8f, 20f, 0f));
            Cap("Corridor", 1, new Vector3(0.6f, 1.65f, 8.2f), new Vector3(5f, 90f, 0f));
            Cap("Corridor", 2, new Vector3(29.4f, 1.65f, 8.2f), new Vector3(5f, 270f, 0f));
            Cap("Corridor", 3, new Vector3(14.0f, 1.65f, 7.6f), new Vector3(5f, 60f, 0f));
            Cap("Corridor", 4, new Vector3(20.0f, 1.65f, 9.0f), new Vector3(5f, 200f, 0f));
            Cap("Electrical", 1, new Vector3(7.5f, 1.65f, 15.5f), new Vector3(12f, 140f, 0f));
            Cap("Electrical", 2, new Vector3(9.0f, 1.65f, 9.8f), new Vector3(10f, 30f, 0f));
            Cap("Archive", 1, new Vector3(11.3f, 1.75f, 9.8f), new Vector3(14f, 60f, 0f));
            Cap("Archive", 2, new Vector3(16.6f, 1.7f, 15.5f), new Vector3(12f, 225f, 0f));
            Cap("Meeting", 1, new Vector3(6.5f, 1.65f, 9.9f), new Vector3(12f, 320f, 0f));
            Cap("Meeting", 2, new Vector3(0.6f, 1.65f, 15.4f), new Vector3(12f, 135f, 0f));
            Cap("Stairwell", 1, new Vector3(25.5f, 1.65f, 10.0f), new Vector3(10f, 330f, 0f));
            Cap("Stairwell", 2, new Vector3(23.6f, 2.6f, 15.3f), new Vector3(20f, 200f, 0f));
            Cap("Outside", 1, new Vector3(6f, 1.7f, -24f), new Vector3(6f, 15f, 0f));
            Cap("Outside", 2, new Vector3(-8f, 2.5f, -9f), new Vector3(8f, 55f, 0f));
            Cap("Outside", 3, new Vector3(36f, 2.2f, -8f), new Vector3(6f, 300f, 0f));
            Cap("Outside", 4, new Vector3(15f, 14f, -26f), new Vector3(28f, 0f, 0f));
            Cap("Outside", 5, new Vector3(6f, 1.7f, -9f), new Vector3(2f, 180f, 0f));    // car park -> backdrop buildings
            Cap("Outside", 6, new Vector3(-2.5f, 1.7f, -1.5f), new Vector3(8f, 255f, 0f)); // pavement / lawn edge
            Cap("Outside", 7, new Vector3(33f, 1.7f, -3f), new Vector3(4f, 110f, 0f));    // east side
            Cap("City", 1, new Vector3(15f, 60f, -70f), new Vector3(38f, 0f, 0f));        // aerial
            Cap("City", 2, new Vector3(6f, 1.7f, -20f), new Vector3(0f, 90f, 0f));      // from the assembly point, east
            Cap("City", 3, new Vector3(6f, 1.7f, -20f), new Vector3(0f, 270f, 0f));     // west
            Cap("OfficeDoorA", 1, new Vector3(15.6f, 1.6f, 4.6f), new Vector3(18f, -35f, 0f));
            Cap("OfficeDoorB", 1, new Vector3(18.4f, 1.6f, 4.4f), new Vector3(14f, 25f, 0f));
        }

        static void RetireLegacyScenes()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path.Contains("Sandbox_FS-T1") || s.path.Contains("FireLab_B2"));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
