using System.Collections.Generic;
using UnityEngine;
using WeaponKind = BeatBrain.PrototypeArena.WeaponKind;

namespace BeatBrain
{
    internal enum Upgrade { Pierce, Echo, Leech, Overdrive, Bounce, Heavy, Dash, Economy }

    internal sealed class RunBuild
    {
        public const int Length = 4;
        public readonly Upgrade[] Choices = new Upgrade[3];
        public readonly List<Upgrade> Owned = new List<Upgrade>();
        readonly System.Random random = new System.Random();
        public bool Has(Upgrade effect) => Owned.Contains(effect);
        public bool CanContinue => Owned.Count > 0 && Owned.Count < Length;

        public void Deal(bool continuing)
        {
            if (!continuing) Owned.Clear();
            var pool = new List<Upgrade>((Upgrade[])System.Enum.GetValues(typeof(Upgrade)));
            pool.RemoveAll(Has);
            for (int i = 0; i < Choices.Length; i++)
            {
                int index = random.Next(pool.Count);
                Choices[i] = pool[index];
                pool.RemoveAt(index);
            }
        }

        public bool SaveRound() => Has(Upgrade.Economy) && random.Next(4) == 0;
    }

    internal enum ThrowGrade { Miss, Great, Perfect }

    internal sealed partial class ArenaBattle
    {
        sealed class Enemy
        {
            public Transform body, hpBar, face;
            public bool ranged, tank, sniper, bomber, windingUp;
            public Transform warning, countdown, laser, boostedMark;
            public float burstUntil;
            public int hp, maxHp, spawnId;
            public bool reserved, boss;
            public float Radius => boss ? .82f : tank ? .78f : .435f;
            public float attackAt;
            public Vector2 lockedAim;
            // Keep separation checks in managed code even in a full arena.
            public Vector2 position, pushRemaining;
            public float pushTime;
            public void Place(Vector2 point)
            {
                position = point;
                body.position = point;
            }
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
            public bool shotgun, perfect;
            public void Hide()
            {
                body.gameObject.SetActive(false);
                foreach (var part in trail) part.enabled = false;
                foreach (var spark in sparks) spark.gameObject.SetActive(false);
            }
        }

        readonly System.Collections.Generic.List<ThrownGun> thrown = new System.Collections.Generic.List<ThrownGun>();
        readonly PrototypeArena world;
        public readonly ArenaLayout Layout;
        readonly WeaponKind?[] slots = { WeaponKind.MachineGun, null };
        int activeSlot;
        public WeaponKind? ActiveWeapon => slots[activeSlot];
        public WeaponKind? OtherWeapon => slots[1 - activeSlot];
        public bool Unarmed => !ActiveWeapon.HasValue;
        public bool CanSwitch => ActiveWeapon.HasValue && OtherWeapon.HasValue;
        bool Owns(WeaponKind kind) => ActiveWeapon == kind || OtherWeapon == kind;

        readonly Transform root = new GameObject("Battle").transform;
        // Reserve enough hunters to fill the cap even when every specialist survives.
        const int MaxLiving = 120;
        const int TankSlot = 0, DjSlot = 1, SniperSlot = 2, FirstBomber = 3;
        const int FirstGunner = 5, MaxGunners = 8, FirstHunter = FirstGunner + MaxGunners;
        const float DjRadius = 4.5f, DjSpeed = 1.25f;
        const int DjColor = 0x54E4FF;
        readonly Transform aura;
        public const int WaveBeats = 16;
        const float BlastRadius = 1.85f, Fuse = .65f;
        const float ScopeRadius = 1.18f, AimTime = 1.25f;
        static readonly int[] OpeningBeats = { 0, 1, 3, 5, 7, 8, 11 };
        public int Wave => Mathf.Max(0, beat) / WaveBeats + 1;
        public int BeatsLeft => WaveBeats - Mathf.Max(0, beat) % WaveBeats;
        const int DangerRed = 0xFF4955, TimerRed = 0xFF989E;
        const float GunnerRate = .70f;
        const float GunnerDistance = 7.05f;
        const float GunnerWindup = .4f, BoltSpeed = 5.8f;
        readonly System.Random gunnerRandom = new System.Random();
        const float SlamRadius = 2.1f, Windup = .8f;
        readonly Transform danger, pulse;
        readonly List<Transform> portals = new List<Transform>();
        int pendingCount;
        const int BossSlot = FirstHunter + MaxLiving;
        readonly Enemy[] enemies = new Enemy[BossSlot + 1];
        readonly Enemy[] pending = new Enemy[MaxLiving];
        int hunterPhase, supportPhase;
        int introArrivals, verseArrivals, track80Budget;
        double beatZeroSeconds, beatPeriod;
        public SongPhase Phase { get; private set; }
        readonly Bolt[] bolts = new Bolt[144];
        readonly Vector2 limits;
        int boltIndex, beat, cycle, nextSpawnId;
        public const int Magazine = 64;
        public const int GodBpmThreshold = 24;
        public int GodBpmPoints { get; private set; }

        public void ScoreTiming(bool inWindow, bool perfect)
        {
            if (inWindow) GodBpmPoints += perfect ? 2 : 1;
            else if (GodBpmPoints < GodBpmThreshold) GodBpmPoints = 0;
        }

        public bool SpendBoost()
        {
            if (GodBpmPoints < GodBpmThreshold) return false;
            GodBpmPoints -= GodBpmThreshold;
            return true;
        }
        public readonly RunBuild Build = new RunBuild();
        public double GodBpmDuration => Build.Has(Upgrade.Overdrive) ? 4.0 : 3.0;
        int perfectShots;
        public int DamageTaken { get; private set; }

        public bool RegisterPerfectShot()
        {
            perfectShots++;
            if (Build.Has(Upgrade.Leech) && perfectShots % 10 == 0 && Health > 0)
                Health = Mathf.Min(100, Health + 1);
            return Build.Has(Upgrade.Echo) && perfectShots % 5 == 0;
        }
        public int MaxDashes => Build.Has(Upgrade.Dash) ? 2 : 1;
        const double DashCooldown = 4.0;
        internal sealed class WeaponPickup
        {
            public WeaponKind kind;
            public int bonus;
            public Transform body;
            public bool Visible => body.gameObject.activeSelf;
            public Vector2 Position => body.position;
        }
        const int MedkitHeal = 20;
        readonly Transform[] medkits = new Transform[2];
        readonly System.Random weaponRandom = new System.Random();
        readonly System.Random medkitRandom = new System.Random();
        public float LastMedkit { get; private set; } = float.NegativeInfinity;
        readonly WeaponPickup[] pickups;
        readonly Texture2D auraTexture;
        readonly Sprite auraSprite;
        double rechargeAt;
        const int Shells = 12;
        const int PistolSize = 48;
        int rounds = Magazine, shells = Shells;
        int pistolRounds = PistolSize;
        const int GrenadeSize = 12;
        int grenades = GrenadeSize;
        public bool Launcher => ActiveWeapon == WeaponKind.Grenade;
        public bool Dual => ActiveWeapon == WeaponKind.DualPistols;
        public bool Shotgun => ActiveWeapon == WeaponKind.Shotgun;
        public int Capacity => Shotgun ? Shells : Launcher ? GrenadeSize : Dual ? PistolSize : Magazine;
        public bool InfiniteAmmo { get; set; }
        public int Ammo => Unarmed ? 0 : InfiniteAmmo ? Capacity : Shotgun ? shells : Launcher ? grenades : Dual ? pistolRounds : rounds;
        public int AmmoReward(WeaponPickup item)
        {
            if (!Owns(item.kind)) return 0;
            if (item.bonus > 0) return item.bonus;
            return item.kind switch
            {
                WeaponKind.DualPistols => pistolRounds == 0 ? PistolSize : PistolSize / 4,
                WeaponKind.Grenade => grenades == 0 ? GrenadeSize : GrenadeSize / 4,
                WeaponKind.MachineGun => rounds == 0 ? Magazine : Magazine / 4,
                WeaponKind.Shotgun => shells == 0 ? Shells : Shells / 4,
                _ => 0
            };
        }
        public void SwitchWeapon()
        {
            if (CanSwitch) activeSlot = 1 - activeSlot;
        }
        public int Charges { get; private set; }
        float hurtUntil;
        public bool Active => root.gameObject.activeSelf;
        public int Health { get; private set; }
        public int Kills { get; private set; }

