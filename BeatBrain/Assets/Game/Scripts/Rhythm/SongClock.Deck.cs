using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using Key = BeatBrain.DeckView.Key;

namespace BeatBrain
{
    public sealed partial class SongClock
    {
        sealed class Tape
        {
            public AudioClip Clip;
            public string Name;
            public double Bpm, Offset;
            public string ShortName => Name.Length <= 10 ? Name : Name.Substring(0, 10);
            public string Caption => $"{ShortName}  /  {Bpm:0.##} BPM";

            public BeatMap Grid()
            {
                int count = Math.Max(1, (int)Math.Ceiling((Clip.length - Offset) * Bpm / 60));
                var chart = new BeatMap { beats = new int[count] };
                Array.Fill(chart.beats, 1);
                return chart;
            }
        }

        // Auditioning never seeks or reuses the two sources scheduled by the rhythm engine.
        DeckView deckView;
        AudioSource audition;
        Tape demo, imported, selected, activeTape;
        bool deckOpen, loadingTape;
        float diveStart = -1, messageEnd;
        string top, bottom;
        int loadGeneration;
        Key hover, dismissed;
        const float DiveTime = 2.85f;

        void SetupDeck()
        {
            audition = Source();
            audition.loop = true;
            deckView = new DeckView();
            demo = new Tape { Name = "SIDE A", Bpm = 120, Clip = Resources.Load<AudioClip>("Deck/SideA") };
            if (!demo.Clip || !deckView.Ready)
            {
                Debug.LogWarning("BEAT//BRAiN: missing Resources/Deck assets. Starting practice.");
                Restart(false);
                return;
            }
            selected = demo;
            OpenDeck();
        }

        void OpenDeck()
        {
            if (selected == null) { Restart(false); return; }
            bool lost = battleResult == false;
            bool keepBuild = Continuing || (launchArena != null && arena.Battle.Build.Owned.Count > 0);
            StopRun();
            activeTape = null;
            track = cmh = false;
            arena.ResetCombat();
            arena.FreezeAfterBattle();
            if (keepBuild) battleResult = true;
            deckOpen = true;
            diveStart = -1;
            messageEnd = 0;
            audition.volume = musicLevel;
            audition.clip = selected.Clip;
            if (lost) DeckMessage("PLAYBACK", "ERROR");
            else if (keepBuild) DeckMessage("NEXT", "TAPE");
        }

        void CloseDeck()
        {
            if (!deckOpen) return;
            loadGeneration++;
            loadingTape = deckOpen = false;
            diveStart = -1;
            if (audition) audition.Stop();
        }

        void DisposeDeck()
        {
            if (imported != null && imported.Clip) Destroy(imported.Clip);
        }

        void DeckMessage(string first, string second, float duration = 1.65f)
        {
            top = first;
            bottom = second;
            messageEnd = Time.unscaledTime + duration;
        }

        void DeckVolume(float change)
        {
            musicLevel = Mathf.Clamp01(musicLevel + change);
            audition.volume = musicLevel;
            ApplyLevels();
            SaveSettings();
            DeckMessage("VOLUME", $"{Mathf.RoundToInt(musicLevel * 100)}%", .8f);
        }

        void SelectTape(Tape tape, bool play)
        {
            audition.Stop();
            selected = tape;
            audition.clip = tape.Clip;
            audition.timeSamples = 0;
            if (play) audition.Play();
            DeckMessage(tape.ShortName, $"{tape.Bpm:0.##} BPM");
        }

        void PlayAudition()
        {
            audition.UnPause();
            if (!audition.isPlaying) audition.Play();
        }

        void CycleTape()
        {
            Tape next = demo;
            if (selected == demo && imported != null) next = imported;
            else if ((selected == demo || selected == imported) && original)
                next = new Tape { Clip = original, Name = "80.MP3", Bpm = trackBpm };
            else if (selected.Clip != cmhClip && cmhClip && cmhClip.length >= 16)
                next = new Tape { Clip = cmhClip, Name = "CMH", Bpm = 128 };
            SelectTape(next, audition.isPlaying);
        }

