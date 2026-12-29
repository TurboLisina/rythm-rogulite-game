#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Weapon = BeatBrain.PrototypeArena.WeaponKind;

namespace BeatBrain
{
    public sealed class BeatMapWindow : EditorWindow
    {
        const int Slots = BeatMap.Slots;
        const double Period = 60 / BeatMap.DefaultBpm;
        static readonly string[] Names = { "Пауза", "×0,5", "×1", "×2", "×4" };
        static readonly int[] Masks = { 0, 17, 1, 5, 15 };
        static readonly string[] Guns = { "Пулемёт", "Парные", "Дробовик", "Гранатомёт" };
        static readonly Weapon[] Weapons = { Weapon.MachineGun, Weapon.DualPistols, Weapon.Shotgun, Weapon.Grenade };
        static readonly string[] Phases = { "Вступление", "Припев", "Куплет", "Передышка", "Кульминация" };
        static readonly int[] Times = { 0, 25, 47, 72, (int)Track80.ClimaxStart };
        static readonly Color Ink = new Color32(15, 20, 34, 255);
        static readonly Color Mint = new Color32(202, 255, 38, 255);
        static readonly Color Blue = new Color32(123, 191, 255, 255);
        static readonly Color Marker = new Color32(255, 170, 95, 255);

        SongClock clock;
        [SerializeField] BeatMap chart;
        [SerializeField] int first, last = 7, visible = 8, scroll, gun;
        [SerializeField] bool loop, clicks = true;
        [SerializeField] float positionSec;
        [SerializeField] int[] saved;
        readonly Stack<int[]> undo = new Stack<int[]>(), redo = new Stack<int[]>();
        int[] clipboard;
        int anchor, previousSlot, drag;
        bool brush, changedStroke, following;
        float[] peaks;
        string message;
        int Count => chart.beats.Length;
        bool Running => clock && clock.Previewing;
        bool Live => Running && clock.Listening && loop;

        [MenuItem("BeatBrain/Beatmap Editor")]
        public static void Open()
        {
            var w = GetWindow<BeatMapWindow>("Beatmap");
            w.minSize = new Vector2(700, 460);
            w.Focus();
            w.Attach();
        }

        void Attach()
        {
            if (!EditorApplication.isPlaying) return;
            var found = UnityEngine.Object.FindFirstObjectByType<SongClock>();
            if (!found || !found.Music) return;
            if (clock != found) peaks = null;
            clock = found;
            clock.StopRun();
            following = false;
            message = null;
            if (chart?.beats == null || !hasUnsavedChanges)
            {
                try
                {
                    chart = BeatMap.Load(clock.Music.length);
                    saved = (int[])chart.beats.Clone();
                    undo.Clear();
                    redo.Clear();
                }
                catch (Exception ex) { chart = null; message = ex.Message; return; }
            }
            if (Count != BeatMap.Count(clock.Music.length))
            {
                message = "Длина записи изменилась. Сначала закрой старый черновик.";
                peaks = null;
                return;
            }
            first = Mathf.Clamp(first, 0, Count - 1);
            last = Mathf.Clamp(last, first, Count - 1);
            visible = Mathf.Clamp(visible, 1, Count);
            Scroll(scroll);
            if (peaks == null) BuildWave(clock.Music);
            Repaint();
        }

        void BuildWave(AudioClip clip)
        {
            const int chunk = 16384;
            peaks = new float[Mathf.CeilToInt(clip.length * 200) + 1];
            float[] data = new float[chunk * clip.channels];
            for (int start = 0; start < clip.samples; start += chunk)
            {
                if (!clip.GetData(data, start))
                {
                    message = "Не удалось прочитать форму волны MP3.";
                    return;
                }
                int frames = Math.Min(chunk, clip.samples - start);
                for (int i = 0; i < frames; i++)
                {
                    int bin = (int)((start + i) * 200.0 / clip.frequency);
                    peaks[bin] = Mathf.Max(peaks[bin], Mathf.Abs(data[i * clip.channels]));
                }
            }
        }

        static string Stamp(double seconds) =>
            TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"mm\:ss\.fff");
        static float At(int beat) => (float)BeatMap.TimeAt(beat * Slots);
        int BeatAt(float time) => Mathf.Clamp((int)Math.Floor((time - BeatMap.DefaultOffset) / Period + .00002), 0, Count - 1);
        void Scroll(int beat) => scroll = Mathf.Clamp(beat, 0, Count - visible);

