using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Xiangxia.Greybox;

// 批处理截图：把灰盒的真实渲染结果导成 PNG，供人工（含远程）核对画面项。
// 只读，不改游戏状态逻辑：所有操作都通过反射调用 GameBootstrap 自己的方法。
namespace Xiangxia.Greybox.Editor
{
    public static class GreyboxShots
    {
        private const int W = 1920;
        private const int H = 1080;
        private static string _dir;

        [MenuItem("Tools/Greybox/Capture Shots")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            _dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/shots"));
            Directory.CreateDirectory(_dir);

            var boot = UnityEngine.Object.FindObjectOfType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("SHOTS 场景里没有 GameBootstrap");
                return;
            }

            Invoke(boot, "Start");
            WakePlayers();
            Update(boot);
            if (Camera.main != null) Camera.main.aspect = (float)W / H;
            // v0.22：开局即三选一，先把选择画面存档，再按 1 选第一本进入正常局面。
            Capture(boot, "00_开局三选一");
            Invoke(boot, "ConfirmOffer", 0);
            WakePlayers();
            Update(boot);
            Capture(boot, "01_初始画面");

            // 水平攻击：剑+横斩向右。v0.31 起会打前方一格（不再像 v0.28 那样一律跳过），
            // 但覆盖形状只向攻击方向延伸，玩家自己脚下那列必须完好。
            // 必须用正规 SelectWeapon/SelectMoveSlot：直接改字段会绕过 ValidateMove，
            // 类别不匹配时 Attack 直接返回「释放失败」，导出一张空图（Q09 老坑）。
            Invoke(boot, "SelectWeapon", "sword");
            Invoke(boot, "SelectMoveSlot", 0);
            SetField(boot, "_moveId", "slashi");
            var player = Field(boot, "_player") as PlayerController;
            var terrain = Field(boot, "_particleTerrain") as ParticleTerrain;
            // 回归保护：BuildWorld 若用延迟 Destroy，批处理里会留下幽灵地形叠在画面上，
            // 所有破坏痕迹被盖住（v0.32 排查 Q13 时踩过，害得前面几轮截图的「洞」其实没画出来）。
            var allTerrains = UnityEngine.Object.FindObjectsOfType<ParticleTerrain>();
            if (allTerrains.Length != 1)
                Debug.LogError($"TERRAIN 场景里 ParticleTerrain 数量={allTerrains.Length}（应为 1，多出来的是幽灵地形）");
            if (player != null) Invoke(player, "SetFacing", 1, 0);
            int px0 = player == null ? 0 : player.GridX;
            // E06 起水平攻击打的是「角色身体所在行」，而平地上那一行是空气，
            // 所以在角色身前立一段同高度的土墙，才有东西可打、也才看得出「地板没动」。
            int bodyRow = ParticleTerrain.GroundY;
            var hGrid = terrain == null ? null : Field(terrain, "_grid") as ParticleSandbox.ParticleGrid;
            const int wallLen = 4;
            if (hGrid != null)
            {
                for (int i = 1; i <= wallLen; i++)
                    hGrid.Set(px0 + i, ParticleTerrain.WorldToGridY(bodyRow, terrain.Height),
                        ParticleSandbox.Particle.Soil());
                Invoke(terrain, "RefreshDirty");
            }
            Invoke(boot, "Attack");
            Update(boot);
            if (terrain != null)
            {
                bool underIntact = terrain.IsSolidAt(px0, ParticleTerrain.GroundY - 1);
                bool bodyAheadBroken = !terrain.IsSolidAt(px0 + 1, bodyRow);
                bool groundAheadIntact = terrain.IsSolidAt(px0 + 1, ParticleTerrain.GroundY - 1);
                Debug.Log($"HORIZONTAL 玩家x={px0} 脚下地表完好={underIntact} " +
                    $"身体行前方已破={bodyAheadBroken} 前方地表完好={groundAheadIntact} " +
                    $"碎={Field(boot, "_lastBroken")} 积累={Field(boot, "_lastDamaged")}");
            }
            Capture(boot, "02_水平攻击打同层墙");

            // 朝下破土：先把角色放到 x=12 纯土层（避开 x=5 金属带），朝下单镐。
            if (player != null)
                player.transform.position = new Vector3(12f, ParticleTerrain.StandingY, -1f);
            if (player != null) Invoke(player, "SetFacing", 0, -1);
            Invoke(boot, "Attack");
            Update(boot);
            Capture(boot, "03_朝下破土");

