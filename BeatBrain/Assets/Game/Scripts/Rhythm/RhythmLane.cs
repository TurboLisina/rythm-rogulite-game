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

        // The returned rectangle anchors feedback outside the largest approach ring.
        public static Rect DrawReticle(SongClock clock, double now, Vector2 center)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 1080f, .72f, 1.6f);
            float target = 24 * scale;
            float speed = 76 * scale;
            const double preview = 1.05;
            float reach = target + speed * (float)preview;

            void Ring(float radius, float stroke, Color tint)
            {
                // Unity draws the stroke inward; align its midpoint with the beat.
                float outer = radius + stroke * .5f;
                Pill(new Rect(center.x - outer, center.y - outer, 2 * outer, 2 * outer), tint, stroke);
            }

            Ring(target, 5 * scale, Ink);
            int first = Math.Max(0, (int)Math.Floor((now - SongClock.Window - clock.BeatTime(0)) * 2 / clock.Period));
            int visible = 0;
            for (int slot = first; visible < 3; slot++)
            {
                // Even when the clip has ended, stop scanning at the preview horizon.
                if (clock.BeatTime(slot / 2) > now + preview) break;
                if (clock.Played(slot) || !clock.Note(slot, out double time)) continue;
                double left = time - now;
                if (left > preview) break;
                if (left < -SongClock.Window - 1e-9) continue;

                float radius = target + (float)left * speed;
                Color note = (slot & 1) == 0 ? Lime : Orange;
                float fade = Mathf.Clamp01((float)(preview - left) / .16f);
                note.a = fade * (visible == 0 ? 1f : visible == 1 ? .57f : .32f);
                float stroke = (visible == 0 ? 5 : 3) * scale;
                Ring(radius, stroke + 2, new Color(0, 0, 0, .66f * note.a));
                Ring(radius, stroke, note);
                visible++;
            }

            Ring(target, Mathf.Max(1.5f, 2 * scale), Color.white);
            float dot = Mathf.Max(1.6f, 2 * scale);
            Pill(new Rect(center.x - dot - 1, center.y - dot - 1, 2 * dot + 2, 2 * dot + 2), Ink, 0);
            Pill(new Rect(center.x - dot, center.y - dot, 2 * dot, 2 * dot), Color.white, 0);
            GUI.color = previous;

            float w = Mathf.Min(Screen.width - 8, Mathf.Clamp(218 * scale, 178, 300));
            float x = Mathf.Clamp(center.x - w / 2, 4, Screen.width - w - 4);
            float y = center.y + reach + 6;
            if (y + 35 > Screen.height - 4) y = center.y - reach - 41;
            return new Rect(x, Mathf.Max(4, y), w, 35);
        }

        public static void Draw(SongClock clock, double now, Rect lane)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float w = lane.width;
            float d = w * .096f;
            float target = lane.x + w * .18f;
            float y = lane.center.y;
            // Keep the scroll speed constant through transitions to double time.
            float speed = w * Mathf.Max(.49f, .29f / (float)clock.Period);
            Pill(lane, Ink, 0);
            Pill(lane, new Color32(92, 102, 132, 255), 1.5f);
            Pill(new Rect(target, y - 1, w * .72f, 2), new Color32(48, 56, 76, 255), 0);
            Pill(Circle(target, d + 6), new Color32(40, 47, 66, 255), 0);

            int start = Math.Max(0, (int)Math.Floor((now - SongClock.Window - clock.BeatTime(0)) * 2 / clock.Period));
            for (int slot = start; slot < start + 14; slot++)
            {
                if (clock.Played(slot) || !clock.Note(slot, out double time)) continue;
                double remaining = time - now;
                if (remaining < -SongClock.Window - 1e-9) continue;
                float x = target + (float)remaining * speed;
                if (x > lane.xMax - d * .7f) break;
                bool extra = (slot & 1) != 0;
                Pill(Circle(x, d), extra ? Orange : Lime, 0);
                if (extra) Pill(Circle(x, d * .40f), Ink, 0);
            }
            Pill(Circle(target, d + 4), Color.white, 2);
            GUI.color = previous;

            Rect Circle(float x, float size) => new Rect(x - size / 2, y - size / 2, size, size);
        }

        public static void ComboBadge(Rect badge) => Pill(badge, Ink, 0);

        public static void Result(Rect area, float ms, Color color, bool skipped)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float center = area.center.x;
            float half = area.width * .37f;
            float y = area.yMax - 8;
            Pill(area, Ink, 0);
            Pill(new Rect(center - half, y, 2 * half, 3), new Color32(91, 94, 116, 255), 0);
            float windowMs = (float)(SongClock.Window * 1000);
            float perfect = half * 40f / windowMs;
            Pill(new Rect(center - perfect, y, 2 * perfect, 3), Rail, 0);
            if (skipped)
            {
                GUI.color = previous;
                return;
            }
            float marker = center + half * Mathf.Clamp(ms / windowMs, -1, 1);
            Pill(new Rect(marker - 2, y - 3, 4, 9), color, 0);
            GUI.color = previous;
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
