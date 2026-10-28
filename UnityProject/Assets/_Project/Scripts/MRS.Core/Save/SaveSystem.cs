using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
        /// </summary>
        public const int CURRENT_SCHEMA_VERSION = 1;

        /// <summary>Schema 版本号。每次结构变化必须 +1，并补一个迁移器。</summary>
        public int schemaVersion = CURRENT_SCHEMA_VERSION;

        /// <summary>真实世界时间戳（UTC 存档用）。</summary>
        public long savedAtUnix;

        /// <summary>游戏内天数。日记系统按此排序。</summary>
        public int gameDay;

        /// <summary>当前章节 id。</summary>
        public string chapterId = "";

        /// <summary>当前世界层：0=现实 1=映界。存 int 而非 enum，避免枚举值变动破坏存档。</summary>
        public int currentLayer;

        /// <summary>玩家位置（按区域 id + 局部坐标存，避免场景改动导致坐标失效）。</summary>
        public string areaId = "";
        public float playerX;
        public float playerY;

        /// <summary>五维心灵属性（0-100）。</summary>
        public int courage;
        public int tenderness;
        public int knowledge;
        public int protection;
        public int childlike;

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

        [SerializeField] private int maxSlots = 3;

        private float _autoSaveTimer;
        private readonly Dictionary<int, Action<SaveData>> _migrators
            = new Dictionary<int, Action<SaveData>>();

        public SaveData Current { get; private set; } = new SaveData();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null) return;
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // 注册到 WorldStateDirector，避免 Core 反向依赖
            WorldStateDirector.SaveRequest = AutoSave;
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

        private string GetSlotPath(int slot)
        {
            return Path.Combine(Application.persistentDataPath, $"save_{slot}.json");
        }

        /// <summary>存档到指定槽位。</summary>
        public bool Save(int slot = 0)
        {
            try
            {
                Current.savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                Current.schemaVersion = SaveData.CURRENT_SCHEMA_VERSION;

                string json = JsonUtility.ToJson(Current, prettyPrint: true);
                File.WriteAllText(GetSlotPath(slot), json);
                Debug.Log($"[Save] 已存档到槽位 {slot}（第 {Current.gameDay} 天）");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Save] 存档失败：{e.Message}");
                return false;
            }
        }

        /// <summary>自动存档：写入最近使用的槽位。</summary>
        public void AutoSave()
        {
            Save(lastSlot);
        }

        public bool Load(int slot = 0)
        {
            string path = GetSlotPath(slot);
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
                lastSlot = slot;
                Debug.Log($"[Save] 已读取槽位 {slot}");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Save] 读档失败：{e.Message}");
                return false;
            }
        }

        public bool HasSave(int slot = 0) => File.Exists(GetSlotPath(slot));

        private int lastSlot = 0;

        /// <summary>
        /// 执行迁移链。
        /// 注册方式：RegisterMigrator(3, d => { d.someNewField = 1; });
        /// 键为「从哪个版本迁出」，值是迁移动作。
        /// </summary>
        private void RegisterMigrator(int fromVersion, Action<SaveData> migrate)
        {
            _migrators[fromVersion] = migrate;
        }

        private void Migrate(SaveData data)
        {
            if (data.schemaVersion >= SaveData.CURRENT_SCHEMA_VERSION) return;

            int from = data.schemaVersion;
            while (from < SaveData.CURRENT_SCHEMA_VERSION)
            {
                if (_migrators.TryGetValue(from, out var migrate))
                {
                    migrate(data);
                    Debug.Log($"[Save] 迁移 {from} → {from + 1}");
                }
                else
                {
                    Debug.LogWarning(
                        $"[Save] 缺少 {from} → {from + 1} 的迁移器，" +
                        "该版本存档可能不完整。");
                }
                from++;
            }
            data.schemaVersion = SaveData.CURRENT_SCHEMA_VERSION;
        }
    }
}
