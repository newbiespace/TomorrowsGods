using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.EditorTools.Diagnostics
{
    /// <summary>
    /// 「人动不了」专项诊断。
    ///
    /// 【为什么要有这个菜单】
    /// "进了新场景，画面正常，但键盘毫无反应"这类故障有四个可能的成因，
    /// 光看画面分辨不出是哪一个：
    ///   1. InputLock.IsLocked 仍为 true（有人锁了没解）
    ///   2. Time.timeScale = 0（FixedUpdate 根本不被调用，控制器一帧都走不动）
    ///   3. PlayerController 缺失 / 被禁用 / 没有 Rigidbody2D
    ///   4. 存活的 WorldStackDirector 是上一场景被 DontDestroyOnLoad 捎带过来的陈旧实例
    ///      （它的 Start 早已跑过，永远不会执行到达淡出与解锁）
    ///
    /// 本工具一次性把这四项连同各单例所处的场景全部打印出来，
    /// 让排查从"猜"变成"读"。
    /// </summary>
    public static class DiagnoseMovement
    {
        private const string Root = "MRS/诊断/";

        [MenuItem(Root + "为什么走不动（打印移动诊断）", priority = 200)]
        public static void Run()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[诊断] 请先进入 Play 模式、走到出问题的场景，再点这个菜单。");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("========== 移动诊断 ==========");
            sb.AppendLine($"当前场景：{SceneManager.GetActiveScene().name}");
            sb.AppendLine($"InputLock.IsLocked = {InputLock.IsLocked}   ← 玩家控制器据此拒绝一切输入");
            sb.AppendLine($"Time.timeScale     = {Time.timeScale}   ← 为 0 时 FixedUpdate 不执行");
            sb.AppendLine($"Keyboard.current   = {(UnityEngine.InputSystem.Keyboard.current != null ? "可用" : "NULL")}");

            sb.AppendLine();
            sb.AppendLine("---- PlayerController ----");
            var players = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            if (players.Length == 0)
            {
                sb.AppendLine("场景里没有 PlayerController！玩家根本不会被创建。");
            }
            else
            {
                foreach (var p in players)
                {
                    var rb = p.GetComponent<Rigidbody2D>();
                    sb.AppendLine(
                        $"· {p.name} | 场景={p.gameObject.scene.name} | enabled={p.enabled} | " +
                        $"activeInHierarchy={p.gameObject.activeInHierarchy} | " +
                        $"刚体={(rb != null ? $"有(gravityScale={rb.gravityScale})" : "缺失！")}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("---- WorldStackDirector（负责穿越后解锁输入）----");
            var stacks = Object.FindObjectsByType<WorldStackDirector>(FindObjectsSortMode.None);
            if (stacks.Length == 0)
            {
                sb.AppendLine("场景里没有 WorldStackDirector —— 穿越到达后没人负责解锁输入！");
            }
            else
            {
                foreach (var s in stacks)
                {
                    sb.AppendLine(
                        $"· {s.name} | 场景={s.gameObject.scene.name} | enabled={s.enabled} | " +
                        $"IsTransitioning={s.IsTransitioning} | Depth={s.CurrentDepth} | " +
                        $"是 Instance={(ReferenceEquals(WorldStackDirector.Instance, s) ? "是" : "否")}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("---- 常驻单例（DontDestroyOnLoad 会把同容器兄弟一起拖走）----");
            AppendSingleton(sb, "WorldStateDirector",
                Object.FindObjectsByType<WorldStateDirector>(FindObjectsSortMode.None));
            AppendSingleton(sb, "SaveSystem",
                Object.FindObjectsByType<SaveSystem>(FindObjectsSortMode.None));

            sb.AppendLine();
            sb.AppendLine("判定提示：");
            sb.AppendLine("· InputLock 为 True → 查上面的 WorldStackDirector 是否处于 IsTransitioning，");
            sb.AppendLine("  或是否有实例处在 DontDestroyOnLoad 场景（那就是陈旧副本，该由本场景实例接管）。");
            sb.AppendLine("· timeScale 为 0 → 有暂停菜单没关（手账 Tab / 存档菜单）。");
            sb.AppendLine("==============================");

            Debug.Log(sb.ToString());
        }

        [MenuItem(Root + "强制解除输入锁 + 恢复 timeScale", priority = 201)]
        public static void ForceUnlock()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[诊断] 该操作只在 Play 模式下有意义。");
                return;
            }

            // 清场例外（诊断应急复位）：菜单项语义就是「强制解除所有输入锁」，必须清空所有来源，不能换成 Unlock(Cutscene)。
            InputLock.Unlock();
            if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = 1f;
            Debug.Log("[诊断] 已强制解锁输入并把 timeScale 复位为 1。这只是应急手段 —— " +
                      "若每次进场景都要点它，说明还有系统把锁或暂停带过了场景边界。");
        }

        private static void AppendSingleton<T>(StringBuilder sb, string label, T[] found)
            where T : Component
        {
            if (found.Length == 0)
            {
                sb.AppendLine($"{label}：场景内不存在。");
                return;
            }

            foreach (var c in found)
            {
                bool persistent = c.gameObject.scene.name == "DontDestroyOnLoad";
                int siblings = c.gameObject.GetComponents<Component>().Length;
                sb.AppendLine(
                    $"{label}：{c.name} | 场景={c.gameObject.scene.name}" +
                    $"{(persistent ? "（常驻）" : "")} | 同容器组件数={siblings}" +
                    $"{(persistent && siblings > 2 ? "  ← 它把兄弟组件一起拖进常驻场景了！" : "")}");
            }
        }
    }
}
