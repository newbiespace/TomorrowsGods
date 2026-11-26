using System;
using System.Collections.Generic;

namespace MRS.Core.Save
{
    /// <summary>
    /// 存档迁移登记表（纯逻辑，可单测）。
    ///
    /// 【为什么从 SaveSystem 里抽出来】
    /// 原迁移链写在 <see cref="SaveSystem"/> 的私有方法里，只有构造出 MonoBehaviour、
    /// 还得绕过 Awake 才能驱动 —— 单测几乎无法直接触达。把"从 vN 一路迁到当前版本"
    /// 这段纯数据变换挪到独立的静态类后，EditMode 测试可以：
    ///   var d = new SaveData { schemaVersion = 1, playerName = null, ... };
    ///   SaveMigrations.Migrate(d, dict, SaveData.CURRENT_SCHEMA_VERSION);
    /// 直接断言 null 字段是否被补全，无需任何 MonoBehaviour 或反射。
    ///
    /// 行为与原实现逐字一致：SaveSystem 现在只是把登记与迁移委托给本类，
    /// 多一层间接，但换来"改崩旧存档"能被测试兜住。
    /// </summary>
    public static class SaveMigrations
    {
        /// <summary>当前目标版本。与 <see cref="SaveData.CURRENT_SCHEMA_VERSION"/> 保持一致。</summary>
        public const int CurrentSchemaVersion = SaveData.CURRENT_SCHEMA_VERSION;

        /// <summary>
        /// 登记全部内置迁移器。键为「从哪个版本迁出」，值为迁移动作。
        /// 与 <see cref="SaveSystem.RegisterBuiltinMigrators"/> 原逻辑逐字一致。
        /// </summary>
        public static void RegisterBuiltins(Dictionary<int, Action<SaveData>> migrators)
        {
            if (migrators == null) throw new ArgumentNullException(nameof(migrators));

            // v1 → v2：六个新字段（isInsideFragment / fragmentId / fragmentEntryAnchor
            // / playerName / playerPronoun / avatarId）+ dust 全部补默认值。
            // 字段定义见 SaveData 的版本沿革注释；结构表见
            // docs/90-技术规范/01-数据字典与命名总表.md。
            //
            // 【迁移链是链式的】v2 → v3 将来只需再 RegisterBuiltins 里追加 RegisterMigrator(2, ...)。
            // 所以"越晚迁移、老存档越多、成本越高"的直觉是错的 ——
            // 迁移器每个版本只写一次，与存量存档数量无关。
            migrators[1] = d =>
            {
                // v1 → v2：六个新字段全部补上 v1 老存档应有的默认值。
                //
                // 【为什么必须显式赋 string / List 的默认值】
                // JsonUtility.FromJson 对"JSON 里不存在"的字段不是保留声明时的初值，
                // 而是直接留类型默认值：string → null、List → null。
                // 不补的话，老存档读进来后 playerName 是 null —— 读档本身会成功，
                // 但随后任何字符串操作（哪怕只是拼接）都 NullReferenceException。
                // 这种"读档成功之后才炸"的故障最难定位，必须在迁移层堵死。
                d.isInsideFragment = false;
                d.fragmentId ??= "";
                d.fragmentEntryAnchor ??= "";
                d.playerName ??= "";
                d.playerPronoun ??= "";
                d.avatarId ??= "";
                d.dust = 0;

                // 上面这些是新字段；下面这些 v1 就有，但同样可能是 null ——
                // 老存档可能来自手改、半路写入或更早的残缺结构。
                // 版本号是 1 不代表字段一定齐全，迁移器要按"数据不可信"来写。
                d.unlockedCodex ??= new List<string>();
                d.resolvedKnots ??= new List<string>();
                d.diary ??= new List<SaveData.DiaryEntry>();
                d.relations ??= new Dictionary<string, int>();
                if (d.chapterId == null) d.chapterId = "";
                if (d.areaId == null) d.areaId = "";
            };

            // v2 → v3：新增 chapterStepId（章节流程步骤 id）。
            //
            // 【为什么补空串而不是给它一个"默认步骤"】
            // v2 老档（如 C-12-R3 的 save_1.json / save_auto.json）里根本没有这个字段，
            // JsonUtility 反序列化后 chapterStepId 为 null。若回填某个具体 stepId
            // （如 surface_chat），读档时桥接层会把它当成有效进度恢复，把已经通关到
            // finale 的玩家硬生生打回第一章开头 —— 这正是本轮要防的"误重置"。
            // 回填空串后，Apply 侧按"空=不覆盖运行时进度"处理，老档行为保持原样。
            migrators[2] = d =>
            {
                if (d.chapterStepId == null) d.chapterStepId = "";
                // 防御性补齐：v2 存档若被外部编辑删掉 resolvedKnots 键，
                // 老迁移器只补 null 的那批，这里与 EnsureCollections 保持一致。
                d.resolvedKnots ??= new List<string>();
            };
        }

        /// <summary>
        /// 把 <paramref name="data"/> 从它当前的 <c>schemaVersion</c> 一路迁移到 <paramref name="targetVersion"/>。
        /// 已是最新版本（或更高）则直接返回，不做任何改动。
        ///
        /// 【缺失迁移器不抛异常】若某个中间版本没有登记迁移器，此处只打警告并继续，
        /// 把 schemaVersion 推进到目标 —— 这样"漏登一个迁移器"最坏只是字段没补全，
        /// 而不是让整条读档链路崩溃。测试可据此锁定"降级而非崩溃"的不变量。
        /// </summary>
        public static void Migrate(SaveData data, Dictionary<int, Action<SaveData>> migrators, int targetVersion)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.schemaVersion >= targetVersion) return;

            int from = data.schemaVersion;
            while (from < targetVersion)
            {
                if (migrators != null && migrators.TryGetValue(from, out var migrate))
                {
                    migrate(data);
                }
                else
                {
                    // 与 SaveSystem.Migrate 原行为一致：缺迁移器只警告，不中断。
                    UnityEngine.Debug.LogWarning(
                        $"[SaveMigrations] 缺少 {from} → {from + 1} 的迁移器，" +
                        "该版本存档可能不完整。");
                }
                from++;
            }
            data.schemaVersion = targetVersion;
        }
    }
}
