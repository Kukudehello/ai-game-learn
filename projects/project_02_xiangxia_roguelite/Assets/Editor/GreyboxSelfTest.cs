using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Xiangxia.Greybox;

// 灰盒逻辑自测：批处理模式用 -executeMethod 运行，不依赖渲染和画面。
// 覆盖可自动化的验证；画面/手感/帧率必须在编辑器里人工看。

namespace Xiangxia.Greybox.Editor
{
    public static class GreyboxSelfTest
    {
        private static readonly List<string> Results = new List<string>();
        private static int _pass;
        private static int _fail;

        [MenuItem("Tools/Greybox/Self Test")]
        public static void Run()
        {
            Results.Clear();
            _pass = 0;
            _fail = 0;

            TestDatabaseScale();
            TestDamageShape();
            TestMindTypes();
            TestMovementArt();
            TestDodgeDistance();
            TestDoubleTapInput();
            TestCombatCore();
            TestMindLoadout();
            TestLevelProgression();
            TestDensityValues();
            TestMultiplierMode();
            TestCategoryMatching();
            TestBookWeaponBinding();
            TestMindAreaDelta();
            TestMinAreaThreshold();
            TestMetaProgression();
            TestPreservationVisibility();
            TestOfferChoiceFlow();
            TestHudLayout();
            TestL6Fixes();
            TestDifficultyCurve();
            TestFullRunScript();
            TestContentBreadth();
            TestCultivation();
            TestCultivationMultiplier();
            TestDefaultModeAcceptance();
            TestDatabaseIntegrity();
            TestParticleTerrain();
            TestDirtyRect();
            TestParticlePerformance();
            TestFacingAndLayeredTerrain();

            var report = new List<string>
            {
                "=== 灰盒逻辑自测 v0.42（L8 承重：地形脏区重绘 + 渲染统计）===",
                $"时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"通过: {_pass}, 失败: {_fail}",
                ""
            };
            report.AddRange(Results);

            string text = string.Join("\n", report);
            Debug.Log(text);

            string outPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "selftest_result.txt");
            File.WriteAllText(outPath, text, System.Text.Encoding.UTF8);

            if (_fail > 0)
                throw new Exception($"灰盒自测失败 {_fail} 项，详见 {outPath}");
        }

        private static void Check(string name, bool condition, string detail)
        {
            string status = condition ? "PASS" : "FAIL";
            if (condition) _pass++; else _fail++;
            Results.Add($"[{status}] {name} — {detail}");
        }

        private static void TestDatabaseScale()
        {
            Check("武器数量=4（L5.5 补拳）", GameDatabase.Weapons.Count == 4, $"实际 {GameDatabase.Weapons.Count}");
            Check("招式数量=16（L5.5 扩充）", GameDatabase.Moves.Count == 16, $"实际 {GameDatabase.Moves.Count}");
            Check("心法数量=8", GameDatabase.Minds.Count == 8, $"实际 {GameDatabase.Minds.Count}");
            Check("功法数量=5", GameDatabase.ArtBooks.Count == 5, $"实际 {GameDatabase.ArtBooks.Count}");
            Check("身法数量=1", GameDatabase.MovementArts.Count == 1, $"实际 {GameDatabase.MovementArts.Count}");
        }

        private static void TestDamageShape()
        {
            var slash = GameDatabase.Moves["slashi"];
            var pierce = GameDatabase.Moves["pierce"];
            Check("横斩=水平形状", slash.Shape == DamageShape.Horizontal, $"slashi 形状 {slash.Shape}");
            Check("刺击=点状形状", pierce.Shape == DamageShape.Point, $"pierce 形状 {pierce.Shape}");

            var hCells = DestructibleTerrain.ShapeCells(5, 3, DamageShape.Horizontal, 4);
            bool allSameRow = hCells.TrueForAll(c => c.y == 3);
            bool contiguous = hCells.Count >= 3;
            Check("水平形状只占一行", allSameRow && contiguous, $"覆盖 {hCells.Count} 格，全在 y=3");

            var pCells = DestructibleTerrain.ShapeCells(5, 3, DamageShape.Point, 1);
            Check("点状形状只占一格", pCells.Count == 1 && pCells[0].x == 5 && pCells[0].y == 3,
                $"覆盖 {pCells.Count} 格，中心 (5,3)");

            // ===== L2《变法》：四种轮廓必须真的不一样 =====
            // 竖列：同一列、纵向连续
            var vCells = ParticleSandbox.ParticleGrid.ShapeCells(5, 3,
                ParticleSandbox.DamageShape.Vertical, 3, 0, 0);
            bool vSameCol = true, vContiguous = true;
            for (int i = 0; i < vCells.Count; i++)
            {
                if (vCells[i].X != 5) vSameCol = false;
                if (i > 0 && vCells[i].Y != vCells[i - 1].Y + 1) vContiguous = false;
            }
            Check("L2 竖列只占一列且纵向连续",
                vCells.Count == 3 && vSameCol && vContiguous,
                $"{vCells.Count} 格，列={string.Join(",", vCells.ConvertAll(c => c.X))}");

            // 竖列朝下：从落点向下延伸（网格 y 增大）
            var vDown = ParticleSandbox.ParticleGrid.ShapeCells(5, 3,
                ParticleSandbox.DamageShape.Vertical, 3, 0, 1);
            Check("L2 竖列朝下从落点向下延伸",
                vDown.Count == 3 && vDown[0].X == 5 && vDown[0].Y == 3 &&
                vDown[2].X == 5 && vDown[2].Y == 5,
                $"首 {vDown[0].X},{vDown[0].Y} 末 {vDown[2].X},{vDown[2].Y}");

            // 圆形：格数对得上、跨行跨列（不是一条线），且离中心不会太远
            var bCells = ParticleSandbox.ParticleGrid.ShapeCells(5, 3,
                ParticleSandbox.DamageShape.Blast, 6, 0, 0);
            bool bSpansRows = false, bSpansCols = false, bNear = true;
            foreach (var c in bCells)
            {
                if (c.Y != 3) bSpansRows = true;
                if (c.X != 5) bSpansCols = true;
                if (Math.Abs(c.X - 5) > 2 || Math.Abs(c.Y - 3) > 2) bNear = false;
            }
            Check("L2 圆形跨行跨列且不散开",
                bCells.Count == 6 && bSpansRows && bSpansCols && bNear,
                $"{bCells.Count} 格，跨行={bSpansRows} 跨列={bSpansCols}");

            // 数据层：8 个招式必须覆盖 4 种形状，否则「换招式」还是只差数值
            var shapeSet = new System.Collections.Generic.HashSet<DamageShape>();
            var shapeCount = new System.Collections.Generic.Dictionary<DamageShape, int>();
            foreach (var kv in GameDatabase.Moves)
            {
                shapeSet.Add(kv.Value.Shape);
                if (!shapeCount.ContainsKey(kv.Value.Shape)) shapeCount[kv.Value.Shape] = 0;
                shapeCount[kv.Value.Shape]++;
            }
            int nH = shapeCount.ContainsKey(DamageShape.Horizontal) ? shapeCount[DamageShape.Horizontal] : 0;
            int nP = shapeCount.ContainsKey(DamageShape.Point) ? shapeCount[DamageShape.Point] : 0;
            int nV = shapeCount.ContainsKey(DamageShape.Vertical) ? shapeCount[DamageShape.Vertical] : 0;
            int nB = shapeCount.ContainsKey(DamageShape.Blast) ? shapeCount[DamageShape.Blast] : 0;
            Check("L2 八招式覆盖四种形状", shapeSet.Count == 4,
                $"横条{nH} 点{nP} 竖列{nV} 圆形{nB}");

            // 同一把剑的三个招式轮廓必须互不相同，否则玩家感觉不到换招
            var swordShapes = new System.Collections.Generic.HashSet<DamageShape>();
            foreach (var kv in GameDatabase.Moves)
                if (kv.Value.AllowedCategory == WeaponCategory.Sword && !kv.Value.IsUniversal)
                    swordShapes.Add(kv.Value.Shape);
            Check("L2 剑的专属招式形状互不相同", swordShapes.Count >= 3,
                $"剑专属招式覆盖 {swordShapes.Count} 种形状");

            // 中文形状名：HUD 印的是给人看的词，不是枚举名
            Check("L2 形状中文名齐全",
                ShapeLabel.Of(DamageShape.Horizontal) == "横条" &&
                ShapeLabel.Of(DamageShape.Point) == "点" &&
                ShapeLabel.Of(DamageShape.Vertical) == "竖列" &&
                ShapeLabel.Of(DamageShape.Blast) == "圆形",
                $"{ShapeLabel.Of(DamageShape.Horizontal)}/{ShapeLabel.Of(DamageShape.Point)}/" +
                $"{ShapeLabel.Of(DamageShape.Vertical)}/{ShapeLabel.Of(DamageShape.Blast)}");

            // 命中范围：竖列打得着正上方的敌人、打不着侧面的；圆形打得着斜上方、打不着远处
            Check("L2 竖列命中正上方",
                CombatSystem.InAttackRange8(10f, 4f, 10f, 6f, DamageShape.Vertical, 3f, 0, 1),
                "同列 y+2");
            Check("L2 竖列不命中侧面",
                !CombatSystem.InAttackRange8(10f, 4f, 12f, 4f, DamageShape.Vertical, 3f, 0, 1),
                "横向偏 2 格");
            Check("L2 圆形命中斜上方",
                CombatSystem.InAttackRange8(10f, 4f, 11f, 5f, DamageShape.Blast, 2f, 1, 0),
                "距离 1.4 < 半径 2");
            Check("L2 圆形不命中远处",
                !CombatSystem.InAttackRange8(10f, 4f, 14f, 4f, DamageShape.Blast, 2f, 1, 0),
                "距离 4 > 半径 2");
        }

        private static void TestMindTypes()
        {
            int universal = 0, exclusive = 0, conflicting = 0;
            foreach (var kv in GameDatabase.Minds)
            {
                switch (kv.Value.Type)
                {
                    case MindType.Universal: universal++; break;
                    case MindType.Exclusive: exclusive++; break;
                    case MindType.Conflicting: conflicting++; break;
                }
            }
            Check("通用心法为主", universal >= 5, $"通用 {universal} / 专用 {exclusive} / 互斥 {conflicting}");
            Check("三类心法都存在", universal > 0 && exclusive > 0 && conflicting > 0,
                "通用/专用/互斥各至少 1 个");
        }

        private static void TestMovementArt()
        {
            var art = GameDatabase.MovementArts["art_cloud"];
            Check("身法不再插心法", art.MindIds.Count == 0, $"心法数 {art.MindIds.Count}");
            Check("身法固定位移加成 +3", Mathf.Approximately(art.FixedDistanceBonus, 3f),
                $"固定 +{art.FixedDistanceBonus:F1} 格");

            float baseDist = art.BaseDistance;
            Check("身法总位移大于基础", baseDist + art.FixedDistanceBonus > baseDist,
                $"基础 {baseDist:F1} → 加成后 {baseDist + art.FixedDistanceBonus:F1}");
        }

        private static void TestDodgeDistance()
        {
            float baseDist = 1f;
            float artBonus = 3f; // 疾风
            float plain = PlayerController.ComputeDodgeDistance(baseDist, artBonus, false);
            float withArt = PlayerController.ComputeDodgeDistance(baseDist, artBonus, true);
            Check("普通闪避固定 1 格", Mathf.Approximately(plain, 1f), $"实际 {plain:F1} 格");
            Check("方向键身法叠加心法", Mathf.Approximately(withArt, 4f), $"实际 {withArt:F1} 格");
            Check("身法明显远于普通闪避", withArt - plain >= 2f, $"差 {withArt - plain:F1} 格，玩家可感知");
            float negative = PlayerController.ComputeDodgeDistance(baseDist, -2f, true);
            Check("负加成不会倒退位移", Mathf.Approximately(negative, 1f), $"重力类负加成时仍为 {negative:F1} 格");

            float groundPlain = PlayerController.ComputeDodgeDistance(baseDist, artBonus, false, false);
            Check("四参版地面无方向仍是普通闪避", Mathf.Approximately(groundPlain, 1f),
                $"实际 {groundPlain:F1} 格");
            float air = PlayerController.ComputeDodgeDistance(baseDist, artBonus, false, true);
            Check("跳跃+闪避触发空中身法", Mathf.Approximately(air, 4f),
                $"空中无方向身法 {air:F1} 格");
            float airWithDir = PlayerController.ComputeDodgeDistance(baseDist, artBonus, true, true);
            Check("空中带方向不重复叠加加成", Mathf.Approximately(airWithDir, 4f),
                $"空中+方向键 {airWithDir:F1} 格，与空中身法一致");
            float negativeAir = PlayerController.ComputeDodgeDistance(baseDist, -2f, false, true);
            Check("空中负加成不倒退位移", Mathf.Approximately(negativeAir, 1f),
                $"重力类负加成时仍为 {negativeAir:F1} 格");
        }

        private static void TestDoubleTapInput()
        {
            float window = PlayerController.DoubleTapWindow;
            Check("首次按键不算双击", !PlayerController.IsDoubleTap(1.00f, -999f, window),
                "无上次按键时间时不触发");
            Check("窗口内第二次算双击", PlayerController.IsDoubleTap(1.20f, 1.00f, window),
                $"0.2s < 窗口 {window:F2}s");
            Check("超出窗口不算双击", !PlayerController.IsDoubleTap(1.40f, 1.00f, window),
                $"0.4s > 窗口 {window:F2}s");

            Check("地面单按 Shift 不再闪避", !PlayerController.ShiftTriggersDodge(false, false),
                "普通闪避改为双击左/右方向键");
            Check("方向键+Shift 仍是身法", PlayerController.ShiftTriggersDodge(false, true),
                "地面带方向键触发身法");
            Check("跳跃中 Shift 仍是身法", PlayerController.ShiftTriggersDodge(true, false),
                "空中无方向键也触发身法");
        }

