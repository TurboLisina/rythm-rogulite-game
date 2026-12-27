using System;
using UnityEngine;

namespace BeatBrain
{
    internal sealed class TapCalibration
    {
        const int Warmup = 8, Training = 32, Check = 16;
        const int Total = Warmup + Training + Check;
        readonly double[] training = new double[Training];
        readonly double[] validation = new double[Check];
        int count, oldMs, previousBeat, oldPerfect, newPerfect;
        bool steady;
        double showResultsAt;
        string reason;
        public int ProposedMs { get; private set; }
        public bool Done => count == Total;
        public bool CanSave => Done && steady;

        public void Reset(double currentDelay)
        {
            previousBeat = -1;
            count = 0;
            oldMs = (int)Math.Round(currentDelay * 1000);
            steady = false;
            reason = null;
        }

        // Raw audio timeline: never subtract an already saved offset from these samples.
        public void Tap(double pressed, double period)
        {
            if (Done || pressed < -period * .5) return;
            int beat = (int)Math.Round(pressed / period);
            if (beat <= previousBeat || beat < 0) return;
            previousBeat = beat;
            double ms = (pressed - beat * period) * 1000;
            int i = count++ - Warmup;
            if (i < 0) return;
            if (i < Training)
            {
                training[i] = ms;
                if (i == Training - 1) Estimate();
                return;
            }
            validation[i - Training] = ms;
            if (Done) Validate();
        }

        static double Median(double[] sorted, int length) =>
            (sorted[(length - 1) / 2] + sorted[length / 2]) * .5;

        void Estimate()
        {
            Array.Sort(training);
            double center = Median(training, Training);
            // Reject isolated stray taps without changing the gameplay windows.
            var distances = new double[Training];
            for (int i = 0; i < Training; i++) distances[i] = Math.Abs(training[i] - center);
            Array.Sort(distances);
            double limit = Math.Clamp(3 * Median(distances, Training), 30, 65);
            int kept = 0;
            foreach (double value in training)
                if (Math.Abs(value - center) <= limit) training[kept++] = value;

            ProposedMs = (int)Math.Round(kept > 0 ? Median(training, kept) : center);
            steady = kept >= 24 && Math.Abs(ProposedMs) <= 200;
            if (!steady)
                reason = Math.Abs(ProposedMs) > 200 ? "Смещение выходит за пределы ±200 мс." :
                    "Слишком большой разброс нажатий.";
        }

        void Validate()
        {
            // The final tap must not accidentally activate a result button.
            showResultsAt = Time.realtimeSinceStartupAsDouble + .4;
            oldPerfect = newPerfect = 0;
            double window = SongClock.PerfectWindow * 1000 + 1e-6;
            foreach (double ms in validation)
            {
                if (Math.Abs(ms - oldMs) <= window) oldPerfect++;
                if (Math.Abs(ms - ProposedMs) <= window) newPerfect++;
            }
            Array.Sort(validation);
            if (!steady) return;
            if (Math.Abs(Median(validation, Check) - ProposedMs) > 30 || newPerfect < 8)
            {
                steady = false;
                reason = "На проверке ритм изменился. Попробуй ещё раз.";
            }
            else if (newPerfect < oldPerfect)
            {
                steady = false;
                reason = "Текущая настройка точнее. Оставим её.";
            }
        }

        public enum Action { None, Save, Retry, Cancel }
        GUIStyle text, title, button;
        static readonly Color Mint = new Color32(101, 244, 202, 255);
        static readonly Color Muted = new Color32(182, 193, 221, 255);

        public Action Draw()
        {
            text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            title ??= new GUIStyle(text) { fontStyle = FontStyle.Bold, fontSize = 25 };
            button ??= new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
            Matrix4x4 matrix = GUI.matrix;
            Color previous = GUI.color;
            float scale = Mathf.Min(Screen.width / 640f, Screen.height / 410f, 1.45f);
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width / 2f, Screen.height / 2f, 0),
                Quaternion.identity, new Vector3(scale, scale, 1));
            void Box(float x, float y, float w, float h, Color color)
            {
                GUI.color = color;
                GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            void Label(float y, string value, Color color, bool large = false)
            {
                var style = large ? title : text;
                style.normal.textColor = color;
                GUI.Label(new Rect(-290, y, 580, 40), value, style);
            }

            var action = Action.None;
            Box(-Screen.width / (2 * scale), -Screen.height / (2 * scale),
                Screen.width / scale, Screen.height / scale, new Color(.02f, .025f, .06f, .94f));
            Box(-298, -179, 596, 358, new Color32(22, 27, 46, 255));
            Box(-298, -179, 596, 3, Mint);
            Label(-159, "КАЛИБРОВКА    /    120 BPM", Mint);
            if (!Done)
            {
                int phase = count < Warmup ? 0 : count < Warmup + Training ? 1 : 2;
                int n = phase == 0 ? count : phase == 1 ? count - Warmup : count - Warmup - Training;
                int goal = phase == 0 ? Warmup : phase == 1 ? Training : Check;
                string step = phase == 0 ? "Разминка" : phase == 1 ? "Замер" : "Проверка";
                Label(-106, $"{phase + 1}/3    {step}     {n} / {goal}", Color.white, true);
                Label(-58, count == 0 ? "Послушай метроном и начни, когда будешь готов." :
                    phase == 0 ? "Первые 8 нажатий не влияют на результат." :
                    phase == 1 ? "Продолжай в такт. Пропущенные щелчки не считаются." :
                    "Ещё немного. Сравниваем две настройки.", Muted);
                for (int i = 0; i < Total; i++)
                    Box(-255 + i * 9 + (i >= Warmup ? 5 : 0) + (i >= Warmup + Training ? 5 : 0),
                        8, 6, 14, i < count ? Mint : new Color32(60, 69, 97, 255));
                Label(40, "ЛКМ или ПКМ один раз на каждый щелчок", Color.white);
                Label(81, $"Текущая поправка   {oldMs:+0;-0;0} мс", Muted);
                Label(124, "F4   Начать заново          Esc   Отмена", Muted);
            }
            else
            {
                Label(-110, CanSave ? "Проверка завершена" : "Поправка не изменилась", Color.white, true);
                Label(-62, $"Сейчас     {oldMs:+0;-0;0} мс      ·      Perfect  {oldPerfect}/{Check}", Muted);
                Label(-26, $"Замер     {ProposedMs:+0;-0;0} мс      ·      Perfect  {newPerfect}/{Check}", Mint);
                Label(17, reason ?? (newPerfect == oldPerfect ? "Обе настройки дали одинаковое число Perfect." :
                    "Новая поправка будет действовать во всех режимах."), Color.white);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && Time.realtimeSinceStartupAsDouble >= showResultsAt;
                if (CanSave && GUI.Button(new Rect(-260, 78, 162, 46), "Применить", button))
                    action = Action.Save;
                if (GUI.Button(new Rect(CanSave ? -81 : -174, 78, 162, 46), "Повторить", button))
                    action = Action.Retry;
                if (GUI.Button(new Rect(CanSave ? 98 : 12, 78, 162, 46), "Оставить свою", button))
                    action = Action.Cancel;
                GUI.enabled = enabled;
                Label(128, (CanSave ? "Enter   Применить       " : "") + "F4   Повторить       Esc   Выход", Muted);
            }
            GUI.matrix = matrix;
            GUI.color = previous;
            return action;
        }
    }
}