        public ArenaBattle(PrototypeArena arena, Vector2 walls)
        {
            world = arena;
            limits = walls - Vector2.one * .65f;
            pickups = new[] { MakePickup(WeaponKind.MachineGun), MakePickup(WeaponKind.Shotgun), MakePickup(WeaponKind.DualPistols),
                MakePickup(WeaponKind.Grenade) };

            var drops = new[] { MakePickup(WeaponKind.MachineGun), MakePickup(WeaponKind.Shotgun),
                MakePickup(WeaponKind.DualPistols), MakePickup(WeaponKind.Grenade) };
            drops[0].bonus = Magazine / 4;
            drops[1].bonus = Shells / 4;
            drops[2].bonus = PistolSize / 4;
            drops[3].bonus = 3;
            Layout = new ArenaLayout(world, root, drops);
            for (int i = 0; i < medkits.Length; i++) medkits[i] = MakeMedkit();
            var all = new List<WeaponPickup>(pickups);
            all.AddRange(drops);
            pickups = all.ToArray();
            auraTexture = MakeAuraTexture();
            auraSprite = Sprite.Create(auraTexture, new Rect(0, 0, auraTexture.width, auraTexture.height),
                new Vector2(.5f, .5f), auraTexture.width, 0, SpriteMeshType.FullRect);
            CreateSpeaker();
            for (int i = 0; i < BossSlot; i++)
            {
                bool ranged = i >= FirstGunner && i < FirstHunter;
                bool sniper = i == SniperSlot;
                bool bomber = i >= FirstBomber && i < FirstGunner;
                bool tank = i == TankSlot;
                bool dj = i == DjSlot;
                Transform body = new GameObject(dj ? "DJ" : sniper ? "Sniper" : bomber ? "Bomber" : tank ? "Tank" : ranged ? "Gunner" : "Hunter").transform;
                body.SetParent(root, false);
                int color = dj ? DjColor : sniper ? 0xFF59CD : bomber ? 0xADFF42 : tank ? 0x9186FF : ranged ? 0xFFA629 : 0xFF426A;
                var shell = arena.Box(body, "Armor", 0, 0, .76f, .76f, color, 1);
                if (tank)
                {
                    body.localScale = Vector3.one * 1.65f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        arena.Box(body, "Plate", 0, side * .36f, .9f, .2f, 0x5746B9, 2);
                        arena.Box(body, "Trim", 0, side * .41f, .64f, .04f, 0xC6C1FF, 3);
                    }
                }
                if (ranged) shell.localRotation = Quaternion.Euler(0, 0, 45);
                arena.Box(body, "Mask", 0, 0, .58f, .44f, 0x200F26, 2);
                var face = new GameObject("Aim").transform;
                face.SetParent(body, false);
                if (tank)
                {
                    arena.Box(face, "Visor", .12f, 0, .09f, .36f, 0xFFEB88, 4);
                    for (int side = -1; side <= 1; side += 2)
                        arena.Box(face, "Gauntlet", .38f, side * .29f, .25f, .24f, color, 3);
                }
                else if (dj)
                {
                    arena.Box(body, "Headband", 0, .39f, .84f, .11f, 0xE2FBFF, 3);
                    for (int side = -1; side <= 1; side += 2)
                        arena.Box(body, "Headphone", side * .41f, .08f, .18f, .42f, DjColor, 4);
                    for (int bar = -1; bar <= 1; bar++)
                        arena.Box(body, "EQ", bar * .14f, 0, .08f, bar == 0 ? .32f : .18f, DjColor, 4);
                }
                else if (sniper)
                {
                    arena.Box(face, "Rifle", .54f, 0, .78f, .1f, color, 3);
                    arena.Box(face, "Optic", .23f, .14f, .3f, .11f, 0xFFC1EB, 4);
                    arena.Box(face, "Sight", .08f, 0, .15f, .15f, 0xFFFFFF, 5);
                }
                else if (bomber)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        var spike = arena.Box(face, "Spike", 0, 0, 1.06f, .09f, color, 1);
                        spike.localRotation = Quaternion.Euler(0, 0, j * 45);
                    }
                    arena.Box(face, "Core", 0, 0, .25f, .25f, 0xE9FF6A, 4)
                        .localRotation = Quaternion.Euler(0, 0, 45);
                }
                else if (ranged)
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

