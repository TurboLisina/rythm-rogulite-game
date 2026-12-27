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

        public static void DrawEdges(float flash, Color color)
        {
            if (flash <= 0) return;
            Color previous = GUI.color;
            float depth = Mathf.Min(Screen.width, Screen.height) * .022f;
            const int bands = 24;
            for (int i = 0; i < bands; i++)
            {
                float t = 1f - (float)i / bands;
                color.a = .16f * flash * t * t;
                float inset = Mathf.Round(depth * i / bands);
                float size = Mathf.Round(depth * (i + 1) / bands) - inset;
                if (size <= 0) continue;
                float w = Screen.width - inset * 2;
                float h = Screen.height - inset * 2;
                Bar(inset, inset, w, size, color);
                Bar(inset, Screen.height - inset - size, w, size, color);
                Bar(inset, inset + size, size, h - 2 * size, color);
                Bar(Screen.width - inset - size, inset + size, size, h - 2 * size, color);
            }
            GUI.color = previous;
        }

        public static void Draw(SongClock clock, double now, double duration, Rect lane)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float diameter = lane.height * .64f;
            float target = lane.x + lane.width * .19f;
            float spacing = lane.width * .31f;
            float y = lane.center.y;
            int current = (int)Math.Floor((now - clock.BeatTime(0)) / clock.Period);

            Pill(lane, Ink, 0);
            Pill(lane, Rail, 1.5f);
            for (int i = Math.Max(0, current); i <= current + 3; i++)
            {
                double time = clock.BeatTime(i);
                if (time >= duration) break;
                DrawNote(time, Lime);
                if (clock.TryOffbeat(i, out double extra)) DrawNote(extra, Orange);
            }

            // At zero offset the note and the white ring share the same bounds.
            Pill(new Rect(target - diameter / 2, y - diameter / 2, diameter, diameter),
                Color.white, Mathf.Max(2, diameter * .12f));
            GUI.color = previous;

            void DrawNote(double time, Color color)
            {
                float x = target + (float)((time - now) / clock.Period) * spacing;
                if (x + diameter / 2 > lane.xMax - 3 || x - diameter / 2 < lane.x + 3) return;
                if (time < now) color.a = Mathf.Clamp01(1 - (float)(now - time) / .12f);
                Pill(new Rect(x - diameter / 2, y - diameter / 2, diameter, diameter), color, 0);
            }
        }

        static void Pill(Rect rect, Color color, float border)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill,
                true, 0, color, border, rect.height / 2);
        }

        static void Bar(float x, float y, float width, float height, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        }
    }
}
