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

        const float Speed = 320f;
        static double Preview(bool compact) => compact ? .24 : .36;
        static float Scale => Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 1080f, .72f, 1.6f);

        public static void DrawOverhead(SongClock clock, double now, Vector2 point, bool compact,
            bool aiming, Vector2 aim, Rect feedback)
        {
            float scale = Scale;
            float half = Mathf.Min(Screen.width / 2f, (17 + Speed * (float)Preview(compact)) * scale);
            float margin = 16 * scale;
            point.x = Mathf.Clamp(point.x, half, Screen.width - half);
            point.y = Mathf.Clamp(point.y, margin, Screen.height - margin);
            if (aiming)
            {
                var bounds = new Rect(point.x - half, point.y - margin, half * 2, margin * 2);
                var cursor = new Rect(aim.x - half, aim.y - margin, half * 2, margin * 2);
                if (bounds.Overlaps(cursor) || bounds.Overlaps(feedback))
                {
                    float above = Mathf.Min(cursor.yMin, feedback.yMin) - margin - 4;
                    point.y = above >= margin ? above : Mathf.Max(cursor.yMax, feedback.yMax) + margin + 4;
                }
            }
            DrawReticle(clock, now, point, compact, true);
        }

        public static Rect DrawReticle(SongClock clock, double now, Vector2 center, bool compact, bool overhead = false)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float scale = Scale;
            float radius = 12 * scale;
            if (!overhead)
            {
                DrawArc(center, radius, true);
                DrawArc(center, radius, false);
            }
            float target = 6 * scale;
            Chevron(center, -target, scale, Rail, true);
            Chevron(center, target, scale, Rail, true);
            Color dotColor = Color.white;

            // Both halves share one chart event. Shortening the lane keeps the same velocity.
            double preview = Preview(compact);
            int first = Math.Max(0, clock.SlotAt(now - SongClock.PerfectWindow));
            bool nearest = true;
            for (int slot = first; clock.SlotTime(slot) <= now + preview; slot++)
            {
                if (clock.Played(slot) || !clock.Note(slot, out double time)) continue;
                double left = time - now;
                if (left < -SongClock.PerfectWindow - 1e-9) continue;

                float distance = target + Speed * (float)Math.Max(0, left) * scale;
                Color note = NoteColor(clock, slot);
                note.a = Mathf.SmoothStep(0, 1, (float)((preview - left) / .04))
                    * (nearest ? 1f : .58f);
                if (nearest && left <= SongClock.PerfectWindow) dotColor = note;
                Chevron(center, -distance, scale, note);
                Chevron(center, distance, scale, note);
                nearest = false;
            }

            float dot = Mathf.Max(1.4f, (dotColor == Color.white ? 1.8f : 3f) * scale);
            Pill(new Rect(center.x - dot - 1, center.y - dot - 1, 2 * dot + 2, 2 * dot + 2), Ink, 0);
            Pill(new Rect(center.x - dot, center.y - dot, 2 * dot, 2 * dot), dotColor, 0);
            GUI.color = previous;

            float w = Mathf.Min(Screen.width - 8, Mathf.Clamp(200 * scale, 178, 300));
            float x = Mathf.Clamp(center.x - w / 2, 4, Screen.width - w - 4);
            float gap = radius + 10;
            float y = center.y + gap;
            if (y + 35 > Screen.height - 4) y = center.y - gap - 35;
            return new Rect(x, y, w, 35);
        }

        static void DrawArc(Vector2 center, float radius, bool top)
        {
            float outer = radius + 2;
            float height = radius * .28f + 2;
            float y = top ? -outer : outer - height;
            GUI.BeginGroup(new Rect(center.x - outer, center.y + y, outer * 2, height));
            Pill(new Rect(0, -y - outer, outer * 2, outer * 2), Ink, radius * .18f + 3);
            Pill(new Rect(2, -y - radius, radius * 2, radius * 2), Color.white, radius * .18f);
            GUI.EndGroup();
        }

        static void Chevron(Vector2 center, float offset, float scale, Color note, bool marker = false)
        {
            Vector2 tip = new Vector2(center.x + offset, center.y);
            Matrix4x4 saved = GUI.matrix;
            Color shadow = new Color(0, 0, 0, .85f * note.a);
            float angle = offset < 0 ? 135 : 45;
            for (int layer = 0; layer < 2; layer++)
            {
                float width = (layer == 0 ? 5.5f : marker ? 1.6f : 3.2f) * scale;
                var arm = new Rect(tip.x - width / 2, tip.y - width / 2, 8 * scale + width, width);
                for (int side = -1; side <= 1; side += 2)
                {
                    GUIUtility.RotateAroundPivot(side * angle, tip);
                    Pill(arm, layer == 0 ? shadow : note, 0);
                    GUI.matrix = saved;
                }
            }
        }

        static Color NoteColor(SongClock clock, int slot) => clock.Density(slot / 4) switch
        {
            -1 => new Color32(90, 197, 255, 255),
            2 => Orange,
            4 => new Color32(249, 146, 255, 255),
            _ => Lime
        };

        public static void ComboBadge(Rect badge) => Pill(badge, Ink, 0);

        public static void Result(Rect area, float ms, Color color)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float center = area.center.x;
            float half = area.width * .37f;
            float y = area.yMax - 8;
            Pill(area, Ink, 0);
            Pill(new Rect(center - half, y, 2 * half, 3), new Color32(91, 94, 116, 255), 0);
            float windowMs = (float)(SongClock.Window * 1000);
            float perfect = half * (float)(SongClock.PerfectWindow * 1000) / windowMs;
            Pill(new Rect(center - perfect, y, 2 * perfect, 3), Rail, 0);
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
