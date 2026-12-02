using System.Collections.Generic;
using UnityEngine;

// v0.19 起旧格子地形已停止使用：主玩法走 ParticleTerrain（粒子物理）。
// 本文件只保留「破坏形状」规则和两档坚度常量，供自测与 HUD 判定引用，
// 不再继承 MonoBehaviour，也不会被挂载到任何 GameObject。
// 需要旧实现（网格 SpriteRenderer + TryBreak）时从 git 历史 v0.18.1 取。

namespace Xiangxia.Greybox
{
    public static class DestructibleTerrain
    {
        // 土坚度 2 / 金铁坚度 12：横斩劲压 3.2 稳定破土，刺击 23.4 破金铁，两档区分明确。
        // 与 ParticleSandbox.Particle.Soil()/Metal() 的 Toughness 必须保持一致（见账本 Q04）。
        public const float SoilHardness = 2f;
        public const float MetalHardness = 12f;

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

        // 供自测用：只算形状覆盖哪些格，不依赖 Unity 对象。
        public static int CountShapeCells(DamageShape shape, int cells)
        {
            return ShapeCells(0, 0, shape, cells).Count;
        }
    }
}
