using UnityEngine;

namespace MRS.Core
{
    /// <summary>
    /// Steamworks 接入预留壳子。
    ///
    /// 所有 Steam 相关调用都收口到这两个静态接口，业务层（章节导演、存档系统）只调用它们，
    /// 不直接接触任何第三方 Steamworks 包（Facepunch.Steamworks / Steamworks.NET）的具体类型。
    ///
    /// 【当前为预留态，绝不依赖第三方包】
    /// 未定义 STEAMWORKS 脚本符号时，两个接口都是空操作（仅打 Log），
    /// 编译与运行都不引用任何 Steamworks 程序集，保证"没导入包"的工程也能零报错构建。
    ///
    /// 【将来接入真实 Steam 的步骤】
    ///   1) 在 Player Settings 的 Scripting Define Symbols（或 csc.rsp）里加上 STEAMWORKS；
    ///   2) 在 #if STEAMWORKS 分支里补真实 API 调用（SteamUserStats / SteamRemoteStorage），
    ///      业务层（Chapter1Director、SaveSystem）的代码无需任何改动。
    /// </summary>
    public static class SteamManager
    {
        /// <summary>
        /// 解锁一个成就。id 与 Steamworks 后台定义的成就 API 名一致。
        /// 示例触点：第一章共鸣对决打赢 → UnlockAchievement("CH1_RESONATED")。
        /// </summary>
        public static void UnlockAchievement(string id)
        {
#if STEAMWORKS
            // TODO: 接入真实实现，例如（以 Facepunch 为例）：
            //   if (SteamClient.IsValid && SteamUserStats.SetAchievement(id))
            //       SteamUserStats.StoreStats();
#else
            Debug.Log($"[SteamManager][预留] UnlockAchievement({id}) —— 未接入 Steamworks，跳过。");
#endif
        }

        /// <summary>
        /// 把当前进度同步到 Steam 云存档。
        /// 每次 SaveSystem 存盘成功后都会调用——接入真实实现后，这里就是云存档的上传点。
        /// </summary>
        public static void SyncCloudSave()
        {
#if STEAMWORKS
            // TODO: 接入真实实现，例如用 SteamRemoteStorage.FileWriteAsync / FileWrite：
            //   var json = SaveSystem.Instance.Current.ToCloudJson();
            //   SteamRemoteStorage.FileWrite("cloud_save.json", json);
#else
            Debug.Log("[SteamManager][预留] SyncCloudSave() —— 未接入 Steamworks，跳过。");
#endif
        }
    }
}
