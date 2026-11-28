using System;
using System.Collections.Generic;
using MRS.Data;
using UnityEngine;

namespace MRS.Core.Dialogue
{
    /// <summary>
    /// 第一章 NPC 运行时绑定（TG-WB-NPC-08）。
    ///
    /// 【职责】把场景里序列化引用的五个正式 <see cref="NpcRecord"/> 交给
    /// <see cref="NpcDialogueResolver"/>，并在对话首次渲染前把名称 / 头像解析委托
    /// 注入 <see cref="UI.DialogueUI"/> 已有的可选注入点。
    ///
    /// 【边界】
    /// - 只读取场景序列化引用；不 AssetDatabase / Resources.Load / 路径扫描 / 运行时建对象。
    /// - 不是单例，不自动扫描，不创建第二套 NPC 状态；每个场景实例只持有一个解析器。
    /// - 不读取或改写 initialHearts，不参与玩家五维 / 战斗 / 剧情条件。
    /// - 不修改剧情节点、Localization、存档；未配置引用时沿用 speaker / PortraitBook 降级。
    ///
    /// 【时机】Awake 注入。LayerSandbox 的 DialogueUI autoStart=0，首段对话由玩家交互
    /// 或 Chapter1Director.Start 之后的事件触发，均晚于所有 Awake，因此注入先于首次渲染。
    /// </summary>
    public sealed class NpcDialogueBinding : MonoBehaviour
    {
        [SerializeField] private NpcRecord[] npcRecords;

        private NpcDialogueResolver _resolver;
        private Func<string, string, string> _installedNameResolver;
        private Func<string, string, string> _installedPortraitKeyResolver;

        /// <summary>场景序列化引用数量（未配置为 0）。</summary>
        public int RecordCount { get { return npcRecords == null ? 0 : npcRecords.Length; } }

        /// <summary>Install 后解析器成功索引的记录数；未安装时为 -1。</summary>
        public int ResolvedCount { get { return _resolver == null ? -1 : _resolver.Count; } }

        /// <summary>Install 后发现的重复 NPC ID；未安装时为空。</summary>
        public IList<string> DuplicateIds
        {
            get { return _resolver == null ? new List<string>() : _resolver.DuplicateIds; }
        }

        private void Awake()
        {
            Install();
        }

        private void OnDestroy()
        {
            Uninstall();
        }

        /// <summary>
        /// 建立解析器并注入 UI 委托。重复调用不会二次初始化或重复订阅。
        /// EditMode 测试可直接调用以验证接线结果。
        /// </summary>
        public void Install()
        {
            if (_resolver != null) return;

            NpcRecord[] source = npcRecords ?? new NpcRecord[0];
            _resolver = new NpcDialogueResolver(source);

            _installedNameResolver = (speaker, portraitId) =>
            {
                string name;
                return _resolver.TryGetDisplayName(speaker, portraitId, out name) ? name : null;
            };
            _installedPortraitKeyResolver = (speaker, portraitId) =>
            {
                string key;
                return _resolver.TryGetPortraitKey(speaker, portraitId, out key) ? key : null;
            };

            UI.DialogueUI.NpcNameResolver = _installedNameResolver;
            UI.DialogueUI.NpcPortraitKeyResolver = _installedPortraitKeyResolver;
        }

        /// <summary>
        /// 复位本组件安装的委托；仅当当前委托仍是本组件装入的那一个才清除，
        /// 避免覆盖后来者。域重载关闭时再次进入场景可重新 Install。
        /// </summary>
        public void Uninstall()
        {
            if (_installedNameResolver != null &&
                ReferenceEquals(UI.DialogueUI.NpcNameResolver, _installedNameResolver))
                UI.DialogueUI.NpcNameResolver = null;

            if (_installedPortraitKeyResolver != null &&
                ReferenceEquals(UI.DialogueUI.NpcPortraitKeyResolver, _installedPortraitKeyResolver))
                UI.DialogueUI.NpcPortraitKeyResolver = null;

            _installedNameResolver = null;
            _installedPortraitKeyResolver = null;
            _resolver = null;
        }

        /// <summary>供 EditMode 只读校验场景引用（返回副本，不暴露内部可变数组）。</summary>
        public NpcRecord[] GetRecords()
        {
            return npcRecords == null ? new NpcRecord[0] : (NpcRecord[])npcRecords.Clone();
        }
    }
}