        private static void TestCombatCore()
        {
            Check("敌人池=4", GameDatabase.Enemies.Count == 4, $"实际 {GameDatabase.Enemies.Count}");
            Check("村1出低阶敌", CombatSystem.PickEnemyId(1) == "enemy_clay", "村1 → 土偶");
            Check("族3出中阶敌", CombatSystem.PickEnemyId(3) == "enemy_wolf", "族3 → 妖狼");
            Check("渊宗6出高阶敌", CombatSystem.PickEnemyId(6) == "enemy_soldier", "渊/宗6 → 阴兵");
            Check("天宫9出顶级敌", CombatSystem.PickEnemyId(9) == "enemy_star", "天宫9 → 星君");

            Check("同排横向命中", CombatSystem.InAttackRange(2f, 0f, 4f, 0f, DamageShape.Horizontal, 3f, 1),
                "攻击点 (2,0) 打 (4,0)，朝右");
            Check("背向不命中", !CombatSystem.InAttackRange(2f, 0f, 0f, 0f, DamageShape.Horizontal, 3f, 1),
                "朝右时左侧敌人不算命中");
            Check("跨行不命中", !CombatSystem.InAttackRange(2f, 0f, 3f, 2f, DamageShape.Horizontal, 3f, 1),
                "y 差 2 格超过行容差");
            Check("超距不命中", !CombatSystem.InAttackRange(2f, 0f, 9f, 0f, DamageShape.Horizontal, 3f, 1),
                "距离 7 > reach 3");
            Check("刺击打得到贴脸敌", CombatSystem.InAttackRange(2f, 0f, 3f, 0f, DamageShape.Point, 3f, 1),
                "敌人在玩家右侧 1 格，刺击容差 1.5 格可命中");
            Check("刺击只打近点", CombatSystem.InAttackRange(2f, 0f, 2.5f, 0f, DamageShape.Point, 3f, 1)
                && !CombatSystem.InAttackRange(2f, 0f, 4f, 0f, DamageShape.Point, 3f, 1),
                "点状容差 1.5 格，远处不命中");

            var clay = GameDatabase.Enemies["enemy_clay"];
            var wolf = GameDatabase.Enemies["enemy_wolf"];
            // 用血厚的妖狼验证扣血不死；土偶血 20 < 刺击 25.2 会一击必杀，那条单独测。
            float hurt = CombatSystem.ApplyDamage(wolf.MaxHp, 25.2f);
            Check("伤害扣血", Mathf.Approximately(hurt, wolf.MaxHp - 25.2f) && !CombatSystem.IsDefeated(hurt),
                $"{wolf.MaxHp:F0} → {hurt:F1}");
            Check("低血敌一击必杀", CombatSystem.IsDefeated(CombatSystem.ApplyDamage(clay.MaxHp, 25.2f)),
                $"土偶血 {clay.MaxHp:F0} < 刺击 25.2，血量 ≤ 0");

            float expVillage = CombatSystem.KillExp(clay, 1);
            float expPalace = CombatSystem.KillExp(clay, 9);
            Check("高层击杀经验更多", expPalace > expVillage,
                $"村1 {expVillage:F0} vs 天宫9 {expPalace:F0}");
            Check("高阶敌人经验更多", CombatSystem.KillExp(GameDatabase.Enemies["enemy_star"], 1) > expVillage,
                "星君 > 土偶");

            float hp = CombatSystem.PlayerTakeDamage(100f, 18f, false);
            Check("玩家受击扣血", Mathf.Approximately(hp, 82f), $"100 → {hp:F0}");
            Check("无敌期不掉血", Mathf.Approximately(CombatSystem.PlayerTakeDamage(hp, 18f, true), hp),
                $"无敌时仍为 {hp:F0}");
            Check("玩家血量归零判死亡", CombatSystem.PlayerDefeated(0f) && !CombatSystem.PlayerDefeated(1f),
                "0 判死，1 未死");
        }

        private static void TestMindLoadout()
        {
            var lo = new MindLoadout();
            Check("功法槽=4", MindLoadout.BookSlots == 4, $"功法 {MindLoadout.BookSlots} 槽");
            Check("每心法起始一份", lo.Owned("power") == 1 && lo.Owned("swift") == 1,
                "大力/疾风各 1 份");

            Check("身法不再插心法", !lo.Equip("swift", MindSlot.Art),
                "心法装身法槽被拒（槽位只有功法）");
            Check("通用心法可装功法槽", lo.Equip("power", MindSlot.Book) && lo.Book.Count == 1,
                "大力进功法槽");
            Check("未知道心法不能装", !lo.Equip("not_exist", MindSlot.Book), "库存无此心法");
            Check("专用心法可装功法槽", lo.Equip("wall", MindSlot.Book),
                "壁障改为功法专用后可装");

            lo.Clear();
            lo.Equip("power", MindSlot.Book);
            float powerMult = lo.BookMultiplier();
            Check("功法槽心法提倍率", Mathf.Approximately(powerMult, 1.25f),
                $"大力 ×1.25，实际 {powerMult:F2}");

            lo.Clear();
            Check("空槽身法位移=固定值", Mathf.Approximately(lo.ArtDistanceBonus(3f), 3f),
                $"固定 +3，实际 {lo.ArtDistanceBonus(3f):F1}");

            lo.Clear();
            lo.Equip("power", MindSlot.Book);
            Check("默认大力不改变身法", Mathf.Approximately(lo.ArtDistanceBonus(3f), 3f),
                $"大力只加招式，身法仍 +{lo.ArtDistanceBonus(3f):F1}");

            lo.Clear();
            lo.Equip("swift", MindSlot.Book);
            Check("疾风装功法槽正影响身法", Mathf.Approximately(lo.ArtDistanceBonus(3f), 6f),
                $"固定 +3 + 疾风 +3 = {lo.ArtDistanceBonus(3f):F1}");
            string positiveHint = lo.ArtInfluenceHint();
            Check("正影响有HUD提示", positiveHint.IndexOf("疾风") >= 0 && positiveHint.IndexOf("+3") >= 0,
                positiveHint);

            lo.Clear();
            lo.Equip("gravity", MindSlot.Book);
            Check("互斥装功法槽加招式", lo.BookMultiplier() > 1f,
                $"重力 ×{lo.BookMultiplier():F2}");
            Check("互斥装功法槽负影响身法", Mathf.Approximately(lo.ArtDistanceBonus(3f), 0.5f),
                $"固定 +3 - 2 = 1，再 ×0.50 = {lo.ArtDistanceBonus(3f):F1}");
            Check("负影响不会让位移倒退", Mathf.Approximately(lo.ArtDistanceBonus(0f), 0f),
                $"固定 0 - 2 钳到 0，实际 {lo.ArtDistanceBonus(0f):F1}");
            string hint = lo.ConflictHint();
            Check("互斥有清晰提示", hint.IndexOf("重力") >= 0 && hint.IndexOf("身法") >= 0, hint);
            string negativeHint = lo.ArtInfluenceHint();
            Check("负影响有HUD提示", negativeHint.IndexOf("重力") >= 0 && negativeHint.IndexOf("×0.50") >= 0,
                negativeHint);

            lo.Clear();
            // 用 6 个不同心法各一份去塞，测的是槽位上限（4）而不是库存上限。
            string[] fillers = { "power", "focus", "sharp", "condense", "heavy", "swift" };
            foreach (var id in fillers) lo.Equip(id, MindSlot.Book);
            Check("功法槽满4个", lo.Book.Count == MindLoadout.BookSlots,
                $"塞 6 个不同心法，实际装 {lo.Book.Count} 个（上限4）");
        }

        private static void TestLevelProgression()
        {
            Check("关卡共5层", LevelSystem.Count == 5, $"实际 {LevelSystem.Count}");
            Check("起始村1级", LevelSystem.Get(0).Name == "村" && LevelSystem.Get(0).Level == 1,
                $"{LevelSystem.Get(0).Name} {LevelSystem.Get(0).Level}级");
            Check("族3级", LevelSystem.Get(1).Level == 3, "族 = 3级");
            Check("渊宗同为6级", LevelSystem.Get(2).Level == 6 && LevelSystem.Get(3).Level == 6,
                "渊6 / 宗6");
            Check("天宫9级", LevelSystem.Get(4).Level == 9, "天宫 = 9级");
            Check("顺序村→族→渊→宗→天宫",
                LevelSystem.Get(0).Id == "village" && LevelSystem.Get(1).Id == "clan" &&
                LevelSystem.Get(2).Id == "abyss" && LevelSystem.Get(3).Id == "sect" &&
                LevelSystem.Get(4).Id == "palace", "线性推进顺序");
            Check("推进到下一层", LevelSystem.Next(0).Id == "clan", "村 → 族");
            Check("顶层无下一层", LevelSystem.Next(4) == null, "天宫之后返回 null");
            Check("敌人数量随层递增", LevelSystem.EnemyCountFor(0) < LevelSystem.EnemyCountFor(2)
                && LevelSystem.EnemyCountFor(2) < LevelSystem.EnemyCountFor(4),
                $"村{LevelSystem.EnemyCountFor(0)} < 渊{LevelSystem.EnemyCountFor(2)} < 天宫{LevelSystem.EnemyCountFor(4)}");
            Check("高层经验系数更高",
                CultivationSystem.MapExpCoefficient(LevelSystem.Get(4).Level) >
                CultivationSystem.MapExpCoefficient(LevelSystem.Get(0).Level),
                $"村×{CultivationSystem.MapExpCoefficient(1):F1} < 天宫×{CultivationSystem.MapExpCoefficient(9):F1}");
        }

        private static void TestDensityValues()
        {
            var sword = GameDatabase.Weapons["sword"];
            var staff = GameDatabase.Weapons["staff"];
            var club = GameDatabase.Weapons["club"];
            var slashi = GameDatabase.Moves["slashi"];
            var pierce = GameDatabase.Moves["pierce"];
            var power = GameDatabase.Minds["power"];
            var focus = GameDatabase.Minds["focus"];
            var minds = new[] { power, focus };

            var slash = DamageDensity.Evaluate(sword, slashi, minds);
            Check("横斩破土", DamageDensity.CanBreak(slash, DestructibleTerrain.SoilHardness),
                $"劲压 {slash.Density:F1} vs 土 {DestructibleTerrain.SoilHardness}");
            Check("横斩不破金铁", !DamageDensity.CanBreak(slash, DestructibleTerrain.MetalHardness),
                $"劲压 {slash.Density:F1} vs 金铁 {DestructibleTerrain.MetalHardness}");

            var pierceSword = DamageDensity.Evaluate(sword, pierce, minds);
            Check("刺击破金铁", DamageDensity.CanBreak(pierceSword, DestructibleTerrain.MetalHardness),
                $"劲压 {pierceSword.Density:F1} vs 金铁 {DestructibleTerrain.MetalHardness}");
            Check("密度随武器数值变化",
                DamageDensity.Evaluate(staff, pierce, minds).Density > pierceSword.Density &&
                DamageDensity.Evaluate(club, pierce, minds).Density > DamageDensity.Evaluate(staff, pierce, minds).Density,
                "剑 < 棍 < 棒");
        }

        private static void TestMultiplierMode()
        {
            var sword = GameDatabase.Weapons["sword"];
            var slash = GameDatabase.Moves["slashi"];
            var power = GameDatabase.Minds["power"];
            var focus = GameDatabase.Minds["focus"];

            var plain = DamageDensity.Evaluate(sword, slash, null);
            var withPower = DamageDensity.Evaluate(sword, slash, new[] { power });
            var both = DamageDensity.Evaluate(sword, slash, new[] { power, focus });

            Check("倍率模式无加成=武器×招式", Mathf.Approximately(plain.EffectiveDamage, 10f),
                $"实际 {plain.EffectiveDamage:F1}");
            Check("倍率模式心法连乘", Mathf.Approximately(both.EffectiveDamage, 10f * 1.25f * 1.12f),
                $"大力×凝神 = {both.EffectiveDamage:F2}");
            Check("倍率模式心法增伤", withPower.EffectiveDamage > plain.EffectiveDamage,
                $"{plain.EffectiveDamage:F1} → {withPower.EffectiveDamage:F1}");

            var levelBoost = DamageDensity.Evaluate(sword, slash, null, 1.5f, 1.2f);
            Check("功法层数倍率叠加", Mathf.Approximately(levelBoost.EffectiveDamage, 18f),
                $"10 × 1.5 × 1.2 = {levelBoost.EffectiveDamage:F1}");

            // L3《同源》：全项目只允许一条伤害公式，用反射盯死，防止以后有人再塞一个重载回来。
            int evalCount = 0;
            foreach (var m in typeof(DamageDensity).GetMethods(BindingFlags.Static | BindingFlags.Public))
                if (m.Name == "Evaluate") evalCount++;
            Check("L3 只有一条伤害公式", evalCount == 1, $"DamageDensity.Evaluate 重载数 {evalCount}");

            var flatField = typeof(MindDef).GetField("FlatDamageBonus");
            Check("L3 心法没有加法字段", flatField == null,
                flatField == null ? "只剩 DamageMultiplier" : "仍存在 FlatDamageBonus（两套口径并存）");

            Check("L3 心法按倍率连乘生效",
                Mathf.Approximately(both.EffectiveDamage, plain.EffectiveDamage * 1.25f * 1.12f),
                $"{plain.EffectiveDamage:F2} × 1.25 × 1.12 = {both.EffectiveDamage:F2}");

            // HUD 显示的劲压与实际用于破坏的是同一个 Result：拿同一次结算的 Density 去比坚度，
            // 不允许「显示一个数、判定另一个数」。
            var sameResult = DamageDensity.Evaluate(sword, slash, new[] { power });
            Check("L3 HUD 劲压即结算劲压",
                Mathf.Approximately(sameResult.Density, sameResult.EffectiveDamage / sameResult.Area),
                $"劲压 {sameResult.Density:F2} = {sameResult.EffectiveDamage:F1}/{sameResult.Area:F0}");
        }


        // L4《明牌》：HUD 三块分层 + 操作段随阶段切换（顺带解 Q10：
        // 选择阶段原来也印「1/2/3 切剑棍棒」，与「1/2/3 选功法」同屏冲突）。
        private static void TestHudLayout()
        {
            var bootGo = new GameObject("HudLayoutBoot");
            var boot = bootGo.AddComponent<GameBootstrap>();
            var t = boot.GetType();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            t.GetMethod("Start", F).Invoke(boot, null);
            t.GetMethod("UpdateHud", F).Invoke(boot, null);

            var hud = t.GetField("_hudText", F).GetValue(boot) as UnityEngine.UI.Text;
            if (hud == null)
            {
                Check("L4 HUD 文本组件存在", false, "取不到 _hudText");
                UnityEngine.Object.DestroyImmediate(bootGo);
                return;
            }

            string choice = hud.text;
            Check("L4 HUD 三块标题齐全",
                choice.Contains("【状态】") && choice.Contains("【本击】") && choice.Contains("【操作】"),
                $"状态={choice.Contains("【状态】")} 本击={choice.Contains("【本击】")} 操作={choice.Contains("【操作】")}");
            Check("L4 字号与行距上调", hud.fontSize >= 15 && hud.lineSpacing >= 1.2f,
                $"字号 {hud.fontSize}，行距 {hud.lineSpacing:F2}");
            Check("L4 选择阶段只印选功法",
                choice.Contains("选功法") && !choice.Contains("Q W E R") && !choice.Contains("切剑 / 棍 / 棒"),
                "同一屏上 1/2/3 只能有一个含义");

            t.GetMethod("ConfirmOffer", F).Invoke(boot, new object[] { 0 });
            t.GetMethod("UpdateHud", F).Invoke(boot, null);
            string battle = hud.text;
            Check("L4 战斗阶段给战斗键位",
                battle.Contains("Q W E R") && battle.Contains("切剑 / 棍 / 棒") && !battle.Contains("选功法"),
                "选择阶段的提示必须消失");
            Check("L4 本击块直接读劲压", battle.Contains("劲压"),
                "劲压要在【本击】块里，不用在长句里找");

            UnityEngine.Object.DestroyImmediate(bootGo);
        }


