using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

// 主项目粒子地形适配层：把独立沙盒的 ParticleGrid 接进灰盒世界坐标。
// 世界坐标 y 向上增长，ParticleGrid 的 y 向下增长，读写时使用 WorldToGridY 翻转。
// 旧 DestructibleTerrain 已在 v0.19 移除运行时实现，只保留形状规则与坚度常量供自测引用。

namespace Xiangxia.Greybox
{
    public sealed class ParticleTerrain : MonoBehaviour
    {
        private ParticleSandbox.ParticleGrid _grid;
        private Texture2D _texture;
        private SpriteRenderer _renderer;

        // ── 渲染缓冲与脏区（L8《承重》）──────────────────────────────────────
        // 旧实现每次刷新逐格 SetPixel 全图（6144 次 native 调用），一次攻击只动几格却要
        // 付整张图的代价。现在把像素维护在自己的 Color32[] 里，只重画脏格，最后一次性
        // SetPixels32 + Apply。像素结果与全量重绘逐像素一致（自测有断言）。
        private Color32[] _pixels;
        private int _pixelsW;
        private int _pixelsH;
        private int _inset;   // 格内留边：中间 span×span 是实心块，其余透明，形成颗粒感
        private int _span;
        private readonly List<ParticleSandbox.Coord> _dirtyScratch = new List<ParticleSandbox.Coord>(256);
        private static readonly Stopwatch Watch = new Stopwatch();

        // 渲染统计（L8 预算基线用；只读）。单位 ms 为 CPU 侧耗时，不含 GPU 呈现。
        public int RefreshCalls { get; private set; }
        public long RefreshCellsPainted { get; private set; }
        public int LastRefreshCells { get; private set; }
        public double LastRefreshMs { get; private set; }
        public double MaxRefreshMs { get; private set; }
        public double TotalRefreshMs { get; private set; }

