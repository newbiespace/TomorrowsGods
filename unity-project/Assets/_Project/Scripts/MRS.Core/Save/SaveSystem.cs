using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using MRS.Core.World;

namespace MRS.Core.Save
{
    /// <summary>
    /// 存档数据结构。
    ///
    /// 【设计原则：宁可字段冗余，也不要在存档里存对象引用】
    /// 存 id 字符串而非 ScriptableObject 引用 —— 这样美术重做资产不会让老存档失效。
    /// </summary>
    [Serializable]
    public class SaveData
    {
        /// <summary>
        /// 当前存档结构版本。**每次修改 SaveData 字段都必须 +1**，
        /// 并在 SaveSystem.RegisterMigrator 中补上对应迁移动作。
        ///
        /// 不加版本号的后果：老存档在加载时静默丢字段，玩家的进度凭空消失。
        ///
        /// 【版本沿革】
        ///   v1：初版。五维、图鉴、关系、日记。
        ///   v2：追加六个字段 —— isInsideFragment / fragmentId / fragmentEntryAnchor
        ///       （碎片世界位置还原）、playerName / playerPronoun / avatarId（主角自定义）、
        ///       dust（心尘）。迁移器见 RegisterBuiltinMigrators。
        ///   v3：追加 chapterStepId —— 章节流程当前步骤 id。此前进度只存于
        ///       Chapter1Director 的静态字段，退出进程即丢失；入档后读档可恢复到原步骤。
        ///       旧档（v1/v2）回填空串，由桥接层按"空=不覆盖运行时进度"安全回退。
        /// </summary>
        public const int CURRENT_SCHEMA_VERSION = 3;

        /// <summary>Schema 版本号。每次结构变化必须 +1，并补一个迁移器。</summary>
        public int schemaVersion = CURRENT_SCHEMA_VERSION;

        /// <summary>真实世界时间戳（UTC 存档用）。</summary>
        public long savedAtUnix;

        /// <summary>游戏内天数。日记系统按此排序。</summary>
        public int gameDay;

        /// <summary>当前章节 id。</summary>
        public string chapterId = "";

        /// <summary>
        /// 章节流程当前步骤 id（v3）。与 Chapter1Director 的静态 s_stepId 对应：
        /// 写档时由 SaveStateBridge 收集，读档时由它恢复到章节导演。
        /// 空串 = 旧档或尚未开始，读档时按"不覆盖运行时进度"安全回退，
        /// 避免把已完成第一章的玩家错误重置回 surface_chat。
        /// </summary>
        public string chapterStepId = "";

        /// <summary>当前世界层：0=现实 1=映界。存 int 而非 enum，避免枚举值变动破坏存档。</summary>
        public int currentLayer;

        /// <summary>
        /// 玩家是否在碎片世界内部（L3）。
        /// v1 无法表达"在碎片世界里存档"这件事，读档只能回到碎片入口。
        /// </summary>
        public bool isInsideFragment;

        /// <summary>所在碎片世界的 id。空串 = 不在任何碎片内。</summary>
        public string fragmentId = "";

        /// <summary>进入该碎片时所经入口的锚点 id，用于退出时落到正确位置。</summary>
        public string fragmentEntryAnchor = "";

        /// <summary>玩家位置（按区域 id + 局部坐标存，避免场景改动导致坐标失效）。</summary>
        public string areaId = "";
        public float playerX;
        public float playerY;

        /// <summary>
        /// 主角自定义（v2）。三个字段都给足默认值：
        /// 现在还没有取名 UI，但存档结构必须先就位，否则第 2 章加 UI 时又要动 Schema。
        /// </summary>
        public string playerName = "";
        public string playerPronoun = "";
        public string avatarId = "";

        /// <summary>五维心灵属性（0-100）。</summary>
        public int courage;
        public int tenderness;
        public int knowledge;
        public int protection;
        public int childlike;

        /// <summary>
        /// 心尘（0..dustMax）。在映界停留时累积，满则自然醒来 —— 数值源见 DustSystem。
        /// 存整数而非浮点：浮点存档在不同平台上反序列化会有微小差异，
        /// 而这是个"到阈值就触发"的量，差一点会导致行为不一致。
        /// </summary>
        public int dust;

