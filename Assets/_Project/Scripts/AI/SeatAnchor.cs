using System.Collections.Generic;
using UnityEngine;

namespace Project.AI
{
    /// <summary>
    /// A place to sit, on a chair. The anchor's position is the centre of the seat surface, and its forward (+Z)
    /// is the direction the sitter faces (away from the backrest, toward the desk). The builder derives both from
    /// the chair's own geometry, so a model imported with any yaw still gets a correct seat; SeatValidator checks it.
    /// Children: StandAnchor (on the NavMesh, behind the chair: where the agent hands over), SidePoint (beside the
    /// chair front: the way in and out), optional HandL / HandR on the keyboard for seated work.
    /// </summary>
    public sealed class SeatAnchor : MonoBehaviour
    {
        [SerializeField] Transform standAnchor;
        [SerializeField] Transform sidePoint;
        [SerializeField] Transform handLeft;
        [SerializeField] Transform handRight;
        [SerializeField] Transform desk;
        [SerializeField] Transform chair;

        static readonly List<SeatAnchor> s_All = new List<SeatAnchor>();
        public static IReadOnlyList<SeatAnchor> All => s_All;

        public Transform Stand => standAnchor;
        public Transform Side => sidePoint;
        public Transform HandLeft => handLeft;
        public Transform HandRight => handRight;
        public Transform Desk => desk;
        public Transform Chair => chair;
        public Seating Occupant { get; set; }

        void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        void OnDisable() => s_All.Remove(this);

        /// <summary>Editor/builder wiring.</summary>
        public void Configure(Transform chairT, Transform stand, Transform side, Transform deskT, Transform left, Transform right)
        {
            chair = chairT; standAnchor = stand; sidePoint = side; desk = deskT; handLeft = left; handRight = right;
        }

        public static SeatAnchor Nearest(Vector3 p, float maxDistance)
        {
            SeatAnchor best = null;
            float bd = maxDistance * maxDistance;
            foreach (var s in s_All)
            {
                Vector3 d = s.transform.position - p; d.y = 0f;
                if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = s; }
            }
            return best;
        }
    }
}