                enemies[i] = new Enemy {
                    body = body, face = face, ranged = ranged, tank = tank, sniper = sniper, bomber = bomber,
                    maxHp = dj ? 60 : sniper ? 45 : bomber ? 20 : tank ? 150 : ranged ? 40 : 30,
                };
                if (tank || dj)
                {
                    arena.Box(body, "HP base", 0, .68f, .94f, .12f, 0x090916, 5);
                    enemies[i].hpBar = arena.Box(body, "HP", 0, .68f, .88f, .065f, color, 6);
                }
                Transform mark = new GameObject("Speed boost").transform;
                mark.SetParent(body, false);
                mark.localPosition = Vector3.up * (tank ? .89f : .69f);
                for (int side = -1; side <= 1; side += 2)
                    arena.Box(mark, "Chevron", side * .082f, 0, .215f, .065f, DjColor, 6)
                        .localRotation = Quaternion.Euler(0, 0, -side * 32);
                enemies[i].boostedMark = mark;
                mark.gameObject.SetActive(false);
                if (sniper || bomber)
                {
                    float radius = sniper ? ScopeRadius : BlastRadius;
                    enemies[i].warning = Ring("Danger", radius, 24, DangerRed);
                    enemies[i].countdown = Ring("Timer", radius, 16, TimerRed);
                    if (sniper)
                    {
                        enemies[i].laser = arena.Box(root, "Scope line", 0, 0, 1, .04f, DangerRed, 0);
                        enemies[i].laser.gameObject.SetActive(false);
                    }
                }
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
            aura = new GameObject("DJ aura").transform;
            aura.SetParent(root, false);
            aura.localScale = Vector3.one * (DjRadius * 2);
            var field = aura.gameObject.AddComponent<SpriteRenderer>();
            field.sprite = auraSprite;
            field.sortingOrder = -2;
            aura.gameObject.SetActive(false);
            portals.Add(Ring("Spawn", .83f, 12, 0xFFCD67));
            danger = Ring("Slam boundary", SlamRadius, 36, DangerRed);
            pulse = Ring("Slam countdown", SlamRadius, 24, TimerRed);
            root.gameObject.SetActive(false);
        }

        static Texture2D MakeAuraTexture()
        {
            const int size = 192;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (2 * x + 1f) / size - 1;
                float dy = (2 * y + 1f) / size - 1;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1f, .84f, radius));
                pixels[y * size + x] = new Color32(64, 207, 255, (byte)((42 + 20 * (1 - radius)) * fade));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        Transform MakeMedkit()
        {
            var kit = new GameObject("Medkit").transform;
            kit.SetParent(root, false);
            world.Box(kit, "Outline", 0, 0, 1.14f, .94f, 0x080D20, 4);
            world.Box(kit, "Handle", 0, .48f, .44f, .18f, 0xBAFFDE, 5);
            world.Box(kit, "Case", 0, 0, 1.02f, .82f, 0x24E58B, 5);
            world.Box(kit, "Inset", 0, 0, .86f, .68f, 0x07503D, 6);
            world.Box(kit, "Cross", 0, 0, .54f, .18f, 0xFFFFFF, 7);
            world.Box(kit, "Cross", 0, 0, .18f, .54f, 0xFFFFFF, 7);
            kit.gameObject.SetActive(false);
            return kit;
        }

        void PlaceMedkits()
        {
            // Opposite halves, with the clear central lane as a fallback.
            for (int i = 0; i < medkits.Length; i++)
            {
                int side = i == 0 ? -1 : 1;
                Vector2 spot = new Vector2(side * 9, 0);
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    var candidate = new Vector2(side * medkitRandom.Next(5, 17), medkitRandom.Next(-10, 11));
                    if (Layout.ClearPoint(candidate, 1.2f) != candidate) continue;
                    spot = candidate;
                    break;
                }
                medkits[i].position = spot;
                medkits[i].gameObject.SetActive(true);
            }
        }

        void CollectMedkit(Vector2 hero)
        {
            if (Health <= 0 || Health >= 100) return;
            foreach (var kit in medkits)
            {
                if (!kit.gameObject.activeSelf) continue;
                Vector2 pos = kit.position;
                if ((hero - pos).sqrMagnitude > 1.5f * 1.5f || Layout.Blocked(hero, pos)) continue;
                Health = Mathf.Min(100, Health + MedkitHeal);
                kit.gameObject.SetActive(false);
                LastMedkit = Time.time;
                return;
            }
        }

        WeaponPickup MakePickup(WeaponKind kind)
        {
            bool shotgun = kind == WeaponKind.Shotgun;
            int color = kind == WeaponKind.Grenade ? 0xFFD04B : shotgun ? 0xFF9235 : kind == WeaponKind.DualPistols ? 0xFF77C8 : 0x59F5D1;
            var pickup = new GameObject(kind + " pickup").transform;
            pickup.SetParent(root, false);
            world.Box(pickup, "Frame", 0, 0, 1.24f, .82f, color, 4);
            world.Box(pickup, "Case", 0, 0, 1.14f, .72f, 0x091C28, 5);
            if (kind == WeaponKind.DualPistols)
            {
                foreach (float x in new[] { -.25f, .25f })
                {
                    world.Box(pickup, "Slide", x, .09f, .40f, .15f, color, 6);
                    world.Box(pickup, "Grip", x - .12f, -.10f, .12f, .23f, 0xFFE0EE, 6);
                }
            }
            else if (kind == WeaponKind.Grenade)
            {
                world.Box(pickup, "Tube", 0, .08f, .84f, .24f, color, 6);
                world.Box(pickup, "Muzzle", .40f, .08f, .12f, .36f, 0xFFF3C7, 6);
                world.Box(pickup, "Drum", -.04f, -.11f, .28f, .26f, color, 6);
                world.Box(pickup, "Grip", -.34f, -.13f, .12f, .21f, 0xFFF3C7, 6);
            }
            else
            {
                world.Box(pickup, "Receiver", -.11f, .06f, .62f, .19f, color, 6);
                world.Box(pickup, "Barrel", .31f, .08f, .30f, shotgun ? .18f : .08f, 0xD5FFEF, 6);
                world.Box(pickup, "Grip", -.24f, -.10f, .13f, .22f, color, 6);
                if (shotgun) world.Box(pickup, "Pump", .19f, -.055f, .36f, .09f, color, 6);
                else world.Box(pickup, "Magazine", .06f, -.11f, .12f, .21f, 0xD5FFEF, 6);
            }
            pickup.gameObject.SetActive(false);
            return new WeaponPickup { kind = kind, body = pickup };
        }

        Transform Ring(string label, float radius, int count, int color)
        {
            var ring = new GameObject(label).transform;
            ring.SetParent(root, false);
            for (int i = 0; i < count; i++)
            {
                float angle = i * 360f / count;
                float radians = angle * Mathf.Deg2Rad;
                var segment = world.Box(ring, "Arc", radius * Mathf.Cos(radians), radius * Mathf.Sin(radians),
                    radius * 5f / count, .075f, color, -1);
                segment.localRotation = Quaternion.Euler(0, 0, angle + 90);
            }
            ring.gameObject.SetActive(false);
            return ring;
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

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            Object.Destroy(auraSprite);
            Object.Destroy(auraTexture);
        }

        public void Reset(bool enabled)
        {
            root.gameObject.SetActive(enabled);
            GodBpmPoints = 0;
            LastMedkit = float.NegativeInfinity;
            foreach (var gun in thrown) gun.Hide();
            slots[0] = WeaponKind.MachineGun;
            slots[1] = null;
            activeSlot = 0;
            rounds = Magazine;
            shells = Shells;
            grenades = GrenadeSize;
            foreach (var f in flights) if (f != null) f.body.gameObject.SetActive(false);
            pistolRounds = PistolSize;
            ResetSpeaker();
            hunterPhase = supportPhase = pendingCount = 0;
            introArrivals = verseArrivals = 0;
            track80Budget = 5; // Round the cumulative 70% to the nearest whole enemy.
            Phase = SongPhase.None;
            foreach (var e in enemies) e.reserved = false;
            foreach (var portal in portals) portal.gameObject.SetActive(false);
            HideSlam();
            HideAura();
            foreach (var e in enemies) ClearWarning(e);
            foreach (var item in pickups) item.body.gameObject.SetActive(false);
            Charges = MaxDashes;
            rechargeAt = 0;
            if (!enabled) return;
            Layout.Generate();
            PlaceMedkits();
            DropCase(new Vector2(-10, 0), WeaponKind.DualPistols);
            DropCase(new Vector2(10, 0), RollShotgunOrGrenade());
            Health = 100;
            DamageTaken = perfectShots = 0;
            Kills = boltIndex = cycle = 0;
            beat = -1;
            hurtUntil = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                enemies[i].hp = 0;
                enemies[i].body.gameObject.SetActive(false);
            }
            foreach (var bolt in bolts) bolt.body.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        internal void SetTestWeapon(WeaponKind kind)
        {
            slots[activeSlot] = kind;
            world.RefreshWeapon();
        }