        void Update()
        {
            if (!following || !clock || !clock.Music || peaks == null) return;
            if (!Running) { following = false; Repaint(); return; }
            positionSec = (float)Math.Max(0, clock.SongTime);
            int beat = BeatAt(positionSec);
            if (drag == 0 && (beat >= scroll + visible || beat < scroll - 1)) Scroll(beat);
            Repaint();
        }

        void Stop()
        {
            if (Running) clock.StopRun();
            following = false;
        }

        void OnDisable()
        {
            if (clock && clock.Listening) Stop();
        }

        public override void SaveChanges()
        {
            if (chart?.beats == null || (clock && clock.Music && Count != BeatMap.Count(clock.Music.length))) return;
            try
            {
                chart.Save();
                saved = (int[])chart.beats.Clone();
                message = "Сохранено в 80.beatmap.json";
                base.SaveChanges();
            }
            catch (Exception ex) { message = ex.Message; Debug.LogError(message); }
        }

        void Dirty()
        {
            hasUnsavedChanges = saved == null || !chart.beats.AsSpan().SequenceEqual(saved);
            saveChangesMessage = "Сохранить изменения в 80.beatmap.json?";
            message = null;
            Repaint();
        }

        void Edit()
        {
            if (!Live) Stop();
            undo.Push((int[])chart.beats.Clone());
            redo.Clear();
        }

        void Restore(Stack<int[]> from, Stack<int[]> to)
        {
            if (from.Count == 0) return;
            if (!Live) Stop();
            to.Push(chart.beats);
            chart.beats = from.Pop();
            Dirty();
        }

        void Paint(int mask)
        {
            if (mask == 17 && (last - first + 1) % 2 != 0)
            {
                message = "Для ×0,5 выдели чётное число долей.";
                return;
            }
            Edit();
            chart.Paint(first, last, mask);
            Dirty();
        }

        void Copy()
        {
            clipboard = chart.Copy(first, last);
            message = "Скопировано долей — " + clipboard.Length;
        }

        void Paste(bool duplicate)
        {
            int at = duplicate ? last + 1 : first;
            int[] phrase = duplicate ? chart.Copy(first, last) : clipboard;
            if (phrase == null) { message = "Сначала скопируй выделение."; return; }
            if (at + phrase.Length > Count) { message = "В конце записи не хватает места."; return; }
            Stop();
            Edit();
            chart.Paste(at, phrase);
            Select(at, at + phrase.Length - 1);
            Dirty();
        }

        void Select(int a, int b)
        {
            Stop();
            first = Math.Min(a, b);
            last = Math.Max(a, b);
            positionSec = At(first);
            if (first < scroll || last >= scroll + visible) Scroll(first - 1);
            message = null;
        }

        void Demo()
        {
            if (Count < 56) return;
            visible = 16;
            Select(40, 55);
            Scroll(first);
            Edit();
            chart.Paint(40, 43, 1);
            chart.Paint(44, 47, 5);
            chart.Paint(48, 51, 1);
            chart.Paint(52, 55, 17);
            Dirty();
            message = "Демо на долях 41–56. Ctrl+Z отменяет его целиком.";
        }

        void Play(bool test, bool selection)
        {
            int from = selection ? first * Slots : Math.Max(0,
                (int)Math.Ceiling((positionSec - BeatMap.DefaultOffset) * Slots / Period - .0001));
            int end = selection ? (last + 1) * Slots : Count * Slots;
            if (from >= end || (!selection && positionSec >= clock.Music.length)) { from = 0; positionSec = 0; }
            if (BeatMap.TimeAt(from) >= clock.Music.length) return;
            double seconds = selection ? Math.Max(0, BeatMap.TimeAt(from) - (test ? Period : .045)) : positionSec;
            positionSec = (float)seconds;
            // Listen to the working copy. A test freezes the notes until F8 returns.
            var source = test ? new BeatMap { beats = (int[])chart.beats.Clone() } : chart;
            clock.Preview(source, from, end, !test, seconds, selection && loop, clicks, Weapons[gun]);
            following = true;
            message = test ? "F8 возвращает к черновику" : null;
            if (test) EditorApplication.ExecuteMenuItem("Window/General/Game");
        }

