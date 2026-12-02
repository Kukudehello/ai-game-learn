using UnityEngine;

// 玩家基础动作：左右移动、跳跃、闪避。
// v0.12：普通闪避改为双击左/右方向键；身法仍是方向键+Shift 或跳跃中+Shift。
// 灰盒用程序化方块，不依赖外部素材。

namespace Xiangxia.Greybox
{
    public enum DodgeTrigger { Normal, Direction, Air }

    public class PlayerController : MonoBehaviour
    {
        public float MoveSpeed = 5f;
        public float JumpSpeed = 8f;
        public float Gravity = 20f;
        public float DodgeDistance = 1f;       // 普通闪避固定 1 格
        public float DodgeCooldown = 0.6f;
        public const float DoubleTapWindow = 0.25f;

        // 战斗：血量、受击无敌帧（灰盒用固定 0.8s，够看清反馈又不至于无敌太久）
        public float Hp { get; private set; } = CombatSystem.PlayerMaxHp;
        public float InvulnerableTime = 0.8f;
        private float _invulnTimer;

        private float _lastLeftTapTime = -999f;
        private float _lastRightTapTime = -999f;
        private float _vy;
        private bool _grounded = true;
        private float _dodgeTimer;
        private SpriteRenderer _sr;
        private Color _baseColor = new Color(0.9f, 0.9f, 0.95f);

        public int GridX => Mathf.RoundToInt(transform.position.x);
        public int GridY => Mathf.RoundToInt(transform.position.y);

        // 朝向：最后按下的方向键决定，斜向为两键组合，松开后保持。供攻击/轨迹/破坏点共用。
        public int FacingX { get; private set; } = 1;
        public int FacingY { get; private set; } = 0;
        public Vector2Int Facing => new Vector2Int(FacingX, FacingY);

        // 灰盒地面高度：地形分层后站表层顶，由 GameBootstrap 注入。
        public float GroundY = 0f;

        private ParticleTerrain _terrain;
        private BackgroundProps.PropField _props;
        private const float CollisionSkin = 0.001f;

        private float HalfW { get { return GreyboxVisual.CharacterScale * 0.5f; } }
        private float HalfH { get { return GreyboxVisual.CharacterScale * 0.5f; } }

        public bool IsGrounded => _grounded;
        public bool IsDodging => _dodgeTimer > 0f;

        // 注入世界：地形实体格做横向/顶头碰撞，背景房屋屋顶/墙顶做单向可站立面。
        public void BindWorld(ParticleTerrain terrain, BackgroundProps.PropField props)
        {
            _terrain = terrain;
            _props = props;
        }

        // 截图/测试用：固定朝向，运行时按方向键会覆盖。避免绕过输入系统去改私有字段。
        public void SetFacing(int x, int y)
        {
            FacingX = x == 0 ? 0 : (x > 0 ? 1 : -1);
            FacingY = y == 0 ? 0 : (y > 0 ? 1 : -1);
        }

        // 纯函数：由当前按住的方向键求朝向；无键按下时保持旧朝向。供自测覆盖。
        public static Vector2Int FacingFromHeld(bool left, bool right, bool up, bool down,
            int curX, int curY)
        {
            int x = (right ? 1 : 0) - (left ? 1 : 0);
            int y = (up ? 1 : 0) - (down ? 1 : 0);
            return (x == 0 && y == 0) ? new Vector2Int(curX, curY) : new Vector2Int(x, y);
        }

        // 位移事件：每次闪避自增，供 HUD 只在触发瞬间刷新，避免每帧刷屏
        public int DodgeEventId { get; private set; }
        public float LastDodgeDistance { get; private set; }
        public bool LastDodgeWasArt { get; private set; }
        public DodgeTrigger LastDodgeTrigger { get; private set; }

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            transform.localScale = Vector3.one * GreyboxVisual.CharacterScale;
            _sr.sprite = CreateSquareSprite();
            _sr.color = _baseColor;
            _sr.sortingOrder = 10;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_dodgeTimer > 0f) _dodgeTimer -= dt;
            if (_invulnTimer > 0f) _invulnTimer -= dt;

            float horizontal = 0f;
            bool heldLeft = Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
            bool heldRight = Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
            bool heldUp = Input.GetKey(KeyCode.UpArrow);
            bool heldDown = Input.GetKey(KeyCode.DownArrow);
            if (heldLeft) horizontal = -1f;
            if (heldRight) horizontal = 1f;

