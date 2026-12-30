using UnityEngine;

namespace BeatBrain
{
    // All drawing and hit areas share the original 1672 × 941 art coordinates.
    internal sealed class DeckView
    {
        internal enum Key { None, Play, Pause, Stop, Forward, Rewind, Listen, Load, Volume, Screen }
        const float W = 1672, H = 941;
        static readonly Rect Full = new Rect(0, 0, W, H);
        static readonly Rect[] Areas =
        {
            default, new Rect(786, 358, 93, 76), new Rect(786, 584, 93, 88),
            new Rect(786, 434, 93, 71), new Rect(786, 277, 93, 81), new Rect(786, 505, 93, 79),
            new Rect(0, 325, 260, 438), new Rect(900, 432, 650, 394),
            new Rect(655, 590, 122, 128), new Rect(355, 597, 295, 119)
        };
        static readonly Vector2[] Lamps =
        {
            new Vector2(750,50), new Vector2(945,104), new Vector2(1366,90),
            new Vector2(332,105), new Vector2(1087,64), new Vector2(1223,25), new Vector2(1567,87)
        };
        static readonly Color Ink = new Color32(24,33,9,255);
        static readonly Color Lcd = new Color32(201,235,43,255);
        static readonly Color Ice = new Color32(96,247,255,255);
        static readonly Color Pink = new Color32(255,60,158,255);
        static readonly int[] Edges = { 1,3,5,9,15,27,43,78,138,246 };
        readonly Texture2D desk = Resources.Load<Texture2D>("Deck/Desk");
        readonly Texture2D interior = Resources.Load<Texture2D>("Deck/Interior");
        readonly float[] fft = new float[512], bands = new float[9];
        GUIStyle lcdText;
        float angle;
        internal bool Ready => desk && interior;

        static float Scale(int width, int height) => Mathf.Min(width / W, height / H);

        internal static Key Hit(Vector2 mouse, int width, int height)
        {
            float scale = Scale(width, height);
            if (scale <= 0) return Key.None;
            var p = new Vector2((mouse.x - width * .5f) / scale + W * .5f,
                (height * .5f - mouse.y) / scale + H * .5f);
            for (int i = 1; i < Areas.Length; i++)
            {
                var point = p;
                if (i == (int)Key.Load)
                {
                    Vector2 d = p - Areas[i].center;
                    point = Areas[i].center + new Vector2(.9962f * d.x + .0872f * d.y, -.0872f * d.x + .9962f * d.y);
                }
                if (Areas[i].Contains(point)) return (Key)i;
            }
            return Key.None;
        }

        internal static (string, string) Hint(Key key, bool playing, float volume) => key switch
        {
            Key.Play => ("PLAY", "ENTER"),
            Key.Pause or Key.Listen => (playing ? "PAUSE" : "LISTEN", "SPACE"),
            Key.Stop => ("STOP", "RESET"),
            Key.Forward => ("FORWARD", "+05 SEC"),
            Key.Rewind => ("REWIND", "-05 SEC"),
            Key.Load => ("LOAD", "MP3 / WAV"),
            Key.Volume => ("VOLUME", $"{Mathf.RoundToInt(volume * 100)}%"),
            _ => ("SIDE A", "READY")
        };

        internal static string Stamp(float time) => $"{(int)time / 60:00}:{(int)time % 60:00}";

        internal void Animate(AudioSource output)
        {
            bool running = output.isPlaying;
            if (running)
            {
                angle = (angle + Time.unscaledDeltaTime * 140) % 360;
                output.GetSpectrumData(fft, 0, FFTWindow.BlackmanHarris);
            }
            for (int i = 0; i < bands.Length; i++)
            {
                float peak = 0;
                for (int j = Edges[i]; running && j < Edges[i + 1]; j++) peak = Mathf.Max(peak, fft[j]);
                float value = Mathf.Clamp01(1 + Mathf.Log10(peak + .000001f) * .28f);
                bands[i] = Mathf.Lerp(bands[i], value, Time.unscaledDeltaTime * (value > bands[i] ? 35 : 11));
            }
        }

        static void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void City(float time)
        {
            for (int i = 1; i <= 146; i++)
            {
                float x = 225 + i * 313 % 1439;
                float y = (i * 193 + time * (65 + i * 71 % 225)) % 240 - 24;
                float length = 6 + i * 29 % 15;
                float edge = x < 475 ? 145 : x < 608 ? 0 : x > 1450 ? 80 : 173;
                if (y + length >= edge) continue;
                Fill(x, y, 2, length, new Color(.55f, .84f, 1, .32f));
                Fill(x - 1, y + length, 3, 3, new Color(.85f, .95f, 1, .72f));
            }
            for (int i = 0; i < Lamps.Length; i++)
            {
                var p = Lamps[i];
                float pulse = .5f + .5f * Mathf.Sin(time * 3 + 13 * i);
                Fill(p.x - 9, p.y - 7, 18, 14, new Color(.22f, .02f, .26f, pulse * .75f));
                Fill(p.x - 4, p.y - 4, 8, 8, new Color(1, .62f, .94f, 1 - pulse));
            }
        }

        void Reel(float x, float y, float size)
        {
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, new Vector2(x, y));
            float left = x - size * .5f, top = y - size * .5f;
            GUI.DrawTextureWithTexCoords(new Rect(left, top, size, size), desk,
                new Rect(left / W, 1 - (top + size) / H, size / W, size / H));
            GUI.matrix = saved;
        }

