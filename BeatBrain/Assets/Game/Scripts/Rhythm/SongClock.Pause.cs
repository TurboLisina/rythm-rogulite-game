using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BeatBrain
{
    public sealed partial class SongClock
    {
        const string OutlineKey = "BeatBrain.DoubleOutline";
        const string OverlayKey = "BeatBrain.Overlay";
        const string DebugKey = "BeatBrain.Debug";
        const string MusicKey = "BeatBrain.Music";
        const string EffectsKey = "BeatBrain.Effects";
        const string ClickKey = "BeatBrain.Click";
        internal bool DoubleOutline { get; private set; }
        bool paused, listenerWasPaused;
        float previousScale, musicLevel, effectsLevel, clickLevel;
        double pendingBpm;
        int pausePage;
        static readonly string[] Pages = { "Игра", "Звук и ритм", "Прототип" };

        void LoadSettings()
        {
            DoubleOutline = PlayerPrefs.GetInt(OutlineKey, 0) != 0;
            overlay = PlayerPrefs.GetInt(OverlayKey, 0) != 0;
            debug = PlayerPrefs.GetInt(DebugKey, 0) != 0;
            musicLevel = PlayerPrefs.GetFloat(MusicKey, 1);
            effectsLevel = PlayerPrefs.GetFloat(EffectsKey, 1);
            clickLevel = PlayerPrefs.GetFloat(ClickKey, 1);
            ApplyLevels();
        }

        void ApplyLevels()
        {
            song.volume = musicLevel;
            repeatSource.volume = musicLevel;
            feedback.volume = dryFire.volume = effectsLevel;
            arena.SetHurtVolume(effectsLevel);
            foreach (var tick in ticks) tick.volume = clickLevel;
        }

        void SaveSettings()
        {
            PlayerPrefs.SetInt(OutlineKey, DoubleOutline ? 1 : 0);
            PlayerPrefs.SetInt(CompactLaneKey, compactLane ? 1 : 0);
            PlayerPrefs.SetInt(GlowKey, glowEnabled ? 1 : 0);
            PlayerPrefs.SetInt(OverlayKey, overlay ? 1 : 0);
            PlayerPrefs.SetInt(DebugKey, debug ? 1 : 0);
            PlayerPrefs.SetFloat(MusicKey, musicLevel);
            PlayerPrefs.SetFloat(EffectsKey, effectsLevel);
            PlayerPrefs.SetFloat(ClickKey, clickLevel);
            PlayerPrefs.Save();
        }

        void ToggleStyle()
        {
            DoubleOutline = !DoubleOutline;
            if (paused) return;
            SaveSettings();
            Notify(DoubleOutline ? "V   Двойной контур" : "V   Пара у края");
        }

        void PauseRun()
        {
            if (paused) return;
            previousScale = Time.timeScale;
            listenerWasPaused = AudioListener.pause;
            paused = true;
            pendingBpm = trackBpm;
            pausePage = 0;
            // Keep PlayScheduled, the chart and flight timers on the same frozen DSP clock.
            AudioListener.pause = true;
            Time.timeScale = 0;
            RestoreCursor();
        }

        void ResumeRun()
        {
            if (!paused) return;
            if (heldButton is ButtonControl button && !button.isPressed)
                heldButton = null;
            Time.timeScale = previousScale;
            AudioListener.pause = listenerWasPaused;
            paused = false;
            SaveSettings();
        }

        void ToggleCombat()
        {
            bool enable = !arena.Battle.Active;
            if (repeatPreview)
            {
                repeatSource.Stop();
                repeatPreview = false;
            }
            ResetHold();
            arena.ResetCombat(enable);
#if UNITY_EDITOR
            if (previewRun) arena.Battle.SetTestWeapon(previewWeapon);
#endif
            ResetInputPlan();
            hud.Reset();
            combo = 0;
            boostUntil = double.NegativeInfinity;
            timing = null;
            battleStart = Math.Max(firstSlot / BeatMap.Slots,
                1 + (int)Math.Floor((SongTime - delay - GridOffset) / Period));
            Notify(enable ? "Enemies ON" : "Practice target");
        }

        void ShiftGrid(int steps)
        {
            if (activeTape != null) activeTape.Offset = Math.Clamp(activeTape.Offset + steps * .005, -.5, .5);
            else if (cmh) cmhOffset = Math.Clamp(cmhOffset + steps * .005, -.2, .2);
            else offset = Math.Clamp(offset + steps * .005, -.2, .2);
        }

        void DrawPause()
        {
            const float width = 568, height = 472;
            float scale = Mathf.Min(Screen.width / (width + 20), Screen.height / (height + 20), 1.4f);
            var matrix = GUI.matrix;
            Color color = GUI.color;
            bool enabled = GUI.enabled;
            GUI.color = new Color(.01f, .02f, .06f, .78f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) / 2,
                (Screen.height - height * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
            GUI.color = new Color32(19, 22, 40, 255);
            GUI.DrawTexture(new Rect(0, 0, width, height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 22 };
            var text = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleLeft };
            Color mint = new Color32(111, 247, 215, 255);
            GUI.Label(new Rect(24, 15, 290, 36), "ПАУЗА", title);
            GUI.Label(new Rect(322, 15, 228, 36), (activeTape?.ShortName ?? (cmh ? "CMH" : track ? "80.mp3" : "Метроном")) +
                $"    /    {Bpm:0.###} BPM", text);
            pausePage = GUI.Toolbar(new Rect(24, 60, 520, 34), pausePage, Pages);
            float y = 110;
            void Label(string s) => GUI.Label(new Rect(24, y, 275, 34), s, text);
            bool Option(string name, bool on, string yes = "Вкл", string no = "Выкл")
            {
                Label(name);
                GUI.color = on ? mint : Color.white;
                if (GUI.Button(new Rect(302, y, 242, 34), on ? yes : no)) on = !on;
                GUI.color = Color.white;
                y += 43;
                return on;
            }
            int Step(string name, string value)
            {
                Label(name);
                int delta = GUI.Button(new Rect(302, y, 43, 34), "−") ? -1 : 0;
                GUI.Label(new Rect(365, y, 135, 34), value, text);
                if (GUI.Button(new Rect(501, y, 43, 34), "+")) delta = 1;
                y += 43;
                return delta;
            }
            void Level(string label, ref float value)
            {
                Label(label + $"   {Mathf.RoundToInt(value * 100)}%");
                float result = GUI.HorizontalSlider(new Rect(302, y + 10, 242, 22), value, 0, 1);
                if (value != result) { value = result; ApplyLevels(); }
                y += 38;
            }
            Action command = null;
            if (pausePage == 0)
            {
                DoubleOutline = Option("V     Быстрые ноты", DoubleOutline, "Двойной контур", "Пара у края");
                compactLane = Option("F7    Длина дорожки", compactLane, "Короткая   ·   240 мс", "Обычная   ·   360 мс");
                glowEnabled = Option("F3    Подсветка Perfect", glowEnabled);
                if (!glowEnabled) glowStart = double.NegativeInfinity;
                debug = Option("F6    Точность и отладка", debug);
                y += 12;
                Label("WASD    Движение");
                GUI.Label(new Rect(302, y, 242, 34), "Пробел    Рывок", text);
                y += 32;
                Label("ЛКМ / ПКМ    Огонь");
                GUI.Label(new Rect(302, y, 242, 34), "F    Бросить оружие", text);
                y += 32;
                Label("Q / колесо    Сменить оружие");
            }
            else if (pausePage == 1)
            {
                Level("Музыка", ref musicLevel);
                Level("Эффекты", ref effectsLevel);
                Level("Метроном", ref clickLevel);
                if (previewRun) previewClicks = Option("M    Щелчки в тесте", previewClicks);
                else overlay = Option("M    Щелчки поверх трека", overlay);
                int ms = Step("Калибровка ввода", $"{delay * 1000:+0;-0;0} мс");
                if (ms != 0) SetDelay((int)Math.Round(delay * 1000) + ms * 5);
                if (GUI.Button(new Rect(24, y, 246, 34), "F5   Сбросить задержку")) SetDelay(0);
                if (GUI.Button(new Rect(282, y, 262, 34), "F4   Калибровка с выходом из боя"))
                    command = () => HandleCalibration(TapCalibration.Action.Retry);
            }
            else
            {
                arena.Battle.InfiniteAmmo = Option("F11    Бесконечные патроны", arena.Battle.InfiniteAmmo);
                if (GUI.Button(new Rect(24, y, 252, 32), arena.Battle.Active ? "F10   К мишени" : "F10   Начать бой"))
                    command = ToggleCombat;
                GUI.enabled = arena.Battle.Active;
                if (GUI.Button(new Rect(286, y, 258, 32), "F12   Вызвать босса")) command = () => arena.Battle.CallSpeaker();
                y += 43;
                GUI.enabled = track && !previewRun;
                int shift = Step("Сетка трека   ·   шаг 5 мс", track ? $"{GridOffset * 1000:+0;-0;0} мс" : "—");
                if (shift != 0) ShiftGrid(shift);
                GUI.enabled = track && !cmh && !previewRun && activeTape == null;
                int change = Step("Темп 80.mp3   ·   шаг 0,01", $"{pendingBpm:0.###} BPM");
                pendingBpm = Math.Clamp(Math.Round(pendingBpm + change * .01, 3), 60, 160);
                if (GUI.Button(new Rect(24, y, 520, 32), "Применить темп и перезапустить тренировку"))
                    command = () => { trackBpm = pendingBpm; Restart(true, retune: true); };
                y += 41;
                GUI.enabled = true;
                GUI.Label(new Rect(24, y, 520, 24), "Новый запуск завершит текущий бой", text);
                y += 28;
                if (GUI.Button(new Rect(24, y, 122, 34), "F1   Метроном")) command = () => Restart(false);
                GUI.enabled = original;
                if (GUI.Button(new Rect(155, y, 122, 34), "F2   80.mp3")) command = () => Restart(true);
                GUI.enabled = cmhClip;
                if (GUI.Button(new Rect(286, y, 122, 34), "F9   CMH")) command = () => StartCmh(false);
                if (GUI.Button(new Rect(417, y, 127, 34), "CMH целиком")) command = () => StartCmh(true);
            }
            GUI.enabled = true;
            GUI.color = mint;
            bool resume = GUI.Button(new Rect(24, 410, 180, 40), "Esc    Продолжить");
            GUI.color = Color.white;
            if (GUI.Button(new Rect(212, 410, 126, 40), "К плееру")) command = OpenDeck;
#if UNITY_EDITOR
            GUI.enabled = original;
            if (GUI.Button(new Rect(346, 410, 198, 40), "F8   Редактор карты")) command = BeatMapWindow.Open;
#endif
            GUI.enabled = enabled;
            GUI.matrix = matrix;
            GUI.color = color;
            if (!resume && command == null) return;
            ResumeRun();
            command?.Invoke();
        }
    }
}
