using System;
using System.Collections.Generic;

// 粒子物理核心（自研，来源于 temp/particle_sandbox，2026-12-02 并入主项目）。
// 模型保留最小可验证闭环：破坏形状 → 冲击判定 → 加工硬化 → 碎屑重力。
// 术语对齐策划书：内部叫韧性/硬化率/硬化上限，UI 层才叫坚度/加工硬化。
// 本文件无第三方代码；GitHub 候选仅作架构参考，许可/安全评估见工作日志。

namespace ParticleSandbox
{
    public enum ParticleKind { Empty, Soil, Metal, Debris, Bedrock }
    // 破坏轮廓（L2《变法》）：横条削一层、点打一个洞、竖列打一口井、圆形炸一个坑。
    // 招式之间必须靠形状分得开，否则 8 个招式只剩数值倍率的区别。
    public enum DamageShape { Horizontal, Point, Vertical, Blast }

    public sealed class Particle
    {
        public ParticleKind Kind;
        public float Toughness;      // 上限门槛：单次威力达到即碎（加工硬化会抬高它）
        public float MinImpact;      // 下限门槛：威力低于它不造成任何伤害、也不积累
        public float HardeningRate;  // 每次未破防时提高多少
        public float HardeningCap;   // 韧性上限
        public float Damage;         // 已积累伤害，达到 Life 即碎
        public float Life;           // 血条长度 = 初始(上限-下限)；硬化不改它，否则永远砸不烂
        public int DentCount;        // 凹陷次数，每 3 次视作表层碎裂一次
        public int Age;              // 碎屑已存活的重力步数（Q12：飞散一段时间后消失）；地形粒子恒为 0

        public Particle(ParticleKind kind, float toughness = 0f, float rate = 0f, float cap = 0f,
            float minImpact = 0f, float life = -1f)
        {
            Kind = kind;
            Toughness = toughness;
            MinImpact = minImpact;
            HardeningRate = rate;
            HardeningCap = cap;
            Life = life >= 0f ? life : Math.Max(1f, toughness - minImpact);
        }

        // 血条剩余比例，1=完好，0=即将碎。仅供 HUD/调试读数。
        public float HpRatio
        {
            get { return Life <= 0f ? 0f : Math.Max(0f, 1f - Damage / Life); }
        }

        public bool IsSolid
        {
            get { return Kind == ParticleKind.Soil || Kind == ParticleKind.Metal || Kind == ParticleKind.Bedrock; }
        }

        // 实心基底：不可破、不硬化、碎屑不可穿透，作为地形的托底。
        public static Particle Bedrock()
        {
            return new Particle(ParticleKind.Bedrock, 9999f, 0f, 9999f, 9999f, 1f);
        }

        // 土：上限 2 / 下限 0.5 / 生命 1.5。几乎任何招式都能积累，两下必碎。
        public static Particle Soil()
        {
            return new Particle(ParticleKind.Soil, 2f, 0f, 2f, 0.5f);
        }

        // 金铁：上限 12 / 下限 4 / 生命 8。劲压低于 4 完全打不动（不积累、不硬化），
        // 4~12 之间每次积累 (劲压-4)，累计 8 即碎；达到 12 直接碎并把余威传向下一格。
        public static Particle Metal()
        {
            return new Particle(ParticleKind.Metal, 12f, 1f, 20f, 4f);
        }
    }

    public struct Coord
    {
        public int X;
        public int Y;
        public Coord(int x, int y) { X = x; Y = y; }
    }

    public sealed class ImpactResult
    {
        public int Broken;      // 本次击碎的格数
        public int Damaged;     // 本次未碎但积累了伤害的格数
        public int Hardened;    // 本次因余波被夯实的格数
        public int Dents;       // 凹陷档位跳变次数
        public float BlockedAt; // 威力在第几格被挡下（0=未受阻），用于 HUD 读数
    }

    // 网格化粒子场。地形粒子静止，被击碎后变成可下落的 Debris。
    public sealed class ParticleGrid
    {
        public readonly int Width;
        public readonly int Height;
        private readonly Particle[] _cells;