        void LaunchTape()
        {
            diveStart = -1;
            audition.Stop();
            audition.volume = musicLevel;
            if (selected.Clip == original) Restart(true);
            else if (selected.Clip == cmhClip) StartCmh(true);
            else Offer(selected.Grid(), 0, int.MaxValue, 0, false, selected);
        }

        void UpdateDeck(Keyboard k)
        {
            float now = Time.unscaledTime;
            deckView.Animate(audition);
            if (loadingTape)
            {
                if (k != null && k.escapeKey.wasPressedThisFrame)
                {
                    loadingTape = false;
                    loadGeneration++;
                    DeckMessage("CANCEL", "READY");
                }
                return;
            }
            if (diveStart >= 0)
            {
                float elapsed = now - diveStart;
                audition.volume = musicLevel * Mathf.Clamp01(1 - elapsed / DiveTime);
                if (k != null && k.escapeKey.wasPressedThisFrame)
                {
                    audition.Stop();
                    audition.volume = musicLevel;
                    diveStart = -1;
                }
                else if (elapsed >= DiveTime) LaunchTape();
                return;
            }

            var mouse = Mouse.current;
            hover = mouse == null ? Key.None : DeckView.Hit(mouse.position.ReadValue(), Screen.width, Screen.height);
            Key action = mouse != null && mouse.leftButton.wasPressedThisFrame ? hover : Key.None;
            if (hover != dismissed) dismissed = Key.None;
            float scroll = mouse?.scroll.ReadValue().y ?? 0;
            if (scroll != 0) DeckVolume(Mathf.Sign(scroll) * .05f);
            if (k != null)
            {
                if (k.f10Key.wasPressedThisFrame) { Restart(false); ToggleCombat(); return; }
                if (k.f1Key.wasPressedThisFrame) { Restart(false); return; }
                if (k.f2Key.wasPressedThisFrame)
                {
                    if (original) Restart(true);
                    else DeckMessage("80.MP3", "NO FILE");
                    return;
                }
                if (k.f4Key.wasPressedThisFrame) { HandleCalibration(TapCalibration.Action.Retry); return; }
#if UNITY_EDITOR
                if (k.f8Key.wasPressedThisFrame)
                {
                    if (original) BeatMapWindow.Open();
                    else DeckMessage("80.MP3", "NO FILE");
                    return;
                }
#endif
                if (k.f9Key.wasPressedThisFrame)
                {
                    if (cmhClip && cmhClip.length >= 16) StartCmh(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed);
                    else DeckMessage("CMH", "NO FILE");
                    return;
                }
                if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) action = Key.Play;
                else if (k.spaceKey.wasPressedThisFrame) action = Key.Listen;
                else if (k.escapeKey.wasPressedThisFrame) action = Key.Stop;
                else if (k.leftArrowKey.wasPressedThisFrame) action = Key.Rewind;
                else if (k.rightArrowKey.wasPressedThisFrame) action = Key.Forward;
                int change = (k.upArrowKey.wasPressedThisFrame ? 1 : 0) - (k.downArrowKey.wasPressedThisFrame ? 1 : 0);
                if (change != 0)
                {
                    if (selected != imported) DeckVolume(change * .05f);
                    else
                    {
                        bool fine = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                        selected.Bpm = Math.Clamp(Math.Round(selected.Bpm + change * (fine ? .01 : 1), 2), 60, 200);
                        DeckMessage("TEMPO", $"{selected.Bpm:0.##} BPM");
                    }
                }
            }

