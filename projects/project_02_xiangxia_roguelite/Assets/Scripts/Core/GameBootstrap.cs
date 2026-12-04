using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Xiangxia.Greybox;

// 灰盒入口 v0.12：程序化场景与 HUD，不依赖外部素材。
// v0.7：修复闪避/身法位移区分。
// v0.8：倍率模式切成默认；功法层数接进玩法循环（经验/升级/强化/死亡保留）。
// v0.9：功法成长独立一行；功法池扩到 5 本，保留/解锁可见。
// v0.10：切功法自动切对应武器；删掉重复的旧「功法层数」HUD 行。
// v0.11：补上策划书已确认的「跳跃+闪避」空中身法，并在 HUD 区分三种闪避触发。
// v0.12：普通闪避改为双击左/右方向键；Shift 只保留方向键身法与空中身法。
// v0.13：接入敌人与战斗循环：生成敌人、攻击命中、击杀给经验、血量归零自动死亡重开。
// v0.14：关卡分层村→族→渊→宗→天宫，清场后按 N 进下一层，敌人数量/经验随层变。
// v0.15：心法插拔系统——玩家把库存心法插进功法槽/身法槽，三类规则与互斥效果生效。
// v0.16：简化——身法不再插心法，位移改由载体固定加成提供；功法槽的互斥心法仍削弱身法。
// v0.17：功法槽心法对身法的跨系统影响改为双向——疾风正加成、重力负加成（含互斥乘算）。
// v0.19-1：调试键 F/G/H/Backspace 收进 F1 面板；HUD 删除「验证要点」段。

namespace Xiangxia.Greybox
{
    public class GameBootstrap : MonoBehaviour
    {
        private ParticleTerrain _particleTerrain;   // 粒子物理地形：唯一在用的地形
        private BackgroundProps.PropField _props;   // 背景物件：纯视觉不参与碰撞
        private float _gravityTimer;
        private MetaProgression _meta;
        private PlayerController _player;
        private readonly List<EnemyController> _enemies = new List<EnemyController>();
        private MindLoadout _loadout;
        private int _mindCursor;                    // 库存列表光标（心法只装功法槽）
        private readonly List<string> _carriedBooks = new List<string>();
        private readonly Dictionary<string, CultivationState> _cultivation = new Dictionary<string, CultivationState>();
        private int _bookIndex;
        private string _artId = "art_cloud";

        private string _weaponId = "sword";
        private string _moveId = "slashi";
        private int _deaths;
        private int _lastBroken;
        private float _lastDensity;   // L4：本击劲压，HUD【本击】块直接显示，不再从长句里找
        private float _lastDamage;
        private float _lastArea;
        private int _lastDamaged;   // 本次没打碎但积累伤害的格数
        private int _lastHardened;
        private int _lastDents;
        private string _lastResult = "";
        private string _lastCombat = "";          // 命中/击杀/剩余敌，独立一行
        private string _cultivationFeedback = ""; // 功法成长独立一行，不被攻击结果覆盖
        private string _runStatus = "";            // 清场/通关独立一行，不被攻击结果覆盖
        private string _propStateLine = "";        // 背景物件当前状态，独立于攻击瞬间事件行
        private int _seenDodgeEventId;
        private int _levelIndex = 0;           // 当前关卡索引，村=0
        private int _mapLevel = 1;             // 当前关卡等级（经验系数用）
        private const float ExpPerAttack = 20f; // 每次成功攻击给当前功法的基础经验
        private int _kills;
        private bool _cleared;                  // 本层是否已清场
        private bool _debugPanel;               // F1 调试面板：常态键位不暴露调试功能
        private bool _cameraFollow;             // F2：跟随相机（可选试验，默认关，不改默认取景）
        private float _fps;                     // 平滑帧率，只在 F1 面板显示
        private bool _victory;                  // 已通关天宫，等玩家按 N 开新一局
        private bool _choosing;                 // 重生/新开局的三选一阶段：只响应 1/2/3 选功法
        private readonly List<string> _offerChoices = new List<string>();
        private string _notice;                 // 结算块文字（死亡/通关），按时间自动消失
        private float _noticeUntil;

        private Text _hudText;
        private Text _debugText;                // 调试块单独一块文本，固定屏幕左下，不参与主 HUD 排版
        private string _lastInput = "";         // 最近一次按键（Input.inputString），只在调试面板显示
        private AttackTrail _attackTrail;
        private int _seed = 42;

        void Start()
        {
            Random.InitState(_seed);
            _meta = new MetaProgression();
            _loadout = new MindLoadout();
            InitDefaultLoadout();
            RefreshCarriedBooks(); // 只为 HUD 初始显示不空；真正携带哪本由三选一决定
            BuildCamera();
            BuildHud();
            var trailGo = new GameObject("AttackTrail");
            trailGo.transform.SetParent(transform, false);
            _attackTrail = trailGo.AddComponent<AttackTrail>();
            EnterChoicePhase(); // 开局即三选一：初始池 2 本，按 1/2/3 选一本开始
        }

        // 默认装配：功法槽插大力。身法不再插心法，位移由载体固定给。
        private void InitDefaultLoadout()
        {
            _loadout.Clear();
            _loadout.Equip("power", MindSlot.Book);
        }

        // 携带功法来自解锁池，最多 3 本（策划书 v0.4：同时最多带 3 本）
        private void RefreshCarriedBooks()
        {
            _carriedBooks.Clear();
            foreach (var id in _meta.Offer)
            {
                if (_carriedBooks.Count >= CultivationSystem.CarryLimit) break;
                _carriedBooks.Add(id);
            }
            if (_carriedBooks.Count == 0) _carriedBooks.Add("book_sword");
        }

        // 新局层数归零（策划书：死亡时当前局功法层数归零）
        private void ResetCultivation()
        {
            _cultivation.Clear();
            foreach (var id in _carriedBooks)
                _cultivation[id] = new CultivationState(id);
        }