        /// <summary>已解锁的图鉴/手账条目 id 列表。</summary>
        public List<string> unlockedCodex = new List<string>();

        /// <summary>已完成共鸣对决的心结 id。</summary>
        public List<string> resolvedKnots = new List<string>();

        /// <summary>NPC 关系值，key 为 npcId。</summary>
        public Dictionary<string, int> relations = new Dictionary<string, int>();

        /// <summary>日记条目。每条一句话 + 心境。通关后合成「你的一生」。</summary>
        public List<DiaryEntry> diary = new List<DiaryEntry>();

        [Serializable]
        public struct DiaryEntry
        {
            public int day;
            public string text;
            public string mood;
        }

        public int GetHeartDimension(int index)
        {
            switch (index)
            {
                case 0: return courage;
                case 1: return tenderness;
                case 2: return knowledge;
                case 3: return protection;
                case 4: return childlike;
                default: return 0;
            }
        }

        public void SetHeartDimension(int index, int value)
        {
            switch (index)
            {
                case 0: courage = value; break;
                case 1: tenderness = value; break;
                case 2: knowledge = value; break;
                case 3: protection = value; break;
                case 4: childlike = value; break;
            }
        }

        /// <summary>
        /// 在现有值上增减五维属性，并夹在 [0, 100] 区间。
        /// 供 DialogueRunner 应用选项奖励（如 childlike:+2）调用。
        /// </summary>
        public void AddHeartDimension(int index, int delta)
        {
            int next = GetHeartDimension(index) + delta;
            next = Mathf.Clamp(next, 0, 100);
            SetHeartDimension(index, next);
        }
    }

    /// <summary>
    /// 存档系统。JSON + Schema 版本 + 迁移器链。
    ///
    /// 【为什么用 JSON 而不是二进制】
    /// 一个人开发时，可读的存档能在出问题时直接打开看。
    /// 二进制存档一旦损坏，排查成本极高。
    ///
    /// 【迁移链是必须的】
    /// 项目会持续 1-2 年，期间数据结构一定会变。
    /// 没有迁移链 = 每次改字段都把老玩家存档弄坏一次。
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        public static SaveSystem Instance { get; private set; }

        [Header("存档设置")]
        [Tooltip("自动存档间隔（秒）。0 = 关闭自动存档")]
        [SerializeField] private float autoSaveInterval = 120f;

        [Tooltip("存档槽位数量上限。0 或负数按 1 兜底 —— 否则没有任何槽位可用，整个存档系统会静默失效")]
        [SerializeField] private int maxSlots = 3;

        private float _autoSaveTimer;
        private readonly Dictionary<int, Action<SaveData>> _migrators
            = new Dictionary<int, Action<SaveData>>();

        public SaveData Current { get; private set; } = new SaveData();

        /// <summary>
        /// 新游戏初始化：只把内存中的 Current 换成全新 SaveData，不删档、不写盘。
        ///
        /// 【TG-DEV-08】开局控制器需要「开始新游戏」与「继续游戏」有明确的内存状态边界，
        /// 但不能因此覆盖玩家既有槽位。真正的写盘仍只发生在玩家确认自定义或游戏自身 AutoSave。
        /// </summary>
        public void PrepareNewGame()
        {
            Current = new SaveData();
        }

        /// <summary>
        /// 可用槽位数量上限，合法下标为 <c>0..MaxSlots-1</c>。
        ///
        /// 【为什么对 Inspector 输入做兜底】
        /// 若有人把 maxSlots 拖成 0 或负数，按原样用会导致没有任何槽位合法，
        /// 存档系统整体失效 —— 而这类失效是静默的：玩家以为存了，其实一次都没写成。
        /// 按 1 兜底至少保证槽位 0 永远可用。
        /// </summary>
        public int MaxSlots => Mathf.Max(1, maxSlots);

        /// <summary>
        /// 自动存档槽位下标。恒等于 <see cref="MaxSlots"/> —— 手动槽位是 0..MaxSlots-1，
        /// 取 MaxSlots 天然不会和任何一个手动槽位撞车，无需额外常量。
        /// </summary>
        public int AutoSlotIndex => MaxSlots;