            // 朝下连挖两镐：每镐后把角色降到新支撑面，验证能越挖越深，
            // 而不是像 E04 那样永远只破地表第一行。
            for (int i = 0; i < 2; i++)
            {
                Invoke(boot, "Attack");
                if (player != null && terrain != null)
                    player.transform.position = new Vector3(12f, terrain.StandingYAt(12), -1f);
            }
            Update(boot);
            Capture(boot, "03c_朝下连挖三镐");

            // 破土特写：相机下压到缺口附近，确认缺口的宽度/深度与 5 层可破土/基底分层。
            var shotCam = Camera.main;
            if (shotCam != null)
            {
                shotCam.orthographicSize = 3.5f;
                shotCam.transform.position = new Vector3(12f, 3f, -10f);
                Capture(boot, "03b_破土特写");
                shotCam.orthographicSize = 10f;
                shotCam.transform.position = new Vector3(15.5f, 9.5f, -10f);
            }

            for (int i = 0; i < 3 && terrain != null; i++) terrain.StepGravity();
            // 先收掉攻击轨迹：batchmode 里 Time.deltaTime=0，轨迹的 0.12s 寿命永远走不完，
            // 会一直盖在破坏点上，04/04b/04c 三张图就会一模一样（已实测确认）。
            var trail = Field(boot, "_attackTrail");
            if (trail != null) Invoke(trail, "Clear");
            Update(boot);
            Capture(boot, "04_碎屑下落");

            // Q12 碎屑限时消失：同一次破坏后只推进老化（不再搬动），看碎屑是否变暗淡出、到点消失。
            // 04 图碎屑是亮黄，04b 半程应明显变暗，04c 应只剩空地形。
            if (terrain != null)
            {
                Debug.Log($"DEBRIS 老化前 场上碎屑={terrain.DebrisCount}");
                int half = ParticleSandbox.ParticleGrid.DebrisLifetime / 2;
                for (int i = 0; i < half; i++) terrain.StepDebrisLife();
                Debug.Log($"DEBRIS 老化半程({half}拍) 场上碎屑={terrain.DebrisCount}");
                Update(boot);
                Capture(boot, "04b_碎屑老化半程");
                for (int i = 0; i < ParticleSandbox.ParticleGrid.DebrisLifetime; i++) terrain.StepDebrisLife();
                Debug.Log($"DEBRIS 清零后 场上碎屑={terrain.DebrisCount}");
                Update(boot);
                Capture(boot, "04c_碎屑已消失");
            }

            // 金铁逐格血条：玄木棍 + 泛击，劲压 = 12×1.0/2 = 6，正好落在金铁「下限 4 ~ 上限 12」之间。
            // 每击积累 2、同时硬化抬上限，连打 3 击仍不碎但颜色明显加深；第 4 击攒满生命 8 才碎。
            if (player != null)
                player.transform.position = new Vector3(5f, ParticleTerrain.StandingY, -1f);
            Invoke(boot, "SelectWeapon", "staff");
            SetField(boot, "_moveId", "basic");
            Invoke(boot, "ValidateMove");
            if (player != null) Invoke(player, "SetFacing", 0, -1);
            // 拉到 3 倍特写：全图上金铁只占几像素，色差看不出来，特写才验得动「颜色加深」。
            var ironCam = Camera.main;
            if (ironCam != null)
            {
                ironCam.orthographicSize = 3f;
                ironCam.transform.position = new Vector3(5f, ParticleTerrain.GroundY - 0.9f, -10f);
            }
            Invoke(boot, "Attack");
            Update(boot);
            Debug.Log($"IRON_STAGE 1击 碎={Field(boot, "_lastBroken")} 积累={Field(boot, "_lastDamaged")} " +
                $"硬化={Field(boot, "_lastHardened")} | {Field(boot, "_lastResult")}");
            LogMetals(terrain);
            LogPixel(terrain, 5, ParticleTerrain.GroundY - 1, "IRON_PX 1击");
            Capture(boot, "05_金铁积累硬化");

            // 第 2 击：血条再涨一截（累计 7/8），颜色更深但仍未碎。
            Invoke(boot, "Attack");
            Update(boot);
            Debug.Log($"IRON_STAGE 2击 碎={Field(boot, "_lastBroken")} 积累={Field(boot, "_lastDamaged")} " +
                $"硬化={Field(boot, "_lastHardened")}");
            LogMetals(terrain);
            LogPixel(terrain, 5, ParticleTerrain.GroundY - 1, "IRON_PX 2击");
            Capture(boot, "05b_金铁持续加深");

