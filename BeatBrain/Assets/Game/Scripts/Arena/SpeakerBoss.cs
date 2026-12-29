using UnityEngine;

namespace BeatBrain
{
    internal sealed partial class ArenaBattle
    {
        const int ClimaxBeats = 32, WaveParts = 96;
        const float WaveReach = 10.2f;
        readonly Transform[] waveParts = new Transform[WaveParts];
        readonly Vector2[] rays = new Vector2[WaveParts];
        readonly Transform[] cones = new Transform[2];
        Transform entrance, charge, waveRoot;
        int entranceBeat, nextPulse, pulseBeat;
        bool waveSpent;
        float lastRadius, lastDistance;
        Vector2 waveOrigin;
        Enemy Speaker => enemies[BossSlot];
        public bool BossAppeared { get; private set; }
        public bool BossAlive => Speaker.hp > 0;
        public bool BossIncoming => entrance.gameObject.activeSelf;
        public bool BossCharging => charge.gameObject.activeSelf;
        public int BossHP => Speaker.hp;
        public int BossMaxHP => Speaker.maxHp;
        public Vector2 BossPosition => BossIncoming ? (Vector2)entrance.position : Speaker.position;

        void CreateSpeaker()
        {
            var body = new GameObject("Loudspeaker").transform;
            body.SetParent(root, false);
            var mark = new GameObject("Boss marker").transform;
            mark.SetParent(body, false);
            mark.gameObject.SetActive(false);
            enemies[BossSlot] = new Enemy { body = body, boss = true, boostedMark = mark };
            world.Box(body, "Frame", 0, -.16f, 1.18f, 1.02f, 0xD45188, 3);
            world.Box(body, "Chest", 0, -.16f, 1.05f, .9f, 0x231632, 4);
            for (int i = 0; i < 5; i++)
                world.Box(body, "Meter", (i - 2) * .14f, -.3f, .08f, .14f + .1f * (2 - Mathf.Abs(i - 2)), 0xFFBD57, 5);
            for (int i = 0; i < 2; i++)
            {
                int sign = i * 2 - 1;
                world.Box(body, "Arm", sign * .72f, -.24f, .27f, .74f, 0xA93969, 3);
                world.Box(body, "Wrist", sign * .72f, -.46f, .3f, .09f, 0xFFB05F, 4);
                world.Box(body, "Boot", sign * .34f, -.76f, .39f, .29f, 0x642F65, 3);
                world.Box(body, "Cabinet", sign * .41f, .46f, .8f, .89f, 0xFFAD5C, 5);
                world.Box(body, "Baffle", sign * .41f, .46f, .73f, .82f, 0x23152F, 6);
                cones[i] = new GameObject("Woofer").transform;
                cones[i].SetParent(body, false);
                cones[i].localPosition = new Vector3(sign * .41f, .46f, 0);
                for (int layer = 0; layer < 3; layer++)
                {
                    float d = .66f - layer * .22f;
                    int tint = layer == 0 ? 0xFF4875 : layer == 1 ? 0x511D51 : 0xFFF4AE;
                    for (int n = 0; n < 4; n++)
                        world.Box(cones[i], "Cone", 0, 0, d, d * .415f, tint, 7 + layer)
                            .localRotation = Quaternion.Euler(0, 0, 45 * n);
                }
            }
            body.gameObject.SetActive(false);
            entrance = Ring("Speaker entrance", 1.35f, 32, 0xFFAD5C);
            charge = Ring("Pulse warning", 1.6f, 32, DangerRed);
            waveRoot = new GameObject("Sound wave").transform;
            waveRoot.SetParent(root, false);
            for (int i = 0; i < WaveParts; i++)
            {
                float angle = 360f * i / WaveParts;
                rays[i] = Quaternion.Euler(0, 0, angle) * Vector3.right;
                waveParts[i] = world.Box(waveRoot, "Wave front", 0, 0, 1, .14f, DangerRed, 8);
                waveParts[i].localRotation = Quaternion.Euler(0, 0, angle + 90);
            }
            ResetSpeaker();
        }

        void StopPulse()
        {
            charge.gameObject.SetActive(false);
            waveRoot.gameObject.SetActive(false);
            pulseBeat = -1;
        }

        void ResetSpeaker()
        {
            BossAppeared = false;
            entranceBeat = -1;
            entrance.gameObject.SetActive(false);
            Speaker.hp = 0;
            Speaker.body.gameObject.SetActive(false);
            StopPulse();
        }

        public void CallSpeaker()
        {
            if (Active && !BossAppeared && !BossIncoming)
                entranceBeat = Mathf.Max(0, beat) + 3;
        }

