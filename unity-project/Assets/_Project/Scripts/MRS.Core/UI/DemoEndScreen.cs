using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using MRS.Core.Chapter;
using MRS.Core.World;
using MRS.Core.Save;
using MRS.Core.Diary;

namespace MRS.Core.UI
{
    /// <summary>
    /// Demo 结束感谢屏：第一章通关后弹出，致谢 + 引导去填反馈。【P6 打包试玩版】
    ///
    /// 【为什么必须有这一屏】
    /// 通关那一刻是玩家情绪最高、也最愿意说话的时刻。如果游戏只是静静结束，
    /// 这股"想说点什么"的劲头会在关掉窗口的 3 秒内散掉。
    /// 一个留在屏幕上的去处，就是把这股劲头接住的最低成本手段。
    ///
    /// 【为什么链接可配、且写死在场景物体上】
    /// 问卷链接会换（第一版问卷发出后必然要改题目）。写进代码常量意味着
    /// 改一次链接要重编译；挂在组件上则由 Setup 装配时写入，
    /// 且策划/运营可以在 Inspector 里直接改，不必碰代码。
    ///
    /// 【画面红线】UI 规范 §0/§10：低饱和暖色、取暖黑而非纯黑、无高对比闪烁。
    /// </summary>
    public class DemoEndScreen : MonoBehaviour
    {
        public static DemoEndScreen Instance { get; private set; }

        [Header("面板")]
        [Tooltip("UIDocument 未指定 PanelSettings 时的兜底资产。")]
        [SerializeField] private PanelSettings fallbackPanelSettings;

        [Header("文案")]
        [SerializeField] private string titleText = "感谢试玩";
        [SerializeField] private string subtitleText = "第 1 章《小猪的新房》· 完";
        [SerializeField]
        [TextArea(3, 6)]
        private string bodyText =
            "你刚刚走完的是《明日神明》的 15 分钟 Demo——一个完整的垂直切片。\n" +
            "现在的画面是灰盒占位美术，音乐音效也还没进来；\n" +
            "我们最想知道的不是画面，而是这个故事有没有真的碰到你。";

        [Header("反馈去处")]
        [Tooltip("问卷链接。留空则隐藏「打开问卷 / 复制链接」按钮，只显示邮箱。")]
        [SerializeField] private string feedbackUrl = string.Empty;

        [Tooltip("备用联系方式（邮箱）。留空则隐藏邮箱行。")]
        [SerializeField] private string contactEmail = string.Empty;

        [Header("演出")]
        [SerializeField, Min(0f)] private float fadeDuration = 0.6f;

        // —— 配色（低饱和暖色，禁纯黑纯白高对比）——
        private static readonly Color Scrim = new Color(0.04f, 0.04f, 0.06f, 0.94f);
        private static readonly Color Card = new Color(0.09f, 0.09f, 0.12f, 0.97f);
        private static readonly Color Border = new Color(0.80f, 0.72f, 0.50f, 0.45f);
        private static readonly Color TitleColor = new Color(0.96f, 0.93f, 0.86f, 1f);
        private static readonly Color BodyColor = new Color(0.88f, 0.86f, 0.81f, 1f);
        private static readonly Color MutedColor = new Color(0.72f, 0.70f, 0.66f, 1f);

        private VisualElement _root;
        private bool _built;
        private bool _shown;
        private bool _holdsLock;
        private float _fade;

        /// <summary>显示感谢屏（幂等）。没有本组件时静默失败——通关不该反过来报错。</summary>
        public static void Show()
        {
            if (Instance == null)
            {
                Debug.LogWarning("[DemoEnd] 场景里没有 DemoEndScreen，感谢屏不显示。");
                return;
            }

            Instance.ShowInternal();
        }

