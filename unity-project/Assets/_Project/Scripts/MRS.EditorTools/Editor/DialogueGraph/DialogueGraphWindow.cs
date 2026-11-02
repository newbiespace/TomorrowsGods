using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;
// 命名空间末段与运行时类型 DialogueGraph 同名，裸写会被外层命名空间遮蔽（CS0118），统一走别名。
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;
// ObjectField 是 Editor-only 控件，不在 UnityEngine.UIElements 里。
// 判定依据（本机 6000.3.13f1 程序集扫描）：类型名字符串在任何 UnityEngine.* 程序集中零出现，
// 只出现在 UnityEditor.* 模块；已知的 editor-only 控件 PropertyField 呈完全相同的分布。
// 用别名而非整段 using，避免与同文件的 UnityEngine.UIElements 产生二义性。
using ObjectField = UnityEditor.UIElements.ObjectField;

namespace MRS.EditorTools.DialogueGraph
{
    /// <summary>
    /// 新建节点的种类。用一个带种类的回调而不是堆三个 <c>Action&lt;Vector2&gt;</c> 参数 ——
    /// 参数列表会随节点种类无限增长，而种类只会越来越多。
    ///
    /// 【为什么放在命名空间级别而不是窗口类的嵌套类型】
    /// <c>DialogueGraphView</c> 是独立的顶层类，访问不到窗口类的私有嵌套类型。
    /// </summary>
    /// 【为什么是 public】
    /// 它出现在 <c>DialogueGraphView</c> 的 public 构造函数签名里 ——
    /// 用 internal 会触发 CS0051（参数类型可访问性低于方法）。
    public enum NewNodeKind
    {
        /// <summary>普通台词节点。</summary>
        Talk,

        /// <summary>跨文件跳转节点（T-03）。</summary>
        Jump,

        /// <summary>图鉴节点（T-02）。</summary>
        Collect,
    }

    /// <summary>
    /// 对话图编辑器窗口：把 DialogueGraph 资产画成可拖拽的节点图。
    ///
    /// <para>版本：v1.0｜状态：待评审（T-01 第 3 个交付文件）｜作者角色：AI 智能体｜最后更新：2026-10-29</para>
    ///
    /// 【职责】
    /// 窗口 UI、资产绑定、保存与关闭流程、GraphView 事件接线。数据的读写一律转给
    /// <c>DialogueGraphViewModel</c>，本文件不直接改 <c>graph.nodes</c>。
    ///
    /// 【为什么这是本项目最高杠杆的工具】
    /// 内容越多，工具越值钱；而工具越早做越值钱（<c>30-技术/03</c> §6.1）。
    /// 第 1 章 40–60 个节点、120–180 个选项，靠 Inspector 翻数组改分支是不可持续的。
    ///
    /// 【事件纪律】依据 <c>90-技术规范/05</c> §4.3 M5：编辑器工具订阅事件后必须显式释放。
    /// 本窗口订阅了 ① ViewModel 的三个 L1 直连事件 ② GraphView 的 graphViewChanged
    /// ③ AssemblyReloadEvents.beforeAssemblyReload —— 全部在 <c>OnDestroy</c> / 换资产时成对释放，不靠 GC 兜底。
    /// 选中变化改用元素级 <c>RegisterCallback</c>（随元素销毁自动释放，不存在退订失效问题）。
    /// </summary>
    public class DialogueGraphWindow : EditorWindow
    {
        private const string WindowTitle = "对话图编辑器";
        private const string MenuPath = "MRS/工具/对话图编辑器 %#g";

        /// <summary>记住上次打开的资产。用途见 <c>RestoreLastAsset</c>：关闭弹窗选「取消」后重开窗口要能回到现场。</summary>
        private const string LastAssetGuidPrefsKey = "MRS.DialogueGraph.LastAssetGuid";

        // ===== 字段 =====

        private DialogueGraphAsset _asset;
        private DialogueGraphViewModel _viewModel;
        private DialogueGraphView _graphView;

        private ObjectField _assetField;
        private Button _saveButton;
        private Button _validateButton;
        private Button _layoutButton;
        private Label _nodeCountLabel;
        private Label _dirtyLabel;
        private Label _statusLabel;
        private VisualElement _emptyHint;

