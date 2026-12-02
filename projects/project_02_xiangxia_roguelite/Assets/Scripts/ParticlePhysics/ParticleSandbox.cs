using System;
using System.Collections.Generic;

// 粒子物理核心（自研，来源于 temp/particle_sandbox，2026-12-02 并入主项目）。
// 模型保留最小可验证闭环：破坏形状 → 冲击判定 → 加工硬化 → 碎屑重力。
// 术语对齐策划书：内部叫韧性/硬化率/硬化上限，UI 层才叫坚度/加工硬化。
// 本文件无第三方代码；GitHub 候选仅作架构参考，许可/安全评估见工作日志。

namespace ParticleSandbox
{
    public enum ParticleKind { Empty, Soil, Metal, Debris, Bedrock }
    public enum DamageShape { Horizontal, Point }

    public sealed class Particle
    {
        public ParticleKind Kind;
        public float Toughness;      // 当前韧性（破坏门槛）
        public float HardeningRate;  // 每次未破防时提高多少
        public float HardeningCap;   // 韧性上限
        public int DentCount;        // 凹陷次数，每 3 次视作表层碎裂一次

        public Particle(ParticleKind kind, float toughness = 0f, float rate = 0f, float cap = 0f)
        {
            Kind = kind;
            Toughness = toughness;
            HardeningRate = rate;
            HardeningCap = cap;
        }

        public bool IsSolid
        {
            get { return Kind == ParticleKind.Soil || Kind == ParticleKind.Metal || Kind == ParticleKind.Bedrock; }
        }

        // 实心基底：不可破、不硬化、碎屑不可穿透，作为地形的托底。
        public static Particle Bedrock()
        {
            return new Particle(ParticleKind.Bedrock, 9999f, 0f, 9999f);
        }

        public static Particle Soil()
        {
            return new Particle(ParticleKind.Soil, 2f, 0f, 2f);
        }

        public static Particle Metal()
        {
            return new Particle(ParticleKind.Metal, 12f, 1f, 20f);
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
        public int Broken;
        public int Hardened;
        public int Dents;
    }

    // 网格化粒子场。地形粒子静止，被击碎后变成可下落的 Debris。
    public sealed class ParticleGrid
    {
        public readonly int Width;
        public readonly int Height;
        private readonly Particle[] _cells;

        public ParticleGrid(int width, int height)
        {
            Width = width;
            Height = height;
            _cells = new Particle[width * height];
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

            // 纵向或斜向：从落点顺着攻击方向延伸，形成一列（斜向则为一条斜线）。
            if (dirY != 0)
            {
                for (int i = 0; i < n; i++)
                    cells.Add(new Coord(cx + dirX * i, cy + dirY * i));
                return cells;
            }

            // 水平（或无方向）：以落点为中心向两侧展开，保持横斩原有覆盖宽度。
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

        public ImpactResult ApplyImpact(int cx, int cy, DamageShape shape, int coverCells, float impact,
            int dirX, int dirY)
        {
            var result = new ImpactResult();
            var cells = ShapeCells(cx, cy, shape, coverCells, dirX, dirY);

            foreach (var c in cells)
            {
                var p = At(c.X, c.Y);
                if (p == null || p.Kind == ParticleKind.Empty) continue;
                if (p.Kind == ParticleKind.Bedrock) continue; // 实心基底不可破也不硬化

                if (p.Kind == ParticleKind.Debris)
                {
                    Set(c.X, c.Y, null);
                    result.Broken++;
                    continue;
                }

                if (impact >= p.Toughness)
                {
                    Set(c.X, c.Y, new Particle(ParticleKind.Debris));
                    result.Broken++;
                    continue;
                }

                // 泥土脆，不硬化；金属等延展性物质连续轰击会提高韧性，且有上限。
                if (p.Kind == ParticleKind.Metal && p.HardeningRate > 0f)
                {
                    float next = Math.Min(p.HardeningCap, p.Toughness + p.HardeningRate);
                    if (next > p.Toughness)
                    {
                        p.Toughness = next;
                        p.DentCount++;
                        result.Hardened++;
                        if (p.DentCount % 3 == 0) result.Dents++;
                    }
                }
            }
            return result;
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
    }
}