        void Display(string first, string second)
        {
            lcdText ??= new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold, padding = new RectOffset(), wordWrap = false,
                clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, richText = false
            };
            lcdText.normal.textColor = Ink;
            Fill(382, 620, 258, 80, Lcd);
            Fill(379, 661, 5, 39, Lcd);
            void Line(string line, int y, int width)
            {
                lcdText.fontSize = 32;
                float size = lcdText.CalcSize(new GUIContent(line)).x;
                if (size > width) lcdText.fontSize = Mathf.Max(15, (int)(32 * width / size));
                GUI.Label(new Rect(390, y, width, 39), line, lcdText);
            }
            Line(first, 618, 195);
            Line(second, 658, 155);
            Fill(590, 628, 38, 21, Ink);
            Fill(628, 634, 4, 9, Ink);
            Fill(593, 631, 32, 15, Lcd);
            for (int i = 0; i < 3; i++) Fill(595 + 10 * i, 633, 8, 11, Ink);
            for (int i = 0; i < 9; i++)
                for (int j = 0; j <= Mathf.RoundToInt(6 * bands[i]); j++)
                    Fill(549 + i * 9, 690 - 6 * j, 7, 4, Ink);
        }

        static void Highlight(Key hover, float time)
        {
            var saved = GUI.matrix;
            var r = Areas[(int)Key.Play];
            GUIUtility.RotateAroundPivot(-14, r.center);
            Fill(798, 370, 56, 49, new Color(1, .94f, .42f, .14f + .12f * Mathf.Sin(4 * time)));
            GUI.matrix = saved;
            if (hover == Key.None) return;
            r = Areas[(int)hover];
            if (hover == Key.Load) GUIUtility.RotateAroundPivot(5, r.center);
            else if (hover <= Key.Rewind)
            {
                GUIUtility.RotateAroundPivot(-14, r.center);
                r = new Rect(r.center.x - 30, r.center.y - 26, 60, 52);
            }
            float radius = hover == Key.Listen || hover == Key.Volume ? 85 : 12;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                new Color(1, 1, .5f, .15f), 0, radius);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                new Color(1, 1, .6f, .88f), 4, radius);
            GUI.matrix = saved;
        }

        static void Tunnel(float time)
        {
            float fade = Mathf.Clamp01((time - 1.52f) * 5);
            Fill(0, 0, W, H, new Color(.045f, .024f, .115f, fade));
            var saved = GUI.matrix;
            Vector2 center = Full.center;
            for (int i = 0; i < 18; i++)
            {
                GUI.matrix = saved;
                GUIUtility.RotateAroundPivot(i * 20 + time * 90, center);
                for (int j = 0; j < 11; j++)
                {
                    float z = (j / 11f + time * .9f + i * .317f) % 1;
                    float r = 28 / (1.025f - z);
                    Color color = i % 7 == 0 ? Lcd : i % 2 == 0 ? Ice : Pink;
                    color.a = z * fade;
                    Fill(center.x + r, center.y, r * .34f, Mathf.Max(2, r * .012f), color);
                }
            }
            GUI.matrix = saved;
        }

        internal void DrawInterior()
        {
            if (!interior) return;
            var previous = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), interior, ScaleMode.ScaleToFit);
            GUI.color = previous;
        }

        internal void Draw(Key hover, string first, string second, float dive)
        {
            if (Screen.width == 0 || Screen.height == 0) return;
            var saved = GUI.matrix;
            var previous = GUI.color;
            float scale = Scale(Screen.width, Screen.height);
            float time = Time.unscaledTime;
            var viewport = new Rect((Screen.width - W * scale) / 2, (Screen.height - H * scale) / 2, W * scale, H * scale);
            Fill(0, 0, Screen.width, Screen.height, Color.black);
            GUI.BeginGroup(viewport);
            var local = GUI.matrix;
            if (dive < 1.75f)
            {
                float f = Mathf.Clamp01((dive - .5f) / 1.29f);
                float zoom = 1 + 38 * f * f * f * f;
                Vector2 focus = Vector2.Lerp(Full.center, new Vector2(551,497), Mathf.SmoothStep(0, 1, f));
                GUI.matrix = local * Matrix4x4.TRS((Full.center - focus * zoom) * scale, Quaternion.identity,
                    new Vector3(scale * zoom, scale * zoom, 1));
                GUI.DrawTexture(Full, desk);
                City(time);
                Reel(1092,596,74);
                Reel(1369,618,74);
                Reel(551,497,57);
                Display(first, second);
                Highlight(hover, time);
            }
            GUI.matrix = local * Matrix4x4.Scale(new Vector3(scale,scale,1));
            if (dive > 1.52f) Tunnel(dive);
            if (dive > 2.25f)
            {
                float f = Mathf.SmoothStep(0, 1, (dive - 2.25f) / .55f);
                GUIUtility.ScaleAroundPivot(Vector2.one * (1.34f - .34f * f), Full.center);
                GUI.color = new Color(1,1,1,f);
                GUI.DrawTexture(Full, interior);
            }
            GUI.matrix = local;
            GUI.EndGroup();
            GUI.matrix = saved;
            GUI.color = previous;
        }
    }
}
