using System.Collections.Generic;
using UnityEngine;

// 可破坏地形：灰盒用网格 SpriteRenderer 模拟 Tilemap，验证破坏玩法。
// 两档坚度：普通土 / 金铁（策划书 v0.4 灰盒范围）。
// 后续若要正式化，替换为 Unity Tilemap 运行时改格 + 脏块重建。

namespace Xiangxia.Greybox
{
    public class DestructibleTerrain : MonoBehaviour
    {
        // 土坚度 2 / 金铁坚度 12：横斩劲压 3.2 稳定破土，刺击 23.4 破金铁，两档区分明确。
        // 原土坚度 3 会让横斩 3.2 贴线，数值微调易翻转，故降到 2。
        public const float SoilHardness = 2f;
        public const float MetalHardness = 12f;

        private class Cell
        {
            public int X;
            public int Y;
            public float Hardness;
            public GameObject Obj;
            public SpriteRenderer Renderer;
        }

        private readonly Dictionary<int, Cell> _cells = new Dictionary<int, Cell>();
        public int Width { get; private set; }
        public int Height { get; private set; }

        private static int Key(int x, int y) => x * 1000 + y;

        public void Generate(int width, int height)
        {
            Width = width;
            Height = height;
            _cells.Clear();

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    bool isMetal = (y == 3 && x % 5 == 0); // 一条金铁矿脉
                    float hardness = isMetal ? MetalHardness : SoilHardness;

                    var go = new GameObject($"Cell_{x}_{y}");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(x, y, 1f);

                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = CreateSquareSprite();
                    sr.color = isMetal ? new Color(0.55f, 0.57f, 0.62f) : new Color(0.45f, 0.32f, 0.22f);
                    sr.sortingOrder = 0;

                    _cells[Key(x, y)] = new Cell
                    {
                        X = x, Y = y, Hardness = hardness, Obj = go, Renderer = sr
                    };
                }
            }
        }

        // 生成形状覆盖的格子坐标。水平条带沿 x 展开，点状只取中心一格。
        public static List<Vector2Int> ShapeCells(int cx, int cy, DamageShape shape, int cells)
        {
            var result = new List<Vector2Int>();
            int span = Mathf.Max(cells, 1);
            switch (shape)
            {
                case DamageShape.Horizontal:
                    int half = span / 2;
                    for (int i = -half; i <= half; i++)
                        result.Add(new Vector2Int(cx + i, cy));
                    break;
                case DamageShape.Point:
                    result.Add(new Vector2Int(cx, cy));
                    break;
            }
            return result;
        }

        // 尝试破坏形状覆盖的格子。返回实际破坏数，供 HUD 和自测用。
        public int TryBreak(int cx, int cy, DamageDensity.Result density, DamageShape shape)
        {
            var targets = ShapeCells(cx, cy, shape, Mathf.RoundToInt(density.Area));
            int broken = 0;
            foreach (var pos in targets)
            {
                if (!_cells.TryGetValue(Key(pos.x, pos.y), out var cell)) continue;
                if (!DamageDensity.CanBreak(density, cell.Hardness)) continue;

                Destroy(cell.Obj);
                _cells.Remove(Key(pos.x, pos.y));
                broken++;
            }
            return broken;
        }

        // 供自测用：只算形状覆盖哪些格，不依赖 Unity 对象。
        public static int CountShapeCells(DamageShape shape, int cells)
        {
            return ShapeCells(0, 0, shape, cells).Count;
        }

        public float GetHardnessAt(int x, int y)
        {
            return _cells.TryGetValue(Key(x, y), out var c) ? c.Hardness : 0f;
        }

        private static Sprite _square;
        private static Sprite CreateSquareSprite()
        {
            if (_square != null) return _square;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            _square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            return _square;
        }
    }
}
