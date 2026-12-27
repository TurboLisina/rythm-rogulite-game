using UnityEngine;

namespace BeatBrain
{
    internal sealed class ArenaBattle
    {
        sealed class Enemy
        {
            public Transform body, hpBar, face;
            public bool ranged;
            public int hp, maxHp, spawnBeat;
            public float attackAt;
            public Vector2 lockedAim;
        }

        struct Bolt
        {
            public Transform body;
            public Vector2 velocity;
        }

        readonly Transform root = new GameObject("Battle").transform;
        readonly Enemy[] enemies = new Enemy[3];
        readonly Bolt[] bolts = new Bolt[10];
        readonly Vector2 limits;
        int boltIndex, beat, cycle;
        float hurtUntil;
        public bool Active => root.gameObject.activeSelf;
        public int Health { get; private set; }
        public int Kills { get; private set; }

        public ArenaBattle(PrototypeArena arena, Vector2 walls)
        {
            limits = walls - Vector2.one * .65f;
            for (int i = 0; i < enemies.Length; i++)
            {
                bool ranged = i == 1;
                Transform body = new GameObject(ranged ? "Gunner" : "Hunter").transform;
                body.SetParent(root, false);
                int color = ranged ? 0xFFA629 : 0xFF426A;
                var shell = arena.Box(body, "Armor", 0, 0, .76f, .76f, color, 1);
                if (ranged) shell.localRotation = Quaternion.Euler(0, 0, 45);
                arena.Box(body, "Mask", 0, 0, .58f, .44f, 0x200F26, 2);
                var face = new GameObject("Aim").transform;
                face.SetParent(body, false);
                if (ranged)
                {
                    arena.Box(face, "Barrel", .42f, 0, .43f, .15f, color, 3);
                    arena.Box(face, "Lens", .11f, 0, .20f, .20f, 0xFFF9C2, 4);
                }
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        arena.Box(face, "Claw", .40f, side * .31f, .32f, .12f, color, 3);
                        arena.Box(face, "Eye", .12f, side * .11f, .14f, .08f, 0xFFF6DC, 4);
                    }
                }
                arena.Box(body, "HP base", 0, .68f, .94f, .12f, 0x090916, 5);
                enemies[i] = new Enemy {
                    body = body, face = face, ranged = ranged, maxHp = ranged ? 40 : 30,
                    hpBar = arena.Box(body, "HP", 0, .68f, .88f, .065f, color, 6)
                };
            }
            for (int i = 0; i < bolts.Length; i++)
            {
                var bolt = new GameObject("Enemy shot").transform;
                bolt.SetParent(root, false);
                arena.Box(bolt, "Tail", -.16f, 0, .42f, .11f, 0xFF582F, 7);
                arena.Box(bolt, "Shell", 0, 0, .31f, .31f, 0xFF8829, 8);
                arena.Box(bolt, "Core", 0, 0, .17f, .17f, 0xFFF5CE, 9);
                bolts[i].body = bolt;
            }
            root.gameObject.SetActive(false);
        }

        public void Dispose() { if (root) Object.Destroy(root.gameObject); }

        public void Reset(bool enabled)
        {
            root.gameObject.SetActive(enabled);
            if (!enabled) return;
            Health = 100;
            Kills = boltIndex = cycle = 0;
            beat = -1;
            hurtUntil = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                enemies[i].hp = 0;
                enemies[i].spawnBeat = i * 4;
                enemies[i].body.gameObject.SetActive(false);
            }
            foreach (var bolt in bolts) bolt.body.gameObject.SetActive(false);
        }

        static void SetHp(Enemy enemy, int value)
        {
            enemy.hp = Mathf.Max(0, value);
            float width = .88f * enemy.hp / enemy.maxHp;
            enemy.hpBar.localScale = new Vector3(width, .065f, 1);
            enemy.hpBar.localPosition = new Vector3((width - .88f) / 2, .68f, 0);
        }

        void Spawn(Enemy enemy, Vector2 hero)
        {
            Vector2 dir = Quaternion.Euler(0, 0, 25 + cycle++ * 137.5f) * Vector3.right;
            Vector2 pos = hero + dir * 5.2f;
            if (Mathf.Abs(pos.x) > limits.x) pos.x = hero.x - dir.x * 5.2f;
            if (Mathf.Abs(pos.y) > limits.y) pos.y = hero.y - dir.y * 5.2f;
            enemy.body.position = Vector2.Min(limits, Vector2.Max(-limits, pos));
            enemy.face.localScale = Vector3.one;
            enemy.body.gameObject.SetActive(true);
            enemy.attackAt = Time.time + 1.4f;
            enemy.lockedAim = Vector2.zero;
            SetHp(enemy, enemy.maxHp);
        }

        // Sweep the projectile segment so low frame rates do not skip a target.
        static float HitDistance(Vector2 from, Vector2 dir, Vector2 center, float radius)
        {
            Vector2 delta = center - from;
            float along = Vector2.Dot(delta, dir);
            float outside = delta.sqrMagnitude - radius * radius;
            if (outside <= 0) return 0;
            float disc = along * along - outside;
            if (along < 0 || disc < 0) return float.PositiveInfinity;
            return along - Mathf.Sqrt(disc);
        }

        public bool Hit(Vector2 from, Vector2 dir, float distance, int damage)
        {
            Enemy nearest = null;
            foreach (var enemy in enemies)
            {
                if (enemy.hp == 0) continue;
                float hit = HitDistance(from, dir, enemy.body.position, .49f);
                if (hit > distance) continue;
                nearest = enemy;
                distance = hit;
            }
            if (nearest == null) return false;
            SetHp(nearest, nearest.hp - damage);
            if (nearest.hp == 0)
            {
                Kills++;
                nearest.body.gameObject.SetActive(false);
                nearest.spawnBeat = beat + 8;
            }
            return true;
        }

        void Hurt(int damage, bool immune)
        {
            if (immune || Time.time < hurtUntil) return;
            Health = Mathf.Max(0, Health - damage);
            hurtUntil = Time.time + .6f;
        }

        public void Step(int currentBeat, Vector2 hero, bool immune)
        {
            if (!Active || currentBeat < 0 || Health == 0) return;
            bool newBeat = currentBeat > beat;
            beat = currentBeat;
            float dt = Time.deltaTime;
            foreach (var enemy in enemies)
            {
                if (enemy.hp == 0)
                {
                    if (newBeat && beat >= enemy.spawnBeat) Spawn(enemy, hero);
                    continue;
                }
                Vector2 pos = enemy.body.position;
                Vector2 delta = hero - pos;
                float distance = delta.magnitude;
                Vector2 dir = distance > .001f ? delta / distance : Vector2.right;
                if (!enemy.ranged)
                {
                    pos += dir * Mathf.Clamp(distance - .78f, 0, 2.45f * dt);
                    if (distance <= .98f && Time.time >= enemy.attackAt)
                    {
                        Hurt(12, immune);
                        enemy.attackAt = Time.time + 1.05f;
                    }
                }
                else if (Time.time >= enemy.attackAt - .4f)
                {
                    // Hold the original firing line during the wind-up so the player can dodge.
                    if (enemy.lockedAim == Vector2.zero) enemy.lockedAim = dir;
                    dir = enemy.lockedAim;
                    enemy.face.localScale = Vector3.one * 1.48f;
                    if (Time.time >= enemy.attackAt)
                    {
                        ref Bolt bolt = ref bolts[boltIndex++ % bolts.Length];
                        bolt.body.position = pos;
                        bolt.body.right = dir;
                        bolt.velocity = dir * 5.8f;
                        bolt.body.gameObject.SetActive(true);
                        enemy.attackAt = Time.time + 1.9f;
                        enemy.lockedAim = Vector2.zero;
                        enemy.face.localScale = Vector3.one;
                    }
                }
                else
                    pos += dir * Mathf.Clamp(distance - 4.7f, -2.2f * dt, 2.2f * dt);

                foreach (var other in enemies)
                {
                    if (other == enemy || other.hp == 0) continue;
                    Vector2 apart = pos - (Vector2)other.body.position;
                    if (apart.sqrMagnitude < 1)
                        pos += apart.normalized * Mathf.Min(2 * dt, (1 - apart.magnitude) * .5f);
                }
                enemy.face.right = dir;
                enemy.body.position = Vector2.Min(limits, Vector2.Max(-limits, pos));
            }

            foreach (var bolt in bolts)
            {
                if (!bolt.body.gameObject.activeSelf) continue;
                Vector2 from = bolt.body.position;
                Vector2 to = from + bolt.velocity * dt;
                if (HitDistance(from, bolt.velocity.normalized, hero, .60f) <= bolt.velocity.magnitude * dt)
                {
                    Hurt(10, immune);
                    bolt.body.gameObject.SetActive(false);
                }
                else if (Mathf.Abs(to.x) > limits.x + .65f || Mathf.Abs(to.y) > limits.y + .65f)
                    bolt.body.gameObject.SetActive(false);
                else bolt.body.position = to;
            }
        }

        public void DrawHud()
        {
            GUI.Box(new Rect(Screen.width - 188, 12, 176, 30), $"HP  {Health} / 100     KILLS  {Kills}");
        }
    }
}
