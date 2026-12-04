using System;
using System.IO;
using System.Reflection;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEditor.SceneManagement;
using UnityEngine;
using Xiangxia.Greybox;

// 帧耗时基准：批处理模式下编辑器不跑游戏循环，读不到屏幕 FPS，
// 但可以单独测「每帧固定要做的工作」的真实 CPU 耗时，跟 16.7ms（60fps）预算对比。
// 只读，不改游戏状态逻辑以外的东西；结果同时写日志和 temp/fps_bench.txt。
//
// L8《承重》起改为四路对照，用来证明脏区重绘确实把重绘成本压下来了：
//   ① 旧实现（v0.41 之前） 整图逐像素 SetPixel  ② 新实现全量重绘（Color32 缓冲）
//   ③ 新实现脏区重绘 8 格（一次横斩的量级）      ④ 新实现脏区重绘 1 格（刺击）
namespace Xiangxia.Greybox.Editor
{
    public static class FpsBench
    {
        private const int HudIterations = 2000;
        private const int RefreshIterations = 500;
        private const int LegacyIterations = 200;
        private const int GravityIterations = 500;
        private static readonly Stopwatch Watch = new Stopwatch();

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");

            var boot = UnityEngine.Object.FindObjectOfType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("BENCH 场景里没有 GameBootstrap");
                return;
            }

            Invoke(boot, "Start");
            foreach (var pl in UnityEngine.Object.FindObjectsOfType<PlayerController>())
                Invoke(pl, "Awake");
            Invoke(boot, "UpdateHud");

            var terrain = Field(boot, "_particleTerrain") as ParticleTerrain;
            var grid = terrain == null ? null : Field(terrain, "_grid") as ParticleSandbox.ParticleGrid;
            var tex = terrain == null ? null : Field(terrain, "_texture") as Texture2D;
            int cells = terrain == null ? 0 : terrain.Width * terrain.Height;
            int pixels = terrain == null ? 0
                : terrain.Width * ParticleTerrain.PixelsPerCell * terrain.Height * ParticleTerrain.PixelsPerCell;

            double hudMs = Time(boot, "UpdateHud", HudIterations);
            double legacyMs = TimeLegacy(terrain, tex, grid, LegacyIterations);
            double allMs = Time(terrain, "RefreshAll", RefreshIterations);
            double dirty8Ms = TimeDirty(terrain, grid, 8, RefreshIterations);
            double dirty1Ms = TimeDirty(terrain, grid, 1, RefreshIterations);
            double gravityMs = Time(terrain, "StepGravity", GravityIterations);

            int renderers = UnityEngine.Object.FindObjectsOfType<Renderer>().Length;

            double budget = 1000.0 / 60.0;
            double savedVsLegacy = legacyMs <= 0 ? 0 : (1.0 - dirty8Ms / legacyMs) * 100.0;

            string r =
                $"BENCH 网格 {terrain?.Width}x{terrain?.Height}（{cells} 格 / 纹理 {pixels} 像素）渲染器 {renderers} 个\n" +
                $"BENCH 每帧 HUD 重建 {hudMs:F3} ms（{HudIterations} 次均值，占 60fps 预算 {hudMs / budget * 100:F1}%）\n" +
                $"BENCH 地形全量重绘 · 旧实现逐像素 SetPixel {legacyMs:F3} ms（{LegacyIterations} 次均值）\n" +
                $"BENCH 地形全量重绘 · 新实现 Color32 缓冲 {allMs:F3} ms（{RefreshIterations} 次均值）\n" +
                $"BENCH 地形脏区重绘 8 格 {dirty8Ms:F4} ms（一次横斩量级，比旧实现省 {savedVsLegacy:F1}%）\n" +
                $"BENCH 地形脏区重绘 1 格 {dirty1Ms:F4} ms（刺击量级）\n" +
                $"BENCH 重力步进一次 {gravityMs:F3} ms（含脏区刷新，0.12s 一次）\n" +
                $"BENCH 单帧固定开销（HUD + 脏区刷新）约 {hudMs + dirty8Ms:F3} ms / {budget:F1} ms 预算\n" +
                "BENCH 说明：以上是 CPU 侧函数耗时，不含 GPU 呈现；批处理编辑器无游戏循环，不等于帧率。";

