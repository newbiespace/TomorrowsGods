using System;
using System.Collections.Generic;
using UnityEngine;

namespace MRS.Core.Dialogue
{
    /// <summary>对话节点基类。运行时由 DialogueRunner 解释执行。</summary>
    [Serializable]
    public class DialogueNode
    {
        public string nodeId;
        public string speaker;
        public string text;
        public string portraitId;

        /// <summary>
        /// 线性续接节点 id。当本节点**没有任何选项**时，玩家点击「继续」会跳到这里。
        /// 这是为长段旁白/记忆回放服务的：脚本里大量连续气泡不应每个都做成选择。
        /// 为空则对话在本节点结束后终止。
        /// </summary>
        public string nextNodeId;

        /// <summary>选择项。为空则为普通台词节点（靠 nextNodeId 续接）。</summary>
        public List<DialogueChoice> choices;
    }

    [Serializable]
    public class DialogueChoice
    {
        public string text;

        /// <summary>选择后跳转的节点 id。</summary>
        public string nextNodeId;

        /// <summary>
        /// 条件表达式（极简语法，由 HeartDimensions 校验）。
        /// 格式：维度:符号:值，符号为 lt/le/gt/ge/eq/ne
        /// 例：courage:ge:20
        /// 为空则始终可选。
        /// </summary>
        public string condition;

        /// <summary>选择后要写入的日记文本（可为空）。</summary>
        public string diaryNote;

        /// <summary>
        /// 选择后要增加的五维属性（极简语法，与 condition 共用维度表）。
        /// 格式：维度:+值 或 维度:-值，例如 childlike:+2。
        /// 为空则不增加。由 DialogueRunner.ApplyReward 在运行时写入存档。
        /// </summary>
        public string rewardDimension;

        /// <summary>奖励数值（正为增加，负为减少）。</summary>
        public int rewardAmount;
    }

    /// <summary>
    /// 对话运行时。解释执行 DialogueNode 图。
    ///
    /// 【为什么先做运行时、不做可视化编辑器】
    /// 编辑器是锦上添花，先确保对话能跑通、能存档、能影响现实。
    /// GraphView 编辑器是 3-5 天的活，但它服务的对象必须先存在。
    /// </summary>
    public class DialogueRunner : MonoBehaviour
    {
        [Header("数据")]
        [SerializeField] private DialogueGraph graph;

        private DialogueNode _current;

        /// <summary>当前节点，无数据时为 null。</summary>
        public DialogueNode CurrentNode => _current;

        /// <summary>节点切换事件。UI 订阅此事件刷新显示。</summary>
        public event Action<DialogueNode> OnNodeChanged;

        /// <summary>对话结束事件。参数为最终写入的日记条目数。</summary>
        public event Action OnDialogueEnded;

        [Header("依赖（自动查找，可留空）")]
        [SerializeField] private MRS.Core.Save.SaveSystem saveSystem;
        [SerializeField] private MRS.Core.World.WorldStateDirector worldDirector;

        private void Awake()
        {
            if (saveSystem == null) saveSystem = MRS.Core.Save.SaveSystem.Instance;
            if (worldDirector == null) worldDirector = MRS.Core.World.WorldStateDirector.Instance;
        }

        public void StartDialogue(string startNodeId, Action onComplete = null)
        {
            if (graph == null)
            {
                Debug.LogError("[Dialogue] 未指定 DialogueGraph");
                onComplete?.Invoke();
                return;
            }
            _onComplete = onComplete;
            GoTo(startNodeId);
        }

        private System.Action _onComplete;

        public void GoTo(string nodeId)
        {
            var node = graph?.GetNode(nodeId);
            if (node == null)
            {
                Debug.LogWarning($"[Dialogue] 找不到节点：{nodeId}，结束对话");
                End();
                return;
            }
            _current = node;
            OnNodeChanged?.Invoke(node);
        }

        /// <summary>选择某个选项。</summary>
        public void Choose(int choiceIndex)
        {
            if (_current?.choices == null) return;
            if (choiceIndex < 0 || choiceIndex >= _current.choices.Count) return;

            var choice = _current.choices[choiceIndex];

            if (!CheckCondition(choice.condition))
            {
                Debug.Log($"[Dialogue] 选项不满足条件：{choice.condition}");
                return;
            }

            // 选项奖励：把选择写进五维属性（「你蹲下来」→ 童心+2 这类叙事后果）。
            ApplyReward(choice);

            // 关键：把选择写入日记。这是「你的日记就是玩家的一生」的机械表达。
            if (!string.IsNullOrWhiteSpace(choice.diaryNote) && saveSystem != null)
            {
                var entry = new MRS.Core.Save.SaveData.DiaryEntry
                {
                    day = saveSystem.Current.gameDay,
                    text = choice.diaryNote,
                    mood = _current.speaker
                };
                saveSystem.Current.diary.Add(entry);
            }

            if (string.IsNullOrEmpty(choice.nextNodeId)) End();
            else GoTo(choice.nextNodeId);
        }

        /// <summary>推进到下一个节点（无选项的普通台词）。</summary>
        public void Advance()
        {
            if (_current == null) return;
            // 有选项的节点：玩家必须做选择，Advance 不替他决定。
            if (_current.choices != null && _current.choices.Count > 0) return;
            // 无选项但有续接节点：线性推进（长段旁白/记忆回放靠它流动）。
            if (!string.IsNullOrEmpty(_current.nextNodeId))
            {
                GoTo(_current.nextNodeId);
                return;
            }
            End();
        }

        /// <summary>
        /// 把选项的五维奖励写入存档。维度表与 CheckCondition 一致：
        /// courage / tenderness / knowledge / protection / childlike。
        /// </summary>
        private void ApplyReward(DialogueChoice choice)
        {
            if (saveSystem == null) return;
            if (string.IsNullOrWhiteSpace(choice.rewardDimension) || choice.rewardAmount == 0) return;

            int dimIndex = choice.rewardDimension switch
            {
                "courage" => 0,
                "tenderness" => 1,
                "knowledge" => 2,
                "protection" => 3,
                "childlike" => 4,
                _ => -1
            };
            if (dimIndex < 0) return;

            saveSystem.Current.AddHeartDimension(dimIndex, choice.rewardAmount);
        }

        private void End()
        {
            _current = null;
            _onComplete?.Invoke();
            OnDialogueEnded?.Invoke();
            _onComplete = null;
        }

        /// <summary>
        /// 极简条件校验：格式为 维度:符号:值
        /// 例：courage:ge:20
        /// </summary>
        private bool CheckCondition(string condition)
        {
            if (string.IsNullOrWhiteSpace(condition)) return true;
            if (saveSystem == null) return true;

            var parts = condition.Split(':');
            if (parts.Length != 3)
            {
                Debug.LogWarning($"[Dialogue] 条件格式错误：{condition}");
                return true;
            }

            int dimIndex = parts[0] switch
            {
                "courage" => 0,
                "tenderness" => 1,
                "knowledge" => 2,
                "protection" => 3,
                "childlike" => 4,
                _ => -1
            };

            if (dimIndex < 0) return true;
            if (!int.TryParse(parts[2], out int target)) return true;

            int value = saveSystem.Current.GetHeartDimension(dimIndex);
            return parts[1] switch
            {
                "ge" => value >= target,
                "gt" => value > target,
                "le" => value <= target,
                "lt" => value < target,
                "eq" => value == target,
                "ne" => value != target,
                _ => true
            };
        }
    }
}
