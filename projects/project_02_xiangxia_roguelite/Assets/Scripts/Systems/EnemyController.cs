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
        // 前方台阶高过这个格数就当墙，敌人不翻上去。
        public const float MaxStepUp = 0.1f;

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

        // 纯函数：一步能不能迈出去。blocked=前方是实体格，nextSupportTop=前方落脚面高度。
        // 台阶太高翻不上去、坑太深跳不下去——都当停步，避免敌人瞬移上墙或穿坑浮空。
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
                bool blocked = _terrain.OverlapsSolid(nextX, transform.position.y, half, half - 0.001f);
                float nextTop = _terrain.SupportTopAt(nextX, half, footY + 0.06f);
                if (ShouldStopAtStep(footY, nextTop, blocked)) return false;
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
