using MRS.Core.Dialogue;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 序章幕③小灯场景精灵的显隐胶水。
    ///
    /// 【为什么必须有这个脚本】
    /// 剧本 08 里小灯在 p71「巷口的影子动了一下」首次出场、p72「从影子里探出头」、
    /// p73 说「你终于回来了」，到 p78「灯往前，人往后。淡出」离场。
    /// PrologueScene 三幕共用一张场景（幕①车上 / 幕②便利店 / 幕③映界巷口），
    /// 若精灵常驻，幕①②在车上和便利店就会提前看到小灯，属于剧透级视觉错误。
    /// 所以精灵默认隐藏，只在 p71–p77 区间显示，p78 起（含对话结束）隐藏。
    ///
    /// 【为什么用 OnNodeChanged 而不是 onDialogueEnded】
    /// onDialogueEnded 只在整段对话结束时触发一次，拿不到中间节点；
    /// DialogueRunner.GoTo() 每进入一个节点都会发 OnNodeChanged(DialogueNode)，
    /// 这里按 nodeId 数字区间判断，节点重编号（如 p71→pXX）只需改序列化字段。
    ///
    /// 【与对话立绘的关系】
    /// 立绘是 UIDocument（UI 层，屏幕左下角 110×150 小槽），本精灵是 world 层
    /// SpriteRenderer，两者不共享 sortingOrder、互不遮挡。小灯在 p73 说话时
    /// 世界里的精灵 + UI 里的头像会同时出现，这是预期表现（不是重复）。
    /// </summary>
    public class PrologueXiaodengReveal : MonoBehaviour
    {
        [Header("依赖（可留空，自动查找）")]
        [SerializeField] private DialogueRunner runner;
        [SerializeField] private SpriteRenderer targetRenderer;

        [Header("出场节点区间（按 nodeId 数字比较，含首尾）")]
        [Tooltip("首次出场节点，例 p71「巷口的影子动了一下」")]
        [SerializeField] private string appearNodeId = "p71";
        [Tooltip("离场节点，例 p78「淡出」；从该节点起隐藏")]
        [SerializeField] private string hideNodeId = "p78";

        private int _appear;
        private int _hide;

        private void OnEnable()
        {
            if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
            if (targetRenderer == null) targetRenderer = GetComponent<SpriteRenderer>();

            _appear = ParseNodeNumber(appearNodeId);
            _hide = ParseNodeNumber(hideNodeId);

            if (runner == null || targetRenderer == null)
            {
                Debug.LogError(
                    "[PrologueXiaodeng] 缺 DialogueRunner 或 SpriteRenderer，小灯精灵不会显隐。" +
                    "请确认 PrologueScene 挂了 DialogueRunner，且本脚本与 SpriteRenderer 同物体。", this);
                return;
            }

            // 幕①从 p01 起播，先确保隐藏
            SetVisible(false);
            runner.OnNodeChanged += OnNodeChanged;
            runner.OnDialogueEnded += OnDialogueEnded;
        }

        private void OnDisable()
        {
            if (runner == null) return;
            runner.OnNodeChanged -= OnNodeChanged;
            runner.OnDialogueEnded -= OnDialogueEnded;
        }

        private void OnNodeChanged(DialogueNode node)
        {
            if (node == null) return;
            int n = ParseNodeNumber(node.nodeId);
            // 出场节点无效时（解析失败返回 -1）保持隐藏，避免误显
            SetVisible(_appear >= 0 && n >= _appear && n < _hide);
        }

        /// <summary>对话结束兜底隐藏：防止 p78 因跳转/跳过被越过而留下残留精灵。</summary>
        private void OnDialogueEnded()
        {
            SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            if (targetRenderer != null && targetRenderer.enabled != visible)
                targetRenderer.enabled = visible;
        }

        /// <summary>"p71" -> 71；无法解析返回 -1。</summary>
        private static int ParseNodeNumber(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nodeId.Length < 2 || nodeId[0] != 'p')
                return -1;
            return int.TryParse(nodeId.Substring(1), out int n) ? n : -1;
        }
    }
}
