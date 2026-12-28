using UnityEngine;

namespace BeatBrain
{
    internal enum ThrowGrade { Miss, Great, Perfect }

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

        sealed class ThrownGun
        {
            public Transform body;
            public readonly SpriteRenderer[] trail = new SpriteRenderer[12];
            public Color trailColor;
            public float trailTime, trailWidth;
            public Transform[] sparks = new Transform[6];
            public Vector2 direction, origin;
            public int damage;
            public float age, impact;
            public bool shotgun;
            public void Hide()
            {
                body.gameObject.SetActive(false);
                foreach (var part in trail) part.enabled = false;
                foreach (var spark in sparks) spark.gameObject.SetActive(false);
            }
        }

        readonly System.Collections.Generic.List<ThrownGun> thrown = new System.Collections.Generic.List<ThrownGun>();
        readonly PrototypeArena world;
        bool hasGun = true, hasShotgun = true;
        public bool Unarmed => !hasGun && !hasShotgun;
        public bool CanSwitch => hasGun && hasShotgun;

        readonly Transform root = new GameObject("Battle").transform;
        readonly Enemy[] enemies = new Enemy[3];
        readonly Bolt[] bolts = new Bolt[10];
        readonly Vector2 limits;
        int boltIndex, beat, cycle;
        public const int Magazine = 64;
        public const int GodBpmThreshold = 16;
        public const double GodBpmDuration = 3.0;
        public const int MaxDashes = 2;
        const int RecoveryBeats = 4;
        readonly Transform pickup;
        int rechargeAt;
        const int Shells = 12;
        int rounds = Magazine, shells = Shells;
        public bool Shotgun { get; private set; }
        public int Capacity => Shotgun ? Shells : Magazine;
        public int Ammo => Shotgun ? shells : rounds;
        public bool HasPickup => !CanSwitch || rounds == 0 || shells == 0;
        public void SwitchWeapon()
        {
            if (CanSwitch) Shotgun = !Shotgun;
        }
        public int Charges { get; private set; }
        public Vector2 PickupPosition => pickup.position;
        float hurtUntil;
        public bool Active => root.gameObject.activeSelf;
        public int Health { get; private set; }
        public int Kills { get; private set; }

