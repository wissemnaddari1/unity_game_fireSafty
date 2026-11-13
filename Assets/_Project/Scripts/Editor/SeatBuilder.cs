using System.Collections.Generic;
using Project.AI;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Project.EditorTools
{
    /// <summary>
    /// Seat anchors derived from each chair's own mesh (not from its yaw or the model's import axes):
    /// the seat surface is found by casting down onto the chair, the backrest by the hits well above it, and the
    /// sitter faces away from the backrest. StandAnchor sits behind the chair on the floor, SidePoint beside the
    /// chair front (way in / out), hand targets on the keyboard when there is one.
    /// </summary>
    public static class SeatBuilder
    {
        public const float StandBehind = 0.7f;
        public const float SideOffset = 0.5f;

        public static SeatAnchor Create(GameObject chair, Transform desk = null, Transform keyboard = null)
        {
            if (chair == null) return null;
            if (!Analyse(chair, out Vector3 seat, out Vector3 forward, out float floor)) { Debug.LogWarning("[Seats] no seat surface on " + chair.name); return null; }

            var go = new GameObject("SeatAnchor");
            go.transform.SetParent(chair.transform, true);
            go.transform.SetPositionAndRotation(seat, Quaternion.LookRotation(forward));
            go.transform.localScale = InverseScale(chair.transform);

            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // StandAnchor: first free standing spot (r 0.3 m) behind the chair, else beside it (wall / corner chairs).
            Vector3[] standCandidates =
            {
                seat - forward * StandBehind, seat + right * 0.75f, seat - right * 0.75f,
                seat + right * 0.7f + forward * 0.45f, seat - right * 0.7f + forward * 0.45f,
            };
            int pick = -1;
            for (int k = 0; k < standCandidates.Length && pick < 0; k++)
                if (SideClear(Flat(standCandidates[k], floor), chair, 0.3f) && OnNavMesh(Flat(standCandidates[k], floor))) pick = k;
            if (pick < 0)
            {
                Object.DestroyImmediate(go);
                Debug.LogWarning("[Seats] " + chair.name + " at " + seat.ToString("F2") + " has no free standing spot: decorative chair, no seat anchor.");
                return null;
            }
            var stand = Child(go.transform, "StandAnchor", Flat(standCandidates[pick], floor), forward);
            // SidePoint: the way in / out beside the chair front (on the stand side when the stand is lateral).
            bool preferB = pick == 2 || pick == 4;
            Vector3? sidePos = null;
            foreach (float fwd in new[] { 0.15f, 0f, -0.2f })
            {
                foreach (float sgn in preferB ? new[] { -1f, 1f } : new[] { 1f, -1f })
                {
                    Vector3 c = Flat(seat + right * (SideOffset * sgn) + forward * fwd, floor);
                    if (SideClear(c, chair)) { sidePos = c; break; }
                }
                if (sidePos.HasValue) break;
            }
            if (!sidePos.HasValue && pick != 0) sidePos = stand.position; // lateral stand spot is itself free
            if (!sidePos.HasValue)
            {
                Object.DestroyImmediate(go);
                Debug.LogWarning("[Seats] " + chair.name + " at " + seat.ToString("F2") + " cannot be entered from either side: decorative chair, no seat anchor.");
                return null;
            }
            var side = Child(go.transform, "SidePoint", sidePos.Value, forward);

            Transform hl = null, hr = null;
            if (keyboard != null)
            {
                var kb = RoomKit.Bounds(keyboard.gameObject);
                Vector3 top = new Vector3(kb.center.x, kb.max.y + 0.015f, kb.center.z);
                hl = Child(go.transform, "HandL", top - right * 0.11f - forward * 0.02f, forward);
                hr = Child(go.transform, "HandR", top + right * 0.11f - forward * 0.02f, forward);
            }
            var anchor = go.AddComponent<SeatAnchor>();
            anchor.Configure(chair.transform, stand, side, desk, hl, hr);
            return anchor;
        }

        /// <summary>Seat surface centre, sitter forward and floor height from the chair mesh.</summary>
        public static bool Analyse(GameObject chair, out Vector3 seat, out Vector3 forward, out float floor)
        {
            seat = Vector3.zero; forward = Vector3.forward;
            var b = RoomKit.Bounds(chair);
            floor = b.min.y;
            var temps = TempColliders(chair);
            try
            {
                var seatHits = new List<Vector3>();
                var highHits = new List<Vector3>();
                const int N = 16;
                for (int i = 0; i < N; i++)
                    for (int j = 0; j < N; j++)
                    {
                        var o = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / N), b.max.y + 0.5f, Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / N));
                        if (!CastDown(temps, o, out var hit)) continue;
                        float h = hit.point.y - floor;
                        if (h > 0.28f && h < 0.75f && hit.normal.y > 0.8f) seatHits.Add(hit.point);
                        else if (h >= 0.75f) highHits.Add(hit.point);
                    }
                if (seatHits.Count < 3) return false;
                // Seat height: the most common surface height (cushion top), then the centre of that surface.
                seatHits.Sort((p, q) => p.y.CompareTo(q.y));
                float y = seatHits[seatHits.Count / 2].y;
                Vector3 c = Vector3.zero; int n = 0;
                foreach (var p in seatHits) if (Mathf.Abs(p.y - y) < 0.04f) { c += p; n++; }
                c /= Mathf.Max(1, n);
                seat = new Vector3(c.x, y, c.z);
                if (highHits.Count > 0)
                {
                    Vector3 back = Vector3.zero;
                    foreach (var p in highHits) back += p;
                    back /= highHits.Count;
                    Vector3 f = seat - back; f.y = 0f;
                    if (f.sqrMagnitude > 0.0004f) { forward = f.normalized; return true; }
                }
                // Stool / no backrest: Kenney models face -Z.
                Vector3 k = chair.transform.rotation * Vector3.back; k.y = 0f;
                forward = k.normalized;
                return true;
            }
            finally { foreach (var t in temps) Object.DestroyImmediate(t); }
        }

        public static List<MeshCollider> TempColliders(GameObject go)
        {
            var list = new List<MeshCollider>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.GetComponentInParent<SeatAnchor>() != null) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                list.Add(mc);
            }
            Physics.SyncTransforms();
            return list;
        }

        public static bool CastDown(List<MeshCollider> cols, Vector3 origin, out RaycastHit best)
        {
            best = default;
            bool any = false;
            var ray = new Ray(origin, Vector3.down);
            foreach (var c in cols)
                if (c.Raycast(ray, out var h, 5f) && (!any || h.point.y > best.point.y)) { best = h; any = true; }
            return any;
        }

        /// <summary>Room for a person beside / behind the chair: free of walls and furniture. This chair, other
        /// chairs (movable, people pass between them) and people do not count.</summary>
        public static bool OnNavMesh(Vector3 p) =>
            NavMesh.CalculateTriangulation().vertices.Length == 0 || NavMesh.SamplePosition(p, out _, 0.25f, NavMesh.AllAreas);

        public static bool SideClear(Vector3 p, GameObject chair, float radius = 0.15f) => Blocker(p, chair, radius) == null;

        public static Collider Blocker(Vector3 p, GameObject chair, float radius = 0.15f)
        {
            Physics.SyncTransforms();
            var hits = Physics.OverlapCapsule(p + Vector3.up * (radius + 0.2f), p + Vector3.up * 1.5f, radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.transform.IsChildOf(chair.transform)) continue;
                if (h.GetComponentInParent<NpcAgent>() != null) continue;
                if (h.name.IndexOf("chair", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                return h;
            }
            return null;
        }

        static Transform Child(Transform parent, string name, Vector3 pos, Vector3 forward)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, true);
            t.SetPositionAndRotation(pos, Quaternion.LookRotation(forward));
            t.localScale = Vector3.one;
            return t;
        }

        static Vector3 Flat(Vector3 p, float y) => new Vector3(p.x, y, p.z);

        static Vector3 InverseScale(Transform t)
        {
            var s = t.lossyScale;
            return new Vector3(1f / Mathf.Max(1e-4f, s.x), 1f / Mathf.Max(1e-4f, s.y), 1f / Mathf.Max(1e-4f, s.z));
        }

        /// <summary>Furniture that people sit at gets its real shape as a collider (knees fit under the top).</summary>
        public static void UseMeshColliders(GameObject go)
        {
            if (go == null) return;
            foreach (var bc in go.GetComponents<BoxCollider>()) Object.DestroyImmediate(bc);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
    }

    /// <summary>
    /// Chair checks run at the end of every building build (the build fails on any wrong chair) and from
    /// Tools > Characters > Validate Seats: anchor on the seat surface, forward level and away from the backrest,
    /// toward the desk when there is one, StandAnchor on the NavMesh, SidePoint free of furniture.
    /// </summary>
    public static class SeatValidator
    {
        [MenuItem("Tools/Characters/Validate Seats", priority = 21)]
        static void Menu()
        {
            var fails = ValidateChairs(true);
            if (fails.Count == 0) Debug.Log("[Seats] all seat anchors valid.");
            else foreach (var f in fails) Debug.LogError("[Seats] " + f);
        }

        public static List<string> ValidateChairs(bool checkNavMesh)
        {
            var fails = new List<string>();
            var seats = Object.FindObjectsByType<SeatAnchor>(FindObjectsInactive.Include);
            bool hasNav = checkNavMesh && NavMesh.CalculateTriangulation().vertices.Length > 0;
            foreach (var s in seats)
            {
                string n = s.Chair != null ? s.Chair.name + "@" + s.transform.position.ToString("F2") : s.name;
                Vector3 f = s.transform.forward;
                if (Mathf.Abs(f.y) > 0.02f) fails.Add(n + ": seat forward not level " + f);
                if (s.Chair == null || s.Stand == null || s.Side == null) { fails.Add(n + ": missing chair / stand / side"); continue; }
                var temps = SeatBuilder.TempColliders(s.Chair.gameObject);
                try
                {
                    if (!SeatBuilder.CastDown(temps, s.transform.position + Vector3.up * 0.12f, out var hit) || Mathf.Abs(hit.point.y - s.transform.position.y) > 0.03f)
                        fails.Add(n + ": anchor is not on the seat surface");
                    // Backrest (chair surfaces well above the seat) must be behind the sitter.
                    var b = RoomKit.Bounds(s.Chair.gameObject);
                    Vector3 back = Vector3.zero; int k = 0;
                    for (int i = 0; i < 12; i++)
                        for (int j = 0; j < 12; j++)
                        {
                            var o = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / 12), b.max.y + 0.5f, Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / 12));
                            if (SeatBuilder.CastDown(temps, o, out var h2) && h2.point.y > s.transform.position.y + 0.2f) { back += h2.point; k++; }
                        }
                    if (k > 0)
                    {
                        back /= k;
                        if (Vector3.Dot(back - s.transform.position, f) > -0.05f) fails.Add(n + ": sitter would face the backrest");
                    }
                }
                finally { foreach (var t in temps) Object.DestroyImmediate(t); }
                if (s.Desk != null)
                {
                    Vector3 d = RoomKit.Bounds(s.Desk.gameObject).center - s.transform.position; d.y = 0f;
                    if (Vector3.Dot(f, d.normalized) < 0.5f) fails.Add(n + ": seat does not face its desk");
                }
                if (hasNav && !NavMesh.SamplePosition(s.Stand.position, out _, 0.3f, NavMesh.AllAreas)) fails.Add(n + ": StandAnchor is off the NavMesh");
                var blocker = SeatBuilder.Blocker(s.Side.position, s.Chair.gameObject);
                if (blocker != null) fails.Add(n + ": SidePoint blocked by " + blocker.name);
            }
            if (seats.Length == 0) fails.Add("no SeatAnchor in the open scene");
            return fails;
        }
    }
}
