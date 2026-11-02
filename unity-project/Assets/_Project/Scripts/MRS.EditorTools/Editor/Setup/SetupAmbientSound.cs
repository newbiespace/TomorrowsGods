using UnityEditor;
using UnityEngine;
using MRS.Core.Audio;

namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 一键在<b>当前活动场景</b>里添加程序化环境音生成器（AmbientSoundGenerator）。【任务 L 配套】
    ///
    /// 与 SetupDebugConsole / SetupPerfProfiler 同构：所有系统统一"一键 Setup"纪律，
    /// 避免将来做第 2 章时漏挂环境音。先探活、不重复添加。
    ///
    /// 【与运行期自动生成的关系】
    /// AmbientSoundGenerator 本身带 RuntimeInitializeOnLoadMethod，进 Play 会自动生成一份（兜底）。
    /// 但"一键 Setup"把它的生命周期交还给场景资产：编辑期可见、可随场景保存、
    /// 可在 Inspector 调音量/截止频率，且避免将来关闭 Domain Reload 时多出一副本。
    /// 两者不冲突：场景里已有实例时，运行期自动生成的 Instance 会直接复用它（见 AmbientSoundGenerator.Awake 的探活），
    /// 不会重复造。
    /// </summary>
    internal static class SetupAmbientSound
    {
        [MenuItem("MRS/工具/添加环境音生成器", priority = 1062)]
        public static void Add()
        {
            // —— 探活：场景里已有就不重复加 ——
            var existing = Object.FindFirstObjectByType<AmbientSoundGenerator>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Setup] 场景里已有环境音生成器（" + existing.name + "），未重复添加。");
                return;
            }

            var go = new GameObject("AmbientSoundGenerator");
            go.AddComponent<AmbientSoundGenerator>();

            EditorUtility.SetDirty(go);
            Selection.activeGameObject = go;

            Debug.Log("[Setup] 已添加环境音生成器（AmbientSoundGenerator）。" +
                      "进 Play 后现实层为明亮风声、映界层为沉闷低频，切层自动交叉淡入；" +
                      "Inspector 可调节整体音量与两层低通截止频率。");
        }
    }
}