        /// <summary>
        /// 运行时调整自动存档间隔（秒）。0 = 关闭。
        ///
        /// 【TG-DEV-09】主菜单停留期间必须暂停自动存档，否则玩家在菜单里等待超过默认间隔时，
        /// 一份尚未开始游戏的空 Current 会写进自动槽；进入正式场景前再恢复默认间隔。
        /// </summary>
        public void SetAutoSaveInterval(float seconds)
        {
            autoSaveInterval = Mathf.Max(0f, seconds);
            _autoSaveTimer = 0f;
        }

        /// <summary>
        /// 槽位下标是否合法。<c>maxSlots</c> 这个字段存在的全部意义就是这道防线：
        /// 没有它，<c>Save(99)</c> 会真的写出一个 <c>save_99.json</c>。
        /// 自动槽位额外放行 —— 它不在手动区间内，但同样是合法目标。
        /// </summary>
        private bool IsValidSlot(int slot) =>
            (slot >= 0 && slot < MaxSlots) || slot == AutoSlotIndex;

        // ===== 存档事件（供 UI 反馈层订阅）=====
        // 用事件而不是让 UI 轮询文件：轮询会在每次打开菜单时读 4 次盘，
        // 而事件让「自动存档中…」这种瞬时提示有精确的起止点。

        /// <summary>写盘前触发。桥接层在此时把玩家位置、章节等实时状态灌进 <see cref="Current"/>。</summary>
        public event Action<SaveData> OnBeforeSave;

        /// <summary>读档成功后触发。桥接层在此时把数据应用回场景（传送玩家、切世界层）。</summary>
        public event Action<SaveData> OnAfterLoad;

        /// <summary>存档结束。参数：槽位、是否成功。</summary>
        public event Action<int, bool> OnSaved;

        /// <summary>读档结束。参数：槽位、是否成功。</summary>
        public event Action<int, bool> OnLoaded;

        /// <summary>槽位被删除。</summary>
        public event Action<int> OnSlotDeleted;

        /// <summary>自动存档即将开始。用于显示「自动存档中…」——它必须在写盘之前亮起。</summary>
        public event Action OnAutoSaveStarting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            // ===== 实例唯一性（v3）=====
            // Setup 脚本在【每一个】场景里都 new 一个 SaveSystem 组件；正式单例靠
            // DontDestroyOnLoad 跨场景存活。若不处理，第二个及以后的实例虽抢不到 Instance，
            // 却仍是 enabled 的，其 Update 定时器 (autoSaveInterval=120s) 会照样触发
            // AutoSave()，用它那份从未被 SaveStateBridge 桥接的空 Current 覆盖 save_auto.json
            // ——这正是 C-13 专题 C 定位的"自动存档字段全空"根因。
            if (Instance != null && Instance != this)
            {
                // ① 立即禁用：当场掐断 Update 定时器，杜绝非权威实例写盘（同步生效，
                //    不依赖 Destroy 的帧末延迟）。这是"只允许权威实例自动保存"的核心。
                enabled = false;

                // ② 再延迟销毁组件本体：让场景里被 SetRef 注入的本地引用在帧末变成
                //    Unity 假 null，从而触发 DialogueRunner.Save 的既有 fallback
                //    (saveSystem != null ? ... : SaveSystem.Instance)，把日记/五维写入
                //    统一收敛到权威实例。销毁的是"组件"而非整个 GameObject，避免
                //    连带删掉容器物体上的其它系统组件。
                // ③ 不注册事件、不接管 SaveRequest、不碰 Instance —— 下面所有初始化
                //    只对正式单例执行一次。OnDestroy 里也有 Instance == this 守卫，
                //    因此销毁重复实例不会清掉正式单例。
#if UNITY_EDITOR
                // EditMode 测试里 Object.Destroy 会警告且延迟到帧末（无帧推进），
                // 立即销毁才能稳定断言；运行时走常规延迟销毁，确保本帧引用仍可用。
                if (!Application.isPlaying) DestroyImmediate(this);
                else Destroy(this);
#else
                Destroy(this);
#endif
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            RegisterBuiltinMigrators();

            // 注册到 WorldStateDirector，避免 Core 反向依赖
            WorldStateDirector.SaveRequest = AutoSave;
        }

