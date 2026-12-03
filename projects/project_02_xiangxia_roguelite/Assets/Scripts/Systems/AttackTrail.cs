using UnityEngine;

// 攻击轨迹：程序化方块，沿攻击落点方向短暂显示，给玩家可见的出手反馈。
// 灰盒用方块，不依赖美术；只显示不参与碰撞或判定。

namespace Xiangxia.Greybox
{
    public sealed class AttackTrail : MonoBehaviour
    {
        public const float LifeTime = 0.12f;      // 显示时长，够看清又不拖影
        public const int MaxCells = 8;            // 单条轨迹最多方块数，防止大面积招式刷屏

        private readonly SpriteRenderer[] _cells = new SpriteRenderer[MaxCells];
        private int _count;
        private float _ttl;
        private static Sprite _square;

        void Awake()
        {
            for (int i = 0; i < MaxCells; i++)
            {
                var go = new GameObject("TrailCell_" + i);
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = GetSquare();
                sr.color = new Color(1f, 0.92f, 0.55f, 0.85f);
                sr.sortingOrder = 20;
                sr.enabled = false;
                _cells[i] = sr;
            }
        }

        void Update()
        {
            if (_ttl <= 0f) return;
            _ttl -= Time.deltaTime;
            if (_ttl <= 0f) Clear();
        }

        // 立即收掉所有轨迹方块。除了 Update 到期调用，批处理截图也要用：
        // batchmode 下时间不推进，Update 一辈子跑不到 _ttl<=0，轨迹会一直盖在画面上，
        // 挡住碎屑等真正要看的东西（v0.32 截图排查踩过）。
        public void Clear()
        {
            _ttl = 0f;
            _count = 0;
            for (int i = 0; i < MaxCells; i++)
                if (_cells[i] != null) _cells[i].enabled = false;
        }

        // 从 (startX,startY) 起沿方向铺 count 个小方块；用浮点坐标对齐角色真实高度，
        // 传整数格会让轨迹比角色中心高半格。只显示不参与判定。
        public void Show(float startX, float startY, int fx, int fy, int count, float cellScale)
        {
            if (_cells[0] == null) Awake();
            _count = Mathf.Clamp(count, 1, MaxCells);
            _ttl = LifeTime;
            for (int i = 0; i < MaxCells; i++)
            {
                bool active = i < _count;
                var sr = _cells[i];
                sr.enabled = active;
                if (!active) continue;
                sr.transform.position = new Vector3(startX + fx * i, startY + fy * i, -0.5f);
                sr.transform.localScale = Vector3.one * cellScale;
            }
        }

        private static Sprite GetSquare()
        {
            if (_square != null) return _square;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var color = new Color32(255, 255, 255, 255);
            tex.SetPixels32(new[] { color, color, color, color });
            tex.Apply(false);
            tex.filterMode = FilterMode.Point;
            _square = Sprite.Create(tex, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), 2f);
            return _square;
        }
    }
}
