using UnityEngine;
using MRS.Core.Chapter;
using MRS.Core.Clock;
using MRS.Core.World;

namespace MRS.Core.Save
{
    /// <summary>
    /// 存档桥接层：把「场景里活着的实时状态」与 <see cref="SaveData"/> 对接。
    ///
    /// 【为什么要有这一层，而不是让 SaveSystem 直接找玩家】
    /// SaveSystem 是纯数据层，它不该知道 PlayerController 长什么样。
    /// 反过来 PlayerController 也不该知道存档格式。
    /// 桥接层是唯一同时认识两边的地方 —— 加字段时只改这里一个文件。
    ///
    /// 【为什么不改 SaveData 结构】
    /// 位置（areaId / playerX / playerY）与当前层（currentLayer）在数据字典里本来就有，
    /// 只是此前无人写入。补上写入方即可，不必动 Schema 版本号 ——
    /// 版本号一动，迁移链、老存档兼容性都要跟着走一遍。
    /// </summary>
    public class SaveStateBridge : MonoBehaviour
    {
        [Header("写入存档的静态配置")]
        [Tooltip("章节 id。灰盒阶段没有章节流程，手工填；将来由章节管理器在切换时改写")]
        [SerializeField] private string chapterId = "ch1";

        [Tooltip("区域 id。留空则用当前场景名。读档时若与本场景不符，位置恢复会被跳过")]
        [SerializeField] private string areaId = "";

        [Tooltip("游戏内天数。灰盒阶段没有时间系统，手工填；将来由时间系统改写")]
        [SerializeField] private int gameDay = 1;

        [Header("读档恢复")]
        [Tooltip("是否把玩家传送回存档时的位置")]
        [SerializeField] private bool restorePosition = true;

        [Tooltip("是否恢复世界层（现实 / 映界）")]
        [SerializeField] private bool restoreLayer = true;

        [Tooltip("留空则自动在场景里找 PlayerController")]
        [SerializeField] private PlayerController player;

        private void OnEnable()
        {
            // SaveSystem 是 DontDestroyOnLoad 的单例，Awake 顺序未定义，
            // 这里可能还没就绪。用延迟订阅：Update 里一旦见到实例就挂上，且只挂一次。
            _subscribed = false;
        }

        private void OnDisable()
        {
            if (_subscribed && SaveSystem.Instance != null)
            {
                SaveSystem.Instance.OnBeforeSave -= Collect;
                SaveSystem.Instance.OnAfterLoad -= Apply;
            }
            _subscribed = false;
        }

        private bool _subscribed;

        private void Update()
        {
            if (_subscribed) return;

            var save = SaveSystem.Instance;
            if (save == null) return;

            save.OnBeforeSave += Collect;
            save.OnAfterLoad += Apply;
            _subscribed = true;
        }

        /// <summary>写盘前：把实时状态灌进 <see cref="SaveData"/>。</summary>
        private void Collect(SaveData data)
        {
            if (data == null) return;

            data.chapterId = chapterId;

            // 章节流程步骤（v3）：从唯一权威 Chapter1Director 读取当前 stepId。
            // 读不到（导演尚未初始化）时留空，由导演下一次写档补上 —— 绝不用猜值。
            string stepId = Chapter1Director.CurrentStepId;
            data.chapterStepId = stepId ?? string.Empty;

            // 天数由 DayClock 统一管理（章节阶段推进时 +1）；桥接层不再用自身写死的 gameDay 覆盖它。
            // 若 DayClock 尚未就绪，回落到本组件的初始值（灰盒阶段兜底）。
            data.gameDay = DayClock.CurrentDay;
            data.areaId = ResolveAreaId();

            var p = ResolvePlayer();
            if (p != null)
            {
                data.playerX = p.transform.position.x;
                data.playerY = p.transform.position.y;
            }

            var director = WorldStateDirector.Instance;
            if (director != null)
                data.currentLayer = director.CurrentLayer == WorldLayer.Reflectia ? 1 : 0;
        }

        /// <summary>读档后：把数据应用回场景。</summary>
        private void Apply(SaveData data)
        {
            if (data == null) return;

            // 章节流程步骤（v3）：非空才恢复，空值（v1/v2 老档）保持运行时现状，
            // 避免把已通关玩家重置回 surface_chat。恢复后由导演重新 ApplyCurrentStep，
            // 目标文本 / 切层 / 交互体启用状态都按存档步骤重新就位。
            if (!string.IsNullOrWhiteSpace(data.chapterStepId))
                Chapter1Director.RestoreStep(data.chapterStepId);

            // 场景变了就不硬传送 —— 把玩家丢到另一个场景的坐标系里，
            // 结果是「人卡在墙里」这种比不传送更难查的问题。将来接场景切换时再补。
            bool sameArea = string.IsNullOrEmpty(data.areaId)
                            || string.Equals(data.areaId, ResolveAreaId());

            if (restorePosition && sameArea)
            {
                var p = ResolvePlayer();
                if (p != null)
                {
                    p.Teleport(new Vector2(data.playerX, data.playerY));
                    Debug.Log($"[读档] 玩家已回到 ({data.playerX:F2}, {data.playerY:F2})");
                }
            }
            else if (restorePosition)
            {
                Debug.LogWarning(
                    $"[读档] 存档区域「{data.areaId}」与当前场景「{ResolveAreaId()}」不一致，" +
                    "已跳过位置恢复（其余数据照常生效）。");
            }

            if (restoreLayer)
            {
                var director = WorldStateDirector.Instance;
                if (director != null)
                {
                    director.ApplyLayerImmediate(data.currentLayer == 1
                        ? WorldLayer.Reflectia
                        : WorldLayer.Surface);
                }
            }
        }

        private PlayerController ResolvePlayer()
        {
            if (player != null) return player;
            player = PlayerController.Instance;
            if (player == null) player = Object.FindFirstObjectByType<PlayerController>();
            return player;
        }

        private string ResolveAreaId()
        {
            if (!string.IsNullOrWhiteSpace(areaId)) return areaId;

            var scene = gameObject.scene;
            return string.IsNullOrEmpty(scene.name) ? "unknown" : scene.name;
        }

        /// <summary>供章节系统运行时改写（例如推进到第 2 章）。</summary>
        public void SetChapter(string id, int day)
        {
            chapterId = id ?? string.Empty;
            gameDay = day;
        }
    }
}