        // L6《试炼》第一轮人工验收的两条反馈（D03 / F1）落成断言，防止回退：
        // 1) 三选一候选没编号，玩家分不清「按 2」是哪一本，读成「按 1 和按 2 一样」；
        // 2) 调试块原来接在主 HUD 末尾，小 Game 视图里被裁掉，表现成「按了 F1 没有提示」。
        // 顺带把「武器与功法不同类就切不过去」和「一局只带一本时 Tab 无对象」钉成口径。
        private static void TestL6Fixes()
        {
            var bootGo = new GameObject("L6FixBoot");
            var boot = bootGo.AddComponent<GameBootstrap>();
            var t = boot.GetType();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            t.GetMethod("Start", F).Invoke(boot, null);
            t.GetMethod("UpdateHud", F).Invoke(boot, null);

            var choices = (List<string>)t.GetField("_offerChoices", F).GetValue(boot);
            string runStatus = (string)t.GetField("_runStatus", F).GetValue(boot);
            Check("L6 候选列表带编号",
                runStatus.Contains("1) ") && choices.Count > 1 && runStatus.Contains($"2) {GameDatabase.ArtBooks[choices[1]].Name}"),
                runStatus);

            var hud = t.GetField("_hudText", F).GetValue(boot) as UnityEngine.UI.Text;
            var debug = t.GetField("_debugText", F).GetValue(boot) as UnityEngine.UI.Text;
            Check("L6 调试块独立成组件", debug != null, debug == null ? "取不到 _debugText" : "已独立");
            var dbgRect = debug == null ? null : debug.rectTransform;
            bool bottomLeft = dbgRect != null &&
                Mathf.Approximately(dbgRect.anchorMin.x, 0f) && Mathf.Approximately(dbgRect.anchorMin.y, 0f) &&
                Mathf.Approximately(dbgRect.pivot.y, 0f);
            Check("L6 调试块钉在屏幕左下（不随主 HUD 行数被挤出）", bottomLeft,
                dbgRect == null ? "无 rect" : $"anchorMin={dbgRect.anchorMin} pivot={dbgRect.pivot}");
            bool debugHidden = debug != null && !debug.enabled;
            Check("L6 未开 F1 时调试块不显示", debugHidden, debug == null ? "无组件" : $"enabled={debug.enabled}");
            Check("L6 主 HUD 不含调试块",
                hud != null && !hud.text.Contains("【调试 F1】"), hud == null ? "无 HUD" : "调试块已从主 HUD 移出");

            t.GetField("_debugPanel", F).SetValue(boot, true);
            t.GetMethod("UpdateHud", F).Invoke(boot, null);
            string debugText = debug == null ? "" : debug.text;
            Check("L6 开 F1 后调试块可见且有键位提示",
                debug != null && debug.enabled && debugText.Contains("Backspace") && debugText.Contains("上次按键"),
                $"enabled={(debug != null && debug.enabled)} 含提示={debugText.Contains("Backspace")}");
            t.GetField("_debugPanel", F).SetValue(boot, false);

            var carried = (List<string>)t.GetField("_carriedBooks", F).GetValue(boot);
            var bookIndex = t.GetField("_bookIndex", F);
            carried.Clear();
            carried.Add("book_sword");
            bookIndex.SetValue(boot, 0);
            t.GetField("_weaponId", F).SetValue(boot, "sword");

            t.GetMethod("SelectWeapon", F).Invoke(boot, new object[] { "staff" });
            Check("L6 武器类别不符时不换武器",
                (string)t.GetField("_weaponId", F).GetValue(boot) == "sword" &&
                ((string)t.GetField("_lastResult", F).GetValue(boot)).Contains("无法切换"),
                (string)t.GetField("_lastResult", F).GetValue(boot));

            t.GetMethod("SelectWeapon", F).Invoke(boot, new object[] { "sword" });
            Check("L6 同类武器可切", (string)t.GetField("_weaponId", F).GetValue(boot) == "sword",
                (string)t.GetField("_lastResult", F).GetValue(boot));

            carried.Clear();
            carried.Add("book_staff");
            bookIndex.SetValue(boot, 0);
            t.GetMethod("SelectWeapon", F).Invoke(boot, new object[] { "club" });
            Check("L6 棍诀可切玄铁棒", (string)t.GetField("_weaponId", F).GetValue(boot) == "club",
                (string)t.GetField("_lastResult", F).GetValue(boot));

            t.GetMethod("SwitchBook", F).Invoke(boot, null);
            Check("L6 单本功法 Tab 给明确提示",
                ((string)t.GetField("_lastResult", F).GetValue(boot)).Contains("只带 1 本"),
                (string)t.GetField("_lastResult", F).GetValue(boot));

            t.GetMethod("TryConfirmOffer", F).Invoke(boot, new object[] { 9 });
            Check("L6 越界编号给明确提示",
                ((string)t.GetField("_lastResult", F).GetValue(boot)).Contains("只提供"),
                (string)t.GetField("_lastResult", F).GetValue(boot));

            if (hud != null && hud.canvas != null)
                UnityEngine.Object.DestroyImmediate(hud.canvas.gameObject);
            UnityEngine.Object.DestroyImmediate(bootGo);
        }


        // L7《调平》：用只读模型（GreyboxBalance）把「每层掉血占比」钉成曲线断言。
        // 这不是手感验收，只是防止以后改敌人数值时把曲线改回「某层白给 / 某层必死 / 层间倒挂」。
        private static void TestDifficultyCurve()
        {
            var rows = GreyboxBalance.Compute();
            Check("L7 曲线：五层都有数据", rows.Count == 5, $"实际 {rows.Count}");

            var curve = "";
            bool monotonic = true;
            foreach (var r in rows) curve += $"{r.LayerName}{r.LossPercent:F0}% ";
            for (int i = 1; i < rows.Count; i++)
                if (rows[i].LossPercent + 0.5f < rows[i - 1].LossPercent) monotonic = false;

            Check("L7 曲线：掉血占比单调不减", monotonic, curve.Trim());
            Check("L7 曲线：每层在 3%–75%（不白给也不秒杀）",
                rows.TrueForAll(r => r.LossPercent >= 3f && r.LossPercent <= 75f), curve.Trim());
            Check("L7 曲线：天宫明显重于村（≥3 倍）",
                rows[4].LossPercent >= rows[0].LossPercent * 3f,
                $"村 {rows[0].LossPercent:F1}% → 天宫 {rows[4].LossPercent:F1}%");
            Check("L7 曲线：每层清场不超过 15 秒",
                rows.TrueForAll(r => r.ClearSeconds <= 15f),
                string.Join(" ", rows.ConvertAll(r => $"{r.LayerName}{r.ClearSeconds:F1}s")));
            Check("L7 曲线：单只敌人每击伤害逐层变重",
                GameDatabase.Enemies["enemy_clay"].AttackDamage < GameDatabase.Enemies["enemy_wolf"].AttackDamage &&
                GameDatabase.Enemies["enemy_wolf"].AttackDamage < GameDatabase.Enemies["enemy_soldier"].AttackDamage &&
                GameDatabase.Enemies["enemy_soldier"].AttackDamage < GameDatabase.Enemies["enemy_star"].AttackDamage,
                "5 < 6 < 9 < 12");
        }


        // L5《成局》：把「三选一 → 清 5 层 → 通关 → 死亡重生」整条链路跑进批处理。
        // 目的不是验数值，而是验「整局会不会断」——任何一步没接上，这条脚本立刻红，
        // 不用再靠人工从头玩一遍去发现。攻击走真实的 Attack()，不直接扣血，避免绕过命中与击杀结算。
        private static void TestFullRunScript()
        {
            var bootGo = new GameObject("RunScriptBoot");
            var boot = bootGo.AddComponent<GameBootstrap>();
            var t = boot.GetType();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            var update = t.GetMethod("Update", F);
            var attack = t.GetMethod("Attack", F);
            var advance = t.GetMethod("AdvanceLevel", F);
            var aliveEnemies = t.GetMethod("AliveEnemies", F);

            t.GetMethod("Start", F).Invoke(boot, null);
            bool startChoosing = (bool)t.GetField("_choosing", F).GetValue(boot);
            Check("L5 整局：开局进三选一", startChoosing, "Start 后应处于选择阶段");

            t.GetMethod("ConfirmOffer", F).Invoke(boot, new object[] { 0 });
            // 注意：AdvanceLevel 内部会 StartRun(false) 重建世界，玩家与敌人都换新对象。
            // 所以每一层都要重新取引用，不能只取一次（第一版就是这里炸的 MissingReference）。
            PlayerController player = null;
            List<EnemyController> enemies = null;

            var path = new List<string>();
            bool orderOk = true, allCleared = true;
            int totalKills = 0;
            string stuckAt = "";

            for (int stage = 0; stage < 5; stage++)
            {
                player = t.GetField("_player", F).GetValue(boot) as PlayerController;
                enemies = t.GetField("_enemies", F).GetValue(boot) as List<EnemyController>;
                int lvIdx = (int)t.GetField("_levelIndex", F).GetValue(boot);
                if (lvIdx != stage) orderOk = false;
                var def = LevelSystem.Get(lvIdx);
                path.Add(def == null ? "?" : def.Name);

                int guard = 0, lastAlive = -1, noProgress = 0;
                while ((int)aliveEnemies.Invoke(boot, null) > 0 && guard++ < 800)
                {
                    int aliveNow = (int)aliveEnemies.Invoke(boot, null);
                    if (aliveNow == lastAlive) noProgress++; else { noProgress = 0; lastAlive = aliveNow; }
                    if (noProgress > 60) { stuckAt = $"第 {stage + 1} 层，剩 {aliveNow} 只打不死"; break; }

                    foreach (var e in enemies)
                    {
                        if (e == null || e.IsDead) continue;
                        // 挪到身前 0.3 格：竖列/点/圆形/横条的横向容差都覆盖得住，
                        // 这样无论当前功法配的是哪把武器、哪个招式，Attack 都能真实命中。
                        e.transform.position = new Vector3(
                            player.transform.position.x + 0.3f * player.FacingX,
                            player.transform.position.y, -1f);
                        attack.Invoke(boot, null);
                        break;
                    }
                    update.Invoke(boot, null);
                }
                if ((int)aliveEnemies.Invoke(boot, null) > 0) allCleared = false;
                update.Invoke(boot, null);

                bool cleared = (bool)t.GetField("_cleared", F).GetValue(boot);
                if (!cleared) allCleared = false;

                if (stage < 4) advance.Invoke(boot, null);
            }

            totalKills = (int)t.GetField("_kills", F).GetValue(boot);
            bool victory = (bool)t.GetField("_victory", F).GetValue(boot);

            Check("L5 整局：五层按序推进", orderOk, "路径 " + string.Join("→", path));
            Check("L5 整局：每层都能清场", allCleared, stuckAt == "" ? "五层全部清空" : stuckAt);
            Check("L5 整局：击杀总数对得上", totalKills == 25,
                $"击杀 {totalKills}，五层应为 3+4+5+7+6=25");
            Check("L5 整局：天宫清场即通关", victory, $"victory={victory}");

            // 死亡 → 重生：把血量打到 0，Update 应自动结算并回到三选一。
            player = t.GetField("_player", F).GetValue(boot) as PlayerController;
            int deathsBefore = (int)t.GetField("_deaths", F).GetValue(boot);
            var hpBacking = typeof(PlayerController).GetField("<Hp>k__BackingField", F);
            if (hpBacking != null) hpBacking.SetValue(player, 0f);
            update.Invoke(boot, null);
            bool backToChoice = (bool)t.GetField("_choosing", F).GetValue(boot);
            int deathsAfter = (int)t.GetField("_deaths", F).GetValue(boot);
            Check("L5 整局：死亡后回到三选一",
                backToChoice && deathsAfter == deathsBefore + 1,
                $"死亡计数 {deathsBefore}→{deathsAfter}，选择阶段={backToChoice}");

            UnityEngine.Object.DestroyImmediate(bootGo);
        }


        // L5.5《增味》：内容广度。只看「够不够用」——每把武器四个招式槽填得满、形状分得开、
        // 功法槽位合法、所有 id 可达。数值平衡不在这里判断（那是 L7 的事）。
        private static void TestContentBreadth()
        {
            Check("L5.5 招式数量到位", GameDatabase.Moves.Count >= 12,
                $"当前 {GameDatabase.Moves.Count} 个招式（目标 12~14+）");
            Check("L5.5 武器含拳类",
                GameDatabase.Weapons.ContainsKey("fist") &&
                GameDatabase.Weapons["fist"].Category == WeaponCategory.Fist,
                "崩山拳应为 Fist 类，拳诀才配得到武器");

            int badWeapon = 0;
            string weaponDetail = "";
            foreach (var w in GameDatabase.Weapons.Values)
            {
                int n = 0;
                var shapes = new HashSet<DamageShape>();
                foreach (var mv in GameDatabase.Moves.Values)
                {
                    if (mv.IsUniversal || mv.AllowedCategory != w.Category) continue;
                    n++;
                    shapes.Add(mv.Shape);
                }
                if (n < 4 || shapes.Count < 3)
                {
                    badWeapon++;
                    weaponDetail += $"{w.Name}:{n}招/{shapes.Count}形 ";
                }
            }
            Check("L5.5 每把武器专属招式≥4 且形状≥3", badWeapon == 0,
                weaponDetail == "" ? $"{GameDatabase.Weapons.Count} 把武器全部达标" : weaponDetail);

            int badBook = 0;
            string bookDetail = "";
            foreach (var b in GameDatabase.ArtBooks.Values)
            {
                if (b.MoveIds.Count == 0 || b.MoveIds.Count > 4)
                {
                    badBook++;
                    bookDetail += $"{b.Name}({b.MoveIds.Count}招) ";
                }
                foreach (var id in b.MoveIds)
                    if (!GameDatabase.Moves.ContainsKey(id)) { badBook++; bookDetail += "坏招式id:" + id + " "; }
                foreach (var id in b.MindIds)
                    if (!GameDatabase.Minds.ContainsKey(id)) { badBook++; bookDetail += "坏心法id:" + id + " "; }
            }
            Check("L5.5 功法槽位合法（1~4 且 id 可达）", badBook == 0,
                bookDetail == "" ? $"{GameDatabase.ArtBooks.Count} 本功法全部合法" : bookDetail);

            // 泛用招式必须三类武器都吃得到，否则某把武器会无招可用。
            int universal = 0;
            foreach (var mv in GameDatabase.Moves.Values)
                if (mv.IsUniversal) universal++;
            bool universalFitsAll = true;
            foreach (var w in GameDatabase.Weapons.Values)
                if (!GameDatabase.Moves["basic"].Fits(w.Category)) universalFitsAll = false;
            Check("L5.5 泛用招式覆盖所有武器类别", universal >= 2 && universalFitsAll,
                $"泛用 {universal} 个，basic 适配全部类别={universalFitsAll}");
        }