            // 朝向随方向键（含斜向），无键按下时保持上一次朝向。
            var facing = FacingFromHeld(heldLeft, heldRight, heldUp, heldDown, FacingX, FacingY);
            FacingX = facing.x;
            FacingY = facing.y;

            // 跳跃：只用上箭头（W 已占用为招式槽 2），落地才能跳
            if (Input.GetKeyDown(KeyCode.UpArrow) && _grounded)
            {
                _vy = JumpSpeed;
                _grounded = false;
            }

            // 普通闪避：双击左/右方向键，朝对应方向移动 1 格。A/D 只移动，不触发闪避。
            if (Input.GetKeyDown(KeyCode.LeftArrow)) RegisterDirectionTap(-1f);
            if (Input.GetKeyDown(KeyCode.RightArrow)) RegisterDirectionTap(1f);

            // 身法：方向键+Shift 或 跳跃中+Shift。地面单按 Shift 不再闪避。
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
            {
                bool withDirection = Mathf.Abs(horizontal) > 0.01f;
                bool inAir = !_grounded;
                if (ShiftTriggersDodge(inAir, withDirection))
                {
                    float dir = withDirection ? horizontal : 1f;
                    TryDodge(dir, inAir ? DodgeTrigger.Air : DodgeTrigger.Direction);
                }
            }

            // 水平移动：实体格会挡住，缺口的边缘按角色宽度判定，不再整格穿过去。
            TryMoveHorizontal(horizontal * MoveSpeed * dt);

            // 重力与落地：地形实体格 + 房屋屋顶/墙顶都可作为支撑面。
            UpdateVertical(dt);