        private static string _slotRootOverrideForTests;

        /// <summary>
        /// 仅供自动化测试：把存档根目录重定向到隔离的临时目录。
        /// 生产代码禁止调用；传 null 恢复默认的 Application.persistentDataPath。
        /// 用途：让 T1~T7 的 Save/Load 往返不触碰真实玩家存档（见测试设施约束）。
        ///
        /// TG-DEV-05：setter 不再是露天自动属性。任何非 null 值必须通过
        /// <see cref="SavePathPolicy.TryValidateIsolationRoot"/> 的 fail-closed 校验；
        /// 非法值立即抛异常并保持原值，绝不静默回退到真实存档目录。
        /// 非 Editor 构建完全禁止设置覆盖，避免测试状态泄漏进普通游戏运行流程。
        /// </summary>
        public static string SlotRootOverrideForTests
        {
            get { return _slotRootOverrideForTests; }
            set
            {
                if (value == null)
                {
                    _slotRootOverrideForTests = null;
                    return;
                }
#if UNITY_EDITOR
                string normalized;
                string reason;
                if (!SavePathPolicy.TryValidateIsolationRoot(value, out normalized, out reason))
                {
                    string message = "[Save] 拒绝测试存档覆盖路径（" + reason + "）：" + value
                        + "。覆盖根必须是系统临时目录内、已存在、无重解析点的子目录，"
                        + "且不得指向真实存档或项目源码。";
                    Debug.LogError(message);
                    throw new ArgumentException(message, "value");
                }
                _slotRootOverrideForTests = normalized;
#else
                Debug.LogError("[Save] 非 Editor 构建禁止设置存档覆盖路径，拒绝：" + value);
                throw new InvalidOperationException("非 Editor 构建禁止设置存档覆盖路径。");
#endif
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (autoSaveInterval <= 0f) return;
            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= autoSaveInterval)
            {
                _autoSaveTimer = 0f;
                AutoSave();
            }
        }

        /// <summary>
        /// 解析槽位写盘路径。覆盖根存在时逐次复核其安全状态（防 TOCTOU）：
        /// 一旦目录被删除或替换成重解析点，立即拒绝，绝不回退到真实存档目录。
        /// </summary>
        private bool TryGetSlotPath(int slot, out string path)
        {
            path = null;
            // 自动槽位单独一个文件名：玩家在资源管理器里找存档时，
            // 一眼能分清「我自己存的」和「系统帮我存的」。
            string fileName = slot == AutoSlotIndex ? "save_auto.json" : $"save_{slot}.json";
            string root = _slotRootOverrideForTests;
            if (root != null)
            {
                string normalized;
                string reason;
                if (!SavePathPolicy.TryValidateIsolationRoot(root, out normalized, out reason))
                {
                    Debug.LogError("[Save] 存档覆盖根安全校验失败，拒绝本次 I/O（不回退真实存档）：" + reason);
                    return false;
                }
                root = normalized;
            }
            else
            {
                root = Application.persistentDataPath;
            }
            path = Path.Combine(root, fileName);
            return true;
        }

