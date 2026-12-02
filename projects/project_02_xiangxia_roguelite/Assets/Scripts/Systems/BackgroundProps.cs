using System;
using System.Collections.Generic;
using UnityEngine;

// 背景物件破坏系统（灰盒，纯视觉）：树/房屋/墙被附近招式波及，按威力四档表现。
// 不参与碰撞、不挡路、不进战斗判定；只改视觉状态与位置。
// 术语：内部叫劲压(density)，四档表现叫摇晃/轰倒/轰飞/粉碎。

namespace Xiangxia.Greybox
{
    public enum PropKind { Tree, House, Wall }
    public enum PropState { Intact, Shaking, Toppled, Launched, Shattered }

    public static class BackgroundProps
    {
        // 物件静态定义：位置、类型、耐久、联动关系。
        public sealed class PropDef
        {
            public readonly string Id;
            public readonly PropKind Kind;
            public readonly float X;
            public readonly float Y;
            public readonly float Toughness;   // 触发「轰倒」的劲压门槛
            public readonly string LinkedTo;   // 墙体联动：跟随哪个房屋倒下

            public PropDef(string id, PropKind kind, float x, float y, float toughness, string linkedTo = null)
            {
                Id = id;
                Kind = kind;
                X = x;
                Y = y;
                Toughness = toughness;
                LinkedTo = linkedTo;
            }
        }

        // 运行时状态：当前表现、摇晃计时、位移偏移、联动倒计时。
        public sealed class PropRuntime
        {
            public PropState State = PropState.Intact;
            public float ShakeTimer;
            public float OffsetX;
            public float OffsetY;
            public float Tilt;
            public bool CascadeQueued;
            public float CascadeDelay;

            public bool IsGone { get { return State == PropState.Shattered || State == PropState.Launched; } }
        }

        // 四档威力映射：劲压相对物件耐久的比例决定表现。
        // <0.5 无反应；0.5~1 摇晃；1~2 轰倒；>=2 粉碎。轰飞是墙体联动专用（被房屋带飞）。
        public static class PropDamage
        {
            public static PropState Evaluate(float density, float toughness)
            {
                if (toughness <= 0f) return PropState.Intact;
                float ratio = density / toughness;
                if (ratio < 0.5f) return PropState.Intact;
                if (ratio < 1f) return PropState.Shaking;
                if (ratio < 2f) return PropState.Toppled;
                return PropState.Shattered;
            }

            // 房屋轰倒/粉碎时，联动墙体按距离依次被带飞（轰飞档）。
            public static bool ShouldCascade(PropDef wall, PropDef source, PropState sourceState)
            {
                if (wall == null || source == null) return false;
                if (string.IsNullOrEmpty(wall.LinkedTo) || wall.LinkedTo != source.Id) return false;
                return sourceState == PropState.Toppled || sourceState == PropState.Shattered;
            }
        }

        // 物件场：管理定义与运行时状态，提供冲击结算与联动传播。
        public sealed class PropField
        {
            private readonly List<PropDef> _defs = new List<PropDef>();
            private readonly Dictionary<string, PropRuntime> _runtime = new Dictionary<string, PropRuntime>();

            public IReadOnlyList<PropDef> Defs { get { return _defs; } }

            public void Add(PropDef def)
            {
                if (def == null || _runtime.ContainsKey(def.Id)) return;
                _defs.Add(def);
                _runtime[def.Id] = new PropRuntime();
            }

            public void Clear()
            {
                _defs.Clear();
                _runtime.Clear();
            }

            public PropRuntime Get(string id)
            {
                PropRuntime r;
                return _runtime.TryGetValue(id, out r) ? r : null;
            }

            // 一次冲击的结果：受影响物件 id 与档位，供 HUD/自测核对。
            public struct ImpactEvent
            {
                public string Id;
                public PropState State;
                public ImpactEvent(string id, PropState state) { Id = id; State = state; }
            }