        private static void TestCategoryMatching()
        {
            var slash = GameDatabase.Moves["slashi"];
            var sweep = GameDatabase.Moves["sweep"];
            var basic = GameDatabase.Moves["basic"];
            var burst = GameDatabase.Moves["burst"];

            Check("剑招式不匹配棍棒", !slash.Fits(WeaponCategory.Staff), "slashi 只允许剑");
            Check("长柄招式匹配棍棒", sweep.Fits(WeaponCategory.Staff), "sweep 允许长柄");
            Check("泛用招式匹配三类", basic.Fits(WeaponCategory.Sword) && basic.Fits(WeaponCategory.Staff) && basic.Fits(WeaponCategory.Fist),
                "basic 应匹配全部类别");
            Check("泛用爆劲匹配棍棒", burst.Fits(WeaponCategory.Staff), "burst 允许长柄");
        }

        private static void TestBookWeaponBinding()
        {
            string swordWeapon = GameDatabase.PreferredWeaponIdForBook("book_sword");
            string staffWeapon = GameDatabase.PreferredWeaponIdForBook("book_staff");
            string swordText = swordWeapon ?? "(null)";
            string staffText = staffWeapon ?? "(null)";

            Check("剑诀自动配剑", swordWeapon == "sword", $"实际 {swordText}");
            Check("长柄诀自动配棍而非棒", staffWeapon == "staff", $"实际 {staffText}");
            Check("高阶剑诀自动配剑", GameDatabase.PreferredWeaponIdForBook("book_sword_high") == "sword",
                "青冥剑经 → 青锋剑");
            Check("高阶棍谱自动配棍", GameDatabase.PreferredWeaponIdForBook("book_staff_high") == "staff",
                "震山棍谱 → 玄木棍");
            // L5.5 起拳诀有专属武器，不再是「无对应武器」的占位书。
            Check("拳诀自动配拳", GameDatabase.PreferredWeaponIdForBook("book_fist") == "fist",
                $"寸劲拳诀 → {GameDatabase.PreferredWeaponIdForBook("book_fist") ?? "(null)"}");
        }

        private static void TestMindAreaDelta()
        {
            var sword = GameDatabase.Weapons["sword"];
            var slash = GameDatabase.Moves["slashi"];
            var plain = DamageDensity.Evaluate(sword, slash, null);
            var condensed = DamageDensity.Evaluate(sword, slash, new[] { GameDatabase.Minds["condense"] });
            var sharp = DamageDensity.Evaluate(sword, slash, new[] { GameDatabase.Minds["sharp"] });

            Check("缩面积心法提高劲压", condensed.Density > plain.Density,
                $"基础 {plain.Density:F1} → 凝劲 {condensed.Density:F1}");
            Check("锋锐同时加伤害缩面积", sharp.Density > plain.Density,
                $"基础 {plain.Density:F1} → 锋锐 {sharp.Density:F1}");
            Check("面积钳制不被缩到 0", condensed.Area >= DamageDensity.MinArea,
                $"实际面积 {condensed.Area:F1}");
        }

        private static void TestMinAreaThreshold()
        {
            var dummy = new MoveDef("test", "测试", 10f, 0, DamageShape.Point, WeaponCategory.Sword);
            var r = DamageDensity.Evaluate(GameDatabase.Weapons["sword"], dummy, null);
            Check("最小面积阈值生效", r.Area >= DamageDensity.MinArea,
                $"面积被钳制到 {r.Area:F1}，下限 {DamageDensity.MinArea}");
        }

        private static void TestMetaProgression()
        {
            var meta = new MetaProgression();
            Check("初始池含剑诀", meta.IsUnlocked("book_sword"), "初始解锁 book_sword");
            Check("初始池含长柄诀", meta.IsUnlocked("book_staff"), "初始解锁 book_staff");
            Check("初始池不是全部功法", meta.Unlocked.Count < GameDatabase.ArtBooks.Count,
                $"初始 {meta.Unlocked.Count} / 共 {GameDatabase.ArtBooks.Count} 本，留出可解锁空间");
            Check("随机三本不超上限", meta.Offer.Count <= 3, $"实际 {meta.Offer.Count} 本");
            bool fresh = meta.Unlock("book_fist");
            Check("新解锁返回 true", fresh, "首次解锁 book_fist 返回真");
            Check("解锁新功法后仍在池", meta.IsUnlocked("book_fist") && meta.IsUnlocked("book_sword"),
                "旧功法不丢失");
            bool again = meta.Unlock("book_fist");
            Check("重复解锁返回 false", !again, "已在池则不算新解锁");
            var offerList = new List<string>(meta.Offer);
            Check("随机供选不含未解锁", !offerList.Contains("book_sword_high") || meta.IsUnlocked("book_sword_high"),
                "供选只来自解锁池");
        }

        private static void TestPreservationVisibility()
        {
            // 复现用户反馈：只有 2 本且都在池里时，保留看不出效果。
            // 现在补到 5 本、初始只解锁 2 本，保留一本未解锁的高阶功法应当让池子变大。
            var meta = new MetaProgression();
            int before = meta.Unlocked.Count;
            bool wasLocked = !meta.IsUnlocked("book_sword_high");
            bool newly = meta.Unlock("book_sword_high");
            Check("保留未解锁功法能扩大池", wasLocked && newly && meta.Unlocked.Count == before + 1,
                $"解锁池 {before} → {meta.Unlocked.Count} 本");

            // 已解锁功法再保留不应重复计数
            int afterFirst = meta.Unlocked.Count;
            bool dup = meta.Unlock("book_sword_high");
            Check("已解锁功法不重复进池", !dup && meta.Unlocked.Count == afterFirst,
                $"重复解锁后仍 {meta.Unlocked.Count} 本");

            // 随机供选来自解锁池，且池大于供选数时供选应覆盖多种功法
            var offer = new List<string>(meta.Offer);
            Check("供选来自解锁池", offer.TrueForAll(id => meta.IsUnlocked(id)),
                $"供选 {string.Join(",", offer)}");
            Check("池足够时供选有 3 本", offer.Count == 3, $"实际 {offer.Count} 本");
        }

        // v0.22 重生三选一：完整流程测试（需要实例化 GameBootstrap，批处理可直接跑）。
        private static void TestOfferChoiceFlow()
        {
            var bootGo = new GameObject("SelfTestBoot");
            var boot = bootGo.AddComponent<GameBootstrap>();
            var t = boot.GetType();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            t.GetMethod("Start", F).Invoke(boot, null);

            bool choosing = (bool)t.GetField("_choosing", F).GetValue(boot);
            Check("开局进入三选一", choosing, "初始解锁池 2 本，Start 后应处于选择阶段");

            var choices = (List<string>)t.GetField("_offerChoices", F).GetValue(boot);
            var meta = (MetaProgression)t.GetField("_meta", F).GetValue(boot);
            bool distinct = new HashSet<string>(choices).Count == choices.Count;
            Check("候选来自解锁池且不重复",
                choices.Count > 1 && distinct && choices.TrueForAll(meta.IsUnlocked),
                $"候选 {choices.Count} 本：{string.Join(",", choices)}");

            var enemiesInChoice = (List<EnemyController>)t.GetField("_enemies", F).GetValue(boot);
            Check("选择阶段不放敌人", enemiesInChoice.Count == 0, $"实际 {enemiesInChoice.Count} 只");

            t.GetMethod("ConfirmOffer", F).Invoke(boot, new object[] { 9 });
            bool stillChoosing = (bool)t.GetField("_choosing", F).GetValue(boot);
            Check("越界选项不开局", stillChoosing, "ConfirmOffer(9) 后仍在选择阶段");

            string picked = choices[1];
            t.GetMethod("ConfirmOffer", F).Invoke(boot, new object[] { 1 });
            bool notChoosing = !(bool)t.GetField("_choosing", F).GetValue(boot);
            var carried = (List<string>)t.GetField("_carriedBooks", F).GetValue(boot);
            Check("确认后退出选择阶段", notChoosing, "ConfirmOffer(1) 开始新局");
            Check("只带选中一本（替换全部）", carried.Count == 1 && carried[0] == picked,
                $"携带 {string.Join(",", carried)}，应只有 {picked}");
            var enemiesAfter = (List<EnemyController>)t.GetField("_enemies", F).GetValue(boot);
            Check("新局已生成敌人", enemiesAfter.Count > 0, $"实际 {enemiesAfter.Count} 只");

            // 池只剩 1 本：不应进入选择阶段，直接带唯一一本开局（策划书 4.3 退化行为）
            var unlocked = (HashSet<string>)typeof(MetaProgression).GetField("_unlocked", F).GetValue(meta);
            unlocked.Clear();
            unlocked.Add("book_staff");
            meta.RollOffer();
            t.GetMethod("EnterChoicePhase", F).Invoke(boot, null);
            bool choosing2 = (bool)t.GetField("_choosing", F).GetValue(boot);
            var carried2 = (List<string>)t.GetField("_carriedBooks", F).GetValue(boot);
            Check("池只剩1本不进选择", !choosing2, "单本池退化为固定选择");
            Check("单本池直接带上并开局", carried2.Count == 1 && carried2[0] == "book_staff",
                $"携带 {string.Join(",", carried2)}");

            var hud = t.GetField("_hudText", F).GetValue(boot) as UnityEngine.UI.Text;
            if (hud != null && hud.canvas != null)
                UnityEngine.Object.DestroyImmediate(hud.canvas.gameObject);
            UnityEngine.Object.DestroyImmediate(bootGo);
        }

        private static void TestCultivation()
        {
            Check("功法满级=9", CultivationSystem.MaxLevel == 9, $"实际 {CultivationSystem.MaxLevel}");
            Check("保留门槛=6层", CultivationSystem.PreserveLevel == 6, $"实际 {CultivationSystem.PreserveLevel}");
            Check("强化节点=3/6/9",
                CultivationSystem.HasStrengthen(3) && CultivationSystem.HasStrengthen(6) &&
                CultivationSystem.HasStrengthen(9) && !CultivationSystem.HasStrengthen(4),
                "3/6/9 有强化，4 层没有");
            Check("高级地图经验加成",
                CultivationSystem.MapExpCoefficient(9) > CultivationSystem.MapExpCoefficient(6) &&
                CultivationSystem.MapExpCoefficient(6) > CultivationSystem.MapExpCoefficient(1),
                $"村1={CultivationSystem.MapExpCoefficient(1):F1} 渊6={CultivationSystem.MapExpCoefficient(6):F1} 天宫9={CultivationSystem.MapExpCoefficient(9):F1}");
            Check("高阶功法更难升层",
                CultivationSystem.ExpToNext(ArtTier.High, 0) > CultivationSystem.ExpToNext(ArtTier.Low, 0),
                $"低级 {CultivationSystem.ExpToNext(ArtTier.Low, 0):F0} < 高阶 {CultivationSystem.ExpToNext(ArtTier.High, 0):F0}");

            var s = new CultivationState("book_sword");
            CultivationSystem.GainExp(s, 100f, 9); // 天宫经验 2.5 倍 = 250
            Check("经验按地图等级加成", Mathf.Approximately(s.Exp, 250f), $"基础100→实际 {s.Exp:F0}");
            int up = CultivationSystem.TryLevelUp(s, ArtTier.Low);
            // 低阶 0→1 需 100，1→2 需 150，250 经验恰好连升两级，余额清零
            Check("升级消费经验并连升", up == 2 && s.Level == 2 && s.Exp < 1f,
                $"升 {up} 级，当前 {s.Level} 层，余 {s.Exp:F0}");

            var low = new CultivationState("book_sword") { Level = 6 };
            var mid = new CultivationState("book_staff") { Level = 5 };
            var preserved = CultivationSystem.SettleDeath(new[] { low, mid });
            Check("6层保留5层不留", preserved.Count == 1 && preserved[0] == "book_sword",
                $"保留 {string.Join(",", preserved)}");

            var carried = new List<string> { "a", "b", "c" };
            Check("携带上限=3", !CultivationSystem.CanCarry(carried, "d") && CultivationSystem.CanCarry(carried, "a"),
                "第三本后拒绝新功法，已带的允许重复选取");

            var maxed = new CultivationState("book_sword") { Level = 9 };
            CultivationSystem.GainExp(maxed, 1000f, 9);
            Check("满级不再获得经验", Mathf.Approximately(maxed.Exp, 0f), $"满级经验 {maxed.Exp:F0}");
        }

        private static void TestCultivationMultiplier()
        {
            float m0 = CultivationSystem.TotalMultiplier(0);
            float m3 = CultivationSystem.TotalMultiplier(3);
            float m6 = CultivationSystem.TotalMultiplier(6);
            float m9 = CultivationSystem.TotalMultiplier(9);
            Check("0层倍率=1不影响基础", Mathf.Approximately(m0, 1f), $"0 层 ×{m0:F2}");
            Check("层数倍率单调递增", m0 < m3 && m3 < m6 && m6 < m9,
                $"0={m0:F2} 3={m3:F2} 6={m6:F2} 9={m9:F2}");
            Check("强化节点有额外加成", m3 > 1.15f && m6 > 1.30f && m9 > 1.45f,
                "3/6/9 层在每层+5%之上有节点加成");
            Check("满级倍率不超 2", m9 < 2f, $"9 层 ×{m9:F2}");

            var sword = GameDatabase.Weapons["sword"];
            var slash = GameDatabase.Moves["slashi"];
            var minds = new[] { GameDatabase.Minds["power"], GameDatabase.Minds["focus"] };
            var lv0 = DamageDensity.Evaluate(sword, slash, minds, m0);
            var lv9 = DamageDensity.Evaluate(sword, slash, minds, m9);
            Check("功法层数放大伤害", lv9.EffectiveDamage > lv0.EffectiveDamage * 1.5f,
                $"0层 {lv0.EffectiveDamage:F1} → 9层 {lv9.EffectiveDamage:F1}");
        }

        private static void TestDefaultModeAcceptance()
        {
            // v0.8 起 GameBootstrap 默认走倍率模式，这里验证核心验收标准未被破坏
            var sword = GameDatabase.Weapons["sword"];
            var slash = GameDatabase.Moves["slashi"];
            var pierce = GameDatabase.Moves["pierce"];
            var minds = new[] { GameDatabase.Minds["power"], GameDatabase.Minds["focus"] };

            var slashR = DamageDensity.Evaluate(sword, slash, minds, 1f);
            Check("倍率默认横斩破土", DamageDensity.CanBreak(slashR, DestructibleTerrain.SoilHardness),
                $"劲压 {slashR.Density:F1} vs 土 {DestructibleTerrain.SoilHardness}");
            Check("倍率默认横斩不破金铁", !DamageDensity.CanBreak(slashR, DestructibleTerrain.MetalHardness),
                $"劲压 {slashR.Density:F1} vs 金铁 {DestructibleTerrain.MetalHardness}");

            var pierceR = DamageDensity.Evaluate(sword, pierce, minds, 1f);
            Check("倍率默认刺击破金铁", DamageDensity.CanBreak(pierceR, DestructibleTerrain.MetalHardness),
                $"劲压 {pierceR.Density:F1} vs 金铁 {DestructibleTerrain.MetalHardness}");
        }

