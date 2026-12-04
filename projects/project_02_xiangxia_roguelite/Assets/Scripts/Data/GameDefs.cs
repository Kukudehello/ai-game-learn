using System;
using System.Collections.Generic;
using UnityEngine;

// 灰盒数据定义：全部用代码写死，不用外部配置表和素材。
// v0.6：加破坏形状、心法分类、8 心法、身法载体。
// v0.10：加功法→对应武器的优先匹配，供切换功法时自动换武器。
// v0.13：加敌人定义，供完整灰盒战斗循环使用。

namespace Xiangxia.Greybox
{
    public enum WeaponCategory { Sword, Staff, Fist }
    // L2《变法》：四种破坏轮廓。招式靠形状区分，不再只差数值倍率。
    public enum DamageShape { Horizontal, Point, Vertical, Blast }
    public enum MindType { Universal, Exclusive, Conflicting }
    public enum MindSlot { Both, Book, Art } // 可装范围：通用两边/专用单边/互斥两边

    // 形状的中文名：HUD 与验收清单都要给玩家看得懂的词，不要把枚举名印出去。
    public static class ShapeLabel
    {
        public static string Of(DamageShape shape)
        {
            switch (shape)
            {
                case DamageShape.Horizontal: return "横条";
                case DamageShape.Vertical: return "竖列";
                case DamageShape.Blast: return "圆形";
                default: return "点";
            }
        }
    }

    // 灰盒视觉：角色相对地形格缩小，画面更接近 Noita / 死亡细胞的世界占比。
    // 只影响 SpriteRenderer 缩放，不改变格子坐标、移动距离与命中判定。
    public static class GreyboxVisual
    {
        public const float CharacterScale = 0.5f;
        // 地形粒子填满整格（1.0=无间隙），避免地面看起来像浮空碎块；只改贴图像素，不改坐标与判定。
        public const float TerrainPixelScale = 1.0f;
        // 攻击距离缩放：按招式面积的 0.6 倍取格数（最小 1 格），只影响命中 reach/破坏覆盖/轨迹长度。
        // 不改招式定义与伤害数值，避免牵动心法倍率平衡。
        public const float AttackReachScale = 0.6f;
    }

    [Serializable]
    public class WeaponDef
    {
        public string Id;
        public string Name;
        public WeaponCategory Category;
        public float BaseDamage;
        public float ColorR;
        public float ColorG;
        public float ColorB;

        public WeaponDef(string id, string name, WeaponCategory cat, float dmg, Color color)
        {
            Id = id; Name = name; Category = cat; BaseDamage = dmg;
            ColorR = color.r; ColorG = color.g; ColorB = color.b;
        }

        public Color GetColor() => new Color(ColorR, ColorG, ColorB, 1f);
    }

    // 招式：伤害系数 × 覆盖格数；Shape 决定破坏格子怎么排布。
    [Serializable]
    public class MoveDef
    {
        public string Id;
        public string Name;
        public float DamageMultiplier;
        public int CoverCells;
        public DamageShape Shape;
        public WeaponCategory AllowedCategory;
        public bool IsUniversal;

        public MoveDef(string id, string name, float mult, int cells, DamageShape shape,
            WeaponCategory cat, bool universal = false)
        {
            Id = id; Name = name; DamageMultiplier = mult; CoverCells = cells; Shape = shape;
            AllowedCategory = cat; IsUniversal = universal;
        }

        public bool Fits(WeaponCategory cat) => IsUniversal || AllowedCategory == cat;
    }

    // 心法：L3《同源》起只有一条口径——倍率。DamageMultiplier 影响招式伤害（连乘），
    // AreaDelta 影响破坏面积。旧的 FlatDamageBonus 加法字段已删除：两个字段并存时
    // 只能有一条真正生效，另一条就是坑（HUD 显示一套、结算走另一套）。
    // MoveDistanceBonus：装在功法槽时对身法位移的格数影响（正=加速如疾风，负=减速如重力）。
    //   身法自身不插心法；功法槽心法仍可正/负影响身法，这是跨系统取舍。
    [Serializable]
    public class MindDef
    {
        public string Id;
        public string Name;
        public MindType Type;
        public float DamageMultiplier;    // 1.0=无加成，1.25=+25%
        public int AreaDelta;
        public float MoveDistanceBonus;   // 装功法槽时对身法位移的格数影响，可正可负
        public MindSlot Slot = MindSlot.Both;      // 可装范围，默认两边都能装
        public float OppositePenalty = 0f;         // 互斥心法：装一边时对另一系统的削弱（如重力减速 -0.5 倍率）