        public static void Hide()
        {
            if (Instance != null) Instance.HideInternal();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        private void Awake()
        {
            var doc = GetComponent<UIDocument>();
            if (doc == null) doc = gameObject.AddComponent<UIDocument>();

            if (doc.panelSettings == null && fallbackPanelSettings != null)
                doc.panelSettings = fallbackPanelSettings;

            EnsureBuilt();
        }

        private void OnEnable()
        {
            Instance = this;
            EnsureBuilt();
        }

        private void Start() => EnsureBuilt();

        private void Update()
        {
            if (!_built || !_shown) return;

            // 用 unscaledDeltaTime：感谢屏可能在 timeScale=0（存档菜单）时淡入
            if (_fade < fadeDuration)
            {
                _fade += Time.unscaledDeltaTime;
                _root.style.opacity = Mathf.Clamp01(_fade / Mathf.Max(0.01f, fadeDuration));
            }
        }

        private void OnDisable()
        {
            if (ReferenceEquals(Instance, this)) Instance = null;
            ReleaseLock();
        }

        // ============ 构建 ============

        private void EnsureBuilt()
        {
            if (_built) return;

            var doc = GetComponent<UIDocument>();
            if (doc == null) return;

            var root = doc.rootVisualElement;
            if (root == null) return;

            root.style.flexGrow = 1f;

            _root = new VisualElement();
            _root.style.position = Position.Absolute;
            _root.style.left = 0f; _root.style.right = 0f;
            _root.style.top = 0f; _root.style.bottom = 0f;
            _root.style.justifyContent = Justify.Center;
            _root.style.alignItems = Align.Center;
            _root.style.backgroundColor = Scrim;
            _root.style.opacity = 0f;
            _root.style.display = DisplayStyle.None;
            root.Add(_root);

            // 整卡包进一个垂直滚动容器：1080p 一屏装得下（不出现滚动条），
            // 720p（Steam Deck）装不下时整体可滚动，避免「导出你的一生」长文 / 底部按钮被裁切。
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.width = Length.Percent(92f);
            scroll.style.maxWidth = 680f;
            scroll.style.maxHeight = Length.Percent(94f);
            scroll.style.paddingLeft = 0f;
            scroll.style.paddingRight = 0f;
            scroll.style.paddingTop = 0f;
            scroll.style.paddingBottom = 0f;
            scroll.style.backgroundColor = new Color(0f, 0f, 0f, 0f); // 透明，卡片自带底色与边框
            _root.Add(scroll);

            var card = new VisualElement();
            // 宽度撑满滚动容器（容器已限制 92% / 680px），不再自身二次收窄。
            card.style.width = Length.Percent(100f);
            card.style.paddingLeft = 34f;
            card.style.paddingRight = 34f;
            card.style.paddingTop = 30f;
            card.style.paddingBottom = 26f;
            card.style.borderTopLeftRadius = 16f;
            card.style.borderTopRightRadius = 16f;
            card.style.borderBottomLeftRadius = 16f;
            card.style.borderBottomRightRadius = 16f;
            card.style.backgroundColor = Card;
            card.style.borderLeftWidth = 1f;
            card.style.borderRightWidth = 1f;
            card.style.borderTopWidth = 1f;
            card.style.borderBottomWidth = 1f;
            card.style.borderLeftColor = Border;
            card.style.borderRightColor = Border;
            card.style.borderTopColor = Border;
            card.style.borderBottomColor = Border;
            scroll.Add(card);

            var title = new Label(L.Get("UI_CH1_RESULT_TITLE", titleText));
            title.style.fontSize = 44f;
            title.style.color = TitleColor;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginBottom = 6f;
            card.Add(title);

            var subtitle = new Label(L.Get("UI_CH1_RESULT_SUBTITLE", subtitleText));
            subtitle.style.fontSize = 19f;
            subtitle.style.color = MutedColor;
            subtitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            subtitle.style.marginBottom = 18f;
            card.Add(subtitle);

            var body = new Label(bodyText);
            body.style.fontSize = 17f;
            body.style.color = BodyColor;
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.unityTextAlign = TextAnchor.MiddleCenter;
            body.style.marginBottom = 22f;
            card.Add(body);

            card.Add(BuildDivider());
            card.Add(BuildLifeSummaryBlock());
            card.Add(BuildDivider());
            card.Add(BuildFeedbackBlock());
            card.Add(BuildDivider());
            card.Add(BuildFooter());

            var version = new Label($"版本 {Application.version}");
            version.style.fontSize = 13f;
            version.style.color = MutedColor;
            version.style.unityTextAlign = TextAnchor.MiddleCenter;
            version.style.marginTop = 14f;
            card.Add(version);

            _built = true;
        }

        private VisualElement BuildDivider()
        {
            var line = new VisualElement();
            line.style.height = 1f;
            line.style.backgroundColor = new Color(0.80f, 0.72f, 0.50f, 0.22f);
            line.style.marginTop = 10f;
            line.style.marginBottom = 14f;
            return line;
        }

        private VisualElement BuildFeedbackBlock()
        {
            var block = new VisualElement();
            block.style.alignItems = Align.Center;

            bool hasUrl = !string.IsNullOrWhiteSpace(feedbackUrl);
            bool hasMail = !string.IsNullOrWhiteSpace(contactEmail);

            if (!hasUrl && !hasMail)
            {
                var none = new Label("（尚未配置反馈问卷：把链接填到本组件的 feedbackUrl 上即可）");
                none.style.fontSize = 15f;
                none.style.color = MutedColor;
                none.style.whiteSpace = WhiteSpace.Normal;
                none.style.unityTextAlign = TextAnchor.MiddleCenter;
                block.Add(none);
                return block;
            }

            var lead = new Label(hasUrl ? "想说的话，写在这里（约 3 分钟）：" : "想说的话，发到这里：");
            lead.style.fontSize = 17f;
            lead.style.color = BodyColor;
            lead.style.unityTextAlign = TextAnchor.MiddleCenter;
            lead.style.marginBottom = 10f;
            block.Add(lead);

            if (hasUrl)
            {
                var urlLabel = new Label(feedbackUrl);
                urlLabel.style.fontSize = 16f;
                urlLabel.style.color = new Color(0.93f, 0.86f, 0.66f, 1f);
                urlLabel.style.whiteSpace = WhiteSpace.Normal;
                urlLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                urlLabel.style.marginBottom = 12f;
                block.Add(urlLabel);

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.justifyContent = Justify.Center;

                row.Add(MakeButton("打开问卷", () =>
                {
                    if (!string.IsNullOrWhiteSpace(feedbackUrl))
                        Application.OpenURL(feedbackUrl);
                }));

                row.Add(MakeButton("复制链接", () => Copy(feedbackUrl, "问卷链接已复制")));

                block.Add(row);
            }

            if (hasMail)
            {
                var mailLabel = new Label(contactEmail);
                mailLabel.style.fontSize = 15f;
                mailLabel.style.color = MutedColor;
                mailLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                mailLabel.style.marginTop = hasUrl ? 14f : 0f;
                mailLabel.style.marginBottom = 8f;
                block.Add(mailLabel);

                var mailRow = new VisualElement();
                mailRow.style.flexDirection = FlexDirection.Row;
                mailRow.style.justifyContent = Justify.Center;
                mailRow.Add(MakeButton("复制邮箱", () => Copy(contactEmail, "邮箱已复制")));
                block.Add(mailRow);
            }

            return block;
        }

        /// <summary>
        /// 「你的一生」情感中心块（P3.5）。
        ///
        /// 【为什么通关那一刻最该看日记】
        /// 玩家在第一章里断断续续写下的句子，单独看是碎片；通关瞬间把它们
        /// 拼成一篇长文，就是「这是我走过的一生」的顿悟时刻。情绪价值最高，
        /// 也最值得被留下来——所以提供「复制全文 / 导出你的一生」两个出口。
        ///
        /// 【空日记的兜底】
        /// 若玩家一句没写，LifeSummaryGenerator 会返回一段温柔的留白文案，
        /// 而不是报错或空面板，保证这个区块永远可展示、可导出。
        /// </summary>
        private VisualElement BuildLifeSummaryBlock()
        {
            var block = new VisualElement();
            block.style.alignItems = Align.Center;

            var lead = new Label("这是你写下的——你的一生：");
            lead.style.fontSize = 17f;
            lead.style.color = BodyColor;
            lead.style.unityTextAlign = TextAnchor.MiddleCenter;
            lead.style.marginBottom = 10f;
            block.Add(lead);

            // 拼接全文（含空日记的兜底文案）。
            var text = LifeSummaryGenerator.Build(SaveSystem.Instance?.Current);

            // 长文可滚动预览：窄屏不溢出，且保留低饱和暖色边框规范。
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.maxHeight = 200f;
            scroll.style.width = Length.Percent(100f);
            scroll.style.backgroundColor = new Color(0.06f, 0.06f, 0.08f, 0.90f);
            scroll.style.borderLeftWidth = 1f;
            scroll.style.borderRightWidth = 1f;
            scroll.style.borderTopWidth = 1f;
            scroll.style.borderBottomWidth = 1f;
            scroll.style.borderLeftColor = Border;
            scroll.style.borderRightColor = Border;
            scroll.style.borderTopColor = Border;
            scroll.style.borderBottomColor = Border;
            scroll.style.borderTopLeftRadius = 10f;
            scroll.style.borderTopRightRadius = 10f;
            scroll.style.borderBottomLeftRadius = 10f;
            scroll.style.borderBottomRightRadius = 10f;
            scroll.style.paddingLeft = 16f;
            scroll.style.paddingRight = 16f;
            scroll.style.paddingTop = 14f;
            scroll.style.paddingBottom = 14f;
            scroll.style.marginBottom = 12f;

            var body = new Label(text);
            body.style.fontSize = 15f;
            body.style.color = BodyColor;
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.unityTextAlign = TextAnchor.UpperLeft;
            scroll.Add(body);
            block.Add(scroll);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.Center;

            row.Add(MakeButton("复制全文", () => Copy(text, "「你的一生」已复制")));
            row.Add(MakeButton("导出你的一生", () =>
            {
                var path = LifeSummaryGenerator.ExportToFile(SaveSystem.Instance?.Current);
                if (string.IsNullOrEmpty(path))
                {
                    ToastUI.Show("导出失败，请查看日志", 2f);
                    return;
                }

                // 导出同时把全文塞进剪贴板：玩家不必去翻 persistentDataPath 也能粘贴分享。
                Copy(text, "「你的一生」已复制到剪贴板");
                ToastUI.Show("已导出：你的一生.txt", 2.2f);
                Debug.Log("[Life] 已导出「你的一生」到：" + path);
            }));

            block.Add(row);
            return block;
        }

        private VisualElement BuildFooter()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 6f;

            row.Add(MakeButton("继续在镇上走走", () => HideInternal()));
            row.Add(MakeButton("再玩一次", OnRestart));
            row.Add(MakeButton("退出游戏", OnQuit));

            return row;
        }