        // ── 脏区追踪（L8《承重》）────────────────────────────────────────────
        // 渲染层每次全量重绘是 128×48=6144 像素，而一次攻击只动几格。这里记录「自上次
        // 消费以来哪些格被改过」，让渲染层只重画这些格。三个必须标脏的来源：
        //   ① Set() 换粒子（破坏/重力搬动/碎屑消失）——在 Set 内部统一标；
        //   ② ApplyImpact 原地改 Damage/Toughness/DentCount（不走 Set）；
        //   ③ StepDebrisLife 的 Age++（碎屑颜色随寿命连续变，漏标就会卡在亮黄）。
        // 用 bool[] 去重防止同一格重复入列，列表本身复用不新建。
        private readonly bool[] _dirtyMask;
        private readonly List<Coord> _dirtyCells = new List<Coord>();

        public ParticleGrid(int width, int height)
        {
            Width = width;
            Height = height;
            _cells = new Particle[width * height];
            _dirtyMask = new bool[width * height];
        }

        // 待重绘格数（渲染层消费前读取）。
        public int DirtyCount { get { return _dirtyCells.Count; } }

        public void MarkDirty(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return;
            int i = Index(x, y);
            if (_dirtyMask[i]) return;
            _dirtyMask[i] = true;
            _dirtyCells.Add(new Coord(x, y));
        }

        // 把待重绘格追加到调用方复用的列表里（不分配）。
        public void CopyDirtyTo(List<Coord> into)
        {
            if (into == null) return;
            for (int i = 0; i < _dirtyCells.Count; i++) into.Add(_dirtyCells[i]);
        }

        public void ClearDirty()
        {
            for (int i = 0; i < _dirtyCells.Count; i++)
            {
                var c = _dirtyCells[i];
                _dirtyMask[Index(c.X, c.Y)] = false;
            }
            _dirtyCells.Clear();
        }

        private int Index(int x, int y) { return y * Width + x; }

        public Particle At(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return null;
            return _cells[Index(x, y)];
        }