            // 第 3 击：血条攒满 8，这一击直接碎。
            Invoke(boot, "Attack");
            Update(boot);
            Debug.Log($"IRON_STAGE 3击 碎={Field(boot, "_lastBroken")} 积累={Field(boot, "_lastDamaged")} " +
                $"硬化={Field(boot, "_lastHardened")} | {Field(boot, "_lastResult")}");
            if (terrain != null)
                Debug.Log($"IRON_CELL x=5 实心={terrain.IsSolidAt(5, ParticleTerrain.GroundY - 1)} " +
                    $"韧性={terrain.GetToughnessAtWorld(5, ParticleTerrain.GroundY - 1)} " +
                    $"玩家格=({player.GridX},{player.GridY})");
            LogMetals(terrain);
            LogPixel(terrain, 5, ParticleTerrain.GroundY - 1, "IRON_PX 3击");
            Capture(boot, "05c_金铁打穿");

            if (ironCam != null)
            {
                ironCam.orthographicSize = 10f;
                ironCam.transform.position = new Vector3(15.5f, 9.5f, -10f);
            }

            // 第四层敌人：颜色/血量随层数变化
            // 编辑器里 Destroy 会延后到下一帧，不手动清理会出现两个玩家方块（截图假象，不是游戏 bug）。
            foreach (var old in UnityEngine.Object.FindObjectsOfType<PlayerController>())
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            SetField(boot, "_levelIndex", 3);
            Invoke(boot, "StartRun", true);
            WakePlayers();
            Update(boot);
            Capture(boot, "06_第四层敌人");

            // 特写：相机缩到玩家附近，确认角色方块真的画出来了
            var cam = Camera.main;
            var freshPlayer = UnityEngine.Object.FindObjectOfType<PlayerController>();
            if (cam != null && freshPlayer != null)
            {
                cam.orthographicSize = 3f;
                cam.transform.position = new Vector3(freshPlayer.transform.position.x,
                    freshPlayer.transform.position.y, -10f);
                Capture(boot, "07_玩家特写");
            }

            // 背景物件：初始布局（树/房屋/墙），相机对准房屋区域。
            var propPlayer = UnityEngine.Object.FindObjectOfType<PlayerController>();
            if (cam != null && propPlayer != null)
            {
                cam.orthographicSize = 5f;
                cam.transform.position = new Vector3(16f, ParticleTerrain.GroundY + 1f, -10f);
                propPlayer.transform.position = new Vector3(15f, ParticleTerrain.StandingY, -1f);
                WakeProps();
                Update(boot);
                Capture(boot, "08_背景物件初始");

                // 房顶可站立：把角色放到房屋顶面（房屋顶 = 站立基线 + 0.75 格）。
                propPlayer.transform.position = new Vector3(16f,
                    ParticleTerrain.GroundY + 0.5f + GreyboxVisual.CharacterScale / 2f, -1f);
                WakeProps();
                Update(boot);
                Capture(boot, "09_房顶可站立");
            }

            // 背景物件：玄铁棒 + 爆劲（密度 14×2/1=28）轰倒房屋，墙体按 0.08/0.16 秒依次轰飞。
            Invoke(boot, "SelectWeapon", "club");
            SetField(boot, "_moveId", "burst");
            Invoke(boot, "ValidateMove");
            if (propPlayer != null) Invoke(propPlayer, "SetFacing", 1, 0);
            Invoke(boot, "Attack");
            var props = Field(boot, "_props");
            if (props != null)
            {
                Invoke(props, "Step", 0.1f);
                Invoke(props, "Step", 0.1f);
            }
            WakeProps();
            Update(boot);
            Capture(boot, "10_房屋轰倒墙体联动");

