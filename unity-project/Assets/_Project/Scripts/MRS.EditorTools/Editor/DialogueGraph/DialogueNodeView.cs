using System;
using System.Collections.Generic;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;

namespace MRS.EditorTools.DialogueGraph
{
    /// <summary>
    /// 单个对话节点的可视化视图。
    ///
    /// <para>版本：v1.0｜状态：待评审（T-01 第 2 个交付文件）｜作者角色：AI 智能体｜最后更新：2026-10-29</para>
    ///
    /// 【职责边界】
    /// 只负责「一个节点长什么样 + 把编辑动作转给视图模型」。不订阅任何事件（由窗口统一订阅后转调 <c>Refresh()</c>），
    /// 依据 <c>90-技术规范/05</c> §4.3 M5：编辑器工具持有订阅必须有明确释放点，本类的生命周期由 GraphView 托管、
    /// 没有可靠的 OnDestroy 时机，因此订阅一律上提到窗口层。
    ///
    /// 【为什么正文与说话人可编辑，而不只是显示摘要】
    /// 规格 3.2 写的是显示「text 摘要（单行，截断到 20 字）」。若只显示不可编辑，策划改一句台词仍要回 Inspector
    /// 翻数组 —— 那这个工具就失去存在意义了。故正文与说话人做成可编辑控件，摘要改用于「选项行的目标预览」
    /// （R7：必须显示这一支通向哪里）与字数角标。这是对规格 3.2 的一处补充，请评审确认。
    ///
    /// 【为什么条件区单独封装成 BuildConditionArea()】
    /// 未来条件表达式必然要扩成 and/or 组合（多组条件 + 与/或 选择）。数据层 <c>DialogueChoice.condition</c>
    /// 仍是字符串，届时只需替换 <c>BuildConditionArea()</c> 的方法体（换成多组条件行 + 下拉），
    /// 本类其余部分与运行时 <c>DialogueRunner</c> 都不用动。输入框的位置今天就留在这里。
    /// </summary>
    public class DialogueNodeView : Node, IDialogueNodeView
    {
        // ===== 样式常量（颜色一律避开纯黑纯白，且颜色之外必有文字说明，满足色觉友好） =====

        /// <summary>条件圆点的橙色。表示该选项带门槛 —— 策划要一眼看出「这里有条件」。</summary>
        private static readonly Color ConditionDotColor = new Color(0.95f, 0.62f, 0.20f, 1f);

        /// <summary>字数超限提示色（琥珀红）。同时有文字说明，不只靠颜色传达。</summary>
        private static readonly Color OverLimitColor = new Color(0.92f, 0.45f, 0.30f, 1f);

        /// <summary>次要信息（nodeId、条件标签）的灰色。</summary>
        private static readonly Color MutedColor = new Color(0.62f, 0.62f, 0.66f, 1f);

        private const float DotSize = 8f;
        private const float SmallFontSize = 10f;

        // ===== 字段 =====

        private readonly DialogueNode _node;
        private readonly DialogueGraphViewModel _viewModel;

        private readonly TextField _speakerField;
        private readonly Label _idLabel;
        private readonly TextField _bodyField;
        private readonly Label _charCounterLabel;
        private readonly Label _choiceCountLabel;
        private readonly VisualElement _choiceContainer;

        /// <summary>【T-02】图鉴徽标行（与跳转节点共用 <c>CollectBadge</c>）。</summary>
        private readonly CollectRow _collectRow;

        /// <summary>选项行。按索引与 <c>_node.choices</c> 一一对应；数量变化时增删，不变时只更新内容。</summary>
        private readonly List<ChoiceRow> _choiceRows = new List<ChoiceRow>();

        // ===== 公开属性（窗口连线、刷新、级联删除要用） =====

        /// <summary>输入端口。容量 Single —— 一个节点可以被多个前驱指向。</summary>
        public Port InputPort { get; }

        /// <summary>输出端口。容量 Multi —— 一个节点的 N 条出边 = N 个选项（规格 3.2）。</summary>
        public Port OutputPort { get; }

        /// <summary>本视图对应的数据节点。</summary>
        public DialogueNode Node => _node;

        /// <summary>节点 id。连线与删除都以它为键。</summary>
        public string NodeId => _node != null ? _node.nodeId : string.Empty;

        // ===== 构造 =====

