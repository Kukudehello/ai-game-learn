using System.Collections.Generic;

// 关卡分层（策划书 v0.4 第 6 节）：渊6/村1/族3/宗6/天宫9，中间过渡。
// 灰盒按"村→族→渊→宗→天宫"线性推进验证，清场后手动进下一层；
// 不做分支路线和过渡小地图，那是正式版范围。

namespace Xiangxia.Greybox
{
    public class LevelDef
    {
        public string Id;
        public string Name;
        public int Level;      // 经验系数用的等级
        public int EnemyCount; // 该层刷几只

        public LevelDef(string id, string name, int level, int enemyCount)
        {
            Id = id; Name = name; Level = level; EnemyCount = enemyCount;
        }
    }

    public static class LevelSystem
    {
        private static readonly List<LevelDef> _levels = new List<LevelDef>
        {
            new LevelDef("village", "村", 1, 3),
            new LevelDef("clan", "族", 3, 4),
            new LevelDef("abyss", "渊", 6, 5),
            // 宗与渊同用阴兵；只数 5→7 是 L7 调平的结果：玩家到这里功法已到 6 层左右、
            // 单只 45 血只够 2-3 下，靠只数拉开压力，否则第 4 层会掉到比第 3 层还轻松。
            new LevelDef("sect", "宗", 6, 7),
            new LevelDef("palace", "天宫", 9, 6)
        };

        public static IReadOnlyList<LevelDef> Levels => _levels;

        public static LevelDef Get(int index)
        {
            if (index < 0 || index >= _levels.Count) return null;
            return _levels[index];
        }

        public static int Count => _levels.Count;

        // 推进到下一层，已到顶层返回 null（灰盒里表示通关）。
        public static LevelDef Next(int index)
        {
            return Get(index + 1);
        }

        // 敌人数量随层级上升；具体敌人种类由 CombatSystem.PickEnemyId(level) 决定。
        public static int EnemyCountFor(int index)
        {
            var def = Get(index);
            return def == null ? 0 : def.EnemyCount;
        }
    }
}