        public MindDef(string id, string name, MindType type,
            int areaDelta = 0, float moveBonus = 0f, float damageMult = 1f,
            MindSlot slot = MindSlot.Both, float oppositePenalty = 0f)
        {
            Id = id; Name = name; Type = type;
            DamageMultiplier = damageMult;
            AreaDelta = areaDelta; MoveDistanceBonus = moveBonus;
            Slot = slot; OppositePenalty = oppositePenalty;
        }
    }

    // 功法秘籍：插招式和心法，带类别标签。
    [Serializable]
    public class ArtBookDef
    {
        public string Id;
        public string Name;
        public WeaponCategory Category;
        public List<string> MoveIds = new List<string>();
        public List<string> MindIds = new List<string>();
        public int SlotCount = 4;
        public ArtTier Tier = ArtTier.Low; // 功法阶位：决定升层经验需求

        public ArtBookDef(string id, string name, WeaponCategory cat, ArtTier tier = ArtTier.Low)
        {
            Id = id; Name = name; Category = cat; Tier = tier;
        }
    }

    // 身法：与功法同级的载体，只插心法，不插招式。
    [Serializable]
    public class MovementArtDef
    {
        public string Id;
        public string Name;
        public List<string> MindIds = new List<string>();
        public int SlotCount = 2;        // 保留字段兼容旧存档，身法已不再插心法
        public float BaseDistance = 3f;  // 闪避基础位移格数
        public float FixedDistanceBonus = 3f; // 身法自带位移加成（原来靠插疾风，现在固定给）

        public MovementArtDef(string id, string name)
        {
            Id = id; Name = name;
        }

        public float TotalDistanceBonus(List<MindDef> minds)
        {
            float bonus = 0f;
            if (minds == null) return bonus;
            foreach (var m in minds) if (m != null) bonus += m.MoveDistanceBonus;
            return bonus;
        }
    }

    // 敌人：灰盒用色块，数据尽量薄；层级越高血厚伤高，经验给得也多。
    // 不做复杂 AI，只做朝玩家靠近 + 到范围后按冷却攻击，够验证战斗循环。
    [Serializable]
    public class EnemyDef
    {
        public string Id;
        public string Name;
        public float MaxHp;
        public float AttackDamage;
        public float MoveSpeed;
        public float AttackRange;
        public float AttackCooldown;
        public float ExpReward;
        public float ColorR;
        public float ColorG;
        public float ColorB;

        public EnemyDef(string id, string name, float hp, float attack, float speed,
            float range, float cooldown, float exp, Color color)
        {
            Id = id; Name = name; MaxHp = hp; AttackDamage = attack; MoveSpeed = speed;
            AttackRange = range; AttackCooldown = cooldown; ExpReward = exp;
            ColorR = color.r; ColorG = color.g; ColorB = color.b;
        }

        public Color GetColor() => new Color(ColorR, ColorG, ColorB, 1f);
    }

    public static class GameDatabase
    {
        public static readonly Dictionary<string, WeaponDef> Weapons = new Dictionary<string, WeaponDef>();
        public static readonly Dictionary<string, EnemyDef> Enemies = new Dictionary<string, EnemyDef>();
        public static readonly Dictionary<string, MoveDef> Moves = new Dictionary<string, MoveDef>();
        public static readonly Dictionary<string, MindDef> Minds = new Dictionary<string, MindDef>();
        public static readonly Dictionary<string, ArtBookDef> ArtBooks = new Dictionary<string, ArtBookDef>();
        public static readonly Dictionary<string, MovementArtDef> MovementArts = new Dictionary<string, MovementArtDef>();

        // 切功法时优先配一把类别匹配的武器；灰盒暂无拳类武器，返回 null 表示保留原武器。
        public static string PreferredWeaponIdForBook(string bookId)
        {
            if (!ArtBooks.TryGetValue(bookId, out var book)) return null;
            var preferred = new[] { "sword", "staff", "club", "fist" };
            foreach (var id in preferred)
                if (Weapons.TryGetValue(id, out var w) && w.Category == book.Category)
                    return id;
            return null;
        }