            Debug.Log(r);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fps_bench.txt"), r.Replace("BENCH ", "") + Environment.NewLine);
        }

        // 复刻 v0.41 之前的重绘实现：整图 SetPixel 清空，再逐格 SetPixel 画中心方块。
        // 只读网格、只写纹理，不改任何游戏状态，作为同机器同场景的对照基线。
        private static double TimeLegacy(ParticleTerrain terrain, Texture2D tex,
            ParticleSandbox.ParticleGrid grid, int iterations)
        {
            if (terrain == null || tex == null || grid == null) return 0;

            int ppc = ParticleTerrain.PixelsPerCell;
            int inset = Mathf.RoundToInt((ppc * (1f - GreyboxVisual.TerrainPixelScale)) / 2f);
            int span = ppc - 2 * inset;
            var clear = new Color32(0, 0, 0, 0);
            int w = terrain.Width;
            int h = terrain.Height;

            Action once = () =>
            {
                for (int py = 0; py < tex.height; py++)
                    for (int px = 0; px < tex.width; px++)
                        tex.SetPixel(px, py, clear);

                for (int gy = 0; gy < h; gy++)
                {
                    int worldY = ParticleTerrain.GridToWorldY(gy, h);
                    for (int x = 0; x < w; x++)
                    {
                        var color = ParticleTerrain.ColorFor(grid.At(x, gy));
                        int baseX = x * ppc;
                        int baseY = worldY * ppc;
                        for (int dy = inset; dy < inset + span; dy++)
                            for (int dx = inset; dx < inset + span; dx++)
                                tex.SetPixel(baseX + dx, baseY + dy, color);
                    }
                }
                tex.Apply(false);
            };

            once();
            once();
            Watch.Restart();
            for (int i = 0; i < iterations; i++) once();
            Watch.Stop();
            return Watch.Elapsed.TotalMilliseconds / iterations;
        }

        // 脏区重绘成本：每轮先把 cells 格标脏（只标脏、不改粒子，因此测的是纯重绘开销），
        // 再走一次 RefreshDirty。
        private static double TimeDirty(ParticleTerrain terrain, ParticleSandbox.ParticleGrid grid,
            int cells, int iterations)
        {
            if (terrain == null || grid == null) return 0;
            var refresh = typeof(ParticleTerrain).GetMethod("RefreshDirty",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (refresh == null)
            {
                Debug.LogError("BENCH 找不到 RefreshDirty");
                return 0;
            }

            int row = grid.Height - 1;
            int count = Math.Min(cells, grid.Width);
            Action once = () =>
            {
                for (int i = 0; i < count; i++) grid.MarkDirty(i, row);
                refresh.Invoke(terrain, null);
            };

            once();
            once();
            Watch.Restart();
            for (int i = 0; i < iterations; i++) once();
            Watch.Stop();
            return Watch.Elapsed.TotalMilliseconds / iterations;
        }

        private static double Time(object target, string method, int iterations)
        {
            if (target == null) return 0;
            var mi = target.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (mi == null)
            {
                Debug.LogError("BENCH 找不到方法 " + method);
                return 0;
            }

            // 先跑两轮预热，避开 JIT 与首次分配
            mi.Invoke(target, null);
            mi.Invoke(target, null);

            Watch.Restart();
            for (int i = 0; i < iterations; i++) mi.Invoke(target, null);
            Watch.Stop();
            return Watch.Elapsed.TotalMilliseconds / iterations;
        }

        private static void Invoke(object target, string method, params object[] args)
        {
            var mi = target.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (mi == null)
            {
                Debug.LogError("BENCH 找不到方法 " + method);
                return;
            }
            mi.Invoke(target, args);
        }

        private static object Field(object target, string name)
        {
            if (target == null) return null;
            var fi = target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return fi == null ? null : fi.GetValue(target);
        }
    }
}
