using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace BeatBrain
{
    internal enum NoteInput { Any, Left, Right }

    public sealed partial class SongClock : MonoBehaviour
    {
        const double Lead = 1.6;
        internal const double PerfectWindow = .040;
        internal const double Window = .130;
        const string DelayKey = "BeatBrain.DelayMs";
        double delay;
        bool calibrating, debug;
        const string CompactLaneKey = "BeatBrain.CompactLane";
        bool compactLane, usingReticle, hidCursor;
        Vector2 aimPoint;
        readonly TapCalibration calibration = new TapCalibration();
        int nextNote, combo;
        readonly NoteInput[] inputs = new NoteInput[32];
        int plannedTo = -1, pistolIndex;
        readonly int[] hidden = new int[32];
        int specialIndex;
        PrototypeArena.WeaponKind? lastSpecial;

        internal NoteInput InputFor(int slot) => inputs[slot % inputs.Length];

        void ResetInputPlan()
        {
            pistolIndex = specialIndex = 0;
            lastFreeDash = -1;
            lastSpecial = null;
            Array.Fill(hidden, -1);
            plannedTo = Math.Max(firstSlot, SlotAt(LaneTime - Window)) - 1;
            Array.Clear(inputs, 0, inputs.Length);
        }

        // Snapshot the action as the note enters view. A swap cannot relabel a visible note.
        void PlanThrough(int last)
        {
            for (; plannedTo < last; )
            {
                int slot = ++plannedTo;
                int index = slot % inputs.Length;
                inputs[index] = NoteInput.Any;
                hidden[index] = -1;
                if (!RawNote(slot, out _) || IsHold(slot) || IsHold(slot - BeatMap.Slots)) continue;
                var battle = arena.Battle;
                if (battle.Launcher)
                {
                    if (lastSpecial != battle.ActiveWeapon) specialIndex = 0;
                    lastSpecial = battle.ActiveWeapon;
                    // Count mapped events, including subdivisions, never elapsed beats or clicks.
                    if (specialIndex++ % 2 != 0) hidden[index] = slot;
                    continue;
                }
                lastSpecial = null;
                if (!battle.Dual) continue;
                inputs[index] = pistolIndex++ % 2 == 0 ? NoteInput.Right : NoteInput.Left;
            }
        }

        // Only reserve a lookahead for a real subdivision. The same snapshot
        // drives the hint, the incoming chevron and the input check after a swap.
        void PlanVisible(double now)
        {
            int edge = SlotAt(now + RhythmLane.Preview(compactLane));
            PlanThrough(edge);
            if (!track) return;
            for (int i = Math.Max(firstSlot, edge - 1); i <= edge; i++)
            {
                if (!Note(i, out _) || IsHold(i) || IsHold(i - BeatMap.Slots)) continue;
                for (int j = edge + 1; j <= i + 2; j++)
                {
                    if (!RawNote(j, out _)) continue;
                    if (j > plannedTo)
                    {
                        PrepareHold(j);
                        PlanThrough(j);
                    }
                    if (Note(j, out _)) break;
                }
            }
        }

        internal int FastNext(int slot)
        {
            if (!track || IsHold(slot) || IsHold(slot - BeatMap.Slots) || !Note(slot, out _)) return -1;
            for (int j = slot + 1; j <= slot + 2 && j <= plannedTo; j++)
            {
                if (!Note(j, out _)) continue;
                return IsHold(j) || IsHold(j - BeatMap.Slots) ? -1 : j;
            }
            return -1;
        }

        InputControl heldButton;
        int holdStart = -1;
        bool holdOffered, shotgunCharge;
        internal int ReleaseSlot => heldButton == null ? -1 : holdStart + BeatMap.Slots;

        void ResetHold()
        {
            heldButton = null;
            holdStart = -1;
            holdOffered = false;
        }

        // A visible pair belongs to the chart until it scrolls out, even after release.
        internal bool IsHold(int slot) => holdOffered && slot == holdStart;

        void PrepareHold(int slot)
        {
            const int beat = BeatMap.Slots;
            if (!track || (!previewRun && !arena.Battle.Active) || heldButton != null || slot <= holdStart ||
                slot < firstSlot || slot % (4 * beat) != 2 * beat) return;

            holdStart = slot;
            holdOffered = false;
            if (!arena.Battle.Shotgun || arena.Battle.Ammo < 1 ||
                !Note(slot, out _) || !Note(slot + beat, out _)) return;
            for (int i = 1; i < beat; i++)
            {
                if (Note(slot + i, out _)) return;
                if (i * Period / beat < 2 * Window && Note(slot + beat + i, out _)) return;
            }
            holdOffered = true;
        }

        double boostUntil = double.NegativeInfinity;
        const int BoostStride = BeatMap.Slots / 2;
        int boostSlot, boostEndSlot;
        int lastShot;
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
        AudioSource song, repeatSource;
        bool previewRun, repeatPreview, previewClicks;
        double repeatFrom = 0;
#if UNITY_EDITOR
        PrototypeArena.WeaponKind previewWeapon;
#endif
        bool boundaryHandled;
        internal bool Previewing => previewRun && playing;
        internal bool CompactLane => compactLane;
        internal double LaneTime => SongTime - (listening ? 0 : delay);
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
        int lastFreeDash = -1;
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
        int finalDamage;
        Action launchArena;
        string nextTrack;
        internal double BoostDuration => arena.Battle.GodBpmDuration;
        bool Continuing => battleResult == true && arena.Battle.Build.CanContinue;

        void Offer(BeatMap chart, int first, int end, double position, bool useCmh, Tape tape = null)
        {
            bool keep = Continuing;
            StopRun();
            arena.ResetCombat();
            arena.FreezeAfterBattle();
            arena.Battle.Build.Deal(keep);
            nextTrack = tape != null ? tape.Caption : useCmh ? "CMH   /   128 BPM" : "80.mp3";
            launchArena = () => Begin(chart, first, end, false, position, useCmh, tape: tape);
        }

        void Choose(int index)
        {
            if (launchArena == null) return;
            var build = arena.Battle.Build;
            build.Owned.Add(build.Choices[index]);
            var launch = launchArena;
            launchArena = null;
            launch();
        }
        int finalKills, finalHealth;
        string bossResult;
        double runPosition;
        int battleStart;
        double tapUntil;
        const string GlowKey = "BeatBrain.PerfectGlow";
        bool glowEnabled;
        double glowStart = double.NegativeInfinity;
        string timing;
        Color timingColor;
        GUIStyle timingStyle;
        string status = "Loading 80.mp3";

        public double Bpm => activeTape?.Bpm ?? (cmh ? 128 : track ? trackBpm : 120);
        double GridOffset => activeTape?.Offset ?? (cmh ? cmhOffset : track ? offset : 0);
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
            compactLane = PlayerPrefs.GetInt(CompactLaneKey, 0) != 0;
            delay = PlayerPrefs.GetInt(DelayKey, 0) / 1000.0;
            glowEnabled = PlayerPrefs.GetInt(GlowKey, 0) == 1;
            song = Source();
            repeatSource = Source();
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
            LoadSettings();
            SetupDeck();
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
            Offer(test, full ? 0 : 32 * 4, 240 * 4, full ? 0 : 14.0625, true);
        }

        void Restart(bool useTrack, bool retune = false)
        {
            if (useTrack && !original) return;
            try
            {
                var chart = useTrack ? BeatMap.Load(original.length) : null;
                if (useTrack && !retune) Offer(chart, 0, int.MaxValue, 0, false);
                else Begin(chart, 0, int.MaxValue, false, 0);
            }
            catch (Exception ex)
            {
                if (deckOpen) DeckMessage("MAP ERROR", "80.MP3");
                Notify("Map error / see Console");
                Debug.LogError(ex.Message);
            }
        }

        internal void StopRun()
        {
            CloseDeck();
            ResumeRun();
            bool resetPreview = previewRun;
            previewRun = repeatPreview = false;
            repeatSource.Stop();
            ResetHold();
            boostUntil = double.NegativeInfinity;
            playing = listening = calibrating = false;
            battleResult = null;
            launchArena = null;
            if (arena.Battle.Active || resetPreview) arena.ResetCombat();
            song.Stop();
            dryFire.Stop();
            feedback.Stop();
            foreach (var tick in ticks) tick.Stop();
            RestoreCursor();
        }

#if UNITY_EDITOR
        internal void Preview(BeatMap chart, int first, int end, bool listen, double position,
            bool repeat, bool clicks, PrototypeArena.WeaponKind weapon)
        {
            offset = BeatMap.DefaultOffset;
            trackBpm = BeatMap.DefaultBpm;
            Begin(chart, first, end, listen, position, preview: true);
            previewClicks = clicks;
            previewWeapon = weapon;
            arena.Battle.SetTestWeapon(weapon);
            // Allow the last release to clear and the first note to enter view on each test.
            repeatFrom = SlotTime(first) - (listen ? 0 : Period);
            repeatPreview = repeat && endTime > repeatFrom;
            if (repeatPreview) QueueRepeat();
        }

        internal void SetPreviewClicks(bool value) => previewClicks = value;
#endif

        // Two scheduled sources keep the loop aligned even between game frames.
        void QueueRepeat()
        {
            boundaryHandled = false;
            repeatSource.clip = song.clip;
            repeatSource.timeSamples = (int)(Math.Max(0, repeatFrom) * song.clip.frequency);
            repeatSource.PlayScheduled(start + endTime + Math.Max(0, -repeatFrom));
            repeatSource.SetScheduledEndTime(start + endTime + (endTime - repeatFrom));
        }

        void AdvancePreview(ref double now)
        {
            if (!repeatPreview) return;
            if (now >= endTime + (listening ? 0 : Math.Max(0, delay) + Window))
            {
                (song, repeatSource) = (repeatSource, song);
                start += endTime - repeatFrom;
                now = SongTime;
                next = nextNote = firstSlot;
                lastShot = -1;
                ResetHold();
                ResetInputPlan();
                QueueRepeat();
            }
        }

        void Begin(BeatMap chart, int first, int end, bool listen, double position, bool useCmh = false, bool preview = false, Tape tape = null)
        {
            StopRun();
            previewRun = preview;
            runPosition = position;
            hud.Reset();
            cmh = useCmh;
            activeTape = tape;
            song.clip = tape != null ? tape.Clip : cmh ? cmhClip : original;
            ResetTrial();
            map = chart;
            track = chart != null;
            listening = listen;
            firstSlot = first;
            endSlot = end;
            endTime = track ? Math.Min(song.clip.length, SlotTime(end)) : double.PositiveInfinity;
            combo = 0;
            lastShot = -1;
            battleStart = first / BeatMap.Slots;
            if (!track || preview) arena.Battle.Build.Owned.Clear();
            arena.ResetCombat(track && !preview);
            if (track && !preview) arena.CenterPlayer();
            double launch = AudioSettings.dspTime + (listen ? .10 : Lead);
            start = launch - position;
            ResetInputPlan();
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
                taps.AddBinding("<Keyboard>/f");
                taps.AddBinding("<Keyboard>/space");
                taps.performed += OnTap;
            }
            taps.Enable();
        }

        void OnDisable()
        {
            heldButton = null;
            ResumeRun();
            CloseDeck();
            taps?.Disable();
            RestoreCursor();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                heldButton = null;
                RestoreCursor();
            }
        }

        void RestoreCursor()
        {
            usingReticle = false;
            if (hidCursor) Cursor.visible = true;
            hidCursor = false;
        }

        void LateUpdate()
        {
            if (paused) return;
            if (arena != null)
            {
                float charge = heldButton != null && shotgunCharge && arena.Battle.Shotgun
                    ? Mathf.Clamp01((float)((SongTime - delay - SlotTime(holdStart)) / Period)) : -1f;
                arena.DrawCharge(charge);
            }
            var mouse = Mouse.current;
            if (!playing || listening || calibrating || !Application.isFocused || mouse == null)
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

        void DashAt(double now)
        {
            // Use the calibrated chart even when the weapon hides a subdivision.
            int nearest = -1;
            double error = double.PositiveInfinity;
            int center = SlotAt(now);
            for (int slot = Math.Max(firstSlot, center - 4); slot <= center + 4; slot++)
            {
                if (!RawNote(slot, out double time)) continue;
                double offset = Math.Abs(now - time);
                if (offset >= error) continue;
                nearest = slot;
                error = offset;
            }
            bool onBeat = nearest >= 0 && Math.Round(error * 1000, 6) <= Window * 1000;
            if (onBeat && nearest == lastFreeDash) return;
            arena.Battle.RecoverDash();
            if (!arena.Battle.TryDash(onBeat)) return;
            if (onBeat) lastFreeDash = nearest;
            arena.Dash();
        }

        void OnTap(InputAction.CallbackContext context)
        {
            if (deckOpen || !playing || listening || paused) return;
            bool down = context.ReadValueAsButton();
            if (!down && (heldButton == null || context.control != heldButton)) return;
            bool manual = context.control.device is Keyboard keys && context.control == keys.fKey;
            if (manual && calibrating) return;
            if (manual && (!arena.Battle.Active || arena.Battle.Unarmed || Mouse.current == null)) return;
            // Convert the input event timestamp to the scheduled song timeline.
            double age = Math.Max(0, Time.realtimeSinceStartupAsDouble - context.time);
            double pressed = SongTime - age;
            if (pressed < -Lead) return;
            if (context.control.device is Keyboard keyboard && context.control == keyboard.spaceKey)
            {
                if (down && !calibrating) DashAt(pressed - delay);
                return;
            }
            if (heldButton != null)
            {
                if (!down)
                {
                    FinishHold(pressed - delay);
                    return;
                }
                if (!manual) return;
                heldButton = null;
            }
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
            if (pressed - delay < boostUntil)
            {
                if (manual)
                {
                    // Replace one automatic attack instead of stacking extra damage.
                    int slot = SlotAt(pressed - delay);
                    while (boostSlot + BoostStride <= slot) boostSlot += BoostStride;
                    bool available = boostSlot < boostEndSlot;
                    arena.ThrowWeapon(available ? ThrowGrade.Perfect : ThrowGrade.Miss);
                    if (available) boostSlot += BoostStride;
                }
                return;
            }
            bool empty = arena.Battle.Active && !arena.Battle.Unarmed && arena.Battle.Ammo == 0;
            ShowTiming(pressed - delay, empty, manual, context.control);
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
            if (deckOpen) { UpdateDeck(k); return; }
            if (!playing && !calibrating && k != null && k.escapeKey.wasPressedThisFrame)
            {
                OpenDeck();
                return;
            }
            if (launchArena != null)
            {
                if (k == null) return;
                if (k.digit1Key.wasPressedThisFrame) Choose(0);
                else if (k.digit2Key.wasPressedThisFrame) Choose(1);
                else if (k.digit3Key.wasPressedThisFrame) Choose(2);
                return;
            }
            if (playing && !listening && !calibrating && k != null && k.escapeKey.wasPressedThisFrame)
            {
                if (paused) ResumeRun();
                else PauseRun();
                return;
            }
            if (paused)
            {
                if (k != null && k.vKey.wasPressedThisFrame) ToggleStyle();
#if UNITY_EDITOR
                if (k != null && k.f8Key.wasPressedThisFrame && original) BeatMapWindow.Open();
#endif
                return;
            }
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
                    if (track) Offer(map, firstSlot, endSlot, runPosition, cmh, activeTape);
                    else
                    {
                        Begin(map, firstSlot, endSlot, false, runPosition);
                        arena.ResetCombat(true);
                    }
                    return;
                }
                if (k.f11Key.wasPressedThisFrame)
                {
                    arena.Battle.InfiniteAmmo = !arena.Battle.InfiniteAmmo;
                    Notify(arena.Battle.InfiniteAmmo ? "Патроны ∞" : "Расход патронов включён");
                }
                if (arena.Battle.Active && k.f12Key.wasPressedThisFrame)
                    arena.Battle.CallSpeaker();
                if (k.f5Key.wasPressedThisFrame) SetDelay(0);
                if (k.f6Key.wasPressedThisFrame) { debug = !debug; SaveSettings(); }
                if (playing && k.vKey.wasPressedThisFrame) ToggleStyle();
                if (k.f7Key.wasPressedThisFrame)
                {
                    compactLane = !compactLane;
                    PlayerPrefs.SetInt(CompactLaneKey, compactLane ? 1 : 0);
                    PlayerPrefs.Save();
                    Notify(compactLane ? "F7   /   Short lane" : "F7   /   Standard lane");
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
                if (k.f2Key.wasPressedThisFrame) { Restart(true); return; }
                if (k.f9Key.wasPressedThisFrame) { StartCmh(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed); return; }
                if (playing && k.f10Key.wasPressedThisFrame) ToggleCombat();
                if (track && k.mKey.wasPressedThisFrame)
                {
                    if (previewRun) previewClicks = !previewClicks;
                    else { overlay = !overlay; SaveSettings(); }
                    Notify((previewRun ? previewClicks : overlay) ? "Click ON" : "Click OFF");
                }
                if (track && !previewRun)
                {
                    int shift = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                              - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                    ShiftGrid(shift);
                    int change = (k.upArrowKey.wasPressedThisFrame ? 1 : 0)
                               - (k.downArrowKey.wasPressedThisFrame ? 1 : 0);
                    if (!cmh && activeTape == null && change != 0)
                    {
                        trackBpm = Math.Clamp(Math.Round(trackBpm + change * .01, 3), 60, 160);
                        Restart(true, retune: true);
                    }
                }
            }
            if (!playing) return;
            double now = SongTime;
            AdvancePreview(ref now);
            if (!listening && !calibrating) arena.Battle.RecoverDash();
            if (heldButton != null && SongTime - delay > SlotTime(ReleaseSlot) + Window)
                FinishHold(SongTime - delay, true);
            var wheel = Mouse.current;
            if (!listening && !calibrating && ((k != null && k.qKey.wasPressedThisFrame) ||
                (wheel != null && wheel.scroll.ReadValue().y != 0)))
            {
                arena.SwitchWeapon();
                if (heldButton != null && arena.Battle.Ammo == 0) heldButton = null;
            }
            double laneNow = listening ? now : now - delay;
            if (track && (arena.Battle.Active || previewRun) && laneNow >= boostUntil)
            {
                const int bar = BeatMap.Slots * 4;
                int visible = SlotAt(laneNow + RhythmLane.Preview(compactLane));
                int offset = 2 * BeatMap.Slots;
                if (visible >= offset) PrepareHold(offset + (visible - offset) / bar * bar);
            }
            if (!calibrating) PlanVisible(laneNow);
            if (!repeatPreview && track && now >= endTime + (listening ? 0 : Math.Max(0, delay) + Window + .32))
            {
                if (arena.Battle.Active) FinishBattle(true);
                else playing = false;
                return;
            }
            if (arena.Battle.Active && now - delay < endTime)
            {
                double liveBeat = (now - delay - GridOffset) / Period - battleStart;
                int totalBeats = track ? (int)Math.Ceiling((endTime - GridOffset) / Period - 1e-6) - battleStart : 0;
                arena.Battle.Step(liveBeat, totalBeats, arena.Position, arena.Invulnerable,
                    track && !cmh && activeTape == null ? now : double.NaN, Period, endTime);
                if (arena.Battle.Health == 0)
                {
                    FinishBattle(false);
                    return;
                }
            }
            // A projectile can finish the meter between notes. Preserve any held shotgun note.
            if (arena.Battle.Active && now - delay < endTime && heldButton == null)
                TryStartBoost(now - delay);
            if (arena.Battle.Active && now - delay < endTime && boostUntil > double.NegativeInfinity)
            {
                double position = now - delay;
                // Include a final subdivision falling between the last frame and expiry.
                if (position < boostUntil + Period / BeatMap.Slots && lastShot < boostEndSlot)
                    UpdateBoost(Math.Min(position, boostUntil - 1e-6));
                if (position >= boostUntil) boostUntil = double.NegativeInfinity;
            }
            // Schedule the first click across the loop boundary, before the next Update.
            if (repeatPreview && listening && !boundaryHandled && now + TickAhead >= endTime)
            {
                if (previewClicks && Note(firstSlot, out _) && endTime > now)
                    ticks[(firstSlot + 3) % ticks.Length].PlayScheduled(start + endTime);
                boundaryHandled = true;
            }
            // Skip overdue ticks after a frame hitch instead of playing a burst.
            while (next < endSlot && SlotTime(next) <= now + TickAhead)
            {
                if ((previewRun ? previewClicks : !track || overlay) && RawNote(next, out double beat) &&
                    (!previewRun || Note(next, out _)) && beat > now)
                    ticks[(track ? next : next / BeatMap.Slots) % ticks.Length].PlayScheduled(start + beat);
                next++;
            }
        }

        void FinishBattle(bool won)
        {
            finalKills = arena.Battle.Kills;
            finalHealth = arena.Battle.Health;
            finalDamage = arena.Battle.DamageTaken;
            bossResult = !arena.Battle.BossAppeared ? "" : arena.Battle.BossAlive ? "Босс выжил" : "Босс побеждён";
            StopRun();
            arena.FreezeAfterBattle();
            battleResult = won;
        }

        internal bool Note(int slot, out double time) =>
            RawNote(slot, out time) && hidden[slot % inputs.Length] != slot;

        bool RawNote(int slot, out double time)
        {
            time = SlotTime(slot);
            if (slot < firstSlot || slot >= endSlot) return false;
            return track ? time < endTime && map.Has(slot) : slot % BeatMap.Slots == 0;
        }

        internal bool Played(int slot) => slot < nextNote;

        bool TryStartBoost(double now, int trigger = -1)
        {
            if (now < boostUntil || !arena.Battle.SpendBoost()) return false;
            boostUntil = now + BoostDuration;
            double step = Period * BoostStride / BeatMap.Slots;
            if (trigger >= 0)
            {
                boostSlot = trigger + BoostStride;
                boostEndSlot = trigger + BoostStride * (int)Math.Ceiling(BoostDuration / step - 1e-9);
            }
            else
            {
                // Start on the next half beat without replaying the kill shot.
                boostSlot = (SlotAt(now) / BoostStride + 1) * BoostStride;
                boostEndSlot = boostSlot + BoostStride *
                    (int)Math.Ceiling((boostUntil - SlotTime(boostSlot)) / step - 1e-9);
            }
            hud.RecordBoost();
            return true;
        }

        void UpdateBoost(double now)
        {
            // Use the calibrated music grid even in rests. Never bank released shots.
            int slot = SlotAt(now + 1e-9);
            if (slot < boostSlot || slot >= boostEndSlot) return;
            slot -= (slot - boostSlot) % BoostStride;
            boostSlot = slot + BoostStride;
            if (slot <= lastShot) return;
            var mouse = Mouse.current;
            if (!Application.isFocused || mouse == null ||
                (!mouse.leftButton.isPressed && !mouse.rightButton.isPressed)) return;

            lastShot = Math.Max(lastShot, slot);
            nextNote = Math.Max(nextNote, slot + 1);
            arena.Fire(15, Color.cyan, true, freeShot: true);
        }

        void FinishHold(double now, bool expired = false)
        {
            int end = ReleaseSlot;
            heldButton = null;
            if (expired) now = Math.Max(now, SlotTime(end) + Window + .001);
            ShowTiming(now, false, false, null, end);
        }

        void ShowTiming(double now, bool empty, bool manual, InputControl button, int release = -1)
        {
            PlanVisible(now);
            int center = Math.Max(0, SlotAt(now));
            double nearest = double.PositiveInfinity;
            int chosen = -1;
            bool releasing = release >= 0;
            if (releasing)
            {
                chosen = release;
                nearest = SlotTime(chosen);
            }
            for (int slot = Math.Max(0, center - 4); !releasing && slot <= center + 4; slot++)
            {
                if (!Note(slot, out double time)) continue;
                if (Math.Abs(now - time) >= Math.Abs(now - nearest)) continue;
                nearest = time;
                chosen = slot;
            }
            // No free shots in rests or before the metronome starts.
            if (chosen < 0 || (!releasing && Math.Abs(now - nearest) > Period * .5 + 1e-9))
            {
                if (manual) arena.ThrowWeapon(ThrowGrade.Miss);
                return;
            }
            PrepareHold(chosen);
            PlanThrough(chosen);
            if (!releasing && hidden[chosen % inputs.Length] == chosen)
            {
                if (manual) arena.ThrowWeapon(ThrowGrade.Miss);
                return;
            }
            if (!releasing && IsHold(chosen - BeatMap.Slots))
            {
                // A tail is never a separate attack, even if the head was skipped.
                if (manual) arena.ThrowWeapon(ThrowGrade.Miss);
                return;
            }
            double ms = (now - nearest) * 1000;
            if (!manual && !track && now >= -Period * .5) RecordTrial(chosen, Math.Round(ms, 6));
            double error = Math.Round(Math.Abs(ms), 6);
            bool failed = false;
            bool inWindow = error <= Window * 1000;
            NoteInput input = InputFor(chosen);
            // Both mouse buttons share one attempt per note, including a Miss.
            if (chosen <= lastShot || Played(chosen))
            {
                if (manual) arena.ThrowWeapon(ThrowGrade.Miss);
                return;
            }
            if (!manual && !empty && !releasing && input != NoteInput.Any)
            {
                bool left = button == Mouse.current?.leftButton;
                failed = (input == NoteInput.Left) != left;
            }
            if (failed) inWindow = false;
            if (input == NoteInput.Any && arena.Battle.Dual)
                input = button == Mouse.current?.rightButton ? NoteInput.Right : NoteInput.Left;
            lastShot = chosen;
            nextNote = chosen + 1;

            string grade;
            Color color;
            int damage;
            bool perfect = !failed && error <= PerfectWindow * 1000;
            if (perfect)
                (grade, color, damage) = ("PERFECT", Color.cyan, 15);
            else if (inWindow)
                (grade, color, damage) = ("GREAT", Color.green, 10);
            else
                (grade, color, damage) = ("MISS", new Color(1f, .32f, .42f), 3);

            combo = inWindow ? combo + 1 : 0;
            if (arena.Battle.Active) arena.Battle.ScoreTiming(inWindow, perfect);
            bool activate = arena.Battle.Active && inWindow && TryStartBoost(now, chosen);
            bool holdHead = !manual && !empty && !releasing && !activate &&
                arena.Battle.Ammo > 0 && IsHold(chosen);
            if (holdHead && inWindow)
            {
                heldButton = button;
                shotgunCharge = arena.Battle.Shotgun;
            }

            // A shotgun hold spends its shell only on a successful release.
            bool charging = holdHead && arena.Battle.Shotgun;
            if (!failed && !charging && (!releasing || (inWindow && arena.Battle.Ammo > 0 && Mouse.current != null)))
            {
                if (empty && !manual) dryFire.Play();
                if (manual || empty) arena.ThrowWeapon(perfect ? ThrowGrade.Perfect : inWindow ? ThrowGrade.Great : ThrowGrade.Miss);
                else if (releasing && shotgunCharge && arena.Battle.Shotgun)
                    arena.Fire(damage, color, perfect, freeShot: activate, charged: true, great: !perfect);
                else if (activate) arena.Fire(15, Color.cyan, true, freeShot: true);
                else arena.Fire(damage, color, perfect, input: input, great: inWindow && !perfect);
            }
            if (arena.Battle.Active) hud.Record(grade, combo);
            tapUntil = SongTime - delay + .32;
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

            timing = $"{grade}   {ms:+0;-0;0} ms";
        }

        void DrawDebugTiming(double now)
        {
            if (timing == null || now >= tapUntil) return;
            timingStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            timingStyle.normal.textColor = timingColor;
            RhythmLane.Result(new Rect(12, 139, 365, 35), deviation, timingColor);
            GUI.Label(new Rect(12, 139, 365, 23), timing, timingStyle);
        }

        void OnGUI()
        {
            if (deckOpen) { DrawDeck(); return; }
            if (paused) { DrawPause(); return; }
            if (launchArena != null)
            {
                if (Event.current.type == EventType.Repaint) deckView?.DrawInterior();
                int picked = hud.Cards(arena.Battle.Build, nextTrack);
                if (picked >= 0) Choose(picked);
                return;
            }
            if (calibrating)
            {
                HandleCalibration(calibration.Draw());
                return;
            }
            if (Event.current.type != EventType.Repaint) return;
            double now = SongTime - delay;
            if (battleResult.HasValue)
            {
                hud.Results(battleResult.Value, finalHealth, finalKills, finalDamage, arena.Battle.Build, bossResult,
                    activeTape?.Caption ?? (cmh ? "CMH   /   128 BPM" : track ? "80.mp3" : "МЕТРОНОМ"));
                return;
            }
            double boostLeft = arena.Battle.Active
                ? Math.Clamp(boostUntil - now, 0, BoostDuration) : 0;
            if (arena.Battle.Active)
            {
                hud.Draw(arena, view, player, endTime - now, debug, combo, boostLeft);
                double lead = runPosition - SongTime;
                if (track && lead > .36 && arena.Battle.Build.Owned.Count > 0)
                    hud.Ready(arena.Battle.Build.Owned.Count, lead);
            }
            else if (playing && !listening) hud.DrawCombo(debug ? 180 : 46, combo);
            if (playing && !track && !arena.Battle.Active)
            {
                float width = Mathf.Min(Screen.width - 12, 440);
                float y = usingReticle && aimPoint.y > Screen.height - 155 ? 46 : Screen.height - 36;
                GUI.Box(new Rect((Screen.width - width) / 2, y, width, 27),
                    trialReport ?? $"Sync {delay * 1000:+0;-0;0} ms     Taps {trialCount}/16     F4 Calibrate     F9 CMH");
            }
            bool nearHint = usingReticle && aimPoint.x < 560 && aimPoint.y < 215;
            if (!nearHint && AudioSettings.dspTime < noticeUntil)
                GUI.Box(new Rect(12, arena.Battle.Active ? Screen.height - 42 : 12, 345, 26), notice);
            else if (!arena.Battle.Active && !nearHint && !debug && (!track || !playing))
                GUI.Box(new Rect(12, 12, 370, 26), $"{status}   /   F4 Sync   /   F6 Info   /   F7 Length");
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
                    Vector2 worldAim = view.ScreenToWorldPoint(new Vector3(aimPoint.x, Screen.height - aimPoint.y, 0));
                    RhythmLane.DrawReticle(this, now, aimPoint, compactLane, boostLeft,
                        onEnemy: arena.Battle.IsEnemyAt(worldAim));
                }
                Vector3 head = view.WorldToScreenPoint(player.position + Vector3.up * 1.42f);
                if (head.z > 0)
                    RhythmLane.DrawOverhead(this, now, new Vector2(head.x, Screen.height - head.y),
                        compactLane, usingReticle, aimPoint, boostLeft, arena.OverheadHP);
                hidePanel = usingReticle && aimPoint.x < 550 && aimPoint.y < 320;
            }
            if (!debug || hidePanel || listening) return;
            DrawDebugTiming(now);
            double elapsed = now - BeatTime(0);
            int beat = (int)Math.Floor(elapsed / Period);
            GUI.Box(new Rect(12, 12, 365, 124), "");
            GUI.Label(new Rect(24, 17, 350, 22),
                $"{(activeTape?.ShortName ?? (cmh ? "CMH" : track ? "80.mp3" : "Metronome"))}   {Bpm:F3} BPM   {(playing ? Math.Max(0, beat + 1).ToString() : "End")}");
            GUI.Label(new Rect(24, 40, 350, 22), "F1: 120 BPM    " + status);
            if (track)
            {
                GUI.Label(new Rect(24, 62, 350, 22),
                    $"M: click {(overlay ? "ON" : "OFF")}    Left/Right: {GridOffset * 1000:F0} ms");
                GUI.Label(new Rect(24, 83, 350, 22), activeTape != null ? "ESC: pause / deck" : cmh ? "Shift+F9: full track" : "Up/Down: BPM +/- 0.01 (restart)");
            }
            GUI.Label(new Rect(24, 106, 325, 22), $"F4 Sync   F5 Reset   F3 Glow {(glowEnabled ? "ON" : "OFF")}");
        }

        void OnDestroy()
        {
            DisposeDeck();
            taps?.Dispose();
            if (original) Destroy(original);
            if (cmhClip) Destroy(cmhClip);
            if (click) Destroy(click);
            if (hitSound) Destroy(hitSound);
            if (dryFire && dryFire.clip) Destroy(dryFire.clip);
        }
    }
}