            // 敌人地形对齐：挖空敌人脚下两层，敌人应落到缺口底，而不是浮在半空。
            // 注意必须重新取 _particleTerrain：上面 StartRun 会重建世界，早期的 terrain 变量是旧对象。
            var liveTerrain = Field(boot, "_particleTerrain") as ParticleTerrain;
            var enemies = Field(boot, "_enemies") as System.Collections.Generic.List<EnemyController>;
            if (cam != null && enemies != null && enemies.Count > 0 && liveTerrain != null)
            {
                var e0 = enemies[0];
                if (e0 != null)
                {
                    int ex = Mathf.RoundToInt(e0.transform.position.x);
                    var eGrid = Field(liveTerrain, "_grid");
                    var eSet = eGrid == null ? null : eGrid.GetType().GetMethod("Set");
                    if (eSet != null)
                    {
                        for (int k = 1; k <= 2; k++)
                            eSet.Invoke(eGrid, new object[]
                            {
                                ex, ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - k, liveTerrain.Height),
                                new ParticleSandbox.Particle(ParticleSandbox.ParticleKind.Empty)
                            });
                    }
                    for (int i = 0; i < 30; i++) e0.StepVertical(0.016f);
                    cam.orthographicSize = 4f;
                    cam.transform.position = new Vector3(ex, ParticleTerrain.GroundY - 0.5f, -10f);
                    Update(boot);
                    Capture(boot, "11_敌人跟随下落");
                    Debug.Log($"ENEMY_FALL x={ex} y={e0.transform.position.y:F2} " +
                        $"期望={liveTerrain.StandingYAt(ex):F2} 地形绑定={(Field(e0, "_terrain") != null)}");
                }
            }

            // L2《变法》：同一批土墙，四种轮廓各打一次，看破坏形状是不是真的不一样。
            // 横条削一层、点打一个洞、竖列打一口井、圆形炸一个坑。
            if (cam != null && liveTerrain != null)
            {
                var l2Grid = Field(liveTerrain, "_grid");
                var l2Set = l2Grid == null ? null : l2Grid.GetType().GetMethod("Set");
                if (l2Set != null)
                {
                    for (int x = 20; x <= 30; x++)
                        for (int wy = ParticleTerrain.GroundY - 3; wy <= ParticleTerrain.GroundY + 2; wy++)
                            l2Set.Invoke(l2Grid, new object[]
                            {
                                x, ParticleTerrain.WorldToGridY(wy, liveTerrain.Height),
                                ParticleSandbox.Particle.Soil()
                            });
                    Invoke(liveTerrain, "RefreshDirty");

                    int rowY = ParticleTerrain.GroundY;
                    liveTerrain.ApplyImpact(21, rowY, 10f, DamageShape.Horizontal, 4, 1, 0);
                    liveTerrain.ApplyImpact(24, rowY, 10f, DamageShape.Point, 1, 1, 0);
                    liveTerrain.ApplyImpact(26, rowY, 10f, DamageShape.Vertical, 3, 0, 1);
                    liveTerrain.ApplyImpact(29, rowY, 10f, DamageShape.Blast, 6, 1, 0);
                    // 碎屑是亮黄的，会把洞填满、看不出轮廓。把碎屑推到老化到期清空，
                    // 剩下的洞口直接露出背景色，四种形状才是「看得出来」的。
                    for (int i = 0; i <= ParticleSandbox.ParticleGrid.DebrisLifetime; i++)
                        liveTerrain.StepDebrisLife();

                    cam.orthographicSize = 4f;
                    cam.transform.position = new Vector3(25f, ParticleTerrain.GroundY, -10f);
                    Update(boot);
                    Capture(boot, "12_四种破坏轮廓");
                    Debug.Log($"L2_SHAPES 剩余碎屑={liveTerrain.DebrisCount}");
                }
            }

            // L5.5：拳诀配到拳武器后，专属招式能真的打出破坏（之前只能吃泛用招式）。
            if (cam != null && liveTerrain != null)
            {
                Invoke(boot, "SelectWeapon", "fist");
                SetField(boot, "_moveId", "punch");
                Invoke(boot, "ValidateMove");
                var fistPlayer = Field(boot, "_player") as PlayerController;
                if (fistPlayer != null)
                {
                    fistPlayer.transform.position = new Vector3(9f, ParticleTerrain.StandingY, -1f);
                    Invoke(fistPlayer, "SetFacing", 0, -1);
                }
                Invoke(boot, "Attack");
                Update(boot);
                cam.orthographicSize = 4f;
                cam.transform.position = new Vector3(9f, ParticleTerrain.GroundY - 1.5f, -10f);
                Capture(boot, "13_拳招破土");
                Debug.Log($"FIST 碎={Field(boot, "_lastBroken")} 劲压={Field(boot, "_lastDensity")} " +
                    $"| {Field(boot, "_lastResult")}");
            }

