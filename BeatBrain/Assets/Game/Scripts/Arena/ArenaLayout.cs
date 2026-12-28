using UnityEngine;

namespace BeatBrain
{
    internal sealed class ArenaLayout
    {
        // Each section occupies 18 x 12. All solids are islands with clear perimeter lanes.
        static readonly (float x, float y, float w, float h, float cx, float cy)[] Sections =
        {
            (7, 5, 6, 1.4f, 13, 8),
            (10, 6, 1.5f, 5, 5, 4),
            (6, 7, 3.2f, 3, 12, 4),
            (11, 4, 5, 1.6f, 5, 8)
        };

        const int Count = 8, Nodes = Count * 4;
        const float Clearance = .82f;
        readonly Rect[] boxes = new Rect[Count];
        readonly Transform[] bodies = new Transform[Count];
        readonly int[] hp = new int[Count];
        readonly ArenaBattle.WeaponPickup[] loot;
        readonly System.Random random = new System.Random();
        readonly int[] order = { 0, 1, 2, 3 };
        int previous = -1;
        bool dirty;

        public ArenaLayout(PrototypeArena world, Transform root, ArenaBattle.WeaponPickup[] supplies)
        {
            loot = supplies;
            for (int i = 0; i < Count; i++)
            {
                bool crate = i >= 4;
                var body = world.Box(root, crate ? "Ammo crate" : "Cover", 0, 0, 1, 1,
                    crate ? 0xFFA848 : 0x7065A6, 1);
                bodies[i] = body;
                body.gameObject.AddComponent<BoxCollider2D>();
                world.Box(body, "Inset", 0, 0, .94f, .86f, crate ? 0x442A22 : 0x282745, 2);
                if (crate)
                {
                    for (int n = -1; n <= 1; n++)
                    {
                        world.Box(body, "Cartridge", n * .19f, 0, .12f, .41f, 0xFFD474, 3);
                        world.Box(body, "Cap", n * .19f, .24f, .08f, .08f, 0xFFF2BA, 3);
                    }
                }
                else
                {
                    world.Box(body, "Edge", 0, .42f, .94f, .055f, 0xB4A3E6, 3);
                    for (int n = -1; n <= 1; n += 2)
                        world.Box(body, "Brace", n * .38f, 0, .035f, .83f, 0x514976, 3);
                }
            }
        }

