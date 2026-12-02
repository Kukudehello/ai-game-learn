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

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int LastBroken { get; private set; }
        public int LastHardened { get; private set; }
        public int LastDents { get; private set; }

        public static int WorldToGridY(int worldY, int height)
        {
            return height - 1 - worldY;
        }

        public static int GridToWorldY(int gridY, int height)
        {
            return height - 1 - gridY;
        }

        public void Generate(int width, int height)
        {
            Width = width;
            Height = height;
            LastBroken = LastHardened = LastDents = 0;
            _grid = new ParticleSandbox.ParticleGrid(width, height);

            for (int x = 0; x < width; x++)
            {
                for (int gy = 0; gy < height; gy++)
                {
                    int worldY = GridToWorldY(gy, height);
                    bool isMetal = worldY == 3 && x % 5 == 0;
                    _grid.Set(x, gy, isMetal
                        ? ParticleSandbox.Particle.Metal()
                        : ParticleSandbox.Particle.Soil());
                }
            }

            _texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;

            var go = new GameObject("ParticleFieldView");
            go.transform.SetParent(transform, false);
            // 像素中心对齐旧格子的整数世界坐标。
            go.transform.localPosition = new Vector3((width - 1) / 2f, (height - 1) / 2f, 1f);
            _renderer = go.AddComponent<SpriteRenderer>();
            _renderer.sprite = Sprite.Create(_texture, new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f), 1f);
            _renderer.sortingOrder = 0;

            Refresh();
        }

        public ParticleSandbox.ImpactResult ApplyImpact(int worldX, int worldY, float impact,
            DamageShape shape, int coverCells)
        {
            var empty = new ParticleSandbox.ImpactResult();
            if (_grid == null || Width <= 0 || Height <= 0) return empty;

            int gx = worldX;
            int gy = WorldToGridY(worldY, Height);
            var particleShape = shape == DamageShape.Horizontal
                ? ParticleSandbox.DamageShape.Horizontal
                : ParticleSandbox.DamageShape.Point;

            var result = _grid.ApplyImpact(gx, gy, particleShape, coverCells, impact);
            LastBroken = result.Broken;
            LastHardened = result.Hardened;
            LastDents = result.Dents;
            Refresh();
            return result;
        }

        public int StepGravity()
        {
            if (_grid == null) return 0;
            int moved = _grid.StepGravity();
            if (moved > 0) Refresh();
            return moved;
        }

        public float GetToughnessAtWorld(int worldX, int worldY)
        {
            if (_grid == null) return 0f;
            var p = _grid.At(worldX, WorldToGridY(worldY, Height));
            return p == null ? 0f : p.Toughness;
        }

        public static Color32 ColorFor(ParticleSandbox.Particle p)
        {
            if (p == null || p.Kind == ParticleSandbox.ParticleKind.Empty)
                return new Color32(0, 0, 0, 0);
            if (p.Kind == ParticleSandbox.ParticleKind.Debris)
                return new Color32(240, 200, 80, 255);
            if (p.Kind == ParticleSandbox.ParticleKind.Soil)
                return new Color32(115, 82, 56, 255);

            // 硬化：金铁全程保持冷色，只提高亮度。v0.20 之前朝暖色走，硬化到顶是 (230,150,110)，
            // 再叠加凹陷压暗就变成与土 (115,82,56) 几乎同色，玩家会误判那里已经是土。
            float t = Mathf.Clamp01((p.Toughness - 12f) / 8f);
            float r = Mathf.Lerp(96f, 200f, t);
            float g = Mathf.Lerp(112f, 220f, t);
            float b = Mathf.Lerp(132f, 240f, t);

            // 凹陷：被反复轰击的格压暗，越砸越暗，形成肉眼可见的坑。
            // v0.20：压暗幅度收窄（0.85/0.75/0.65）。原先 0.45 会把硬化提亮整个盖掉，
            // 结果「越打越暗」——玩家读成「砸坏了」，而实际是「更难砸了」，语义反了。
            float shade = p.DentCount >= 6 ? 0.72f
                : p.DentCount >= 3 ? 0.85f
                : p.DentCount >= 1 ? 0.95f
                : 1f;
            return new Color32(
                (byte)(r * shade),
                (byte)(g * shade),
                (byte)(b * shade),
                255);
        }

        private void Refresh()
        {
            if (_texture == null || _grid == null) return;
            for (int gy = 0; gy < Height; gy++)
            {
                int worldY = GridToWorldY(gy, Height);
                for (int x = 0; x < Width; x++)
                    _texture.SetPixel(x, worldY, ColorFor(_grid.At(x, gy)));
            }
            _texture.Apply(false);
        }
    }
}