        public void Set(int x, int y, Particle p)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) throw new ArgumentOutOfRangeException();
            _cells[Index(x, y)] = p;
            MarkDirty(x, y);
        }

        public void FillRow(int y, Func<Particle> factory)
        {
            for (int x = 0; x < Width; x++) Set(x, y, factory());
        }

        // 与主项目一致的破坏形状：横斩占同一行 coverCells 格，刺击只占中心 1 格。
        public static List<Coord> ShapeCells(int cx, int cy, DamageShape shape, int coverCells)
        {
            return ShapeCells(cx, cy, shape, coverCells, 0, 0);
        }

        // 带方向的破坏形状。dirX/dirY 是**网格**方向（grid y 向下为正）。
        // 朝下劈时若仍按水平条带铺，就会削出一条横向缺口、只破第一行（E04）；
        // 因此纵向/斜向改为从落点沿攻击方向铺一列。
        public static List<Coord> ShapeCells(int cx, int cy, DamageShape shape, int coverCells,
            int dirX, int dirY)
        {
            var cells = new List<Coord>();
            if (shape == DamageShape.Point)
            {
                cells.Add(new Coord(cx, cy));
                return cells;
            }

            int n = Math.Max(1, coverCells);

            // 圆形爆点：以落点为圆心，按「离中心近」优先取满 n 格。
            // 直接取一个 r×r 方框会变成方块，所以按平方距离排序后截断。
            if (shape == DamageShape.Blast)
            {
                var pool = new List<Coord>();
                for (int r = 1; r <= 6 && pool.Count < n; r++)
                {
                    pool.Clear();
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (dx * dx + dy * dy <= r * r + 1) pool.Add(new Coord(cx + dx, cy + dy));
                }
                pool.Sort((a, b) =>
                {
                    int da = (a.X - cx) * (a.X - cx) + (a.Y - cy) * (a.Y - cy);
                    int db = (b.X - cx) * (b.X - cx) + (b.Y - cy) * (b.Y - cy);
                    return da.CompareTo(db);
                });
                for (int i = 0; i < n && i < pool.Count; i++) cells.Add(pool[i]);
                if (cells.Count == 0) cells.Add(new Coord(cx, cy));
                return cells;
            }

            // 竖列：顺着攻击方向往下/往上打一口井。水平朝向时没有纵向分量，
            // 就以落点为中心上下摊开，保证「竖劈一道」在任何朝向下都是竖的。
            if (shape == DamageShape.Vertical)
            {
                if (dirY != 0)
                {
                    for (int i = 0; i < n; i++) cells.Add(new Coord(cx + dirX * i, cy + dirY * i));
                }
                else
                {
                    int vStart = cy - (n - 1) / 2;
                    for (int i = 0; i < n; i++) cells.Add(new Coord(cx, vStart + i));
                }
                return cells;
            }

            // 纵向或斜向：从落点顺着攻击方向延伸，形成一列（斜向则为一条斜线）。
            if (dirY != 0)
            {
                for (int i = 0; i < n; i++)
                    cells.Add(new Coord(cx + dirX * i, cy + dirY * i));
                return cells;
            }

            // 水平且带方向：从落点沿攻击方向单向延伸。
            // 不能像旧版那样以落点为中心向两侧展开——2 格覆盖里会有一格落在身后，
            // 正好是玩家自己站的那列，站着横扫就把自己脚下的地板削了（v0.26 反馈）。
            if (dirX != 0)
            {
                for (int i = 0; i < n; i++)
                    cells.Add(new Coord(cx + dirX * i, cy));
                return cells;
            }

            // 无方向（自测/沙盒直接调用）：以落点为中心展开。
            int half = n / 2;
            int start = cx - half;
            for (int i = 0; i < n; i++) cells.Add(new Coord(start + i, cy));
            return cells;
        }

        // 冲击判定：达标即击碎并产生碎屑；未达标的有延展性物质会加工硬化。
        public ImpactResult ApplyImpact(int cx, int cy, DamageShape shape, int coverCells, float impact)
        {
            return ApplyImpact(cx, cy, shape, coverCells, impact, 0, 0);
        }

        // 冲击结算：沿形状路径从近到远依次判定，威力是有限资源，被前面的方块消耗后
        // 才能顺延到下一格。旧版对每一格独立判定，威力够就把一整排同时打碎，
        // 等于攻击能穿过第一块直接吃掉后面的（用户反馈的核心问题）。
        //
        // 每格三档，对应用户口述的「最低/最高伤害 + 中间是血条」：
        //   威力 < 下限         → 打不动，链条终止，不积累也不硬化
        //   下限 ≤ 威力 < 上限   → 积累伤害(威力-下限)，攒满生命即碎，同时加工硬化自身
        //   威力 ≥ 上限         → 直接碎，扣掉消耗后余威继续往后传
        public ImpactResult ApplyImpact(int cx, int cy, DamageShape shape, int coverCells, float impact,
            int dirX, int dirY)
        {
            var result = new ImpactResult();
            var path = ShapeCells(cx, cy, shape, coverCells, dirX, dirY);
            float remaining = impact;

            for (int i = 0; i < path.Count; i++)
            {
                var c = path[i];
                var p = At(c.X, c.Y);

                // 空气不消耗威力：隔着空洞仍能打到后面的实心格。
                if (p == null || p.Kind == ParticleKind.Empty) continue;

                // 这一格无论最后是碎、还是只被扣血/硬化，外观都可能变；原地字段修改
                // 不走 Set，因此在这里统一标脏（MarkDirty 自带去重，不影响性能）。
                MarkDirty(c.X, c.Y);

                // 实心基底终止整条链：既不破也不往后传。
                if (p.Kind == ParticleKind.Bedrock)
                {
                    result.BlockedAt = i + 1;
                    break;
                }

                if (p.Kind == ParticleKind.Debris)
                {
                    Set(c.X, c.Y, null);
                    result.Broken++;
                    continue;
                }

                // 低于下限：这一格完全吸收剩余威力，后面一格不受任何影响。
                if (remaining < p.MinImpact)
                {
                    result.BlockedAt = i + 1;
                    break;
                }

                // 达到上限：直接碎，扣掉该格门槛后继续顺延。
                if (remaining >= p.Toughness)
                {
                    remaining -= p.Toughness;
                    Set(c.X, c.Y, new Particle(ParticleKind.Debris));
                    result.Broken++;
                    if (remaining < p.MinImpact) result.BlockedAt = i + 1;
                    continue;
                }

                // 中间区间：积累伤害。
                p.Damage += remaining - p.MinImpact;
                // 加工硬化：反复受击既掉血又被夯实，只抬高上限、不改血条长度，
                // 否则一边攒伤害一边涨生命，永远砸不烂。泥土脆，不硬化。
                if (p.HardeningRate > 0f && p.Toughness < p.HardeningCap)
                {
                    int before = p.DentCount / 3;
                    p.Toughness = Math.Min(p.HardeningCap, p.Toughness + p.HardeningRate);
                    p.DentCount++;
                    result.Hardened++;
                    if (p.DentCount / 3 > before) result.Dents++;
                }

                if (p.Damage >= p.Life)
                {
                    Set(c.X, c.Y, new Particle(ParticleKind.Debris));
                    result.Broken++;
                    result.BlockedAt = i + 1;
                    break; // 伤害在同一格耗尽，不再往后传
                }

                // 没打碎：余波夯到后面第一块实心格上（颜色加深），但不积累伤害。
                result.Damaged++;
                result.BlockedAt = i + 1;
                HardenNext(path, i + 1, result);
                break;
            }
            return result;
        }

        // 未破防时把余波传给路径上后面第一块可硬化的实心格。
        // 只加韧性不扣血：相当于「这一击没打动，只是把它压得更实」。
        private void HardenNext(List<Coord> path, int from, ImpactResult result)
        {
            for (int j = from; j < path.Count; j++)
            {
                var n = At(path[j].X, path[j].Y);
                if (n == null || n.Kind == ParticleKind.Empty) continue;
                if (n.Kind != ParticleKind.Soil && n.Kind != ParticleKind.Metal) return;
                if (n.HardeningRate <= 0f || n.Toughness >= n.HardeningCap) return;
                int before = n.DentCount / 3;
                n.Toughness = Math.Min(n.HardeningCap, n.Toughness + n.HardeningRate);
                n.DentCount++;
                MarkDirty(path[j].X, path[j].Y); // 余波夯实的是路径后面的格，不在上面的循环里
                result.Hardened++;
                if (n.DentCount / 3 > before) result.Dents++;
                return;
            }
        }

        // 碎屑重力：先下，其次斜下；地形粒子不受重力影响。
        public int StepGravity()
        {
            int moved = 0;
            for (int y = Height - 2; y >= 0; y--)
            {
                for (int x = 0; x < Width; x++)
                {
                    var p = At(x, y);
                    if (p == null || p.Kind != ParticleKind.Debris) continue;

                    if (At(x, y + 1) == null || At(x, y + 1).Kind == ParticleKind.Empty)
                    {
                        Move(x, y, x, y + 1);
                        moved++;
                    }
                    else if (x > 0 && (At(x - 1, y + 1) == null || At(x - 1, y + 1).Kind == ParticleKind.Empty))
                    {
                        Move(x, y, x - 1, y + 1);
                        moved++;
                    }
                    else if (x < Width - 1 && (At(x + 1, y + 1) == null || At(x + 1, y + 1).Kind == ParticleKind.Empty))
                    {
                        Move(x, y, x + 1, y + 1);
                        moved++;
                    }
                }
            }
            return moved;
        }

        private void Move(int fromX, int fromY, int toX, int toY)
        {
            var p = At(fromX, fromY);
            Set(fromX, fromY, null);
            Set(toX, toY, p);
        }

        // 碎屑寿命（重力步数）。12 步 × 0.12s/步 ≈ 1.4s，够看清飞散与落定，
        // 又不会长期堆积挡住地形。Q12 用户选定「短暂飞散后消失」。
        public const int DebrisLifetime = 12;

        // 碎屑老化：只对 Debris 生效，到期置空。地形/基底不受影响，不会被「老化掉」。
        // 与 StepGravity 分开是刻意的：重力只搬动、不增减粒子，老化才减粒子，
        // 这样两侧各自可独立断言，不会因为混在一起而说不清失败原因。
        // 返回本次消失的碎屑数。
        public int StepDebrisLife(int lifetime = DebrisLifetime)
        {
            if (lifetime <= 0) return 0;
            int removed = 0;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var p = At(x, y);
                    if (p == null || p.Kind != ParticleKind.Debris) continue;
                    p.Age++;
                    // 碎屑颜色随 Age 连续淡出：不标脏的话前 1.4 秒会一直停在最亮的一帧。
                    MarkDirty(x, y);
                    if (p.Age < lifetime) continue;
                    Set(x, y, null);
                    removed++;
                }
            }
            return removed;
        }

        // 当前场上碎屑数，供 HUD 与自测读数。
        public int CountDebris()
        {
            int n = 0;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var p = At(x, y);
                    if (p != null && p.Kind == ParticleKind.Debris) n++;
                }
            return n;
        }

        // 碎屑所在格（网格坐标），调试/截图核对用。
        public List<Coord> DebrisCells()
        {
            var list = new List<Coord>();
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var p = At(x, y);
                    if (p != null && p.Kind == ParticleKind.Debris) list.Add(new Coord(x, y));
                }
            return list;
        }
    }
}