        /// <summary>全部节点视图（台词 + 跳转，T-03 起）。键为节点 id。</summary>
        private readonly Dictionary<string, IDialogueNodeView> _nodeViews =
            new Dictionary<string, IDialogueNodeView>();

        /// <summary>重建视图期间抑制 graphViewChanged —— 否则「重建时删除旧元素」会被当成用户删节点处理。</summary>
        private bool _isRebuilding;

        /// <summary>
        /// 正在处理 GraphView 变更（OnGraphViewChanged 回调内）。
        /// 此时由数据层同步抛出的 OnStructureChanged 必须延后到回调结束再重建 ——
        /// 否则 RebuildGraphView 会再调一次 DeleteElements，与正在被遍历的
        /// change.elementsToRemove 争用同一份列表，抛出「Collection was modified」。
        /// </summary>
        private bool _inGraphViewChange;

        /// <summary>OnGraphViewChanged 期间累积的结构变更，回调结束后统一重建一次。</summary>
        private bool _pendingRebuild;

        /// <summary>域重载（改代码触发编译）时抑制关闭弹窗 —— 否则每次编译都弹一次三选，无法忍受。</summary>
        private bool _suppressClosePrompt;

        // ===== 菜单与生命周期 =====

        /// <summary>打开窗口。快捷键 Ctrl+Shift+G（% = Ctrl，# = Shift）。</summary>
        [MenuItem(MenuPath)]
        public static void OpenWindow()
        {
            var window = GetWindow<DialogueGraphWindow>();
            window.titleContent = new GUIContent(WindowTitle);
            window.minSize = new Vector2(900f, 600f);
            window.Show();
        }

        private void OnEnable()
        {
            // 与 OnDisable 成对：域重载前把「关闭弹窗」关掉，编译不再被打断
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private void OnDisable()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        }

        private void OnBeforeAssemblyReload()
        {
            _suppressClosePrompt = true;
        }

        /// <summary>构建窗口 UI。未绑定资产时只显示引导（R10）。</summary>
        private void CreateGUI()
        {
            var root = rootVisualElement;

            root.Add(BuildToolbar());

            _graphView = new DialogueGraphView(OnCreateNodeRequested);
            _graphView.style.flexGrow = 1f;
            _graphView.graphViewChanged += OnGraphViewChanged;
            // 选中变化用元素级回调而不是 onSelectionChanged：
            // 元素回调随元素销毁自动释放，不需要手写退订 —— 手写退订一旦用 lambda 就会因为委托实例不同而失效。
            _graphView.RegisterCallback<MouseUpEvent>(evt => UpdateStatusBar());
            root.Add(_graphView);

            // 引导层：与 GraphView 叠在同一格，未绑定资产时显示
            _emptyHint = new Label(
                "未绑定 DialogueGraph 资产。\n\n" +
                "在上方选择框拖入一个 .asset，\n或在 Project 面板右键 Create / MRS / Dialogue Graph 新建。\n\n" +
                "本工具不会自动创建任何资产。");
            _emptyHint.style.flexGrow = 1f;
            _emptyHint.style.unityTextAlign = TextAnchor.MiddleCenter;
            _emptyHint.style.color = new Color(0.62f, 0.62f, 0.66f, 1f);
            _emptyHint.style.display = DisplayStyle.Flex;
            root.Add(_emptyHint);

            _statusLabel = new Label("就绪");
            _statusLabel.style.fontSize = 10f;
            _statusLabel.style.paddingLeft = 6f;
            _statusLabel.style.paddingTop = 3f;
            _statusLabel.style.borderTopWidth = 1f;
            _statusLabel.style.borderTopColor = new Color(0.4f, 0.4f, 0.4f, 1f);
            root.Add(_statusLabel);

            _graphView.style.display = DisplayStyle.None;
            UpdateToolbarState();
            RestoreLastAsset();
        }

