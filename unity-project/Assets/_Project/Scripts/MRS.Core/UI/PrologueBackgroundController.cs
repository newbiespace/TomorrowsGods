using MRS.Core.Dialogue;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 序章幕①②背景切换胶水。三幕共用 PrologueScene，背景必须随对话节点切换。
    ///
    /// 【为什么按节点区间而不是按幕】
    /// 幕①内部还要再分：p01–p13 长途车车厢 → p14–p29 镇口老街/修鞋铺门口（卷帘门段）。
    /// 幕② p30–p49 便利店。幕③ p60 起复用老街四层（同一条老街染成映界色，见区间表），
    /// 与小灯显隐、setLayer 各司其职互不冲突。所以用 nodeId 数字区间最直观。
    ///
    /// 【区间表】（含首不含尾）
    ///   p01–p14 : 长途车车厢（新出 prologue_bus_bg）
    ///   p14–p30 : 青禾镇老街（引用 LayerSandbox 六层视差素材中的 sky/farhills/midtown/neartown）
    ///   p30–p50 : 便利店（新出 prologue_convenience_bg）
    ///   p50–p60 : 设计空号，无背景
    ///   p60–    : 复用到老街四层（幕③映界），与幕①同一组物体，
    ///             靠各层 BlendTint 随 WorldStateDirector.Blend 自动染成映界蓝紫
    ///             ——呼应剧本「同一条老街，但世界变了一下」。
    ///
    /// 【与立绘/小灯的关系】
    /// 背景是 world 层 SpriteRenderer，sortingOrder 为负（最底）；
    /// 对话立绘是 UIDocument（UI 层）、小灯精灵 sortingOrder=10，互不遮挡。
    /// </summary>
    public class PrologueBackgroundController : MonoBehaviour
    {
        [Header("依赖（可留空，自动查找）")]
        [SerializeField] private DialogueRunner runner;

        [Header("背景组（每组一个根物体，其下 SpriteRenderer 为各层）")]
        [SerializeField] private GameObject busGroup;
        [SerializeField] private GameObject streetGroup;
        [SerializeField] private GameObject storeGroup;

        [Header("节点区间（按 nodeId 数字比较，含首不含尾）")]
        [SerializeField] private int busFrom = 1;
        [SerializeField] private int streetFrom = 14;
        [SerializeField] private int storeFrom = 30;
        [SerializeField] private int storeUntil = 50;  // p50–p59 是设计空号
        [SerializeField] private int reflectiaFrom = 60; // 幕③起：复用老街四层，靠 BlendTint 染成映界色

        private void OnEnable()
        {
            if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                Debug.LogError(
                    "[PrologueBackground] 找不到 DialogueRunner，幕①②背景不会切换。" +
                    "请确认 PrologueScene 挂了 DialogueRunner。", this);
                return;
            }
            ShowGroup(BackgroundGroup.None); // 幕①起播前先全隐藏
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
            if (n < 0) return;

            BackgroundGroup g;
            if (n >= busFrom && n < streetFrom) g = BackgroundGroup.Bus;
            else if (n >= streetFrom && n < storeFrom) g = BackgroundGroup.Street;
            else if (n >= storeFrom && n < storeUntil) g = BackgroundGroup.Store;
            else if (n >= reflectiaFrom) g = BackgroundGroup.Street; // 幕③：同一条老街，BlendTint 随 setLayer 染成映界色
            else g = BackgroundGroup.None; // p50–p59 设计空号，无背景
            ShowGroup(g);
        }

        /// <summary>对话结束兜底：全部隐藏，避免残留背景盖在出口按钮后。</summary>
        private void OnDialogueEnded()
        {
            ShowGroup(BackgroundGroup.None);
        }

        private void ShowGroup(BackgroundGroup g)
        {
            SetActive(busGroup, g == BackgroundGroup.Bus);
            SetActive(streetGroup, g == BackgroundGroup.Street);
            SetActive(storeGroup, g == BackgroundGroup.Store);
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        private static int ParseNodeNumber(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nodeId.Length < 2 || nodeId[0] != 'p')
                return -1;
            return int.TryParse(nodeId.Substring(1), out int n) ? n : -1;
        }

        private enum BackgroundGroup { None, Bus, Street, Store }
    }
}