        private void BuildCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            cam.orthographic = true;
            // v0.21：网格放大到 32×12。ortho 9 时地形占屏 66%，只剩 34% 给 HUD，
            // 一旦出现「战斗」「结果」两行就把字压到地形上；ortho 10 让地形落到下方 60%，
            // 天空留 40%，HUD 全高约 32% 才真正不压地形。代价是左右各留 1.8 格暗边。
            cam.orthographicSize = 10f;
            cam.transform.position = new Vector3(15.5f, 9.5f, -10f);
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        // 取景：默认固定视角；跟随相机是可选试验（F2，默认关），放大 6 格高并横向夹在世界内。
        private void ApplyCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (!_cameraFollow)
            {
                cam.orthographicSize = 10f;
                cam.transform.position = new Vector3(15.5f, 9.5f, -10f);
                return;
            }

            cam.orthographicSize = 6f;
            float halfW = cam.orthographicSize * cam.aspect;
            float minX = -0.5f + halfW;
            float maxX = 31.5f - halfW;
            float x = _player == null ? 15.5f : Mathf.Clamp(_player.transform.position.x, minX, maxX);
            cam.transform.position = new Vector3(x, 5.5f, -10f);
        }

        private void BuildHud()
        {
            var canvasGo = new GameObject("HUD Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            // 固定像素字号在 1080p 上刚好，但编辑器默认的小 Game 视图里最后几行会被裁掉
            // （调试块原本就在末尾，表现成「按了 F1 没有提示」）。改成跟随屏幕缩放。
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _hudText = CreateHudText(canvasGo.transform, "HUD Text", 16, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(-24f, 1000f));
            // 主 HUD 横向铺满，长句不折行（行数固定，方便判断有没有被裁）
            var hudRect = _hudText.rectTransform;
            hudRect.anchorMin = new Vector2(0f, 1f);
            hudRect.anchorMax = new Vector2(1f, 1f);

            // 调试块独立定位在左下角：主 HUD 行数会随阶段增减，把调试提示挂在末尾必然被挤出屏幕。
            _debugText = CreateHudText(canvasGo.transform, "HUD Debug", 14, TextAnchor.LowerLeft,
                new Vector2(0f, 0f), new Vector2(12f, 12f), new Vector2(1000f, 220f));
            _debugText.enabled = false;
        }

        private static Text CreateHudText(Transform parent, string name, int fontSize, TextAnchor anchor,
            Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (text.font == null)
                text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.lineSpacing = 1.25f;
            text.color = Color.white;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var rect = text.rectTransform;
            rect.anchorMin = pivot;
            rect.anchorMax = pivot;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = sizeDelta;
            return text;
        }

        private void StartRun(bool resetCultivation = true)
        {
            ClearEnemies();
            if (resetCultivation) ResetCultivation();
            // 击杀是「本局」计数，只在开新局/死亡重生时归零。
            // 进下一层走 StartRun(false)，不能顺手清零——否则 HUD 与通关结算里的
            // 「本局击杀」永远只有最后一层的数（L5 剧本自测跑出来是 6 而不是 23）。
            if (resetCultivation) _kills = 0;
            _cleared = false;
            _victory = false;
            _lastCombat = "";
            _runStatus = "本层进行中：击败全部敌人后可按 N 进下一层";
            if (_levelIndex >= LevelSystem.Count) _levelIndex = 0;
            _mapLevel = LevelSystem.Get(_levelIndex).Level;

            BuildWorld();

            if (_bookIndex >= _carriedBooks.Count) _bookIndex = 0;
            string bookId = _carriedBooks[_bookIndex];
            var book = GameDatabase.ArtBooks[bookId];
            // 新局/复活后按第一本携带功法配武器，避免出现"长柄诀 + 青锋剑"的别扭组合。
            string preferredWeapon = GameDatabase.PreferredWeaponIdForBook(bookId);
            if (!string.IsNullOrEmpty(preferredWeapon)) _weaponId = preferredWeapon;
            if (book.MoveIds.Count > 0) _moveId = book.MoveIds[0];
            ValidateMove();

            SpawnEnemies();
            _lastResult = $"新一局开始（{MapLevelLabel()}）。敌人 {_enemies.Count} 只。空格攻击，敌人会反击。";
            RefreshCultivationFeedback();
        }

        // 背景物件布局：树/房屋/墙，纯视觉。房屋带两堵联动墙，倒下时墙跟着轰飞。
        private void BuildProps()
        {
            if (_props != null)
            {
                foreach (var view in FindObjectsOfType<BackgroundPropView>())
                {
                    if (Application.isPlaying) Destroy(view.gameObject);
                    else DestroyImmediate(view.gameObject); // 编辑器截图：Destroy 延迟会留下旧物件，造成假象
                }
                var oldHost = transform.Find("BackgroundProps");
                if (oldHost != null)
                {
                    if (Application.isPlaying) Destroy(oldHost.gameObject);
                    else DestroyImmediate(oldHost.gameObject);
                }
            }
            _props = new BackgroundProps.PropField();
            float y = ParticleTerrain.StandingY;
            _props.Add(new BackgroundProps.PropDef("tree_1", PropKind.Tree, 8f, y, 6f));
            _props.Add(new BackgroundProps.PropDef("tree_2", PropKind.Tree, 24f, y, 6f));
            _props.Add(new BackgroundProps.PropDef("house_1", PropKind.House, 16f, y, 10f));
            _props.Add(new BackgroundProps.PropDef("wall_1", PropKind.Wall, 17f, y, 4f, "house_1"));
            _props.Add(new BackgroundProps.PropDef("wall_2", PropKind.Wall, 18f, y, 4f, "house_1"));

            var host = new GameObject("BackgroundProps");
            host.transform.SetParent(transform, false);
            foreach (var def in _props.Defs)
            {
                var go = new GameObject(def.Id);
                go.transform.SetParent(host.transform, false);
                var view = go.AddComponent<BackgroundPropView>();
                view.Build(def, _props.Get(def.Id));
            }
        }

        // 重建地形与玩家（不放敌人）。开局与三选一阶段共用，选择阶段画面不空但无敌人。
        private void BuildWorld()
        {
            // Destroy 要等到本帧末尾才真正销毁。批处理截图里时间不推进、永远没有「帧末尾」，
            // 旧地形会一直活着叠在新地形上（同为 sortingOrder 0），把破坏痕迹全盖住——
            // 表现就是「破坏都算了，但截图看不到洞和碎屑」。非播放模式必须用 DestroyImmediate。
            KillImmediate(_particleTerrain == null ? null : _particleTerrain.gameObject);
            KillImmediate(_player == null ? null : _player.gameObject);
            foreach (var view in FindObjectsOfType<BackgroundPropView>()) KillImmediate(view.gameObject);

            var terrainGo = new GameObject("ParticleTerrain");
            terrainGo.transform.SetParent(transform, false);
            _particleTerrain = terrainGo.AddComponent<ParticleTerrain>();
            _particleTerrain.Generate(32, 12);
            _gravityTimer = 0f;

            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(transform, false);
            playerGo.transform.position = new Vector3(3f, ParticleTerrain.StandingY, -1f);
            _player = playerGo.AddComponent<PlayerController>();
            _player.GroundY = ParticleTerrain.StandingY;
            _seenDodgeEventId = _player.DodgeEventId;
            ApplyArtBonus();
            BuildProps();
            _player.BindWorld(_particleTerrain, _props);
        }

        // 三选一阶段（重生/新开局）：从解锁池抽最多 3 本，按 1/2/3 选一本替换全部携带。
        // 池不足 3 本给现有数量、不硬补重复；池只剩 1 本时没有决策可做，直接开局（策划书 4.3）。
        private void EnterChoicePhase()
        {
            ClearEnemies();
            BuildWorld();

            _offerChoices.Clear();
            _offerChoices.AddRange(_meta.Offer);

            if (_offerChoices.Count <= 1)
            {
                _carriedBooks.Clear();
                _carriedBooks.Add(_offerChoices.Count == 1 ? _offerChoices[0] : "book_sword");
                _choosing = false;
                StartRun();
                return;
            }

            _choosing = true;
            // 候选必须带编号：原来只印「青锋剑诀 / 长柄通诀」，玩家无法判断「2」对应哪本，
            // 选完也看不出拿到的是不是自己按的那本（D03 验收时被读成「按 1 和按 2 都一样」）。
            var labels = new List<string>();
            for (int i = 0; i < _offerChoices.Count; i++)
                labels.Add($"{i + 1}) {GameDatabase.ArtBooks[_offerChoices[i]].Name}");
            _runStatus = "选择功法开始新局：" + string.Join("   ", labels);
            _lastResult = $"按 1–{_offerChoices.Count} 选一本功法，选完才开始新局。";
        }

        // 选择阶段的按键入口：越界给出「只有几本」的明确提示，而不是静默无反应。
        private void TryConfirmOffer(int index)
        {
            if (!_choosing) return;
            if (index < 0 || index >= _offerChoices.Count)
            {
                _lastResult = $"只提供 {_offerChoices.Count} 本功法，请按 1–{_offerChoices.Count}";
                return;
            }
            ConfirmOffer(index);
        }

        private void ConfirmOffer(int index)
        {
            if (!_choosing) return;
            if (index < 0 || index >= _offerChoices.Count) return; // 越界忽略，不开局

            string bookId = _offerChoices[index];
            _carriedBooks.Clear();
            _carriedBooks.Add(bookId); // 决策 1：替换全部，只带选中一本
            _bookIndex = 0;
            _choosing = false;
            StartRun();
            _lastResult = $"已选 {index + 1}) {GameDatabase.ArtBooks[bookId].Name}，新一局开始（{MapLevelLabel()}）。敌人 {_enemies.Count} 只。";
        }

        private void ClearEnemies()
        {
            foreach (var e in _enemies)
                if (e != null) KillImmediate(e.gameObject);
            _enemies.Clear();
        }

        // 批处理截图专用：时间不推进就不会有「帧末尾」，Destroy 的延迟销毁永远不生效，
        // 被销毁的物体仍然参与渲染，画面与逻辑对不上。非播放模式一律立即销毁。
        private static void KillImmediate(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private void SpawnEnemies()
        {
            string enemyId = CombatSystem.PickEnemyId(_mapLevel);
            int count = LevelSystem.EnemyCountFor(_levelIndex);
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"Enemy_{i}");
                go.transform.SetParent(transform, false);
                float spawnX = 10f + i * 4f;
                float standY = _particleTerrain == null ? 0f : _particleTerrain.StandingYAt(Mathf.RoundToInt(spawnX));
                go.transform.position = new Vector3(spawnX, standY, -1f);
                var enemy = go.AddComponent<EnemyController>();
                enemy.Init(enemyId, _player, _particleTerrain);
                _enemies.Add(enemy);
            }
        }