            Debug.Log("SHOTS 完成：" + _dir);
        }

        // 编辑器不跑 Play 模式，MonoBehaviour.Awake 不会自动执行；玩家方块是在 Awake 里建的，手动补一次。
        private static void WakePlayers()
        {
            foreach (var pl in UnityEngine.Object.FindObjectsOfType<PlayerController>())
                Invoke(pl, "Awake");
        }

        // 编辑器不跑 Play 模式，BackgroundPropView.Update 不会自动执行；状态改完手动刷一次。
        private static void WakeProps()
        {
            foreach (var view in UnityEngine.Object.FindObjectsOfType<BackgroundPropView>())
                Invoke(view, "Update");
        }

        // 把金铁格的韧性/凹陷/实际颜色打进日志，避免只靠肉眼看截图判断配色。
        private static void LogMetals(ParticleTerrain terrain)
        {
            if (terrain == null) return;
            var grid = Field(terrain, "_grid");
            if (grid == null) return;
            var at = grid.GetType().GetMethod("At");

            for (int x = 0; x < terrain.Width; x++)
            {
                int gy = ParticleTerrain.WorldToGridY(ParticleTerrain.GroundY - 1, terrain.Height);
                var p = at.Invoke(grid, new object[] { x, gy }) as ParticleSandbox.Particle;
                if (p == null || p.Kind != ParticleSandbox.ParticleKind.Metal) continue;
                var c = ParticleTerrain.ColorFor(p);
                Debug.Log($"METAL x={x} 韧性={p.Toughness:F0} 凹陷={p.DentCount} 颜色={c.r}/{c.g}/{c.b}");
            }
        }

        private static void Capture(GameBootstrap boot, string name)
        {
            var cam = Camera.main;
            if (cam == null)
            {
                Debug.LogError("SHOTS 没有主相机");
                return;
            }

            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            if (canvas != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 5f;
            }

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;

            string path = Path.Combine(_dir, name + ".png");
            byte[] png = tex.EncodeToPNG();
            // 采样画面中部，非纯背景色说明真的画出了世界
            Color32 mid = tex.GetPixel(W / 2, H / 3);
            File.WriteAllBytes(path, png);

            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);

            var pl = UnityEngine.Object.FindObjectOfType<PlayerController>();
            var plRenderer = pl == null ? null : pl.GetComponent<Renderer>();
            string pInfo = pl == null
                ? "玩家=null"
                : $"玩家={pl.transform.position} 有渲染器={plRenderer != null} 缩放={pl.transform.localScale}";
            Debug.Log($"SHOT {name} -> {path} 采样={mid} " +
                $"相机 ortho={cam.orthographicSize} aspect={cam.aspect:F2} pos={cam.transform.position} {pInfo}");
        }

        private static void Update(GameBootstrap boot)
        {
            Invoke(boot, "UpdateHud");
        }

        // 直接读地形纹理上某个世界格的中心像素。
        // 截图经 ViewImage 复读同一路径会命中缓存，肉眼看不出颜色变化时用数值兜底。
        private static void LogPixel(ParticleTerrain terrain, int x, int worldY, string label)
        {
            if (terrain == null) { Debug.Log(label + " terrain=null"); return; }
            var sr = terrain.GetComponentInChildren<SpriteRenderer>();
            var tex = sr == null || sr.sprite == null ? null : sr.sprite.texture;
            if (tex == null) { Debug.Log(label + " 取不到纹理"); return; }
            int half = ParticleTerrain.PixelsPerCell / 2;
            int px = Mathf.Clamp(x * ParticleTerrain.PixelsPerCell + half, 0, tex.width - 1);
            int py = Mathf.Clamp(worldY * ParticleTerrain.PixelsPerCell + half, 0, tex.height - 1);
            var c = tex.GetPixel(px, py);
            Debug.Log($"{label} x={x} worldY={worldY} 像素={c.r:F3}/{c.g:F3}/{c.b:F3}/{c.a:F3}");
        }

        private static void Invoke(object target, string method, params object[] args)
        {
            var mi = target.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (mi == null)
            {
                Debug.LogError("SHOTS 找不到方法 " + method);
                return;
            }
            mi.Invoke(target, args);
        }

        private static object Field(object target, string name)
        {
            var fi = target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return fi == null ? null : fi.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            var fi = target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fi != null) fi.SetValue(target, value);
        }
    }
}
