using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace BeatBrain
{
    public sealed class SongClock : MonoBehaviour
    {
        const double Lead = 1.6;
        internal const double PerfectWindow = .040;
        internal const double Window = .130;
        const string DelayKey = "BeatBrain.DelayMs";
        double delay;
        bool calibrating, debug;
        const string ReticleKey = "BeatBrain.Reticle";
        bool reticle = true, usingReticle, hidCursor;
        Vector2 aimPoint;
        readonly TapCalibration calibration = new TapCalibration();
        int nextNote, combo;
        int lastDash, lastShot;
        bool noTimingTarget;
        AudioSource dryFire;
        PrototypeArena arena;
        float deviation;
        double noticeUntil;
        string notice;
        const double TickAhead = 0.12;
        readonly AudioSource[] ticks = new AudioSource[4];
        Camera view;
        Transform player;
        AudioSource feedback;
        AudioClip hitSound;
        AudioSource song;
        AudioClip original, cmhClip;
        bool cmh;
        double cmhOffset;
        const string CmhFile = "cmh-mzlff-bejslajn-biznes-mp3.mp3";
        readonly double[] trial = new double[16], sortedTrial = new double[16];
        int trialCount, lastTrialBeat;
        string trialReport;

        internal void Bind(Camera camera, Transform hero, PrototypeArena world)
        {
            view = camera;
            player = hero;
            arena = world;
        }

        AudioClip click;
        double start;
        double offset = BeatMap.DefaultOffset;
        double trackBpm = BeatMap.DefaultBpm;
        InputAction taps;
        int next, firstSlot, endSlot;
        BeatMap map;
        double endTime;
        bool listening;
        internal AudioClip Music => original;
        internal bool Listening => listening && playing;
        internal double SlotTime(int slot) => BeatTime(0) + slot * Period / BeatMap.Slots;
        internal int SlotAt(double time) => (int)Math.Floor((time - BeatTime(0)) * BeatMap.Slots / Period);
        internal int Density(int beat) => track ? map.Rate(beat) : 1;

        bool playing, track, overlay;
        readonly BattleHud hud = new BattleHud();
        bool? battleResult;
        int finalKills, finalHealth;
        double runPosition;
        int battleStart;
        double tapUntil;
        const string GlowKey = "BeatBrain.PerfectGlow";
        bool glowEnabled;
        double glowStart = double.NegativeInfinity;
        string timing, judgement;
        Color timingColor;
        GUIStyle timingStyle;
        string status = "Loading 80.mp3";

        public double Bpm => cmh ? 128 : track ? trackBpm : 120;
        double GridOffset => cmh ? cmhOffset : track ? offset : 0;
        public double Period => 60.0 / Bpm;
        public double SongTime => AudioSettings.dspTime - start;
        public double BeatTime(int index) => GridOffset + index * Period;

        AudioSource Source()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        static AudioClip CreateDryFire(int rate)
        {
            // Two damped impacts: the trigger stops, then the mechanism springs back.
            var rng = new System.Random(812);
            var samples = new float[rate / 8];
            void Impact(float start, float level, float frequency)
            {
                int first = (int)(rate * start);
                for (int i = first; i < samples.Length; i++)
                {
                    float t = (i - first) / (float)rate;
                    float noise = (float)rng.NextDouble() * 2 - 1;
                    float angle = 2 * Mathf.PI * frequency * t;
                    float body = Mathf.Sin(angle) + .42f * Mathf.Sin(angle * 2.71f);
                    samples[i] += level * Mathf.Min(1, t * 3600) *
                        (.43f * body * Mathf.Exp(-120 * t) + noise * Mathf.Exp(-320 * t));
                }
            }
            Impact(0, .54f, 520);
            Impact(.031f, .34f, 320);
            var clip = AudioClip.Create("Empty chamber", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        IEnumerator Start()
        {
            reticle = PlayerPrefs.GetInt(ReticleKey, 1) != 0;
            delay = PlayerPrefs.GetInt(DelayKey, 0) / 1000.0;
            glowEnabled = PlayerPrefs.GetInt(GlowKey, 0) == 1;
            song = Source();
            // Short non-musical click for checking the grid by ear.
            int rate = AudioSettings.outputSampleRate;
            var samples = new float[rate / 50];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                samples[i] = .25f * Mathf.Sin(2 * Mathf.PI * 1300 * t) * Mathf.Exp(-260 * t);
            }
            click = AudioClip.Create("Tick", samples.Length, 1, rate, false);
            click.SetData(samples, 0);
            for (int i = 0; i < ticks.Length; i++)
            {
                ticks[i] = Source();
                ticks[i].clip = click;
            }
            dryFire = Source();
            dryFire.clip = CreateDryFire(rate);
            feedback = Source();
            var hit = new float[rate / 10];
            for (int i = 0; i < hit.Length; i++)
            {
                float t = (float)i / rate;
                float envelope = Mathf.Min(1f, 900f * t) * Mathf.Exp(-48f * t);
                hit[i] = envelope * (.36f * Mathf.Sin(2 * Mathf.PI * 820 * t)
                    + .13f * Mathf.Sin(2 * Mathf.PI * 2050 * t));
            }
            hitSound = AudioClip.Create("Hit", hit.Length, 1, rate, false);
            hitSound.SetData(hit, 0);
            Restart(false);
            StartCoroutine(LoadCmh());
            string file = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "80.mp3"));
            if (!File.Exists(file))
            {
                status = "Place 80.mp3 next to Assets and restart Play";
                yield break;
            }
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, AudioType.MPEG);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                status = "Cannot load 80.mp3";
                Debug.LogWarning(request.error);
                yield break;
            }
            original = DownloadHandlerAudioClip.GetContent(request);
            status = original ? "F2: 80.mp3" : "Cannot decode 80.mp3";
        }

        IEnumerator LoadCmh()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", CmhFile));
            if (!File.Exists(path)) yield break;
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                cmhClip = DownloadHandlerAudioClip.GetContent(request);
            else Debug.LogWarning(request.error);
        }

        void StartCmh(bool full)
        {
            if (!cmhClip || cmhClip.length < 16)
            {
                Notify("F9: CMH MP3 missing or loading");
                return;
            }
            // One note per quarter. The decoded file has a short tail beyond beat 240.
            var test = new BeatMap { beats = new int[240] };
            Array.Fill(test.beats, 1);
            Begin(test, full ? 0 : 32 * 4, 240 * 4, false, full ? 0 : 14.0625, true);
        }

        void Restart(bool useTrack)
        {
            if (useTrack && !original) return;
            try
            {
                Begin(useTrack ? BeatMap.Load(original.length) : null, 0, int.MaxValue, false, 0);
            }
            catch (Exception ex)
            {
                Notify("Map error / see Console");
                Debug.LogError(ex.Message);
            }
        }

        internal void StopRun()
        {
            playing = listening = calibrating = false;
            battleResult = null;
            if (arena.Battle.Active) arena.ResetCombat();
            song.Stop();
            dryFire.Stop();
            feedback.Stop();
            foreach (var tick in ticks) tick.Stop();
            RestoreCursor();
        }

        internal void Preview(BeatMap chart, int first, int end, bool listen, double position)
        {
            offset = BeatMap.DefaultOffset;
            trackBpm = BeatMap.DefaultBpm;
            Begin(chart, first, end, listen, position, preview: true);
        }

        void Begin(BeatMap chart, int first, int end, bool listen, double position, bool useCmh = false, bool preview = false)
        {
            StopRun();
            runPosition = position;
            hud.Reset();
            cmh = useCmh;
            song.clip = cmh ? cmhClip : original;
            ResetTrial();
            map = chart;
            track = chart != null;
            listening = listen;
            firstSlot = first;
            endSlot = end;
            endTime = track ? Math.Min(song.clip.length, SlotTime(end)) : double.PositiveInfinity;
            combo = 0;
            lastDash = lastShot = -1;
            noTimingTarget = false;
            battleStart = first / BeatMap.Slots;
            arena.ResetCombat(track && !preview);
            double launch = AudioSettings.dspTime + (listen ? .10 : Lead);
            start = launch - position;
            tapUntil = double.NegativeInfinity;
            timing = null;
            next = nextNote = firstSlot;
            playing = true;
            if (track)
            {
                song.timeSamples = Mathf.Clamp((int)(position * song.clip.frequency), 0, song.clip.samples - 1);
                song.PlayScheduled(launch);
                if (endTime < song.clip.length) song.SetScheduledEndTime(start + endTime);
            }
        }

        void OnEnable()
        {
            if (taps == null)
            {
                taps = new InputAction("Taps", InputActionType.PassThrough);
                taps.AddBinding("<Mouse>/leftButton");
                taps.AddBinding("<Mouse>/rightButton");
                taps.AddBinding("<Keyboard>/space");
                taps.performed += OnTap;
            }
            taps.Enable();
        }

        void OnDisable()
        {
            taps?.Disable();
            RestoreCursor();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) RestoreCursor();
        }

        void RestoreCursor()
        {
            usingReticle = false;
            if (hidCursor) Cursor.visible = true;
            hidCursor = false;
        }

        void LateUpdate()
        {
            var mouse = Mouse.current;
            if (!reticle || !playing || listening || calibrating || !Application.isFocused || mouse == null)
            {
                RestoreCursor();
                return;
            }

            // Use the same screen point as Fire, even at the edges of the arena.
            Vector2 point = mouse.position.ReadValue();
            if (point.x < 0 || point.x >= Screen.width || point.y < 0 || point.y >= Screen.height)
            {
                RestoreCursor();
                return;
            }
            aimPoint = new Vector2(point.x, Screen.height - point.y);
            usingReticle = true;
            if (Cursor.visible)
            {
                Cursor.visible = false;
                hidCursor = true;
            }
        }

        void OnTap(InputAction.CallbackContext context)
        {
            if (!playing || listening || !context.ReadValueAsButton()) return;
            bool dash = context.control.device is Keyboard;
            if (dash && calibrating) return;
            // Convert the input event timestamp to the scheduled song timeline.
            double age = Math.Max(0, Time.realtimeSinceStartupAsDouble - context.time);
            double pressed = SongTime - age;
            if (pressed < -Lead) return;
            if (calibrating)
            {
                calibration.Tap(pressed, Period);
                if (calibration.Done)
                {
                    playing = false;
                    foreach (var tick in ticks) tick.Stop();
                }
                return;
            }
            if (track && (pressed - delay >= endTime + Window || pressed - delay < SlotTime(firstSlot) - Window)) return;
            // Even a second click on a consumed note should give empty-chamber feedback.
            bool empty = !dash && arena.Battle.Active && arena.Battle.Ammo == 0;
            if (empty) dryFire.Play();
            ShowTiming(pressed - delay, dash, empty);
        }

        void Notify(string message)
        {
            notice = message;
            noticeUntil = AudioSettings.dspTime + 4;
        }

        void ResetTrial()
        {
            trialCount = 0;
            lastTrialBeat = -1;
            trialReport = null;
        }

        // First tap per beat. Do not select only hits or a constant bias would disappear.
        void RecordTrial(int slot, double ms)
        {
            if (slot <= lastTrialBeat) return;
            lastTrialBeat = slot;
            trial[trialCount++ % trial.Length] = ms;
            if (trialCount < trial.Length) return;
            Array.Copy(trial, sortedTrial, trial.Length);
            Array.Sort(sortedTrial);
            double center = (sortedTrial[7] + sortedTrial[8]) * .5;
            int perfect = 0, centered = 0;
            foreach (double value in sortedTrial)
            {
                if (Math.Abs(value) <= PerfectWindow * 1000) perfect++;
                if (Math.Abs(value - center) <= PerfectWindow * 1000) centered++;
            }
            trialReport = $"Perfect {perfect}/16    Median {center:+0;-0;0} ms    Centered {centered}/16";
        }

        void SetDelay(int ms)
        {
            ms = Math.Clamp(ms, -200, 200);
            ResetTrial();
            delay = ms / 1000.0;
            PlayerPrefs.SetInt(DelayKey, ms);
            PlayerPrefs.Save();
            Notify($"Sync  {ms:+0;-0;0} ms");
        }

        void HandleCalibration(TapCalibration.Action action)
        {
            if (action == TapCalibration.Action.None) return;
            if (action == TapCalibration.Action.Save)
            {
                if (!calibration.CanSave) return;
                SetDelay(calibration.ProposedMs);
            }
            Restart(false);
            if (action == TapCalibration.Action.Retry)
            {
                calibration.Reset(delay);
                calibrating = true;
            }
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null && !listening && k.f4Key.wasPressedThisFrame)
            {
                HandleCalibration(TapCalibration.Action.Retry);
                return;
            }
            if (calibrating && k != null)
            {
                if (k.escapeKey.wasPressedThisFrame)
                    HandleCalibration(TapCalibration.Action.Cancel);
                else if (calibration.CanSave && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
                    HandleCalibration(TapCalibration.Action.Save);
            }
#if UNITY_EDITOR
            if (!calibrating && k != null && k.f8Key.wasPressedThisFrame)
            {
                BeatMapWindow.Open();
                return;
            }
#endif
            if (!calibrating && k != null && !listening)
            {
                if (battleResult.HasValue && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
                {
                    Begin(map, firstSlot, endSlot, false, runPosition, cmh);
                    if (!track) arena.ResetCombat(true);
                    return;
                }
                if (k.f5Key.wasPressedThisFrame) SetDelay(0);
                if (k.f6Key.wasPressedThisFrame) debug = !debug;
                if (k.f7Key.wasPressedThisFrame)
                {
                    reticle = !reticle;
                    PlayerPrefs.SetInt(ReticleKey, reticle ? 1 : 0);
                    PlayerPrefs.Save();
                    Notify(reticle ? "F7   /   Reticle" : "F7   /   Lane");
                }
                if (k.f3Key.wasPressedThisFrame)
                {
                    glowEnabled = !glowEnabled;
                    Notify(glowEnabled ? "Glow ON" : "Glow OFF");
                    glowStart = double.NegativeInfinity;
                    PlayerPrefs.SetInt(GlowKey, glowEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                }
                if (k.f1Key.wasPressedThisFrame) Restart(false);
                if (k.f2Key.wasPressedThisFrame) Restart(true);
                if (k.f9Key.wasPressedThisFrame) StartCmh(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed);
                if (playing && k.f10Key.wasPressedThisFrame)
                {
                    bool enable = !arena.Battle.Active;
                    arena.ResetCombat(enable);
                    hud.Reset();
                    combo = 0;
                    timing = null;
                    battleStart = Math.Max(firstSlot / BeatMap.Slots,
                        1 + (int)Math.Floor((SongTime - delay - GridOffset) / Period));
                    Notify(enable ? "Enemies ON" : "Practice target");
                }
                if (track && k.mKey.wasPressedThisFrame)
                {
                    overlay = !overlay;
                    Notify(overlay ? "Click ON" : "Click OFF");
                }
                if (track)
                {
                    int shift = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                              - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                    if (cmh) cmhOffset = Math.Clamp(cmhOffset + shift * .005, -.2, .2);
                    else offset = Math.Clamp(offset + shift * .005, -.2, .2);
                    int change = (k.upArrowKey.wasPressedThisFrame ? 1 : 0)
                               - (k.downArrowKey.wasPressedThisFrame ? 1 : 0);
                    if (!cmh && change != 0)
                    {
                        trackBpm = Math.Clamp(Math.Round(trackBpm + change * .01, 3), 60, 160);
                        Restart(true);
                    }
                }
            }
            if (!playing) return;
            double now = SongTime;
            if (track && now >= endTime + (listening ? 0 : Math.Max(0, delay) + Window + .32))
            {
                if (arena.Battle.Active) FinishBattle(true);
                else playing = false;
                return;
            }
            if (arena.Battle.Active && now - delay < endTime)
            {
                int beat = (int)Math.Floor((now - delay - GridOffset) / Period);
                arena.Battle.Step(beat - battleStart, arena.Position, arena.Invulnerable);
                if (arena.Battle.Health == 0)
                {
                    FinishBattle(false);
                    return;
                }
            }
            // Skip overdue ticks after a frame hitch instead of playing a burst.
            while (next < endSlot && SlotTime(next) <= now + TickAhead)
            {
                if ((!track || overlay || listening) && Note(next, out double beat) && beat > now)
                    ticks[(track ? next : next / BeatMap.Slots) % ticks.Length].PlayScheduled(start + beat);
                next++;
            }
        }

        void FinishBattle(bool won)
        {
            finalKills = arena.Battle.Kills;
            finalHealth = arena.Battle.Health;
            StopRun();
            arena.FreezeAfterBattle();
            battleResult = won;
        }

        internal bool Note(int slot, out double time)
        {
            time = SlotTime(slot);
            if (slot < firstSlot || slot >= endSlot) return false;
            return track ? time < endTime && map.Has(slot) : slot % BeatMap.Slots == 0;
        }

        internal double ApproachTime(int slot)
        {
            for (int i = slot - 1; i >= firstSlot && SlotTime(slot) - SlotTime(i) < .75; i--)
                if (Note(i, out double previous)) return Math.Min(.68, SlotTime(slot) - previous - PerfectWindow);
            return .68;
        }

        internal bool Played(int slot) => slot < nextNote;

        void ShowTiming(double now, bool dash, bool empty)
        {
            int center = Math.Max(0, SlotAt(now));
            double nearest = double.PositiveInfinity;
            int chosen = -1;
            for (int slot = Math.Max(0, center - 4); slot <= center + 4; slot++)
            {
                if (!Note(slot, out double time)) continue;
                if (Math.Abs(now - time) >= Math.Abs(now - nearest)) continue;
                nearest = time;
                chosen = slot;
            }
            if (dash && (chosen < 0 || chosen % BeatMap.Slots != 0)) return;
            if (chosen < 0)
            {
                if (now < BeatTime(0) || now >= endTime) return;
                combo = 0;
                noTimingTarget = true;
                timing = judgement = "MISS";
                timingColor = new Color(1f, .32f, .42f);
                tapUntil = now + .23;
                if (arena.Battle.Active) hud.Record("MISS", combo);
                arena.Fire(3, timingColor);
                return;
            }
            double ms = (now - nearest) * 1000;
            if (!dash && !track && now >= -Period * .5) RecordTrial(chosen, Math.Round(ms, 6));
            double error = Math.Round(Math.Abs(ms), 6);
            bool inWindow = error <= Window * 1000;
            bool paired = inWindow && Played(chosen);
            if (dash && !inWindow) return;
            if (inWindow)
            {
                // A shot and a dash can share a note, but never score it twice.
                if (dash)
                {
                    if (chosen <= lastDash || (paired && chosen != lastShot)) return;
                    if (!arena.Battle.TryDash(chosen / BeatMap.Slots - battleStart)) return;
                    lastDash = chosen;
                    arena.Dash();
                }
                else
                {
                    if (chosen <= lastShot || (paired && chosen != lastDash)) return;
                    lastShot = chosen;
                }
                if (!paired) nextNote = chosen + 1;
            }

            string grade;
            Color color;
            int damage;
            bool perfect = error <= PerfectWindow * 1000;
            if (perfect)
                (grade, color, damage) = ("PERFECT", Color.cyan, 15);
            else if (inWindow)
                (grade, color, damage) = ("GREAT", Color.green, 10);
            else
                (grade, color, damage) = ("MISS", new Color(1f, .32f, .42f), 3);

            if (!dash) arena.Fire(damage, color, perfect);
            if (paired) return;
            combo = inWindow ? combo + 1 : 0;
            if (arena.Battle.Active) hud.Record(grade, combo);
            tapUntil = SongTime - delay + .32;
            noTimingTarget = false;
            deviation = (float)ms;
            timingColor = color;

            if (perfect && !empty)
            {
                feedback.pitch = 1.2f;
                feedback.PlayOneShot(hitSound);
            }

            double dsp = AudioSettings.dspTime;
            if (glowEnabled && perfect && dsp - glowStart >= 1.0)
                glowStart = dsp;

            judgement = grade;
            timing = $"{grade}   {ms:+0;-0;0} ms";
        }

        void DrawTiming(double now, Rect area)
        {
            timingStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            timingStyle.fontSize = Mathf.Clamp((int)(area.width / 16), 12, 19);
            bool showGrade = timing != null && now < tapUntil;
            if (showGrade)
            {
                timingStyle.normal.textColor = timingColor;
                bool simple = usingReticle && !debug;
                if (simple) RhythmLane.ComboBadge(new Rect(area.x, area.y, area.width, 25));
                else RhythmLane.Result(area, deviation, timingColor, noTimingTarget);
                float width = combo > 0 ? area.width * .76f : area.width;
                GUI.Label(new Rect(area.x, area.y, width, 25), simple ? judgement : timing, timingStyle);
            }
            if (combo > 0)
            {
                timingStyle.normal.textColor = Color.white;
                float x = area.x + area.width * .76f;
                var badge = new Rect(x, area.y, area.width * .24f, 25);
                if (!showGrade) RhythmLane.ComboBadge(badge);
                GUI.Label(badge, $"x{combo}", timingStyle);
            }
        }

        void OnGUI()
        {
            if (calibrating)
            {
                HandleCalibration(calibration.Draw());
                return;
            }
            if (Event.current.type != EventType.Repaint) return;
            double now = SongTime - delay;
            if (battleResult.HasValue)
            {
                hud.Results(battleResult.Value, finalHealth, finalKills,
                    cmh ? "CMH   /   128 BPM" : track ? "80.mp3" : "МЕТРОНОМ");
                return;
            }
            if (arena.Battle.Active) hud.Draw(arena, view, player, endTime - now, debug);
            if (playing && !track && !arena.Battle.Active)
            {
                float width = Mathf.Min(Screen.width - 12, 440);
                float y = usingReticle && aimPoint.y > Screen.height - 155 ? 46 : Screen.height - 36;
                GUI.Box(new Rect((Screen.width - width) / 2, y, width, 27),
                    trialReport ?? $"Sync {delay * 1000:+0;-0;0} ms     Taps {trialCount}/16     F4 Calibrate     F9 CMH");
            }
            bool nearHint = usingReticle && aimPoint.x < 560 && aimPoint.y < 215;
            if (!nearHint && AudioSettings.dspTime < noticeUntil)
                GUI.Box(new Rect(12, arena.Battle.Active ? Screen.height - 42 : 12, 295, 26), notice);
            else if (!arena.Battle.Active && !nearHint && !debug && (!track || !playing))
                GUI.Box(new Rect(12, 12, 370, 26), $"{status}   /   F4 Sync   /   F6 Info   /   F7 View");
            bool hidePanel = false;
            if (playing && !listening && player && view)
            {
                double age = AudioSettings.dspTime - glowStart;
                if (glowEnabled && age >= 0 && age < .60)
                {
                    float intensity = age < .16
                        ? Mathf.SmoothStep(0, 1, (float)(age / .16))
                        : Mathf.SmoothStep(1, 0, (float)((age - .16) / .44));
                    RhythmLane.DrawEdges(intensity, new Color32(92, 207, 190, 255));
                }
                if (usingReticle)
                {
                    Rect result = RhythmLane.DrawReticle(this, now, aimPoint);
                    if (!track && !arena.Battle.Active && !debug && now < BeatTime(4) && timing == null)
                        GUI.Box(result, "Click when rings meet");
                    else
                        DrawTiming(now, result);
                    hidePanel = aimPoint.x < 550 && aimPoint.y < 320;
                }
                else
                {
                    Vector3 p = view.WorldToScreenPoint(player.position + Vector3.up * 1.42f);
                    float w = Mathf.Min(Screen.width - 16f, Mathf.Clamp(Screen.height * .23f, 160, 320));
                    float x = Mathf.Clamp(p.x, w / 2 + 8, Screen.width - w / 2 - 8);
                    float y = Mathf.Clamp(Screen.height - p.y, w * .10f + 40, Screen.height - w * .10f - 4);
                    var lane = new Rect(x - w / 2, y - w * .10f, w, w * .20f);
                    RhythmLane.Draw(this, now, lane);
                    DrawTiming(now, new Rect(lane.x, lane.y - 35, w, 35));
                    hidePanel = lane.x < 385 && lane.y < 170;
                }
            }
            if (!debug || hidePanel || listening) return;
            double elapsed = now - BeatTime(0);
            int beat = (int)Math.Floor(elapsed / Period);
            GUI.Box(new Rect(12, 12, 365, 124), "");
            GUI.Label(new Rect(24, 17, 350, 22),
                $"{(cmh ? "CMH" : track ? "80.mp3" : "Metronome")}   {Bpm:F3} BPM   {(playing ? Math.Max(0, beat + 1).ToString() : "End")}");
            GUI.Label(new Rect(24, 40, 350, 22), "F1: 120 BPM    " + status);
            if (track)
            {
                GUI.Label(new Rect(24, 62, 350, 22),
                    $"M: click {(overlay ? "ON" : "OFF")}    Left/Right: {GridOffset * 1000:F0} ms");
                GUI.Label(new Rect(24, 83, 350, 22), cmh ? "Shift+F9: full track" : "Up/Down: BPM +/- 0.01 (restart)");
            }
            GUI.Label(new Rect(24, 106, 325, 22), $"F4 Sync   F5 Reset   F3 Glow {(glowEnabled ? "ON" : "OFF")}");
        }

        void OnDestroy()
        {
            taps?.Dispose();
            if (original) Destroy(original);
            if (cmhClip) Destroy(cmhClip);
            if (click) Destroy(click);
            if (hitSound) Destroy(hitSound);
            if (dryFire && dryFire.clip) Destroy(dryFire.clip);
        }
    }
}