        static GameDatabase()
        {
            Weapons["sword"] = new WeaponDef("sword", "青锋剑", WeaponCategory.Sword, 10f, new Color(0.4f, 0.8f, 1f));
            Weapons["staff"] = new WeaponDef("staff", "玄木棍", WeaponCategory.Staff, 12f, new Color(0.9f, 0.7f, 0.3f));
            Weapons["club"]  = new WeaponDef("club", "玄铁棒", WeaponCategory.Staff, 14f, new Color(0.7f, 0.6f, 0.5f));
            // L5.5：拳诀之前没有任何武器可配，只能吃泛用招式（真断口）。
            // 拳基础伤害最低，靠招式倍率补，四招分别是 点/横条/圆形/竖列。
            Weapons["fist"]  = new WeaponDef("fist", "崩山拳", WeaponCategory.Fist, 9f, new Color(0.95f, 0.55f, 0.45f));

            // 横斩/横扫/剑气/旋棍 = 水平条带；刺击/戳击/泛击/爆劲 = 点状。
            Moves["slashi"]  = new MoveDef("slashi", "横斩", 1.0f, 4, DamageShape.Horizontal, WeaponCategory.Sword);
            Moves["pierce"]  = new MoveDef("pierce", "刺击", 1.8f, 1, DamageShape.Point, WeaponCategory.Sword);
            Moves["cleave"]  = new MoveDef("cleave", "剑气", 1.3f, 3, DamageShape.Vertical, WeaponCategory.Sword);
            Moves["sweep"]   = new MoveDef("sweep", "横扫", 0.9f, 8, DamageShape.Horizontal, WeaponCategory.Staff);
            Moves["jab"]     = new MoveDef("jab", "戳击", 1.7f, 1, DamageShape.Point, WeaponCategory.Staff);
            Moves["whirl"]   = new MoveDef("whirl", "旋棍", 1.1f, 6, DamageShape.Blast, WeaponCategory.Staff);
            Moves["basic"]   = new MoveDef("basic", "泛击", 1.0f, 2, DamageShape.Point, WeaponCategory.Sword, universal: true);
            Moves["burst"]   = new MoveDef("burst", "爆劲", 2.0f, 3, DamageShape.Blast, WeaponCategory.Sword, universal: true);

            // L5.5《增味》：每把武器四个专属招式槽都要填满，拳类补齐四招。
            Moves["spin"]    = new MoveDef("spin", "回风剑", 1.15f, 4, DamageShape.Blast, WeaponCategory.Sword);
            Moves["slam"]    = new MoveDef("slam", "砸山棍", 1.9f, 3, DamageShape.Vertical, WeaponCategory.Staff);
            Moves["punch"]   = new MoveDef("punch", "崩拳", 1.6f, 1, DamageShape.Point, WeaponCategory.Fist);
            Moves["palm"]    = new MoveDef("palm", "推山掌", 1.0f, 4, DamageShape.Horizontal, WeaponCategory.Fist);
            Moves["elbow"]   = new MoveDef("elbow", "顶肘", 1.4f, 3, DamageShape.Blast, WeaponCategory.Fist);
            Moves["rush"]    = new MoveDef("rush", "连环捶", 1.2f, 2, DamageShape.Vertical, WeaponCategory.Fist);
            Moves["kick"]    = new MoveDef("kick", "扫堂腿", 1.1f, 3, DamageShape.Horizontal, WeaponCategory.Sword, universal: true);
            Moves["stomp"]   = new MoveDef("stomp", "踏劲", 1.3f, 2, DamageShape.Vertical, WeaponCategory.Sword, universal: true);

            // 8 心法：通用为主，1 专用，1 互斥。
            // MoveDistanceBonus 只对「装在功法槽」生效：疾风 +3 为正影响，重力 -2 为负影响。
            // 大力/壁障设为 0，避免默认装配改变已验证的身法 4 格手感；语义上也不该加位移。
            Minds["power"]    = new MindDef("power", "大力", MindType.Universal, 0, 0f, 1.25f);
            Minds["focus"]    = new MindDef("focus", "凝神", MindType.Universal, 0, 0f, 1.12f);
            Minds["sharp"]    = new MindDef("sharp", "锋锐", MindType.Universal, -1, 0f, 1.18f);
            Minds["condense"] = new MindDef("condense", "凝劲", MindType.Universal, -1, 0f, 1.10f);
            Minds["heavy"]    = new MindDef("heavy", "沉劲", MindType.Universal, 1, 0f, 1.35f);
            // 疾风：装功法槽给身法 +3 格（正影响），招式倍率仅 ×1.05。
            Minds["swift"]    = new MindDef("swift", "疾风", MindType.Universal, 0, 3f, 1.05f);
            Minds["wall"]     = new MindDef("wall", "壁障", MindType.Exclusive, 0, 0f, 1.08f, MindSlot.Book);
            // 重力：装功法槽加招式倍率×1.40，同时身法 -2 格再 ×0.50（互斥双重代价）。
            Minds["gravity"]  = new MindDef("gravity", "重力", MindType.Conflicting, 0, -2f, 1.40f, MindSlot.Both, 0.5f);

            var swordBook = new ArtBookDef("book_sword", "青锋剑诀", WeaponCategory.Sword);
            swordBook.MoveIds.AddRange(new[] { "slashi", "pierce", "cleave", "spin" });
            swordBook.MindIds.AddRange(new[] { "power", "sharp" });
            ArtBooks[swordBook.Id] = swordBook;

            var staffBook = new ArtBookDef("book_staff", "长柄通诀", WeaponCategory.Staff, ArtTier.Mid);
            staffBook.MoveIds.AddRange(new[] { "sweep", "jab", "whirl", "slam" });
            staffBook.MindIds.AddRange(new[] { "condense", "heavy" });
            ArtBooks[staffBook.Id] = staffBook;

            // 另 3 本功法初始不解锁，用于验证"6 层保留→进解锁池→随机供选"的完整链路。
            // L5.5 起拳诀有专属武器与四招，不再是「只能吃泛用招式」的占位书。
            var fistBook = new ArtBookDef("book_fist", "寸劲拳诀", WeaponCategory.Fist, ArtTier.Low);
            fistBook.MoveIds.AddRange(new[] { "punch", "palm", "elbow", "rush" });
            fistBook.MindIds.AddRange(new[] { "power", "focus" });
            ArtBooks[fistBook.Id] = fistBook;

            var highSword = new ArtBookDef("book_sword_high", "青冥剑经", WeaponCategory.Sword, ArtTier.High);
            highSword.MoveIds.AddRange(new[] { "slashi", "spin", "pierce", "burst" });
            highSword.MindIds.AddRange(new[] { "sharp", "focus" });
            ArtBooks[highSword.Id] = highSword;

            var highStaff = new ArtBookDef("book_staff_high", "震山棍谱", WeaponCategory.Staff, ArtTier.High);
            highStaff.MoveIds.AddRange(new[] { "sweep", "whirl", "slam", "stomp" });
            highStaff.MindIds.AddRange(new[] { "heavy", "gravity" });
            ArtBooks[highStaff.Id] = highStaff;

            // 敌人候选池：村1 用土偶，族3 用妖狼，渊/宗6 用阴兵，天宫9 用星君。
            // L7《调平》只改数据：血量随层变厚（20/30/45/60），每击伤害逐层变重（5/6/9/12），
            // 出手间隔 1.4/1.1/1.4/1.2 → 压力主要来自出手频率和只数，不靠「一刀半管血」。
            // 经验下调（30/35/55/120）：原值让玩家在第 3 层就冲到 6 层功法，后面全是长战斗。
            Enemies["enemy_clay"] = new EnemyDef("enemy_clay", "土偶", 20f, 5f, 1.2f, 1.0f, 1.4f,
                30f, new Color(0.65f, 0.55f, 0.40f));
            Enemies["enemy_wolf"] = new EnemyDef("enemy_wolf", "妖狼", 30f, 6f, 2.2f, 1.1f, 1.1f,
                35f, new Color(0.75f, 0.35f, 0.30f));
            Enemies["enemy_soldier"] = new EnemyDef("enemy_soldier", "阴兵", 45f, 9f, 1.8f, 1.2f, 1.4f,
                55f, new Color(0.55f, 0.45f, 0.80f));
            Enemies["enemy_star"] = new EnemyDef("enemy_star", "星君", 60f, 12f, 2.0f, 1.3f, 1.2f,
                120f, new Color(0.85f, 0.80f, 0.35f));

            // 身法：不再插心法，位移加成固定在载体上；功法槽的互斥心法仍可削弱它。
            var art = new MovementArtDef("art_cloud", "游云身法");
            MovementArts[art.Id] = art;
        }
    }
}
