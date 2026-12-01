using System.Collections.Generic;
using UnityEngine;

// 局外进度：死亡后已解锁功法保留，随机三本供重选。
// 灰盒阶段不做功法层数（策划书 v0.4 第 8 节：层数放第二版）。

namespace Xiangxia.Greybox
{
    public class MetaProgression
    {
        private readonly HashSet<string> _unlocked = new HashSet<string>();
        private readonly List<string> _offer = new List<string>();

        public IReadOnlyCollection<string> Unlocked => _unlocked;
        public IReadOnlyList<string> Offer => _offer;

        public MetaProgression()
        {
            // 灰盒起始池：两本已解锁功法（剑诀、长柄诀），验证死亡保留和随机选择。
            _unlocked.Add("book_sword");
            _unlocked.Add("book_staff");
            RollOffer();
        }

        // 返回 true 表示确实是新解锁（之前不在池里），供 HUD 显示"新解锁了哪本"。
        public bool Unlock(string bookId)
        {
            if (!_unlocked.Add(bookId)) return false;
            RollOffer();
            return true;
        }

        // 从解锁池随机抽最多 3 本供重生选择。
        // 灰盒池子小于 3 本时会退化成固定选择，这是预期现象（策划书 4.3）。
        public void RollOffer()
        {
            _offer.Clear();
            var ids = new List<string>(_unlocked);
            for (int i = 0; i < 3 && ids.Count > 0; i++)
            {
                int idx = Random.Range(0, ids.Count);
                _offer.Add(ids[idx]);
                ids.RemoveAt(idx);
            }
        }

        public bool IsUnlocked(string bookId) => _unlocked.Contains(bookId);
    }
}
