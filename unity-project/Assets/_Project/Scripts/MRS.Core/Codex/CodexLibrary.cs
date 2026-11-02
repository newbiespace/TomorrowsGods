using System.Collections.Generic;
using System.Linq;
using MRS.Core.Assets;
using UnityEngine;
using MRS.Core.Save;

namespace MRS.Core.Codex
{
    /// <summary>
    /// 图鉴条目注册表（运行时查询入口）。
    ///
    /// 【加载策略】经 <see cref="MRS.Core.Assets.AssetProvider"/> 按 address 一次性加载全部
    /// <see cref="CodexEntry"/>（任意 Resources 子目录、实现 <c>IAddressableAsset</c> 即被收录）。
    /// 这是 Addressables 之前的过渡方案：底层仍为 Resources 扫描，但对外接口已 Addressables 化，
    /// 将来把 <see cref="AssetProvider"/> 换成真 Addressables 时本类与 UI 零改动。
    ///
    /// 【防御】<see cref="GetUnlockedEntries"/> 遇到「存档里有 id、库里没定义」的情况，
    /// 返回占位条目而不是抛异常 —— 图鉴是内容层，绝不能因为一条脏数据把书页弄崩。
    /// </summary>
    public static class CodexLibrary
    {
        private static List<CodexEntry> _all;
        private static Dictionary<string, CodexEntry> _byId;

        public static IReadOnlyList<CodexEntry> All
        {
            get { Ensure(); return _all; }
        }

        public static int TotalCount
        {
            get { Ensure(); return _all.Count; }
        }

        private static void Ensure()
        {
            if (_all != null) return;
            Reload();
        }

        /// <summary>经 AssetProvider 重新扫描全部 CodexEntry（按 address 收录，覆盖任意 Resources 子目录）。</summary>
        public static void Reload()
        {
            var loaded = AssetProvider.Instance.LoadAllAssets<CodexEntry>();
            _all = new List<CodexEntry>(loaded);
            _byId = new Dictionary<string, CodexEntry>();
            foreach (var e in _all)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.id)) continue;
                if (!_byId.ContainsKey(e.id)) _byId[e.id] = e;
                else Debug.LogWarning($"[Codex] 图鉴 id 重复：{e.id}（取第一个定义）");
            }
        }

        public static CodexEntry Get(string id)
        {
            Ensure();
            return (id != null && _byId.TryGetValue(id, out var e)) ? e : null;
        }

        public static bool IsUnlocked(SaveData data, string id)
            => data?.unlockedCodex != null && data.unlockedCodex.Contains(id);

        /// <summary>
        /// 取已解锁条目（按存档记录顺序）。id 无对应定义时补占位条目，绝不抛异常。
        /// </summary>
        public static List<CodexEntry> GetUnlockedEntries(SaveData data)
        {
            Ensure();
            var result = new List<CodexEntry>();
            if (data?.unlockedCodex == null) return result;

            foreach (var id in data.unlockedCodex)
            {
                var e = Get(id);
                result.Add(e != null ? e : MakeUnknown(id));
            }
            return result;
        }

        /// <summary>库内已解锁条目数（用于顶部进度）。</summary>
        public static int CountUnlocked(SaveData data)
        {
            Ensure();
            if (data?.unlockedCodex == null) return 0;
            int n = 0;
            foreach (var id in data.unlockedCodex)
                if (_byId.ContainsKey(id)) n++;
            return n;
        }

        private static CodexEntry MakeUnknown(string id)
        {
            // 运行时实例，非持久化资产
            var e = ScriptableObject.CreateInstance<CodexEntry>();
            e.id = id ?? string.Empty;
            e.title = "未知条目";
            e.body = $"（id: {id}）未在图鉴库中定义。请补一条 CodexEntry 资产并填好 id。";
            e.category = CodexCategory.Ledger;
            e.isUnknown = true;
            return e;
        }
    }
}
