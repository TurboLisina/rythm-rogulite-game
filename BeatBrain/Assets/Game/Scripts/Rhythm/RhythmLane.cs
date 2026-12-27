using System;
using UnityEngine;

namespace BeatBrain
{
    internal static class RhythmLane
    {
        static readonly Color Ink = new Color32(9, 8, 29, 240);
        static readonly Color Rail = new Color32(89, 73, 147, 255);
        static readonly Color Mint = new Color32(63, 249, 225, 255);
        static readonly Color Gold = new Color32(255, 202, 77, 255);
        static readonly Color Pink = new Color32(255, 68, 148, 255);

        public static void Draw(SongClock clock, double now, double duration, bool tapping)
        {
            Color previous = GUI.color;
            float width = Mathf.Min(Screen.width * .78f, Screen.height * 1.24f);
            float unit = width / 640f;
            float left = (Screen.width - width) / 2;
            float y = Screen.height * .88f;
            float target = left + 92 * unit;
            float spacing = 130 * unit;
            double phase = (now - clock.BeatTime(0)) / clock.Period;
            int current = (int)Math.Floor(phase);
            bool pulse = current >= 0 && now - clock.BeatTime(current) < .085;

            Bar(left, y - 25 * unit, width, 50 * unit, Ink);
            for (int side = -1; side <= 1; side += 2)
                Bar(left, y + side * 24 * unit, width, 2 * unit, Rail);
            Bar(left, y - unit, width, 2 * unit, Rail);

            // Recompute from the audio clock each frame, including after a restart.
            for (int i = Math.Max(0, current); i <= current + 5; i++)
            {
                double time = clock.BeatTime(i);
                if (clock.TryOffbeat(i, out double extra) && now - extra <= .09)
                {
                    float mid = target + (float)((extra - now) / clock.Period) * spacing;
                    if (mid <= left + width - 10 * unit)
                    {
                        bool hit = extra <= now;
                        pulse |= hit && now - extra < .085;
                        Bar(mid - 7 * unit, y - 9 * unit, 14 * unit, 18 * unit, hit ? Color.white : Gold);
                        Bar(mid - 3 * unit, y - 4 * unit, 6 * unit, 8 * unit, Ink);
                    }
                }
                if (time >= duration || now - time > .09) continue;
                float x = target + (float)((time - now) / clock.Period) * spacing;
                if (x > left + width - 14 * unit) continue;
                Color note = time <= now ? Color.white : Mint;
                Bar(x - 9 * unit, y - 12 * unit, 18 * unit, 24 * unit, note);
                Bar(x - 12 * unit, y - 9 * unit, 24 * unit, 18 * unit, note);
                Bar(x - 5 * unit, y - 5 * unit, 10 * unit, 10 * unit, Ink);
            }

            Color marker = pulse ? Color.white : Pink;
            for (int side = -1; side <= 1; side += 2)
            {
                Bar(target - 19 * unit, y + (side * 18 - 2) * unit, 38 * unit, 4 * unit, marker);
                Bar(target - 2 * unit, y + (side * 26 - 6) * unit, 4 * unit, 12 * unit, marker);
            }
            if (tapping)
                Bar(target - 23 * unit, y + 35 * unit, 46 * unit, 5 * unit, Mint);

            GUI.color = previous;
        }

        static void Bar(float x, float y, float width, float height, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        }
    }
}
