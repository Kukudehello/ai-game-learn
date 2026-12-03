using UnityEngine;

// 敌人行为（灰盒）：朝玩家水平靠近，到范围后按冷却攻击，受击掉血，死亡留事件供结算。
// 不做寻路和跳台，横板地面即可；目标是验证战斗循环，不是做像样的 AI。
// v0.29：跟随地形支撑面（脚下被挖空会下落）、实体格挡横移、遇台阶/深坑停步——
// 否则玩家挖坑后敌人会原地浮空，既穿帮又可能打不到导致卡关。

namespace Xiangxia.Greybox
{
    public class EnemyController : MonoBehaviour
    {
        public string EnemyId { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        public bool IsDead { get; private set; }
        public int DiedEventId { get; private set; }
        public int HitEventId { get; private set; }

        public float Gravity = 20f;
        // 前方落差超过这个格数就当坑，敌人不跳下去（灰盒不做跳台与寻路）。
        public const float MaxStepDown = 1.5f;
        // L1《通脉》：台阶允许跨 1 格。原来是 0.1（等于一格都不敢上），
        // 玩家随便挖一格坑就把敌人永久隔在另一边 → 永远清不了场 → 卡在关卡整局断掉。
        // 仍不做寻路与跳跃：2 格以上照旧当墙停住。
        public const float MaxStepUp = 1.0f;

        private EnemyDef _def;
        private PlayerController _target;
        private ParticleTerrain _terrain;
        private float _attackTimer;
        private float _vy;
        private bool _grounded = true;
        private SpriteRenderer _sr;
        private Color _baseColor;
        private static Sprite _square;

        private static float HalfSize { get { return GreyboxVisual.CharacterScale * 0.5f; } }

        public void Init(string enemyId, PlayerController target, ParticleTerrain terrain = null)
        {
            EnemyId = enemyId;
            _def = GameDatabase.Enemies[enemyId];
            Hp = _def.MaxHp;
            MaxHp = _def.MaxHp;
            IsDead = false;
            _target = target;
            _terrain = terrain;
            _attackTimer = _def.AttackCooldown;

            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            transform.localScale = Vector3.one * GreyboxVisual.CharacterScale;
            _sr.sprite = CreateSquareSprite();
            _baseColor = _def.GetColor();
            _sr.color = _baseColor;
            _sr.sortingOrder = 5;
        }

        void Update()
        {
            if (IsDead || _target == null) return;
            if (_attackTimer > 0f) _attackTimer -= Time.deltaTime;

            float dx = _target.transform.position.x - transform.position.x;
            float dist = Mathf.Abs(dx);

            if (dist > _def.AttackRange)
            {
                float step = Mathf.Sign(dx) * _def.MoveSpeed * Time.deltaTime;
                TryStepToward(step);
            }
            else if (_attackTimer <= 0f)
            {
                _target.TakeDamage(_def.AttackDamage);
                _attackTimer = _def.AttackCooldown;
                if (_sr != null) _sr.color = new Color(1f, 0.6f, 0.2f);
            }

            if (_sr != null && _attackTimer > _def.AttackCooldown - 0.12f)
                _sr.color = _baseColor;

            StepVertical(Time.deltaTime);
        }

        // 纯函数：一步能不能迈出去。blocked=抬到新落脚面之后本体仍压到实体（真撞墙），
        // nextSupportTop=前方落脚面高度。台阶太高翻不上去、坑太深跳不下去——都当停步。
        //
        // 注意 blocked 的判定高度必须跟着落脚面走：1 格台阶在「当前身高」上是压着的，
        // 但抬上去之后就不压了。若拿当前身高去判，1 格台阶永远被当成墙（L1 之前就是这样）。
        public static bool ShouldStopAtStep(float footY, float nextSupportTop, bool blocked)
        {
            if (blocked) return true;
            if (nextSupportTop > footY + MaxStepUp) return true;
            if (nextSupportTop < footY - MaxStepDown) return true;
            return false;
        }

        public bool TryStepToward(float step)
        {
            float half = HalfSize;
            float footY = transform.position.y - half;
            float nextX = transform.position.x + step;
            if (_terrain != null)
            {
                nextX = Mathf.Clamp(nextX, half, _terrain.Width - 1f - half);
                // 往前上方找落脚面：能看到的最高值就是「抬一格」后的地面。
                float nextTop = _terrain.SupportTopAt(nextX, half, footY + MaxStepUp + 0.06f);
                // 只有踩在地上时才允许上台阶：正在下落时若也判「抬上去」，
                // 敌人会像被吸上台阶一样瞬移。空中只允许平走，纵向交给重力。
                bool climbing = _grounded && nextTop > footY + 0.06f;
                // 抬上去之后再判会不会插进实体，才是真的撞墙。
                float probeY = climbing ? nextTop + half : transform.position.y;
                bool blocked = _terrain.OverlapsSolid(nextX, probeY, half, half - 0.001f);
                if (ShouldStopAtStep(footY, nextTop, blocked)) return false;

                if (climbing)
                {
                    // 上一格台阶：直接抬到新落脚面（灰盒不做跳跃动画）。
                    transform.position = new Vector3(nextX, nextTop + half, transform.position.z);
                    _vy = 0f;
                    _grounded = true;
                    return true;
                }
                // 平走或下台阶：只改 x，纵向交给 StepVertical 自然下落，不做瞬移下沉。
                transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
                return true;
            }
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            return true;
        }

        // 跟随支撑面：脚下被挖空就下落，站在实体顶上就贴住。公开给自测直接步进。
        public void StepVertical(float dt)
        {
            if (_terrain == null) return;
            float half = HalfSize;
            float supportTop = _terrain.SupportTopAt(transform.position.x, half,
                transform.position.y - half + 0.06f);

            if (_grounded)
            {
                float expected = supportTop + half;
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
            if (nextY - half <= supportTop)
            {
                transform.position = new Vector3(transform.position.x, supportTop + half, transform.position.z);
                _vy = 0f;
                _grounded = true;
            }
            else
            {
                transform.position = new Vector3(transform.position.x, nextY, transform.position.z);
            }
        }

        // 返回 true 表示这次命中致死。
        public bool TakeDamage(float damage)
        {
            if (IsDead) return false;
            Hp = CombatSystem.ApplyDamage(Hp, damage);
            HitEventId++;
            if (CombatSystem.IsDefeated(Hp))
            {
                Hp = 0f;
                IsDead = true;
                DiedEventId++;
                if (_sr != null) _sr.color = new Color(0.3f, 0.3f, 0.3f);
                return true;
            }
            return false;
        }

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
