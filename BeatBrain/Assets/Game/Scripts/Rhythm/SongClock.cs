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
        const double Lead = 0.3;
        const double TickAhead = 0.12;
        readonly AudioSource[] ticks = new AudioSource[2];
        Camera view;
        Transform player;
        AudioSource feedback;
        AudioClip hitSound;
        AudioSource song;

        internal void Bind(Camera camera, Transform hero)
        {
            view = camera;
            player = hero;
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
        string timing;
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

        void OnDisable() => taps?.Disable();

        void OnTap(InputAction.CallbackContext context)
        {
            if (!playing || !context.ReadValueAsButton()) return;
            // Convert the input event timestamp to the scheduled song timeline.
            double age = Math.Max(0, Time.realtimeSinceStartupAsDouble - context.time);
            double pressed = SongTime - age;
            if (pressed < -Lead || (track && pressed >= song.clip.length)) return;
            ShowTiming(pressed);
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.f3Key.wasPressedThisFrame)
                {
                    glowEnabled = !glowEnabled;
                    glowStart = double.NegativeInfinity;
                    PlayerPrefs.SetInt(GlowKey, glowEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                }
                if (k.f1Key.wasPressedThisFrame) Restart(false);
                if (k.f2Key.wasPressedThisFrame) Restart(true);
                if (track && k.mKey.wasPressedThisFrame) overlay = !overlay;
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
            if (track && now >= song.clip.length)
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

        void ShowTiming(double now)
        {
            tapUntil = now + .09;
            int index = Math.Max(0, (int)Math.Round((now - BeatTime(0)) / Period));
            if (track && BeatTime(index) >= song.clip.length && index > 0) index--;

            double nearest = BeatTime(index);
            int current = (int)Math.Floor((now - BeatTime(0)) / Period);
            if (TryOffbeat(current, out double extra) && Math.Abs(now - extra) < Math.Abs(now - nearest))
                nearest = extra;
            double ms = (now - nearest) * 1000;
            double error = Math.Round(Math.Abs(ms), 6);
            string grade;
            if (error <= 40) (grade, timingColor) = ("PERFECT", Color.cyan);
            else if (error <= 80) (grade, timingColor) = ("GREAT", Color.green);
            else if (error <= 120) (grade, timingColor) = ("GOOD", Color.yellow);
            else (grade, timingColor) = ("MISS", new Color(1f, .32f, .42f));

            if (grade == "PERFECT")
            {
                feedback.pitch = 1.2f;
                feedback.PlayOneShot(hitSound);
            }

            double dsp = AudioSettings.dspTime;
            if (glowEnabled && grade == "PERFECT" && dsp - glowStart >= 1.0)
                glowStart = dsp;

            string direction = Math.Abs(ms) < .5 ? "" : ms < 0 ? "EARLY" : "LATE";
            timing = $"{grade}   {direction}   {ms:+0;-0;0} ms";
        }

        void DrawTiming(double now, Rect lane)
        {
            if (timing == null || now >= tapUntil + .65) return;
            timingStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            timingStyle.fontSize = Mathf.Clamp((int)(lane.width / 16), 12, 21);
            timingStyle.normal.textColor = timingColor;
            float height = timingStyle.fontSize * 2;
            float width = Mathf.Min(Screen.width, Mathf.Max(lane.width, timingStyle.CalcSize(new GUIContent(timing)).x + 12));
            float left = Mathf.Clamp(lane.center.x - width / 2, 0, Screen.width - width);
            var rect = new Rect(left, lane.y - height - 6, width, height);
            GUI.color = new Color(0, 0, 0, .94f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(rect, timing, timingStyle);
        }

        void OnGUI()
        {
            double now = SongTime;
            bool hidePanel = false;
            if (playing && player && view && Event.current.type == EventType.Repaint)
            {
                Vector3 p = view.WorldToScreenPoint(player.position + Vector3.up * 1.28f);
                float w = Mathf.Min(Screen.width - 16f, Mathf.Clamp(Screen.height * .23f, 160, 320));
                float x = Mathf.Clamp(p.x, w / 2 + 8, Screen.width - w / 2 - 8);
                float y = Mathf.Clamp(Screen.height - p.y, w * .10f + 54, Screen.height - w * .10f - 4);
                var lane = new Rect(x - w / 2, y - w * .10f, w, w * .20f);
                double age = AudioSettings.dspTime - glowStart;
                if (glowEnabled && age >= 0 && age < .60)
                {
                    float intensity = age < .16
                        ? Mathf.SmoothStep(0, 1, (float)(age / .16))
                        : Mathf.SmoothStep(1, 0, (float)((age - .16) / .44));
                    RhythmLane.DrawEdges(intensity, new Color32(92, 207, 190, 255));
                }
                RhythmLane.Draw(this, now, track ? song.clip.length : double.PositiveInfinity, lane);
                DrawTiming(now, lane);
                hidePanel = lane.x < 385 && lane.y < 170;
            }
            if (hidePanel) return;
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
            GUI.Label(new Rect(24, 106, 325, 22), $"F3: Glow {(glowEnabled ? "ON" : "OFF")}");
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