        void SpeakerEntrance(int current, int total, Vector2 hero, double trackSeconds, double period, double endTime)
        {
            if (BossAppeared) return;
            // F12 sets entranceBeat explicitly, even on an excerpt of 80.mp3.
            bool timed = entranceBeat < 0 && !double.IsNaN(trackSeconds);
            if (timed)
            {
                if (endTime <= Track80.ClimaxStart || trackSeconds < Track80.ClimaxStart - 2 * period) return;
            }
            else
            {
                if (entranceBeat < 0 && total >= 8)
                    entranceBeat = Mathf.Max(total / 2, total - ClimaxBeats);
                if (entranceBeat < 0 || current < entranceBeat - 2) return;
            }
            if (!BossIncoming)
            {
                Vector2 spot = SpawnPoint(hero);
                for (int i = 0; i < 12 && Layout.Blocked(spot, hero); i++) spot = SpawnPoint(hero);
                entrance.position = spot;
                entrance.gameObject.SetActive(true);
            }
            entrance.Rotate(0, 0, 80 * Time.deltaTime);
            if (timed ? trackSeconds < Track80.ClimaxStart : current < entranceBeat) return;
            BossAppeared = true;
            entrance.gameObject.SetActive(false);
            Speaker.Place(entrance.position);
            Speaker.spawnId = ++nextSpawnId;
            Speaker.pushRemaining = Vector2.zero;
            Speaker.pushTime = 0;
            Speaker.maxHp = Mathf.Clamp((total > 0 ? total - current : ClimaxBeats) * 12, 72, 384);
            SetHp(Speaker, Speaker.maxHp);
            Speaker.body.gameObject.SetActive(true);
            Speaker.attackAt = Time.time + 3.2f;
            nextPulse = current + 8;
        }

        void StepSpeaker(double songBeat, Vector2 hero, bool immune)
        {
            if (!BossAlive) return;
            StepPush(Speaker, Time.deltaTime);
            Vector2 pos = Speaker.position;
            bool charging = songBeat >= nextPulse - 1;
            if (!charging)
            {
                bool blocked = Layout.Blocked(pos, hero);
                if (blocked || Vector2.Distance(pos, hero) > 4f)
                {
                    Vector2 to = Vector2.MoveTowards(pos, Layout.Waypoint(pos), 2f * Time.deltaTime);
                    Speaker.Place(Layout.Slide(pos, to));
                    pos = Speaker.position;
                }
                if (Time.time >= Speaker.attackAt && !Layout.Blocked(pos, hero))
                {
                    Vector2 aim = hero - pos;
                    FireFan(pos, aim.sqrMagnitude > .001f ? aim.normalized : Vector2.right);
                    Speaker.attackAt = Time.time + 4.8f;
                }
            }
            if (songBeat >= nextPulse)
            {
                pulseBeat = nextPulse;
                nextPulse += Speaker.hp * 2 <= Speaker.maxHp ? 4 : 8;
                waveOrigin = pos;
                waveSpent = false;
                lastRadius = 0;
                lastDistance = Vector2.Distance(hero, pos);
                waveRoot.position = pos;
                waveRoot.gameObject.SetActive(true);
                charging = false;
            }
            charge.gameObject.SetActive(charging);
            float progress = charging ? Mathf.Clamp01((float)(songBeat - nextPulse + 1)) : 0;
            charge.position = pos;
            charge.localScale = Vector3.one * Mathf.Lerp(1.5f, .75f, progress);
            foreach (var cone in cones) cone.localScale = Vector3.one * (1 + .26f * progress);
            if (pulseBeat < 0) return;
            float age = Mathf.Max(0, (float)(songBeat - pulseBeat));
            float radius = WaveReach * Mathf.Clamp01(age / 2f);
            for (int i = 0; i < WaveParts; i++)
            {
                Vector2 offset = rays[i] * radius;
                Vector2 point = waveOrigin + offset;
                bool visible = Mathf.Abs(point.x) < limits.x + .65f && Mathf.Abs(point.y) < limits.y + .65f
                    && !Layout.Blocked(waveOrigin, point);
                var part = waveParts[i];
                if (part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
                if (!visible) continue;
                part.localPosition = offset;
                part.localScale = new Vector3(Mathf.Max(.08f, radius * 2 * Mathf.PI / WaveParts), .14f, 1);
            }
            float distance = Vector2.Distance(hero, waveOrigin);
            // Sweep across frames. A successful dash consumes this wave's one contact.
            if (!waveSpent && lastDistance >= lastRadius - .5f && distance <= radius + .5f &&
                !Layout.Blocked(waveOrigin, hero))
            {
                waveSpent = true;
                Hurt(16, immune);
            }
            lastDistance = distance;
            lastRadius = radius;
            if (age >= 2)
            {
                waveRoot.gameObject.SetActive(false);
                pulseBeat = -1;
            }
        }
    }
}