        /// <summary>
        /// 恢复上次打开的资产。存在的唯一理由：关闭弹窗里选「取消」时，
        /// Unity 已经把窗口销毁了、无法真正阻止关闭，只能重开一个新窗口；
        /// 不记住上次资产的话，「取消」等于把人踢回空白界面。
        /// 这里按 GUID 定位，不是 FindObjectOfType / Resources.Load（R6）。
        /// </summary>
        private void RestoreLastAsset()
        {
            if (_assetField == null) return;
            string guid = EditorPrefs.GetString(LastAssetGuidPrefsKey, string.Empty);
            if (string.IsNullOrEmpty(guid)) return;

            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) return;

            var asset = AssetDatabase.LoadAssetAtPath<DialogueGraphAsset>(path);
            if (asset == null) return;

            // 赋值会触发 RegisterValueChangedCallback → BindAsset
            _assetField.value = asset;
        }

        private void OnDestroy()
        {
            // 严格释放：ViewModel 订阅者 + GraphView 事件（90-技术规范/05 §4.3 M5）
            _viewModel?.Dispose();
            if (_graphView != null)
                _graphView.graphViewChanged -= OnGraphViewChanged;

            if (_viewModel == null || !_viewModel.IsDirty) return;
            if (_suppressClosePrompt) return;

            int choice = EditorUtility.DisplayDialogComplex(
                "对话图编辑器",
                "当前对话图有未保存的修改。关闭前要保存吗？",
                "保存", "丢弃", "取消");

            if (choice == 0) SaveAsset();
            else if (choice == 2)
            {
                // 取消：Unity 在 OnDestroy 里已经无法阻止关闭，只能重开一个窗口。
                // 资产绑定由 RestoreLastAsset() 从 EditorPrefs 恢复；未落盘的改动仍在资产对象上，不会丢。
                EditorApplication.delayCall += OpenWindow;
            }
        }

        // ===== 工具条 =====

        private VisualElement BuildToolbar()
        {
            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.paddingTop = 3f;
            toolbar.style.paddingBottom = 3f;
            toolbar.style.paddingLeft = 4f;
            toolbar.style.paddingRight = 4f;
            toolbar.style.borderBottomWidth = 1f;
            toolbar.style.borderBottomColor = new Color(0.4f, 0.4f, 0.4f, 1f);

            // 资产选择：只用显式引用，不做 FindAssets / Resources.Load（R6）
            _assetField = new ObjectField("对话图") { objectType = typeof(DialogueGraphAsset) };
            _assetField.style.width = 220f;
            _assetField.RegisterValueChangedCallback(evt =>
                BindAsset(evt.newValue as DialogueGraphAsset));
            toolbar.Add(_assetField);

            _validateButton = new Button(RunValidation) { text = "检查断链" };
            toolbar.Add(_validateButton);

            _layoutButton = new Button(RunAutoLayout) { text = "整理布局" };
            toolbar.Add(_layoutButton);

            _saveButton = new Button(SaveAsset) { text = "保存" };
            toolbar.Add(_saveButton);

            _nodeCountLabel = new Label("节点 0");
            _nodeCountLabel.style.marginLeft = 8f;
            toolbar.Add(_nodeCountLabel);

            // 未保存标识（R8）：丢台词是个人开发最痛的事故，必须一眼看见
            _dirtyLabel = new Label();
            _dirtyLabel.style.marginLeft = 8f;
            _dirtyLabel.style.color = new Color(0.92f, 0.45f, 0.30f, 1f);
            toolbar.Add(_dirtyLabel);

            return toolbar;
        }

        private void UpdateToolbarState()
        {
            bool hasAsset = _asset != null;
            if (_saveButton != null) _saveButton.SetEnabled(hasAsset);
            if (_validateButton != null) _validateButton.SetEnabled(hasAsset);
            if (_layoutButton != null) _layoutButton.SetEnabled(hasAsset);

            if (_nodeCountLabel != null)
                _nodeCountLabel.text = hasAsset ? "节点 " + _viewModel.NodeCount : "节点 0";

            bool dirty = _viewModel != null && _viewModel.IsDirty;
            if (_dirtyLabel != null) _dirtyLabel.text = dirty ? "● 未保存" : string.Empty;

            // R8：标题也加 *，窗口失焦时仍能看见
            titleContent = new GUIContent(WindowTitle + (dirty ? " *" : string.Empty));
        }

        // ===== 资产绑定 =====