        public void ResetRenderStats()
        {
            RefreshCalls = 0;
            RefreshCellsPainted = 0;
            LastRefreshCells = 0;
            LastRefreshMs = 0;
            MaxRefreshMs = 0;
            TotalRefreshMs = 0;
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int LastBroken { get; private set; }
        public int LastDamaged { get; private set; }
        public int LastHardened { get; private set; }
        public int LastDents { get; private set; }
        public int LastDebrisCleared { get; private set; }

        // 场上碎屑数（只读查询），给 HUD/截图工具做数值核对用。
        public int DebrisCount { get { return _grid == null ? 0 : _grid.CountDebris(); } }

        // 碎屑所在的网格列/行，调试用。
        public List<Vector2Int> DebrisCells()
        {
            var list = new List<Vector2Int>();
            if (_grid == null) return list;
            var cells = _grid.DebrisCells();
            for (int i = 0; i < cells.Count; i++) list.Add(new Vector2Int(cells[i].X, cells[i].Y));
            return list;
        }

        // 每格纹理像素：4×4 里画中心缩小的方块，边缘透明，形成颗粒感；世界尺寸不变。
        public const int PixelsPerCell = 4;

        // 分层：地表下 BreakableLayers 行可破，再往下为实心基底（不可破、不硬化）。
        // 世界坐标 y 向上：地表高度 = SurfaceLayers，玩家站在这条线之上。
        public const int SurfaceLayers = 6;
        public const int BreakableLayers = 5;
        public static int GroundY { get { return SurfaceLayers; } }

        // 角色中心应处的高度：地表格顶面(GroundY-0.5) + 角色半格高。
        // 中心放在 GroundY 会让方块底部悬空 0.25 格，看起来浮在地面上。
        public static float StandingY { get { return GroundY - 0.5f + GreyboxVisual.CharacterScale / 2f; } }

        // 攻击落点：以角色**身体所在的那一行**为基准，按朝向偏移。斜向只取主轴，避免打空。
        //
        // 格子 w 占世界 [w-0.5, w+0.5]（与 CellOverlapsAabb、纹理渲染一致）。角色站地表时
        // 中心 5.75、身体占 5.5~6.0，正好是第 GroundY 行的下半截；地表那行是 GroundY-1
        // （占 [GroundY-1.5, GroundY-0.5]），它的顶面就是角色脚底。
        // 旧写法基准恒为 playerY-1，把「水平」和「向上」一起往下压了一行：水平攻击于是削的是
        // 脚踩那块地表（用户反复报的「破坏脚下方块」），轨迹也跟着画在脚下（「比角色低一层」）。
        // 朝下要打的本来就是身体下面那格，只有它需要 -1。
        // 不能把落点钳在 groundY-1：玩家掉进自己挖的坑后，钳制会把落点算回地表第一行，
        // 结果在同一行反复打、永远挖不深（用户 E04 实测「只能破坏第一行」）。
        public static Vector2Int ImpactCell(int playerX, int playerY, int facingX, int facingY, int groundY)
        {
            int dx = facingX != 0 ? facingX : 0;
            int dy = facingY < 0 ? -1 : 0;
            return new Vector2Int(playerX + dx, playerY + dy);
        }

        // 攻击轨迹起点。两条都要满足：① 与角色同平面（不能画在脚下）；② 与真正被破坏的格子同列，
        // 做到「所见即所破」。
        // 水平：x 钉在落点那一列，y 用角色身体中线——落点格占 [y-0.5, y+0.5]，身体中线正好在格内。
        // 竖直/斜向：保持原样（用户确认过朝下轨迹没问题），从角色身前按朝向铺。
        public static Vector2 TrailOrigin(float playerX, float playerY, int facingX, int facingY,
            Vector2Int impactCell)
        {
            if (facingY == 0)
                return new Vector2(impactCell.x, playerY);
            float x = playerX + (facingX != 0 ? facingX * 0.5f : 0f);
            float y = playerY + (facingY > 0 ? 0.5f : 0f);
            return new Vector2(x, y);
        }

        public static int WorldToGridY(int worldY, int height)
        {
            return height - 1 - worldY;
        }

        public static int GridToWorldY(int gridY, int height)
        {
            return height - 1 - gridY;
        }

        // 格子 (x,y) 的世界范围是 [x-0.5,x+0.5]×[y-0.5,y+0.5]；与角色 AABB 做严格重叠。
        public static bool CellOverlapsAabb(int cellX, int cellY, float centerX, float centerY,
            float halfW, float halfH)
        {
            return centerX + halfW > cellX - 0.5f && centerX - halfW < cellX + 0.5f &&
                   centerY + halfH > cellY - 0.5f && centerY - halfH < cellY + 0.5f;
        }

        public bool IsSolidAt(int worldX, int worldY)
        {
            if (_grid == null || worldX < 0 || worldX >= Width || worldY < 0 || worldY >= Height) return false;
            var p = _grid.At(worldX, WorldToGridY(worldY, Height));
            return p != null && p.IsSolid;
        }

        // 角色 AABB 是否压到任何实体格；横向移动与跳跃顶头都用它。
        public bool OverlapsSolid(float centerX, float centerY, float halfW, float halfH)
        {
            if (_grid == null) return false;
            int minX = Mathf.FloorToInt(centerX - halfW - 0.5f);
            int maxX = Mathf.CeilToInt(centerX + halfW + 0.5f);
            int minY = Mathf.FloorToInt(centerY - halfH - 0.5f);
            int maxY = Mathf.CeilToInt(centerY + halfH + 0.5f);
            for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                {
                    if (!IsSolidAt(x, y)) continue;
                    if (CellOverlapsAabb(x, y, centerX, centerY, halfW, halfH)) return true;
                }
            return false;
        }

        // 返回角色 AABB 下方、且不高于 maxTop 的最高实体顶面；没有实体则 0。
        // 横向按角色宽度取多列，站在缺口边缘不会因为只查中心列而悬空。
        public float SupportTopAt(float centerX, float halfW, float maxTop)
        {
            if (_grid == null) return 0f;
            float best = 0f;
            int minX = Mathf.FloorToInt(centerX - halfW - 0.5f);
            int maxX = Mathf.CeilToInt(centerX + halfW + 0.5f);
            for (int x = minX; x <= maxX; x++)
            {
                if (x < 0 || x >= Width) continue;
                if (x + 0.5f <= centerX - halfW || x - 0.5f >= centerX + halfW) continue;
                for (int wy = Height - 1; wy >= 0; wy--)
                {
                    float top = wy + 0.5f;
                    if (top > maxTop + 0.001f) continue;
                    if (top <= best) break;
                    if (!IsSolidAt(x, wy)) continue;
                    best = top;
                    break;
                }
            }
            return best;
        }

        // 任何朝向都参与地形结算。水平攻击的落点在前方一格、形状只向前延伸，
        // 因此不会伤到玩家自己脚下；早先「水平完全不打地形」是过度修正（v0.30 用户反馈打不动方块）。
        public static bool AttackBreaksTerrain(int facingY)
        {
            return true;
        }

        public void Generate(int width, int height)
        {
            Width = width;
            Height = height;
            LastBroken = LastDamaged = LastHardened = LastDents = 0;
            _grid = new ParticleSandbox.ParticleGrid(width, height);

            // worldY >= GroundY 为空（玩家站立的空间）；GroundY-1 以下：表层可破，基底实心。
            for (int x = 0; x < width; x++)
            {
                for (int gy = 0; gy < height; gy++)
                {
                    int worldY = GridToWorldY(gy, height);
                    if (worldY >= GroundY)
                    {
                        _grid.Set(x, gy, null);
                        continue;
                    }
                    // 脚下 BreakableLayers 行为可破表层（金属带在脚下第一行），再往下是不可破实心基底。
                    if (worldY < GroundY - BreakableLayers)
                    {
                        _grid.Set(x, gy, ParticleSandbox.Particle.Bedrock());
                        continue;
                    }
                    bool isMetal = worldY == GroundY - 1 && x % 5 == 0;
                    _grid.Set(x, gy, isMetal
                        ? ParticleSandbox.Particle.Metal()
                        : ParticleSandbox.Particle.Soil());
                }
            }

            _pixelsW = width * PixelsPerCell;
            _pixelsH = height * PixelsPerCell;
            _pixels = new Color32[_pixelsW * _pixelsH];
            _inset = Mathf.RoundToInt((PixelsPerCell * (1f - GreyboxVisual.TerrainPixelScale)) / 2f);
            _span = PixelsPerCell - 2 * _inset;
            _dirtyScratch.Clear();

            _texture = new Texture2D(_pixelsW, _pixelsH, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;

            var go = new GameObject("ParticleFieldView");
            go.transform.SetParent(transform, false);
            // pixelsPerUnit=PixelsPerCell，世界尺寸仍是 width×height 个单位，格子坐标不变。
            go.transform.localPosition = new Vector3((width - 1) / 2f, (height - 1) / 2f, 1f);
            _renderer = go.AddComponent<SpriteRenderer>();
            _renderer.sprite = Sprite.Create(_texture,
                new Rect(0f, 0f, width * PixelsPerCell, height * PixelsPerCell),
                new Vector2(0.5f, 0.5f), PixelsPerCell);
            _renderer.sortingOrder = 0;

            RefreshAll();
        }

        public ParticleSandbox.ImpactResult ApplyImpact(int worldX, int worldY, float impact,
            DamageShape shape, int coverCells, int facingX = 0, int facingY = 0)
        {
            var empty = new ParticleSandbox.ImpactResult();
            if (_grid == null || Width <= 0 || Height <= 0) return empty;

            int gx = worldX;
            int gy = WorldToGridY(worldY, Height);
            ParticleSandbox.DamageShape particleShape;
            switch (shape)
            {
                case DamageShape.Vertical: particleShape = ParticleSandbox.DamageShape.Vertical; break;
                case DamageShape.Blast: particleShape = ParticleSandbox.DamageShape.Blast; break;
                case DamageShape.Point: particleShape = ParticleSandbox.DamageShape.Point; break;
                default: particleShape = ParticleSandbox.DamageShape.Horizontal; break;
            }

            // 世界的 y 向上为正，网格 y 向下为正：朝下劈（facingY=-1）要对应网格 +y。
            var result = _grid.ApplyImpact(gx, gy, particleShape, coverCells, impact,
                facingX, -facingY);
            LastBroken = result.Broken;
            LastDamaged = result.Damaged;
            LastHardened = result.Hardened;
            LastDents = result.Dents;
            RefreshDirty();
            return result;
        }

        public int StepGravity()
        {
            if (_grid == null) return 0;
            int moved = _grid.StepGravity();
            if (moved > 0) RefreshDirty();
            return moved;
        }

        // 碎屑老化（Q12）：飞散约 1.4s 后消失，避免碎块长期堆积挡住地形与角色。
        // 悬空不落的碎屑（Q08）同样到期消失，不再需要单独加滚落表现。
        public int StepDebrisLife()
        {
            if (_grid == null) return 0;
            // 碎屑颜色随 Age 连续变化，这一拍没消失也必须更新，否则淡出要到「消失那一拍」
            // 才突然出现，前 1.4 秒一直亮黄（截图实测踩过）。
            // Age++ 在网格里已逐格标脏，因此这里不再需要先 CountDebris 全表扫描：
            // 没有碎屑 → 没有脏格 → RefreshDirty 直接返回。
            int removed = _grid.StepDebrisLife();
            LastDebrisCleared = removed;
            RefreshDirty();
            return removed;
        }

        public float GetToughnessAtWorld(int worldX, int worldY)
        {
            if (_grid == null) return 0f;
            var p = _grid.At(worldX, WorldToGridY(worldY, Height));
            return p == null ? 0f : p.Toughness;
        }

        // 该列的支撑面：从地表往下找第一个实心格，返回它的 worldY + 1（角色脚底应站的高度）。
        // 纯查询，不改网格；角色每帧按此更新 GroundY，脚下方块被破坏后就会自然下落。
        public int SupportYAt(int worldX)
        {
            if (_grid == null || worldX < 0 || worldX >= Width) return GroundY;
            for (int wy = GroundY - 1; wy >= 0; wy--)
            {
                var p = _grid.At(worldX, WorldToGridY(wy, Height));
                if (p != null && p.IsSolid) return wy + 1; // 地面顶面，整数高度
            }
            return 0; // 整列打穿，落到世界底
        }

        // 支撑面对应的角色中心高度（含半格高修正）；脚下方块被打掉后随之下移。
        public float StandingYAt(int worldX)
        {
            int support = SupportYAt(worldX);
            return support <= 0 ? 0f : support - 0.5f + GreyboxVisual.CharacterScale / 2f;
        }

        public static Color32 ColorFor(ParticleSandbox.Particle p)
        {
            if (p == null || p.Kind == ParticleSandbox.ParticleKind.Empty)
                return new Color32(0, 0, 0, 0);
            if (p.Kind == ParticleSandbox.ParticleKind.Debris)
            {
                // 碎屑随寿命淡出（Q12）：前 1/3 保持亮黄——刚被轰飞，要看得清；
                // 之后渐暗并在最后 1/3 把 alpha 收到 0，消失前有一帧过渡而不是硬切。
                float lifeT = Mathf.Clamp01(p.Age / (float)ParticleSandbox.ParticleGrid.DebrisLifetime);
                float fade = lifeT <= 0.34f ? 0f : Mathf.InverseLerp(0.34f, 1f, lifeT);
                return new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Lerp(240f, 120f, fade)),
                    (byte)Mathf.RoundToInt(Mathf.Lerp(200f, 96f, fade)),
                    (byte)Mathf.RoundToInt(Mathf.Lerp(80f, 40f, fade)),
                    (byte)Mathf.RoundToInt(Mathf.Lerp(255f, 0f, fade)));
            }
            if (p.Kind == ParticleSandbox.ParticleKind.Soil)
                return new Color32(115, 82, 56, 255);
            if (p.Kind == ParticleSandbox.ParticleKind.Bedrock)
                return new Color32(58, 52, 48, 255);

            // 硬化 = 颜色加深（用户 v0.31 明确口径）。保持冷色相、只压暗不偏暖，
            // 否则会与土 (115,82,56) 的暖褐混同，玩家会误判那格已经变成土。
            //
            // 必须用离散档而不是线性插值：韧性每次只涨 1 点，按 (Toughness-12)/8 线性映射
            // 每击只差 6 个色阶，1080p 下肉眼分不出，等于「颜色加深」这个标志不存在。
            // 两路取最深：反复受击（DentCount）和硬化到高位（Toughness），谁深用谁。
            int dentTier = p.DentCount >= 6 ? 4 : p.DentCount >= 3 ? 3
                : p.DentCount >= 2 ? 2 : p.DentCount >= 1 ? 1 : 0;
            int hardTier = p.Toughness >= 19f ? 4 : p.Toughness >= 17f ? 3
                : p.Toughness >= 15f ? 2 : p.Toughness >= 13f ? 1 : 0;
            int tier = Mathf.Max(dentTier, hardTier);

            float t = tier / 4f;
            return new Color32(
                (byte)Mathf.Lerp(96f, 44f, t),
                (byte)Mathf.Lerp(112f, 56f, t),
                (byte)Mathf.Lerp(132f, 74f, t),
                255);
        }

