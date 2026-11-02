using System;
using UnityEngine;

namespace MRS.Core.Assets
{
    /// <summary>
    /// 加载结果状态。语义对齐 Addressables 的 <c>AsyncOperationStatus</c>。
    /// </summary>
    public enum AssetLoadStatus
    {
        /// <summary>尚未完成（同步实现里几乎不会出现，仅作初始态）。</summary>
        None = 0,

        /// <summary>加载成功，<see cref="AssetLoadHandle{T}.Result"/> 可用。</summary>
        Succeeded = 1,

        /// <summary>加载失败（address 无对应资产）。不抛异常、不中断游戏。</summary>
        Failed = 2,
    }

    /// <summary>
    /// Addressables 风格的加载句柄。
    ///
    /// <para>【为什么不直接用 <c>UnityEngine.AddressableAssets.AsyncOperationHandle&lt;T&gt;</c>】</para>
    /// MRS.Core 当前未引用 <c>com.unity.addressables</c> 程序集（见 <c>DialogueRunner</c> 的同类决策）：
    /// 工程尚未搭建分组，提前给 Core 加包依赖属于过度设计。本句柄刻意复刻其公共表面
    /// （<c>Completed</c> 事件 / <c>Result</c> / <c>Status</c> / <c>Release</c>），
    /// 将来把底层换成真 Addressables 时，调用方代码几乎零改动——
    /// 只需把本类型替换为 <c>AsyncOperationHandle&lt;T&gt;</c>。
    ///
    /// <para>【当前底层】<c>Resources.Load</c> 同步取数，再于下一帧主线程派发 <c>Completed</c>，
    /// 因此调用方永远无法在同一同步调用内就拿到结果，行为与真异步一致。</para>
    /// </summary>
    public sealed class AssetLoadHandle<T> where T : UnityEngine.Object
    {
        /// <summary>加载到的资产；失败时为 null。</summary>
        public T Result { get; internal set; }

        /// <summary>加载状态。</summary>
        public AssetLoadStatus Status { get; internal set; } = AssetLoadStatus.None;

        /// <summary>是否已完成（成功或失败）。</summary>
        public bool IsDone => Status != AssetLoadStatus.None;

        /// <summary>结果是否可用（非 null）。</summary>
        public bool IsValid => Result != null;

        /// <summary>
        /// 对齐 Addressables：<c>handle.Completed += op =&gt; { if (op.Status == AssetLoadStatus.Succeeded) … }</c>。
        /// 必须在同一帧或下一帧内订阅——完成派发后会一次性触发，错过不再补发。
        /// </summary>
        public event Action<AssetLoadHandle<T>> Completed;

        internal void MarkComplete(T result)
        {
            Result = result;
            Status = result != null ? AssetLoadStatus.Succeeded : AssetLoadStatus.Failed;
            Completed?.Invoke(this);
        }

        /// <summary>对齐 Addressables 的 Release 习惯；同步实现无引用计数，空操作。</summary>
        public void Release() { }
    }

    /// <summary>
    /// 可寻址资产约定：资产自身携带稳定 address，供 <see cref="AssetProvider"/> 建立
    /// address→资产 索引。这样「丢一个新资产、填好 address 字段」即可被加载，
    /// 无需改任何加载代码（无缝扩展第 2 章等内容的机械基础）。
    ///
    /// <para>命名见 90-技术规范/04 §2：<c>game/…</c> 或 <c>mod.&lt;作者&gt;/…</c>。</para>
    /// </summary>
    public interface IAddressableAsset
    {
        /// <summary>稳定地址（字符串键）。留空时加载器用资产名兜底。</summary>
        string AssetAddress { get; }
    }

    /// <summary>
    /// 资产寻址器契约。对外只暴露 Addressables 风格的按 address 加载 API；
    /// 底层实现（当前为 Resources，将来为 Addressables）对调用方透明。
    /// </summary>
    public interface IAssetProvider
    {
        /// <summary>
        /// Addressables 风格异步加载。底层当前用 Resources 同步取数并在下一帧派发，
        /// 调用方用法与真 Addressables 一致：
        /// <c>var h = provider.LoadAssetAsync&lt;T&gt;(address); h.Completed += op =&gt; { … };</c>。
        /// 取不到返回 Failed 句柄，不抛异常（无惩罚性失败）。
        /// </summary>
        AssetLoadHandle<T> LoadAssetAsync<T>(string address) where T : UnityEngine.Object;

        /// <summary>
        /// 同步重载。当前阶段（未搭建 Addressables 分组）的主要加载通道：直接返回资产或 null。
        /// 地址解析逻辑与 <see cref="LoadAssetAsync{T}"/> 共用，将来切到 Addressables 时本方法内部换成同步等待即可。
        /// </summary>
        T LoadAsset<T>(string address) where T : UnityEngine.Object;

        /// <summary>
        /// 加载某类型全部资产（按 address 索引用）。图鉴库、整章配置批量加载用。
        /// </summary>
        T[] LoadAllAssets<T>() where T : UnityEngine.Object;
    }
}