        private void BindAsset(DialogueGraphAsset asset)
        {
            // 换资产前先释放旧订阅：ViewModel 的事件订阅者一次性清空
            _viewModel?.Dispose();

            _asset = asset;
            _viewModel = asset != null ? new DialogueGraphViewModel(asset) : null;

            // 记住本次绑定，供「取消关闭后重开」恢复现场
            if (asset != null)
            {
                string path = AssetDatabase.GetAssetPath(asset);
                string guid = string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path);
                if (!string.IsNullOrEmpty(guid)) EditorPrefs.SetString(LastAssetGuidPrefsKey, guid);
            }

            if (_viewModel != null)
            {
                _viewModel.OnStructureChanged += OnStructureChanged;
                _viewModel.OnNodeChanged += OnNodeContentChanged;
                _viewModel.OnDirtyChanged += OnDirtyFlagChanged;
            }

            bool hasAsset = _viewModel != null;
            if (_graphView != null)
                _graphView.style.display = hasAsset ? DisplayStyle.Flex : DisplayStyle.None;
            if (_emptyHint != null)
                _emptyHint.style.display = hasAsset ? DisplayStyle.None : DisplayStyle.Flex;

            RebuildGraphView();
            UpdateToolbarState();
            UpdateStatusBar();
        }

        // ===== 视图重建 =====

        /// <summary>按当前数据重建全部节点与连线。结构变化（增删节点/改名）时调用。</summary>
        private void RebuildGraphView()
        {
            _nodeViews.Clear();
            if (_graphView == null) return;

            _isRebuilding = true;
            _graphView.DeleteElements(_graphView.graphElements.ToList());

            if (_viewModel == null)
            {
                _isRebuilding = false;
                return;
            }

            foreach (var node in _viewModel.Nodes)
            {
                if (node == null) continue;

                // 按显式 NodeKind 渲染成两种视图（方案 A）：跳转节点有独立的
                // 外观与校验 UI，且没有输出端口 —— 它是本图的出口，不存在后继。
                // EffectiveKind 在 NodeKind=Jump 时直接命中；旧资产（kind 默认 Talk 但带地址）
                // 也能借此正确显示为跳转节点，无需迁移。
                IDialogueNodeView view = node.EffectiveKind == NodeKind.Jump
                    ? new JumpNodeView(node, _viewModel)
                    : new DialogueNodeView(node, _viewModel);

                ((Node)view).SetPosition(_viewModel.GetNodeRect(node.nodeId));
                _graphView.AddElement((Node)view);
                if (!string.IsNullOrEmpty(node.nodeId)) _nodeViews[node.nodeId] = view;
            }

            // 连线：一个节点第 i 条出边 = 它的第 i 个选项（规格 3.2）。
            // 只有台词节点能当起点（跳转节点没有输出端口）；
            // 选项级跳转（jumpToGraphAddress 非空）运行时直接切图，不画图内连线。
            foreach (var node in _viewModel.Nodes)
            {
                if (node?.choices == null) continue;
                if (!_nodeViews.TryGetValue(node.nodeId, out var sourceView)) continue;
                if (sourceView is not DialogueNodeView talkSource) continue;

                foreach (var choice in node.choices)
                {
                    if (choice == null || string.IsNullOrEmpty(choice.nextNodeId)) continue;
                    if (!string.IsNullOrWhiteSpace(choice.jumpToGraphAddress)) continue;
                    if (!_nodeViews.TryGetValue(choice.nextNodeId, out var targetView)) continue;

                    var edge = talkSource.OutputPort.ConnectTo(targetView.InputPort);
                    _graphView.AddElement(edge);
                }
            }

            _isRebuilding = false;
        }

        /// <summary>只刷新单个节点的内容（不重建元素）—— 正在输入时被重建会丢光标。</summary>
        private void OnNodeContentChanged(DialogueNode node)
        {
            if (node == null) return;
            if (_nodeViews.TryGetValue(node.nodeId, out var view)) view.Refresh();
            UpdateStatusBar();
        }

        private void OnStructureChanged()
        {
            // 正在处理 GraphView 变更时，数据结构已经改好、但视图重建必须等到
            // OnGraphViewChanged 回调结束之后（见 _inGraphViewChange / _pendingRebuild），
            // 否则 RebuildGraphView 的 DeleteElements 会与正在被遍历的列表冲突。
            if (_inGraphViewChange)
            {
                _pendingRebuild = true;
                return;
            }

            RebuildGraphView();
            UpdateToolbarState();
            UpdateStatusBar();
        }

        private void OnDirtyFlagChanged(bool dirty)
        {
            UpdateToolbarState();
        }

        // ===== GraphView 事件：连线 ⇄ 选项 =====

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (_isRebuilding || _viewModel == null) return change;

            // 标记进入变更处理：期间数据层抛出的 OnStructureChanged 一律延后到回调结束再重建，
            // 避免 RebuildGraphView 重入 DeleteElements 改动正在被遍历的 elementsToRemove 列表。
            _inGraphViewChange = true;
            try
            {
                if (change.edgesToCreate != null)
                {
                    foreach (var edge in change.edgesToCreate)
                        HandleEdgeCreated(edge);
                }

                if (change.elementsToRemove != null)
                {
                    // 快照：GraphView 在回调返回后仍会持有并操作这份列表，
                    // 直接遍历原列表会在重入点后抛出「Collection was modified」。
                    var toRemove = new List<GraphElement>(change.elementsToRemove);
                    foreach (var element in toRemove)
                    {
                        if (element is Edge edge) HandleEdgeRemoved(edge);
                        else if (element is IDialogueNodeView nodeView) HandleNodeRemoved(nodeView);
                    }
                }
            }
            finally
            {
                _inGraphViewChange = false;
            }

            // 位置变化不在这里处理：DialogueNodeView.SetPosition 已经写回视图模型。
            // 若期间累积了结构变更，等本次 GraphView 变更彻底处理完（_inGraphViewChange=false）再重建，
            // 这样 RebuildGraphView 内部的 DeleteElements 不会再与任何进行中的枚举争用。
            if (_pendingRebuild)
            {
                _pendingRebuild = false;
                RebuildGraphView();
            }

            return change;
        }

        private void HandleEdgeCreated(Edge edge)
        {
            var source = edge?.output?.node as DialogueNodeView;
            var target = edge?.input?.node as IDialogueNodeView;
            if (source == null || target == null) return;

            // 一条新连线 = 一个新选项（规格 3.2）。
            // source 用 DialogueNodeView（跳转节点没有输出端口，天然当不了起点）；
            // target 用契约类型 —— 线连到跳转节点是完全合法的（本图的出口）。
            _viewModel.AddChoice(source.NodeId, target.NodeId);
        }

        private void HandleEdgeRemoved(Edge edge)
        {
            var source = edge?.output?.node as DialogueNodeView;
            if (source == null) return;

            int index = GetChoiceIndexOfEdge(edge, source);
            if (index < 0) return;
            _viewModel.RemoveChoice(source.NodeId, index);
        }

        /// <summary>
        /// 求某条边是源节点的第几条出边 —— 出边顺序与 <c>choices</c> 顺序一一对应。
        /// </summary>
        private static int GetChoiceIndexOfEdge(Edge edge, DialogueNodeView source)
        {
            int index = 0;
            foreach (var connection in source.OutputPort.connections)
            {
                if (connection == null) continue;
                if (connection == edge) return index;
                index++;
            }
            return -1;
        }

        private void HandleNodeRemoved(IDialogueNodeView nodeView)
        {
            // 级联删除走节点自己的右键菜单 / Ctrl+D；这里只处理「选中后按 Delete」的单点删除
            _viewModel.RemoveNode(nodeView.NodeId);
        }

        // ===== 新建节点 =====

        /// <summary>
        /// 空白处右键 → 新建节点。坐标从鼠标位置换算到 GraphView 内容坐标系。
        /// </summary>
        private void OnCreateNodeRequested(NewNodeKind kind, Vector2 localPosition)
        {
            if (_viewModel == null) return;

            switch (kind)
            {
                case NewNodeKind.Jump:
                    _viewModel.AddJumpNode(string.Empty, string.Empty, localPosition);
                    break;
                case NewNodeKind.Collect:
                    // id 留空由策划填 —— 建节点时还不知道要埋哪一条
                    _viewModel.AddCollectNode(string.Empty, localPosition);
                    break;
                default:
                    _viewModel.AddNode(string.Empty, string.Empty, localPosition);
                    break;
            }
        }

        // ===== 按钮动作 =====

        /// <summary>检查断链 + 跨文件跳转 + 图鉴 + 超长文本。结果走 Console（照 AnchorValidator.Report 的格式，不弹窗）。</summary>
        private void RunValidation()
        {
            if (_viewModel == null) return;

            var errors = _viewModel.CollectBrokenLinks();
            ReportIssues(errors, _viewModel.NodeCount);

            // 跳转目标检查（T-03）：地址格式 / 目标图存在 / 目标节点存在。
            // Error 级会阻断保存 —— 运行时遇到会降级结束对话，保存前必须拦住。
            // 只在非空时上报：ReportIssues 对空列表会打印「✅ 全部完整」，三份检查连调会刷三遍。
            var jumpIssues = _viewModel.CollectJumpIssues();
            if (jumpIssues.Count > 0) ReportIssues(jumpIssues, _viewModel.NodeCount);

            // 图鉴 id 检查（T-02）：含空白字符等会导致存档无法匹配的问题。
            var codexIssues = _viewModel.CollectCodexIssues();
            if (codexIssues.Count > 0) ReportIssues(codexIssues, _viewModel.NodeCount);

            // 超长文本只告警，不判废（规格 3.2、验收 D3）
            DialogueGraphViewModel.ReportTextLengthIssues(_viewModel.CollectTextLengthIssues());

            int total = errors.Count + jumpIssues.Count + codexIssues.Count;
            _statusLabel.text = total == 0
                ? "检查完成：无断链"
                : "检查完成：发现 " + total + " 个问题，详见 Console";
        }

        private void ReportIssues(List<string> errors, int nodeCount)
        {
            string scope = _asset != null ? _asset.name : "(未绑定)";
            if (errors == null || errors.Count == 0)
            {
                Debug.Log($"[对话图] ✅ {scope}：{nodeCount} 个节点全部完整。");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"[对话图] ⚠️ {scope}：{nodeCount} 个节点中发现 {errors.Count} 个问题：");
            foreach (var e in errors) sb.AppendLine("  · " + e);
            Debug.LogWarning(sb.ToString());
        }

        private void RunAutoLayout()
        {
            if (_viewModel == null) return;
            _viewModel.AutoLayout();
            foreach (var kv in _nodeViews) kv.Value.SyncPositionFromModel();
            // UX：整理布局后自动框选全部节点，避免节点散到视口外看不见
            _graphView.FrameAll();
            _statusLabel.text = "已整理布局";
        }

        /// <summary>
        /// 保存。R9：保存前自动跑一次断链检查，有错就阻止保存并列出全部问题。
        /// </summary>
        private void SaveAsset()
        {
            if (_asset == null || _viewModel == null) return;

            var errors = _viewModel.CollectBrokenLinks();

            // 跳转 Error（目标图/节点不存在等）与断链同级对待：运行时会降级结束对话，
            // 落盘前必须拦住。Warning（地址待补）不阻断 —— 写作中间态不该被卡。
            var jumpErrors = _viewModel.CollectJumpIssues(errorsOnly: true);

            // 图鉴 Error（id 含空白等）同样阻断：这类 id 进存档后无法安全匹配。
            var codexErrors = _viewModel.CollectCodexIssues(errorsOnly: true);

            if (errors.Count > 0 || jumpErrors.Count > 0 || codexErrors.Count > 0)
            {
                ReportIssues(errors, _viewModel.NodeCount);
                ReportIssues(jumpErrors, _viewModel.NodeCount);
                ReportIssues(codexErrors, _viewModel.NodeCount);
                Debug.LogError("[对话图] 存在断链、无法成立的跳转或非法图鉴 id，已阻止保存。请修复后重试。");
                _statusLabel.text = "保存被阻止：存在 "
                    + (errors.Count + jumpErrors.Count + codexErrors.Count) + " 个问题";
                return;
            }

            // 超长文本不阻断保存，只告警
            DialogueGraphViewModel.ReportTextLengthIssues(_viewModel.CollectTextLengthIssues());

            _viewModel.SavePositions();
            EditorUtility.SetDirty(_asset);
            AssetDatabase.SaveAssetIfDirty(_asset);   // 不用 SaveAssets() 全量保存，避免弄脏版本库
            _viewModel.ClearDirty();

            UpdateToolbarState();
            _statusLabel.text = "已保存 " + _asset.name;
        }

        // ===== 状态栏 =====

        private void UpdateStatusBar()
        {
            if (_statusLabel == null) return;
            if (_viewModel == null)
            {
                _statusLabel.text = "就绪（未绑定资产）";
                return;
            }

            // 两种节点视图都算「已选节点」（T-03）
            var selected = _graphView?.selection
                .OfType<Node>().OfType<IDialogueNodeView>().ToList();
            if (selected == null || selected.Count == 0)
            {
                // 未选中时把「埋了几处图鉴」带上 —— 图鉴是散落在图里的隐藏资源，
                // 没有一个总数就只能靠肉眼逐个节点扫。
                int codex = _viewModel.CollectPointCount;
                _statusLabel.text = codex > 0
                    ? $"节点 {_viewModel.NodeCount}｜图鉴 {codex}"
                    : "节点 " + _viewModel.NodeCount;
                return;
            }

            var view = selected[selected.Count - 1];
            var node = view.Node;
            if (node == null)
            {
                _statusLabel.text = "节点 " + _viewModel.NodeCount;
                return;
            }

            // 跳转节点显示跳转目标，说话人/选项数对它没有意义
            if (node.EffectiveKind == NodeKind.Jump)
            {
                string entry = string.IsNullOrWhiteSpace(node.jumpToNodeId)
                    ? "默认入口"
                    : node.jumpToNodeId.Trim();
                _statusLabel.text = $"已选 {node.nodeId}｜跳转 → " +
                    $"{node.jumpToGraphAddress} / {entry}";
                return;
            }

            int choices = node.choices != null ? node.choices.Count : 0;
            string speaker = string.IsNullOrEmpty(node.speaker) ? "未命名" : node.speaker;
            _statusLabel.text = $"已选 {node.nodeId}｜{speaker}｜{_viewModel.GetNodePreview(node.nodeId)}｜选项 × {choices}";
        }
    }

    /// <summary>
    /// GraphView 本体。只做三件事：背景网格与基础操作、右键空白处「添加节点」、端口兼容判定。
    /// 业务一律回调给窗口，本类不碰数据。
    /// </summary>
    public class DialogueGraphView : GraphView
    {
        private readonly System.Action<NewNodeKind, Vector2> _onCreateNode;

        /// <summary>构造。<paramref name="onCreateNode"/> 接收「内容坐标系」下的落点与节点种类。</summary>
        public DialogueGraphView(System.Action<NewNodeKind, Vector2> onCreateNode)
        {
            _onCreateNode = onCreateNode;

            // 背景网格
            Insert(0, new GridBackground());

            // 内置操作：缩放、拖画布、拖节点、框选、点选。
            // 不做自定义缩放增强（R13），用内置的即可。
            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());
            this.AddManipulator(new ClickSelector());
        }

        /// <summary>
        /// 空白处右键菜单：添加台词 / 跳转 / 图鉴节点。
        /// 不做复制粘贴 —— 5 章规模不值得，且极易产生 id 冲突（规格 3.2）。
        /// </summary>
        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            Vector2 localPosition = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("添加节点",
                action => _onCreateNode?.Invoke(NewNodeKind.Talk, localPosition));
            evt.menu.AppendAction("添加跳转节点",
                action => _onCreateNode?.Invoke(NewNodeKind.Jump, localPosition));
            evt.menu.AppendAction("添加图鉴节点",
                action => _onCreateNode?.Invoke(NewNodeKind.Collect, localPosition));
            base.BuildContextualMenu(evt);
        }

        /// <summary>
        /// 端口可连判定：方向必须相反；允许自环（对话里「再问一次」天然成环，不能因此禁掉）。
        /// </summary>
        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            var compatible = new List<Port>();
            if (startPort == null) return compatible;

            foreach (var port in ports.ToList())
            {
                if (port == null || port == startPort) continue;
                if (port.node == null) continue;
                if (port.direction == startPort.direction) continue;
                compatible.Add(port);
            }
            return compatible;
        }
    }
}
