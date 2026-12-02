using System;
using System.IO;
using System.Reflection;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEditor.SceneManagement;
using UnityEngine;
using Xiangxia.Greybox;

// 帧耗时基准：批处理模式下编辑器不跑游戏循环，读不到屏幕 FPS，
// 但可以单独测「每帧固定要做的工作」的真实 CPU 耗时，跟 16.7ms（60fps）预算对比。
// 只读，不改游戏状态逻辑以外的东西；结果同时写日志和 notes/markdown/性能基线_*.md 的原始数据。
namespace Xiangxia.Greybox.Editor
{
    public static class FpsBench
    {
        private const int HudIterations = 2000;
        private const int RefreshIterations = 500;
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
            var grid = terrain == null ? null : Field(terrain, "_grid");
            int cells = terrain == null ? 0 : terrain.Width * terrain.Height;

            double hudMs = Time(boot, "UpdateHud", HudIterations);
            double refreshMs = Time(terrain, "Refresh", RefreshIterations);
            double gravityMs = Time(terrain, "StepGravity", GravityIterations);
            double gridStepMs = Time(grid, "StepGravity", GravityIterations);

            int renderers = UnityEngine.Object.FindObjectsOfType<Renderer>().Length;

            double budget = 1000.0 / 60.0;
            string r =
                $"BENCH 网格 {terrain?.Width}x{terrain?.Height} ({cells} 格) 渲染器 {renderers} 个\n" +
                $"BENCH 每帧 HUD 重建 {hudMs:F3} ms（{HudIterations} 次均值，占 60fps 预算 {hudMs / budget * 100:F1}%）\n" +
                $"BENCH 地形纹理全量刷新 {refreshMs:F3} ms（{cells} 格，仅在破坏/重力步进时触发）\n" +
                $"BENCH 重力步进一次 {gravityMs:F3} ms（含刷新，0.12s 一次）\n" +
                $"BENCH 纯网格重力步进 {gridStepMs:F3} ms\n" +
                $"BENCH 单帧固定开销合计约 {hudMs:F3} ms / {budget:F1} ms 预算";

            Debug.Log(r);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fps_bench.txt"), r.Replace("BENCH ", "") + Environment.NewLine);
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
