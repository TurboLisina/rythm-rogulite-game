using System;
using UnityEngine;

namespace BeatBrain
{
    internal static class RhythmLane
    {
        static readonly Color Ink = new Color32(3, 5, 9, 255);
        static readonly Color Rail = new Color32(200, 220, 244, 255);
        static readonly Color Lime = new Color32(202, 255, 38, 255);
        static readonly Color Orange = new Color32(255, 136, 35, 255);
        static readonly Color Target = new Color32(92, 207, 255, 255);

        public static void Draw(SongClock clock, double now, double duration, Rect lane, float flash, Color result)
        {
            Color previous = GUI.color;
            float width = lane.width;
            float unit = width / 500f;
            float left = lane.x;
            float y = lane.center.y;
            float target = left + 76 * unit;
            float spacing = 112 * unit;
            double phase = (now - clock.BeatTime(0)) / clock.Period;
            int current = (int)Math.Floor(phase);
            bool pulse = current >= 0 && now - clock.BeatTime(current) < .085;

            Bar(left - 2, lane.y - 2, width + 4, lane.height + 4, Color.black);
            Bar(left, y - 25 * unit, width, 50 * unit, Ink);
            for (int side = -1; side <= 1; side += 2)
                Bar(left, y + side * 24 * unit, width, 2 * unit, Rail);
            Bar(left, y - unit, width, 2 * unit, Color.gray);
            if (flash > 0)
                Bar(left, lane.y, width, lane.height, new Color(result.r, result.g, result.b, flash * .5f));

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
                        Bar(mid - 7 * unit, y - 9 * unit, 14 * unit, 18 * unit, hit ? Color.white : Orange);
                        Bar(mid - 3 * unit, y - 4 * unit, 6 * unit, 8 * unit, Ink);
                    }
                }
                if (time >= duration || now - time > .09) continue;
                float x = target + (float)((time - now) / clock.Period) * spacing;
                if (x > left + width - 14 * unit) continue;
                Color note = time <= now ? Color.white : Lime;
                Bar(x - 9 * unit, y - 12 * unit, 18 * unit, 24 * unit, note);
                Bar(x - 12 * unit, y - 9 * unit, 24 * unit, 18 * unit, note);
                Bar(x - 5 * unit, y - 5 * unit, 10 * unit, 10 * unit, Ink);
            }

            Color marker = flash > 0 ? result : pulse ? Color.white : Target;
            for (int side = -1; side <= 1; side += 2)
            {
                Bar(target - 19 * unit, y + (side * 18 - 2) * unit, 38 * unit, 4 * unit, marker);
                Bar(target - 2 * unit, y + (side * 26 - 6) * unit, 4 * unit, 12 * unit, marker);
            }
            if (flash > 0)
            {
                float radius = (20 + 20 * (1 - flash)) * unit;
                result.a = flash;
                for (int side = -1; side <= 1; side += 2)
                    Bar(target + side * radius - 2, y - radius, 4, 2 * radius, result);
            }

            GUI.color = previous;
        }

        static void Bar(float x, float y, float width, float height, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        }
    }
}
