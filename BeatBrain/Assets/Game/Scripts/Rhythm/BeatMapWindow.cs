#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace BeatBrain
{
    public sealed class BeatMapWindow : EditorWindow
    {
        SongClock clock;
        [SerializeField] BeatMap chart;
        [SerializeField] int first, last = 7, visible = 16, scroll;
        [SerializeField] float positionSec;
        int anchor;
        float[] peaks;
        string message;
        bool dragging, audition;
        static readonly string[] Names = { "Rest", "x0.5", "x1", "x2", "x4" };
        static readonly int[] Masks = { 0, 17, 1, 5, 15 };

        [MenuItem("BeatBrain/Beatmap Editor")]
        public static void Open()
        {
            var w = GetWindow<BeatMapWindow>("Beatmap");
            w.minSize = new Vector2(640, 345);
            w.Focus();
            w.Attach();
        }

        void Attach()
        {
            if (!EditorApplication.isPlaying) return;
            clock = UnityEngine.Object.FindFirstObjectByType<SongClock>();
            if (!clock || !clock.Music) return;
            clock.StopRun();
            audition = false;
            if (chart == null || chart.beats == null || chart.beats.Length == 0 || !hasUnsavedChanges)
            {
                try { chart = BeatMap.Load(clock.Music.length); }
                catch (Exception ex) { message = ex.Message; return; }
            }
            first = Mathf.Min(first, chart.beats.Length - 1);
            last = Mathf.Min(last, chart.beats.Length - 1);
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
                    message = "Waveform unavailable. Check that the MP3 is decoded to PCM.";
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

        void Update()
        {
            if (!clock || !clock.Music || peaks == null) return;
            if (!audition) return;
            if (!clock.Listening) { audition = false; Repaint(); return; }
            positionSec = (float)Math.Max(0, clock.SongTime);
            int beat = (int)((positionSec - BeatMap.DefaultOffset) * BeatMap.DefaultBpm / 60);
            if (beat >= scroll + visible || beat < scroll - 1) scroll = Mathf.Clamp(beat, 0, Math.Max(0, chart.beats.Length - visible));
            Repaint();
        }

        void Pause()
        {
            if (clock && clock.Music && clock.Listening) clock.StopRun();
            audition = false;
        }

        void OnDisable() => Pause();

        public override void SaveChanges()
        {
            try
            {
                chart.Save();
                message = "Saved  /  " + BeatMap.FilePath;
                base.SaveChanges();
            }
            catch (Exception ex) { message = ex.Message; Debug.LogError(message); }
        }

        void Edit()
        {
            Pause();
            Undo.RecordObject(this, "Edit notes");
            hasUnsavedChanges = true;
            saveChangesMessage = "Save changes to 80.beatmap.json?";
            message = null;
        }

        void Play(bool test, bool selection)
        {
            int from = selection ? first * 4 : Math.Max(0, (int)Math.Ceiling((positionSec - BeatMap.DefaultOffset) * BeatMap.DefaultBpm / 15 - .0001));
            int end = selection ? (last + 1) * 4 : chart.beats.Length * 4;
            if (from >= end || (positionSec >= clock.Music.length && !selection)) { from = 0; positionSec = 0; }
            double seconds = selection ? Math.Max(0, BeatMap.TimeAt(from) - (test ? .75 : .045)) : positionSec;
            positionSec = (float)seconds;
            var copy = new BeatMap { beats = (int[])chart.beats.Clone() };
            clock.Preview(copy, from, end, !test, seconds);
            audition = !test;
            if (test) EditorApplication.ExecuteMenuItem("Window/General/Game");
        }

        void OnGUI()
        {
            if (!EditorApplication.isPlaying || !clock || !clock.Music || peaks == null)
            {
                EditorGUILayout.HelpBox(message ?? "Start Play in the arena. Wait for 80.mp3, then press F8 in Game or click Connect.", MessageType.Info);
                if (GUILayout.Button("Connect")) Attach();
                return;
            }
            int count = chart.beats.Length;
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("80.mp3    /    80.009 BPM", GUILayout.Width(160));
            if (GUILayout.Button(audition ? "Pause" : "Play", EditorStyles.toolbarButton))
            {
                if (audition) Pause(); else Play(false, false);
            }
            if (GUILayout.Button("Listen selection", EditorStyles.toolbarButton)) Play(false, true);
            if (GUILayout.Button("Test in Game", EditorStyles.toolbarButton)) Play(true, true);
            if (GUILayout.Button("Save JSON", EditorStyles.toolbarButton)) SaveChanges();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"Beats {first + 1} - {last + 1}", GUILayout.Width(122));
            for (int i = 0; i < Masks.Length; i++)
                if (GUILayout.Button(Names[i])) { Edit(); chart.Paint(first, last, Masks[i]); }
            if (count >= 56 && GUILayout.Button("Demo 12s"))
            {
                Edit();
                scroll = first = 40;
                visible = 16;
                last = 55;
                positionSec = (float)BeatMap.TimeAt(first * 4);
                chart.Paint(40, 43, 1);
                chart.Paint(44, 47, 5);
                chart.Paint(48, 51, 1);
                chart.Paint(52, 55, 17);
                message = "Demo on beats 41-56   /   Test in Game   /   Ctrl+Z to undo";
            }
            if (GUILayout.Button("All")) { first = 0; last = count - 1; }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"{positionSec:0.00} s", GUILayout.Width(80));
            EditorGUI.BeginChangeCheck();
            float seek = GUILayout.HorizontalSlider(positionSec, 0, clock.Music.length);
            if (EditorGUI.EndChangeCheck())
            {
                Pause();
                positionSec = seek;
                scroll = (int)(seek * BeatMap.DefaultBpm / 60) - visible / 2;
            }
            GUILayout.Label("Zoom", GUILayout.Width(42));
            visible = Mathf.Min(count, Mathf.RoundToInt(GUILayout.HorizontalSlider(visible, 24, 4, GUILayout.Width(95))));
            EditorGUILayout.EndHorizontal();
            scroll = Mathf.Clamp(scroll, 0, count - visible);
            Rect r = GUILayoutUtility.GetRect(100, 10000, 175, 10000, GUILayout.ExpandHeight(true));
            Timeline(r);
            scroll = Mathf.RoundToInt(GUILayout.HorizontalScrollbar(scroll, visible, 0, count));
            GUILayout.Label("Drag waveform: select beats     |     Click lower grid: toggle note     |     Right click: erase");
            GUILayout.Label(message ?? (hasUnsavedChanges ? "Unsaved changes   /   Ctrl+Z to undo" : "F8: return from Game   /   F2: play saved map"), EditorStyles.miniLabel);
        }

        void Timeline(Rect r)
        {
            float step = r.width / (visible * 4);
            float split = r.yMax - 54;
            double begin = BeatMap.TimeAt(scroll * 4);
            double span = visible * 60 / BeatMap.DefaultBpm;
            Event e = Event.current;
            int local = Mathf.Clamp(Mathf.FloorToInt((e.mousePosition.x - r.x) / step), 0, visible * 4 - 1);
            int slot = scroll * 4 + local;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                if (e.mousePosition.y < split)
                {
                    Pause();
                    dragging = true;
                    anchor = first = last = slot / 4;
                    positionSec = (float)BeatMap.TimeAt(first * 4);
                }
                else if (BeatMap.TimeAt(slot) < clock.Music.length)
                {
                    Edit();
                    chart.ClearPair(slot / 4);
                    int bit = 1 << (slot % 4);
                    if (e.button == 1) chart.beats[slot / 4] &= ~bit;
                    else chart.beats[slot / 4] ^= bit;
                }
                e.Use();
                Repaint();
            }
            if (dragging && e.type == EventType.MouseDrag)
            {
                first = Math.Min(anchor, slot / 4);
                last = Math.Max(anchor, slot / 4);
                e.Use();
                Repaint();
            }
            if (e.rawType == EventType.MouseUp) dragging = false;
            if (e.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, new Color(.05f, .06f, .11f));
            float middle = (r.y + 20 + split) / 2;
            for (int x = 0; x < r.width; x++)
            {
                int a = (int)((begin + x * span / r.width) * 200);
                int b = (int)((begin + (x + 1) * span / r.width) * 200);
                float peak = 0;
                for (int k = a; k <= b && k < peaks.Length; k++) peak = Mathf.Max(peak, peaks[k]);
                float h = Mathf.Max(1, peak * (split - middle));
                EditorGUI.DrawRect(new Rect(r.x + x, middle - h, 1, h * 2), new Color(.36f, .73f, .86f));
            }
            for (int i = 0; i < visible * 4; i++)
            {
                int id = scroll * 4 + i;
                int beat = id / 4;
                float x = r.x + i * step;
                if (i % 4 == 0)
                {
                    if (beat >= first && beat <= last)
                        EditorGUI.DrawRect(new Rect(x, r.y, step * 4, r.height), new Color(.48f, .6f, 1, .23f));
                    GUI.Label(new Rect(x + 2, r.y, step * 4, 20), (beat + 1).ToString(), EditorStyles.boldLabel);
                    EditorGUI.DrawRect(new Rect(x, r.y, 1, r.height), Color.gray);
                }
                EditorGUI.DrawRect(new Rect(x, split, step - 1, 52), new Color(.15f,.18f,.24f));
                if (!chart.Has(id) || BeatMap.TimeAt(id) >= clock.Music.length) continue;
                Color tint = chart.Rate(beat) switch
                {
                    2 => new Color(1,.55f,.15f), 4 => new Color(1,.5f,1),
                    -1 => Color.cyan, _ => new Color(.75f,1,.28f)
                };
                EditorGUI.DrawRect(new Rect(x + 1, split + 6, Mathf.Max(2, step - 3), 40), tint);
            }
            float head = r.x + (float)((positionSec - begin) / span) * r.width;
            if (head >= r.x && head < r.xMax) EditorGUI.DrawRect(new Rect(head, r.y, 2, r.height), Color.white);
        }
    }
}
#endif