        public void Generate()
        {
            int key, flips;
            do
            {
                for (int i = 3; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                key = flips = random.Next(16);
                foreach (int id in order) key = key * 4 + id;
            } while (key == previous);
            previous = key;
            for (int i = 0; i < 4; i++)
            {
                var s = Sections[order[i]];
                int sx = (i & 1) == 0 ? -1 : 1, sy = i < 2 ? -1 : 1;
                bool flip = (flips & (1 << i)) != 0;
                Place(i, sx * (flip ? 18 - s.x : s.x), sy * s.y, s.w, s.h);
                Place(i + 4, sx * (flip ? 18 - s.cx : s.cx), sy * s.cy, 1.25f, 1.25f);
            }
            dirty = true;
        }

        void Place(int i, float x, float y, float w, float h)
        {
            x *= PrototypeArena.ArenaScale;
            y *= PrototypeArena.ArenaScale;
            if (i < 4)
            {
                w *= PrototypeArena.ArenaScale;
                h *= PrototypeArena.ArenaScale;
            }
            boxes[i] = new Rect(x - w / 2, y - h / 2, w, h);
            bodies[i].position = new Vector3(x, y, 0);
            bodies[i].localScale = new Vector3(w, h, 1);
            bodies[i].gameObject.SetActive(true);
            hp[i] = i < 4 ? -1 : 15;
            if (i >= 4) bodies[i].GetComponent<SpriteRenderer>().color = new Color32(255, 168, 72, 255);
        }

        public void Damage(int i, int damage)
        {
            if (i < 4 || hp[i] <= 0 || damage <= 0) return;
            hp[i] = Mathf.Max(0, hp[i] - damage);
            if (hp[i] > 0)
            {
                bodies[i].GetComponent<SpriteRenderer>().color = new Color32(255, 102, 55, 255);
                return;
            }
            bodies[i].gameObject.SetActive(false);
            var drop = loot[i - 4];
            drop.body.position = bodies[i].position;
            drop.body.gameObject.SetActive(true);
            dirty = true;
        }

        static bool Axis(float p, float d, float low, float high, ref float enter, ref float exit)
        {
            if (Mathf.Abs(d) < .000001f) return p >= low && p <= high;
            float a = (low - p) / d, b = (high - p) / d;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return exit >= enter;
        }

        // Clip the whole segment, including fast shots crossing a thin wall in one frame.
        public int Clip(Vector2 p, Vector2 dir, ref float distance, out Vector2 normal, float pad = 0)
        {
            int index = -1;
            normal = Vector2.zero;
            for (int i = 0; i < Count; i++)
            {
                if (hp[i] == 0) continue;
                Rect b = boxes[i];
                float enter = 0, exit = distance;
                if (!Axis(p.x, dir.x, b.xMin - pad, b.xMax + pad, ref enter, ref exit)) continue;
                float xTime = enter;
                if (!Axis(p.y, dir.y, b.yMin - pad, b.yMax + pad, ref enter, ref exit)) continue;
                if (exit <= .00001f) continue;
                distance = enter;
                index = i;
                normal = enter > xTime ? new Vector2(0, -Mathf.Sign(dir.y)) : new Vector2(-Mathf.Sign(dir.x), 0);
            }
            return index;
        }

        public bool Blocked(Vector2 a, Vector2 b, float pad = 0)
        {
            float t = 1;
            return Clip(a, b - a, ref t, out _, pad) >= 0;
        }

        public Vector2 ClearPoint(Vector2 p, float pad)
        {
            for (int i = 0; i < Count; i++)
            {
                if (hp[i] == 0) continue;
                var b = boxes[i];
                Vector2 v = p - b.center;
                float x = b.width * .5f + pad - Mathf.Abs(v.x);
                float y = b.height * .5f + pad - Mathf.Abs(v.y);
                if (x <= 0 || y <= 0) continue;
                if (x < y) p.x += Mathf.Sign(v.x) * x;
                else p.y += Mathf.Sign(v.y) * y;
            }
            return p;
        }

        public Vector2 Slide(Vector2 from, Vector2 to)
        {
            float t = 1;
            Vector2 delta = to - from;
            if (Clip(from, delta, ref t, out Vector2 normal, Clearance) < 0) return to;
            Vector2 edge = from + delta * t + normal * .005f;
            Vector2 slide = delta - normal * Vector2.Dot(delta, normal);
            float left = 1 - t;
            Clip(edge, slide, ref left, out _, Clearance);
            return ClearPoint(edge + slide * left, Clearance + .005f);
        }

        // All enemies share the same visibility graph and shortest paths to the player.
        readonly Vector2[] corners = new Vector2[Nodes];
        readonly float[,] edges = new float[Nodes, Nodes];
        readonly float[] cost = new float[Nodes];
        readonly bool[] done = new bool[Nodes];
        int nodes;
        Vector2 goal;

        void Rebuild()
        {
            nodes = 0;
            for (int i = 0; i < Count; i++)
            {
                if (hp[i] == 0) continue;
                Rect b = boxes[i];
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        corners[nodes++] = b.center + new Vector2(x * (b.width / 2 + 1), y * (b.height / 2 + 1));
            }
            for (int i = 0; i < nodes; i++)
                for (int j = 0; j < i; j++)
                    edges[i, j] = edges[j, i] = Blocked(corners[i], corners[j], Clearance)
                        ? float.PositiveInfinity : Vector2.Distance(corners[i], corners[j]);
        }

        public void RouteTo(Vector2 hero)
        {
            Vector2 target = ClearPoint(hero, Clearance + .04f);
            if (!dirty && (target - goal).sqrMagnitude < .01f) return;
            if (dirty) Rebuild();
            dirty = false;
            goal = target;
            for (int i = 0; i < nodes; i++)
            {
                done[i] = false;
                cost[i] = Blocked(corners[i], goal, Clearance) ? float.PositiveInfinity : Vector2.Distance(corners[i], goal);
            }
            for (int n = 0; n < nodes; n++)
            {
                int best = -1;
                for (int j = 0; j < nodes; j++)
                    if (!done[j] && (best < 0 || cost[j] < cost[best])) best = j;
                done[best] = true;
                for (int j = 0; j < nodes; j++)
                    if (!done[j]) cost[j] = Mathf.Min(cost[j], cost[best] + edges[best, j]);
            }
        }

        public bool NeedsDetour(Vector2 from) => Blocked(from, goal, Clearance);

        public Vector2 Waypoint(Vector2 from)
        {
            if (!NeedsDetour(from)) return goal;
            Vector2 next = goal;
            float best = float.PositiveInfinity;
            for (int i = 0; i < nodes; i++)
            {
                float distance = Vector2.Distance(from, corners[i]);
                if (distance < .03f || distance + cost[i] >= best || Blocked(from, corners[i], Clearance)) continue;
                best = distance + cost[i];
                next = corners[i];
            }
            return next;
        }
    }
}