        // 把一格的 4×4 像素写进 CPU 缓冲：先清成透明，再画中心缩小的方块。
        // 每格必须整块重写（含边框），否则上次残留的实心像素会在格子变空后留下来。
        private void PaintCell(int x, int worldY)
        {
            int gridY = WorldToGridY(worldY, Height);
            var p = _grid.At(x, gridY);
            var color = ColorFor(p);

            int baseX = x * PixelsPerCell;
            int baseY = worldY * PixelsPerCell;
            var clear = new Color32(0, 0, 0, 0);

            for (int dy = 0; dy < PixelsPerCell; dy++)
            {
                int row = (baseY + dy) * _pixelsW + baseX;
                for (int dx = 0; dx < PixelsPerCell; dx++)
                    _pixels[row + dx] = clear;
            }

            if (color.a == 0) return; // 空格：清完就走，省掉实心块写入
            for (int dy = _inset; dy < _inset + _span; dy++)
            {
                int row = (baseY + dy) * _pixelsW + baseX;
                for (int dx = _inset; dx < _inset + _span; dx++)
                    _pixels[row + dx] = color;
            }
        }

        private void UploadPixels(int cells)
        {
            Watch.Stop();
            double ms = Watch.Elapsed.TotalMilliseconds;
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);

            RefreshCalls++;
            RefreshCellsPainted += cells;
            LastRefreshCells = cells;
            LastRefreshMs = ms;
            TotalRefreshMs += ms;
            if (ms > MaxRefreshMs) MaxRefreshMs = ms;
        }

        // 全量重绘：初始化、以及自测「脏区结果与全量一致」的对照组用。
        public void RefreshAll()
        {
            if (_texture == null || _grid == null) return;
            Watch.Restart();
            for (int gy = 0; gy < Height; gy++)
            {
                int worldY = GridToWorldY(gy, Height);
                for (int x = 0; x < Width; x++) PaintCell(x, worldY);
            }
            UploadPixels(Width * Height);
            _grid.ClearDirty();
        }

        // 脏区重绘：只重画自上次刷新以来被改过的格。没有脏格就什么都不做
        // （重力步进绝大多数拍是这种情况，等于零成本）。
        private void RefreshDirty()
        {
            if (_texture == null || _grid == null) return;
            int cells = _grid.DirtyCount;
            if (cells == 0) return;

            Watch.Restart();
            _dirtyScratch.Clear();
            _grid.CopyDirtyTo(_dirtyScratch);
            for (int i = 0; i < _dirtyScratch.Count; i++)
            {
                var c = _dirtyScratch[i];
                PaintCell(c.X, GridToWorldY(c.Y, Height));
            }
            UploadPixels(cells);
            _grid.ClearDirty();
        }
    }
}
