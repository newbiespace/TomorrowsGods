using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.EditorTools.Diagnostics
{
    /// <summary>
    /// 整理场景里的常驻系统容器。
    ///
    /// 【为什么要有这个菜单】
    /// 常驻单例（SaveSystem / WorldStateDirector）必须独占 GameObject ——
    /// DontDestroyOnLoad 的作用域是整个 GameObject，共享容器会把兄弟组件一起拖进常驻场景。
    /// 但把既有场景改成这个布局时，Unity 会拦住你：
    ///   "Can't remove WorldStateDirector (Script) because
    ///    LayerTransitionDirector (Script) depends on it"
    /// 因为 LayerTransitionDirector 曾声明 RequireComponent(WorldStateDirector)。
    /// 手工绕开要先删依赖方、再删被依赖方、再补回来，三步且容易漏字段。
    ///
    /// 本菜单一步完成：
    ///   1. 把 LayerTransitionDirector 迁到场景级的 Systems 物体（它引用的薄雾属于本场景）
    ///   2. 删掉多出来的 WorldStateDirector / SaveSystem 副本，各留一个
    ///   3. 打印整理前后的挂载表
    /// 组件迁移用编辑器内部的 Copy/Paste，序列化字段（含 mistOverlay 引用）原样带走。
    /// </summary>
    public static class CleanupSceneSystems
    {
        private const string Root = "MRS/诊断/";
        private const string SystemsName = "Systems";
        private const string SaveName = "SaveSystem";
        private const string WorldName = "WorldState";

        [MenuItem(Root + "整理当前场景的系统容器（解除删除阻塞）", priority = 210)]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[整理] 请在退出 Play 模式后再点这个菜单 —— 运行时的改动不会存盘。");
                return;
            }

            var scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded)
            {
                Debug.LogWarning("[整理] 没有已加载的活动场景。");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("========== 整理系统容器 ==========");
            sb.AppendLine($"场景：{scene.name}");

            int moved = 0, removed = 0;

            // ---- 1) 把 LayerTransitionDirector 从常驻容器迁到场景级 Systems ----
            var transitions = FindAll<LayerTransitionDirector>(scene);
            foreach (var t in transitions)
            {
                bool onPersistentHost = t.GetComponent<WorldStateDirector>() != null
                                        || t.GetComponent<SaveSystem>() != null;
                if (!onPersistentHost) continue;

                var target = EnsureSystems(scene);
                if (MoveComponent(t, target))
                {
                    moved++;
                    sb.AppendLine($"· 迁移 {typeof(LayerTransitionDirector).Name}：{t.gameObject.name} → {target.name}");
                }
                else
                {
                    sb.AppendLine($"· 迁移失败（保留原位）：{t.gameObject.name}");
                }
            }

            // ---- 2) 常驻单例每个类型只留一个 ----
            removed += Deduplicate<WorldStateDirector>(scene, WorldName, sb);
            removed += Deduplicate<SaveSystem>(scene, SaveName, sb);

            // ---- 3) 报告 ----
            if (moved == 0 && removed == 0)
            {
                sb.AppendLine("无需整理：布局已经是对的。");
            }
            else
            {
                EditorSceneManager.MarkSceneDirty(scene);
                sb.AppendLine($"完成：迁移 {moved} 个，删除 {removed} 个。场景已标记需要保存（Ctrl+S）。");
            }

            sb.AppendLine();
            sb.AppendLine("---- 整理后的挂载 ----");
            AppendLayout<SaveSystem>(scene, sb);
            AppendLayout<WorldStateDirector>(scene, sb);
            AppendLayout<LayerTransitionDirector>(scene, sb);
            AppendLayout<WorldStackDirector>(scene, sb);

            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------------
        //  迁移
        // ------------------------------------------------------------------

        private static bool MoveComponent(Component comp, GameObject target)
        {
            if (comp == null || target == null) return false;

            // Unity 没有公开的「移动组件」API。Editor 内部的 Copy/Paste 就是
            // Inspector 右键 Copy Component / Paste As New 走的那条路，
            // 序列化字段（对象引用、数组）会原样带走。
            if (UnityEditorInternal.ComponentUtility.CopyComponent(comp))
            {
                if (UnityEditorInternal.ComponentUtility.PasteComponentAsNew(target))
                {
                    Undo.DestroyObjectImmediate(comp);
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------
        //  去重
        // ------------------------------------------------------------------

        private static int Deduplicate<T>(Scene scene, string preferredHostName, StringBuilder sb)
            where T : Component
        {
            var all = FindAll<T>(scene);
            if (all.Count <= 1) return 0;

            // 优先保留挂在"名字符合规范"的物体上的那一个（WorldState / SaveSystem），
            // 其次保留第一个 —— 保证删掉的是随手加的副本，而不是 Setup 造的正主。
            T keep = null;
            foreach (var c in all)
            {
                if (c.gameObject.name == preferredHostName) { keep = c; break; }
            }
            keep ??= all[0];

            int n = 0;
            foreach (var c in all)
            {
                if (c == keep) continue;
                sb.AppendLine($"· 删除多余的 {typeof(T).Name}：{c.gameObject.name}");
                Undo.DestroyObjectImmediate(c);
                n++;
            }

            return n;
        }

        // ------------------------------------------------------------------
        //  查找与布局
        // ------------------------------------------------------------------

        /// <summary>收集场景里某类型的全部实例。<b>包含未激活物体上的</b>。</summary>
        private static List<T> FindAll<T>(Scene scene) where T : Component
        {
            var list = new List<T>();
            foreach (var root in scene.GetRootGameObjects())
            {
                // true = 含未激活。被禁用物体的组件同样会参与单例争夺，不能漏。
                list.AddRange(root.GetComponentsInChildren<T>(true));
            }

            return list;
        }

        private static void AppendLayout<T>(Scene scene, StringBuilder sb) where T : Component
        {
            var all = FindAll<T>(scene);
            sb.AppendLine($"{typeof(T).Name}：{all.Count} 个");
            foreach (var c in all)
            {
                int siblings = c.gameObject.GetComponents<Component>().Length - 1; // 减去 Transform
                bool persistent = c.GetComponent<WorldStateDirector>() != null
                                  || c.GetComponent<SaveSystem>() != null;
                sb.AppendLine($"    ├ {c.gameObject.name}（同体组件 {siblings} 个" +
                              (persistent ? "，位于常驻容器" : "") + "）");
            }
        }

        private static GameObject EnsureSystems(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == SystemsName) return root;
            }

            var go = new GameObject(SystemsName);
            Undo.RegisterCreatedObjectUndo(go, "创建 Systems");
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
    }
}