        void KeyboardShortcuts()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown || drag != 0) return;
            if (e.control || e.command)
            {
                switch (e.keyCode)
                {
                    case KeyCode.A: Select(0, Count - 1); break;
                    case KeyCode.C: Copy(); break;
                    case KeyCode.V: Paste(false); break;
                    case KeyCode.D: Paste(true); break;
                    case KeyCode.S: SaveChanges(); break;
                    case KeyCode.Z: if (e.shift) Restore(redo, undo); else Restore(undo, redo); break;
                    case KeyCode.Y: Restore(redo, undo); break;
                    default: return;
                }
            }
            else if (e.keyCode == KeyCode.Space) { if (Running) Stop(); else Play(false, true); }
            else if (e.keyCode == KeyCode.Return) Play(true, true);
            else if (e.keyCode == KeyCode.Delete) Paint(0);
            else return;
            e.Use();
            Repaint();
        }

        static bool Button(float x, float y, float w, string text, bool active = false)
        {
            Color old = GUI.backgroundColor;
            if (active) GUI.backgroundColor = Blue;
            bool pressed = GUI.Button(new Rect(x, y, w, 26), text);
            GUI.backgroundColor = old;
            return pressed;
        }

        void OnGUI()
        {
            if (!EditorApplication.isPlaying || !clock || !clock.Music || chart?.beats == null || peaks == null)
            {
                GUILayout.Label(message ?? "Включи Play, дождись загрузки 80.mp3 и нажми F8 в Game.");
                if (GUILayout.Button("Подключить")) Attach();
                return;
            }
            KeyboardShortcuts();
            float w = position.width - 24;
            float bottom = position.height - 12;
            GUI.BeginGroup(new Rect(12, 0, w, position.height));
            GUI.Label(new Rect(0, 6, 250, 26), "BEAT//BRAiN    /    80.mp3    ·    80,009 BPM", EditorStyles.boldLabel);
            GUI.Label(new Rect(253, 6, 120, 26), Stamp(positionSec));
            GUI.enabled = undo.Count > 0;
            if (Button(w - 300, 4, 76, "Отмена")) Restore(undo, redo);
            GUI.enabled = redo.Count > 0;
            if (Button(w - 220, 4, 76, "Вернуть")) Restore(redo, undo);
            GUI.enabled = true;
            if (Button(w - 140, 4, 140, hasUnsavedChanges ? "Сохранить JSON *" : "Сохранить JSON", hasUnsavedChanges)) SaveChanges();

            if (Button(0, 35, 88, Running ? "Стоп" : "С курсора")) { if (Running) Stop(); else Play(false, false); }
            if (Button(92, 35, 105, "Выделение")) Play(false, true);
            if (Button(201, 35, 75, "Петля", loop)) { Stop(); loop = !loop; }
            if (Button(280, 35, 86, "Щелчки", clicks)) { clicks = !clicks; clock.SetPreviewClicks(clicks); }
            if (Button(370, 35, 95, "Тест в Game", true)) Play(true, true);
            if (Button(469, 35, 92, "Демо 12 с")) Demo();
            if (Button(w - 90, 35, 90, "Весь трек")) Select(0, Count - 1);

            for (int i = 0; i < Times.Length; i++)
            {
                GUI.enabled = Times[i] < clock.Music.length;
                string label = Phases[i] + " " + Stamp(Times[i]).Substring(0, 5);
                if (Button(i * w / 5, 68, w / 5 - 2, label, positionSec >= Times[i] &&
                    (i + 1 == Times.Length || positionSec < Times[i + 1])))
                {
                    int at = BeatAt(Times[i]);
                    Select(at, Math.Min(Count - 1, at + 3));
                    positionSec = Times[i];
                    Scroll(at - visible / 4);
                }
            }
            GUI.enabled = true;
            Overview(new Rect(0, 98, w, 35));
            int total = 0;
            for (int i = first * Slots; i < (last + 1) * Slots; i++)
                if (chart.Has(i) && BeatMap.TimeAt(i) < clock.Music.length) total++;
            GUI.Label(new Rect(0, 139, w - 208, 23),
                $"Доли {first + 1}–{last + 1}    /    Нот {total}      {Stamp(At(first))} — {Stamp(Math.Min(At(last + 1), clock.Music.length))}");
            GUI.Label(new Rect(w - 205, 139, 102, 23), $"Масштаб  {visible}");
            int zoom = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(w - 105, 144, 104, 20), visible, Math.Min(24, Count), Math.Min(2, Count)));
            if (zoom != visible) Zoom(zoom, .5f);
            Timeline(new Rect(0, 164, w, bottom - 164 - 145));
            Scroll(Mathf.RoundToInt(GUI.HorizontalScrollbar(new Rect(0, bottom - 141, w, 15), scroll, visible, 0, Count)));

            float y = bottom - 121;
            for (int i = 0; i < Masks.Length; i++)
                if (Button(i * 61, y, 58, Names[i])) Paint(Masks[i]);
            if (Button(w - 286, y, 102, "Копировать")) Copy();
            GUI.enabled = clipboard != null;
            if (Button(w - 180, y, 92, "Вставить")) Paste(false);
            GUI.enabled = true;
            if (Button(w - 84, y, 84, "Дубль")) Paste(true);

            GUI.Label(new Rect(0, y + 34, 180, 22), "Оружие для проверки");
            int selectedGun = EditorGUI.Popup(new Rect(0, y + 58, 143, 23), gun, Guns);
            if (selectedGun != gun) { Stop(); gun = selectedGun; }
            var preview = new Rect(155, y + 34, w - 155, 53);
            EditorGUI.DrawRect(preview, Ink);
            if (Running && Event.current.type == EventType.Repaint)
                RhythmLane.DrawReticle(clock, clock.LaneTime, preview.center, clock.CompactLane, 0);
            else if (!Running)
            {
                var hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                hint.normal.textColor = Blue;
                GUI.Label(preview, "Пробел    Прослушать выделение         Enter    Тест в Game", hint);
            }
            GUI.Label(new Rect(0, bottom - 25, w, 24), message ??
                "Волна — выделение     /     ЛКМ — кисть     /     ПКМ — ластик     /     Колесо — масштаб     /     Ctrl+D — дубль");
            GUI.EndGroup();
        }

        void Overview(Rect r)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                Stop();
                positionSec = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width) * clock.Music.length;
                Scroll(BeatAt(positionSec) - visible / 2);
                e.Use();
            }
            if (e.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, Ink);
            Wave(r, 0, clock.Music.length, false);
            float unit = r.width / clock.Music.length;
            foreach (int time in Times)
                if (time < clock.Music.length) EditorGUI.DrawRect(new Rect(time * unit, r.y, 1, r.height), Color.gray);
            EditorGUI.DrawRect(new Rect(At(scroll) * unit, r.y, (float)(visible * Period) * unit, r.height),
                new Color(.47f, .8f, 1, .34f));
            EditorGUI.DrawRect(new Rect(positionSec * unit, r.y, 2, r.height), Marker);
        }

        void Wave(Rect r, double begin, double span, bool highlight)
        {
            for (int x = 0; x < r.width; x++)
            {
                double time = begin + x * span / r.width;
                int a = (int)(time * 200);
                int b = (int)((time + span / r.width) * 200);
                float peak = 0;
                for (int k = a; k <= b && k < peaks.Length; k++) peak = Mathf.Max(peak, peaks[k]);
                float h = Mathf.Max(1, peak * r.height * .48f);
                bool selected = highlight && time >= At(first) && time < At(last + 1);
                EditorGUI.DrawRect(new Rect(r.x + x, r.center.y - h, 1, h * 2),
                    selected ? Blue : new Color32(91, 128, 169, 255));
            }
        }

        void Zoom(int value, float pivot)
        {
            int old = visible;
            visible = Mathf.Clamp(value, Math.Min(2, Count), Math.Min(24, Count));
            Scroll(scroll + Mathf.RoundToInt((old - visible) * pivot));
        }

        void DragTo(int slot)
        {
            if (drag == 1)
            {
                first = Math.Min(anchor, slot / Slots);
                last = Math.Max(anchor, slot / Slots);
                positionSec = At(first);
            }
            else
            {
                for (int i = Math.Min(slot, previousSlot); i <= Math.Max(slot, previousSlot); i++)
                {
                    if (BeatMap.TimeAt(i) >= clock.Music.length || chart.Has(i) == brush) continue;
                    if (!changedStroke) { Edit(); changedStroke = true; }
                    chart.SetNote(i, brush);
                }
                previousSlot = slot;
                if (!Live) positionSec = (float)BeatMap.TimeAt(slot);
                if (changedStroke) Dirty();
            }
            Repaint();
        }

        void Timeline(Rect r)
        {
            float step = r.width / (visible * Slots);
            float split = r.yMax - 59;
            double begin = BeatMap.TimeAt(scroll * Slots);
            double span = visible * Period;
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            int local = Mathf.Clamp(Mathf.FloorToInt((e.mousePosition.x - r.x) / step), 0, visible * Slots - 1);
            int slot = scroll * Slots + local;
            if (r.Contains(e.mousePosition) && e.type == EventType.ScrollWheel && drag == 0)
            {
                Zoom(visible + (e.delta.y > 0 ? 1 : -1), (e.mousePosition.x - r.x) / r.width);
                e.Use();
                Repaint();
            }
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition) && e.button <= 1)
            {
                GUIUtility.hotControl = id;
                changedStroke = false;
                if (e.mousePosition.y < split)
                {
                    Stop();
                    drag = 1;
                    anchor = e.shift ? first : slot / Slots;
                }
                else
                {
                    drag = 2;
                    previousSlot = slot;
                    brush = e.button == 0 && !chart.Has(slot);
                }
                DragTo(slot);
                e.Use();
            }
            if (drag != 0 && GUIUtility.hotControl == id)
            {
                if (e.type == EventType.MouseDrag) { DragTo(slot); e.Use(); }
                else if (e.rawType == EventType.MouseUp || e.type == EventType.Ignore)
                {
                    GUIUtility.hotControl = 0;
                    drag = 0;
                    if (e.type == EventType.MouseUp) e.Use();
                }
            }
            if (e.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, Ink);
            var label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            for (int i = 0; i < visible; i++)
            {
                int beat = scroll + i;
                float x = r.x + i * Slots * step;
                if (beat >= first && beat <= last)
                {
                    EditorGUI.DrawRect(new Rect(x, r.y, step * Slots, r.height), new Color(.32f,.57f,1,.19f));
                    EditorGUI.DrawRect(new Rect(x, r.y, step * Slots, 2), Blue);
                }
                label.normal.textColor = Color.white;
                GUI.Label(new Rect(x, r.y + 2, step * Slots, 17), (beat + 1).ToString(), label);
                int mask = chart.beats[beat];
                string speed = mask switch { 0 => "—", 1 => "×1", 5 or 10 => "×2", 15 => "×4",
                    17 => "½", 16 => "·", _ => "*" };
                label.normal.textColor = speed == "×2" || speed == "×4" ? Mint : Blue;
                GUI.Label(new Rect(x, r.yMax - 19, step * Slots, 18), speed, label);
            }
            Wave(new Rect(r.x, r.y + 20, r.width, split - r.y - 20), begin, span, true);
            for (int i = 0; i < visible * Slots; i++)
            {
                int index = scroll * Slots + i;
                float x = r.x + i * step;
                EditorGUI.DrawRect(new Rect(x, r.y + 19, 1, split - r.y - 19),
                    new Color(1, 1, 1, i % Slots == 0 ? .35f : .105f));
                if (BeatMap.TimeAt(index) >= clock.Music.length) continue;
                EditorGUI.DrawRect(new Rect(x + 1, split + 2, Mathf.Max(2, step - 2), 36),
                    chart.Has(index) ? Mint : new Color32(47, 59, 82, 255));
            }
            for (int i = 1; i < Times.Length; i++)
            {
                float x = r.x + (float)((Times[i] - begin) / span) * r.width;
                if (x < r.x || x >= r.xMax) continue;
                EditorGUI.DrawRect(new Rect(x, r.y + 20, 1, split - r.y - 20), Blue);
                var tag = new Rect(Mathf.Clamp(x + 1, r.x, r.xMax - 122), r.y + 20, 122, 18);
                EditorGUI.DrawRect(tag, Ink);
                label.normal.textColor = Blue;
                GUI.Label(tag, Phases[i] + " " + Stamp(Times[i]).Substring(0, 5), label);
            }
            float head = r.x + (float)((positionSec - begin) / span) * r.width;
            if (head >= r.x && head < r.xMax) EditorGUI.DrawRect(new Rect(head, r.y, 2, r.height), Marker);
        }
    }
}
#endif
