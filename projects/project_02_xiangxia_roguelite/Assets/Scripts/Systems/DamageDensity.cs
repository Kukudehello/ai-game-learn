using UnityEngine;

// 破坏密度算法：策划书 v0.4 第 3 节的核心。
// 破坏密度 = 有效伤害 / max(攻击面积, 最小面积阈值)
// 可破坏条件 = 破坏密度 >= 地形坚度
// 最小面积阈值必须有，否则点状攻击面积趋近 0 时密度虚高到破坏一切。

namespace Xiangxia.Greybox
{
    public static class DamageDensity
    {
        // 灰盒常量：面积按覆盖 Tile 格数计算（策划书推断方案）
        public const float MinArea = 1f;

        // 攻击覆盖格数 = 招式面积 × 全局距离系数，最小 1 格。命中/破坏/轨迹统一用它，避免各处不一致。
        public static int ReachCells(float moveArea)
        {
            return Mathf.Max(1, Mathf.RoundToInt(moveArea * GreyboxVisual.AttackReachScale));
        }

        public struct Result
        {
            public float EffectiveDamage;
            public float Area;
            public float Density;
            public bool CanBreak;
        }

        public static Result Evaluate(WeaponDef weapon, MoveDef move, MindDef[] minds)
        {
            float flatBonus = 0f;
            int areaDelta = 0;
            if (minds != null)
                foreach (var m in minds)
                {
                    if (m == null) continue;
                    flatBonus += m.FlatDamageBonus;   // 心法加法叠加
                    areaDelta += m.AreaDelta;         // 缩面积心法提高劲压
                }

            float damage = (weapon.BaseDamage + flatBonus) * move.DamageMultiplier;
            float area = Mathf.Max((float)move.CoverCells + areaDelta, MinArea);
            float density = damage / area;

            return new Result
            {
                EffectiveDamage = damage,
                Area = area,
                Density = density,
                CanBreak = false // 由调用方按地形坚度判定
            };
        }

        public static bool CanBreak(Result r, float terrainHardness)
        {
            return r.Density >= terrainHardness;
        }

        // 倍率模式（策划书 v0.5 伤害构成，暂不切默认）：
        // 武器给基础攻击力，招式/心法/功法层数只给倍率。心法倍率连乘，不是加法。
        // artBookMultiplier/levelMultiplier 预留给功法层和 3/6/9 强化节点，当前传 1f。
        public static Result EvaluateMultiplier(WeaponDef weapon, MoveDef move, MindDef[] minds,
            float artBookMultiplier = 1f, float levelMultiplier = 1f)
        {
            float mindMult = 1f;
            int areaDelta = 0;
            if (minds != null)
                foreach (var m in minds)
                {
                    if (m == null) continue;
                    mindMult *= m.DamageMultiplier;  // 连乘，体现倍率叠加
                    areaDelta += m.AreaDelta;
                }

            float damage = weapon.BaseDamage * move.DamageMultiplier * mindMult
                           * artBookMultiplier * levelMultiplier;
            float area = Mathf.Max((float)move.CoverCells + areaDelta, MinArea);

            return new Result
            {
                EffectiveDamage = damage,
                Area = area,
                Density = damage / area,
                CanBreak = false
            };
        }
    }
}
