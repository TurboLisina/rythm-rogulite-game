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
        AudioSource song;
        AudioClip click;
        double start;
        double offset = .050;
        double trackBpm = 80;
        int next;
        bool playing, track, overlay;
        double tapUntil;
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
            song.Stop();
            foreach (var tick in ticks) tick.Stop();
            track = useTrack;
            start = AudioSettings.dspTime + Lead;
            tapUntil = 0;
            next = 0;
            playing = true;
            if (track) song.PlayScheduled(start);
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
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
                        trackBpm = Math.Clamp(Math.Round(trackBpm + change * .01, 2), 60, 160);
                        Restart(true);
                    }
                }
            }
            if (!playing) return;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                tapUntil = AudioSettings.dspTime + .09;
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
        }

        void OnGUI()
        {
            double now = SongTime;
            if (playing && Event.current.type == EventType.Repaint)
                RhythmLane.Draw(this, now, track ? song.clip.length : double.PositiveInfinity,
                    AudioSettings.dspTime < tapUntil);
            double elapsed = now - BeatTime(0);
            int beat = (int)Math.Floor(elapsed / Period);
            GUI.Box(new Rect(12, 12, 365, 101), "");
            GUI.Label(new Rect(24, 17, 350, 22),
                $"{(track ? "80.mp3" : "Metronome")}   {Bpm:F2} BPM   {(playing ? Math.Max(0, beat + 1).ToString() : "End")}");
            GUI.Label(new Rect(24, 40, 350, 22), "F1: 120 BPM    " + status);
            if (track)
            {
                GUI.Label(new Rect(24, 62, 350, 22),
                    $"M: click {(overlay ? "ON" : "OFF")}    Left/Right: {offset * 1000:F0} ms");
                GUI.Label(new Rect(24, 83, 350, 22), "Up/Down: BPM +/- 0.01 (restart)");
            }
            if (playing && beat >= 0 && elapsed - beat * Period < .09)
            {
                GUI.color = Color.cyan;
                GUI.DrawTexture(new Rect(12, 12, 5, 101), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        void OnDestroy()
        {
            if (song && song.clip) Destroy(song.clip);
            if (click) Destroy(click);
        }
    }
}
