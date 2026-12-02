using UnityEngine;

// 敌人行为（灰盒）：朝玩家水平靠近，到范围后按冷却攻击，受击掉血，死亡留事件供结算。
// 不做寻路和跳台，横板地面即可；目标是验证战斗循环，不是做像样的 AI。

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

        private EnemyDef _def;
        private PlayerController _target;
        private float _attackTimer;
        private SpriteRenderer _sr;
        private Color _baseColor;
        private static Sprite _square;

        public void Init(string enemyId, PlayerController target)
        {
            EnemyId = enemyId;
            _def = GameDatabase.Enemies[enemyId];
            Hp = _def.MaxHp;
            MaxHp = _def.MaxHp;
            IsDead = false;
            _target = target;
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
                transform.position += new Vector3(step, 0f, 0f);
            }
            else if (_attackTimer <= 0f)
            {
                _target.TakeDamage(_def.AttackDamage);
                _attackTimer = _def.AttackCooldown;
                if (_sr != null) _sr.color = new Color(1f, 0.6f, 0.2f);
            }

            if (_sr != null && _attackTimer > _def.AttackCooldown - 0.12f)
                _sr.color = _baseColor;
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