        public ArenaBattle(PrototypeArena arena, Vector2 walls)
        {
            world = arena;
            limits = walls - Vector2.one * .65f;
            pickup = new GameObject("Ammo case").transform;
            pickup.SetParent(root, false);
            arena.Box(pickup, "Frame", 0, 0, 1.24f, .82f, 0x59F5D1, 4);
            arena.Box(pickup, "Case", 0, 0, 1.14f, .72f, 0x091C28, 5);
            arena.Box(pickup, "Receiver", -.11f, .06f, .62f, .19f, 0x59F5D1, 6);
            arena.Box(pickup, "Barrel", .31f, .08f, .30f, .08f, 0xD5FFEF, 6);
            arena.Box(pickup, "Grip", -.24f, -.10f, .13f, .22f, 0x59F5D1, 6);
            arena.Box(pickup, "Magazine", .06f, -.11f, .12f, .21f, 0xD5FFEF, 6);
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

        ThrownGun AcquireGun(bool shotgun)
        {
            foreach (var item in thrown)
                if (item.shotgun == shotgun && !item.body.gameObject.activeSelf) return item;
            var body = new GameObject("Thrown weapon").transform;
            body.SetParent(root, false);
            int tint = !shotgun ? 0x32F9EB : 0xFF9235;
            world.Box(body, "Grip", -.18f, -.18f, .15f, .31f, 0x161129, 8);
            world.Box(body, "Grip inset", -.18f, -.2f, .08f, .2f, tint, 9);
            world.Box(body, "Receiver", -.13f, 0, .56f, .24f, tint, 9);
            world.Box(body, "Barrel", .26f, 0, .42f, !shotgun ? .12f : .2f, 0xD4FFFD, 8);
            world.Box(body, "Muzzle", MuzzleOffset, 0, .1f, .22f, tint, 9);
            var gun = new ThrownGun { body = body, shotgun = shotgun };
            for (int i = 0; i < gun.trail.Length; i++)
                gun.trail[i] = world.Box(root, "Throw trail", 0, 0, 1, .09f, tint, 7)
                    .GetComponent<SpriteRenderer>();
            for (int i = 0; i < gun.sparks.Length; i++)
                gun.sparks[i] = world.Box(root, "Impact", 0, 0, .3f, .06f, i % 2 == 0 ? tint : 0xFFF4BB, 10);
            gun.Hide();
            thrown.Add(gun);
            return gun;
        }

        public void Dispose() { if (root) Object.Destroy(root.gameObject); }

        public void Reset(bool enabled)
        {
            root.gameObject.SetActive(enabled);
            foreach (var gun in thrown) gun.Hide();
            hasGun = hasShotgun = true;
            Shotgun = false;
            rounds = Magazine;
            shells = Shells;
            if (!enabled) return;
            Health = 100;
            Charges = MaxDashes;
            rechargeAt = 0;
            pickup.gameObject.SetActive(false);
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

        public void SpendRound(Vector2 hero)
        {
            if (Ammo <= 0) return;
            if (Shotgun) shells--;
            else rounds--;
            if (Ammo > 0) return;
            DropCase(hero);
        }

        void DropCase(Vector2 hero)
        {
            if (pickup.gameObject.activeSelf) return;
            Vector2 inward = hero.sqrMagnitude > .01f ? -hero.normalized : Vector2.right;
            pickup.position = hero + inward * 2.6f;
            pickup.gameObject.SetActive(true);
        }

        public bool InReach(Vector2 hero) =>
            Active && HasPickup && (hero - PickupPosition).sqrMagnitude <= 1.5f * 1.5f;

        public void Collect(Vector2 hero)
        {
            if (!InReach(hero)) return;
            hasGun = hasShotgun = true;
            if (rounds == 0) rounds = Magazine;
            if (shells == 0) shells = Shells;
            pickup.gameObject.SetActive(false);
        }

        public void ThrowWeapon(Vector2 origin, Vector2 direction, ThrowGrade grade)
        {
            if (!Active || Unarmed) return;
            DropCase(origin);
            var gun = AcquireGun(Shotgun);
            gun.age = gun.impact = 0;
            gun.origin = origin;
            gun.body.localScale = Vector3.one * ThrowScale;
            gun.body.position = origin;
            gun.body.right = direction;
            gun.direction = direction;
            (gun.damage, gun.trailColor, gun.trailTime, gun.trailWidth) = grade switch
            {
                ThrowGrade.Perfect => (30, Color.cyan, .21f, .19f),
                ThrowGrade.Great => (20, Color.green, .145f, .135f),
                _ => (0, new Color(1f, .32f, .42f), .095f, .09f)
            };
            gun.body.gameObject.SetActive(true);
            if (Shotgun) hasShotgun = false;
            else hasGun = false;
            if (!Unarmed) Shotgun = hasShotgun;
        }

        const float ThrowSpeed = 15f;
        const float ThrowSpin = -780f;
        const float ThrowScale = 1.45f;
        const float MuzzleOffset = .47f;

        // Sample the rotating muzzle at fixed time intervals, independent of frame rate.
        static Vector2 MuzzleAt(ThrownGun gun, float time)
        {
            Vector2 axis = Quaternion.Euler(0, 0, ThrowSpin * time) * (Vector3)gun.direction;
            return gun.origin + gun.direction * (ThrowSpeed * time) + axis * (MuzzleOffset * ThrowScale);
        }

        static void DrawThrowTrail(ThrownGun gun, float flight)
        {
            Vector2 head = MuzzleAt(gun, flight);
            for (int i = 0; i < gun.trail.Length; i++)
            {
                var part = gun.trail[i];
                float age = (float)i / gun.trail.Length;
                part.enabled = flight > age * gun.trailTime;
                if (!part.enabled) continue;
                float time = Mathf.Max(0, flight - (i + 1) * gun.trailTime / gun.trail.Length);
                Vector2 tail = MuzzleAt(gun, time);
                Vector2 line = head - tail;
                float width = gun.trailWidth * (1 - age);
                Color tint = gun.trailColor;
                tint.a = 1 - age;
                part.color = tint;
                part.transform.position = (head + tail) * .5f;
                if (line.sqrMagnitude > 1e-8f) part.transform.right = line.normalized;
                part.transform.localScale = new Vector3(line.magnitude + width * .35f, width, 1);
                head = tail;
            }
        }

        void AdvanceThrows(float dt)
        {
            foreach (var gun in thrown)
            {
                if (!gun.body.gameObject.activeSelf) continue;
                if (gun.impact > 0)
                {
                    gun.impact += dt;
                    float t = Mathf.Clamp01(gun.impact / .18f);
                    if (t >= 1) { gun.Hide(); continue; }
                    gun.body.localScale = Vector3.one * (ThrowScale * (1 - t));
                    gun.body.Rotate(0, 0, 420f * dt);
                    for (int i = 0; i < gun.sparks.Length; i++)
                    {
                        Transform spark = gun.sparks[i];
                        spark.gameObject.SetActive(true);
                        spark.rotation = Quaternion.Euler(0, 0, 60 * i + 17);
                        spark.position = gun.body.position + spark.right * (.22f + .72f * t);
                        spark.localScale = new Vector3(.38f, .08f, 1) * (1 - t);
                    }
                    continue;
                }

                const float windup = .09f;
                gun.age += dt;
                if (gun.age < windup)
                {
                    float t = gun.age / windup;
                    Vector2 side = new Vector2(-gun.direction.y, gun.direction.x);
                    float pull = Mathf.Sin(t * Mathf.PI);
                    gun.body.position = gun.origin + gun.direction * (.55f * (1 - t) - .8f * pull) + side * (.78f * pull);
                    gun.body.right = gun.direction;
                    gun.body.Rotate(0, 0, 115f * pull);
                    continue;
                }

                float flight = gun.age - windup;
                float step = Mathf.Min(dt, flight);
                Vector2 from = gun.origin + gun.direction * (ThrowSpeed * (flight - step));
                float distance = ThrowSpeed * step;
                Vector2 to = from + gun.direction * distance;
                gun.body.position = to;
                gun.body.right = Quaternion.Euler(0, 0, ThrowSpin * flight) * (Vector3)gun.direction;
                if (Hit(from, gun.direction, distance, gun.damage, new Vector2(.42f, .32f)) ||
                    Mathf.Abs(to.x) > limits.x + .65f || Mathf.Abs(to.y) > limits.y + .65f)
                {
                    gun.impact = .001f;
                    foreach (var part in gun.trail) part.enabled = false;
                    continue;
                }
                DrawThrowTrail(gun, flight);
            }
        }

        void Recover(int currentBeat)
        {
            while (Charges < MaxDashes && currentBeat >= rechargeAt)
            {
                Charges++;
                rechargeAt += RecoveryBeats;
            }
        }

        public bool TryDash(int noteBeat)
        {
            if (!Active) return true;
            // An early tap counts on its intended beat, including the recharge beat.
            Recover(noteBeat);
            if (Charges == 0) return false;
            if (Charges == MaxDashes) rechargeAt = noteBeat + RecoveryBeats;
            Charges--;
            return true;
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

        static float ProjectileHit(Vector2 from, Vector2 dir, Vector2 center, Vector2 halfSize)
        {
            // Project into the projectile's local frame. Normal lateral reach remains .49.
            const float radius = .435f;
            Vector2 delta = center - from;
            float side = Mathf.Abs(delta.x * dir.y - delta.y * dir.x);
            float gap = Mathf.Max(0, side - halfSize.y);
            if (gap > radius) return float.PositiveInfinity;
            float along = Vector2.Dot(delta, dir);
            float reach = halfSize.x + Mathf.Sqrt(radius * radius - gap * gap);
            return along < -reach ? float.PositiveInfinity : Mathf.Max(0, along - reach);
        }

        public bool Hit(Vector2 from, Vector2 dir, float distance, int damage, Vector2 halfSize = default)
        {
            Enemy nearest = null;
            foreach (var enemy in enemies)
            {
                if (enemy.hp == 0) continue;
                float hit = halfSize == Vector2.zero
                    ? HitDistance(from, dir, enemy.body.position, .49f)
                    : ProjectileHit(from, dir, enemy.body.position, halfSize);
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
            Recover(currentBeat);
            bool newBeat = currentBeat > beat;
            beat = currentBeat;
            float dt = Time.deltaTime;
            AdvanceThrows(dt);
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

    }
}
