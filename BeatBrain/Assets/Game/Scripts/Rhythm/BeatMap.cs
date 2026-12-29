using System;
using System.IO;
using UnityEngine;

namespace BeatBrain
{
    internal enum SongPhase { None, Intro, Chorus, Verse, Break, Climax }

    // Recording timestamps are independent of BPM, note edits and input calibration.
    internal static class Track80
    {
        public const double ClimaxStart = 92;

        public static SongPhase PhaseAt(double seconds)
        {
            if (double.IsNaN(seconds)) return SongPhase.None;
            if (seconds < 25) return SongPhase.Intro;
            if (seconds < 47) return SongPhase.Chorus;
            if (seconds < 72) return SongPhase.Verse;
            if (seconds < ClimaxStart) return SongPhase.Break;
            return SongPhase.Climax;
        }
    }

    [Serializable]
    public sealed class BeatMap
    {
        public const int Slots = 4;
        public const double DefaultBpm = 80.009, DefaultOffset = .061;
        public int version = 1;
        // Low four bits are notes. Bit 4 marks both beats of a half-speed pair.
        public int[] beats;
        public static string FilePath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "80.beatmap.json"));
        public static double TimeAt(int slot) => DefaultOffset + slot * 60.0 / (Slots * DefaultBpm);
        public static int Count(float seconds) => Math.Max(1, (int)Math.Ceiling((seconds - DefaultOffset) * DefaultBpm / 60));

        public static BeatMap Load(float seconds)
        {
            int length = Count(seconds);
            if (!File.Exists(FilePath))
            {
                var blank = new BeatMap { beats = new int[length] };
                Array.Fill(blank.beats, 1);
                return blank;
            }
            var map = JsonUtility.FromJson<BeatMap>(File.ReadAllText(FilePath));
            if (map == null || map.version != 1 || map.beats == null || map.beats.Length != length ||
                Array.Exists(map.beats, b => b < 0 || b > 17))
                throw new InvalidDataException("Invalid 80.beatmap.json or different track length");
            return map;
        }

        public void Save()
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(this, true));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, FilePath + ".bak");
            else File.Move(temp, FilePath);
        }

        public bool Has(int slot) => slot >= 0 && slot / Slots < beats.Length &&
            (beats[slot / Slots] & (1 << (slot % Slots))) != 0;

        public int Rate(int beat)
        {
            if (beat < 0 || beat >= beats.Length) return 0;
            int mask = beats[beat];
            if (mask >= 16) return -1;
            if (mask == 0) return 0;
            if ((mask & (mask - 1)) == 0) return 1;
            return mask == 5 || mask == 10 ? 2 : 4;
        }

        public void ClearPair(int beat)
        {
            if (beats[beat] == 17 && beat + 1 < beats.Length && beats[beat + 1] == 16)
                beats[beat + 1] = 0;
            if (beats[beat] == 16 && beat > 0 && beats[beat - 1] == 17)
                beats[beat - 1] = 1;
            beats[beat] &= 15;
        }

        public void SetNote(int slot, bool on)
        {
            if (Has(slot) == on) return;
            int beat = slot / Slots, bit = 1 << (slot % Slots);
            ClearPair(beat);
            beats[beat] = on ? beats[beat] | bit : beats[beat] & ~bit;
        }

        public int[] Copy(int first, int last)
        {
            var result = new int[last - first + 1];
            Array.Copy(beats, first, result, 0, result.Length);
            // Cutting across a half-speed pair must not create a new pair on paste.
            if (result[0] == 16) result[0] = 0;
            if (result[result.Length - 1] == 17) result[result.Length - 1] = 1;
            return result;
        }

        public void Paste(int first, int[] phrase)
        {
            if (phrase.Length == 0 || first < 0 || first > beats.Length - phrase.Length)
                throw new ArgumentOutOfRangeException(nameof(first));
            ClearPair(first);
            ClearPair(first + phrase.Length - 1);
            Array.Copy(phrase, 0, beats, first, phrase.Length);
        }

        public void Paint(int first, int last, int mask)
        {
            if (mask == 17 && (last - first + 1) % 2 != 0)
                throw new ArgumentException("Для ×0,5 нужно чётное число долей.");
            ClearPair(first);
            ClearPair(last);
            for (int i = first; i <= last; i++)
                beats[i] = mask == 17 ? 17 - ((i - first) % 2) : mask;
        }
    }
}