        /// <summary>存档到指定槽位。</summary>
        public bool Save(int slot = 0)
        {
            if (!IsValidSlot(slot))
            {
                Debug.LogError(
                    $"[Save] 无法存档：槽位 {slot} 超出范围 0~{MaxSlots - 1}。" +
                    "请检查 SaveSystem 的 maxSlots。");
                return false;
            }

            try
            {
                // TG-DEV-05：先复核目标根路径再触发任何副作用；失败即拒绝，绝不回退真实存档。
                string path;
                if (!TryGetSlotPath(slot, out path))
                {
                    Debug.LogError($"[Save] 槽位 {slot} 目标路径安全校验失败，拒绝存档。");
                    OnSaved?.Invoke(slot, false);
                    return false;
                }

                // 先让桥接层把实时状态灌进来，再写时间戳 —— 顺序反了会把上一帧的位置写进档
                OnBeforeSave?.Invoke(Current);
                EnsureCollections(Current);

                Current.savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                Current.schemaVersion = SaveData.CURRENT_SCHEMA_VERSION;

                string json = JsonUtility.ToJson(Current, prettyPrint: true);
                File.WriteAllText(path, json);
                Debug.Log($"[Save] 已存档到槽位 {slot}（第 {Current.gameDay} 天）");
                OnSaved?.Invoke(slot, true);
                // 预留：每次存盘成功后同步 Steam 云存档（未接入 Steamworks 时仅 Log，零开销）。
                SteamManager.SyncCloudSave();
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Save] 存档失败：{e.Message}");
                OnSaved?.Invoke(slot, false);
                return false;
            }
        }

        /// <summary>
        /// 自动存档：写进自动槽位，不覆盖玩家的手动存档。
        ///
        /// 【为什么不再写 lastSlot】
        /// 原实现把自动存档写到玩家最近用过的手动槽位 —— 一次层间过渡就能把
        /// 玩家精心保留的进度盖掉，而玩家完全不知情。自动存档必须是独立的那一格。
        /// </summary>
        public void AutoSave()
        {
            // 权威守卫（v3）：Awake 已禁用重复实例的 Update，这里再堵住"外部直接调用"的路径。
            // 非权威实例的 Current 从未被桥接，写出只会污染 save_auto.json，直接拒绝。
            if (Instance != null && Instance != this) return;
            OnAutoSaveStarting?.Invoke();
            Save(AutoSlotIndex);
        }

        /// <summary>
        /// 场景切换完成后重放一次 OnAfterLoad，让目标场景的桥接层应用同一份已读数据。
        ///
        /// 【TG-DEV-09】继续游戏在主菜单完成 Load(0)，此时目标场景的 SaveStateBridge 尚未订阅；
        /// 若不重放，玩家位置与世界层恢复会丢失。只广播事件，不读盘、不写盘、不改 Current。
        /// </summary>
        public void ReapplyLoadedStateForScene()
        {
            if (Current != null) OnAfterLoad?.Invoke(Current);
        }

        public bool Load(int slot = 0)
        {
            if (!IsValidSlot(slot))
            {
                Debug.LogError(
                    $"[Save] 无法读档：槽位 {slot} 超出范围 0~{MaxSlots - 1}。" +
                    "请检查 SaveSystem 的 maxSlots。");
                return false;
            }

            string path;
            if (!TryGetSlotPath(slot, out path))
            {
                Debug.LogError($"[Save] 槽位 {slot} 目标路径安全校验失败，拒绝读档。");
                OnLoaded?.Invoke(slot, false);
                return false;
            }
            if (!File.Exists(path))
            {
                Debug.Log($"[Save] 槽位 {slot} 没有存档");
                return false;
            }

            try
            {
                string json = File.ReadAllText(path);
                var data = JsonUtility.FromJson<SaveData>(json);
                if (data == null) return false;

                Migrate(data);
                Current = data;
                lastSlot = slot == AutoSlotIndex ? lastSlot : slot;

                // JsonUtility 不会序列化 Dictionary，relations 反序列化后必然是 null；
                // List 字段在存档被外部编辑过时也可能是 null。不补齐就会在后续写入时炸空引用。
                EnsureCollections(Current);

                Debug.Log($"[Save] 已读取槽位 {slot}");
                OnAfterLoad?.Invoke(Current);
                OnLoaded?.Invoke(slot, true);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Save] 读档失败：{e.Message}");
                OnLoaded?.Invoke(slot, false);
                return false;
            }
        }

        /// <summary>
        /// 只读地取一份槽位数据，<b>不改变</b> <see cref="Current"/>。
        /// UI 列槽位信息时用它 —— 若用 Load 来预览，预览动作本身就把进度改了。
        /// </summary>
        public SaveData Peek(int slot)
        {
            if (!IsValidSlot(slot)) return null;

            string path;
            if (!TryGetSlotPath(slot, out path)) return null;
            if (!File.Exists(path)) return null;

            try
            {
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null) return null;
                EnsureCollections(data);
                return data;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Save] 槽位 {slot} 的存档无法解析：{e.Message}");
                return null;
            }
        }

        /// <summary>删除槽位。自动槽位同样允许删除（玩家有权清掉系统生成的东西）。</summary>
        public bool Delete(int slot)
        {
            if (!IsValidSlot(slot)) return false;

            string path;
            if (!TryGetSlotPath(slot, out path)) return false;
            if (!File.Exists(path)) return false;

            try
            {
                File.Delete(path);
                Debug.Log($"[Save] 已删除槽位 {slot}");
                OnSlotDeleted?.Invoke(slot);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Save] 删除失败：{e.Message}");
                return false;
            }
        }

        /// <summary>
        /// 补齐反序列化后缺失的集合字段。
        ///
        /// 【为什么必须显式补】
        /// <c>relations</c> 是 Dictionary，JsonUtility <b>根本不序列化</b>它 —— 每次读档后必为 null，
        /// 不是「可能」是「一定」。另两个 List 在存档被手改或跨版本时也可能为 null。
        /// 不补的后果不是报错，而是「读档一切正常，玩到某次 NPC 交互时突然空引用」。
        /// </summary>
        private static void EnsureCollections(SaveData data)
        {
            if (data == null) return;
            if (data.unlockedCodex == null) data.unlockedCodex = new List<string>();
            if (data.resolvedKnots == null) data.resolvedKnots = new List<string>();
            if (data.diary == null) data.diary = new List<SaveData.DiaryEntry>();
            if (data.relations == null) data.relations = new Dictionary<string, int>();
            // chapterStepId 是 v3 字段：v2 老档反序列化后为 null，读档路径必须补成 ""。
            if (data.chapterStepId == null) data.chapterStepId = "";
        }

        /// <summary>
        /// 指定槽位是否有存档。槽位非法时返回 false。
        /// 【为什么这里不打日志】HasSave 属于查询，可能被 UI 每帧轮询；非法槽位若刷 Error 会淹没 Console。
        /// </summary>
        public bool HasSave(int slot = 0)
        {
            string path;
            return IsValidSlot(slot) && TryGetSlotPath(slot, out path) && File.Exists(path);
        }

        private int lastSlot = 0;

        /// <summary>
        /// 注册一个迁移器。
        /// 注册方式：RegisterMigrator(3, d => { d.someNewField = 1; });
        /// 键为「从哪个版本迁出」，值是迁移动作。
        ///
        /// 【为什么必须是 public】
        /// 迁移链只有被真正调用才存在。此前它是 private 且全工程无人调用，
        /// 等于「文档宣称支持迁移、代码里一个迁移器都注册不上」。
        /// 开放给外部后，各系统可以为自己新增的字段就地补齐迁移动作。
        ///
        /// 【调用时机】
        /// 这是实例方法 —— 必须在 SaveSystem.Instance 就绪之后（Awake 之后）调用。
        /// 重复注册同一版本号会覆盖旧动作（字典语义），不会重复执行。
        /// </summary>
        public void RegisterMigrator(int fromVersion, Action<SaveData> migrate)
        {
            _migrators[fromVersion] = migrate;
        }

        /// <summary>
        /// 内置迁移器注册表。在 Awake 中调用，保证迁移链从第一天起就是「活」的。
        ///
        /// 【为什么委托给 SaveMigrations】
        /// 迁移逻辑已抽到 <see cref="SaveMigrations"/>（纯静态、可单测），这里只做"登记"；
        /// 测试无需构造 MonoBehaviour 就能直接驱动迁移，验证 v1→v2 是否补全了 null 字段。
        /// 行为与原私有实现逐字一致。
        /// </summary>
        private void RegisterBuiltinMigrators()
        {
            SaveMigrations.RegisterBuiltins(_migrators);
        }

        private void Migrate(SaveData data)
        {
            SaveMigrations.Migrate(data, _migrators, SaveData.CURRENT_SCHEMA_VERSION);
        }
    }
}
