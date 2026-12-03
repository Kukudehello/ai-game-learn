using UnityEngine;

// 战斗纯逻辑（完整灰盒 v0.13）：命中判定、伤害结算、击杀经验、层级选敌。
// 全部是静态函数，不依赖 GameObject，供自测覆盖；实际表现由 EnemyController/GameBootstrap 驱动。

namespace Xiangxia.Greybox
{
    public static class CombatSystem
    {
        public const float PlayerMaxHp = 100f;
        public const float RowTolerance = 0.6f;   // 横板灰盒：同一行才算命中
        public const float PointTolerance = 1.5f; // 点状招式命中半径：够打贴脸敌人，仍小于横斩覆盖范围

        // 取该层级能出的敌人。层级按村1/族3/渊宗6/天宫9。
        public static string PickEnemyId(int mapLevel)
        {
            if (mapLevel >= 9) return "enemy_star";
            if (mapLevel >= 6) return "enemy_soldier";
            if (mapLevel >= 3) return "enemy_wolf";
            return "enemy_clay";
        }

        // 横斩=一条水平带；刺击=中心附近一点；竖列=一条竖线；圆形=以落点为心的一圈。
        public static bool InAttackRange(float ax, float ay, float tx, float ty,
            DamageShape shape, float reach, int facing)
        {
            float dx = tx - ax;
            float dy = ty - ay;

            // L2：竖列与圆形单独判，不能再复用水平带。
            if (shape == DamageShape.Vertical)
                return Mathf.Abs(dx) <= RowTolerance && Mathf.Abs(dy) <= reach;
            if (shape == DamageShape.Blast)
                return dx * dx + dy * dy <= reach * reach;

            if (Mathf.Abs(ay - ty) > RowTolerance) return false;

            if (shape == DamageShape.Point)
                return Mathf.Abs(dx) <= PointTolerance;

            if (facing > 0) return dx >= -PointTolerance && dx <= reach;
            if (facing < 0) return dx <= PointTolerance && dx >= -reach;
            return Mathf.Abs(dx) <= reach;
        }

        // 8 向命中：fx/fy 为朝向分量（-1/0/1）。斜向放宽到两轴各自容差，
        // 保证「左上/右下」能打到斜对角附近的敌人；纯纵向用纵轴距离判定。
        public static bool InAttackRange8(float ax, float ay, float tx, float ty,
            DamageShape shape, float reach, int fx, int fy)
        {
            float dx = tx - ax;
            float dy = ty - ay;

            // 竖列：横向贴身，纵向按 reach 延伸；朝上/朝下时只算那一侧，不反向穿透身体。
            if (shape == DamageShape.Vertical)
            {
                if (Mathf.Abs(dx) > RowTolerance) return false;
                if (fy != 0) return dy * fy >= -RowTolerance && Mathf.Abs(dy) <= reach;
                return Mathf.Abs(dy) <= reach;
            }
            // 圆形：落点周围的圆，与朝向无关。
            if (shape == DamageShape.Blast)
                return dx * dx + dy * dy <= reach * reach;

            if (shape == DamageShape.Point)
                return Mathf.Abs(dx) <= PointTolerance && Mathf.Abs(dy) <= PointTolerance;

            if (fx != 0 && fy != 0)
                return Mathf.Abs(dx) <= reach && Mathf.Abs(dy) <= RowTolerance + 1f;
            if (fx == 0 && fy != 0)
                return Mathf.Abs(dx) <= RowTolerance && Mathf.Abs(dy) <= reach;
            return InAttackRange(ax, ay, tx, ty, shape, reach, fx);
        }

        // 伤害直接取倍率模式的有效伤害；敌人不设护甲，避免另起一套数值维度。
        public static float ApplyDamage(float currentHp, float damage)
        {
            return currentHp - Mathf.Max(0f, damage);
        }

        public static bool IsDefeated(float hp)
        {
            return hp <= 0f;
        }

        // 击杀经验 = 敌人经验 × 地图等级系数，和功法升级用同一套系数。
        public static float KillExp(EnemyDef enemy, int mapLevel)
        {
            if (enemy == null) return 0f;
            return enemy.ExpReward * CultivationSystem.MapExpCoefficient(mapLevel);
        }

        // 玩家受击：无敌期内不掉血；返回新血量。
        public static float PlayerTakeDamage(float hp, float incoming, bool invulnerable)
        {
            if (invulnerable) return hp;
            return Mathf.Max(0f, hp - Mathf.Max(0f, incoming));
        }

        public static bool PlayerDefeated(float hp)
        {
            return hp <= 0f;
        }
    }
}