        /// <summary>构造节点视图。</summary>
        public DialogueNodeView(DialogueNode node, DialogueGraphViewModel viewModel)
        {
            _node = node;
            _viewModel = viewModel;

            if (_node != null && _node.choices == null)
                _node.choices = new List<DialogueChoice>();

            title = string.IsNullOrEmpty(_node?.speaker) ? "未命名" : _node.speaker;
            style.width = DialogueGraphViewModel.NODE_WIDTH;

            // 端口：输入 Single、输出 Multi（规格 3.2）。
            // 刻意不设 portName —— 240 宽度下端口标签会挤压内容区，方向靠左右位置表达即可。
            InputPort = Port.Create<Edge>(Orientation.Horizontal, Direction.Input,
                Port.Capacity.Single, typeof(bool));
            inputContainer.Add(InputPort);

            OutputPort = Port.Create<Edge>(Orientation.Horizontal, Direction.Output,
                Port.Capacity.Multi, typeof(bool));
            outputContainer.Add(OutputPort);

            // 说话人：规格只要求标题显示 speaker，这里补一个编辑入口 —— 否则改说话人还得回 Inspector
            _speakerField = new TextField("说话人");
            _speakerField.style.minHeight = 22f;
            _speakerField.style.marginBottom = 2f;
            _speakerField.RegisterValueChangedCallback(OnSpeakerChanged);
            extensionContainer.Add(_speakerField);

            // nodeId 只读：它是存档里的跳转依据（契约 C4），改名必须走窗口的二次确认流程
            _idLabel = new Label();
            _idLabel.style.fontSize = SmallFontSize;
            _idLabel.style.color = MutedColor;
            _idLabel.tooltip = "节点 id：存档只存这个字符串，改名会让老存档的跳转失效";
            extensionContainer.Add(_idLabel);

            // 【T-02】图鉴徽标行。放在 id 之下、正文之上：
            // 选项行数不固定，若放在选项后面会被推到很下面，就失去「一眼看出哪里埋了图鉴」的意义。
            _collectRow = CollectBadge.Create(_node?.collectCodexId, OnCollectIdChanged);
            extensionContainer.Add(_collectRow.Wrapper);

            _bodyField = new TextField { multiline = true };
            _bodyField.style.minHeight = 48f;
            _bodyField.RegisterValueChangedCallback(OnBodyChanged);
            extensionContainer.Add(_bodyField);

            // 45 字红线的可视化：超限变琥珀红 + 文字写明超出多少（不只靠颜色）
            _charCounterLabel = new Label();
            _charCounterLabel.style.fontSize = SmallFontSize;
            _charCounterLabel.style.color = MutedColor;
            extensionContainer.Add(_charCounterLabel);

            _choiceCountLabel = new Label();
            _choiceCountLabel.style.fontSize = SmallFontSize;
            _choiceCountLabel.style.color = MutedColor;
            extensionContainer.Add(_choiceCountLabel);

            _choiceContainer = new VisualElement();
            extensionContainer.Add(_choiceContainer);

            // 右键菜单：只有一项。不做复制粘贴 —— 5 章规模不值得，且极易产生 id 冲突（规格 3.2）
            this.AddManipulator(new ContextualMenuManipulator(BuildContextMenu));

            // Ctrl+D 删除。需要先能接收键盘事件
            focusable = true;
            RegisterCallback<MouseDownEvent>(evt => Focus());
            RegisterCallback<KeyDownEvent>(OnKeyDown);

            Refresh();
            RefreshPorts();
            RefreshExpandedState();
        }

        // ===== 位置 =====

        /// <summary>
        /// 位置变化时写回视图模型。
        /// 用阈值比较而非无条件写入：窗口重建视图、自动布局后同步坐标都会走到这里，
        /// 若无条件写回会把「刚载入/刚布局」误判成用户改动。
        /// 位置不登记 Undo（理由见 <c>DialogueGraphViewModel.SetNodePosition</c>）。
        /// </summary>
        public override void SetPosition(Rect newPos)
        {
            base.SetPosition(newPos);
            if (_viewModel == null || _node == null) return;

            Vector2 recorded = _viewModel.GetNodeRect(_node.nodeId).position;
            if ((recorded - newPos.position).sqrMagnitude > 0.25f)
                _viewModel.SetNodePosition(_node.nodeId, newPos.position);
        }

        /// <summary>
        /// 从视图模型取回坐标并应用。窗口在「整理布局」后对每个节点调用一次。
        /// </summary>
        public void SyncPositionFromModel()
        {
            if (_viewModel == null || _node == null) return;
            SetPosition(_viewModel.GetNodeRect(_node.nodeId));
        }