            // 范围内招式冲击：只处理尚存物件；已粉碎/轰飞的不重复触发。
            // radius 用招式覆盖格数换算，档位用 density/toughness 映射。
            public List<ImpactEvent> ApplyImpact(float ax, float ay, float density, float radius)
            {
                var events = new List<ImpactEvent>();
                var cascadingSources = new List<PropDef>();

                for (int i = 0; i < _defs.Count; i++)
                {
                    var def = _defs[i];
                    var rt = _runtime[def.Id];
                    if (rt.IsGone) continue;
                    if (Mathf.Abs(def.X - ax) > radius || Mathf.Abs(def.Y - ay) > radius + 1f) continue;

                    var state = PropDamage.Evaluate(density, def.Toughness);
                    if (state == PropState.Intact) continue;

                    // 同一击里房屋也会被轰倒/粉碎时，联动墙不直接吃这次冲击，
                    // 改走房屋带倒路径，否则墙先被粉碎就看不到联动。
                    if (def.Kind == PropKind.Wall && !string.IsNullOrEmpty(def.LinkedTo))
                    {
                        var source = FindDef(def.LinkedTo);
                        var sourceRt = source == null ? null : _runtime[source.Id];
                        if (source != null && sourceRt != null && !sourceRt.IsGone)
                        {
                            var sourceState = PropDamage.Evaluate(density, source.Toughness);
                            if (sourceState == PropState.Toppled || sourceState == PropState.Shattered) continue;
                        }
                    }

                    ApplyState(def, rt, state);
                    events.Add(new ImpactEvent(def.Id, state));
                    if (def.Kind != PropKind.Wall &&
                        (state == PropState.Toppled || state == PropState.Shattered))
                    {
                        cascadingSources.Add(def);
                    }
                }

                // 房屋倒下/粉碎 → 联动墙体按定义顺序排队，Step 再依次轰飞。
                for (int i = 0; i < cascadingSources.Count; i++)
                {
                    var source = cascadingSources[i];
                    int cascadeIndex = 0;
                    for (int j = 0; j < _defs.Count; j++)
                    {
                        var wall = _defs[j];
                        if (wall.Kind != PropKind.Wall ||
                            !PropDamage.ShouldCascade(wall, source, _runtime[source.Id].State)) continue;
                        var wallRt = _runtime[wall.Id];
                        if (wallRt.IsGone || wallRt.CascadeQueued) continue;
                        wallRt.CascadeQueued = true;
                        wallRt.CascadeDelay = 0.08f * (cascadeIndex + 1);
                        wallRt.State = PropState.Shaking;
                        wallRt.ShakeTimer = wallRt.CascadeDelay + 0.1f;
                        cascadeIndex++;
                        events.Add(new ImpactEvent(wall.Id, PropState.Shaking));
                    }
                }
                return events;
            }

            private PropDef FindDef(string id)
            {
                for (int i = 0; i < _defs.Count; i++)
                    if (_defs[i].Id == id) return _defs[i];
                return null;
            }

            // 可站立平台：只有房屋屋顶和墙顶，树不挡路也不可站。
            // 房屋/墙仍不做横向碰撞，避免敌人被背景物卡死；玩家可从下方穿过、从上方踩住。
            public static bool TryGetPlatformTop(PropDef def, PropRuntime rt,
                out float left, out float right, out float top)
            {
                left = right = top = 0f;
                if (def == null || rt == null) return false;
                if (rt.State != PropState.Intact && rt.State != PropState.Shaking) return false;
                if (def.Kind == PropKind.House)
                {
                    left = def.X - 0.5f;
                    right = def.X + 0.5f;
                    top = def.Y + 0.75f;
                    return true;
                }
                if (def.Kind == PropKind.Wall)
                {
                    left = def.X - 0.25f;
                    right = def.X + 0.65f;
                    top = def.Y + 0.25f;
                    return true;
                }
                return false;
            }

            // 返回角色 AABB 下方、且不高于 maxTop 的最高物件顶面；没有则 0。
            public float SupportTopAt(float centerX, float halfW, float maxTop)
            {
                float best = 0f;
                for (int i = 0; i < _defs.Count; i++)
                {
                    var def = _defs[i];
                    var rt = _runtime[def.Id];
                    float left, right, top;
                    if (!TryGetPlatformTop(def, rt, out left, out right, out top)) continue;
                    if (top > maxTop + 0.001f) continue;
                    if (right <= centerX - halfW || left >= centerX + halfW) continue;
                    if (top > best) best = top;
                }
                return best;
            }

            private static void ApplyState(PropDef def, PropRuntime rt, PropState state)
            {
                rt.State = state;
                switch (state)
                {
                    case PropState.Shaking:
                        rt.ShakeTimer = 0.4f;
                        break;
                    case PropState.Toppled:
                        rt.Tilt = def.Kind == PropKind.Tree ? 80f : 55f;
                        rt.OffsetY = -0.3f;
                        break;
                    case PropState.Launched:
                        rt.OffsetX = 2f;
                        rt.OffsetY = 1.5f;
                        rt.Tilt = 120f;
                        rt.CascadeQueued = false;
                        break;
                    case PropState.Shattered:
                        rt.OffsetY = -0.8f;
                        break;
                }
            }

            // 每帧推进摇晃与联动倒计时；返回是否有状态变化（供渲染刷新）。
            public bool Step(float dt)
            {
                bool changed = false;
                for (int i = 0; i < _defs.Count; i++)
                {
                    var def = _defs[i];
                    var rt = _runtime[def.Id];

                    if (rt.CascadeQueued)
                    {
                        rt.CascadeDelay -= dt;
                        changed = true;
                        if (rt.CascadeDelay <= 0f)
                        {
                            ApplyState(def, rt, PropState.Launched);
                        }
                        continue;
                    }

                    if (rt.State != PropState.Shaking) continue;
                    if (rt.ShakeTimer > 0f)
                    {
                        rt.ShakeTimer -= dt;
                        changed = true;
                        if (rt.ShakeTimer <= 0f)
                        {
                            rt.ShakeTimer = 0f;
                            rt.State = PropState.Intact;
                        }
                    }
                }
                return changed;
            }
        }
    }
}
