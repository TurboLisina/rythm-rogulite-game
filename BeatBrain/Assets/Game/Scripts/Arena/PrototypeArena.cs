using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeatBrain
{
    [RequireComponent(typeof(Camera))]
    public sealed class PrototypeArena : MonoBehaviour
    {
        internal const float ArenaScale = 1.3225f;
        const float HalfWidth = 18 * ArenaScale;
        const float HalfHeight = 12 * ArenaScale;
        const float Speed = 6f;
        const float DashDuration = .12f;
        const float DashDistance = 3f;
        const float InvulnerableTime = .18f;
        Vector2 dashDirection;
        float dashRemaining, safeUntil;
        Vector2 dashOrigin;
        SpriteRenderer streak;
        SpriteRenderer[] bodyParts;
        Color[] baseColors;
        AudioSource hurtSound;
        internal void SetHurtVolume(float volume) => hurtSound.volume = volume;
        float lastHurt = float.NegativeInfinity;
        bool tinted;
        internal int OverheadHP => Battle.Active && (Battle.Health < 25 || Time.time - Mathf.Max(lastHurt, Battle.LastMedkit) < 1.5f)
            ? Battle.Health : -1;
        internal bool Invulnerable => Time.time < safeUntil;

        Camera view;
        Rigidbody2D player;
        Transform launcherModel;
        Transform aim, shotgunBarrel, chargeFx, core, singleBarrel, pistols;
        readonly Transform[] motes = new Transform[8];
        float recoilUntil;
        SpriteRenderer fist;
        float punchUntil;
        Sprite pixel, tapeFloor;
        Vector2 movement;
        readonly Vector2 target = new Vector2(4, 0);
        Transform health;
        int hp;
        float respawn;
        internal enum WeaponKind { MachineGun, Shotgun, DualPistols, Beam, Grenade }

        [System.Serializable]
        sealed class PerfectShotScales
        {
            [Range(1f, 5f)] public float machineGun = 2f;
            [Range(1f, 5f)] public float shotgun = 2f;
            [Range(1f, 5f)] public float dualPistols = 2f;
            [Range(1f, 5f)] public float beam = 2f;

            public float For(WeaponKind kind) => kind switch
            {
                WeaponKind.MachineGun => machineGun,
                WeaponKind.Shotgun => shotgun,
                WeaponKind.DualPistols => dualPistols,
                WeaponKind.Beam => beam,
                _ => 1f
            };
        }

        [SerializeField] PerfectShotScales perfectShotScale = new PerfectShotScales();
        static readonly Vector2 BaseShotSize = new Vector2(.38f, .11f);

        [System.Serializable]
        sealed class PiercingSettings
        {
            public bool machineGun = false;
            public bool shotgun = false;
            public bool chargedShotgun = true;
            public bool dualPistols = false;
            public bool beam = false;

            public bool For(WeaponKind kind, bool charged) => kind switch
            {
                WeaponKind.MachineGun => machineGun,
                WeaponKind.Shotgun => charged ? chargedShotgun : shotgun,
                WeaponKind.DualPistols => dualPistols,
                WeaponKind.Beam => beam,
                _ => false
            };
        }

        [SerializeField, Tooltip("Пробиваемость по типу оружия и выстрела")]
        PiercingSettings piercing = new PiercingSettings();

        struct Shot
        {
            public SpriteRenderer sprite;
            public Vector2 direction;
            public int damage;
            public float remaining;
            public int maxTargets;
            public bool pierces => maxTargets > 1;
            public bool bounce;
            public HashSet<int> hitTargets, pushedTargets;
            public float knockback;
            public bool perfect;
            public Vector2 halfSize;
        }
        readonly Shot[] shots = new Shot[64];
        int cursor;
        GameObject dummy;
        bool frozen;
        internal ArenaBattle Battle { get; private set; }
        internal Vector2 Position => player.position;
        internal Vector2 WalkVelocity => Vector2.ClampMagnitude(player.linearVelocity, Speed);

        void Awake()
        {
            view = GetComponent<Camera>();
            view.orthographic = true;
            view.orthographicSize = 6;
            pixel = Sprite.Create(Texture2D.whiteTexture,
                new Rect(0, 0, 1, 1), Vector2.one * .5f, 1, 0, SpriteMeshType.FullRect);

            BuildRoom();
            BuildPlayer();
            hurtSound = gameObject.AddComponent<AudioSource>();
            hurtSound.playOnAwake = false;
            hurtSound.spatialBlend = 0;
            hurtSound.clip = CreateHurtSound(AudioSettings.outputSampleRate);
            BuildRange();
            Battle = new ArenaBattle(this, new Vector2(HalfWidth, HalfHeight));
            gameObject.AddComponent<SongClock>().Bind(view, player.transform, this);
        }

        void BuildRoom()
        {
            var room = new GameObject("Arena").transform;
            var texture = Resources.Load<Texture2D>("Deck/Interior");
            if (texture)
            {
                // Align the artwork's inner rim with the existing collision bounds.
                tapeFloor = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(.5f, 457f / 941f), 1, 0, SpriteMeshType.FullRect);
                var floor = Box(room, "Cassette floor", 0, 0, 2 * HalfWidth / 1104, 2 * HalfHeight / 592,
                    0xCBC6EA, -5);
                floor.GetComponent<SpriteRenderer>().sprite = tapeFloor;
            }
            else
            {
                Box(room, "Floor", 0, 0, HalfWidth * 2, HalfHeight * 2, 0x101126, -5);
                for (int x = -2 * Mathf.FloorToInt(HalfWidth / 2); x < HalfWidth; x += 2)
                    Box(room, "Grid", x, 0, .03f, HalfHeight * 2, 0x21203E, -4);
                for (int y = -2 * Mathf.FloorToInt(HalfHeight / 2); y < HalfHeight; y += 2)
                    Box(room, "Grid", 0, y, HalfWidth * 2, .03f, 0x21203E, -4);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                var vertical = Box(room, "Wall", side * (HalfWidth + .5f), 0, 1, HalfHeight * 2 + 2, 0x583471, -2);
                var horizontal = Box(room, "Wall", 0, side * (HalfHeight + .5f), HalfWidth * 2, 1, 0x583471, -2);
                vertical.gameObject.AddComponent<BoxCollider2D>();
                horizontal.gameObject.AddComponent<BoxCollider2D>();
                vertical.GetComponent<SpriteRenderer>().enabled = !tapeFloor;
                horizontal.GetComponent<SpriteRenderer>().enabled = !tapeFloor;
                Box(room, "Neon", side * HalfWidth, 0, .09f, HalfHeight * 2, 0xFF488E, -1);
                Box(room, "Neon", 0, side * HalfHeight, HalfWidth * 2, .09f, 0xFF488E, -1);
                for (int i = -3; i <= 3; i++)
                {
                    Box(room, "Mark", side * 2, i * .25f, .22f, .08f, 0x735796, -3);
                    Box(room, "Mark", i * .25f, side * 2, .08f, .22f, 0x735796, -3);
                }
            }
        }

        void BuildPlayer()
        {
            var hero = new GameObject("Player");
            player = hero.AddComponent<Rigidbody2D>();
            player.gravityScale = 0;
            player.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            streak = Box(null, "Dash trail", 0, 0, 1, .17f, 0x58FFF1, 0).GetComponent<SpriteRenderer>();
            streak.enabled = false;
            player.constraints = RigidbodyConstraints2D.FreezeRotation;
            player.interpolation = RigidbodyInterpolation2D.Interpolate;
            hero.AddComponent<CircleCollider2D>().radius = .46f;

            Transform body = hero.transform;
            Box(body, "Jacket", 0, -.1f, .68f, .51f, 0x623BCD, 1);
            Box(body, "Hood", 0, .1f, .55f, .52f, 0xB49AFF, 2);
            Box(body, "Visor", 0, .07f, .44f, .23f, 0x161129, 3);
            Box(body, "Eyes", 0, .08f, .29f, .06f, 0x58FFF1, 4);
            foreach (int side in new[] { -1, 1 })
            {
                Box(body, "Headphone", side * .31f, .09f, .13f, .28f, 0xFF488E, 4);
                Box(body, "Boot", side * .17f, -.37f, .2f, .15f, 0x886AFF, 1);
            }
            // Capture only the body, before attaching the weapon and combat effects.
            bodyParts = body.GetComponentsInChildren<SpriteRenderer>();
            baseColors = System.Array.ConvertAll(bodyParts, part => part.color);
            aim = new GameObject("Aim").transform;
            aim.SetParent(body, false);
            fist = Box(body, "Fist", 0, 0, .30f, .30f, 0x6BFFE8, 6).GetComponent<SpriteRenderer>();
            fist.enabled = false;
            launcherModel = new GameObject("Launcher").transform;
            launcherModel.SetParent(aim, false);
            Box(launcherModel, "Tube", .59f, 0, .79f, .29f, 0xE2B747, 6);
            Box(launcherModel, "Muzzle", .95f, 0, .15f, .35f, 0xFFF2B0, 7);
            launcherModel.gameObject.SetActive(false);
            singleBarrel = new GameObject("Long gun").transform;
            singleBarrel.SetParent(aim, false);
            pistols = new GameObject("Dual pistols").transform;
            pistols.SetParent(aim, false);
            for (int hand = -1; hand <= 1; hand += 2)
            {
                Box(pistols, "Slide", .5f, hand * .27f, .43f, .14f, hand > 0 ? 0x40CCFF : 0xFF8823, 6);
                Box(pistols, "Grip", .31f, hand * .27f, .14f, .18f, 0xECEAFF, 5);
            }
            pistols.gameObject.SetActive(false);
            Box(singleBarrel, "Barrel", .55f, 0, .52f, .14f, 0xD4FFFD, 5);
            Box(singleBarrel, "Tip", .82f, 0, .13f, .18f, 0x32F9EB, 6);
            shotgunBarrel = Box(aim, "Shotgun", .61f, 0, .62f, .26f, 0xFF9235, 7);
            Box(shotgunBarrel, "Rib", .1f, 0, .8f, .22f, 0x422535, 8);
            shotgunBarrel.gameObject.SetActive(false);
            chargeFx = new GameObject("Shotgun charge").transform;
            chargeFx.SetParent(aim, false);
            chargeFx.localPosition = Vector3.right * 1.04f;
            core = Box(chargeFx, "Core", 0, 0, .1f, .1f, 0xF1DAFF, 11);
            core.localRotation = Quaternion.Euler(0, 0, 45);
            for (int i = 0; i < motes.Length; i++)
                motes[i] = Box(chargeFx, "Spark", 0, 0, .13f, .05f, 0xBA85FF, 10);
            chargeFx.gameObject.SetActive(false);
        }

        void BuildRange()
        {
            dummy = new GameObject("Practice");
            var range = dummy.transform;
            Box(range, "Target", target.x, target.y, 1, 1, 0xFE547E, 0);
            Box(range, "Inset", target.x, target.y, .74f, .74f, 0x231832, 1);
            Box(range, "Core", target.x, target.y, .38f, .38f, 0xFFCA72, 2);
            Box(range, "Track", target.x, .74f, 1.48f, .16f, 0x060711, 1);
            health = Box(range, "HP", target.x, .74f, 1.4f, .1f, 0x60F5BC, 2);
            for (int i = 0; i < shots.Length; i++)
            {
                shots[i].sprite = Box(null, "Shot", 0, 0, BaseShotSize.x, BaseShotSize.y, 0xFFFFFF, 8)
                    .GetComponent<SpriteRenderer>();
                shots[i].sprite.enabled = false;
            }
        }

        static AudioClip CreateHurtSound(int rate)
        {
            var samples = new float[rate * 16 / 100];
            var random = new System.Random(42);
            float low = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                low += Mathf.Min(1f, 4500f / rate) * ((float)random.NextDouble() * 2 - 1 - low);
                float phase = 2 * Mathf.PI * (92 * t + 2.4f * (1 - Mathf.Exp(-45 * t)));
                float envelope = Mathf.Min(1, t * 600) * Mathf.Clamp01((.16f - t) * 80);
                samples[i] = envelope * (.40f * Mathf.Sin(phase) * Mathf.Exp(-28 * t)
                    + .45f * low * Mathf.Exp(-55 * t));
            }
            var clip = AudioClip.Create("Player hurt", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        internal void OnPlayerHurt()
        {
            lastHurt = Time.time;
            tinted = true;
            hurtSound.Play();
        }

        void UpdateHurtTint()
        {
            if (!tinted) return;
            float amount = 1 - Mathf.SmoothStep(0, 1, (Time.time - lastHurt - .15f) / .12f);
            Color red = new Color32(255, 40, 48, 255);
            for (int i = 0; i < bodyParts.Length; i++)
                bodyParts[i].color = Color.Lerp(baseColors[i], red, .82f * amount);
            tinted = amount > 0;
        }

        internal void ResetCombat(bool combat = false)
        {
            frozen = false;
            Battle.Reset(combat);
            if (combat) player.position = Battle.Layout.ClearPoint(player.position, .52f);
            lastHurt = float.NegativeInfinity;
            UpdateHurtTint();
            recoilUntil = 0;
            DrawCharge(-1);
            shotgunBarrel.gameObject.SetActive(false);
            aim.gameObject.SetActive(true);
            pistols.gameObject.SetActive(false);
            singleBarrel.gameObject.SetActive(true);
            launcherModel.gameObject.SetActive(false);
            fist.enabled = false;
            punchUntil = 0;
            dummy.SetActive(!combat);
            dashRemaining = safeUntil = 0;
            streak.enabled = false;
            player.linearVelocity = Vector2.zero;
            foreach (var shot in shots) shot.sprite.enabled = false;
            SetHealth(100);
        }

        internal void CenterPlayer()
        {
            player.position = Vector2.zero;
            movement = Vector2.zero;
        }

        internal void FreezeAfterBattle()
        {
            frozen = true;
            movement = Vector2.zero;
            dummy.SetActive(false);
        }

        internal Transform PracticeRoot => dummy.transform;
        internal bool GrenadeTouchesTarget(Vector2 from, Vector2 dir, float distance) =>
            hp > 0 && HitsDummy(from, dir, distance, new Vector2(.22f, .15f));
        internal void BlastTarget(Vector2 point, float radius, int damage)
        {
            if (hp > 0 && Vector2.Distance(point, target) <= radius + .5f) SetHealth(hp - damage);
        }

        void SetHealth(int value)
        {
            hp = Mathf.Max(0, value);
            float width = 1.4f * hp / 100f;
            health.localScale = new Vector3(width, .1f, 1);
            health.position = new Vector3(target.x - .7f + width / 2, .74f, 0);
            if (hp == 0) respawn = Time.time + .5f;
        }

        internal void SwitchWeapon()
        {
            Battle.SwitchWeapon();
            RefreshWeapon();
        }

        internal void RefreshWeapon()
        {
            singleBarrel.gameObject.SetActive(!Battle.Dual && !Battle.Launcher);
            launcherModel.gameObject.SetActive(Battle.Launcher);
            pistols.gameObject.SetActive(Battle.Dual);
            shotgunBarrel.gameObject.SetActive(Battle.Shotgun);
            aim.gameObject.SetActive(!Battle.Unarmed);
            fist.enabled = false;
        }

        Vector2 AimDirection(Vector2 origin)
        {
            Vector2 point = view.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Vector2 dir = (point - origin).normalized;
            return dir == Vector2.zero ? (Vector2)aim.right : dir;
        }

        internal void ThrowWeapon(ThrowGrade grade)
        {
            Vector2 origin = player.transform.position;
            Battle.ThrowWeapon(origin, AimDirection(origin), grade);
            RefreshWeapon();
        }

        internal void DrawCharge(float progress)
        {
            bool active = progress >= 0 && Battle.Shotgun && !Battle.Unarmed;
            if (chargeFx.gameObject.activeSelf != active) chargeFx.gameObject.SetActive(active);
            float kick = Mathf.Clamp01((recoilUntil - Time.time) / .16f);
            shotgunBarrel.localPosition = Vector3.right * (.61f - .28f * kick * kick);
            if (!active) return;

            core.localScale = Vector3.one * Mathf.Lerp(.09f, .32f, progress);
            float radius = Mathf.Lerp(.72f, .23f, progress);
            for (int i = 0; i < motes.Length; i++)
            {
                Quaternion rotation = Quaternion.Euler(0, 0, i * 45f + progress * 130f);
                motes[i].localRotation = rotation;
                motes[i].localPosition = rotation * Vector3.right * radius;
            }
        }

        internal void Fire(int damage, Color color, bool perfect = false, bool freeShot = false,
            bool charged = false, NoteInput input = NoteInput.Any, bool great = false)
        {
            Vector2 origin = player.transform.position;
            Vector2 dir = AimDirection(origin);
            bool rated = Battle.Active && perfect && !Battle.Unarmed && (freeShot || Battle.Ammo > 0);
            bool echo = rated && Battle.RegisterPerfectShot();
            bool save = rated && !freeShot && Battle.Build.SaveRound();
            // Pellets share one push per victim, but keep independent damage histories.
            var pushedTargets = Battle.Shotgun && (perfect || great) ? new HashSet<int>() : null;
            void Shoot(Vector2 muzzle, Vector2 direction, int power, WeaponKind kind)
            {
                Launch(muzzle, direction, power, color, perfect, kind, charged, great, pushedTargets);
                if (echo) Launch(muzzle, direction, power, color, perfect, kind, charged, great, pushedTargets);
            }
            if (Battle.Launcher)
            {
                if (!freeShot && Battle.Ammo == 0) return;
                if (Battle.Active && !freeShot && !save) Battle.SpendRound(origin);
                Vector2 targetPoint = view.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                Battle.FireGrenade(origin, dir, Vector2.Distance(origin, targetPoint),
                    damage, perfect, great, echo);
                return;
            }
            if (Battle.Dual)
            {
                if (!freeShot && Battle.Ammo == 0) return;
                if (Battle.Active && !freeShot && !save) Battle.SpendRound(origin);
                Vector2 offset = new Vector2(-dir.y, dir.x) * .27f;
                int power = perfect ? 20 : great ? 13 : 3;
                if (freeShot || input != NoteInput.Right) Shoot(origin + offset, dir, power, WeaponKind.DualPistols);
                if (freeShot || input == NoteInput.Right) Shoot(origin - offset, dir, power, WeaponKind.DualPistols);
                return;
            }
            if (Battle.Active && (!freeShot || Battle.Unarmed))
            {
                if (Battle.Unarmed)
                {
                    punchUntil = Time.time + .12f;
                    fist.transform.localPosition = dir * .74f;
                    fist.transform.right = dir;
                    fist.color = color;
                    fist.enabled = true;
                    float reach = 1.05f;
                    int obstacle = Battle.Layout.Clip(origin, dir, ref reach, out _);
                    if (!Battle.Hit(origin, dir, reach, damage, perfect: perfect)) Battle.Layout.Damage(obstacle, damage);
                    return;
                }
                if (Battle.Ammo == 0) return;
                if (!save) Battle.SpendRound(origin);
            }
            if (!Battle.Shotgun)
            {
                Shoot(origin, dir, perfect ? 18 : great ? 11 : 3, WeaponKind.MachineGun);
                return;
            }

            int pelletDamage = charged ? (perfect ? 12 : 8) : (perfect ? 6 : damage >= 10 ? 4 : 1);
            int sideCount = charged ? 4 : 2;
            float spacing = charged ? 4f : 7f;
            if (charged) recoilUntil = Time.time + .16f;
            for (int i = -sideCount; i <= sideCount; i++)
            {
                Vector2 spread = Quaternion.Euler(0, 0, i * spacing) * (Vector3)dir;
                Shoot(origin, spread, pelletDamage, WeaponKind.Shotgun);
            }
        }

        void Launch(Vector2 origin, Vector2 dir, int damage, Color color, bool perfect, WeaponKind weapon,
            bool charged, bool great, HashSet<int> pushedTargets)
        {
            ref Shot shot = ref shots[cursor];
            cursor = (cursor + 1) % shots.Length;
            shot.direction = dir;
            shot.damage = damage;
            // Each pellet owns its history from muzzle sweep to despawn.
            bool unlimited = piercing.For(weapon, charged) || (Battle.Active && perfect && Battle.Build.Has(Upgrade.Pierce));
            shot.perfect = perfect;
            shot.pushedTargets = pushedTargets;
            (shot.maxTargets, shot.knockback) = weapon switch
            {
                WeaponKind.MachineGun when perfect => (6, .35f),
                WeaponKind.MachineGun when great => (3, .15f),
                WeaponKind.DualPistols when perfect => (4, .2f),
                WeaponKind.DualPistols when great => (2, .1f),
                WeaponKind.Shotgun when perfect => (3, charged ? 2f : 1f),
                WeaponKind.Shotgun when great => (2, charged ? 1f : .5f),
                _ => (1, 0f)
            };
            if (unlimited) shot.maxTargets = int.MaxValue;
            shot.bounce = Battle.Active && Battle.Build.Has(Upgrade.Bounce);
            if (shot.pierces)
            {
                shot.hitTargets ??= new HashSet<int>();
                shot.hitTargets.Clear();
            }
            shot.remaining = charged ? 11f : weapon == WeaponKind.Shotgun ? 7f : float.PositiveInfinity;
            // Pooled shots must reset both their sprite and hit area on every use.
            Vector2 size = weapon == WeaponKind.Shotgun ? new Vector2(.18f, .13f) : BaseShotSize;
            if (charged) size = new Vector2(.4f, .18f);
            if (perfect) size *= perfectShotScale.For(weapon);
            shot.halfSize = size * .5f;
            shot.sprite.transform.localScale = new Vector3(size.x, size.y, 1);
            shot.sprite.color = color;
            shot.sprite.transform.position = origin;
            shot.sprite.transform.right = dir;
            shot.sprite.enabled = true;
            Advance(ref shot, .94f);
        }

        bool HitsDummy(Vector2 from, Vector2 dir, float distance, Vector2 halfSize)
        {
            // Project the whole swept rectangle and the 1x1 target onto their four axes.
            Vector2 delta = target - (from + dir * (distance * .5f));
            float length = halfSize.x + distance * .5f;
            float width = halfSize.y;
            float x = Mathf.Abs(dir.x), y = Mathf.Abs(dir.y);
            float targetExtent = .5f * (x + y);
            return Mathf.Abs(delta.x) <= .5f + x * length + y * width &&
                Mathf.Abs(delta.y) <= .5f + y * length + x * width &&
                Mathf.Abs(Vector2.Dot(delta, dir)) <= length + targetExtent &&
                Mathf.Abs(delta.x * dir.y - delta.y * dir.x) <= width + targetExtent;
        }

        void Advance(ref Shot shot, float distance)
        {
            distance = Mathf.Min(distance, shot.remaining);
            Vector2 from = shot.sprite.transform.position;
            float dx = shot.direction.x, dy = shot.direction.y;
            float wallX = dx == 0 ? float.PositiveInfinity : (HalfWidth * Mathf.Sign(dx) - from.x) / dx;
            float wallY = dy == 0 ? float.PositiveInfinity : (HalfHeight * Mathf.Sign(dy) - from.y) / dy;
            float wall = Mathf.Max(0, Mathf.Min(wallX, wallY));
            Vector2 normal = Vector2.zero;
            int cover = Battle.Active ? Battle.Layout.Clip(from, shot.direction, ref wall, out normal) : -1;
            bool atWall = distance >= wall;
            float leftover = distance - wall;
            if (atWall) distance = wall;
            shot.remaining -= distance;
            Vector2 end = from + shot.direction * distance;
            // Test the whole traveled segment, including the barrel at spawn.
            if (Battle.Active && Battle.Hit(from, shot.direction, distance, shot.damage, shot.halfSize,
                shot.pierces ? shot.hitTargets : null, shot.maxTargets, shot.perfect, shot.knockback, shot.pushedTargets))
            {
                shot.sprite.enabled = false;
                return;
            }
            if (!Battle.Active && hp > 0 && HitsDummy(from, shot.direction, distance, shot.halfSize))
            {
                if (!shot.pierces || shot.hitTargets.Add(0)) SetHealth(hp - shot.damage);
                if (!shot.pierces)
                {
                    shot.sprite.enabled = false;
                    return;
                }
            }
            shot.sprite.transform.position = end;
            if (atWall && cover >= 4)
            {
                Battle.Layout.Damage(cover, shot.damage);
                shot.sprite.enabled = false;
                return;
            }
            if (shot.remaining <= 0 || (atWall && !shot.bounce))
            {
                shot.sprite.enabled = false;
                return;
            }
            if (!atWall) return;
            shot.bounce = false;
            if (cover >= 0)
            {
                if (normal.x != 0) dx = -dx;
                if (normal.y != 0) dy = -dy;
                shot.sprite.transform.position = end + normal * .002f;
            }
            else
            {
                if (wallX <= wallY) dx = -dx;
                if (wallY <= wallX) dy = -dy;
            }
            shot.direction = new Vector2(dx, dy);
            shot.sprite.transform.right = shot.direction;
            // Keep the original hit history and use only the remaining travel this frame.
            if (leftover > 0) Advance(ref shot, leftover);
        }

        void Update()
        {
            if (Time.timeScale == 0) return;
            if (fist.enabled && Time.time >= punchUntil) fist.enabled = false;
            if (Battle.Active || Battle.Launcher) Battle.StepFlights();
            if (!frozen && Battle.Collect(player.position)) RefreshWeapon();
            if (hp == 0 && Time.time >= respawn) SetHealth(100);
            for (int i = 0; i < shots.Length; i++)
                if (shots[i].sprite.enabled) Advance(ref shots[i], 26 * Time.deltaTime);
            movement = frozen ? Vector2.zero : ReadMovement();
        }

        static Vector2 ReadMovement()
        {
            var keys = Keyboard.current;
            return keys == null ? Vector2.zero : new Vector2(
                (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0)).normalized;
        }

        internal void Dash()
        {
            dashDirection = ReadMovement();
            if (dashDirection == Vector2.zero && Mouse.current != null)
            {
                Vector2 cursorWorld = view.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                dashDirection = (cursorWorld - player.position).normalized;
            }
            if (dashDirection == Vector2.zero) dashDirection = aim.right;
            dashOrigin = player.position;
            dashRemaining = DashDuration;
            safeUntil = Time.time + InvulnerableTime;
        }

        void FixedUpdate()
        {
            if (dashRemaining <= 0)
            {
                player.linearVelocity = movement * Speed;
                return;
            }
            float step = Mathf.Min(dashRemaining, Time.fixedDeltaTime);
            player.linearVelocity = dashDirection * (DashDistance / DashDuration * step / Time.fixedDeltaTime);
            dashRemaining -= step;
            if (dashRemaining < .00001f) dashRemaining = 0;
        }

        void DrawDashTrail(Vector2 position)
        {
            // Follow actual movement, including a dash stopped by a wall.
            Vector2 travel = position - dashOrigin;
            streak.enabled = Invulnerable && travel.sqrMagnitude > .0025f;
            if (!streak.enabled) return;
            float fade = Mathf.Clamp01((safeUntil - Time.time) / InvulnerableTime);
            streak.transform.position = dashOrigin + travel * .5f;
            streak.transform.right = travel.normalized;
            streak.transform.localScale = new Vector3(travel.magnitude, .22f * fade, 1);
            streak.color = new Color(.32f, 1f, .9f, .8f * fade);
        }

        void LateUpdate()
        {
            if (Time.timeScale == 0) return;
            UpdateHurtTint();
            Vector3 position = player.transform.position;
            DrawDashTrail(position);
            float limitX = Mathf.Max(0, HalfWidth + 1 - view.orthographicSize * view.aspect);
            float limitY = Mathf.Max(0, HalfHeight + 1 - view.orthographicSize);
            transform.position = new Vector3(Mathf.Clamp(position.x, -limitX, limitX),
                Mathf.Clamp(position.y, -limitY, limitY), -10);

            if (Mouse.current == null) return;
            Vector2 cursor = Mouse.current.position.ReadValue();
            Vector2 direction = view.ScreenToWorldPoint(new Vector3(cursor.x, cursor.y, 10)) - position;
            if (direction.sqrMagnitude > .0001f)
                aim.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        internal Transform Box(Transform parent, string label, float x, float y,
            float width, float height, int rgb, int order)
        {
            var part = new GameObject(label);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = new Vector3(x, y, 0);
            part.transform.localScale = new Vector3(width, height, 1);
            var renderer = part.AddComponent<SpriteRenderer>();
            renderer.sprite = pixel;
            renderer.color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            renderer.sortingOrder = order;
            return part.transform;
        }

        void OnDestroy()
        {
            Battle?.Dispose();
            if (hurtSound && hurtSound.clip) Destroy(hurtSound.clip);
            if (dummy) Destroy(dummy);
            foreach (var shot in shots)
                if (shot.sprite) Destroy(shot.sprite.gameObject);
            if (streak) Destroy(streak.gameObject);
            if (tapeFloor) Destroy(tapeFloor);
            if (pixel != null) Destroy(pixel);
        }
    }
}