        private static Button MakeButton(string text, System.Action onClick)
        {
            var btn = new Button(onClick);
            btn.text = text;
            btn.style.fontSize = 16f;
            btn.style.paddingLeft = 16f;
            btn.style.paddingRight = 16f;
            btn.style.paddingTop = 9f;
            btn.style.paddingBottom = 9f;
            btn.style.marginLeft = 5f;
            btn.style.marginRight = 5f;
            btn.style.borderTopLeftRadius = 10f;
            btn.style.borderTopRightRadius = 10f;
            btn.style.borderBottomLeftRadius = 10f;
            btn.style.borderBottomRightRadius = 10f;
            btn.style.backgroundColor = new Color(0.16f, 0.15f, 0.19f, 0.95f);
            btn.style.borderLeftWidth = 1f;
            btn.style.borderRightWidth = 1f;
            btn.style.borderTopWidth = 1f;
            btn.style.borderBottomWidth = 1f;
            btn.style.borderLeftColor = Border;
            btn.style.borderRightColor = Border;
            btn.style.borderTopColor = Border;
            btn.style.borderBottomColor = Border;
            btn.style.color = BodyColor;
            return btn;
        }

        private static void Copy(string value, string toast)
        {
            if (string.IsNullOrEmpty(value)) return;
            GUIUtility.systemCopyBuffer = value;
            ToastUI.Show(toast, 1.8f);
        }

