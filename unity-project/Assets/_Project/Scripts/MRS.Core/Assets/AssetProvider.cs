using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRS.Core.Assets
{
    /// <summary>
    /// 资产寻址器。统一按 address 字符串加载 <see cref="MRS.Core.Dialogue.DialogueGraph"/> /
    /// <see cref="MRS.Core.Codex.CodexEntry"/> / <see cref="MRS.Core.Chapter.ChapterSequenceConfig"/>
    /// 等核心数据资产。
    ///
    /// <para>【本阶段底层】Resources 扫描建索引 + Resources.Load 取数。不依赖
    /// <c>com.unity.addressables</c> 程序集（MRS.Core.asmdef 仅引用 Unity.InputSystem）。
    /// </para>
    ///
    /// 索引建立方式：对每个被请求类型，<c>Resources.LoadAll(type)</c> 取出全部实例，
    /// 实现 <see cref="IAddressableAsset"/> 的按 <see cref="IAddressableAsset.AssetAddress"/> 索引、
    /// 其余按资产名兜底；之后按 address O(1) 命中。缓存按类型建立，只在首次请求时扫描一次。</para>
    ///
    /// <para>【无缝扩展】第 2 章只需把新资产放进任意 Resources 目录并填好 address 字段
    /// （例：<c>game/dialogue/ch2</c>），本加载器下一次扫描即自动收录，调用方零代码改动。</para>
    ///
    /// <para>【无惩罚性失败】取不到返回 null / Failed 句柄并写告警，绝不抛异常或卡死。</para>
    ///
    /// <para>【Addressables 切换路径】将来分组落地后，把此处换成
    /// <c>Addressables.LoadAssetAsync</c> 即可，<see cref="AssetLoadHandle{T}"/> 替换为
    /// <c>AsyncOperationHandle&lt;T&gt;</c>，调用方（Chapter1Director / DialogueRunner / CodexLibrary）无需改动。</para>
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class AssetProvider : MonoBehaviour, IAssetProvider
    {
        private static AssetProvider s_instance;

        private readonly Dictionary<Type, Dictionary<string, UnityEngine.Object>> _index =
            new Dictionary<Type, Dictionary<string, UnityEngine.Object>>();
        private readonly HashSet<Type> _indexed = new HashSet<Type>();
        private readonly List<Action> _pendingFlush = new List<Action>();

        /// <summary>
        /// 唯一实例（惰性创建，常驻）。组件本身极轻：仅在 <see cref="LoadAssetAsync{T}"/> 派发
        /// 完成回调时需要一帧更新；同步消费者（LoadAsset / LoadAllAssets）并不需要它，
        /// 但若调用了 Instance 就会被创建——与 AudioManager 的常驻单例同源，无害。
        /// </summary>
        public static AssetProvider Instance
        {
            get
            {
                if (s_instance != null) return s_instance;
                var go = new GameObject("AssetProvider");
                go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor;
                s_instance = go.AddComponent<AssetProvider>();
                DontDestroyOnLoad(go);
                return s_instance;
            }
        }

        private void Update()
        {
            if (_pendingFlush.Count == 0) return;

            // 先拷贝后清空：避免回调里再发起异步加载导致本次迭代无限增长
            var batch = _pendingFlush.ToArray();
            _pendingFlush.Clear();
            foreach (var flush in batch) flush();
        }

        // ============ IAssetProvider ============

        /// <inheritdoc />
        public AssetLoadHandle<T> LoadAssetAsync<T>(string address) where T : UnityEngine.Object
        {
            var handle = new AssetLoadHandle<T>();
            _pendingFlush.Add(() => handle.MarkComplete(LoadAsset<T>(address)));
            return handle;
        }

        /// <inheritdoc />
        public T LoadAsset<T>(string address) where T : UnityEngine.Object
        {
            if (string.IsNullOrWhiteSpace(address)) return null;

            EnsureIndexed(typeof(T));
            string key = address.Trim();

            if (_index.TryGetValue(typeof(T), out var table) && table.TryGetValue(key, out var found))
                return found as T;

            // 兜底：address 恰好也是 Resources 路径时直接取（向后兼容既有命名）
            return Resources.Load<T>(key);
        }

        /// <inheritdoc />
        public T[] LoadAllAssets<T>() where T : UnityEngine.Object
        {
            EnsureIndexed(typeof(T));
            if (_index.TryGetValue(typeof(T), out var table))
            {
                var arr = new T[table.Count];
                int i = 0;
                foreach (var o in table.Values)
                    if (o is T t) arr[i++] = t;
                if (i == arr.Length) return arr;

                var trimmed = new T[i];
                Array.Copy(arr, trimmed, i);
                return trimmed;
            }

            return Resources.LoadAll<T>("");
        }

        // ============ 索引 ============

        private void EnsureIndexed(Type t)
        {
            if (_indexed.Contains(t)) return;
            _indexed.Add(t);

            var table = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);

            // Resources.LoadAll("", Type) 取出所有 Resources 目录下的该类型实例（含任意子目录）。
            var all = Resources.LoadAll("", t);
            foreach (var asset in all)
            {
                if (asset == null) continue;

                string addr = (asset is IAddressableAsset aa && !string.IsNullOrWhiteSpace(aa.AssetAddress))
                    ? aa.AssetAddress.Trim()
                    : asset.name;
                if (string.IsNullOrWhiteSpace(addr)) continue;

                if (!table.ContainsKey(addr)) table[addr] = asset;
                else
                    Debug.LogWarning(
                        $"[AssetProvider] address 重复：「{addr}」（{asset.name} 与 {table[addr].name}），后者被忽略。");
            }

            _index[t] = table;
        }
    }
}
