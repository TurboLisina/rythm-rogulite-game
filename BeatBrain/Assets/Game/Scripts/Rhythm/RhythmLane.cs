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

        internal static readonly Color BoostBlue = new Color32(45, 154, 255, 255);

        static readonly Color HoldColor = new Color32(194, 137, 255, 255);
        const float Speed = 320f;
        const float OverheadNoteScale = 1.11f;
        internal static double Preview(bool compact) => compact ? .24 : .36;
        // Avoid adding another arrow when both hits are already readable together.
        internal static double HintTime(double preview, double gap) =>
            preview - gap >= .16 ? 0 : Math.Max(0, gap + Math.Min(.24, preview - .06) - preview);

        static float Scale => Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 1080f, .72f, 1.6f);

        public static void DrawOverhead(SongClock clock, double now, Vector2 point, bool compact,
            bool aiming, Vector2 aim, double boostLeft, int hp)
        {
            float scale = Scale;
            float half = Mathf.Min(Screen.width / 2f, (45 + Speed * (float)Preview(compact)) * scale);
            float margin = 16 * scale;
            float extra = hp >= 0 ? 11 * scale : 0;
            point.x = Mathf.Clamp(point.x, half, Screen.width - half);
            point.y = Mathf.Clamp(point.y, margin, Screen.height - margin - extra);
            if (aiming)
            {
                var bounds = new Rect(point.x - half, point.y - margin, half * 2, margin * 2 + extra);
                var cursor = new Rect(aim.x - half, aim.y - margin, half * 2, margin * 2);
                if (bounds.Overlaps(cursor))
                {
                    float above = cursor.yMin - margin - extra - 4;
                    point.y = above >= margin ? above : cursor.yMax + margin + 4;
                }
            }
            Color previous = GUI.color;
            GUI.color = Color.white;
            float span = boostLeft > 0 ? Mathf.Min(half, (compact ? 53 : 68) * scale) : half;
            float rim = Mathf.Max(1f, 1.2f * scale);
            var panel = new Rect(point.x - span, point.y - margin, span * 2, margin * 2);
            Pill(panel, boostLeft > 0 ? BoostBlue : new Color32(194, 216, 248, 175), 0);
            Pill(new Rect(panel.x + rim, panel.y + rim, panel.width - 2 * rim, panel.height - 2 * rim),
                new Color32(4, 7, 16, 255), 0);
            if (hp >= 0)
            {
                float width = 84 * scale;
                float x = point.x - width * .5f;
                float y = panel.yMax + 3 * scale;
                Pill(new Rect(x - rim, y, width + 2 * rim, 8 * scale), Ink, 0);
                var track = new Rect(x, y + rim, width, 8 * scale - 2 * rim);
                Pill(track, new Color32(66, 39, 54, 255), 0);
                track.width *= Mathf.Clamp01(hp / 100f);
                if (hp > 0) Pill(track, hp < 25 ? new Color32(255, 73, 84, 255)
                    : new Color32(95, 247, 215, 255), 0);
            }
            GUI.color = previous;
            DrawReticle(clock, now, point, compact, boostLeft, true);
        }

        public static void DrawReticle(SongClock clock, double now, Vector2 center, bool compact, double boostLeft, bool overhead = false, bool onEnemy = false)
        {
            Color previous = GUI.color;
            GUI.color = Color.white;
            float scale = Scale;
            float radius = 12 * scale;
            bool boosted = boostLeft > 0;
            Color accent = boosted ? BoostBlue : onEnemy ? Color.black : Color.white;
            if (!overhead)
            {
                // Soften the background only under the cursor, leaving the incoming notes clear.
                Disc(center, radius * 1.28f, new Color32(2, 4, 10, 32));
                Disc(center, radius * 1.11f, new Color32(2, 4, 10, 55));
                Disc(center, radius, new Color32(2, 4, 10, 76));
                Color border = onEnemy && !boosted ? Color.white : Ink;
                DrawArc(center, radius, true, accent, border);
                DrawArc(center, radius, false, accent, border);
                if (onEnemy) DrawTargetTicks(center, scale);
            }
            if (boosted)
            {
                DrawCountdown(center, compact, overhead, boostLeft, clock.BoostDuration);
                GUI.color = previous;
                return;
            }
            float target = 6 * scale;
            float noteScale = overhead ? scale * OverheadNoteScale : scale;
            Color marker = Color.white;
            Chevron(center, -target, noteScale, marker, true);
            Chevron(center, target, noteScale, marker, true);
            Color dotColor = Color.white;

            // Position and visibility depend only on song time. Input changes opacity.
            double preview = Preview(compact);
            int first = Math.Max(0, clock.SlotAt(now - clock.Period - SongClock.Window));
            bool nearest = true;
            for (int slot = first; clock.SlotTime(slot) <= now + preview + clock.Period * .5; slot++)
            {
                if (clock.IsHold(slot - BeatMap.Slots) || !clock.Note(slot, out double time)) continue;
                bool hold = clock.IsHold(slot);
                double left = time - now;
                double endLeft = hold ? clock.SlotTime(slot + BeatMap.Slots) - now : left;
                if (endLeft < -SongClock.Window) continue;

                double extra = 0;
                if (!clock.DoubleOutline && !hold)
                {
                    for (int i = 1; i <= 2 && slot >= i; i++)
                    {
                        if (clock.FastNext(slot - i) != slot) continue;
                        extra = HintTime(preview, i * clock.Period / BeatMap.Slots);
                        break;
                    }
                }
                if (left > preview + extra) continue;
                float waiting = left <= preview ? 0 : (float)((left - preview) / extra);
                float size = noteScale * (1 - .28f * waiting);
                float distance = target + (Speed * (float)Math.Clamp(left, 0, preview) + 18 * waiting) * scale;
                float fadeIn = Mathf.SmoothStep(0, 1, (float)((preview + extra - left) / .04));
                float alpha = fadeIn * (nearest ? 1f : overhead ? .74f : .58f);
                bool spent = clock.Played(slot);
                NoteInput action = hold ? NoteInput.Any : clock.InputFor(slot);
                Color note = hold ? HoldColor : NoteColor(action);
                if (hold)
                {
                    bool holding = clock.ReleaseSlot == slot + BeatMap.Slots;
                    bool locked = !holding && (spent || left < -SongClock.Window);
                    // The far tip is visible from the first frame and reaches the target on release.
                    float reach = (Speed * (float)preview + 22) * scale;
                    float endDistance = target + reach * Mathf.Clamp01((float)(endLeft / (preview + clock.Period)));
                    Color tail = HoldColor;
                    tail.a = alpha * (locked ? .29f : 1f) * FadeOut(endLeft);
                    HoldRails(center, distance, endDistance, noteScale, tail);
                    Chevron(center, -endDistance, noteScale, tail);
                    Chevron(center, endDistance, noteScale, tail);
                    if (holding && Math.Abs(endLeft) <= SongClock.PerfectWindow) dotColor = Color.cyan;
                }
                if (left >= -SongClock.Window)
                {
                    note.a = alpha * (spent ? .29f : 1f) * FadeOut(left);
                    if (!spent && Math.Abs(left) <= SongClock.PerfectWindow) dotColor = note;
                    int next = clock.DoubleOutline ? clock.FastNext(slot) : -1;
                    if (next >= 0 && HintTime(preview, clock.SlotTime(next) - time) > 0)
                    {
                        Color outline = note;
                        outline.a *= .84f;
                        float outer = distance + 10 * noteScale;
                        if (action != NoteInput.Right) Chevron(center, -outer, size * .74f, outline);
                        if (action != NoteInput.Left) Chevron(center, outer, size * .74f, outline);
                    }
                    if (action != NoteInput.Right) Chevron(center, -distance, size, note);
                    if (action != NoteInput.Left) Chevron(center, distance, size, note);
                }
                if (endLeft >= -SongClock.PerfectWindow) nearest = false;
            }

            if (overhead)
            {
                float dot = Mathf.Max(1.4f, (dotColor == Color.white ? 1.8f : 3f) * scale);
                Disc(center, dot + 1, Ink);
                Disc(center, dot, dotColor);
            }
            else DrawAimDot(center, scale, dotColor);
            GUI.color = previous;
        }

        static float FadeOut(double left) => Mathf.SmoothStep(0, 1,
            (float)((left + SongClock.Window) / (SongClock.Window - SongClock.PerfectWindow)));

        static void HoldRails(Vector2 center, float inner, float outer, float scale, Color color)
        {
            float length = outer - inner;
            if (length < 1) return;
            Color shadow = new Color(0, 0, 0, .8f * color.a);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = center.x + (side < 0 ? -outer : inner);
                Pill(new Rect(x, center.y - 3 * scale, length, 6 * scale), shadow, 0);
                Pill(new Rect(x, center.y - 1.7f * scale, length, 3.4f * scale), color, 0);
            }
        }

        static void DrawCountdown(Vector2 center, bool compact, bool overhead, double left, double duration)
        {
            float scale = Scale;
            float gap = overhead ? 2 * scale : 17 * scale;
            float segment = (compact ? 12 : 17) * scale;
            float height = 5 * scale;
            // Each side shows the same remaining duration, including at the screen edges.
            Color fill = Color.Lerp(BoostBlue, new Color32(140, 221, 255, 255),
                Mathf.Clamp01(1f - (float)left));
            float remaining = 3f * (float)(left / duration);
            for (int i = 0; i < 3; i++)
            {
                float offset = gap + i * (segment + 3 * scale);
                float width = segment * Mathf.Clamp01(remaining - i);
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = center.x + side * offset;
                    float x = side < 0 ? edge - segment : edge;
                    float y = center.y - height / 2;
                    Pill(new Rect(x - 1, y - 1, segment + 2, height + 2), Ink, 0);
                    Pill(new Rect(x, y, segment, height), new Color32(24, 55, 96, 255), 0);
                    if (width > 0)
                        Pill(new Rect(side < 0 ? edge - width : edge, y, width, height), fill, 0);
                }
            }
            if (!overhead) DrawAimDot(center, scale, BoostBlue);
        }

        static void Disc(Vector2 center, float radius, Color tint)
        {
            Pill(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), tint, 0);
        }

        static void DrawAimDot(Vector2 center, float scale, Color tint)
        {
            bool colored = tint != Color.white;
            float radius = (colored ? 3.25f : 2.45f) * scale;
            Disc(center, radius + Mathf.Max(1.5f, 1.85f * scale), Ink);
            tint.a = 1f;
            Disc(center, radius, tint);
            if (colored) Disc(center, 1.35f * scale, Color.white);
        }

        static void DrawTargetTicks(Vector2 center, float scale)
        {
            // Keep the horizontal lane open, including during the blue countdown.
            Matrix4x4 saved = GUI.matrix;
            for (int angle = 45; angle < 360; angle += 90)
            {
                GUIUtility.RotateAroundPivot(angle, center);
                Pill(new Rect(center.x + 15 * scale, center.y - 2.6f * scale, 9 * scale, 5.2f * scale), Color.white, 0);
                Pill(new Rect(center.x + 16.3f * scale, center.y - 1.3f * scale, 6.4f * scale, 2.6f * scale), Color.black, 0);
                GUI.matrix = saved;
            }
        }

        static void DrawArc(Vector2 center, float radius, bool top, Color accent, Color border)
        {
            float outline = Mathf.Max(1.6f, radius * .17f);
            float stroke = radius * .26f;
            float outer = radius + outline;
            float height = outer - radius * .57f;
            float y = top ? -outer : outer - height;
            GUI.BeginGroup(new Rect(center.x - outer, center.y + y, outer * 2, height));
            Pill(new Rect(0, -y - outer, outer * 2, outer * 2), border, stroke + 2 * outline);
            Pill(new Rect(outline, -y - radius, radius * 2, radius * 2), accent, stroke);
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

        static Color NoteColor(NoteInput input) => input switch
        {
            NoteInput.Left => new Color32(64, 204, 255, 255),
            NoteInput.Right => Orange,
            _ => Lime
        };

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
