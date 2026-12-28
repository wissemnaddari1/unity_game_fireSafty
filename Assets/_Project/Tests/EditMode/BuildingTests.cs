using System.Collections.Generic;
using NUnit.Framework;
using Project.EditorTools;
using Project.FS.Environment;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.Tests
{
    /// <summary>The saved building: nothing in the air, burnable furniture part of the solid world.</summary>
    public class BuildingTests
    {
        Scene _scene;
        Transform _root;

        [OneTimeSetUp]
        public void Open()
        {
            _scene = EditorSceneManager.OpenScene(StartSceneOpener.FireBuildingPath, OpenSceneMode.Additive);
            foreach (var go in _scene.GetRootGameObjects()) if (go.name == "FireBuilding") _root = go.transform;
            Assert.IsNotNull(_root, "FireBuilding root");
        }

        [OneTimeTearDown]
        public void Shut() => EditorSceneManager.CloseScene(_scene, true);

        [Test]
        public void NothingFloatsAboveItsTable()
        {
            var bad = new List<string>();
            foreach (var (item, gap, on) in PropSupport.Floating(_root))
                bad.Add(item.name + " " + item.position.ToString("F2") + ": " + (gap * 100f).ToString("F0") + " cm over " + on);
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>Signs, shelves and pictures have a wall behind them, things stand on something.</summary>
        [Test]
        public void EverythingIsHeldBySomething()
        {
            var bad = new List<string>();
            foreach (var (item, held) in PropSupport.Hanging(_root))
                if (item.name != "FirstAidPointSign") // on its pole, outside
                    bad.Add(item.parent.name + "/" + item.name + " " + item.position.ToString("F2") + " held " + held.ToString("F2"));
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>The tiled band of the façade ran 50 cm high across the entrance and the emergency exits.</summary>
        [Test]
        public void NothingStandsAcrossTheOutsideDoorways()
        {
            var bad = new List<string>();
            foreach (var (wall, a, b, outward, door) in BuildingBuilder.Doorways)
            {
                Vector3 dir = (b - a).normalized;
                Vector3 mid = a + dir * (door.start + door.width * 0.5f) + Vector3.up * 0.95f;
                var free = new Bounds(mid, Vector3.zero);
                Vector3 half = dir * (door.width * 0.5f - 0.12f) + outward * 0.6f + Vector3.up * 0.8f;
                free.Encapsulate(mid + half); free.Encapsulate(mid - half);
                foreach (var r in _root.GetComponentsInChildren<MeshRenderer>())
                    if (r.bounds.Intersects(free) && !PartOfADoor(r.transform)) // leaves, frame and the post between two leaves
                        bad.Add(wall + ": " + r.transform.parent.name + "/" + r.name + " " + r.bounds.ToString("F2"));
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        static bool PartOfADoor(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name.StartsWith("Door_")) return true;
            return false;
        }

        /// <summary>A colleague led outside goes round the building, never back through it.</summary>
        [Test]
        public void TheWayRoundTheBuilding()
        {
            var f = new Bounds(new Vector3(15f, 1.5f, 8f), new Vector3(30.4f, 3f, 16.4f));
            Vector3 goal = new Vector3(6f, 0f, -16f);
            Assert.AreEqual(goal, Project.AI.NpcAgent.AroundTheBuilding(f, new Vector3(3f, 0f, -1f), goal), "in the open: straight to it");
            Vector3 east = Project.AI.NpcAgent.AroundTheBuilding(f, new Vector3(31f, 0f, 8.2f), goal);
            Assert.Greater(east.x, 30.2f); Assert.Less(east.z, 0f);
            Vector3 north = Project.AI.NpcAgent.AroundTheBuilding(f, new Vector3(23.6f, 0f, 17f), goal);
            Assert.Greater(north.x, 30.2f, "the nearer end of the building"); Assert.Greater(north.z, 16.2f);
            Vector3 west = Project.AI.NpcAgent.AroundTheBuilding(f, new Vector3(4f, 0f, 17f), goal);
            Assert.Less(west.x, 0f, "the nearer end of the building"); Assert.Greater(west.z, 16.2f);
            // Corner after corner they get there: standing on a corner, the next target is not that same corner.
            Vector3 at = new Vector3(22.7f, 0f, -2.3f), far = new Vector3(13.9f, 0f, 20.6f);
            for (int leg = 0; leg < 4 && at != far; leg++) at = Project.AI.NpcAgent.AroundTheBuilding(f, at, far);
            Assert.AreEqual(far, at, "stuck at a corner");
        }

        [Test]
        public void NoLetteringIsCutOff()
        {
            var bad = new List<string>();
            foreach (var t in PropSupport.CutOff(_root)) bad.Add(t.parent.name + "/" + t.name + " " + t.position.ToString("F1"));
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void ArabicLettersDoNotOverlap()
        {
            var bad = PropSupport.CrowdedLetters(_root);
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void WallItemsDoNotHangOnWindows()
        {
            // Openings of the outer walls and the glass partition, as rectangles seen from above (x, z, width, depth).
            var glass = new Dictionary<string, Rect>
            {
                { "west window (reception)", Rect.MinMaxRect(0f, 2.05f, 0.45f, 4.95f) },
                { "west window (meeting room)", Rect.MinMaxRect(0f, 10.55f, 0.45f, 13.45f) },
                { "east window (kitchen)", Rect.MinMaxRect(29.55f, 2.05f, 30f, 4.55f) },
                { "glass partition (office)", Rect.MinMaxRect(7.75f, 1.25f, 8.25f, 5.35f) },
            };
            var bad = new List<string>();
            foreach (var group in new[] { "Furniture", "SafetyEquipment" })
                foreach (Transform t in _root.Find(group))
                {
                    if (!(t.name.Contains("Artwork") || t.name.Contains("television") || t.name.Contains("Whiteboard") || t.name.StartsWith("Station_"))) continue;
                    var b = new Bounds(t.position, Vector3.one * 0.1f);
                    foreach (var m in t.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(m.bounds);
                    var r = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
                    foreach (var g in glass) if (g.Value.Overlaps(r)) bad.Add(t.name + " " + b.center.ToString("F2") + " on the " + g.Key);
                }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void EveryLevelHasEarlyDebris()
        {
            foreach (var id in new[] { "F1", "F2", "F3" })
            {
                float route = float.MaxValue, exit = float.MaxValue;
                foreach (var s in _root.GetComponentsInChildren<DebrisSpot>(true))
                {
                    var so = new UnityEditor.SerializedObject(s);
                    var arming = so.FindProperty("arming");
                    for (int i = 0; i < arming.arraySize; i++)
                    {
                        var a = arming.GetArrayElementAtIndex(i);
                        if (a.FindPropertyRelative("scenario").stringValue != id) continue;
                        float after = a.FindPropertyRelative("orAfterSeconds").floatValue;
                        Assert.Greater(after, 0f, s.name + " in " + id + " waits for steps only");
                        if (s.Type == DebrisSpot.Kind.Route) route = Mathf.Min(route, after); else exit = Mathf.Min(exit, after);
                    }
                }
                Assert.LessOrEqual(route, 60f, id);
                Assert.LessOrEqual(exit, 90f, id);
            }
        }
    }
}
