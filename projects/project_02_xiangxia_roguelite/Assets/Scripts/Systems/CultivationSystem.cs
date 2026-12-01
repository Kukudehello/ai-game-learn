using System;
using System.Collections.Generic;
using UnityEngine;

// 功法修炼层数系统（策划书 v0.4 第 4、5 节，提前开发的纯逻辑层）。
// 规则：0-9 层；死亡归零；6 层及以上死亡后保留；3/6/9 层特殊强化；
// 高级地图经验加成；功法阶位升层经验不同；同时最多带 3 本。
// 本文件只做数据和算法，不接入 GameBootstrap 的玩法循环，避免提前改核心玩法。

namespace Xiangxia.Greybox
{
    public enum ArtTier { Low, Mid, High }

    [Serializable]
    public class CultivationState
    {
        public string BookId;
        public int Level;
        public float Exp;

        public CultivationState(string bookId)
        {
            BookId = bookId;
            Level = 0;
            Exp = 0f;
        }
    }

    public static class CultivationSystem
    {
        public const int MaxLevel = 9;
        public const int PreserveLevel = 6;
        public const int CarryLimit = 3;
        public static readonly int[] StrengthenLevels = { 3, 6, 9 };

        // 功法阶位基础升级经验：高阶功法难练但上限高
        public static float TierBaseExp(ArtTier tier)
        {
            switch (tier)
            {
                case ArtTier.Low: return 100f;
                case ArtTier.Mid: return 180f;
                case ArtTier.High: return 300f;
                default: return 100f;
            }
        }

        // 地图等级经验系数：渊6/宗6 → 1.8，天宫9 → 2.5
        // 用查表而非公式，方便以后单独调某一层
        public static float MapExpCoefficient(int mapLevel)
        {
            switch (mapLevel)
            {
                case 1: return 1.0f;   // 村
                case 3: return 1.3f;   // 族
                case 6: return 1.8f;   // 渊 / 宗
                case 9: return 2.5f;   // 天宫
                default: return 1.0f + Mathf.Min(mapLevel, 9) * 0.1f;
            }
        }

        // 升到下一层所需经验：阶位基础值 × 层数系数（递增，避免后期升级过快）
        public static float ExpToNext(ArtTier tier, int currentLevel)
        {
            if (currentLevel >= MaxLevel) return float.PositiveInfinity;
            float levelFactor = 1f + currentLevel * 0.5f;
            return TierBaseExp(tier) * levelFactor;
        }

        // 获得经验：基础经验 × 地图等级系数
        public static void GainExp(CultivationState state, float baseExp, int mapLevel)
        {
            if (state == null || state.Level >= MaxLevel) return;
            state.Exp += Mathf.Max(0f, baseExp) * MapExpCoefficient(mapLevel);
        }

        // 消费经验升级，可能连升多层。返回实际升了几级。
        public static int TryLevelUp(CultivationState state, ArtTier tier)
        {
            if (state == null) return 0;
            int gained = 0;
            while (state.Level < MaxLevel)
            {
                float need = ExpToNext(tier, state.Level);
                if (state.Exp < need) break;
                state.Exp -= need;
                state.Level++;
                gained++;
            }
            if (state.Level >= MaxLevel) state.Exp = 0f;
            return gained;
        }

        public static bool HasStrengthen(int level)
        {
            return Array.IndexOf(StrengthenLevels, level) >= 0;
        }

        // 功法层数带来的伤害倍率：每层 +5%，3/6/9 强化节点额外加成。
        // 0 层 = 1.0，不影响基础数值，保证切换到倍率模式时底层数值不跳变。
        // 3层=1.25 / 6层=1.50 / 9层=1.80（满级接近翻倍）。
        public static float TotalMultiplier(int level)
        {
            int lv = Mathf.Clamp(level, 0, MaxLevel);
            float perLevel = 1f + lv * 0.05f;
            float node = 0f;
            if (lv >= 9) node = 0.35f;
            else if (lv >= 6) node = 0.20f;
            else if (lv >= 3) node = 0.10f;
            return perLevel + node;
        }

        // 6 层及以上死亡后保留，加入解锁池
        public static List<string> SettleDeath(IEnumerable<CultivationState> states)
        {
            var preserved = new List<string>();
            if (states == null) return preserved;
            foreach (var s in states)
                if (s != null && s.Level >= PreserveLevel)
                    preserved.Add(s.BookId);
            return preserved;
        }

        // 同时最多带 3 本，超出拒绝
        public static bool CanCarry(ICollection<string> carried, string bookId)
        {
            if (carried == null || string.IsNullOrEmpty(bookId)) return false;
            if (carried.Contains(bookId)) return true;
            return carried.Count < CarryLimit;
        }
    }
}