        private static void TestDatabaseIntegrity()
        {
            bool allValid = true;
            string detail = "";
            foreach (var kv in GameDatabase.ArtBooks)
            {
                var book = kv.Value;
                bool movesOk = book.MoveIds.TrueForAll(id => GameDatabase.Moves.ContainsKey(id));
                bool mindsOk = book.MindIds.TrueForAll(id => GameDatabase.Minds.ContainsKey(id));
                bool slotOk = book.SlotCount == 4;
                if (!movesOk || !mindsOk || !slotOk)
                {
                    allValid = false;
                    detail += $"{book.Id}(槽{book.SlotCount}/招{book.MoveIds.Count}/心{book.MindIds.Count}) ";
                }
            }
            Check("所有功法引用有效", allValid, allValid ? "5 本功法均无悬挂引用" : detail);

            var swordBook = GameDatabase.ArtBooks["book_sword"];
            var staffBook = GameDatabase.ArtBooks["book_staff"];
            Check("剑诀只含剑系和泛用招式",
                swordBook.MoveIds.TrueForAll(id => GameDatabase.Moves[id].Fits(WeaponCategory.Sword)),
                "剑诀招式都能配剑");
            Check("长柄诀只含长柄和泛用招式",
                staffBook.MoveIds.TrueForAll(id => GameDatabase.Moves[id].Fits(WeaponCategory.Staff)),
                "长柄诀招式都能配棍棒");

            bool categoryOk = true;
            string badBook = "";
            foreach (var kv in GameDatabase.ArtBooks)
            {
                var b = kv.Value;
                if (!b.MoveIds.TrueForAll(id => GameDatabase.Moves[id].Fits(b.Category)))
                {
                    categoryOk = false;
                    badBook += b.Id + " ";
                }
            }
            Check("全部功法招式不越类别", categoryOk,
                categoryOk ? "5 本功法招式都匹配自身类别" : "越界: " + badBook);
        }

        // v0.18：粒子物理并入主项目后的核心闭环与坐标映射。
        private static void TestParticleTerrain()
        {
            var soil = new ParticleSandbox.ParticleGrid(10, 6);
            soil.FillRow(3, ParticleSandbox.Particle.Soil);
            // v0.31 起威力沿路径逐格消耗，3.5 只够碎第一格土（耗 2），余下 1.5 补不满第二格。
            var slashSoil = soil.ApplyImpact(3, 3, ParticleSandbox.DamageShape.Horizontal, 4, 3.5f);
            Check("粒子地形横斩破土：威力逐格消耗", slashSoil.Broken == 1 && slashSoil.Damaged >= 1,
                $"碎 {slashSoil.Broken}，积累 {slashSoil.Damaged}（旧版会一次碎 4 格）");

            var metal = new ParticleSandbox.ParticleGrid(10, 6);
            metal.FillRow(3, ParticleSandbox.Particle.Metal);
            // 劲压 3.5 低于金铁下限 4：不碎、不积累、不硬化，后面几格也完全不受影响。
            var slashMetal = metal.ApplyImpact(3, 3, ParticleSandbox.DamageShape.Horizontal, 4, 3.5f);
            Check("粒子地形横斩打不动金铁（低于下限）",
                slashMetal.Broken == 0 && slashMetal.Damaged == 0 && slashMetal.Hardened == 0,
                $"碎 {slashMetal.Broken}，积累 {slashMetal.Damaged}，硬化 {slashMetal.Hardened}");

            var pierce = new ParticleSandbox.ParticleGrid(10, 6);
            pierce.Set(3, 3, ParticleSandbox.Particle.Metal());
            var pierceMetal = pierce.ApplyImpact(3, 3, ParticleSandbox.DamageShape.Point, 1, 25.2f);
            Check("粒子地形刺击破金铁", pierceMetal.Broken == 1,
                $"碎 {pierceMetal.Broken} 格金铁");

            // v0.31：下限~上限的中间区间既积累伤害又加工硬化。
            // 硬化只抬高上限、不拉长血条，否则一边攒伤害一边涨生命，永远砸不烂。
            var hardenGrid = new ParticleSandbox.ParticleGrid(8, 6);
            hardenGrid.Set(3, 3, ParticleSandbox.Particle.Metal());
            var midHit = hardenGrid.ApplyImpact(3, 3, ParticleSandbox.DamageShape.Point, 1, 8f);
            var metalCell = hardenGrid.At(3, 3);
            float cellTough = metalCell == null ? 0f : metalCell.Toughness;
            float cellLife = metalCell == null ? 0f : metalCell.Life;
            Check("金属中间区间：积累伤害 + 硬化，血条不变",
                midHit.Broken == 0 && midHit.Damaged == 1 && cellTough > 12f &&
                Mathf.Approximately(cellLife, 8f),
                $"碎 {midHit.Broken}，积累 {midHit.Damaged}，韧性 {cellTough}，血条 {cellLife}");
            Check("金属硬化有上限", Mathf.Approximately(ParticleSandbox.Particle.Metal().HardeningCap, 20f),
                $"上限 {ParticleSandbox.Particle.Metal().HardeningCap}");

            var debris = new ParticleSandbox.ParticleGrid(10, 6);
            debris.Set(3, 2, ParticleSandbox.Particle.Soil());
            debris.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Point, 1, 3.5f);
            int moved = debris.StepGravity();
            Check("粒子地形碎屑下落", moved > 0 && debris.At(3, 3) != null &&
                debris.At(3, 3).Kind == ParticleSandbox.ParticleKind.Debris,
                $"移动 {moved} 个，落到 y=3");

            Check("世界 y 与粒子 y 双向映射", ParticleTerrain.WorldToGridY(3, 6) == 2 &&
                ParticleTerrain.GridToWorldY(2, 6) == 3,
                "world3→grid2，grid2→world3（height=6）");

            var soilColor = ParticleTerrain.ColorFor(ParticleSandbox.Particle.Soil());
            var debrisColor = ParticleTerrain.ColorFor(new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            var metalColor = ParticleTerrain.ColorFor(ParticleSandbox.Particle.Metal());
            Check("粒子地形材质颜色可区分", soilColor.r != debrisColor.r && soilColor.r != metalColor.r,
                $"土{soilColor.r} 屑{debrisColor.r} 金{metalColor.r}");

            // 凹陷可视化：同一块金属被反复轰击后颜色必须变暗，且分级（1/3/6 次三档）。
            var fresh = ParticleSandbox.Particle.Metal();
            var dent1 = ParticleSandbox.Particle.Metal(); dent1.DentCount = 1;
            var dent3 = ParticleSandbox.Particle.Metal(); dent3.DentCount = 3;
            var dent6 = ParticleSandbox.Particle.Metal(); dent6.DentCount = 6;
            var c0 = ParticleTerrain.ColorFor(fresh);
            var c1 = ParticleTerrain.ColorFor(dent1);
            var c3 = ParticleTerrain.ColorFor(dent3);
            var c6 = ParticleTerrain.ColorFor(dent6);
            Check("凹陷着色逐级变暗", c1.r < c0.r && c3.r < c1.r && c6.r < c3.r,
                $"亮度 {c0.r}→{c1.r}→{c3.r}→{c6.r}");
            Check("凹陷不影响非凹陷格", c0.r == 96,
                $"未受击金属亮度 {c0.r}（期望 96）");

            // 硬化到顶也必须仍是冷色：土是暖褐（r 最大），金铁是青灰（b 最大），色相相反才分得开。
            // v0.31 起硬化表现改为「加深」（用户口径），所以判据从「比土亮 40」改成「比土暗 40」。
            var hardened = ParticleSandbox.Particle.Metal();
            hardened.Toughness = 20f;
            var cMax = ParticleTerrain.ColorFor(hardened);
            var cMaxDent = ParticleSandbox.Particle.Metal();
            cMaxDent.Toughness = 20f;
            cMaxDent.DentCount = 6;
            var cWorst = ParticleTerrain.ColorFor(cMaxDent);
            Check("硬化后金铁仍是冷色且明显比土暗",
                cMax.b > cMax.r && cMax.r < soilColor.r - 40,
                $"硬化金铁 {cMax.r}/{cMax.g}/{cMax.b} vs 土 {soilColor.r}/{soilColor.g}/{soilColor.b}");
            Check("硬化+凹陷最深处仍与土可辨",
                cWorst.b > cWorst.r && cWorst.g < soilColor.g - 20,
                $"最深凹陷 {cWorst.r}/{cWorst.g}/{cWorst.b} vs 土 {soilColor.r}/{soilColor.g}/{soilColor.b}");
        }

