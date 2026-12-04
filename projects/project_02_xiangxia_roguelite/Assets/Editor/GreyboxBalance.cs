using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Xiangxia.Greybox;

namespace Xiangxia.Greybox.Editor
{
    // L7《调平》：只读的难度曲线估算器。
    // 不改任何玩法逻辑，只把「每层要打几下、贴身会掉多少血」按同一套公式摆出来，
    // 让数值调整有数字依据，而不是靠手感猜。
    //
    // 模型（刻意写死，改了要在这里说明）：
    //   玩家：青锋剑 + 第一招横斩 + 默认心法 大力（开局 InitDefaultLoadout 就是这一个）
    //   输出：2 击/秒（人手连按空格的合理上限；代码里没有攻击冷却，故只能假设）
    //   承压：同一时间 1 只贴身，dps = 攻击力 / 攻击间隔；
    //         「走位占空 60%」= 边打边退、有一半时间在攻击距离外
    //   层数：按「本层击杀经验 + 每次攻击 20 经验 × 地图系数」自然累计，用真实公式升级
    public static class GreyboxBalance
    {
        private const float PlayerAttacksPerSecond = 2f;
        private const float ContactDuty = 0.6f;    // 贴身占空：真实游玩会走位打断
        private const float ExpPerAttack = 20f;

        public class Row
        {
            public int Index;
            public string LayerName;
            public string EnemyName;
            public int Count;
            public float EnemyHp;
            public float TotalHp;
            public float EnemyDpsPerSecond;
            public int LevelAtStart;
            public float PerHit;
            public int Hits;
            public float ClearSeconds;
            public float LossFull;      // 全程贴身
            public float LossDuty;      // 走位占空 60%
            public float LossPercent;   // 相对 100 血的百分比（走位占空）
        }

        public static List<Row> Compute()
        {
            var rows = new List<Row>();
            var weapon = GameDatabase.Weapons["sword"];
            var move = GameDatabase.Moves["slashi"];
            var minds = new[] { GameDatabase.Minds["power"] };
            var state = new CultivationState("book_sword");
            var book = GameDatabase.ArtBooks["book_sword"];

            for (int i = 0; i < LevelSystem.Count; i++)
            {
                var lv = LevelSystem.Get(i);
                string enemyId = CombatSystem.PickEnemyId(lv.Level);
                var enemy = GameDatabase.Enemies[enemyId];

                var row = new Row
                {
                    Index = i,
                    LayerName = lv.Name,
                    EnemyName = enemy.Name,
                    Count = lv.EnemyCount,
                    EnemyHp = enemy.MaxHp,
                    EnemyDpsPerSecond = enemy.AttackDamage / Mathf.Max(0.01f, enemy.AttackCooldown),
                    LevelAtStart = state.Level
                };
                row.TotalHp = enemy.MaxHp * lv.EnemyCount;

                float levelMult = CultivationSystem.TotalMultiplier(state.Level);
                var dmg = DamageDensity.Evaluate(weapon, move, minds, 1f, levelMult);
                row.PerHit = dmg.EffectiveDamage;
                row.Hits = Mathf.CeilToInt(row.TotalHp / Mathf.Max(0.01f, row.PerHit));
                row.ClearSeconds = row.Hits / PlayerAttacksPerSecond;
                row.LossFull = row.ClearSeconds * row.EnemyDpsPerSecond;
                row.LossDuty = row.LossFull * ContactDuty;
                row.LossPercent = row.LossDuty / CombatSystem.PlayerMaxHp * 100f;

                // 自然成长：本层的攻击经验 + 击杀经验，走真实升级公式
                CultivationSystem.GainExp(state, row.Hits * ExpPerAttack, lv.Level);
                CultivationSystem.GainExp(state, lv.EnemyCount * CombatSystem.KillExp(enemy, lv.Level), lv.Level);
                CultivationSystem.TryLevelUp(state, book.Tier);

                rows.Add(row);
            }
            return rows;
        }

        [MenuItem("Tools/Greybox/Balance Report")]
        public static void Run()
        {
            var rows = Compute();
            var lines = new List<string>
            {
                "=== L7 难度曲线估算（只读模型，不改玩法）===",
                $"模型：青锋剑+横斩+大力 | {PlayerAttacksPerSecond:0.#} 击/秒 | 贴身占空 {ContactDuty:P0} | 玩家血 {CombatSystem.PlayerMaxHp:0}",
                "",
                "层   敌人   只数  单只血  总血   敌人DPS  层数  每击   需击  秒    掉血(贴身)  掉血(占空)  占比"
            };
            foreach (var r in rows)
            {
                lines.Add(string.Format(
                    "{0}  {1,-4} {2,4} {3,7:0.#} {4,7:0.#} {5,8:0.0} {6,4} {7,6:0.0} {8,5} {9,5:0.0} {10,10:0.0} {11,11:0.0} {12,6:0.0}%",
                    r.LayerName, r.EnemyName, r.Count, r.EnemyHp, r.TotalHp, r.EnemyDpsPerSecond,
                    r.LevelAtStart, r.PerHit, r.Hits, r.ClearSeconds, r.LossFull, r.LossDuty, r.LossPercent));
            }

            lines.Add("");
            lines.Add("判读：占比 <10% 偏白给；10–25% 轻松；25–45% 有压力；45–75% 硬；>75% 接近必死。");
            lines.Add("曲线应当单调不减；某一层跳变过大说明该层敌种或数量换挡太硬。");

            string text = string.Join("\n", lines);
            Debug.Log(text);
            string outPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "balance_report.txt");
            File.WriteAllText(outPath, text, System.Text.Encoding.UTF8);
        }
    }
}
