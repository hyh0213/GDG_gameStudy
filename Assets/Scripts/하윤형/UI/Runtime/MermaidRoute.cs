using UnityEngine;

namespace DarkMaze.Mermaids
{
    // Single-level maze. Sample only on a new destination or when a door blocks a step.
    // Cells are closer than the body diameter, so a thin panel cannot fall between cells.
    internal sealed class MermaidRoute
    {
        const int Side = 129, Centre = Side * Side / 2;
        const float Cell = .5f, Radius = .39f;
        static readonly int[] Neighbours = { 1, -1, Side, -Side };
        readonly int[] queue = new int[Side * Side];
        readonly int[] parent = new int[Side * Side];
        readonly Collider[] overlaps = new Collider[12];
        readonly RaycastHit[] hits = new RaycastHit[12];
        readonly Collider player;
        readonly Vector3 height = Vector3.up * .48f;
        Vector3 origin;
        int remaining;

        public MermaidRoute(Collider player) => this.player = player;

        public bool Clear(Vector3 a, Vector3 b, float radius = Radius)
        {
            var delta = b - a;
            if (delta.sqrMagnitude < .000001f) return true;
            int n = Physics.SphereCastNonAlloc(a + height, radius, delta.normalized, hits,
                delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].collider != player) return false;
            return n < hits.Length;
        }

        bool Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * .15f, Vector3.down, .35f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        bool Walkable(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p + height, Radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (overlaps[i] != player) return false;
            return n < overlaps.Length && Ground(p);
        }

        Vector3 Point(int index) => origin + new Vector3(index % Side - Side / 2, 0,
            index / Side - Side / 2) * Cell;

        public void Plan(Vector3 from, Vector3 goal)
        {
            origin = from;
            remaining = 0;
            System.Array.Clear(parent, 0, parent.Length);
            parent[Centre] = -1;
            queue[0] = Centre;
            int end = 1, best = Centre;
            float nearest = (from - goal).sqrMagnitude;
            for (int i = 0; i < end && nearest > Cell * Cell * .51f; i++)
            {
                int here = queue[i];
                int x = here % Side, z = here / Side;
                if (x == 0 || z == 0 || x == Side - 1 || z == Side - 1) continue;
                foreach (int offset in Neighbours)
                {
                    int next = here + offset;
                    if (parent[next] != 0) continue;
                    parent[next] = -1;
                    var p = Point(next);
                    if (!Walkable(p)) continue;
                    parent[next] = here;
                    queue[end++] = next;
                    float distance = (p - goal).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    best = next;
                }
            }
            // Reuse the queue as a reversed route. A closed door leaves us on its near side.
            for (int i = best; i != Centre; i = parent[i]) queue[remaining++] = i;
        }

        public bool Next(Vector3 from, Vector3 goal, out Vector3 point)
        {
            point = goal;
            while (remaining > 0 && (Point(queue[remaining - 1]) - from).sqrMagnitude < .012f)
                remaining--;
            if (remaining == 0)
                return (from - goal).sqrMagnitude > .012f && Walkable(goal) && Clear(from, goal);
            // Look ahead around corners, but never cross a wall or a missing floor tile.
            for (int i = Mathf.Max(0, remaining - 5); i < remaining; i++)
            {
                var p = Point(queue[i]);
                if (!Clear(from, p) || !Ground((from + p) * .5f) || !Ground(p)) continue;
                remaining = i + 1;
                point = p;
                return true;
            }
            return false;
        }
    }
}