        // ── L8《承重》：脏区重绘 ──────────────────────────────────────────────
        // 核心验收是「脏区局部更新的纹理必须和整图全量重绘逐像素一致」。
        // 漏标任何一格（碎屑 Age 变化、余波夯实的后格、重力搬动）都会在这里显出差异，
        // 比肉眼看截图可靠得多。
        private static void TestDirtyRect()
        {
            var go = new GameObject("DirtyRectTerrain");
            var terrain = go.AddComponent<ParticleTerrain>();
            terrain.Generate(20, 12);

            var texField = typeof(ParticleTerrain).GetField("_texture", BindingFlags.Instance | BindingFlags.NonPublic);
            var gridField = typeof(ParticleTerrain).GetField("_grid", BindingFlags.Instance | BindingFlags.NonPublic);
            var tex = texField == null ? null : texField.GetValue(terrain) as Texture2D;
            var grid = gridField == null ? null : gridField.GetValue(terrain) as ParticleSandbox.ParticleGrid;
            Check("L8 取到地形纹理与网格", tex != null && grid != null,
                tex == null ? "_texture 为空" : $"{tex.width}×{tex.height}");
            if (tex == null || grid == null) return;

            int totalCells = terrain.Width * terrain.Height;
            int row = ParticleTerrain.GroundY - 1; // 地表那一行，玩家脚下

            // 1) 一次横斩只该动几格：证明走的是局部重绘，不是整图。
            //    起点取 x=6：避开 x=0/5/10 的金属列（劲压 3.5 打不动金属，会一格都不碎）。
            terrain.ResetRenderStats();
            terrain.ApplyImpact(6, row, 3.5f, DamageShape.Horizontal, 4, 1, 0);
            int painted = terrain.LastRefreshCells;
            Check("L8 单次横斩只重绘少数格", painted > 0 && painted <= 8,
                $"重绘 {painted} 格 / 全场 {totalCells} 格");

            // 2) 破坏后逐像素一致
            int diffBreak = CountPixelDiffAfterFull(terrain, tex);
            Check("L8 破坏后脏区结果与全量重绘逐像素一致", diffBreak == 0, $"不一致像素 {diffBreak}");

            // 2b) 防「两边都是空的」假通过：首格应变成碎屑亮黄，远处完好格仍是土色。
            var px = tex.GetPixels32();
            int ppc = ParticleTerrain.PixelsPerCell;
            int texW = tex.width;
            var hitPx = px[(row * ppc + ppc / 2) * texW + (6 * ppc + ppc / 2)];
            var farPx = px[(row * ppc + ppc / 2) * texW + (17 * ppc + ppc / 2)];
            Check("L8 纹理内容真的变了（首格碎屑黄 / 远处土色）",
                hitPx.a == 255 && hitPx.r > 200 && farPx.a == 255 && farPx.r == 115,
                $"首格 {hitPx.r},{hitPx.g},{hitPx.b},{hitPx.a} / 远处 {farPx.r},{farPx.g},{farPx.b},{farPx.a}");

            // 3) 碎屑淡出：Age 每拍都改颜色，漏标就会卡在亮黄那一帧。
            for (int i = 0; i < 3; i++) terrain.StepDebrisLife();
            int diffFade = CountPixelDiffAfterFull(terrain, tex);
            Check("L8 碎屑淡出期间脏区结果与全量一致", diffFade == 0, $"不一致像素 {diffFade}");

            // 4) 重力搬动：碎屑换格时出发格与落点格两侧都要重画。
            SetTerrainCell(terrain, 3, 8, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            terrain.StepGravity();
            terrain.StepGravity();
            int diffGravity = CountPixelDiffAfterFull(terrain, tex);
            Check("L8 碎屑重力搬动后脏区结果与全量一致", diffGravity == 0, $"不一致像素 {diffGravity}");

            // 5) 没有脏格时不该产生重绘（重力步进绝大多数拍属于这种情况）。
            for (int i = 0; i < ParticleSandbox.ParticleGrid.DebrisLifetime + 1; i++)
            {
                terrain.StepGravity();
                terrain.StepDebrisLife();
            }
            int callsBefore = terrain.RefreshCalls;
            int movedStill = terrain.StepGravity();
            Check("L8 无变化的一拍不重绘",
                movedStill == 0 && terrain.RefreshCalls == callsBefore,
                $"移动 {movedStill}、重绘次数 {callsBefore}→{terrain.RefreshCalls}");

            // 6) 脏格去重：同一格连续标脏只算一次。
            grid.ClearDirty();
            grid.MarkDirty(1, 1);
            grid.MarkDirty(1, 1);
            grid.MarkDirty(2, 1);
            Check("L8 同一格重复标脏只算一次", grid.DirtyCount == 2, $"脏格 {grid.DirtyCount}");

            // 7) 全量重绘后脏区必须清空，否则下次会白重画一遍。
            terrain.RefreshAll();
            Check("L8 全量重绘后脏区清空", grid.DirtyCount == 0, $"残留脏格 {grid.DirtyCount}");
        }

        // 先抓当前纹理，再强制全量重绘，逐像素比对，返回不一致的像素数。
        private static int CountPixelDiffAfterFull(ParticleTerrain terrain, Texture2D tex)
        {
            var local = tex.GetPixels32();
            terrain.RefreshAll();
            var full = tex.GetPixels32();
            int diff = 0;
            for (int i = 0; i < local.Length; i++)
            {
                var a = local[i];
                var b = full[i];
                if (a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a) diff++;
            }
            return diff;
        }

        // 粒子规模/性能压测：纯逻辑层，不建 Texture2D、不进渲染，避免把画面帧率问题混进来。
        // 128×96 是「未来实战尺寸的假设」，当前灰盒实际网格为 32×12；这里只测数量级与正确性。
        private static int CountParticles(ParticleSandbox.ParticleGrid g)
        {
            int n = 0;
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                    if (g.At(x, y) != null) n++;
            return n;
        }

        // 直接改地形某一格（自测造地形用，绕开 ApplyImpact 的威力判定）。
        // 后面 L5 的端到端剧本也会用它搭场景，所以放在公共区。
        private static void SetTerrainCell(ParticleTerrain terrain, int worldX, int worldY,
            ParticleSandbox.Particle particle)
        {
            if (terrain == null || particle == null) return;
            var f = typeof(ParticleTerrain).GetField("_grid",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var g = f == null ? null : f.GetValue(terrain);
            var set = g == null ? null : g.GetType().GetMethod("Set");
            if (set == null) return;
            set.Invoke(g, new object[]
            {
                worldX, ParticleTerrain.WorldToGridY(worldY, terrain.Height), particle
            });
        }

        private static int CountKind(ParticleSandbox.ParticleGrid g, ParticleSandbox.ParticleKind kind)
        {
            int n = 0;
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    var p = g.At(x, y);
                    if (p != null && p.Kind == kind) n++;
                }
            return n;
        }

        private static void TestParticlePerformance()
        {
            // 1) 大网格步进耗时：棋盘格碎屑，遍历与移动都发生；先预热抵消 JIT。
            const int pw = 128;
            const int ph = 96;
            var perf = new ParticleSandbox.ParticleGrid(pw, ph);
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                    if ((x + y) % 2 == 0)
                        perf.Set(x, y, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            for (int i = 0; i < 5; i++) perf.StepGravity();

            const int iterations = 100;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++) perf.StepGravity();
            sw.Stop();
            double avgMs = sw.Elapsed.TotalMilliseconds / iterations;
            Results.Add($"[INFO] 大网格步进耗时 — {pw}×{ph}={pw * ph} 格，{iterations} 次平均 {avgMs:F3} ms/次（纯逻辑，批处理编辑器环境，非游戏帧率；当前实际网格 32×12）");
            Check("大网格步进耗时在有界范围", avgMs >= 0 && avgMs < 100.0,
                $"平均 {avgMs:F3} ms/次（上限 100ms 仅防性能灾难，非帧率目标）");

            // 2) 粒子守恒：反复重力步进不凭空增减粒子。
            // v0.32 起碎屑会老化消失，所以守恒只对「重力搬动」成立；老化由 Q12 一组断言单独管。
            var cons = new ParticleSandbox.ParticleGrid(64, 48);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 64; x++)
                {
                    int m = (x + y) % 3;
                    if (m == 0) cons.Set(x, y, ParticleSandbox.Particle.Soil());
                    else if (m == 1) cons.Set(x, y, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
                }
            int before = CountParticles(cons);
            for (int i = 0; i < 200; i++) cons.StepGravity();
            int after = CountParticles(cons);
            Check("粒子守恒：200 次重力步进不增减粒子", before == after,
                $"粒子总数 {before}→{after}");

            // 3) 长时间运行后趋于稳定：末次步进不再有粒子移动。
            int lastMoved = cons.StepGravity();
            Check("长时间运行后粒子场稳定", lastMoved == 0,
                $"第 201 次步进移动 {lastMoved} 个");

            // 3b) 最坏情况：整张网格全是碎屑（长期游玩后碎屑堆满），量出堆积上限。
            // 生命值（Damage/Life）只在 ApplyImpact 时按路径读写，StepGravity 完全不碰它，
            // 所以这一项能代表「加血条后」的堆积成本，两者无关。
            var packed = new ParticleSandbox.ParticleGrid(pw, ph);
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                    packed.Set(x, y, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            for (int i = 0; i < 5; i++) packed.StepGravity();
            var swPacked = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++) packed.StepGravity();
            swPacked.Stop();
            double packedMs = swPacked.Elapsed.TotalMilliseconds / iterations;
            Results.Add($"[INFO] 全碎屑极端堆积 — {pw}×{ph}={pw * ph} 个碎屑全在场，{iterations} 次平均 {packedMs:F3} ms/次（最坏情况；实际碎屑数受破坏格数限制）");
            Check("全碎屑极端堆积步进有界", packedMs >= 0 && packedMs < 200.0,
                $"平均 {packedMs:F3} ms/次");

            // 3c) 逐格血条的一次冲击成本：128×96 全金属，单次 ApplyImpact 走 8 格路径。
            var hpGrid = new ParticleSandbox.ParticleGrid(pw, ph);
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                    hpGrid.Set(x, y, ParticleSandbox.Particle.Metal());
            // 每次先把 8 格复位成完好金属，否则打两下就碎了、后面全在打空气，测不准。
            const int hpIter = 200;
            var swHp = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < hpIter; i++)
            {
                for (int k = 0; k < 8; k++) hpGrid.Set(pw / 2 + k, ph / 2, ParticleSandbox.Particle.Metal());
                hpGrid.ApplyImpact(pw / 2, ph / 2, ParticleSandbox.DamageShape.Horizontal, 8, 8f, 1, 0);
            }
            swHp.Stop();
            double hpMs = swHp.Elapsed.TotalMilliseconds / hpIter;
            Results.Add($"[INFO] 逐格血条冲击 — 8 格路径单次 {hpMs:F4} ms（含伤害积累与硬化判定，与网格总格数无关）");
            Check("逐格血条冲击成本可忽略", hpMs >= 0 && hpMs < 1.0, $"单次 {hpMs:F4} ms");

            // 4) 碎屑确实沉降到底部，未丢失到网格外。
            int bottomDebris = 0;
            for (int x = 0; x < cons.Width; x++)
            {
                var p = cons.At(x, cons.Height - 1);
                if (p != null && p.Kind == ParticleSandbox.ParticleKind.Debris) bottomDebris++;
            }
            Check("碎屑沉降到底部且未丢失", bottomDebris > 0,
                $"底行碎屑 {bottomDebris} 个，总数仍为 {CountParticles(cons)}");

            // 5) 破碎守恒：固体被击碎只转为碎屑，不凭空产生或消失粒子。
            var breakGrid = new ParticleSandbox.ParticleGrid(16, 8);
            breakGrid.FillRow(4, ParticleSandbox.Particle.Soil);
            int soilBefore = CountKind(breakGrid, ParticleSandbox.ParticleKind.Soil);
            // 用远超 6 格累加上限的劲压，保证这一击能把 6 格全打穿（威力逐格消耗模型下才有意义）。
            var br = breakGrid.ApplyImpact(8, 4, ParticleSandbox.DamageShape.Horizontal, 6, 100f);
            int soilAfter = CountKind(breakGrid, ParticleSandbox.ParticleKind.Soil);
            int debrisAfter = CountKind(breakGrid, ParticleSandbox.ParticleKind.Debris);
            Check("破碎守恒：固体转碎屑数量相符", br.Broken == 6 && soilBefore - soilAfter == 6 && debrisAfter == 6,
                $"碎 {br.Broken}，土 {soilBefore}→{soilAfter}，屑 {debrisAfter}");

            // ===== v0.32 Q12 碎屑短暂飞散后消失 =====
            // 老化与重力刻意分开：StepGravity 只搬动不增减（上面的守恒断言管它），
            // StepDebrisLife 才让碎屑到期消失。两者分开才能说清是哪一侧出的问题。
            int life = ParticleSandbox.ParticleGrid.DebrisLifetime;

            var ageGrid = new ParticleSandbox.ParticleGrid(6, 6);
            ageGrid.Set(2, 1, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            for (int i = 0; i < life - 1; i++) ageGrid.StepDebrisLife();
            bool aliveBeforeExpiry = ageGrid.CountDebris() == 1;
            int clearedOnExpiry = ageGrid.StepDebrisLife();
            Check("碎屑老化：寿命内保留", aliveBeforeExpiry,
                $"第 {life - 1} 拍仍有碎屑 {ageGrid.CountDebris() + clearedOnExpiry} 个");
            Check("碎屑老化：达寿命即消失", clearedOnExpiry == 1 && ageGrid.CountDebris() == 0,
                $"第 {life} 拍清除 {clearedOnExpiry} 个，剩余 {ageGrid.CountDebris()}");

            // 地形绝不能被老化掉：只有 Debris 参与老化，土/金铁/基底在场 3 倍寿命后必须还在。
            var keepGrid = new ParticleSandbox.ParticleGrid(6, 6);
            keepGrid.Set(0, 0, ParticleSandbox.Particle.Soil());
            keepGrid.Set(1, 0, ParticleSandbox.Particle.Metal());
            keepGrid.Set(2, 0, ParticleSandbox.Particle.Bedrock());
            for (int i = 0; i < life * 3; i++) keepGrid.StepDebrisLife();
            Check("碎屑老化：地形不受影响",
                keepGrid.At(0, 0) != null && keepGrid.At(1, 0) != null && keepGrid.At(2, 0) != null &&
                keepGrid.At(0, 0).Kind == ParticleSandbox.ParticleKind.Soil &&
                keepGrid.At(2, 0).Kind == ParticleSandbox.ParticleKind.Bedrock,
                $"土/金铁/基底 3×寿命后仍在场，剩余粒子 {CountParticles(keepGrid)}");

            // 悬空碎屑（Q08 碎屑悬空不落）到期同样消失，所以不必再单独做滚落/老化表现。
            var stuckGrid = new ParticleSandbox.ParticleGrid(6, 6);
            for (int x = 0; x < 6; x++) stuckGrid.Set(x, 5, ParticleSandbox.Particle.Bedrock());
            stuckGrid.Set(3, 4, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris));
            for (int i = 0; i < life; i++) { stuckGrid.StepGravity(); stuckGrid.StepDebrisLife(); }
            Check("碎屑老化：悬空不落也会到期消失（含 Q08）", stuckGrid.CountDebris() == 0,
                $"{life} 拍后剩余碎屑 {stuckGrid.CountDebris()} 个");

            // 颜色：新碎屑亮黄，老碎屑变暗并淡出，否则「快消失了」这件事玩家看不见。
            var freshDebris = new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris);
            var oldDebris = new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris) { Age = life };
            var midDebris = new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Debris) { Age = life / 2 };
            var cf = ParticleTerrain.ColorFor(freshDebris);
            var cm = ParticleTerrain.ColorFor(midDebris);
            var co = ParticleTerrain.ColorFor(oldDebris);
            Check("碎屑颜色随老化变暗并淡出",
                cf.a == 255 && co.a < cm.a && co.a <= 8 && co.r < cf.r,
                $"alpha {cf.a}→{cm.a}→{co.a}，亮度 {cf.r}→{co.r}");

            // ===== v0.31 逐格血条 / 威力逐格消耗 =====
            // 金属：上限 12、下限 4、生命 8。劲压 12 刚好碎第一格、余威归零，第二格必须完好。
            var pierce1 = new ParticleSandbox.ParticleGrid(10, 4);
            pierce1.FillRow(2, ParticleSandbox.Particle.Metal);
            var onlyFirst = pierce1.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Horizontal, 2, 12f, 1, 0);
            var secondCell = pierce1.At(4, 2);
            Check("威力刚好够一格：不穿透到第二格",
                onlyFirst.Broken == 1 && secondCell != null &&
                secondCell.Kind == ParticleSandbox.ParticleKind.Metal &&
                Mathf.Approximately(secondCell.Damage, 0f),
                $"碎 {onlyFirst.Broken}，第二格 {secondCell?.Kind}，积累 {(secondCell == null ? 0f : secondCell.Damage)}");

            // 劲压 30：碎第一格耗 12，剩 18 ≥ 12，顺延打碎第二格。
            var pierce2 = new ParticleSandbox.ParticleGrid(10, 4);
            pierce2.FillRow(2, ParticleSandbox.Particle.Metal);
            var throughBoth = pierce2.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Horizontal, 2, 30f, 1, 0);
            Check("余威够才顺延到第二格", throughBoth.Broken == 2, $"碎 {throughBoth.Broken} 格");

            // 低于下限 4：不碎、不积累、不硬化，也不影响后面的格。
            var weak = new ParticleSandbox.ParticleGrid(10, 4);
            weak.FillRow(2, ParticleSandbox.Particle.Metal);
            var tooWeak = weak.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Horizontal, 2, 3f, 1, 0);
            var weakCell = weak.At(3, 2);
            Check("低于最低伤害：不碎不积累不硬化",
                tooWeak.Broken == 0 && tooWeak.Damaged == 0 && tooWeak.Hardened == 0 &&
                weakCell != null && Mathf.Approximately(weakCell.Damage, 0f),
                $"碎 {tooWeak.Broken}，积累 {tooWeak.Damaged}，硬化 {tooWeak.Hardened}");

            // 中间区间：劲压 8 每次积累 4，连打两次攒满生命 8 即碎。
            var acc = new ParticleSandbox.ParticleGrid(10, 4);
            acc.Set(3, 2, ParticleSandbox.Particle.Metal());
            acc.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Point, 1, 8f);
            var accCell = acc.At(3, 2);
            float accAfterOne = accCell == null ? 0f : accCell.Damage;
            acc.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Point, 1, 8f);
            var accCell2 = acc.At(3, 2);
            Check("中间区间：先积累再打碎",
                Mathf.Approximately(accAfterOne, 4f) && accCell2 != null &&
                accCell2.Kind == ParticleSandbox.ParticleKind.Debris,
                $"第一次积累 {accAfterOne}，第二次后 {accCell2?.Kind}");

            // 未破防：余波把后面第一格夯实（韧性上升），这就是「第二块质性增加、颜色加深」。
            var bump = new ParticleSandbox.ParticleGrid(10, 4);
            bump.FillRow(2, ParticleSandbox.Particle.Metal);
            var bumpHit = bump.ApplyImpact(3, 2, ParticleSandbox.DamageShape.Horizontal, 2, 8f, 1, 0);
            var bumped = bump.At(4, 2);
            float bumpedTough = bumped == null ? 0f : bumped.Toughness;
            Check("未破防：余波夯实下一格",
                bumpHit.Broken == 0 && bumpedTough > 12f && bumpHit.Hardened >= 2,
                $"下一格韧性 {bumpedTough}，硬化 {bumpHit.Hardened} 格");
        }

        private static void TestFacingAndLayeredTerrain()
        {
            // 朝向：8 向组合、松开保持、无键不重置。
            var ne = PlayerController.FacingFromHeld(false, true, true, false, 0, 0);
            Check("朝向：右上组合", ne.x == 1 && ne.y == 1, $"({ne.x},{ne.y})");
            var sw = PlayerController.FacingFromHeld(true, false, false, true, 1, 1);
            Check("朝向：左下组合", sw.x == -1 && sw.y == -1, $"({sw.x},{sw.y})");
            var hold = PlayerController.FacingFromHeld(false, false, false, false, -1, 1);
            Check("朝向：无键保持旧朝向", hold.x == -1 && hold.y == 1, $"({hold.x},{hold.y})");
            var down = PlayerController.FacingFromHeld(false, false, false, true, 1, 0);
            Check("朝向：纯下", down.x == 0 && down.y == -1, $"({down.x},{down.y})");

            // 攻击落点：基准是「角色身体所在的那一行」，不是脚下一行。
            // 站地表时 GridY = GroundY，身体占 [GroundY-0.5, GroundY+0.5]，所以水平落点 = GroundY；
            // 地表那行是 GroundY-1，它的顶面才是脚底（用户 E06：水平攻击不许破坏脚下方块）。
            int gy = ParticleTerrain.GroundY;
            var right = ParticleTerrain.ImpactCell(10, gy, 1, 0, gy);
            Check("攻击落点：朝右打身体所在行右一格", right.x == 11 && right.y == gy,
                $"落点 ({right.x},{right.y})，身体行 y={gy}");
            var left = ParticleTerrain.ImpactCell(10, gy, -1, 0, gy);
            Check("攻击落点：朝左打身体所在行左一格", left.x == 9 && left.y == gy,
                $"落点 ({left.x},{left.y})");
            Check("攻击落点：水平不压到脚下一行（E06）",
                ParticleTerrain.ImpactCell(10, gy, 1, 0, gy).y != gy - 1,
                $"水平落点 y={gy}，脚下一行 y={gy - 1}");
            var up = ParticleTerrain.ImpactCell(10, gy, 0, 1, gy);
            Check("攻击落点：朝上不钻地", up.x == 10 && up.y >= gy,
                $"落点 ({up.x},{up.y})");
            var dn = ParticleTerrain.ImpactCell(10, gy, 0, -1, gy);
            Check("攻击落点：朝下打身体下面那格", dn.x == 10 && dn.y == gy - 1,
                $"落点 ({dn.x},{dn.y})");

            // 分层地形：地表下第一层可破，更下为不可破基底。
            var grid = new ParticleSandbox.ParticleGrid(20, 12);
            Check("地表高度=表层行数", ParticleTerrain.GroundY == ParticleTerrain.SurfaceLayers,
                $"GroundY={ParticleTerrain.GroundY}");
            var bedrock = ParticleSandbox.Particle.Bedrock();
            var layerGrid = new ParticleSandbox.ParticleGrid(10, 12);
            for (int x = 0; x < 10; x++)
            {
                for (int wy = 0; wy < ParticleTerrain.GroundY - 1; wy++)
                    layerGrid.Set(x, ParticleTerrain.WorldToGridY(wy, 12), ParticleSandbox.Particle.Bedrock());
                layerGrid.Set(x, ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 1, 12),
                    ParticleSandbox.Particle.Soil());
            }
            var bedrockHits = layerGrid.ApplyImpact(3, ParticleTerrain.WorldToGridY(0, 12),
                ParticleSandbox.DamageShape.Point, 1, 1000f);
            Check("实心基底不可破不硬化", bedrockHits.Broken == 0 && bedrockHits.Hardened == 0,
                $"碎 {bedrockHits.Broken}，硬化 {bedrockHits.Hardened}");
            var soilAtSurface = layerGrid.ApplyImpact(3,
                ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 1, 12),
                ParticleSandbox.DamageShape.Point, 1, 3.5f);
            Check("表层土可破", soilAtSurface.Broken == 1, $"碎 {soilAtSurface.Broken}");
            Check("基底韧性极高", bedrock.Toughness >= 9999f, $"韧性 {bedrock.Toughness}");

            // 色块缩小：纹理像素数 = 格数 × PixelsPerCell。
            Check("地形纹理每格 4 像素", ParticleTerrain.PixelsPerCell == 4,
                $"PixelsPerCell={ParticleTerrain.PixelsPerCell}");

            // 8 向命中：左上斜向能打到斜对角敌人，纯纵向能打到上方敌人。
            bool diag = CombatSystem.InAttackRange8(10f, 4f, 9f, 5f, DamageShape.Horizontal, 4f, -1, 1);
            Check("8 向命中：左上打到斜对角", diag, "玩家(10,4) 朝(-1,1) 敌(9,5)");
            bool vert = CombatSystem.InAttackRange8(10f, 4f, 10f, 6f, DamageShape.Horizontal, 4f, 0, 1);
            Check("8 向命中：朝上打到上方", vert, "玩家(10,4) 朝(0,1) 敌(10,6)");
            bool back = CombatSystem.InAttackRange8(10f, 4f, 12f, 4f, DamageShape.Horizontal, 4f, -1, 0);
            Check("8 向命中：朝左打不到右侧", !back, "玩家(10,4) 朝(-1,0) 敌(12,4)");

            // 厚表层：地表下 5 行可破，最底 1 行 Bedrock（v0.28 再加两层便于测试）。
            Check("表层厚度=5 行", ParticleTerrain.BreakableLayers == 5,
                $"BreakableLayers={ParticleTerrain.BreakableLayers}");
            var thick = new ParticleSandbox.ParticleGrid(10, 12);
            for (int x = 0; x < 10; x++)
                for (int wy = 0; wy < ParticleTerrain.GroundY; wy++)
                {
                    bool isBedrock = wy < ParticleTerrain.GroundY - ParticleTerrain.BreakableLayers;
                    thick.Set(x, ParticleTerrain.WorldToGridY(wy, 12),
                        isBedrock ? ParticleSandbox.Particle.Bedrock() : ParticleSandbox.Particle.Soil());
                }
            var deepSoilHits = thick.ApplyImpact(3,
                ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 2, 12),
                ParticleSandbox.DamageShape.Point, 1, 3.5f);
            Check("深层土仍可破（非基底）", deepSoilHits.Broken == 1, $"碎 {deepSoilHits.Broken}");

            // 支撑面查询：打掉脚下那格后支撑下降 1 格，角色会跟着掉。
            var support = new ParticleSandbox.ParticleGrid(10, 12);
            for (int x = 0; x < 10; x++)
                for (int wy = 0; wy < ParticleTerrain.GroundY; wy++)
                    support.Set(x, ParticleTerrain.WorldToGridY(wy, 12), ParticleSandbox.Particle.Soil());
            int gy0 = 3;
            support.ApplyImpact(gy0, ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 1, 12),
                ParticleSandbox.DamageShape.Point, 1, 3.5f);
            // 纯逻辑支撑查询：从地表往下第一个实心格的 worldY+1。
            int supportAfter = 0;
            for (int wy = ParticleTerrain.GroundY - 1; wy >= 0; wy--)
            {
                var p = support.At(gy0, ParticleTerrain.WorldToGridY(wy, 12));
                if (p != null && p.IsSolid) { supportAfter = wy + 1; break; }
            }
            Check("破坏脚下格后支撑下降", supportAfter == ParticleTerrain.GroundY - 1,
                $"支撑 {ParticleTerrain.GroundY}→{supportAfter}");

            // 攻击距离缩放：面积 8 缩到 5 格，最小仍为 1。
            Check("攻击距离：横扫 8 格缩到 5", DamageDensity.ReachCells(8f) == 5,
                $"8×{GreyboxVisual.AttackReachScale}={DamageDensity.ReachCells(8f)}");
            Check("攻击距离：刺击 1 格保底", DamageDensity.ReachCells(1f) == 1,
                $"1×{GreyboxVisual.AttackReachScale}={DamageDensity.ReachCells(1f)}");

            // 站立高度：角色方块底边贴地面顶面，不再浮空半格。
            float standY = ParticleTerrain.StandingY;
            float groundTop = ParticleTerrain.GroundY - 0.5f;
            float boxBottom = standY - GreyboxVisual.CharacterScale / 2f;
            Check("角色方块底边贴地面顶面（无浮空）", Mathf.Abs(boxBottom - groundTop) < 0.001f,
                $"底边 {boxBottom:F2}，地面顶 {groundTop:F2}");
            Check("站立高度低于地表整数线", standY < ParticleTerrain.GroundY,
                $"中心 {standY:F2} < GroundY {ParticleTerrain.GroundY}");

            // v0.31：所有朝向都结算地形。v0.28 为了不削脚下把水平地形一律跳过，
            // 结果水平攻击完全打不动方块（用户实测反馈），属于过度修正。
            Check("水平攻击也打地形", ParticleTerrain.AttackBreaksTerrain(0),
                $"facingY=0 → {ParticleTerrain.AttackBreaksTerrain(0)}");
            Check("朝下攻击也打地形", ParticleTerrain.AttackBreaksTerrain(-1),
                $"facingY=-1 → {ParticleTerrain.AttackBreaksTerrain(-1)}");
            // 朝下劈的形状：必须是一列，不能还是横着一排（用户 E04 实测「破坏同一行」）。
            int colCount = DamageDensity.ReachCells(4f);
            var downCells = ParticleSandbox.ParticleGrid.ShapeCells(5, 6,
                ParticleSandbox.DamageShape.Horizontal, colCount, 0, 1);
            bool downIsColumn = downCells.Count == colCount;
            for (int i = 0; i < downCells.Count; i++)
                if (downCells[i].X != 5 || downCells[i].Y != 6 + i) downIsColumn = false;
            Check("朝下劈形状是一列而非一排", downIsColumn, $"{downCells.Count} 格");

            var rightCells = ParticleSandbox.ParticleGrid.ShapeCells(5, 6,
                ParticleSandbox.DamageShape.Horizontal, colCount, 1, 0);
            bool rightIsRow = rightCells.Count == colCount;
            for (int i = 0; i < rightCells.Count; i++)
                if (rightCells[i].Y != 6) rightIsRow = false;
            Check("水平攻击形状仍是一排", rightIsRow, $"{rightCells.Count} 格");

            // 关键：水平覆盖必须从落点向攻击方向单向延伸。
            // 旧版以落点为中心向两侧铺，2 格里有一格落在身后，正好是玩家自己站的那列，
            // 站着横扫就把自己脚下的地板削掉（v0.26 反馈）。
            bool forwardOnly = rightCells.Count > 0 && rightCells[0].X == 5;
            var xs = new List<string>();
            for (int i = 0; i < rightCells.Count; i++)
            {
                xs.Add(rightCells[i].X.ToString());
                if (rightCells[i].X != 5 + i) forwardOnly = false;
            }
            Check("水平攻击只向前延伸，不含身后格", forwardOnly, "覆盖 x=" + string.Join(",", xs));
            var leftCells = ParticleSandbox.ParticleGrid.ShapeCells(5, 6,
                ParticleSandbox.DamageShape.Horizontal, colCount, -1, 0);
            var lxs = new List<string>();
            bool leftForwardOnly = leftCells.Count > 0 && leftCells[0].X == 5;
            for (int i = 0; i < leftCells.Count; i++)
            {
                lxs.Add(leftCells[i].X.ToString());
                if (leftCells[i].X != 5 - i) leftForwardOnly = false;
            }
            Check("朝左攻击只向左延伸", leftForwardOnly, "覆盖 x=" + string.Join(",", lxs));

            // E06：水平攻击必须落在**角色身体所在行**，绝不下探到脚踩的地表行。
            // 格子 w 占世界 [w-0.5, w+0.5]；站地表时身体 5.5~6.0 = 第 GroundY 行的下半截，
            // 地表行是 GroundY-1（占 [GroundY-1.5, GroundY-0.5]），顶面 5.5 正是脚底。
            int px0 = 10;
            int py0 = Mathf.RoundToInt(ParticleTerrain.StandingY); // = GroundY = 身体行
            int bodyRow = py0;
            int groundRow = ParticleTerrain.GroundY - 1;
            var hCell = ParticleTerrain.ImpactCell(px0, py0, 1, 0, ParticleTerrain.GroundY);
            var hOrigin = ParticleTerrain.TrailOrigin(px0, ParticleTerrain.StandingY, 1, 0, hCell);
            Check("水平攻击落点在角色身体行（不落到脚下一行）", hCell.y == bodyRow,
                $"落点 ({hCell.x},{hCell.y})，身体行 {bodyRow}，地表行 {groundRow}");
            Check("水平轨迹与角色同平面", Mathf.Abs(hOrigin.y - ParticleTerrain.StandingY) < 0.001f,
                $"轨迹 y={hOrigin.y:F2}，角色中心 {ParticleTerrain.StandingY:F2}");
            Check("水平轨迹与破坏格同列", Mathf.Abs(hOrigin.x - hCell.x) < 0.001f,
                $"轨迹 x={hOrigin.x:F2}，落点 x={hCell.x}");

            // 造一份和 Generate 同构的地形，并在角色身前立一道同高度的土墙：
            // 水平攻击要打穿这道墙，而脚踩的地表行一格都不能动。
            var hGrid = new ParticleSandbox.ParticleGrid(20, 12);
            for (int k = 1; k <= ParticleTerrain.BreakableLayers; k++)
                hGrid.FillRow(ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - k, 12),
                    ParticleSandbox.Particle.Soil);
            // 墙的长度按招式覆盖格数来，否则「打不穿」会变成覆盖不够的假失败。
            int hReach = DamageDensity.ReachCells(4f);
            int wallFrom = px0 + 1, wallTo = px0 + hReach;
            for (int x = wallFrom; x <= wallTo; x++)
                hGrid.Set(x, ParticleTerrain.WorldToGridY(bodyRow, 12), ParticleSandbox.Particle.Soil());
            var hHit = hGrid.ApplyImpact(hCell.x, ParticleTerrain.WorldToGridY(hCell.y, 12),
                ParticleSandbox.DamageShape.Horizontal, hReach, 12f, 1, 0);
            bool groundRowIntact = true;
            for (int i = 0; i < hReach; i++)
            {
                var inGround = hGrid.At(hCell.x + i, ParticleTerrain.WorldToGridY(groundRow, 12));
                if (inGround == null || !inGround.IsSolid) groundRowIntact = false;
            }
            var ownCell = hGrid.At(px0, ParticleTerrain.WorldToGridY(bodyRow, 12));
            Check("水平攻击打穿身体行前方", hHit.Broken == wallTo - wallFrom + 1,
                $"碎 {hHit.Broken} 格，墙 {wallTo - wallFrom + 1} 格");
            Check("水平攻击不破坏脚踩地表行（E06）", groundRowIntact,
                $"地表行 worldY={groundRow} 全程实心");
            Check("水平攻击不含角色自己那一列", ownCell == null || !ownCell.IsSolid,
                $"x={px0} 身体行 {(ownCell == null ? "空" : ownCell.Kind.ToString())}");

            // 朝下实际挖：从地表第一行往下连续碎一列，而不是把一整排削平。
            var colGrid = new ParticleSandbox.ParticleGrid(20, 12);
            for (int k = 1; k <= ParticleTerrain.BreakableLayers; k++)
                colGrid.FillRow(ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - k, 12),
                    ParticleSandbox.Particle.Soil);
            // 劲压 6 才够连破两格土（每格消耗 2），3.5 在逐格消耗模型下只能破第一格。
            var colHit = colGrid.ApplyImpact(5,
                ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 1, 12),
                ParticleSandbox.DamageShape.Horizontal, colCount, 6f, 0, 1);
            Check("朝下劈碎一列土", colHit.Broken == colCount, $"碎 {colHit.Broken} 格，期望 {colCount}");

            // 落点跟随玩家下坑：站在地表打第一行，掉下一层后落点跟着下移，才能继续挖深。
            var atSurface = ParticleTerrain.ImpactCell(10, ParticleTerrain.GroundY, 0, -1,
                ParticleTerrain.GroundY);
            var inPit = ParticleTerrain.ImpactCell(10, ParticleTerrain.GroundY - 2, 0, -1,
                ParticleTerrain.GroundY);
            Check("破坏落点跟随玩家下坑（不钳回地表）", inPit.y == ParticleTerrain.GroundY - 3,
                $"地表落点 y={atSurface.y}，坑内落点 y={inPit.y}");

            // 地形碰撞：站在地表时脚底只贴面不重叠；身体高度有实体格则挡住。
            float standCenter = ParticleTerrain.GroundY - 0.25f;
            float half = GreyboxVisual.CharacterScale * 0.5f - 0.001f;
            Check("碰撞：站地表不压实体格",
                !ParticleTerrain.CellOverlapsAabb(5, ParticleTerrain.GroundY - 1, 5f, standCenter, half, half),
                "脚底贴面不算重叠");
            Check("碰撞：身体高度实体格会挡住",
                ParticleTerrain.CellOverlapsAabb(5, ParticleTerrain.GroundY, 5f, standCenter, half, half),
                "同高度实体格应阻挡横向移动");

            // 实机探针：真地形上站在地表应能正常横移，不被脚下格子误挡。
            var probeGo = new GameObject("CollisionProbe");
            var probe = probeGo.AddComponent<PlayerController>();
            var probeTerrainGo = new GameObject("CollisionProbeTerrain");
            var probeTerrain = probeTerrainGo.AddComponent<ParticleTerrain>();
            probeTerrain.Generate(20, 12);
            probe.BindWorld(probeTerrain, null);
            probe.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            bool probeMoved = probe.TryMoveHorizontal(1f);
            Check("碰撞：站在地表可正常横移",
                probeMoved && probe.transform.position.x > 5.9f,
                $"x=5→{probe.transform.position.x:F2}");
            probe.RefreshGroundSupport();
            Check("碰撞：地表支撑高度正确",
                Mathf.Abs(probe.GroundY - ParticleTerrain.StandingY) < 0.01f,
                $"GroundY={probe.GroundY:F2}");

            // 在身体高度塞一格实体，横移应被挡住（不再整格穿过去）。
            var gridField = typeof(ParticleTerrain).GetField("_grid", BindingFlags.Instance | BindingFlags.NonPublic);
            var probeGrid = gridField == null ? null : gridField.GetValue(probeTerrain);
            var setCell = probeGrid == null ? null : probeGrid.GetType().GetMethod("Set");
            if (setCell != null)
                setCell.Invoke(probeGrid, new object[] { 6, ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY, 12),
                    ParticleSandbox.Particle.Soil() });
            probe.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            probe.TryMoveHorizontal(1f);
            Check("碰撞：身体高度实体格挡住横移",
                probe.transform.position.x < 5.3f,
                $"x=5→{probe.transform.position.x:F2}，应停在 5.25 附近");

            UnityEngine.Object.DestroyImmediate(probeGo);
            UnityEngine.Object.DestroyImmediate(probeTerrainGo);

            // 敌人地形对齐：v0.28 只给玩家加了地形碰撞，敌人那侧没同步，
            // 结果挖空敌人脚下它会原地浮空、还能穿实体格——这条是补齐另一半。
            Check("敌人步进：同高度可前进",
                !EnemyController.ShouldStopAtStep(6f, 6f, false), "平地");
            Check("敌人步进：高 1 格可翻越（L1）",
                !EnemyController.ShouldStopAtStep(6f, 7f, false), "MaxStepUp=1 格");
            Check("敌人步进：高 2 格停住",
                EnemyController.ShouldStopAtStep(6f, 8f, false), "2 格墙仍当墙");
            Check("敌人步进：深坑停住",
                EnemyController.ShouldStopAtStep(6f, 4f, false), "深 2 格不跳下");
            Check("敌人步进：浅坑可走",
                !EnemyController.ShouldStopAtStep(6f, 5f, false), "深 1 格可过渡");
            Check("敌人步进：实体格阻挡",
                EnemyController.ShouldStopAtStep(6f, 6f, true), "blocked=true");

            var eTerrainGo = new GameObject("EnemyProbeTerrain");
            var eTerrain = eTerrainGo.AddComponent<ParticleTerrain>();
            eTerrain.Generate(20, 12);
            var eGo = new GameObject("EnemyProbe");
            var eCtl = eGo.AddComponent<EnemyController>();
            eCtl.Init("enemy_clay", null, eTerrain);
            eGo.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            eCtl.StepVertical(0.016f);
            Check("敌人：站在地表贴住支撑面",
                Mathf.Abs(eGo.transform.position.y - ParticleTerrain.StandingY) < 0.02f,
                $"y={eGo.transform.position.y:F2}，期望 {ParticleTerrain.StandingY:F2}");

            // 挖空脚下两层土，敌人应跟随支撑面下落，而不是浮在原处。
            var eGrid = gridField == null ? null : gridField.GetValue(eTerrain);
            var eSet = eGrid == null ? null : eGrid.GetType().GetMethod("Set");
            if (eSet != null)
            {
                for (int k = 1; k <= 2; k++)
                    eSet.Invoke(eGrid, new object[]
                    {
                        5, ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - k, 12),
                        new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Empty)
                    });
            }
            for (int i = 0; i < 30; i++) eCtl.StepVertical(0.016f);
            float expectEnemyY = eTerrain.StandingYAt(5);
            Check("敌人：脚下挖空后跟随下落",
                Mathf.Abs(eGo.transform.position.y - expectEnemyY) < 0.05f,
                $"y={eGo.transform.position.y:F2}，期望 {expectEnemyY:F2}");
            UnityEngine.Object.DestroyImmediate(eGo);
            UnityEngine.Object.DestroyImmediate(eTerrainGo);

            // ===== L1《通脉》：跨 1 格台阶 / 跨 1 格坑 / 不跨 3 格深坑 / 挖坑后仍能走过去 =====
            // 这一组的用意只有一个：玩家挖出来的地形不能把敌人永久隔开，否则永远清不了场。
            var l1Go = new GameObject("L1ProbeTerrain");
            var l1 = l1Go.AddComponent<ParticleTerrain>();
            l1.Generate(20, 12);

            // 1 格台阶：x=6 抬高一格，其余平地。
            SetTerrainCell(l1, 6, ParticleTerrain.GroundY, ParticleSandbox.Particle.Soil());
            var stepGo = new GameObject("L1StepEnemy");
            var stepEnemy = stepGo.AddComponent<EnemyController>();
            stepEnemy.Init("enemy_clay", null, l1);
            stepGo.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            float yBeforeStep = stepGo.transform.position.y;
            bool steppedUp = stepEnemy.TryStepToward(0.5f);
            Check("L1 敌人能跨 1 格台阶", steppedUp && stepGo.transform.position.y > yBeforeStep + 0.5f,
                $"stepped={steppedUp} y {yBeforeStep:F2}→{stepGo.transform.position.y:F2}");

            // 同一列再加一层就是 2 格墙，必须仍然过不去（不做攀爬）。
            SetTerrainCell(l1, 6, ParticleTerrain.GroundY + 1, ParticleSandbox.Particle.Soil());
            var wallGo = new GameObject("L1WallEnemy");
            var wallEnemy = wallGo.AddComponent<EnemyController>();
            wallEnemy.Init("enemy_clay", null, l1);
            wallGo.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            bool wallStepped = wallEnemy.TryStepToward(0.5f);
            Check("L1 敌人不翻 2 格墙", !wallStepped, $"stepped={wallStepped}");
            UnityEngine.Object.DestroyImmediate(stepGo);
            UnityEngine.Object.DestroyImmediate(wallGo);

            // 1 格坑：能下去、也能再爬上来，最后走到坑对面。
            var l1PitGo = new GameObject("L1PitTerrain");
            var l1Pit = l1PitGo.AddComponent<ParticleTerrain>();
            l1Pit.Generate(20, 12);
            SetTerrainCell(l1Pit, 6, ParticleTerrain.GroundY - 1, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Empty));
            var crossGo = new GameObject("L1CrossEnemy");
            var crossEnemy = crossGo.AddComponent<EnemyController>();
            crossEnemy.Init("enemy_clay", null, l1Pit);
            crossGo.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            bool dropped = crossEnemy.TryStepToward(1f);
            float yAfterDropStep = crossGo.transform.position.y;
            for (int i = 0; i < 40; i++) crossEnemy.StepVertical(0.016f);
            float yInPit = crossGo.transform.position.y;
            bool crossedOut = false;
            for (int i = 0; i < 60 && !crossedOut; i++)
            {
                crossEnemy.TryStepToward(0.2f);
                crossEnemy.StepVertical(0.016f);
                crossedOut = crossGo.transform.position.x > 7.4f &&
                             crossGo.transform.position.y > ParticleTerrain.StandingY - 0.05f;
            }
            Check("L1 敌人能跨 1 格坑（下去再上来）",
                dropped && yAfterDropStep > ParticleTerrain.StandingY - 0.05f &&
                yInPit < ParticleTerrain.StandingY - 0.5f && crossedOut,
                $"下坑 x={crossGo.transform.position.x:F2} y {yAfterDropStep:F2}→{yInPit:F2}→{crossGo.transform.position.y:F2}");
            UnityEngine.Object.DestroyImmediate(crossGo);
            UnityEngine.Object.DestroyImmediate(l1PitGo);

            // 3 格深坑：仍然停步，不做跳台与寻路。
            var l1DeepGo = new GameObject("L1DeepPitTerrain");
            var l1Deep = l1DeepGo.AddComponent<ParticleTerrain>();
            l1Deep.Generate(20, 12);
            for (int k = 0; k < 3; k++)
                SetTerrainCell(l1Deep, 6, ParticleTerrain.GroundY - 1 - k, new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Empty));
            var deepGo = new GameObject("L1DeepEnemy");
            var deepEnemy = deepGo.AddComponent<EnemyController>();
            deepEnemy.Init("enemy_clay", null, l1Deep);
            deepGo.transform.position = new Vector3(5f, ParticleTerrain.StandingY, 0f);
            bool deepStepped = deepEnemy.TryStepToward(1f);
            Check("L1 敌人不跨 3 格深坑", !deepStepped, $"stepped={deepStepped}");
            UnityEngine.Object.DestroyImmediate(deepGo);
            UnityEngine.Object.DestroyImmediate(l1DeepGo);
            UnityEngine.Object.DestroyImmediate(l1Go);

            // 背景平台：房顶/墙顶可踩，树干不可站；房屋仍不做横向碰撞。
            var platformField = new BackgroundProps.PropField();
            platformField.Add(new BackgroundProps.PropDef("h", PropKind.House, 10f, 4f, 10f));
            platformField.Add(new BackgroundProps.PropDef("w", PropKind.Wall, 11f, 4f, 4f, "h"));
            platformField.Add(new BackgroundProps.PropDef("t", PropKind.Tree, 5f, 4f, 6f));
            Check("房顶可作为支撑面", Mathf.Abs(platformField.SupportTopAt(10f, 0.25f, 10f) - 4.75f) < 0.001f,
                $"支撑 {platformField.SupportTopAt(10f, 0.25f, 10f):F2}");
            Check("墙顶可作为支撑面", Mathf.Abs(platformField.SupportTopAt(11f, 0.25f, 10f) - 4.25f) < 0.001f,
                $"支撑 {platformField.SupportTopAt(11f, 0.25f, 10f):F2}");
            Check("树干不可站立", platformField.SupportTopAt(5f, 0.25f, 10f) <= 0.001f,
                $"支撑 {platformField.SupportTopAt(5f, 0.25f, 10f):F2}");

            // 背景物件：四档威力映射。
            Check("物件威力：低于半档无反应",
                BackgroundProps.PropDamage.Evaluate(2f, 10f) == PropState.Intact, "劲压2/耐久10");
            Check("物件威力：半档到一档摇晃",
                BackgroundProps.PropDamage.Evaluate(7f, 10f) == PropState.Shaking, "劲压7/耐久10");
            Check("物件威力：一到两档轰倒",
                BackgroundProps.PropDamage.Evaluate(15f, 10f) == PropState.Toppled, "劲压15/耐久10");
            Check("物件威力：两档以上粉碎",
                BackgroundProps.PropDamage.Evaluate(25f, 10f) == PropState.Shattered, "劲压25/耐久10");

            // 物件场：波及判定 + 房屋联动墙体按顺序轰飞。
            var field = new BackgroundProps.PropField();
            field.Add(new BackgroundProps.PropDef("h", PropKind.House, 10f, 4f, 10f));
            field.Add(new BackgroundProps.PropDef("w1", PropKind.Wall, 11f, 4f, 4f, "h"));
            field.Add(new BackgroundProps.PropDef("w2", PropKind.Wall, 12f, 4f, 4f, "h"));
            var ev = field.ApplyImpact(10f, 4f, 15f, 3f);
            bool toppled = false;
            foreach (var e in ev)
                if (e.Id == "h" && e.State == PropState.Toppled) toppled = true;
            Check("物件场：房屋轰倒", toppled, $"事件 {ev.Count} 条");
            Check("物件场：联动墙不直接吃同一击", field.Get("w1").State == PropState.Shaking,
                $"状态 {field.Get("w1").State}");
            Check("物件场：两堵墙都排队", field.Get("w1").CascadeQueued && field.Get("w2").CascadeQueued,
                $"延迟 {field.Get("w1").CascadeDelay:F2}/{field.Get("w2").CascadeDelay:F2}");
            field.Step(0.1f);
            Check("物件场：第一堵墙先轰飞", field.Get("w1").State == PropState.Launched,
                $"状态 {field.Get("w1").State}");
            Check("物件场：第二堵墙尚未轰飞", field.Get("w2").State == PropState.Shaking,
                $"状态 {field.Get("w2").State}");
            field.Step(0.1f);
            Check("物件场：第二堵墙随后轰飞", field.Get("w2").State == PropState.Launched,
                $"状态 {field.Get("w2").State}");
            Check("物件场：墙体已消失不可再触发", field.Get("w1").IsGone, "Launched 视作消失");

            // 摇晃计时结束后恢复完好。
            var shakeField = new BackgroundProps.PropField();
            shakeField.Add(new BackgroundProps.PropDef("t", PropKind.Tree, 5f, 4f, 10f));
            shakeField.ApplyImpact(5f, 4f, 7f, 2f);
            Check("物件场：摇晃中", shakeField.Get("t").State == PropState.Shaking,
                $"状态 {shakeField.Get("t").State}");
            shakeField.Step(0.5f);
            Check("物件场：摇晃结束恢复完好", shakeField.Get("t").State == PropState.Intact,
                $"状态 {shakeField.Get("t").State}");
        }
    }
}