        private string MapLevelLabel()
        {
            var def = LevelSystem.Get(_levelIndex);
            return def == null ? "未知" : $"{def.Name} ({def.Level}级)";
        }

        // 身法位移 = (载体固定加成 + 功法槽心法正/负影响) × 互斥削弱（身法自身不插心法）。
        private void ApplyArtBonus()
        {
            var art = GameDatabase.MovementArts[_artId];
            _player.CurrentArtBonus = _loadout.ArtDistanceBonus(art.FixedDistanceBonus);
        }

        private static List<string> MindOrder()
        {
            var ids = new List<string>(GameDatabase.Minds.Keys);
            ids.Sort();
            return ids;
        }

        private void CycleMindCursor()
        {
            var ids = MindOrder();
            if (ids.Count == 0) return;
            _mindCursor = (_mindCursor + 1) % ids.Count;
            var m = GameDatabase.Minds[ids[_mindCursor]];
            _lastResult = $"库存光标：{m.Name}（{m.Type}）持有{_loadout.Owned(m.Id)}份/可用{_loadout.Available(m.Id)}";
        }

        private void EquipCursorMind()
        {
            var ids = MindOrder();
            if (ids.Count == 0) return;
            string id = ids[_mindCursor % ids.Count];
            var m = GameDatabase.Minds[id];
            bool ok = _loadout.Equip(id, MindSlot.Book);
            if (!ok)
            {
                _lastResult = $"装不上 {m.Name}：只能装功法槽/份数不足/槽已满";
                return;
            }
            ApplyArtBonus();
            RefreshCultivationFeedback();
            string hint = _loadout.ArtInfluenceHint();
            _lastResult = $"已装 {m.Name} 到功法槽" + (string.IsNullOrEmpty(hint) ? "" : " | 身法: " + hint);
        }