#endif

        public void SpendRound(Vector2 hero)
        {
            if (InfiniteAmmo || Ammo <= 0) return;
            if (Shotgun) shells--;
            else if (Launcher) grenades--;
            else if (Dual) pistolRounds--;
            else rounds--;
            if (Ammo > 0) return;
            DropCase(hero, ActiveWeapon.Value);
        }

        WeaponKind RollShotgunOrGrenade() =>
            weaponRandom.Next(5) < 3 ? WeaponKind.Shotgun : WeaponKind.Grenade;

        void DropCase(Vector2 hero, WeaponKind kind)
        {
            foreach (var item in pickups)
            {
                if (item.bonus != 0 || item.kind != kind || item.Visible) continue;
                Vector2 inward = hero.sqrMagnitude > .01f ? -hero.normalized : Vector2.right;
                Vector2 best = hero;
                float bestDistance = -1;
                // Try a wider circle only if the wall blocks the second case.
                for (int i = 0; i < 48; i++)
                {
                    if (i == 24 && bestDistance >= 6.25f) break;
                    Vector2 dir = Quaternion.Euler(0, 0, i * 15f) * (Vector3)inward;
                    Vector2 candidate = hero + dir * (i < 24 ? 2.6f : 4.25f);
                    if (Mathf.Abs(candidate.x) > limits.x || Mathf.Abs(candidate.y) > limits.y) continue;
                    if (Layout.ClearPoint(candidate, .72f) != candidate) continue;
                    float distance = float.PositiveInfinity;
                    foreach (var kit in medkits)
                        if (kit.gameObject.activeSelf) distance = Mathf.Min(distance, (candidate - (Vector2)kit.position).sqrMagnitude);
                    foreach (var other in pickups)
                        if (other.Visible) distance = Mathf.Min(distance, (candidate - other.Position).sqrMagnitude);
                    if (distance <= bestDistance) continue;
                    best = candidate;
                    bestDistance = distance;
                    if (distance >= 10f) break;
                }
                item.body.position = Layout.ClearPoint(best, .72f);
                item.body.gameObject.SetActive(true);
                return;
            }
        }

        WeaponPickup NearestPickup(Vector2 hero)
        {
            WeaponPickup nearest = null;
            float limit = 1.5f * 1.5f;
            foreach (var item in pickups)
            {
                if (!item.Visible || (CanSwitch && !Owns(item.kind))) continue;
                float distance = (hero - item.Position).sqrMagnitude;
                if (distance > limit || Layout.Blocked(hero, item.Position)) continue;
                nearest = item;
                limit = distance;
            }
            return nearest;
        }

        public bool Collect(Vector2 hero)
        {
            if (!Active) return false;
            CollectMedkit(hero);
            var item = NearestPickup(hero);
            if (item == null) return false;
            int reward = AmmoReward(item);
            bool acquired = !Owns(item.kind);
            switch (item.kind)
            {
                case WeaponKind.MachineGun: rounds = Refill(rounds, Magazine); break;
                case WeaponKind.Shotgun: shells = Refill(shells, Shells); break;
                case WeaponKind.DualPistols: pistolRounds = Refill(pistolRounds, PistolSize); break;
                case WeaponKind.Grenade: grenades = Refill(grenades, GrenadeSize); break;
                default: return false;
            }
            if (acquired)
            {
                int freeSlot = Unarmed ? activeSlot : 1 - activeSlot;
                slots[freeSlot] = item.kind;
            }
            item.body.gameObject.SetActive(false);
            return true;

            int Refill(int current, int capacity) =>
                acquired && current == 0 ? capacity : current + reward;
        }

        public void ThrowWeapon(Vector2 origin, Vector2 direction, ThrowGrade grade)
        {
            if (!Active || Unarmed) return;
            DropCase(origin, ActiveWeapon.Value);
            var gun = AcquireGun(Shotgun);
            gun.age = gun.impact = 0;
            gun.origin = origin;
            gun.body.localScale = Vector3.one * ThrowScale;
            gun.body.position = origin;
            gun.body.right = direction;
            gun.direction = direction;
            gun.perfect = grade == ThrowGrade.Perfect;
            (gun.damage, gun.trailColor, gun.trailTime, gun.trailWidth) = grade switch
            {
                ThrowGrade.Perfect => (30, Color.cyan, .21f, .19f),
                ThrowGrade.Great => (20, Color.green, .145f, .135f),
                _ => (0, new Color(1f, .32f, .42f), .095f, .09f)
            };
            if (Build.Has(Upgrade.Heavy)) gun.damage *= 2;
            gun.body.gameObject.SetActive(true);
            slots[activeSlot] = null;
            if (OtherWeapon.HasValue) activeSlot = 1 - activeSlot;
            else activeSlot = 0;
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
                int cover = Layout.Clip(from, gun.direction, ref distance, out _);
                Vector2 to = from + gun.direction * distance;
                gun.body.position = to;
                gun.body.right = Quaternion.Euler(0, 0, ThrowSpin * flight) * (Vector3)gun.direction;
                bool struck = Hit(from, gun.direction, distance, gun.damage, new Vector2(.42f, .32f), perfect: gun.perfect);
                if (!struck) Layout.Damage(cover, gun.damage);
                if (struck || cover >= 0 ||
                    Mathf.Abs(to.x) > limits.x + .65f || Mathf.Abs(to.y) > limits.y + .65f)
                {
                    gun.impact = .001f;
                    foreach (var part in gun.trail) part.enabled = false;
                    continue;
                }
                DrawThrowTrail(gun, flight);
            }
        }

        public void RecoverDash()
        {
            while (Charges < MaxDashes && Time.timeAsDouble >= rechargeAt)
            {
                Charges++;
                rechargeAt += DashCooldown;
            }
        }

        public bool TryDash(bool onBeat)
        {
            if (Charges == 0) return false;
            if (onBeat) return true;
            // Spending the bonus charge must not restart the first charge's timer.
            if (Charges == MaxDashes) rechargeAt = Time.timeAsDouble + DashCooldown;
            Charges--;
            return true;
        }

        static void SetHp(Enemy enemy, int value)
        {
            enemy.hp = Mathf.Max(0, value);
            if (!enemy.hpBar) return;
            float width = .88f * enemy.hp / enemy.maxHp;
            enemy.hpBar.localScale = new Vector3(width, .065f, 1);
            enemy.hpBar.localPosition = new Vector3((width - .88f) / 2, .68f, 0);
        }

        Vector2 SpawnPoint(Vector2 hero)
        {
            Vector2 dir = Quaternion.Euler(0, 0, 25 + cycle++ * 137.5f) * Vector3.right;
            Vector2 pos = hero + dir * 5.2f;
            if (Mathf.Abs(pos.x) > limits.x) pos.x = hero.x - dir.x * 5.2f;
            if (Mathf.Abs(pos.y) > limits.y) pos.y = hero.y - dir.y * 5.2f;
            return Layout.ClearPoint(Vector2.Min(limits, Vector2.Max(-limits, pos)), 1.05f);
        }

        // Number of arrivals before a beat within a zero-based wave.
        static int ArrivalsBefore(int wave, int localBeat)
        {
            if (wave == 0)
            {
                int count = 0;
                while (count < OpeningBeats.Length && OpeningBeats[count] < localBeat) count++;
                return count;
            }
            int size = 7 + 2 * wave;
            return (localBeat * size + WaveBeats - 1) / WaveBeats;
        }

        Enemy FreeEnemy(int first, int end)
        {
            for (int i = first; i < end; i++)
                if (enemies[i].hp == 0 && !enemies[i].reserved) return enemies[i];
            return null;
        }

        Enemy Reinforcement(int wave, int order)
        {
            Enemy chosen = null;
            if (wave > 0 && order == 0) chosen = FreeEnemy(TankSlot, TankSlot + 1);
            else if (wave > 0 && order == 4) chosen = FreeEnemy(SniperSlot, SniperSlot + 1);
            else if (wave >= 2 && order == 8) chosen = FreeEnemy(DjSlot, DjSlot + 1);
            else if (order == (wave == 0 ? 4 : 2) || order == 10)
                chosen = FreeEnemy(FirstBomber, FirstGunner);
            else if (wave == 0 ? order == 1 || order == 3 || order == 6 : order % 2 == 1)
            {
                int gunners = Mathf.Min(MaxGunners, 3 + wave / 2);
                if (order / 2 < gunners || wave == 0)
                    chosen = FreeEnemy(FirstGunner, FirstGunner + gunners);
            }
            if (chosen != null) return chosen;
            // Each third hunter slot, including fallbacks for occupied specialist slots.
            hunterPhase = (hunterPhase + 1) % 3;
            return hunterPhase == 1 ? FreeEnemy(FirstHunter, BossSlot) : null;
        }

        void PreparePortals(int at, Vector2 hero)
        {
            int wave = at / WaveBeats, local = at % WaveBeats;
            // The portal is announced one beat early. Filter by arrival, not announcement.
            SongPhase arrival = Track80.PhaseAt(beatZeroSeconds + at * beatPeriod);
            int arrivals = arrival == SongPhase.Break ? 0 :
                ArrivalsBefore(wave, local + 1) - ArrivalsBefore(wave, local);
            int room = MaxLiving - (BossAppeared ? 0 : 1);
            foreach (var e in enemies)
                if (e.hp > 0) room--;
            // Discard overflow instead of banking a burst for the next kill.
            int count = 0;
            int first = ArrivalsBefore(wave, local);
            for (int j = 0; j < arrivals && count < room; j++)
            {
                Enemy next = Reinforcement(wave, first + j);
                if (next == null) continue;
                if (arrival == SongPhase.Intro && introArrivals++ % 2 != 0) continue;
                if (arrival == SongPhase.Verse && verseArrivals++ % 3 == 2) continue;
                if (BossAlive && supportPhase++ % 2 != 0) continue;
                if (arrival != SongPhase.None)
                {
                    track80Budget += 7;
                    if (track80Budget < 10) continue;
                    track80Budget -= 10;
                }
                next.reserved = true;
                pending[count++] = next;
            }
            for (int i = count; i < pendingCount; i++) portals[i].gameObject.SetActive(false);
            for (int i = 0; i < count; i++)
            {
                if (i == portals.Count) portals.Add(Ring("Spawn", .83f, 12, 0xFFCD67));
                Vector2 point = SpawnPoint(hero);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    bool overlaps = false;
                    for (int j = 0; j < i; j++)
                        if ((point - (Vector2)portals[j].position).sqrMagnitude < 3f) { overlaps = true; break; }
                    if (!overlaps) break;
                    point = SpawnPoint(hero);
                }
                portals[i].position = point;
                portals[i].gameObject.SetActive(true);
            }
            pendingCount = count;
        }

        void AdvanceWave(int current, Vector2 hero)
        {
            int wave = current / WaveBeats;
            if (current == 0) PreparePortals(0, hero);
            for (int i = 0; i < pendingCount; i++)
            {
                Enemy enemy = pending[i];
                enemy.reserved = false;
                if (Phase == SongPhase.Break) continue;
                enemy.spawnId = ++nextSpawnId;
                enemy.pushRemaining = Vector2.zero;
                enemy.pushTime = 0;
                ClearWarning(enemy);
                enemy.Place(portals[i].position);
                enemy.face.localScale = Vector3.one;
                enemy.body.gameObject.SetActive(true);
                enemy.attackAt = Time.time + (enemy.ranged ? .98f / GunnerRate : enemy.sniper ? 2f : 1.4f);
                enemy.lockedAim = Vector2.zero;
                SetHp(enemy, enemy.maxHp);
            }

            if (beat >= 0 && wave > beat / WaveBeats)
                DropCase(hero, ((wave - 1) % 4) switch
                {
                    0 => WeaponKind.MachineGun,
                    2 => WeaponKind.DualPistols,
                    _ => RollShotgunOrGrenade()
                });
            beat = current;
            PreparePortals(current + 1, hero);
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

        static float ProjectileHit(Vector2 from, Vector2 dir, Vector2 center, Vector2 halfSize, float radius)
        {
            Vector2 delta = center - from;
            float side = Mathf.Abs(delta.x * dir.y - delta.y * dir.x);
            float gap = Mathf.Max(0, side - halfSize.y);
            if (gap > radius) return float.PositiveInfinity;
            float along = Vector2.Dot(delta, dir);
            float reach = halfSize.x + Mathf.Sqrt(radius * radius - gap * gap);
            return along < -reach ? float.PositiveInfinity : Mathf.Max(0, along - reach);
        }

        public bool IsEnemyAt(Vector2 point)
        {
            if (!Active) return false;
            foreach (var enemy in enemies)
            {
                if (enemy.hp <= 0) continue;
                Vector2 delta = point - (Vector2)enemy.body.position;
                if (delta.sqrMagnitude <= enemy.Radius * enemy.Radius) return true;
            }
            return false;
        }

        sealed class Flight
        {
            public Transform body, shell, ring;
            public Vector2 start, turn;
            public double launch;
            public float duration, radius;
            public int damage;
            public bool perfect;
            public float knockback;
        }

        readonly Flight[] flights = new Flight[16];
        int flightIndex;

        Flight MakeFlight()
        {
            var f = new Flight { body = new GameObject("Special shot").transform };
            f.body.SetParent(root, false);
            f.shell = world.Box(f.body, "Grenade", 0, 0, .45f, .29f, 0xFFD04B, 9);
            f.ring = Ring("Blast", 1, 24, 0xFFCA64);
            f.ring.SetParent(f.body, false);
            return f;
        }

        public void FireGrenade(Vector2 origin, Vector2 dir, float distance,
            int damage, bool perfect, bool great, bool echo)
        {
            var f = flights[flightIndex] ??= MakeFlight();
            flightIndex = (flightIndex + 1) % flights.Length;
            f.body.SetParent(Active ? root : world.PracticeRoot, false);
            f.start = origin;
            f.launch = AudioSettings.dspTime;
            f.body.position = origin;
            f.body.gameObject.SetActive(true);
            f.shell.gameObject.SetActive(true);
            f.ring.gameObject.SetActive(false);
            f.perfect = perfect;
            f.knockback = perfect ? 1.5f : great ? .8f : 0f;
            f.radius = perfect ? 3.3f : 2.2f;
            f.damage = damage * 3 * (echo ? 2 : 1);
            float range = Mathf.Max(.5f, distance);
            if (dir.x != 0) range = Mathf.Min(range, ((limits.x + .65f) * Mathf.Sign(dir.x) - origin.x) / dir.x);
            if (dir.y != 0) range = Mathf.Min(range, ((limits.y + .65f) * Mathf.Sign(dir.y) - origin.y) / dir.y);
            range = Mathf.Max(.15f, range);
            f.turn = origin + dir * range;
            f.duration = range / 17f;
        }

        public void StepFlights()
        {
            foreach (var f in flights)
            {
                if (f == null || !f.body.gameObject.activeSelf) continue;
                float age = (float)(AudioSettings.dspTime - f.launch);
                if (f.ring.gameObject.activeSelf)
                {
                    if (age >= .16f) f.body.gameObject.SetActive(false);
                    else f.ring.localScale = Vector3.one * f.radius * Mathf.Lerp(.35f, 1, age / .16f);
                    continue;
                }
                float t = Mathf.Clamp01(age / f.duration);
                Vector2 from = f.body.position;
                Vector2 travel = Vector2.Lerp(f.start, f.turn, t) - from;
                Vector2 dir = travel.normalized;
                float distance = travel.magnitude;
                int cover = Active ? Layout.Clip(from, dir, ref distance, out _) : -1;
                bool explode = t >= 1 || cover >= 0;
                if (!Active)
                {
                    f.body.position = from + dir * distance;
                    if (explode || world.GrenadeTouchesTarget(from, dir, distance))
                    {
                        world.BlastTarget(f.body.position, f.radius, f.damage);
                        ShowBlast(f);
                    }
                    continue;
                }
                foreach (var enemy in enemies)
                {
                    if (enemy.hp <= 0) continue;
                    float hit = HitDistance(from, dir, enemy.body.position, enemy.Radius + .16f);
                    if (hit > distance || Layout.Blocked(from, enemy.position)) continue;
                    cover = -1;
                    distance = hit;
                    explode = true;
                }
                Vector2 point = from + dir * Mathf.Max(0, distance - (cover >= 0 ? .005f : 0));
                f.body.position = point;
                if (!explode) continue;
                // Direct contact only triggers the blast. It does not deal an extra hit.
                foreach (var enemy in enemies)
                {
                    if (enemy.hp <= 0) continue;
                    Vector2 offset = enemy.position - point;
                    if (offset.magnitude > f.radius + enemy.Radius || Layout.Blocked(point, enemy.position)) continue;
                    Vector2 outward = offset.sqrMagnitude > .00001f ? offset.normalized : (f.turn - f.start).normalized;
                    DirectHit(enemy, f.damage, f.perfect, outward, f.knockback);
                }
                Layout.Damage(cover, f.damage);
                ShowBlast(f);
            }
        }

        static void ShowBlast(Flight f)
        {
            f.shell.gameObject.SetActive(false);
            f.ring.localScale = Vector3.one * f.radius * .35f;
            f.ring.gameObject.SetActive(true);
            f.launch = AudioSettings.dspTime;
        }

        public bool Hit(Vector2 from, Vector2 dir, float distance, int damage, Vector2 halfSize = default,
            HashSet<int> hitTargets = null, int maxTargets = int.MaxValue, bool perfect = false,
            float knockback = 0, HashSet<int> pushedTargets = null)
        {
            // A frame can cross several enemies. Spend limited hits in travel order.
            while (true)
            {
                Enemy nearest = null;
                float closest = distance;
                foreach (var enemy in enemies)
                {
                    if (enemy.hp == 0 || (hitTargets != null && hitTargets.Contains(enemy.spawnId))) continue;
                    float hit = halfSize == Vector2.zero
                        ? HitDistance(from, dir, enemy.body.position, enemy.Radius + .055f)
                        : ProjectileHit(from, dir, enemy.body.position, halfSize, enemy.Radius);
                    if (hit > closest || Layout.Blocked(from, enemy.position)) continue;
                    if (hitTargets != null && maxTargets == int.MaxValue)
                    {
                        hitTargets.Add(enemy.spawnId);
                        DirectHit(enemy, damage, perfect, dir, knockback, pushedTargets);
                        continue;
                    }
                    nearest = enemy;
                    closest = hit;
                }
                if (nearest == null) return false;
                hitTargets?.Add(nearest.spawnId);
                DirectHit(nearest, damage, perfect, dir, knockback, pushedTargets);
                if (hitTargets == null || hitTargets.Count >= maxTargets) return true;
            }
        }

        static void ClearWarning(Enemy e)
        {
            e.windingUp = false;
            e.burstUntil = 0;
            if (e.warning) e.warning.gameObject.SetActive(false);
            if (e.countdown) e.countdown.gameObject.SetActive(false);
            if (e.laser) e.laser.gameObject.SetActive(false);
        }

        void DirectHit(Enemy e, int damage, bool perfect, Vector2 direction, float knockback,
            HashSet<int> pushedTargets = null)
        {
            if (e.hp <= 0 || damage <= 0) return;
            DamageEnemy(e, damage, perfect);
            if (e.hp <= 0 || knockback <= 0 || (pushedTargets != null && !pushedTargets.Add(e.spawnId))) return;
            float scale = e.boss ? .15f : e.tank ? .35f : 1f;
            e.pushRemaining += direction * (knockback * scale);
            e.pushTime = .12f;
        }

        void StepPush(Enemy e, float dt)
        {
            if (e.pushTime <= 0) return;
            Vector2 delta = e.pushRemaining * Mathf.Min(1f, dt / e.pushTime);
            e.pushRemaining -= delta;
            e.pushTime -= dt;
            Vector2 bounds = limits - Vector2.one * (e.boss || e.tank ? .25f : 0f);
            Vector2 to = Vector2.Min(bounds, Vector2.Max(-bounds, e.position + delta));
            e.Place(Layout.Slide(e.position, to));
            if (e.windingUp && e.tank) danger.position = pulse.position = e.position;
            if (e.windingUp && e.bomber) e.warning.position = e.countdown.position = e.position;
        }

        void DamageEnemy(Enemy e, int damage, bool perfect = false, bool secondary = false)
        {
            if (e.hp <= 0 || damage <= 0) return;
            SetHp(e, e.hp - damage);
            if (e.hp > 0) return;
            Kills++;
            GodBpmPoints++;
            e.body.gameObject.SetActive(false);
            ClearWarning(e);
            if (e.boss) StopPulse();
            if (e.tank) HideSlam();
            if (e == enemies[DjSlot]) HideAura();
            if (secondary) return;
            if (e.bomber) Detonate(e, true);
            if (!perfect) return;
            // Only a direct Perfect kill can release this pulse.
            const float radius = 1.5f;
            foreach (var target in enemies)
                if (target.hp > 0 && (target.position - e.position).sqrMagnitude <= radius * radius &&
                    !Layout.Blocked(e.position, target.position))
                    DamageEnemy(target, 10, secondary: true);
        }

        void Detonate(Enemy e, bool shotDown)
        {
            // Mark dead before propagating a chain reaction.
            e.hp = 0;
            e.body.gameObject.SetActive(false);
            ClearWarning(e);
            Vector2 origin = e.body.position;
            if (!shotDown)
            {
                e.warning.position = origin;
                e.warning.localScale = Vector3.one * .25f;
                e.warning.gameObject.SetActive(true);
                e.burstUntil = Time.time + .22f;
                return;
            }
            foreach (var target in enemies)
                if (target.hp > 0 && ((Vector2)target.body.position - origin).sqrMagnitude <= BlastRadius * BlastRadius && !Layout.Blocked(origin, target.position))
                    DamageEnemy(target, 45);
        }

        static Vector3 CountdownScale(float progress) =>
            Vector3.one * Mathf.Lerp(.25f, 1f, progress);

        void StepBomber(Enemy e, ref Vector2 pos, Vector2 dir, float distance, float dt, bool immune)
        {
            if (!e.windingUp)
            {
                if (distance > 1.32f)
                {
                    pos += dir * Mathf.Min(distance, 3.65f * dt);
                    return;
                }
                e.windingUp = true;
                e.attackAt = Time.time + Fuse;
                e.warning.position = e.countdown.position = pos;
                e.warning.localScale = Vector3.one;
                e.warning.gameObject.SetActive(true);
                e.countdown.gameObject.SetActive(true);
            }
            float t = Mathf.Clamp01(1 - (e.attackAt - Time.time) / Fuse);
            e.face.localScale = Vector3.one * (1 + .35f * t);
            e.countdown.localScale = CountdownScale(t);
            if (Time.time < e.attackAt) return;
            if (distance <= BlastRadius) Hurt(18, immune);
            Detonate(e, false);
        }

        void StepSniper(Enemy e, ref Vector2 pos, ref Vector2 dir, Vector2 hero, float distance, float dt, bool immune)
        {
            if (Time.time < e.attackAt - AimTime)
            {
                if (e.laser.gameObject.activeSelf && Time.time >= e.burstUntil) ClearWarning(e);
                pos += dir * Mathf.Clamp(distance - 6f, -1.7f * dt, 1.7f * dt);
                return;
            }
            if (!e.windingUp)
            {
                e.windingUp = true;
                e.lockedAim = hero;
                e.warning.position = e.countdown.position = hero;
                e.warning.gameObject.SetActive(true);
                e.countdown.gameObject.SetActive(true);
                e.laser.gameObject.SetActive(true);
            }
            Vector2 line = e.lockedAim - pos;
            if (line.sqrMagnitude > .0001f) dir = line.normalized;
            e.laser.position = pos + line * .5f;
            e.laser.right = dir;
            e.laser.localScale = new Vector3(line.magnitude, .04f, 1);
            float left = Mathf.Clamp01((e.attackAt - Time.time) / AimTime);
            e.countdown.localScale = CountdownScale(1 - left);
            if (Time.time < e.attackAt) return;
            if ((hero - e.lockedAim).sqrMagnitude <= ScopeRadius * ScopeRadius) Hurt(28, immune);
            e.windingUp = false;
            e.warning.gameObject.SetActive(false);
            e.countdown.gameObject.SetActive(false);
            e.laser.localScale = new Vector3(line.magnitude, .14f, 1);
            e.burstUntil = Time.time + .12f;
            e.attackAt = Time.time + 3.25f;
        }

        Vector2 GunnerAim(Vector2 pos, Vector2 hero, Vector2 direct)
        {
            // Roll once per fan, before the visible wind-up. Cap prediction on long shots.
            if (gunnerRandom.Next(10) >= 3) return direct;
            Vector2 velocity = world.WalkVelocity;
            if (velocity.sqrMagnitude < .0001f) return direct;
            float lookAhead = Mathf.Min(1.6f, GunnerWindup + Vector2.Distance(pos, hero) / BoltSpeed);
            Vector2 predicted = hero + velocity * lookAhead;
            Vector2 aim = Vector2.Min(limits, Vector2.Max(-limits, predicted)) - pos;
            return aim.sqrMagnitude > .0001f ? aim.normalized : direct;
        }

        void FireFan(Vector2 pos, Vector2 dir)
        {
            for (int i = -1; i <= 1; i++)
            {
                for (int n = 0; n < bolts.Length; n++)
                {
                    ref Bolt bolt = ref bolts[boltIndex];
                    boltIndex = (boltIndex + 1) % bolts.Length;
                    if (bolt.body.gameObject.activeSelf) continue;
                    Vector2 aim = Quaternion.Euler(0, 0, i * 18f) * (Vector3)dir;
                    bolt.body.position = pos;
                    bolt.body.right = aim;
                    bolt.velocity = aim * BoltSpeed;
                    bolt.body.gameObject.SetActive(true);
                    break;
                }
            }
        }

        void Hurt(int damage, bool immune)
        {
            if (immune || Time.time < hurtUntil || Health <= 0 || damage <= 0) return;
            DamageTaken += Mathf.Min(Health, damage);
            Health = Mathf.Max(0, Health - damage);
            hurtUntil = Time.time + .6f;
            world.OnPlayerHurt();
        }

        void HideAura()
        {
            aura.gameObject.SetActive(false);
            foreach (var enemy in enemies) enemy.boostedMark.gameObject.SetActive(false);
        }

        void HideSlam()
        {
            danger.gameObject.SetActive(false);
            pulse.gameObject.SetActive(false);
        }

        void StepTank(Enemy tank, ref Vector2 pos, Vector2 dir, float distance, float dt, bool immune)
        {
            if (!tank.windingUp)
            {
                if (distance > 1.65f || Time.time < tank.attackAt)
                {
                    pos += dir * Mathf.Clamp(distance - 1.23f, 0, 1.25f * dt);
                    return;
                }
                tank.windingUp = true;
                tank.attackAt = Time.time + Windup;
                danger.position = pulse.position = pos;
                danger.gameObject.SetActive(true);
                pulse.gameObject.SetActive(true);
            }

            float progress = Mathf.Clamp01(1 - (tank.attackAt - Time.time) / Windup);
            pulse.localScale = CountdownScale(progress);
            tank.face.localScale = Vector3.one * (1 + .26f * progress);
            if (Time.time < tank.attackAt) return;
            if (distance <= SlamRadius) Hurt(24, immune);
            tank.windingUp = false;
            tank.face.localScale = Vector3.one;
            tank.attackAt = Time.time + 1.8f;
            HideSlam();
        }

        public void Step(double songBeat, int totalBeats, Vector2 hero, bool immune,
            double trackSeconds, double period, double endTime)
        {
            if (!Active || Health == 0) return;
            Phase = Track80.PhaseAt(trackSeconds);
            beatZeroSeconds = trackSeconds - songBeat * period;
            beatPeriod = period;
            if (songBeat < 0) return;
            int currentBeat = (int)songBeat;
            SpeakerEntrance(currentBeat, totalBeats, hero, trackSeconds, period, endTime);
            while (currentBeat > beat) AdvanceWave(beat + 1, hero);
            for (int i = 0; i < pendingCount; i++) portals[i].Rotate(0, 0, 100f * Time.deltaTime);
            float dt = Time.deltaTime;
            AdvanceThrows(dt);
            Layout.RouteTo(hero);
            StepSpeaker(songBeat, hero, immune);
            Enemy dj = enemies[DjSlot];
            foreach (var enemy in enemies)
            {
                if (enemy.hp == 0)
                {
                    if (enemy.burstUntil > 0)
                    {
                        float left = (enemy.burstUntil - Time.time) / .22f;
                        if (left <= 0) ClearWarning(enemy);
                        else enemy.warning.localScale = Vector3.one * Mathf.Lerp(1, .25f, left);
                    }
                    continue;
                }
                if (enemy.boss) continue;
                StepPush(enemy, dt);
                Vector2 pos = enemy.position;
                Vector2 delta = hero - pos;
                float distance = delta.magnitude;
                Vector2 dir = distance > .001f ? delta / distance : Vector2.right;
                bool boosted = dj.hp > 0 && enemy != dj &&
                    (pos - (Vector2)dj.body.position).sqrMagnitude <= DjRadius * DjRadius;
                if (enemy.boostedMark.gameObject.activeSelf != boosted)
                    enemy.boostedMark.gameObject.SetActive(boosted);
                // Only movement accelerates. Timers, wind-ups and projectiles stay unchanged.
                float moveDt = boosted ? dt * DjSpeed : dt;
                bool aiming = enemy.windingUp || (enemy.ranged && enemy.lockedAim != Vector2.zero);
                bool hidden = Layout.Blocked(pos, hero);
                bool detour = !aiming && (hidden || (!enemy.ranged && !enemy.sniper && enemy != dj &&
                    distance > 1.6f && Layout.NeedsDetour(pos)));
                if (detour)
                {
                    // Reacquiring a target after cover must still give the full warning.
                    if (enemy.sniper)
                    {
                        if (Time.time >= enemy.burstUntil) ClearWarning(enemy);
                        enemy.attackAt = Mathf.Max(enemy.attackAt, Time.time + AimTime);
                    }
                    if (enemy.ranged) enemy.attackAt = Mathf.Max(enemy.attackAt, Time.time + GunnerWindup);
                    Vector2 waypoint = Layout.Waypoint(pos);
                    float speed = enemy == dj ? 1.65f : enemy.tank ? 1.25f : enemy.sniper ? 1.7f :
                        enemy.bomber ? 3.65f : enemy.ranged ? 2.2f : 2.45f;
                    dir = (waypoint - pos).normalized;
                    pos = Vector2.MoveTowards(pos, waypoint, speed * moveDt);
                }
                else if (enemy == dj)
                    pos += dir * Mathf.Clamp(distance - 4f, -1.65f * dt, 1.65f * dt);
                else if (enemy.tank)
                    StepTank(enemy, ref pos, dir, distance, moveDt, immune || hidden);
                else if (enemy.sniper)
                    StepSniper(enemy, ref pos, ref dir, hero, distance, moveDt, immune || hidden);
                else if (enemy.bomber)
                {
                    StepBomber(enemy, ref pos, dir, distance, moveDt, immune || hidden);
                    if (enemy.hp == 0) continue;
                }
                else if (!enemy.ranged)
                {
                    pos += dir * Mathf.Clamp(distance - .78f, 0, 2.45f * moveDt);
                    if (distance <= .98f && Time.time >= enemy.attackAt)
                    {
                        Hurt(12, immune);
                        enemy.attackAt = Time.time + 1.05f;
                    }
                }
                else if (Time.time >= enemy.attackAt - GunnerWindup)
                {
                    // Hold the original firing line during the wind-up so the player can dodge.
                    if (enemy.lockedAim == Vector2.zero) enemy.lockedAim = GunnerAim(pos, hero, dir);
                    dir = enemy.lockedAim;
                    enemy.face.localScale = Vector3.one * 1.48f;
                    if (Time.time >= enemy.attackAt)
                    {
                        FireFan(pos, dir);
                        enemy.attackAt = Time.time + 1.15f / GunnerRate;
                        enemy.lockedAim = Vector2.zero;
                        enemy.face.localScale = Vector3.one;
                    }
                }
                else
                    pos += dir * Mathf.Clamp(distance - GunnerDistance, -2.2f * moveDt, 2.2f * moveDt);

                if (!enemy.windingUp && !(enemy.ranged && enemy.lockedAim != Vector2.zero))
                {
                    Vector2 separation = Vector2.zero;
                    foreach (var other in enemies)
                    {
                        if (other == enemy || other.hp == 0) continue;
                        Vector2 apart = pos - other.position;
                        float spacing = enemy.Radius + other.Radius + .26f;
                        if (apart.sqrMagnitude >= spacing * spacing) continue;
                        float gap = apart.magnitude;
                        Vector2 away = gap > .0001f ? apart / gap :
                            (enemy.spawnId < other.spawnId ? Vector2.left : Vector2.right);
                        separation += away * ((spacing - gap) * .5f);
                    }
                    pos += Vector2.ClampMagnitude(separation, 3.5f * dt);
                }
                enemy.face.right = dir;
                Vector2 bounds = enemy.tank ? limits - Vector2.one * .25f : limits;
                enemy.Place(Layout.Slide(enemy.position, Vector2.Min(bounds, Vector2.Max(-bounds, pos))));
            }

            if (dj.hp > 0)
            {
                if (!aura.gameObject.activeSelf) aura.gameObject.SetActive(true);
                aura.position = dj.body.position;
            }

            foreach (var bolt in bolts)
            {
                if (!bolt.body.gameObject.activeSelf) continue;
                Vector2 from = bolt.body.position;
                Vector2 direction = bolt.velocity.normalized;
                float travel = bolt.velocity.magnitude * dt;
                int cover = Layout.Clip(from, direction, ref travel, out _);
                Vector2 to = from + direction * travel;
                if (HitDistance(from, direction, hero, .60f) <= travel && !Layout.Blocked(from, hero))
                {
                    Hurt(10, immune);
                    bolt.body.gameObject.SetActive(false);
                }
                else if (cover >= 0)
                {
                    Layout.Damage(cover, 10);
                    bolt.body.gameObject.SetActive(false);
                }
                else if (Mathf.Abs(to.x) > limits.x + .65f || Mathf.Abs(to.y) > limits.y + .65f)
                    bolt.body.gameObject.SetActive(false);
                else bolt.body.position = to;
            }
        }

    }
}
