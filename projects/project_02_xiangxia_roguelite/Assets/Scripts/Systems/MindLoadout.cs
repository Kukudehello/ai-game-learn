using System.Collections.Generic;
using UnityEngine;

// 心法插拔（简化版）：心法只插功法槽，身法载体不再承担心法。
// 保留的跨系统影响：功法槽的互斥心法（重力）仍会削弱身法位移，形成取舍。
// 纯逻辑，不依赖 GameObject，供自测覆盖。

namespace Xiangxia.Greybox
{
    public class MindLoadout
    {
        public const int BookSlots = 4;

        private readonly Dictionary<string, int> _inventory = new Dictionary<string, int>();
        private readonly List<string> _book = new List<string>();

        public IReadOnlyList<string> Book => _book;
        public IReadOnlyDictionary<string, int> Inventory => _inventory;

        public MindLoadout()
        {
            // 起始库存：每种一份。份数限制仍在：同一心法想占两个功法槽需要两份。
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
            return n;
        }

        public int Available(string mindId)
        {
            return Owned(mindId) - Used(mindId);
        }

        // 身法不再插心法，只有功法槽可用。
        public static bool CanPlace(MindDef mind, MindSlot target)
        {
            if (mind == null) return false;
            if (target != MindSlot.Book) return false;
            return mind.Slot == MindSlot.Both || mind.Slot == MindSlot.Book;
        }

        // 返回是否装上。失败原因：心法不存在/槽位不允许/库存不够/槽已满。
        public bool Equip(string mindId, MindSlot target)
        {
            if (!GameDatabase.Minds.TryGetValue(mindId, out var mind)) return false;
            if (!CanPlace(mind, target)) return false;
            if (Available(mindId) <= 0) return false;
            if (_book.Count >= BookSlots) return false;

            _book.Add(mindId);
            return true;
        }

        public bool Unequip(string mindId, MindSlot target)
        {
            if (target != MindSlot.Book) return false;
            return _book.Remove(mindId);
        }

        public void Clear()
        {
            _book.Clear();
        }

        // 功法槽里生效的心法，喂给 DamageDensity.EvaluateMultiplier。
        public List<MindDef> BookMinds()
        {
            var result = new List<MindDef>();
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) result.Add(m);
            return result;
        }

        // 功法倍率：功法槽心法连乘（身法槽已取消，不再有跨槽削招式）。
        public float BookMultiplier()
        {
            float mult = 1f;
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m)) mult *= m.DamageMultiplier;
            return mult;
        }

        // 功法槽互斥心法对身法的削弱系数（默认 1 不削）。多个互斥取最强，不叠加。
        public float ArtPenaltyMultiplier()
        {
            float penalty = 0f;
            bool found = false;
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting)
                {
                    found = true;
                    penalty = Mathf.Max(penalty, m.OppositePenalty);
                }
            return found ? Mathf.Max(0f, 1f - penalty) : 1f;
        }

        // 身法位移 = 载体固定加成 × 功法槽互斥削弱。
        public float ArtDistanceBonus(float fixedBonus)
        {
            return fixedBonus * ArtPenaltyMultiplier();
        }

        // HUD 提示：功法槽的互斥心法削弱了身法。
        public string ConflictHint()
        {
            var hints = new List<string>();
            foreach (var id in _book)
                if (GameDatabase.Minds.TryGetValue(id, out var m) && m.Type == MindType.Conflicting && m.OppositePenalty > 0f)
                    hints.Add($"{m.Name}装功法槽 → 身法×{1f - m.OppositePenalty:F2}");
            return hints.Count == 0 ? "" : string.Join("; ", hints);
        }
    }
}
