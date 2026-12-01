using UnityEngine;

// 玩家基础动作：左右移动、跳跃、闪避。
// 身法由"方向键+闪避"或"跳跃+闪避"触发，位移距离由身法的心法加成决定。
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

        private float _vy;
        private bool _grounded = true;
        private float _dodgeTimer;
        private SpriteRenderer _sr;
        private Color _baseColor = new Color(0.9f, 0.9f, 0.95f);

        public int GridX => Mathf.RoundToInt(transform.position.x);
        public int GridY => Mathf.RoundToInt(transform.position.y);
        public bool IsGrounded => _grounded;
        public bool IsDodging => _dodgeTimer > 0f;

        // 位移事件：每次闪避自增，供 HUD 只在触发瞬间刷新，避免每帧刷屏
        public int DodgeEventId { get; private set; }
        public float LastDodgeDistance { get; private set; }
        public bool LastDodgeWasArt { get; private set; }
        public DodgeTrigger LastDodgeTrigger { get; private set; }

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sprite = CreateSquareSprite();
            _sr.color = _baseColor;
            _sr.sortingOrder = 10;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_dodgeTimer > 0f) _dodgeTimer -= dt;

            float horizontal = 0f;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) horizontal = -1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) horizontal = 1f;

            // 跳跃：只用上箭头（W 已占用为招式槽 2），落地才能跳
            if (Input.GetKeyDown(KeyCode.UpArrow) && _grounded)
            {
                _vy = JumpSpeed;
                _grounded = false;
            }

            // 闪避：地面无方向 = 普通闪避固定 1 格；
            // 方向键+Shift 或 跳跃中+Shift = 身法，叠加身法心法加成。
            // 关键区分：只有身法触发条件成立时 CurrentArtBonus 才生效。
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
            {
                if (_dodgeTimer <= 0f)
                {
                    bool withDirection = Mathf.Abs(horizontal) > 0.01f;
                    bool inAir = !_grounded;
                    float dir = withDirection ? horizontal : 1f;
                    float dist = ComputeDodgeDistance(DodgeDistance, CurrentArtBonus, withDirection, inAir);
                    transform.position += new Vector3(dir * dist, 0f, 0f);
                    _dodgeTimer = DodgeCooldown;

                    LastDodgeDistance = dist;
                    LastDodgeWasArt = withDirection || inAir;
                    LastDodgeTrigger = inAir ? DodgeTrigger.Air
                        : withDirection ? DodgeTrigger.Direction
                        : DodgeTrigger.Normal;
                    DodgeEventId++;
                }
            }

            // 水平移动
            transform.position += new Vector3(horizontal * MoveSpeed * dt, 0f, 0f);

            // 重力与落地（灰盒地面固定在 y=0）
            if (!_grounded)
            {
                _vy -= Gravity * dt;
                transform.position += new Vector3(0f, _vy * dt, 0f);
                if (transform.position.y <= 0f)
                {
                    transform.position = new Vector3(transform.position.x, 0f, transform.position.z);
                    _vy = 0f;
                    _grounded = true;
                }
            }

            // 闪避期间变色，方便观察
            if (_sr != null)
                _sr.color = IsDodging ? new Color(0.4f, 1f, 0.6f) : _baseColor;
        }

        // 由 GameBootstrap 设置：当前身法提供的额外位移
        public float CurrentArtBonus { get; set; }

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