            // 颜色反馈：受击无敌期闪红 > 闪避绿 > 常态
            if (_sr != null)
            {
                if (_invulnTimer > 0f && Mathf.FloorToInt(_invulnTimer * 12f) % 2 == 0)
                    _sr.color = new Color(1f, 0.35f, 0.35f);
                else
                    _sr.color = IsDodging ? new Color(0.4f, 1f, 0.6f) : _baseColor;
            }
        }

        // 支撑面变化：脚下方块被打掉后地面下降，站着的角色转为下落；空中不影响。
        public void RefreshGroundSupport(float supportY)
        {
            if (supportY < 0f) supportY = 0f;
            if (_grounded && supportY < transform.position.y - 0.01f)
                _grounded = false;
            GroundY = supportY;
        }

        // 无参版：按当前世界（地形 + 屋顶/墙顶）重新求支撑面，供 GameBootstrap 重力步进后同步。
        public void RefreshGroundSupport()
        {
            float top = ResolveSupportTop(transform.position.y - HalfH + 0.06f);
            float center = top <= 0f ? 0f : top + HalfH;
            if (_grounded && center < transform.position.y - 0.01f)
                _grounded = false;
            GroundY = center;
        }

        private float ResolveSupportTop(float maxTop)
        {
            float top = 0f;
            if (_terrain != null)
                top = Mathf.Max(top, _terrain.SupportTopAt(transform.position.x, HalfW, maxTop));
            if (_props != null)
                top = Mathf.Max(top, _props.SupportTopAt(transform.position.x, HalfW, maxTop));
            return top;
        }

        private bool OverlapsWorld(float centerX, float centerY)
        {
            if (_terrain == null) return false;
            return _terrain.OverlapsSolid(centerX, centerY, HalfW, HalfH - CollisionSkin);
        }

        // 扫掠式横移：每次最多 0.05 格，遇到实体格立刻停，避免速度大时穿墙。
        public bool TryMoveHorizontal(float dx)
        {
            if (Mathf.Abs(dx) <= 1e-6f) return false;
            float startX = transform.position.x;
            float targetX = transform.position.x + dx;
            if (_terrain != null)
                targetX = Mathf.Clamp(targetX, 0f, _terrain.Width - 1f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(targetX - transform.position.x) / 0.05f));
            float step = (targetX - transform.position.x) / steps;
            for (int i = 0; i < steps; i++)
            {
                float nextX = transform.position.x + step;
                if (OverlapsWorld(nextX, transform.position.y)) break;
                transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            }
            return Mathf.Abs(transform.position.x - startX) > 1e-6f;
        }

        private void UpdateVertical(float dt)
        {
            float supportTop = ResolveSupportTop(transform.position.y - HalfH + 0.06f);
            if (_grounded)
            {
                float expected = supportTop + HalfH;
                if (transform.position.y - expected > 0.06f)
                {
                    _grounded = false;
                }
                else
                {
                    transform.position = new Vector3(transform.position.x, expected, transform.position.z);
                    _vy = 0f;
                    return;
                }
            }

            _vy -= Gravity * dt;
            float nextY = transform.position.y + _vy * dt;
            if (_vy < 0f)
            {
                float top = ResolveSupportTop(transform.position.y - HalfH + 0.06f);
                if (nextY - HalfH <= top)
                {
                    transform.position = new Vector3(transform.position.x, top + HalfH, transform.position.z);
                    _vy = 0f;
                    _grounded = true;
                }
                else
                {
                    transform.position = new Vector3(transform.position.x, nextY, transform.position.z);
                }
            }
            else if (OverlapsWorld(transform.position.x, nextY))
            {
                _vy = 0f; // 顶头：不继续上升，也不嵌入实体格
            }
            else
            {
                transform.position = new Vector3(transform.position.x, nextY, transform.position.z);
            }
        }

        // 受击：无敌期内不掉血；返回实际是否掉血，供 HUD 显示。
        public bool TakeDamage(float damage)
        {
            if (CombatSystem.PlayerDefeated(Hp)) return false;
            bool invuln = _invulnTimer > 0f;
            float next = CombatSystem.PlayerTakeDamage(Hp, damage, invuln);
            if (Mathf.Approximately(next, Hp)) return false;
            Hp = next;
            _invulnTimer = InvulnerableTime;
            return true;
        }

        public void ResetForNewRun()
        {
            Hp = CombatSystem.PlayerMaxHp;
            _invulnTimer = 0f;
            _dodgeTimer = 0f;
            _lastLeftTapTime = -999f;
            _lastRightTapTime = -999f;
            FacingX = 1;
            FacingY = 0;
        }

        // 由 GameBootstrap 设置：当前身法提供的额外位移
        public float CurrentArtBonus { get; set; }

        // 双击检测：第一次记录时间，窗口内第二次触发闪避。
        private void RegisterDirectionTap(float dir)
        {
            float now = Time.time;
            float last = dir < 0f ? _lastLeftTapTime : _lastRightTapTime;
            if (IsDoubleTap(now, last, DoubleTapWindow))
            {
                TryDodge(dir, DodgeTrigger.Normal);
            }
            else if (dir < 0f) _lastLeftTapTime = now;
            else _lastRightTapTime = now;
        }

        // 统一执行位移：普通闪避 1 格；方向身法/空中身法叠加心法加成。
        private void TryDodge(float dir, DodgeTrigger trigger)
        {
            // 任何闪避都清掉双击历史，避免身法后紧接着误触普通闪避。
            _lastLeftTapTime = -999f;
            _lastRightTapTime = -999f;
            if (_dodgeTimer > 0f) return;

            float dist = ComputeDodgeDistance(DodgeDistance, CurrentArtBonus,
                trigger == DodgeTrigger.Direction, trigger == DodgeTrigger.Air);
            TryMoveHorizontal(dir * dist);
            _dodgeTimer = DodgeCooldown;

            LastDodgeDistance = dist;
            LastDodgeWasArt = trigger != DodgeTrigger.Normal;
            LastDodgeTrigger = trigger;
            DodgeEventId++;
        }

        // 纯函数：Shift 现在只触发身法，地面无方向时不再触发普通闪避。
        public static bool ShiftTriggersDodge(bool inAir, bool withDirection)
        {
            return inAir || withDirection;
        }

        // 纯函数：双击时间窗判定，供自测覆盖。
        public static bool IsDoubleTap(float now, float lastTapTime, float window)
        {
            return lastTapTime >= 0f && now - lastTapTime <= window;
        }

        // 纯函数：普通闪避只给基础距离；方向键身法或空中身法才叠加心法加成。供自测覆盖。
        public static float ComputeDodgeDistance(float baseDistance, float artBonus, bool withDirection)
        {
            return ComputeDodgeDistance(baseDistance, artBonus, withDirection, false);
        }

        public static float ComputeDodgeDistance(float baseDistance, float artBonus, bool withDirection, bool inAir)
        {
            bool withArt = withDirection || inAir;
            return withArt ? baseDistance + Mathf.Max(0f, artBonus) : baseDistance;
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