        private void UnequipCursorMind()
        {
            var ids = MindOrder();
            if (ids.Count == 0) return;
            string id = ids[_mindCursor % ids.Count];
            bool ok = _loadout.Unequip(id, MindSlot.Book);
            ApplyArtBonus();
            RefreshCultivationFeedback();
            _lastResult = ok ? $"已卸 {GameDatabase.Minds[id].Name}" : "该心法不在此槽";
        }

        void Update()
        {
            // 粒子重力步进：32×12 网格，0.12s 一帧足够看清碎屑下落，不会每帧刷纹理。
            _gravityTimer -= Time.deltaTime;
            if (_particleTerrain != null && _gravityTimer <= 0f)
            {
                _particleTerrain.StepGravity();
                // 碎屑老化：同一拍推进，寿命到了就地消失（Q12）。放在重力之后，
                // 保证刚落下的碎屑在本拍还能被画出来，不会「生下来就没了」。
                _particleTerrain.StepDebrisLife();
                _gravityTimer = 0.12f;
                // 脚下方块被破坏后支撑面下降：站着时把地面高度同步给玩家，触发自然下落。
                // 空中/闪避中不改，避免把跳跃中的角色硬拽下去。
                if (_player != null && !_player.IsDodging)
                    _player.RefreshGroundSupport();
            }

            if (_props != null) _props.Step(Time.deltaTime);
            RefreshPropStateLine();

            // 只给调试面板用：验收时能一眼分清「键没收到」和「收到了但被规则挡掉」。
            if (Input.inputString.Length > 0) _lastInput = Input.inputString;

            if (_notice != null && Time.time >= _noticeUntil) _notice = null;

            // 三选一阶段：只响应 1/2/3 选功法，其余输入与战斗逻辑全部冻结（决策 3：本局中途不换）。
            if (_choosing)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) TryConfirmOffer(0);
                if (Input.GetKeyDown(KeyCode.Alpha2)) TryConfirmOffer(1);
                if (Input.GetKeyDown(KeyCode.Alpha3)) TryConfirmOffer(2);
                UpdateHud();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectWeapon("sword");
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectWeapon("staff");
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectWeapon("club");
            if (Input.GetKeyDown(KeyCode.Alpha4)) SelectWeapon("fist");

            if (Input.GetKeyDown(KeyCode.Q)) SelectMoveSlot(0);
            if (Input.GetKeyDown(KeyCode.W)) SelectMoveSlot(1);
            if (Input.GetKeyDown(KeyCode.E)) SelectMoveSlot(2);
            if (Input.GetKeyDown(KeyCode.R)) SelectMoveSlot(3);

            if (Input.GetKeyDown(KeyCode.Tab)) SwitchBook();
            if (Input.GetKeyDown(KeyCode.N)) AdvanceLevel();

            // 心法插拔（简化）：X 切库存光标，C 装进功法槽，V 卸。身法不再插心法。
            if (Input.GetKeyDown(KeyCode.X)) CycleMindCursor();
            if (Input.GetKeyDown(KeyCode.C)) EquipCursorMind();
            if (Input.GetKeyDown(KeyCode.V)) UnequipCursorMind();

            // 调试功能统一收进 F1 面板：常态键位只保留玩家操作，验收走原生链路。
            if (Input.GetKeyDown(KeyCode.F1)) _debugPanel = !_debugPanel;
            if (_debugPanel)
            {
                if (Input.GetKeyDown(KeyCode.F)) DebugAddExp();
                if (Input.GetKeyDown(KeyCode.G)) DebugFillToPreserve();
                if (Input.GetKeyDown(KeyCode.H)) DebugUnlockNext();
                if (Input.GetKeyDown(KeyCode.F2))
                {
                    _cameraFollow = !_cameraFollow;
                    ApplyCamera();
                    _lastResult = $"[调试] 跟随相机 {(_cameraFollow ? "开（ortho 6，横向夹在世界内）" : "关（ortho 9 固定）")}";
                }
                if (Input.GetKeyDown(KeyCode.Backspace)) DieAndRespawn(true);
            }

