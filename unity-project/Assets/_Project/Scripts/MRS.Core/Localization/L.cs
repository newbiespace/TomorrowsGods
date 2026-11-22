using System;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace MRS.Core
{
    /// <summary>
    /// 本地化壳子（任务 J · 多语言预留）。
    ///
    /// 所有面向玩家的文案都从 <see cref="Get"/> 取，不要再在业务代码里硬编码中文字符串——
    /// 这样未来接 Unity Localization 包时，只需在内部把"直接返回 fallback"换成"查翻译表"，
    /// 所有调用点零改动。
    ///
    /// 【当前实现：Unity Localization 最小闭环（试点）】
    /// 查 <c>Game</c> String Table（zh-CN）：命中返回译文，任何失败路径一律返回 fallback（即中文原文）。
    /// 失败路径包括：key 为空、Localization 未初始化、表尚未加载、条目缺失、译文为空、任何异常。
    /// 因此中文游戏可用性不依赖包状态——包未就绪时表现与旧的占位实现完全一致。
    ///
    /// 【非阻塞纪律】
    /// 不调用会同步阻塞等待 Addressables 的 API（如 <c>GetTable</c> 的同步加载）。
    /// 表经 <c>GetTableAsync</c> 异步加载：该方法内部按 (locale, table) 缓存操作句柄，
    /// 重复轮询只做字典查找，不会重复分配；未加载完成时本类直接回退，由显示调用方自然重试。
    /// 初始化完成、表加载完成后缓存 <see cref="StringTable"/> 引用，之后为纯字典查询。
    ///
    /// 【签名纪律】<see cref="Get"/> 签名保持不变：调用方永远传中文原文作 fallback，
    /// 逻辑层（条件、speaker 判断、存档）不经本类。
    /// </summary>
    public static class L
    {
        /// <summary>试点 String Table Collection 名。所有 Key 共用一张表，避免调用方关心表名。</summary>
        private const string TableName = "Game";

        /// <summary>表加载成功后的缓存引用；null 表示尚未就绪（每次调用重新轮询）。</summary>
        private static StringTable _cachedTable;

        /// <summary>
        /// 取 key 的本地化文本。
        /// 命中翻译表则返回译文；未命中 / 未就绪 / 异常一律返回 fallback（当前中文原文）。
        /// </summary>
        /// <param name="key">文案键，全工程唯一（如 "DLG_CH1_XIAOMAN_008" / "UI_CH1_HINT_INTERACT"）。</param>
        /// <param name="fallback">缺省文案（通常是中文原文）。为空时直接返回空。</param>
        public static string Get(string key, string fallback)
        {
            if (string.IsNullOrWhiteSpace(key)) return fallback ?? string.Empty;
            if (string.IsNullOrEmpty(fallback)) return fallback;

            try
            {
                var table = TryGetLoadedTable();
                if (table == null) return fallback;

                var entry = table.GetEntry(key);
                if (entry == null) return fallback;

                var value = entry.LocalizedValue;
                return string.IsNullOrEmpty(value) ? fallback : value;
            }
            catch (Exception)
            {
                // 【红线：本地化绝不影响游戏可用性】任何包级失败都静默回退中文。
                return fallback;
            }
        }

        /// <summary>
        /// 取已加载的 zh-CN 表；未初始化 / 未加载完成时返回 null（调用方回退）。
        /// 只检查 IsDone，绝不等待——加载由 Localization 初始化与异步操作自然推进。
        /// </summary>
        private static StringTable TryGetLoadedTable()
        {
            if (_cachedTable != null) return _cachedTable;

            // 初始化未完成即回退：保证不会出现空白 UI，也不会阻塞主线程。
            var init = LocalizationSettings.InitializationOperation;
            if (!init.IsValid() || !init.IsDone) return null;

            // GetTableAsync 内部按 (locale, table) 缓存句柄：重复轮询零分配，非阻塞。
            var op = LocalizationSettings.StringDatabase.GetTableAsync(TableName);
            if (!op.IsValid() || !op.IsDone) return null;

            var table = op.Result;
            if (table != null) _cachedTable = table;
            return table;
        }
    }
}
