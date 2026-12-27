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
        readonly double[] samplesMs = new double[12];
        int sampleCount, lastSample;
        int nextNote, combo;
        bool skipped;
        PrototypeArena arena;
        float deviation;
        double noticeUntil;
        string notice;
        const double TickAhead = 0.12;
        readonly AudioSource[] ticks = new AudioSource[2];
        Camera view;
        Transform player;
        AudioSource feedback;
        AudioClip hitSound;
        AudioSource song;

        internal void Bind(Camera camera, Transform hero, PrototypeArena world)
        {
            view = camera;
            player = hero;
            arena = world;
        }

        AudioClip click;
        double start;
        double offset = .061;
        double trackBpm = 80.009;
        InputAction taps;
        int next, nextOffbeat;
        bool playing, track, overlay;
        double tapUntil;
        const string GlowKey = "BeatBrain.PerfectGlow";
        bool glowEnabled;
        double glowStart = double.NegativeInfinity;
        string timing, judgement;
        Color timingColor;
        GUIStyle timingStyle;
        string status = "Loading 80.mp3";

        public double Bpm => track ? trackBpm : 120;
        public double Period => 60.0 / Bpm;
        public double SongTime => AudioSettings.dspTime - start;
        public double BeatTime(int index) => (track ? offset : 0) + index * Period;

        AudioSource Source()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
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
            song.clip = DownloadHandlerAudioClip.GetContent(request);
            status = song.clip ? "F2: 80.mp3" : "Cannot decode 80.mp3";
        }

        void Restart(bool useTrack)
        {
            if (useTrack && !song.clip) return;
            calibrating = false;
            nextNote = combo = 0;
            skipped = false;
            arena.ResetCombat();
            feedback.Stop();
            song.Stop();
            foreach (var tick in ticks) tick.Stop();
            track = useTrack;
            start = AudioSettings.dspTime + Lead;
            tapUntil = double.NegativeInfinity;
            timing = null;
            next = nextOffbeat = 0;
            playing = true;
            if (track) song.PlayScheduled(start);
        }

        void OnEnable()
        {
            if (taps == null)
            {
                taps = new InputAction("Taps", InputActionType.PassThrough);
                taps.AddBinding("<Mouse>/leftButton");
                taps.AddBinding("<Mouse>/rightButton");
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
            if (!reticle || !playing || calibrating || !Application.isFocused || mouse == null)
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
            if (!playing || !context.ReadValueAsButton()) return;
            // Convert the input event timestamp to the scheduled song timeline.
            double age = Math.Max(0, Time.realtimeSinceStartupAsDouble - context.time);
            double pressed = SongTime - age;
            if (pressed < -Lead) return;
            if (calibrating)
            {
                int beat = (int)Math.Round(pressed / Period);
                if (beat < 2 || beat <= lastSample) return;
                lastSample = beat;
                samplesMs[sampleCount++] = (pressed - BeatTime(beat)) * 1000;
                if (sampleCount == samplesMs.Length)
                {
                    Array.Sort(samplesMs);
                    if (samplesMs[9] - samplesMs[2] <= 110)
                        SetDelay((int)Math.Round((samplesMs[5] + samplesMs[6]) / 2));
                    else Notify("Unsteady taps  /  F4 to retry");
                    Restart(false);
                }
                return;
            }
            ShowTiming(pressed - delay);
        }

        void Notify(string message)
        {
            notice = message;
            noticeUntil = AudioSettings.dspTime + 4;
        }

        void SetDelay(int ms)
        {
            ms = Math.Clamp(ms, -200, 200);
            delay = ms / 1000.0;
            PlayerPrefs.SetInt(DelayKey, ms);
            PlayerPrefs.Save();
            Notify($"Sync  {ms:+0;-0;0} ms");
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.f4Key.wasPressedThisFrame)
                {
                    Restart(false);
                    calibrating = true;
                    sampleCount = 0;
                    lastSample = -1;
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
                if (track && k.mKey.wasPressedThisFrame)
                {
                    overlay = !overlay;
                    Notify(overlay ? "Click ON" : "Click OFF");
                }
                if (track)
                {
                    int shift = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                              - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                    offset = Math.Clamp(offset + shift * .005, -.2, .2);
                    int change = (k.upArrowKey.wasPressedThisFrame ? 1 : 0)
                               - (k.downArrowKey.wasPressedThisFrame ? 1 : 0);
                    if (change != 0)
                    {
                        trackBpm = Math.Clamp(Math.Round(trackBpm + change * .01, 3), 60, 160);
                        Restart(true);
                    }
                }
            }
            if (!playing) return;
            double now = SongTime;
            if (!calibrating) ExpireNotes(now - delay);
            if (track && now >= song.clip.length + Math.Max(0, delay) + Window + .32)
            {
                playing = false;
                return;
            }
            // Skip overdue ticks after a frame hitch instead of playing a burst.
            while (BeatTime(next) <= now + TickAhead)
            {
                double beat = BeatTime(next);
                if (beat > now && (!track || (overlay && beat < song.clip.length)))
                    ticks[next % ticks.Length].PlayScheduled(start + beat);
                next++;
            }
            while (track && BeatTime(nextOffbeat) + Period * .5 <= now + TickAhead)
            {
                if (overlay && TryOffbeat(nextOffbeat, out double extra) && extra > now)
                    ticks[(nextOffbeat + 1) % ticks.Length].PlayScheduled(start + extra);
                nextOffbeat++;
            }
        }

        // Add an offbeat during the last four beats of every 16-beat phrase in F2.
        internal bool TryOffbeat(int beat, out double time)
        {
            time = BeatTime(beat) + Period * .5;
            return track && beat >= 0 && beat % 16 >= 12 && time < song.clip.length;
        }

        // Even slots are beats, odd slots are the playable subdivisions.
        internal bool Note(int slot, out double time)
        {
            time = BeatTime(slot / 2);
            if (slot < 0) return false;
            if ((slot & 1) != 0) return TryOffbeat(slot / 2, out time);
            return !track || time < song.clip.length;
        }

        internal bool Played(int slot) => slot < nextNote;

        void ExpireNotes(double now)
        {
            while (BeatTime(nextNote / 2) <= now)
            {
                if (!Note(nextNote, out double time))
                {
                    nextNote++;
                    continue;
                }
                if (now - time <= Window + 1e-9) break;
                nextNote++;
                combo = Math.Max(0, combo - 1);
                skipped = true;
                timing = judgement = "MISS";
                timingColor = new Color(1f, .32f, .42f);
                tapUntil = now + .23;
            }
        }

        void ShowTiming(double now)
        {
            ExpireNotes(now);
            int center = Math.Max(0, (int)Math.Floor((now - BeatTime(0)) * 2 / Period));
            double nearest = double.PositiveInfinity;
            int chosen = -1;
            for (int slot = Math.Max(0, center - 2); slot <= center + 2; slot++)
            {
                if (!Note(slot, out double time)) continue;
                if (Math.Abs(now - time) >= Math.Abs(now - nearest)) continue;
                nearest = time;
                chosen = slot;
            }
            if (chosen < 0) return;
            double ms = (now - nearest) * 1000;
            double error = Math.Round(Math.Abs(ms), 6);
            if (error <= Window * 1000)
            {
                if (Played(chosen)) return;
                nextNote = chosen + 1;
            }
            tapUntil = SongTime - delay + .32;
            skipped = false;
            deviation = (float)ms;
            string grade;
            int damage;
            if (error <= PerfectWindow * 1000)
            {
                (grade, timingColor, damage) = ("PERFECT", Color.cyan, 15);
                combo++;
            }
            else if (error <= 80)
            {
                (grade, timingColor, damage) = ("GREAT", Color.green, 10);
                combo++;
            }
            else if (error <= Window * 1000)
                (grade, timingColor, damage) = ("GOOD", Color.yellow, 7);
            else
            {
                (grade, timingColor, damage) = ("MISS", new Color(1f, .32f, .42f), 3);
                combo = 0;
            }
            arena.Fire(damage, timingColor);

            if (grade == "PERFECT")
            {
                feedback.pitch = 1.2f;
                feedback.PlayOneShot(hitSound);
            }

            double dsp = AudioSettings.dspTime;
            if (glowEnabled && grade == "PERFECT" && dsp - glowStart >= 1.0)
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
                else RhythmLane.Result(area, deviation, timingColor, skipped);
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
            if (Event.current.type != EventType.Repaint) return;
            double now = SongTime - delay;
            if (calibrating)
            {
                GUI.Box(new Rect(Screen.width / 2f - 155, 24, 310, 52),
                    now + delay < 1 ? "Listen for two clicks" : $"Tap with the clicks   {sampleCount} / 12");
                return;
            }
            bool nearHint = usingReticle && aimPoint.x < 560 && aimPoint.y < 215;
            if (!nearHint && AudioSettings.dspTime < noticeUntil)
                GUI.Box(new Rect(12, 12, 205, 26), notice);
            else if (!nearHint && !debug && (!track || !playing))
                GUI.Box(new Rect(12, 12, 370, 26), $"{status}   /   F4 Sync   /   F6 Info   /   F7 View");
            bool hidePanel = false;
            if (playing && player && view)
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
                    if (!track && !debug && now < BeatTime(4) && timing == null)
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
            if (!debug || hidePanel) return;
            double elapsed = now - BeatTime(0);
            int beat = (int)Math.Floor(elapsed / Period);
            GUI.Box(new Rect(12, 12, 365, 124), "");
            GUI.Label(new Rect(24, 17, 350, 22),
                $"{(track ? "80.mp3" : "Metronome")}   {Bpm:F3} BPM   {(playing ? Math.Max(0, beat + 1).ToString() : "End")}");
            GUI.Label(new Rect(24, 40, 350, 22), "F1: 120 BPM    " + status);
            if (track)
            {
                GUI.Label(new Rect(24, 62, 350, 22),
                    $"M: click {(overlay ? "ON" : "OFF")}    Left/Right: {offset * 1000:F0} ms");
                GUI.Label(new Rect(24, 83, 350, 22), "Up/Down: BPM +/- 0.01 (restart)");
            }
            GUI.Label(new Rect(24, 106, 325, 22), $"F4 Sync   F5 Reset   F3 Glow {(glowEnabled ? "ON" : "OFF")}");
        }

        void OnDestroy()
        {
            taps?.Dispose();
            if (song && song.clip) Destroy(song.clip);
            if (click) Destroy(click);
            if (hitSound) Destroy(hitSound);
        }
    }
}
