using UnityEngine;
using WeaponKind = BeatBrain.PrototypeArena.WeaponKind;

namespace BeatBrain
{
    internal sealed class BattleHud
    {
        static readonly Color Ink = new Color32(9, 10, 25, 238);
        static readonly Color Panel = new Color32(26, 28, 51, 255);
        static readonly Color Mint = new Color32(95, 247, 215, 255);
        static readonly Color Muted = new Color32(177, 186, 212, 255);
        static readonly Color Gold = new Color32(255, 202, 85, 255);
        static readonly Color Pink = new Color32(255, 104, 143, 255);
        static readonly Color White = Color.white;

        int perfect, great, missed, best, activations;
        GUIStyle style;

        public void Reset()
        {
            perfect = great = missed = best = activations = 0;
        }

        public void Record(string grade, int combo)
        {
            best = Mathf.Max(best, combo);
            if (combo > 0 && combo % ArenaBattle.GodBpmThreshold == 0) activations++;
            if (grade == "PERFECT") perfect++;
            else if (grade == "GREAT") great++;
            else missed++;
        }

        static void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = White;
        }

        void Label(float x, float y, float w, float h, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            style ??= new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold, padding = new RectOffset(), wordWrap = false
            };
            style.alignment = align;
            style.fontSize = size;
            style.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), value, style);
        }

        static string Clock(double t)
        {
            int s = Mathf.Max(0, (int)System.Math.Ceiling(t));
            return $"{s / 60:00}:{s % 60:00}";
        }

        static Vector2 ScreenPoint(Camera view, Vector2 world, float scale)
        {
            Vector3 p = view.WorldToScreenPoint(world);
            return new Vector2(p.x, Screen.height - p.y) / scale;
        }

        public void DrawCombo(float y, int combo)
        {
            if (combo <= 0) return;
            Color previous = GUI.color;
            Fill(14, y, 109, 29, Ink);
            Fill(14, y, 3, 29, Gold);
            Label(23, y, 46, 29, "КОМБО", 11, Muted);
            Label(69, y, 48, 29, $"×{combo}", combo < 1000 ? 17 : 13, Gold, TextAnchor.MiddleRight);
            GUI.color = previous;
        }

        static string WeaponName(WeaponKind kind) => kind switch
        {
            WeaponKind.Shotgun => "ДРОБОВИК",
            WeaponKind.DualPistols => "ПИСТОЛЕТЫ",
            WeaponKind.Grenade => "ГРАНАТОМЁТ",
            WeaponKind.Boomerang => "БУМЕРАНГ",
            _ => "ПУЛЕМЁТ"
        };

        public void Draw(PrototypeArena arena, Camera view, Transform player, double left, bool debug, int combo, double boostLeft)
        {
            var battle = arena.Battle;
            var saved = GUI.matrix;
            Color previous = GUI.color;
            float scale = Mathf.Min(Screen.width / 610f, Mathf.Clamp(Screen.height / 800f, .85f, 1.6f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            float y = debug ? 180 / scale : 14;
            Color life = battle.Health > 30 ? Mint : Pink;
            Fill(14, y, 247, 58, Ink);
            Fill(14, y, 3, 58, life);
            Fill(30, y + 14, 14, 5, life);
            Fill(34.5f, y + 9.5f, 5, 14, life);
            Label(52, y + 2, 62, 29, battle.Health.ToString(), 22, White);
            for (int i = 0; i < 10; i++)
            {
                Fill(30 + 8 * i, y + 38, 6, 8, Panel);
                float amount = Mathf.Clamp01(battle.Health / 10f - i);
                if (amount > 0) Fill(30 + 8 * i, y + 38, 6 * amount, 8, life);
            }
            DrawCombo(y + 62, combo);
            bool boosted = boostLeft > 0;
            if (combo > 0)
            {
                float progress = boosted
                    ? Mathf.Clamp01((float)(boostLeft / battle.GodBpmDuration))
                    : (combo % ArenaBattle.GodBpmThreshold) / (float)ArenaBattle.GodBpmThreshold;
                Fill(14, y + 91, 109, 3, Panel);
                Fill(14, y + 91, 109 * progress, 3, boosted ? RhythmLane.BoostBlue : Gold);
            }
            Fill(123, y + 10, 1, 38, Panel);
            bool empty = !boosted && battle.Ammo == 0;
            string weapon = battle.Unarmed ? "КУЛАКИ" : battle.Shotgun ? "ДРОБОВИК" : WeaponName(battle.Primary);
            int reserve = Mathf.Max(0, battle.Ammo - battle.Capacity);
            string status = battle.Unarmed ? "Ближний бой" : empty ? "ЛКМ  БРОСОК" :
                battle.Boomerang ? (battle.Empowered ? "УРОН ×2" : "ЛКМ / ПКМ") :
                battle.InfiniteAmmo ? "∞" : battle.Dual ? $"Л {battle.LeftAmmo}  П {battle.RightAmmo}" : reserve > 0 ? $"{battle.Capacity} + {reserve}" : $"{battle.Ammo} / {battle.Capacity}";
            Label(138, y + 5, 116, 19, boosted ? "БОГ BPM" : weapon, 12,
                boosted ? RhythmLane.BoostBlue : empty ? Gold : Muted);
            Label(138, y + 22, 118, 29, boosted ? $"∞  {Mathf.CeilToInt((float)boostLeft * 10) / 10f:0.0} с" : status,
                empty || battle.Dual || battle.Boomerang ? 15 : reserve > 0 ? 18 : 21, boosted ? RhythmLane.BoostBlue : battle.Ammo <= battle.Capacity / 6 ? Gold : White);

            Fill(127, y + 62, 134, 29, Ink);
            string swap = battle.Shotgun ? "Q   " + WeaponName(battle.Primary) : "Q   ДРОБОВИК";
            Label(138, y + 62, 120, 29, battle.CanSwitch ? swap : "АВТОПОДБОР", 12, Muted);

            if (!battle.Unarmed)
            {
                Fill(127, y + 93, 134, 22, Ink);
                Label(138, y + 93, 120, 22, "F   БРОСОК", 12, Muted);
                Fill(127, y + 117, 134, 22, Ink);
                Label(138, y + 117, 120, 22, "1 ПУЛ.   3 ПИСТ.", 12, Muted);
                Fill(127, y + 141, 134, 22, Ink);
                Label(138, y + 141, 120, 22, "4 ГРАН.   5 БУМ.", 12, Muted);
            }

            float right = width - 179;
            Fill(right, 14, 165, 58, Ink);
            Label(right + 12, 19, 71, 18, "УБИТО", 11, Muted);
            Label(right + 12, 37, 71, 29, battle.Kills.ToString(), 21, White);
            Label(right + 84, 19, 74, 18, "ОСТАЛОСЬ", 11, Muted);
            Label(right + 84, 37, 74, 29, double.IsInfinity(left) ? "—" : Clock(left), 20, Mint);

            Fill(right, 76, 165, 34, Ink);
            Label(right + 12, 78, 92, 22, $"ВОЛНА {battle.Wave}", 13, White);
            Label(right + 94, 78, 59, 22, $"{battle.BeatsLeft} / {ArenaBattle.WaveBeats}", 13, Gold, TextAnchor.MiddleRight);
            for (int i = 0; i < ArenaBattle.WaveBeats; i++)
                Fill(right + 12 + i * 9, 102, 6, 3, i < battle.BeatsLeft ? Gold : Panel);

            if (battle.Phase != SongPhase.None)
            {
                string phaseName = battle.Phase switch
                {
                    SongPhase.Intro => "ВСТУПЛЕНИЕ",
                    SongPhase.Chorus => "ПРИПЕВ",
                    SongPhase.Verse => "КУПЛЕТ",
                    SongPhase.Break => "ПЕРЕДЫШКА",
                    SongPhase.Climax => "КУЛЬМИНАЦИЯ",
                    _ => ""
                };
                Fill(right, 112, 165, 25, Ink);
                Label(right + 12, 112, 145, 25, phaseName, 12, Mint);
            }

            if (battle.BossIncoming || battle.BossAlive)
            {
                float w = Mathf.Min(330, width - 48);
                float leftEdge = (width - w) / 2;
                float top = width < 890 ? height - 61 : 14;
                Color tint = battle.BossCharging ? Pink : Gold;
                Fill(leftEdge, top, w, 46, Ink);
                string title = battle.BossIncoming ? "ГРОМКОГОВОРИТЕЛЬ   /   ВЫХОД" :
                    battle.BossCharging ? "ГРОМКОГОВОРИТЕЛЬ   /   ВОЛНА!" : "ГРОМКОГОВОРИТЕЛЬ";
                Label(leftEdge + 12, top + 3, w - 24, 24, title, 13, tint);
                if (battle.BossAlive)
                {
                    Label(leftEdge + w - 70, top + 3, 58, 24, battle.BossHP.ToString(), 14, White, TextAnchor.MiddleRight);
                    Fill(leftEdge + 12, top + 30, w - 24, 6, Panel);
                    Fill(leftEdge + 12, top + 30, (w - 24) * battle.BossHP / battle.BossMaxHP, 6, tint);
                }
                Vector2 boss = ScreenPoint(view, battle.BossPosition, scale);
                if (boss.x < 0 || boss.y < 0 || boss.x > width || boss.y > height)
                {
                    float bx = Mathf.Clamp(boss.x, 33, width - 33);
                    float by = Mathf.Clamp(boss.y, 13, height - 13);
                    Fill(bx - 30, by - 11, 60, 22, Ink);
                    Label(bx - 30, by - 11, 60, 22, "БОСС", 12, tint, TextAnchor.MiddleCenter);
                }
            }

            // Dash charges under the player.
            Vector2 hero = ScreenPoint(view, player.position, scale);
            float py = Mathf.Min(height - 14, hero.y + Screen.height / scale * .054f);
            for (int i = 0; i < battle.MaxDashes; i++)
            {
                float px = hero.x - 5 - (battle.MaxDashes - 1) * 7 + i * 14;
                Color tint = i < battle.Charges ? Mint : new Color32(85, 88, 121, 255);
                for (int k = 0; k < 5; k++)
                {
                    Fill(px + k - 1, py + k - 1, 7, 3, Ink);
                    Fill(px + k - 1, py + 7 - k, 7, 3, Ink);
                }
                for (int k = 0; k < 5; k++)
                {
                    Fill(px + k, py + k, 5, 1, tint);
                    Fill(px + k, py + 8 - k, 5, 1, tint);
                }
            }

            if (battle.HasPickup)
            {
                Rect previousLabel = default;
                for (int i = 0; i < battle.Pickups.Count; i++)
                {
                    var item = battle.Pickups[i];
                    if (!item.Visible) continue;
                    Vector2 pos = ScreenPoint(view, item.Position, scale);
                    int reward = item.bonus > 0 ? item.bonus : battle.AmmoReward(item.kind);
                    bool shotgun = item.kind == PrototypeArena.WeaponKind.Shotgun;
                    bool dual = item.kind == PrototypeArena.WeaponKind.DualPistols;
                    string name = WeaponName(item.kind);
                    float x = Mathf.Clamp(pos.x - 65, 8, width - 138);
                    float top = Mathf.Clamp(pos.y - 72, battle.Phase == SongPhase.None ? 118 : 142, height - 38);
                    var label = new Rect(x, top, 130, 25);
                    if (i > 0 && label.Overlaps(previousLabel))
                        label.y += top + 55 < height ? 28 : -28;
                    previousLabel = label;
                    Color tint = item.kind == WeaponKind.Grenade ? Gold :
                        item.kind == WeaponKind.Boomerang ? new Color32(117, 191, 255, 255) : shotgun ? new Color32(255, 146, 53, 255) : dual ? new Color32(255, 119, 200, 255) : Mint;
                    Fill(x, label.y, 130, 25, Ink);
                    Fill(x, label.y, 3, 25, tint);
                    Label(x, label.y, 130, 25, reward > 0 ? $"{name} +{reward}" : name, 13,
                        tint, TextAnchor.MiddleCenter);
                }
            }
            GUI.matrix = saved;
            GUI.color = previous;
        }

        static (string title, string line1, string line2) Card(Upgrade id) => id switch
        {
            Upgrade.Pierce => ("Сквозной бит", "Пули на Perfect проходят", "сквозь всех врагов."),
            Upgrade.Echo => ("Эхо", "Каждый пятый Perfect", "повторяет залп бесплатно."),
            Upgrade.Leech => ("Вампиризм", "Каждый десятый Perfect", "восстанавливает 1 HP."),
            Upgrade.Overdrive => ("Перегрузка", "«Бог BPM» длится", "4 секунды вместо 3."),
            Upgrade.Bounce => ("Рикошет", "Пули один раз отскакивают", "от стены арены."),
            Upgrade.Heavy => ("Тяжёлый металл", "Бросок оружия наносит", "вдвое больше урона."),
            Upgrade.Dash => ("Второе дыхание", "Два заряда рывка", "вместо одного."),
            _ => ("Экономия", "Шанс сохранить патрон", "при Perfect — 25%.")
        };

        public void Ready(int number, double lead)
        {
            Color previous = GUI.color;
            float x = Screen.width * .5f - 115;
            float y = Screen.height * .28f;
            Fill(x, y, 230, 44, Ink);
            int count = Mathf.Clamp(Mathf.CeilToInt((float)(lead - .36) / .42f), 1, 3);
            Label(x, y, 230, 44, $"АРЕНА {number}     /     {count}", 21, Mint, TextAnchor.MiddleCenter);
            GUI.color = previous;
        }

        public int Cards(RunBuild build, string track)
        {
            var saved = GUI.matrix;
            Color previous = GUI.color;
            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 500f, 1.65f);
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width / 2f - 450 * scale,
                Screen.height / 2f - 222 * scale, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            bool paint = Event.current.type == EventType.Repaint;
            int picked = -1;
            if (paint)
            {
                Fill(-Screen.width / scale, -Screen.height / scale, 2 * Screen.width / scale,
                    2 * Screen.height / scale, new Color(.015f, .018f, .055f, .93f));
                Label(0, 0, 900, 28, $"BEAT//BRAIN      /      АРЕНА  {build.Owned.Count + 1} ИЗ {RunBuild.Length}      /      {track}", 15, Mint);
                Label(0, 32, 900, 50, "Выбери улучшение", 35, White);
                Label(0, 85, 900, 26, "Карта действует до конца забега. После выбора начнётся отсчёт.", 16, Muted);
            }
            for (int i = 0; i < 3; i++)
            {
                int x = i * 306;
                var area = new Rect(x, 135, 288, 185);
                bool hover = area.Contains(Event.current.mousePosition);
                if (paint)
                {
                    var card = Card(build.Choices[i]);
                    Color accent = i == 0 ? Mint : i == 1 ? Gold : Pink;
                    Fill(x, 135, 288, 185, hover ? accent : Panel);
                    Fill(x + 2, 140, 284, 178, hover ? Panel : Ink);
                    Label(x + 19, 151, 244, 30, $"[ {i + 1} ]", 16, accent);
                    Label(x + 19, 187, 252, 37, card.title, 24, White);
                    Label(x + 19, 237, 252, 26, card.line1, 16, Muted);
                    Label(x + 19, 263, 252, 26, card.line2, 16, Muted);
                }
                if (GUI.Button(area, GUIContent.none, GUIStyle.none)) picked = i;
            }
            if (paint)
            {
                if (build.Owned.Count > 0)
                {
                    Label(0, 344, 900, 25, "В БИЛДЕ", 13, Mint);
                    for (int i = 0; i < build.Owned.Count; i++)
                        Label(i * 180, 369, 180, 26, Card(build.Owned[i]).title, 16, White);
                }
                Label(0, 414, 900, 28, "ЛКМ или 1 / 2 / 3    Выбрать                  ESC    Выйти в тренировку", 15, Muted);
            }
            GUI.matrix = saved;
            GUI.color = previous;
            return picked;
        }

        public void Results(bool won, int hp, int kills, int damage, RunBuild build, string bossResult, string track)
        {
            var saved = GUI.matrix;
            Color previous = GUI.color;
            Fill(0, 0, Screen.width, Screen.height, new Color(.02f, .02f, .06f, .83f));
            float scale = Mathf.Min(Screen.width / 580f, Screen.height / 425f, 1.55f);
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f - 266 * scale,
                Screen.height * .5f - 193 * scale, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            bool next = won && build.CanContinue;
            bool cleared = won && build.Owned.Count == RunBuild.Length;
            Color accent = won ? Mint : Pink;
            Fill(0, 0, 532, 386, Ink);
            Fill(0, 0, 532, 4, accent);
            Label(28, 20, 480, 20, "BEAT//BRAIN     /     " + track + (build.Owned.Count > 0 ? $"     /     {build.Owned.Count} ИЗ {RunBuild.Length}" : ""), 13, Muted);
            Label(28, 43, 480, 48, cleared ? "Забег пройден" : won ? "Арена пройдена" : "Поражение", 33, accent);
            void Stat(int column, string name, string value)
            {
                int x = 28 + column * 162;
                Fill(x, 104, 152, 74, Panel);
                Label(x + 13, 110, 132, 24, name, 12, Muted);
                Label(x + 13, 133, 132, 37, value, 25, White);
            }
            Stat(0, "ЗДОРОВЬЕ", $"{hp} / 100");
            Stat(1, "УБИТО", kills.ToString());
            Stat(2, "МАКС. КОМБО", $"×{best}");
            void Row(int x, int y, string name, int count, Color tint)
            {
                Label(x, y, 164, 29, name, 15, tint);
                Label(x + 163, y, 60, 29, count.ToString(), 17, White, TextAnchor.MiddleRight);
            }
            Row(28, 196, "PERFECT", perfect, Mint);
            Row(28, 228, "GREAT", great, new Color32(170, 247, 105, 255));
            Row(28, 260, "MISS", missed, Pink);
            int total = perfect + great + missed;
            string accuracy = total == 0 ? "—" : $"{100f * (perfect + great) / total:0.#}%";
            Label(279, 196, 223, 29, "В ритм", 15, Muted);
            Label(412, 196, 90, 29, accuracy, 17, White, TextAnchor.MiddleRight);
            Row(279, 228, "Всего оценок", total, Muted);
            Row(279, 260, "Получено урона", damage, Muted);
            Row(28, 286, "Бог BPM", activations, Gold);
            Label(279, 286, 223, 29, bossResult, 15, Gold);
            Fill(28, 316, 476, 1, Panel);
            Label(0, 317, 532, 28, next ? "ENTER    Выбрать улучшение" : "ENTER    Новый забег", 17, accent, TextAnchor.MiddleCenter);
            Label(0, 348, 532, 24, next ? "Следующая арена      ENTER   тот же трек      F2   80 BPM      F9   CMH" : "F1   Тренировка        F2   80 BPM        F9   CMH", 13, Muted, TextAnchor.MiddleCenter);
            GUI.matrix = saved;
            GUI.color = previous;
        }
    }
}