        // ===== 刷新 =====

        /// <summary>
        /// 把数据节点的最新状态刷到界面上。由窗口在收到 <c>OnNodeChanged</c> / <c>OnStructureChanged</c> 后转调。
        /// 刻意「能更新就不重建」：正在输入时若整块重建 TextField，光标会丢、输入会被打断。
        /// </summary>
        public void Refresh()
        {
            if (_node == null) return;

            title = string.IsNullOrEmpty(_node.speaker) ? "未命名" : _node.speaker;
            if (_speakerField.value != _node.speaker) _speakerField.value = _node.speaker ?? string.Empty;

            _idLabel.text = "id：" + (_node.nodeId ?? string.Empty);

            if (_bodyField.value != _node.text) _bodyField.value = _node.text ?? string.Empty;
            UpdateCharCounter();

            RefreshChoiceRows();
            RefreshCollectRow();
        }

        /// <summary>
        /// 【T-02】刷新图鉴徽标：回写 id、切换强调边框、显示校验结论。
        /// 没埋图鉴时提示行留空（不显示「未配置」）—— 多数节点都没有图鉴，
        /// 每行都写「无」反而把真正埋了图鉴的节点淹掉。
        /// </summary>
        private void RefreshCollectRow()
        {
            if (_collectRow == null || _node == null) return;

            string id = _node.collectCodexId ?? string.Empty;
            _collectRow.SetId(id);

            bool has = !string.IsNullOrWhiteSpace(id);
            CollectBadge.ApplyAccent(this, has);
            if (!has)
            {
                _collectRow.SetHint(string.Empty, MutedColor);
                return;
            }

            // ValidateCollect 返回结构体，用 ?. 会变成 Nullable<> —— 那样必须 .Value 取成员，
            // 直接写 result.Message 会编译不过。这里显式判空，读起来也更直白。
            if (_viewModel == null) return;
            var result = _viewModel.ValidateCollect(id);
            _collectRow.SetHint(result.Message, CollectBadge.ColorFor(result.Status));
        }

        /// <summary>【T-02】图鉴 id 变更：写回视图模型（登记 Undo + 置脏）。</summary>
        private void OnCollectIdChanged(string codexId)
        {
            if (_node == null) return;
            if ((_node.collectCodexId ?? string.Empty) == codexId) return;
            _viewModel?.SetNodeCollect(_node.nodeId, codexId);
            RefreshCollectRow();
        }

        private void UpdateCharCounter()
        {
            int count = DialogueGraphViewModel.CountDisplayChars(_node.text);
            int limit = DialogueGraphViewModel.MAX_BUBBLE_CHARS;
            if (count > limit)
            {
                _charCounterLabel.text = $"正文 {count}/{limit}（超 {count - limit} 字，建议拆条）";
                _charCounterLabel.style.color = OverLimitColor;
            }
            else
            {
                _charCounterLabel.text = $"正文 {count}/{limit}";
                _charCounterLabel.style.color = MutedColor;
            }
        }

        /// <summary>
        /// 选项行与 <c>_node.choices</c> 对齐：数量变化时增删行，数量不变时只 Bind 内容。
        /// </summary>
        private void RefreshChoiceRows()
        {
            var choices = _node.choices;
            int count = choices != null ? choices.Count : 0;
            _choiceCountLabel.text = "选项 × " + count;

            while (_choiceRows.Count < count)
            {
                var row = new ChoiceRow(_viewModel, OnChoiceEdited, OnChoiceCollectChanged);
                _choiceRows.Add(row);
                _choiceContainer.Add(row);
            }
            while (_choiceRows.Count > count)
            {
                int last = _choiceRows.Count - 1;
                _choiceContainer.Remove(_choiceRows[last]);
                _choiceRows.RemoveAt(last);
            }

            for (int i = 0; i < count; i++)
                _choiceRows[i].Bind(choices[i], i);
        }

        // ===== 编辑回调 =====

        private void OnSpeakerChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;
            _node.speaker = evt.newValue;
            title = string.IsNullOrEmpty(evt.newValue) ? "未命名" : evt.newValue;
            _viewModel?.NotifyNodeEdited(_node);
        }