            // FPS 用指数平滑，避免单帧尖刺；只在 F1 面板里显示，不当性能结论用。
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f)
            {
                float inst = 1f / dt;
                _fps = _fps <= 0f ? inst : Mathf.Lerp(_fps, inst, 0.1f);
            }
            if (_cameraFollow) ApplyCamera();

            if (Input.GetKeyDown(KeyCode.Space)) Attack();

            // 清场提示：本层敌人全灭且还没提示过时，提示按 N 进下一层
            if (!_cleared && _kills > 0 && AliveEnemies() == 0)
            {
                _cleared = true;
                var next = LevelSystem.Next(_levelIndex);
                if (next == null)
                {
                    TriggerVictory();
                }
                else
                {
                    _runStatus = $"本层已清场！按 N 进入下一层：{next.Name} ({next.Level}级)。";
                    _lastResult = _runStatus;
                }
            }

            // 玩家血量归零自动死亡重开；Backspace 仍可手动触发，方便验证保留流程
            if (_player != null && CombatSystem.PlayerDefeated(_player.Hp))
            {
                DieAndRespawn(false);
                return;
            }

            // 只在闪避发生的那一帧更新结果，避免每帧刷屏
            if (_player != null && _player.DodgeEventId != _seenDodgeEventId)
            {
                _seenDodgeEventId = _player.DodgeEventId;
                string detail = $"位移 {_player.LastDodgeDistance:F1} 格 = 基础 {_player.DodgeDistance:F1} + 心法 {_player.CurrentArtBonus:F1}";
                switch (_player.LastDodgeTrigger)
                {
                    case DodgeTrigger.Air:
                        _lastResult = $"身法触发（跳跃+Shift）：{detail}";
                        break;
                    case DodgeTrigger.Direction:
                        _lastResult = $"身法触发（方向键+Shift）：{detail}";
                        break;
                    default:
                        _lastResult = $"普通闪避（双击←/→）：位移 {_player.LastDodgeDistance:F1} 格；方向键+Shift 或 跳跃中+Shift 可触发身法";
                        break;
                }
            }

            UpdateHud();
        }

        private CultivationState CurrentCultivation()
        {
            if (_carriedBooks.Count == 0 || _bookIndex < 0 || _bookIndex >= _carriedBooks.Count) return null;
            string id = _carriedBooks[_bookIndex];
            return _cultivation.TryGetValue(id, out var s) ? s : null;
        }

        // 武器是独立装备，但只有和当前功法同类别才能放出招式（Attack 里有硬校验）。
        // 所以切武器也必须按类别拦：不拦的话会出现「HUD 武器名变了、一按空格就类别不匹配」，
        // 表现上 1/2 像没反应、3/4 像没书，三种情况混在一起没法验收。
        private void SelectWeapon(string id)
        {
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];
            var weapon = GameDatabase.Weapons[id];
            if (book.Category != weapon.Category)
            {
                _lastResult = $"无法切换：{weapon.Name} 是{CategoryLabel(weapon.Category)}类，当前功法《{book.Name}》是{CategoryLabel(book.Category)}类";
                return;
            }
            _weaponId = id;
            ValidateMove();
            _lastResult = "切换武器：" + GameDatabase.Weapons[id].Name;
        }

        private static string CategoryLabel(WeaponCategory cat)
        {
            switch (cat)
            {
                case WeaponCategory.Sword: return "剑";
                case WeaponCategory.Staff: return "棍棒";
                default: return "拳";
            }
        }

        private void SwitchBook()
        {
            if (_carriedBooks.Count == 0)
            {
                _lastResult = "没有携带功法";
                return;
            }
            // 一局只带一本（ConfirmOffer 会替换全部），所以 Tab 在新局里天然没有对象。
            // 静默无反应会被读成「Tab 坏了」，这里明说原因。
            if (_carriedBooks.Count == 1)
            {
                _lastResult = "只带 1 本功法，暂无可切换（多本需死亡保留后携带）";
                return;
            }
            _bookIndex = (_bookIndex + 1) % _carriedBooks.Count;
            string bookId = _carriedBooks[_bookIndex];
            var book = GameDatabase.ArtBooks[bookId];
            if (book.MoveIds.Count > 0) _moveId = book.MoveIds[0];

            // 切功法自动切到类别匹配的武器；拳诀暂无对应武器，保留当前武器并用泛用招式。
            string preferredWeapon = GameDatabase.PreferredWeaponIdForBook(bookId);
            string weaponNote;
            if (string.IsNullOrEmpty(preferredWeapon))
            {
                weaponNote = "灰盒暂无对应武器，保留当前武器";
            }
            else
            {
                _weaponId = preferredWeapon;
                weaponNote = "自动切武器：" + GameDatabase.Weapons[preferredWeapon].Name;
            }

            var move = GameDatabase.Moves[_moveId];
            bool fits = move.Fits(GameDatabase.Weapons[_weaponId].Category);
            ValidateMove();
            string fitNote = fits ? "" : " | 注意：当前武器类别不匹配";
            _lastResult = $"切换功法秘籍：{book.Name} | {weaponNote}{fitNote}";
            RefreshCultivationFeedback();
        }

        private void SelectMoveSlot(int index)
        {
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];
            if (index < 0 || index >= book.MoveIds.Count)
            {
                _lastResult = "该槽位为空";
                return;
            }
            _moveId = book.MoveIds[index];
            ValidateMove();
            _lastResult = "选择槽位 " + (index + 1) + "：" + GameDatabase.Moves[_moveId].Name;
        }

        private void ValidateMove()
        {
            var move = GameDatabase.Moves[_moveId];
            var weapon = GameDatabase.Weapons[_weaponId];
            if (!move.Fits(weapon.Category))
                _lastResult = "类别不匹配：" + move.Name + " 不能配 " + weapon.Name;
        }

        // 方块攻击轨迹：纯反馈，按朝向铺格；格数与招式覆盖一致，不参与任何判定。
        // 起点与破坏落点对齐（ParticleTerrain.TrailOrigin）：水平攻击的轨迹方块与真正被破坏的
        // 格子一一重合，不再浮在身体中线、比地面高半格，避免「轨迹在上、破坏在下一行」的误读。
        private void SpawnAttackTrail(int cx, int cy)
        {
            if (_attackTrail == null || _player == null) return;
            int fx = _player.FacingX;
            int fy = _player.FacingY;
            var origin = ParticleTerrain.TrailOrigin(_player.transform.position.x,
                _player.transform.position.y, fx, fy, new Vector2Int(cx, cy));
            int count = DamageDensity.ReachCells(GameDatabase.Moves[_moveId].CoverCells);
            _attackTrail.Show(origin.x, origin.y, fx, fy, count, GreyboxVisual.CharacterScale * 0.8f);
        }

        private void Attack()
        {
            var weapon = GameDatabase.Weapons[_weaponId];
            var move = GameDatabase.Moves[_moveId];
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];

            if (!move.Fits(weapon.Category))
            {
                _lastResult = "释放失败：类别不匹配";
                return;
            }

            // 心法来自功法槽；身法已不插心法，conflictPenalty 恒为 1（保留接口避免大改）。
            var minds = _loadout.BookMinds();
            float conflictPenalty = 1f;

            // 倍率模式（v0.8 起为默认）：武器给基础，招式/心法/功法层数只给倍率
            var state = CurrentCultivation();

            // 攻击给当前功法加经验并自动升级（先结算成长，再用新层数算本次伤害，避免显示旧倍率）
            string levelInfo = "";
            if (state != null)
            {
                int before = state.Level;
                CultivationSystem.GainExp(state, ExpPerAttack, _mapLevel);
                int ups = CultivationSystem.TryLevelUp(state, book.Tier);
                if (ups > 0)
                {
                    string strong = CultivationSystem.HasStrengthen(state.Level) ? "【强化节点】" : "";
                    levelInfo = $" | 修炼 {before}→{state.Level} 层{strong}";
                }
            }

            float levelMult = state != null ? CultivationSystem.TotalMultiplier(state.Level) : 1f;
            var density = DamageDensity.Evaluate(weapon, move, minds.ToArray(), conflictPenalty, levelMult);

            int groundY = _particleTerrain == null ? 0 : ParticleTerrain.GroundY;
            var impactCell = ParticleTerrain.ImpactCell(_player.GridX, _player.GridY,
                _player.FacingX, _player.FacingY, groundY);
            int cx = impactCell.x;
            int cy = impactCell.y;
            SpawnAttackTrail(cx, cy);
            int reachCells = DamageDensity.ReachCells(density.Area);
            // 所有朝向都结算地形。水平攻击的落点在前方一格、形状只向前延伸，
            // 所以不会削到玩家自己脚下；威力沿路径逐格消耗，打不穿第一格就停在那里。
            int terrainCells = reachCells;
            var particleResult = _particleTerrain != null
                ? _particleTerrain.ApplyImpact(cx, cy, density.Density, move.Shape, terrainCells,
                    _player.FacingX, _player.FacingY)
                : new ParticleSandbox.ImpactResult();
            _lastBroken = particleResult.Broken;
            _lastDensity = density.Density;
            _lastDamage = density.EffectiveDamage;
            _lastArea = density.Area;
            _lastDamaged = particleResult.Damaged;
            _lastHardened = particleResult.Hardened;
            _lastDents = particleResult.Dents;
            bool soilBreak = density.Density >= ParticleSandbox.Particle.Soil().Toughness;
            bool metalBreak = density.Density >= ParticleSandbox.Particle.Metal().Toughness;

            // 背景物件：按角色位置与招式覆盖_radius 判定波及，纯视觉反馈。
            string propInfo = "";
            if (_props != null)
            {
                var propEvents = _props.ApplyImpact(_player.transform.position.x,
                    _player.transform.position.y, density.Density, reachCells);
                if (propEvents.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var ev in propEvents) names.Add(ev.Id + ":" + ev.State);
                    propInfo = " | 背景 " + string.Join(", ", names);
                }
            }

            // 命中判定从玩家实际位置起算（敌人会贴近到 1 格内），reach 用招式面积。
            // 地形破坏仍用前方格 cx，两者分开，避免贴脸敌人漏判。
            float ax = _player.transform.position.x;
            float ay = _player.transform.position.y;
            int enemyHits = 0;
            int enemyKills = 0;
            float killExp = 0f;
            foreach (var enemy in _enemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                if (!CombatSystem.InAttackRange8(ax, ay, enemy.transform.position.x, enemy.transform.position.y,
                        move.Shape, reachCells, _player.FacingX, _player.FacingY)) continue;
                enemyHits++;
                bool killed = enemy.TakeDamage(density.EffectiveDamage);
                if (killed)
                {
                    enemyKills++;
                    _kills++;
                    killExp += CombatSystem.KillExp(GameDatabase.Enemies[enemy.EnemyId], _mapLevel);
                }
            }
            if (killExp > 0f && state != null)
            {
                CultivationSystem.GainExp(state, killExp, _mapLevel);
                int ups = CultivationSystem.TryLevelUp(state, book.Tier);
                if (ups > 0)
                    levelInfo += $" | 击杀升级 {state.Level} 层";
            }

            // 信息分层：破坏/伤害留在结果行，命中与击杀单独一行，避免一行塞满看不过来。
            _lastResult = $"{weapon.Name} + {move.Name}({ShapeLabel.Of(move.Shape)}) | 伤害 {density.EffectiveDamage:F1} / 面积 {density.Area:F0} = 劲压 {density.Density:F1} | 破土 {soilBreak} / 破金铁 {metalBreak} | 碎块 {_lastBroken} 积累 {_lastDamaged} 硬化 {_lastHardened} 凹陷 {_lastDents}{propInfo}{levelInfo}";
            _lastCombat = enemyHits > 0
                ? $"命中 {enemyHits} 敌 杀 {enemyKills} 得经验 {killExp:F0} | 剩余敌 {AliveEnemies()}"
                : $"未命中敌人 | 剩余敌 {AliveEnemies()}";
            RefreshCultivationFeedback();
        }

        private int AliveEnemies()
        {
            int n = 0;
            foreach (var e in _enemies) if (e != null && !e.IsDead) n++;
            return n;
        }

        // 清场后按 N 进下一层：保留本局功法层数（roguelite 局内成长），只换关卡和敌人。
        private void AdvanceLevel()
        {
            // 通关后 N 键改为开新一局，给原生出口，不再要求玩家用调试用的手动死亡。
            if (_victory)
            {
                RestartAfterVictory();
                return;
            }

            var next = LevelSystem.Next(_levelIndex);
            if (next == null)
            {
                _lastResult = "已是天宫顶层，没有下一层。清场后按 N 开新一局。";
                return;
            }
            if (AliveEnemies() > 0)
            {
                _lastResult = $"本层还剩 {AliveEnemies()} 只敌人，清场后才能进下一层。";
                return;
            }

            _levelIndex++;
            _mapLevel = next.Level;
            StartRun(false); // 进层保留本局功法层数，死亡重开才归零
            _lastResult = $"进入 {MapLevelLabel()}：敌人 {_enemies.Count} 只，经验系数×{CultivationSystem.MapExpCoefficient(_mapLevel):F1}。功法层数保留。";
        }

        // 通关天宫：结算保留/解锁，提示按 N 开新一局（原生出口，不依赖调试键）。
        private void TriggerVictory()
        {
            _victory = true;
            int kills = _kills;
            var preserved = CultivationSystem.SettleDeath(_cultivation.Values);
            int unlockedBefore = _meta.Unlocked.Count;
            var newly = new List<string>();
            foreach (var id in preserved)
            {
                if (!_meta.IsUnlocked(id))
                {
                    newly.Add(id);
                    _meta.Unlock(id);
                }
            }
            _meta.RollOffer();

            string preservedNames = preserved.Count > 0
                ? string.Join("、", preserved.ConvertAll(id => GameDatabase.ArtBooks[id].Name))
                : "无";
            string newNames = newly.Count > 0
                ? string.Join("、", newly.ConvertAll(id => GameDatabase.ArtBooks[id].Name))
                : "无";

            _runStatus = $"★ 通关天宫！本局击杀 {kills}。按 N 开始新一局。";
            _lastResult = _runStatus;
            ShowNotice($"通关结算：击杀 {kills} | 保留 {preservedNames} | 新解锁 {newNames} | 解锁池 {unlockedBefore}→{_meta.Unlocked.Count} 本", 8f);
        }

        private void RestartAfterVictory()
        {
            int kills = _kills;
            _victory = false;
            _levelIndex = 0;
            _bookIndex = 0;
            _kills = 0;
            EnterChoicePhase();
            _lastResult = $"上一局通关（击杀 {kills}），选择功法开始新局。";
        }

        private void ShowNotice(string text, float seconds)
        {
            _notice = text;
            _noticeUntil = Time.time + seconds;
        }

        // manual=true 表示玩家主动按 Backspace；否则是血量归零自动触发。
        private void DieAndRespawn(bool manual)
        {
            _deaths++;
            var preserved = CultivationSystem.SettleDeath(_cultivation.Values);

            // 记录保留前的解锁池，才能显示"新解锁了哪本"
            int unlockedBefore = _meta.Unlocked.Count;
            var newlyUnlocked = new List<string>();
            foreach (var id in preserved)
            {
                if (!_meta.IsUnlocked(id))
                {
                    newlyUnlocked.Add(id);
                    _meta.Unlock(id);
                }
            }
            string preservedNames = preserved.Count > 0
                ? string.Join(", ", preserved.ConvertAll(id => GameDatabase.ArtBooks[id].Name))
                : "无";
            string newNames = newlyUnlocked.Count > 0
                ? string.Join(", ", newlyUnlocked.ConvertAll(id => GameDatabase.ArtBooks[id].Name))
                : "无（保留的功法此前已解锁）";

            Random.InitState(_seed + _deaths);
            _meta.RollOffer();
            _levelIndex = 0; // 死亡重开回村，从第一层重新爬
            string cause = manual ? "手动死亡" : "血量归零死亡";
            EnterChoicePhase();
            _lastCombat = "";
            // 死亡结算单独成块：结果行只提示去选功法，结算块停留 6 秒后自动消失。
            _lastResult = $"{cause}（第 {_deaths} 次），选择功法开始新局。";
            ShowNotice($"{cause} | 达6层保留: {preservedNames} | 新解锁: {newNames} | 解锁池 {unlockedBefore}→{_meta.Unlocked.Count} 本", 6f);
        }

        // 灰盒调试键：给当前功法注入经验，快速验证升级链路
        private void DebugAddExp()
        {
            var state = CurrentCultivation();
            if (state == null) return;
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];
            int before = state.Level;
            CultivationSystem.GainExp(state, 500f, _mapLevel);
            int ups = CultivationSystem.TryLevelUp(state, book.Tier);
            RefreshCultivationFeedback();
            _lastResult = $"[调试] {book.Name} 注入 500 经验：{before}→{state.Level} 层（升 {ups} 级）倍率×{CultivationSystem.TotalMultiplier(state.Level):F2}";
        }

        // 灰盒调试键：直接把当前功法设为保留线 6 层，验证死亡保留
        private void DebugFillToPreserve()
        {
            var state = CurrentCultivation();
            if (state == null) return;
            state.Level = CultivationSystem.PreserveLevel;
            state.Exp = 0f;
            RefreshCultivationFeedback();
            _lastResult = $"[调试] {GameDatabase.ArtBooks[_carriedBooks[_bookIndex]].Name} 设为 6 层，按 Backspace 死亡可验证保留";
        }

        // 灰盒调试键：解锁下一本未解锁功法，补足池子让"保留→新解锁"可见
        private void DebugUnlockNext()
        {
            foreach (var kv in GameDatabase.ArtBooks)
            {
                if (_meta.IsUnlocked(kv.Key)) continue;
                _meta.Unlock(kv.Key);
                _lastResult = $"[调试] 解锁新功法 {kv.Value.Name}，已进解锁池，下次死亡重生可能抽到";
                return;
            }
            _lastResult = "[调试] 所有功法都已解锁";
        }

        // 功法成长独立成一行：每次攻击都刷新，明确显示经验增量、下一层所需、强化节点
        private void RefreshCultivationFeedback()
        {
            var state = CurrentCultivation();
            if (state == null)
            {
                _cultivationFeedback = "功法成长: -";
                return;
            }
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];
            float need = CultivationSystem.ExpToNext(book.Tier, state.Level);
            string needText = state.Level >= CultivationSystem.MaxLevel
                ? "已满级"
                : $"下一层需 {need:F0}，当前 {state.Exp:F0}";
            string nodeText = CultivationSystem.HasStrengthen(state.Level) ? " ★当前处强化节点" : "";
            string preserveText = state.Level >= CultivationSystem.PreserveLevel ? " ★死亡可保留" : "";
            _cultivationFeedback = $"功法成长: {book.Name} {state.Level}/{CultivationSystem.MaxLevel} 层 | {needText} | 倍率×{CultivationSystem.TotalMultiplier(state.Level):F2}{nodeText}{preserveText}";
        }

        // 当前物件状态独立于攻击瞬间事件行；截图工具只调 UpdateHud，也走这里刷一次。
        private void RefreshPropStateLine()
        {
            if (_props == null) { _propStateLine = ""; return; }
            var propStates = new List<string>();
            foreach (var def in _props.Defs)
            {
                var rt = _props.Get(def.Id);
                if (rt != null && rt.State != PropState.Intact) propStates.Add(def.Id + ":" + rt.State);
            }
            _propStateLine = propStates.Count > 0 ? "背景状态 " + string.Join(", ", propStates) : "";
        }

        private void UpdateHud()
        {
            RefreshPropStateLine();
            if (_hudText == null) return;
            _hudText.text = BuildHudText();
            if (_debugText != null)
            {
                _debugText.enabled = _debugPanel;
                if (_debugPanel) _debugText.text = BuildDebugText();
            }
        }

        // 调试块：固定左下角，不占主 HUD 的行。带「上次按键」——验收时按键没反应，
        // 先看这一行能立刻分清「键没收到」还是「收到了但被规则挡掉」。
        private string BuildDebugText()
        {
            string pos = _player == null ? "-" : $"{_player.GridX},{_player.GridY}";
            string grid = _particleTerrain != null
                ? _particleTerrain.Width + "×" + _particleTerrain.Height
                : "-";
            string key = string.IsNullOrEmpty(_lastInput) ? "-" : _lastInput.Replace("\b", "<BS>");
            return
                "【调试 F1】\n" +
                $"位置 ({pos}) | 死亡 {_deaths} | 解锁池 {_meta.Unlocked.Count} 本 | 上次按键 {key}\n" +
                $"网格 {grid} | FPS {_fps:F0}（编辑器帧率，非打包性能） | 跟随相机 {(_cameraFollow ? "开" : "关")}\n" +
                "F 注入500经验 | G 设6层 | H 解锁下一本 | F2 跟随相机 | Backspace 手动死亡";
        }

        // L4《明牌》：HUD 固定三块——【状态】看清当前盘面、【本击】看清这一下打出了什么、
        // 【操作】只印当前阶段能按的键。原来是一整块长文本 + 战斗键位常驻，
        // 选择阶段也会印「1/2/3 切剑棍棒」，与「1/2/3 选功法」直接冲突（Q10）。
        private string BuildHudText()
        {
            var weapon = GameDatabase.Weapons[_weaponId];
            var move = GameDatabase.Moves[_moveId];
            var book = GameDatabase.ArtBooks[_carriedBooks[_bookIndex]];
            string bookMinds = string.Join(", ", _loadout.BookMinds().ConvertAll(m => m.Name));
            string cursorId = MindOrder()[_mindCursor % MindOrder().Count];
            var cursorMind = GameDatabase.Minds[cursorId];
            string influence = _loadout.ArtInfluenceHint();
            float fixedArt = GameDatabase.MovementArts[_artId].FixedDistanceBonus;
            float artAdd = _loadout.ArtDistanceAdditive();
            string artAddText = artAdd > 0f ? $"+{artAdd:F1}" : artAdd.ToString("F1");

            string state =
                "【状态】\n" +
                $"关卡 {MapLevelLabel()} | 血 {_player.Hp:F0}/{CombatSystem.PlayerMaxHp:F0} | " +
                $"敌 {AliveEnemies()} | 击杀 {_kills}\n" +
                $"武器 {weapon.Name} | 功法 {book.Name} | 招式 {move.Name}（{ShapeLabel.Of(move.Shape)}）\n" +
                $"心法 {bookMinds} → 招式×{_loadout.BookMultiplier():F2} | 功法槽 {_loadout.Book.Count}/4 | " +
                $"库存 {cursorMind.Name} {_loadout.Owned(cursorMind.Id)}/{_loadout.Available(cursorMind.Id)}\n" +
                $"朝向 ({_player.FacingX},{_player.FacingY}) | 地面 y={(_particleTerrain == null ? 0 : ParticleTerrain.GroundY)} | " +
                $"地形 粒子（{ParticleTerrain.BreakableLayers} 行可破 + 基底）\n" +
                $"身法 固定+{fixedArt:F1} 影响{artAddText} → 实际+{_player.CurrentArtBonus:F1}（自身不插心法）\n" +
                (string.IsNullOrEmpty(influence) ? "" : $"心法影响身法: {influence}\n");

            string hit =
                "【本击】\n" +
                $"劲压 {_lastDensity:F1} | 伤害 {_lastDamage:F1} / 面积 {_lastArea:F0}\n" +
                $"破 {_lastBroken} 格 | 积累 {_lastDamaged} | 硬化 {_lastHardened} | 凹陷 {_lastDents}\n" +
                (string.IsNullOrEmpty(_lastCombat) ? "" : _lastCombat + "\n") +
                (string.IsNullOrEmpty(_propStateLine) ? "" : _propStateLine + "\n");

            string run =
                "【本局】\n" +
                (string.IsNullOrEmpty(_cultivationFeedback) ? "" : _cultivationFeedback + "\n") +
                $"本局: {_runStatus}\n" +
                (string.IsNullOrEmpty(_notice) ? "" : $"★ {_notice}\n") +
                $"结果: {_lastResult}\n";

            string controls = "【操作】\n" + HudControls();

            string text = "仙侠横板 roguelite 灰盒 v0.42\n" +
                "──────────────────────\n" +
                state + "\n" + hit + "\n" + run + "\n" + controls;

            return text;
        }

        // 操作提示按阶段切换：选择阶段只印选功法，战斗阶段只印战斗键，
        // 避免「1/2/3」在同一屏上既是切武器又是选功法（Q10）。
        private string HudControls()
        {
            if (_choosing)
                return $"1 – {Mathf.Max(1, _offerChoices.Count)}   按编号选功法开局（编号见【本局】）\n" +
                       "F1          调试面板\n";

            if (_victory)
                return "N           开新一局\n" +
                       "F1          调试面板\n";

            return
                "← → / A D   移动（改变朝向）\n" +
                "↑ / ↓       朝向上下（↑ 同时跳跃）\n" +
                "方向组合     左上/右上/左下/右下 8 向攻击\n" +
                $"双击←/→     闪避 {_player.DodgeDistance:F0} 格\n" +
                $"方向键+Shift 身法 {PlayerController.ComputeDodgeDistance(_player.DodgeDistance, _player.CurrentArtBonus, true, false):F0} 格\n" +
                $"跳跃中+Shift 身法 {PlayerController.ComputeDodgeDistance(_player.DodgeDistance, _player.CurrentArtBonus, false, true):F0} 格\n" +
                "空格        释放（给功法加经验）\n" +
                "Q W E R     切 4 个招式槽\n" +
                "1 / 2 / 3 / 4   切剑 / 棍 / 棒 / 拳（需与功法同类）\n" +
                "Tab         切功法（一局只带 1 本时无对象）\n" +
                "X           光标切库存心法 | C / V 装 / 卸\n" +
                "N           清场后进下一层\n" +
                "F1          调试面板\n";
        }
    }
}
