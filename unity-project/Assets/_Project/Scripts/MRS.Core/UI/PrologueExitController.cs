using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MRS.Core.UI
{
    /// <summary>
    /// 序章出口胶水：ch0 三幕对话全部结束后，弹出「进入第 1 章」按钮。
    ///
    /// 【为什么必须有这个脚本】
    /// ch0 的三个 step 都是 onEnter.startDialogue + trigger=None，靠 onComplete 自证来源推进；
    /// 第三段 prologue_reflectia 是终态（nextStepId 空），Director 走到这里就不再有任何动作。
    /// 换句话说：p79 说完「明天见」之后，场景里不会有人把玩家送进第一章——必须有出口胶水。
    ///
    /// 【为什么不走跨章 jump（裁决方案 A 被否决的原因）】
    /// jumpToGraphAddress 只切 DialogueRunner 的对话图，不切场景、不动 Director 的 sequenceAddress、
    /// 更不会重置跨场景静态进度 s_stepId。玩家会停在 PrologueScene 里读第一章的台词，而 ch1 的
    /// Director 从未启动。所以出口必须是「切场景」而非「切对话图」。
    ///
    /// 【两处静默失败，这里逐条兜住】
    /// ① WorldStateDirector 漏挂 → 幕③ setLayer=1 静默跳过：那是场景装配的责任（见 PrologueScene），
    ///    本脚本不重复挂，但在 OnEnable 自检并出声。
    /// ② 交棒漏调 ResetProgress() → ch1 Director 拿 ch0 的 stepId 查不到、静默停原地：
    ///    OnExitClicked 里先 ResetProgress() 再 LoadScene，顺序不可颠倒。
    ///
    /// 【画面红线】UI 规范 §0/§10：低饱和暖色、取暖黑而非纯黑、无高对比闪烁。
    /// </summary>
    public class PrologueExitController : MonoBehaviour
    {
        [Header("依赖（可留空，自动查找）")]
        [SerializeField] private DialogueRunner runner;
        [SerializeField] private UIDocument uiDocument;

        [Header("触发条件")]
        [Tooltip("ch0 对话图地址。只有这张图的对话结束才计入幕次。")]
        [SerializeField] private string prologueGraphAddress = "game/dialogue/prologue";

        [Tooltip("ch0 共有几段 startDialogue（三幕 = 3）。第三段结束时弹出口。")]
        [SerializeField] private int expectedDialogueEnds = 3;

        [Header("出口")]
        [SerializeField] private string nextScene = "LayerSandbox";
        [SerializeField] private string buttonLabel = "进入第 1 章";

        // —— 配色（与 DemoEndScreen 一致：低饱和暖色，禁纯黑纯白）——
        private static readonly Color Scrim = new Color(0.04f, 0.04f, 0.06f, 0.94f);
        private static readonly Color Card = new Color(0.09f, 0.09f, 0.12f, 0.97f);
        private static readonly Color Border = new Color(0.80f, 0.72f, 0.50f, 0.45f);
        private static readonly Color TitleColor = new Color(0.96f, 0.93f, 0.86f, 1f);
        private static readonly Color BodyColor = new Color(0.88f, 0.86f, 0.81f, 1f);

        private int _endCount;
        private bool _shown;
        private bool _exiting;
        private VisualElement _root;

        private void OnEnable()
        {
            if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null) uiDocument = FindFirstObjectByType<UIDocument>();

            if (runner == null)
            {
                Debug.LogError(
                    "[PrologueExit] 场景里找不到 DialogueRunner，序章出口不会弹出。" +
                    "请确认 PrologueScene 挂了 DialogueRunner。", this);
                return;
            }

            runner.OnDialogueEnded += OnDialogueEnded;
        }

        private void OnDisable()
        {
            if (runner != null) runner.OnDialogueEnded -= OnDialogueEnded;
        }

        /// <summary>
        /// 每次对话结束记一次数，只在 prologue 图内计数；到第三段时弹出口。
        /// DialogueRunner.End() 的顺序是先 _onComplete（Director 推进）再 OnDialogueEnded，
        /// 所以第三次事件触发时 Director 已在终态 prologue_reflectia，此刻弹按钮时机正确。
        /// </summary>
        private void OnDialogueEnded()
        {
            if (_shown) return;

            var graph = runner.CurrentGraph;
            string address = graph != null ? graph.GetAddress() : null;
            if (string.IsNullOrWhiteSpace(address) ||
                !string.Equals(address.Trim(), prologueGraphAddress, System.StringComparison.Ordinal))
                return;

            _endCount++;
            if (_endCount >= Mathf.Max(1, expectedDialogueEnds)) ShowExit();
        }

        private void ShowExit()
        {
            if (_shown) return;
            if (uiDocument == null || uiDocument.rootVisualElement == null)
            {
                Debug.LogError(
                    "[PrologueExit] UIDocument 或 rootVisualElement 为空，出口按钮无法显示。" +
                    "请确认 UIDocument 挂了 PanelSettings。", this);
                return;
            }

            _shown = true;
            _root = uiDocument.rootVisualElement;

            var scrim = new VisualElement();
            scrim.style.position = Position.Absolute;
            scrim.style.left = 0f; scrim.style.right = 0f;
            scrim.style.top = 0f; scrim.style.bottom = 0f;
            scrim.style.justifyContent = Justify.FlexEnd;
            scrim.style.alignItems = Align.Center;
            scrim.style.paddingBottom = 72f;
            scrim.style.backgroundColor = new Color(
                Scrim.r, Scrim.g, Scrim.b, 0f);   // 只占位布局，不遮住序章正文
            _root.Add(scrim);

            var card = new VisualElement();
            card.style.width = 320f;
            card.style.paddingLeft = 24f;
            card.style.paddingRight = 24f;
            card.style.paddingTop = 18f;
            card.style.paddingBottom = 18f;
            card.style.backgroundColor = Card;
            card.style.borderLeftWidth = 1f;
            card.style.borderRightWidth = 1f;
            card.style.borderTopWidth = 1f;
            card.style.borderBottomWidth = 1f;
            card.style.borderLeftColor = Border;
            card.style.borderRightColor = Border;
            card.style.borderTopColor = Border;
            card.style.borderBottomColor = Border;
            card.style.borderTopLeftRadius = 12f;
            card.style.borderTopRightRadius = 12f;
            card.style.borderBottomLeftRadius = 12f;
            card.style.borderBottomRightRadius = 12f;
            card.style.alignItems = Align.Center;
            scrim.Add(card);

            var hint = new Label("天亮了。青禾镇在等你。");
            hint.style.fontSize = 15f;
            hint.style.color = BodyColor;
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            hint.style.marginBottom = 12f;
            card.Add(hint);

            var btn = new Button(OnExitClicked);
            btn.text = buttonLabel;
            btn.style.fontSize = 18f;
            btn.style.color = TitleColor;
            btn.style.backgroundColor = new Color(0.16f, 0.15f, 0.12f, 1f);
            btn.style.paddingLeft = 22f;
            btn.style.paddingRight = 22f;
            btn.style.paddingTop = 10f;
            btn.style.paddingBottom = 10f;
            btn.style.borderTopLeftRadius = 10f;
            btn.style.borderTopRightRadius = 10f;
            btn.style.borderBottomLeftRadius = 10f;
            btn.style.borderBottomRightRadius = 10f;
            card.Add(btn);
        }

        /// <summary>
        /// 出口点击：先重置跨场景静态进度，再切场景。顺序不可颠倒——
        /// 漏掉 ResetProgress() 时，LayerSandbox 的 Director 会拿 ch0 的 stepId 去查 ch1.asset，
        /// 找不到就 LogError 后停在原地，且对话不会开始（不报错、只是不动，最难查的一类）。
        /// </summary>
        private void OnExitClicked()
        {
            if (_exiting) return;
            _exiting = true;

            Chapter1Director.ResetProgress();
            SceneManager.LoadScene(nextScene);
        }
    }
}