        private void OnBodyChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;
            _node.text = evt.newValue;
            UpdateCharCounter();
            _viewModel?.NotifyNodeEdited(_node);
        }

        private void OnChoiceEdited()
        {
            if (_node == null) return;
            _viewModel?.NotifyNodeEdited(_node);
        }

        /// <summary>
        /// 【T-02】第 <c>index</c> 个选项的图鉴 id 变更。
        /// 走 <c>SetChoiceCollect</c> 而不是直接改字段 —— 那里会登记 Undo 并置脏，
        /// 否则改动在保存时不会落盘（改了个寂寞）。
        /// </summary>
        private void OnChoiceCollectChanged(int index, string codexId)
        {
            if (_node == null) return;
            _viewModel?.SetChoiceCollect(_node.nodeId, index, codexId);
        }

        // ===== 删除 =====

        /// <summary>
        /// 右键菜单：只有「删除节点及其后续」一项。
        /// </summary>
        private void BuildContextMenu(ContextualMenuPopulateEvent evt)
        {
            evt.menu.AppendAction("删除节点及其后续", action => DeleteNodeAndDescendants());
        }

        /// <summary>
        /// Ctrl+D 删除节点及其后续。
        /// <para>⚠️ 已知风险：GraphView 内置把 Ctrl+D 绑给了 Duplicate。</para>
        /// 这里 StopPropagation 试图抢下它；若 Unity 6.3 的 Shortcut 系统优先级更高而没抢到，
        /// 需由窗口在 GraphView 层屏蔽 Duplicate —— 这一条属于「待实测」，已在报告中列出。
        /// </summary>
        private void OnKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.D) return;
            if (!evt.ctrlKey || evt.shiftKey || evt.altKey) return;

            // 只用 StopPropagation，不再调 PreventDefault（Unity 6 起废弃，CS0618）。
            //
            // 【为什么不用官方建议里的 FocusController.IgnoreEvent 替代】
            // 查过 6000.3 文档：IgnoreEvent 是**实例方法**（非静态），且官方 Remarks 明写
            // 「对 PointerDownEvent / MouseDownEvent / NavigationMoveEvent 以外的事件通常无效」。
            // KeyDownEvent 恰好在无效名单里 —— 照抄过来只会让代码看起来更"现代"，实际是空操作。
            // 真正挡住冒泡的是 StopPropagation，它已经在这里了。
            evt.StopPropagation();
            DeleteNodeAndDescendants();
        }

        /// <summary>
        /// 删除本节点，并级联删除「删掉之后变成没人指向」的后续节点。
        /// 规则：沿出边推进，某后继节点的所有入边都被删空时才继续删；
        /// 只要还有别的节点指向它，就一律保留 —— 避免误删共享分支。
        /// </summary>
        private void DeleteNodeAndDescendants()
        {
            if (_viewModel == null || _node == null) return;

            foreach (string id in CollectCascadeIds())
                _viewModel.RemoveNode(id);
        }

        /// <summary>计算要删除的 id 集合（含本节点）。入边计数法，见 <c>DeleteNodeAndDescendants</c>。</summary>
        private List<string> CollectCascadeIds()
        {
            var result = new List<string>();
            if (_viewModel?.Nodes == null) return result;

            // 先统计每个节点被多少条选项指向
            var inCount = new Dictionary<string, int>();
            foreach (var n in _viewModel.Nodes)
            {
                if (n == null || string.IsNullOrEmpty(n.nodeId)) continue;
                if (!inCount.ContainsKey(n.nodeId)) inCount[n.nodeId] = 0;
                if (n.choices == null) continue;
                foreach (var c in n.choices)
                {
                    if (c == null || string.IsNullOrEmpty(c.nextNodeId)) continue;
                    if (!inCount.ContainsKey(c.nextNodeId)) inCount[c.nextNodeId] = 0;
                    inCount[c.nextNodeId]++;
                }
            }

            var visited = new HashSet<string>();
            var queue = new Queue<string>();
            visited.Add(_node.nodeId);
            queue.Enqueue(_node.nodeId);

            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                result.Add(id);

                var node = _viewModel.GetNode(id);
                if (node?.choices == null) continue;

                foreach (var c in node.choices)
                {
                    if (c == null || string.IsNullOrEmpty(c.nextNodeId)) continue;
                    if (visited.Contains(c.nextNodeId)) continue;   // 自环与已处理节点不再展开
                    if (!inCount.TryGetValue(c.nextNodeId, out int remaining)) continue;

                    remaining--;
                    inCount[c.nextNodeId] = remaining;
                    if (remaining > 0) continue;   // 还有别的入边 → 保留

                    visited.Add(c.nextNodeId);
                    queue.Enqueue(c.nextNodeId);
                }
            }

            return result;
        }

        // ===== 选项行 =====

        /// <summary>
        /// 一个选项（= 一条出边）的可视化行。
        /// 布局：序号 + 条件圆点 + 字数 / 选项文本 / 条件 / 通向目标的摘要（R7）。
        /// </summary>
        private sealed class ChoiceRow : VisualElement
        {
            private readonly Label _indexLabel;
            private readonly VisualElement _conditionDot;
            private readonly Label _charLabel;
            private readonly TextField _textField;
            private readonly TextField _conditionField;
            private readonly TextField _collectField;
            private readonly Label _targetLabel;

            private readonly DialogueGraphViewModel _viewModel;
            private readonly Action _onEdited;
            private readonly Action<int, string> _onCollectChanged;

            private DialogueChoice _choice;
            private int _index;

            /// <summary>
            /// 构造选项行。
            /// <paramref name="onEdited"/> 在文本/条件被修改时回调；
            /// <paramref name="onCollectChanged"/> 在图鉴 id 被修改时回调（带选项索引）。
            /// </summary>
            public ChoiceRow(DialogueGraphViewModel viewModel, Action onEdited,
                Action<int, string> onCollectChanged)
            {
                _viewModel = viewModel;
                _onEdited = onEdited;
                _onCollectChanged = onCollectChanged;

                style.marginTop = 4f;
                style.marginBottom = 4f;
                style.paddingLeft = 4f;
                style.borderLeftWidth = 2f;
                style.borderLeftColor = new Color(0.45f, 0.45f, 0.5f, 1f);

                var header = new VisualElement();
                header.style.flexDirection = FlexDirection.Row;
                header.style.alignItems = Align.Center;
                Add(header);

                _indexLabel = new Label();
                _indexLabel.style.fontSize = SmallFontSize;
                header.Add(_indexLabel);

                // 橙色圆点：有门槛的选项一眼可辨（规格 3.2）
                _conditionDot = new VisualElement();
                _conditionDot.style.width = DotSize;
                _conditionDot.style.height = DotSize;
                _conditionDot.style.marginLeft = 4f;
                _conditionDot.style.marginRight = 4f;
                _conditionDot.style.backgroundColor = ConditionDotColor;
                _conditionDot.style.borderTopLeftRadius = DotSize * 0.5f;
                _conditionDot.style.borderTopRightRadius = DotSize * 0.5f;
                _conditionDot.style.borderBottomLeftRadius = DotSize * 0.5f;
                _conditionDot.style.borderBottomRightRadius = DotSize * 0.5f;
                _conditionDot.tooltip = "该选项带条件门槛";
                header.Add(_conditionDot);

                _charLabel = new Label();
                _charLabel.style.fontSize = SmallFontSize;
                _charLabel.style.color = MutedColor;
                header.Add(_charLabel);

                _textField = new TextField { multiline = true };
                _textField.style.minHeight = 32f;
                _textField.RegisterValueChangedCallback(OnTextFieldChanged);
                Add(_textField);

                Add(BuildConditionArea(out _conditionField));

                // 【T-02】图鉴输入区。与「条件」行对称：选了本项才解锁的条目。
                // 数据层支持了就必须有填写入口 —— 否则等于「支持但填不进去」。
                Add(BuildCollectArea(out _collectField));

                _targetLabel = new Label();
                _targetLabel.style.fontSize = SmallFontSize;
                _targetLabel.style.color = MutedColor;
                _targetLabel.style.unityFontStyleAndWeight = FontStyle.Italic;
                Add(_targetLabel);
            }

            /// <summary>
            /// 条件输入区。这是为未来 and/or 复杂条件表达式预留的位置 ——
            /// 届只需替换本方法体（改成「多组条件行 + 与/或 下拉」），
            /// 数据层 <c>DialogueChoice.condition</c> 仍是字符串，运行时不用动。
            /// 当前只做格式提示，不做语义校验（契约 C2）。
            /// </summary>
            private VisualElement BuildConditionArea(out TextField conditionField)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 2f;

                var label = new Label("条件");
                label.style.width = 30f;
                label.style.fontSize = SmallFontSize;
                label.style.color = MutedColor;
                row.Add(label);

                conditionField = new TextField();
                conditionField.style.minHeight = 22f;
                conditionField.style.flexGrow = 1f;
                conditionField.tooltip = "条件表达式：维度:符号:值（如 courage:ge:20）\n" +
                                         "维度：courage / tenderness / knowledge / protection / childlike\n" +
                                         "符号：lt / le / gt / ge / eq / ne\n为空 = 始终可选。编辑器不校验语义。";
                conditionField.RegisterValueChangedCallback(OnConditionChanged);
                row.Add(conditionField);

                return row;
            }

            /// <summary>
            /// 【T-02】图鉴输入区。标签用图鉴专属色（低饱和暗金），与「条件」行一眼区分。
            /// 只放一个输入框，不做下拉 —— 图鉴库（条目资产）尚未落地，
            /// 现在放一个假的下拉只会让策划以为可选，实为空列表。
            /// </summary>
            private VisualElement BuildCollectArea(out TextField collectField)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 2f;

                var label = new Label(CollectBadge.ChipText);
                label.style.width = 30f;
                label.style.fontSize = SmallFontSize;
                label.style.color = CollectBadge.LabelColor;
                row.Add(label);

                collectField = new TextField();
                collectField.style.minHeight = 22f;
                collectField.style.flexGrow = 1f;
                collectField.tooltip = "选中本项后解锁的图鉴条目 id（选了才给）。\n" +
                                       "留空 = 本项不给任何条目。\n" +
                                       "建议格式：codex_<类别>_<名称>";
                collectField.RegisterValueChangedCallback(OnCollectChanged);
                row.Add(collectField);

                return row;
            }

            /// <summary>把数据绑定到本行。数量不变时只更新，不重建控件（避免打断输入）。</summary>
            public void Bind(DialogueChoice choice, int index)
            {
                _choice = choice;
                _index = index;
                if (choice == null)
                {
                    _indexLabel.text = "选项 " + (index + 1);
                    _conditionDot.style.display = DisplayStyle.None;
                    _charLabel.text = string.Empty;
                    _targetLabel.text = string.Empty;
                    return;
                }

                _indexLabel.text = "选项 " + (index + 1);

                bool hasCondition = !string.IsNullOrWhiteSpace(choice.condition);
                _conditionDot.style.display = hasCondition ? DisplayStyle.Flex : DisplayStyle.None;

                if (_textField.value != choice.text) _textField.value = choice.text ?? string.Empty;
                if (_conditionField.value != choice.condition)
                    _conditionField.value = choice.condition ?? string.Empty;

                string codexId = choice.collectCodexId ?? string.Empty;
                if (_collectField.value != codexId) _collectField.SetValueWithoutNotify(codexId);

                int count = DialogueGraphViewModel.CountDisplayChars(choice.text);
                int limit = DialogueGraphViewModel.MAX_CHOICE_CHARS;
                if (count > limit)
                {
                    _charLabel.text = $"{count}/{limit}（超 {count - limit} 字）";
                    _charLabel.style.color = OverLimitColor;
                }
                else
                {
                    _charLabel.text = $"{count}/{limit}";
                    _charLabel.style.color = MutedColor;
                }

                // R7：必须显示这一支通向哪里 —— 200 节点里不能靠记忆连线
                _targetLabel.text = _viewModel != null
                    ? _viewModel.GetChoiceSummary(choice)
                    : string.Empty;
            }

            private void OnTextFieldChanged(ChangeEvent<string> evt)
            {
                if (_choice == null) return;
                _choice.text = evt.newValue;
                UpdateCharLabel();
                _onEdited?.Invoke();
            }

            private void OnConditionChanged(ChangeEvent<string> evt)
            {
                if (_choice == null) return;
                _choice.condition = evt.newValue;
                bool hasCondition = !string.IsNullOrWhiteSpace(evt.newValue);
                _conditionDot.style.display = hasCondition ? DisplayStyle.Flex : DisplayStyle.None;
                _onEdited?.Invoke();
            }

            /// <summary>【T-02】选项级图鉴 id 变更。走视图模型写入（登记 Undo + 置脏 + 通知）。</summary>
            private void OnCollectChanged(ChangeEvent<string> evt)
            {
                if (_choice == null) return;
                string next = (evt.newValue ?? string.Empty).Trim();
                _onCollectChanged?.Invoke(_index, next);
            }

            private void UpdateCharLabel()
            {
                int count = DialogueGraphViewModel.CountDisplayChars(_choice.text);
                int limit = DialogueGraphViewModel.MAX_CHOICE_CHARS;
                if (count > limit)
                {
                    _charLabel.text = $"{count}/{limit}（超 {count - limit} 字）";
                    _charLabel.style.color = OverLimitColor;
                }
                else
                {
                    _charLabel.text = $"{count}/{limit}";
                    _charLabel.style.color = MutedColor;
                }
            }
        }
    }
}