            if (action == Key.None) return;
            dismissed = action;
            feedback.PlayOneShot(click, .45f);
            switch (action)
            {
                case Key.Play:
                    if (!audition.isPlaying) PlayAudition();
                    diveStart = now;
                    break;
                case Key.Stop:
                    audition.Stop();
                    audition.timeSamples = 0;
                    DeckMessage("STOP", "00:00", .75f);
                    break;
                case Key.Pause:
                case Key.Listen:
                    if (audition.isPlaying) audition.Pause();
                    else PlayAudition();
                    DeckMessage(audition.isPlaying ? "PLAY" : "PAUSE", DeckView.Stamp(audition.time), .8f);
                    break;
                case Key.Forward:
                case Key.Rewind:
                    int sign = action == Key.Forward ? 1 : -1;
                    audition.time = Mathf.Clamp(audition.time + sign * 5, 0, selected.Clip.length - .05f);
                    DeckMessage(sign > 0 ? "FWD +05" : "REW -05", DeckView.Stamp(audition.time), .8f);
                    break;
                case Key.Volume: DeckVolume(musicLevel >= .999f ? -1 : .1f); break;
                case Key.Screen: CycleTape(); break;
                case Key.Load:
                    string path = TapePicker.Open();
                    if (!string.IsNullOrEmpty(path)) StartCoroutine(ImportTape(path, ++loadGeneration));
                    break;
            }
        }

        IEnumerator ImportTape(string path, int generation)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".mp3" && ext != ".wav") { DeckMessage("BAD FILE", "MP3 / WAV"); yield break; }
            if (!File.Exists(path)) { DeckMessage("NO FILE", "MP3 / WAV"); yield break; }
            loadingTape = true;
            audition.Stop();
            var format = ext == ".wav" ? AudioType.WAV : AudioType.MPEG;
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, format);
            yield return request.SendWebRequest();
            if (generation != loadGeneration) yield break;
            AudioClip clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
            if (!clip || clip.length < 59.95f || clip.length > 600.05f)
            {
                DeckMessage(clip ? "LENGTH" : "BAD FILE", clip ? "1-10 MIN" : "MP3 / WAV", 3);
                if (clip) Destroy(clip);
                loadingTape = false;
                yield break;
            }

            // Work in small batches on the main thread. A cancelled read must not replace the previous tape.
            var detector = new TapeTempo(clip.frequency, clip.channels);
            var buffer = new float[8192 * clip.channels];
            int frames = Math.Min(clip.samples, clip.frequency * 60);
            for (int i = 0; i + 8192 <= frames; i += 8192)
            {
                if (generation != loadGeneration) { Destroy(clip); yield break; }
                if (!clip.GetData(buffer, i)) break;
                detector.Push(buffer);
                if ((i / 8192) % 12 == 11) yield return null;
            }
            if (generation != loadGeneration) { Destroy(clip); yield break; }
            var (bpm, shift) = detector.Estimate();
            var previous = imported;
            imported = new Tape { Clip = clip, Name = Path.GetFileNameWithoutExtension(path).ToUpperInvariant(),
                Bpm = bpm > 0 ? bpm : 120, Offset = shift };
            SelectTape(imported, true);
            if (previous != null) Destroy(previous.Clip);
            if (bpm == 0) DeckMessage("SET BPM", "UP / DOWN", 3);
            loadingTape = false;
        }

        void DrawDeck()
        {
            if (Event.current.type != EventType.Repaint) return;
            float now = Time.unscaledTime;
            string name = selected.Name;
            if (name.Length > 10)
            {
                string marquee = name + "   " + name;
                name = marquee.Substring((int)(now * 4) % (name.Length + 3), 10);
            }
            string line = audition.isPlaying ? DeckView.Stamp(audition.time) : $"{selected.Bpm:0.##} BPM";
            if (now < messageEnd) { name = top; line = bottom; }
            else if (hover != Key.None && hover != Key.Screen && hover != dismissed)
            {
                (name, line) = DeckView.Hint(hover, audition.isPlaying, musicLevel);
            }
            if (loadingTape) { name = "LOADING"; line = "ESC STOP"; }
            if (diveStart >= 0) { name = "LINKING"; line = $"SYNC {Mathf.Min(100, (int)((now - diveStart) * 90))}%"; }
            deckView.Draw(loadingTape || diveStart >= 0 ? Key.None : hover, name, line,
                diveStart < 0 ? 0 : now - diveStart);
        }
    }
}
