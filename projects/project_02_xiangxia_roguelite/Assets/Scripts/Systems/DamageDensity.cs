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

        // L3《同源》：全项目**只有这一个**伤害公式。
        // 武器给基础，招式/心法/功法层数只给倍率；心法之间连乘，不是加法。
        //
        // 为什么删掉旧的加法版本：两套口径并存时，HUD 可以显示一套、结算走另一套，
        // 数值一改就打架，而且没人说得清哪个是准的。加法版留着「供对照」的代价
        // 是以后每次改数值都要想「另一条路会不会被谁用上」——不值得。
        // 现在只有一个实现，`GreyboxSelfTest` 用反射盯着它（见「只有一条伤害公式」断言）。
        public static Result Evaluate(WeaponDef weapon, MoveDef move, MindDef[] minds,
            float artBookMultiplier = 1f, float levelMultiplier = 1f)
        {
            float mindMult = 1f;
            int areaDelta = 0;
            if (minds != null)
                foreach (var m in minds)
                {
                    if (m == null) continue;
                    mindMult *= m.DamageMultiplier;   // 连乘，体现倍率叠加
                    areaDelta += m.AreaDelta;         // 缩面积心法提高劲压
                }

            float damage = weapon.BaseDamage * move.DamageMultiplier * mindMult
                           * artBookMultiplier * levelMultiplier;
            float area = Mathf.Max((float)move.CoverCells + areaDelta, MinArea);

            return new Result
            {
                EffectiveDamage = damage,
                Area = area,
                Density = damage / area,
                CanBreak = false // 由调用方按地形坚度判定
            };
        }

        public static bool CanBreak(Result r, float terrainHardness)
        {
            return r.Density >= terrainHardness;
        }
    }
}
