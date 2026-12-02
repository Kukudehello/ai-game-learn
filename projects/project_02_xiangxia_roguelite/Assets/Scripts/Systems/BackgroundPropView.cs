using System.Collections.Generic;
using UnityEngine;

// 背景物件可视化：程序化方块拼树/房屋/墙，按 PropRuntime 状态摆位置与倾斜。
// 纯视觉，不挂 Collider、不参与战斗与碰撞，可随时删掉重建。

namespace Xiangxia.Greybox
{
    public sealed class BackgroundPropView : MonoBehaviour
    {
        public const float CellScale = 0.5f;
        private static Sprite _square;
        private readonly List<Transform> _parts = new List<Transform>();
        private BackgroundProps.PropRuntime _runtime;
        private BackgroundProps.PropDef _def;
        private Vector3 _basePos;
        private float _shakePhase;

        public void Build(BackgroundProps.PropDef def, BackgroundProps.PropRuntime runtime)
        {
            _def = def;
            _runtime = runtime;
            _basePos = new Vector3(def.X, def.Y, 0.5f);
            transform.position = _basePos;

            int count = def.Kind == PropKind.Tree ? 3 : def.Kind == PropKind.House ? 4 : 2;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject(def.Id + "_part" + i);
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = GetSquare();
                sr.color = ColorFor(def.Kind, i);
                sr.sortingOrder = -5; // 背景，在角色/地形之后
                go.transform.localScale = Vector3.one * CellScale;
                go.transform.localPosition = PartOffset(def.Kind, i);
                _parts.Add(go.transform);
            }
            ApplyState(0f);
        }

        void Update()
        {
            if (_runtime == null) return;
            ApplyState(Time.deltaTime);
        }

        private void ApplyState(float dt)
        {
            var rt = _runtime;
            float shakeX = 0f;
            if (rt.State == PropState.Shaking)
            {
                _shakePhase += dt * 40f;
                shakeX = Mathf.Sin(_shakePhase) * 0.08f;
            }
            transform.position = _basePos + new Vector3(rt.OffsetX + shakeX, rt.OffsetY, 0f);
            transform.rotation = Quaternion.Euler(0f, 0f, rt.Tilt);
            bool hidden = rt.State == PropState.Shattered || rt.State == PropState.Launched;
            for (int i = 0; i < _parts.Count; i++) _parts[i].gameObject.SetActive(!hidden);
        }

        private static Vector3 PartOffset(PropKind kind, int i)
        {
            if (kind == PropKind.Tree)
                return new Vector3(0f, i * 0.45f, 0f); // 树干三节
            if (kind == PropKind.House)
                return new Vector3((i % 2) * 0.5f - 0.25f, i < 2 ? 0f : 0.5f, 0f); // 房身+屋顶
            return new Vector3(i * 0.4f, 0f, 0f); // 墙两段
        }

        private static Color ColorFor(PropKind kind, int i)
        {
            if (kind == PropKind.Tree) return i == 2 ? new Color(0.3f, 0.55f, 0.28f) : new Color(0.42f, 0.28f, 0.16f);
            if (kind == PropKind.House) return i >= 2 ? new Color(0.62f, 0.26f, 0.24f) : new Color(0.78f, 0.72f, 0.58f);
            return new Color(0.55f, 0.52f, 0.48f);
        }

        private static Sprite GetSquare()
        {
            if (_square != null) return _square;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            _square = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            return _square;
        }
    }
}
