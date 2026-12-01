using System.Collections.Generic;
using UnityEngine;

// 心法插拔（策划书 2.6）：载体 + 可插内容的核心玩法，灰盒之前心法写死在功法数据里，玩家插不了。
// 规则：
// - 功法 4 槽、身法 2 槽，各插各的；同一心法要两边生效需两份库存。
// - 通用(Both)两边都能装；专用(Book/Art)只能装一边；互斥(Both + OppositePenalty)装一边加强该系统、削弱另一系统。
// 纯逻辑，不依赖 GameObject，供自测覆盖。

namespace Xiangxia.Greybox
{
    public class MindLoadout
    {
        public const int BookSlots = 4;
        public const int ArtSlots = 2;

        private readonly Dictionary<string, int> _inventory = new Dictionary<string, int>();
        private readonly List<string> _book = new List<string>();
        private readonly List<string> _art = new List<string>();

        public IReadOnlyList<string> Book => _book;
        public IReadOnlyList<string> Art => _art;
        public IReadOnlyDictionary<string, int> Inventory => _inventory;

        public MindLoadout()
        {
            // 起始库存：每种一份；重力多给一份，方便验证"同一心法两边生效需两份"。
            foreach (var kv in GameDatabase.Minds)
                _inventory[kv.Key] = 1;
            _inventory["gravity"] = 2;
        }

        public int Owned(string mindId)
        {
            return _inventory.TryGetValue(mindId, out var n) ? n : 0;
        }

        private int Used(string mindId)
        {
            int n = 0;
            foreach (var id in _book) if (id == mindId) n++;
            foreach (var id in _art) if (id == mindId) n++;
            return n;
        }

        public int Available(string mindId)
        {
            return Owned(mindId) - Used(mindId);
        }

        public static bool CanPlace(MindDef mind, MindSlot target)
        {
            if (mind == null) return false;
            return mind.Slot == MindSlot.Both || mind.Slot == target;
        }

        // 返回是否装上。失败原因：心法不存在/槽位不允许/库存不够/槽已满。
        public bool Equip(string mindId, MindSlot target)
        {
            if (!GameDatabase.Minds.TryGetValue(mindId, out var mind)) return false;
            if (!CanPlace(mind, target)) return false;
            if (Available(mindId) <= 0) return false;

            var slots = target == MindSlot.Book ? _book : _art;
            int cap = target == MindSlot.Book ? BookSlots : ArtSlots;
            if (slots.Count >= cap) return false;

            slots.Add(mindId);
            return true;
        }

        public bool Unequip(string mindId, MindSlot target)
        {
            var slots = target == MindSlot.Book ? _book : _art;
            return slots.Remove(mindId);
        }

        public void Clear()
        {
            _book.Clear();
            _art.Clear();
        }

        // 功法槽里生效的心法，喂给 DamageDensity.EvaluateMultiplier。
        public List<MindDef> BookMinds()
        {
            var result = new List<MindDef>();
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) result.Add(m);
            return result;
        }

        // 身法槽里生效的心法，喂给 MovementArtDef.TotalDistanceBonus。
        public List<MindDef> ArtMinds()
        {
            var result = new List<MindDef>();
            foreach (var id in _art)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) result.Add(m);
            return result;
        }

        // 功法倍率：功法槽心法连乘；互斥心法若装在身法槽，按 OppositePenalty 削弱招式。
        public float BookMultiplier()
        {
            float mult = 1f;
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) mult *= m.DamageMultiplier;
            foreach (var id in _art)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting)
                    mult *= Mathf.Max(0f, 1f - m.OppositePenalty);
            return mult;
        }

        // 身法位移加成：身法槽心法求和；互斥心法若装在功法槽，按 OppositePenalty 削弱身法。
        public float ArtDistanceBonus()
        {
            float bonus = 0f;
            foreach (var id in _art)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) bonus += m.MoveDistanceBonus;
            int conflictingInBook = 0;
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting)
                    conflictingInBook++;
            if (conflictingInBook > 0)
            {
                float penalty = 0f;
                foreach (var id in _book)
                    if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting)
                        penalty = Mathf.Max(penalty, m.OppositePenalty); // 多个互斥取最强惩罚，不做叠加
                bonus *= Mathf.Max(0f, 1f - penalty);
            }
            return bonus;
        }

        // 互斥心法装在身法槽时对招式的削弱系数（默认 1 不削）。
        // EvaluateMultiplier 会从 minds 连乘心法倍率，所以这里只给"跨槽惩罚"，避免重复计算。
        public float ConflictingPenaltyOnBook()
        {
            float penalty = 0f;
            bool found = false;
            foreach (var id in _art)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting)
                {
                    found = true;
                    penalty = Mathf.Max(penalty, m.OppositePenalty);
                }
            return found ? Mathf.Max(0f, 1f - penalty) : 1f;
        }

        // 供 HUD 显示互斥提示：装上互斥心法时明确告诉玩家削弱了哪边。
        public string ConflictHint()
        {
            var hints = new List<string>();
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting && m.OppositePenalty > 0f)
                    hints.Add($"{m.Name}装功法槽 → 身法×{1f - m.OppositePenalty:F2}");
            foreach (var id in _art)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting && m.OppositePenalty > 0f)
                    hints.Add($"{m.Name}装身法槽 → 招式×{1f - m.OppositePenalty:F2}");
            return hints.Count == 0 ? "" : string.Join("; ", hints);
        }
    }
}