        // ============ 显示 / 隐藏 ============

        private void ShowInternal()
        {
            if (!_built) EnsureBuilt();
            if (_root == null) return;

            _root.style.display = DisplayStyle.Flex;
            _root.style.opacity = 0f;
            _fade = 0f;
            _shown = true;

            // 感谢屏期间锁输入：否则玩家一边读问卷说明，一边还能用 WASD 把人走丢。
            if (!_holdsLock)
            {
                InputLock.Lock(InputLockSource.Cutscene);
                _holdsLock = true;
            }
        }

        private void HideInternal()
        {
            if (_root != null) _root.style.display = DisplayStyle.None;
            _shown = false;
            ReleaseLock();
        }

        private void ReleaseLock()
        {
            if (!_holdsLock) return;
            _holdsLock = false;
            InputLock.Unlock(InputLockSource.Cutscene);
        }

        // ============ 按钮行为 ============

        /// <summary>
        /// 再玩一次：重置章节静态进度后重载当前场景。
        ///
        /// 【为什么必须先重置静态进度】
        /// 章节进度是静态字段。只重载场景的话，新场景的 Director 读到的是
        /// "已通关"状态，玩家会直接落到终态——故事不会重来，这一键就成了摆设。
        /// </summary>
        private void OnRestart()
        {
            ReleaseLock();
            Chapter1Director.ResetProgress();
            StartCoroutine(ReloadScene());
        }

        private IEnumerator ReloadScene()
        {
            // 等一帧再切：让按钮的点击事件走完，避免在同一帧内卸载正在响应的 UI。
            yield return null;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void OnQuit()
        {
            ReleaseLock();

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
