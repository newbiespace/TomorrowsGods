using System.Collections.Generic;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using MRS.Core.Dialogue;

namespace MRS.EditorTools.DialogueGraph
{
    /// <summary>
    /// 节点视图的公共契约（T-03 引入）。
    ///
    /// 【为什么需要它】
    /// 同一个 <c>DialogueNode</c> 数据会按 <c>nodeKind</c>（<c>EffectiveKind</c>）渲染成两种不同的视图
    /// （<c>DialogueNodeView</c> / <c>JumpNodeView</c>），但窗口做连线、刷新、删除时
    /// 不该关心具体是哪一种。没有这层抽象，窗口里就得到处 <c>is X ? … : …</c> 分支，
    /// 以后每加一种节点类型都要改一遍。
    ///
    /// 【刻意不在契约里放 OutputPort】
    /// 跳转节点没有输出端口（它是本图的出口）。把 OutputPort 放进来会逼着
    /// JumpNodeView 返回一个假的端口。需要出边的地方按具体类型取即可 ——
    /// 只有台词节点能当边的起点。
    /// </summary>
    public interface IDialogueNodeView
    {
        /// <summary>节点 id。连线与删除都以它为键。</summary>
        string NodeId { get; }

        /// <summary>本视图对应的数据节点。</summary>
        DialogueNode Node { get; }

        /// <summary>输入端口。</summary>
        Port InputPort { get; }

        /// <summary>把数据的最新状态刷到界面上。</summary>
        void Refresh();

        /// <summary>从视图模型取回坐标并应用。</summary>
        void SyncPositionFromModel();
    }

    /// <summary>
    /// 【T-03】跨文件跳转节点的可视化视图。
    ///
    /// <para>版本：v1.0｜状态：待评审（T-03 第 2 个交付文件）｜作者角色：AI 智能体｜最后更新：2026-10-30</para>
    ///
    /// 【它与 DialogueNodeView 的关系】
    /// 数据层没有「跳转节点」这个类型 —— <c>DialogueNode</c> 上有一个显式的
    /// <c>nodeKind</c> 字段（<c>NodeKind.Jump</c>），窗口在重建时按它决定用哪个视图
    /// （方案 A：身份不再靠派生值判断）。历史资产（无 nodeKind 字段，默认 Talk）若带了
    /// <c>jumpToGraphAddress</c>，<c>DialogueNode.EffectiveKind</c> 仍会按遗留规则识别为跳转节点，
    /// 打开编辑器即正确显示为跳转节点，无需迁移。
    ///
    /// 【为什么只有输入端口、没有输出端口】
    /// 跳转是本图的**出口**：推进到这里就离开本图了，不存在「跳转之后再连回本图某节点」
    /// 的语义。给输出端口会诱导策划连出一条实际上永远不会被走的线。
    /// 线性续接（nextNodeId）与选项（choices）在跳转节点上一律不生效。
    ///
    /// 【为什么地址既有下拉又有文本框】
    /// 下拉用于从工程里已存在的对话图里挑（覆盖 95% 场景，且杜绝手打错字）；
    /// 文本框保留给两类情况：Mod 命名空间地址（<c>mod.&lt;作者&gt;/…</c>）、
    /// 以及目标图尚未创建时先把地址占位的写作流程。二者双向同步。
    ///
    /// 【事件纪律】与 <c>DialogueNodeView</c> 一致：本类不订阅任何 ViewModel 事件，
    /// 由窗口统一订阅后转调 <c>Refresh()</c>（<c>90-技术规范/05</c> §4.3 M5）。
    /// 本类生命周期由 GraphView 托管，没有可靠的 OnDestroy 时机。
    /// </summary>
    public class JumpNodeView : Node, IDialogueNodeView
    {
        // ===== 样式常量（颜色一律避开纯黑纯白，且颜色之外必有文字说明） =====

        /// <summary>跳转节点的标识色（柔蓝）。与台词节点一眼区分，又不刺眼。</summary>
        private static readonly Color JumpAccentColor = new Color(0.55f, 0.72f, 0.92f, 1f);

        /// <summary>校验通过（柔绿）。</summary>
        private static readonly Color StatusOkColor = new Color(0.45f, 0.76f, 0.55f, 1f);

        /// <summary>待补（琥珀黄）：地址不合规范或尚未选择目标图。</summary>
        private static readonly Color StatusWarningColor = new Color(0.95f, 0.72f, 0.30f, 1f);

        /// <summary>跳不了（柔红）：目标图或目标节点不存在。</summary>
        private static readonly Color StatusErrorColor = new Color(0.92f, 0.45f, 0.38f, 1f);

        /// <summary>次要信息（id、提示）的灰色。</summary>
        private static readonly Color MutedColor = new Color(0.62f, 0.62f, 0.66f, 1f);

        private const float SmallFontSize = 10f;

        // ===== 字段 =====

        private readonly DialogueNode _node;
        private readonly DialogueGraphViewModel _viewModel;

        private readonly Label _idLabel;
        private readonly TextField _bodyField;
        private readonly PopupField<string> _addressPopup;
        private readonly TextField _addressField;
        private readonly PopupField<string> _targetPopup;
        private readonly Label _statusLabel;

        /// <summary>红色「未配置目标地址」警告。跳转节点身份由 <c>NodeKind</c> 决定（显式），
        /// 即便没填地址也保持跳转节点，这里只亮红提醒，而不是退化成普通节点。</summary>
        private readonly Label _addressWarning;

        /// <summary>【T-02】图鉴徽标行。跳转节点也可能顺手给一条图鉴，必须同样可见。</summary>
        private readonly CollectRow _collectRow;

        /// <summary>地址下拉的可变选项列表。持有引用以便原地更新，避免重建控件丢焦点。</summary>
        private readonly List<string> _addressChoices = new List<string>();

        /// <summary>目标节点下拉的可变选项列表。</summary>
        private readonly List<string> _targetChoices = new List<string>();

        // ===== 公开属性（窗口连线、刷新、删除要用） =====

        /// <summary>输入端口。跳转节点可以被本图内的节点指向（作为本图的出口）。</summary>
        public Port InputPort { get; }

        /// <summary>本视图对应的数据节点。</summary>
        public DialogueNode Node => _node;

        /// <summary>节点 id。连线与删除都以它为键。</summary>
        public string NodeId => _node != null ? _node.nodeId : string.Empty;

        // ===== 构造 =====

        public JumpNodeView(DialogueNode node, DialogueGraphViewModel viewModel)
        {
            _node = node;
            _viewModel = viewModel;

            title = "跳转节点";
            style.width = DialogueGraphViewModel.NODE_WIDTH;
            style.borderLeftWidth = 3f;
            style.borderLeftColor = JumpAccentColor;

            // 只有输入端口 —— 理由见类注释
            InputPort = Port.Create<Edge>(Orientation.Horizontal, Direction.Input,
                Port.Capacity.Single, typeof(bool));
            inputContainer.Add(InputPort);

            // nodeId 只读：它是存档里的跳转依据（契约 C4），改名必须走窗口的二次确认流程
            _idLabel = new Label();
            _idLabel.style.fontSize = SmallFontSize;
            _idLabel.style.color = MutedColor;
            _idLabel.tooltip = "节点 id：存档只存这个字符串，改名会让老存档的跳转失效";
            extensionContainer.Add(_idLabel);

            // 【T-02】图鉴徽标行。左边框保持跳转蓝（跳转是本节点的首要身份），
            // 图鉴身份由徽标 + 提示行承担 —— 两者不冲突，也不必再抢一次边框。
            _collectRow = CollectBadge.Create(_node?.collectCodexId, OnCollectIdChanged);
            extensionContainer.Add(_collectRow.Wrapper);

            // 收尾台词：留空 = 透明传送门（玩家看不到这个节点，到达即被送走）；
            // 填了 = 章节切换前先说完这句话。红线 IV「每次章节跳跃必须有失去与得到」
            // 的叙事落点就在这里，但引擎不预设内容 —— 写什么交给编剧。
            _bodyField = new TextField("收尾台词（可留空）") { multiline = true };
            _bodyField.style.minHeight = 40f;
            _bodyField.tooltip = "留空 = 透明传送门，玩家看不到这个节点。\n" +
                                 "填了 = 跳走之前先把这句说完。";
            _bodyField.RegisterValueChangedCallback(OnBodyChanged);
            extensionContainer.Add(_bodyField);

            // 目标图：下拉（从工程里已有对话图挑）+ 文本框（自定义 / Mod 地址 / 先占位）
            _addressChoices.Add(DialogueGraphViewModel.JUMP_NONE_LABEL);
            _addressPopup = new PopupField<string>("目标图", _addressChoices, 0);
            _addressPopup.tooltip = "工程里已存在的对话图。按 90-技术规范/04，" +
                                    "引用必须走 address 字符串，不用 GUID / 工程路径。";
            _addressPopup.RegisterValueChangedCallback(OnAddressPopupChanged);
            extensionContainer.Add(_addressPopup);

            _addressField = new TextField("address");
            _addressField.style.minHeight = 20f;
            _addressField.tooltip = "可直接编辑。规范格式：game/<系统>/<实体>/<id>，" +
                                    "Mod 为 mod.<作者>/…\n留空 = 取消跳转，退回本图内推进。";
            _addressField.RegisterValueChangedCallback(OnAddressFieldChanged);
            extensionContainer.Add(_addressField);

            // 目标节点：选「（默认入口）」表示用目标图的 defaultStartNodeId
            _targetChoices.Add(DialogueGraphViewModel.JUMP_DEFAULT_ENTRY_LABEL);
            _targetPopup = new PopupField<string>("目标节点", _targetChoices, 0);
            _targetPopup.tooltip = "目标图内的入口节点。\n" +
                                   "选「（默认入口）」= 用目标图的 defaultStartNodeId（再空则取其第一个节点）。";
            _targetPopup.RegisterValueChangedCallback(OnTargetPopupChanged);
            extensionContainer.Add(_targetPopup);

            // 校验结论：颜色之外必有文字（色觉友好）
            _statusLabel = new Label();
            _statusLabel.style.fontSize = SmallFontSize;
            _statusLabel.style.color = MutedColor;
            _statusLabel.style.marginTop = 2f;
            extensionContainer.Add(_statusLabel);

            // 红色「未配置目标地址」警告：跳转节点身份来自 NodeKind（显式），
            // 没填地址也保持跳转节点，这里只亮红提醒，而不是退化成普通节点。
            _addressWarning = new Label("⚠ 未配置目标地址");
            _addressWarning.style.fontSize = SmallFontSize;
            _addressWarning.style.color = StatusErrorColor;
            _addressWarning.style.marginTop = 2f;
            _addressWarning.style.display = DisplayStyle.None;
            extensionContainer.Add(_addressWarning);

            this.AddManipulator(new ContextualMenuManipulator(BuildContextMenu));

            focusable = true;
            RegisterCallback<MouseDownEvent>(evt => Focus());

            Refresh();
            RefreshPorts();
            RefreshExpandedState();
        }

        // ===== 位置 =====

        /// <summary>
        /// 位置变化时写回视图模型。阈值比较的理由同 <c>DialogueNodeView.SetPosition</c>：
        /// 重建视图 / 自动布局后的同步不该被误判成用户改动。
        /// </summary>
        public override void SetPosition(Rect newPos)
        {
            base.SetPosition(newPos);
            if (_viewModel == null || _node == null) return;

            Vector2 recorded = _viewModel.GetNodeRect(_node.nodeId).position;
            if ((recorded - newPos.position).sqrMagnitude > 0.25f)
                _viewModel.SetNodePosition(_node.nodeId, newPos.position);
        }

        /// <summary>从视图模型取回坐标并应用。窗口在「整理布局」后对每个节点调用一次。</summary>
        public void SyncPositionFromModel()
        {
            if (_viewModel == null || _node == null) return;
            SetPosition(_viewModel.GetNodeRect(_node.nodeId));
        }

        // ===== 刷新 =====

        /// <summary>
        /// 把数据节点的最新状态刷到界面上。由窗口在收到 <c>OnNodeChanged</c> 后转调。
        /// 全部用 <c>SetValueWithoutNotify</c> 回写控件 —— 用 <c>value</c> 赋值会触发
        /// ChangeEvent 回调，形成「刷新 → 回调 → 再刷新」的回环。
        /// </summary>
        public void Refresh()
        {
            if (_node == null) return;

            _idLabel.text = "id：" + (_node.nodeId ?? string.Empty);

            if (_bodyField.value != (_node.text ?? string.Empty))
                _bodyField.SetValueWithoutNotify(_node.text ?? string.Empty);

            RebuildAddressChoices();
            RebuildTargetChoices();
            UpdateStatus();
            UpdateAddressWarning();
            RefreshCollectRow();
        }

        /// <summary>
        /// 【T-02】刷新图鉴徽标。没埋图鉴时提示行留空 —— 多数节点都没有图鉴，
        /// 每行都写「无」反而把真正埋了图鉴的节点淹掉。
        /// </summary>
        private void RefreshCollectRow()
        {
            if (_collectRow == null || _node == null) return;

            string id = _node.collectCodexId ?? string.Empty;
            _collectRow.SetId(id);
            if (string.IsNullOrWhiteSpace(id))
            {
                _collectRow.SetHint(string.Empty, MutedColor);
                return;
            }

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

        /// <summary>
        /// 重建「目标图」下拉：工程内已知 address + 当前值（若不在列表里则插进去，
        /// 保证自定义地址、以及目标图尚未创建时的占位地址不会显示成空白）。
        /// </summary>
        private void RebuildAddressChoices()
        {
            var known = _viewModel != null
                ? _viewModel.GetKnownGraphAddresses()
                : new List<string>();

            _addressChoices.Clear();
            _addressChoices.Add(DialogueGraphViewModel.JUMP_NONE_LABEL);
            foreach (var address in known)
                if (!_addressChoices.Contains(address)) _addressChoices.Add(address);

            string current = CurrentAddress();
            string display = string.IsNullOrEmpty(current)
                ? DialogueGraphViewModel.JUMP_NONE_LABEL
                : current;
            if (!_addressChoices.Contains(display)) _addressChoices.Insert(1, display);

            _addressPopup.choices = _addressChoices;
            _addressPopup.SetValueWithoutNotify(display);

            if (_addressField.value != current) _addressField.SetValueWithoutNotify(current);
        }

        /// <summary>
        /// 重建「目标节点」下拉：目标图的全部节点 id + 「（默认入口）」。
        /// 目标图找不到时只剩「（默认入口）」—— 此时状态栏会说明图不存在。
        /// </summary>
        private void RebuildTargetChoices()
        {
            var ids = _viewModel != null
                ? _viewModel.GetGraphNodeIds(CurrentAddress())
                : new List<string>();

            _targetChoices.Clear();
            _targetChoices.Add(DialogueGraphViewModel.JUMP_DEFAULT_ENTRY_LABEL);
            foreach (var id in ids)
                if (!_targetChoices.Contains(id)) _targetChoices.Add(id);

            string current = CurrentTargetNodeId();
            string display = string.IsNullOrEmpty(current)
                ? DialogueGraphViewModel.JUMP_DEFAULT_ENTRY_LABEL
                : current;
            if (!_targetChoices.Contains(display)) _targetChoices.Insert(1, display);

            _targetPopup.choices = _targetChoices;
            _targetPopup.SetValueWithoutNotify(display);
        }

        /// <summary>
        /// 跳转节点没填目标地址时，显示红色「未配置目标地址」警告。
        /// 身份仍由 <c>NodeKind</c> 决定，所以空地址的跳转节点不会退化成普通节点，
        /// 只是这里亮红提醒策划补地址（保存前的「检查断链」也会作为 Error 级拦截）。
        /// </summary>
        private void UpdateAddressWarning()
        {
            if (_addressWarning == null || _node == null) return;
            bool missing = string.IsNullOrWhiteSpace(CurrentAddress());
            _addressWarning.style.display = missing ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>把静态校验结论刷到状态栏。文字必带，颜色只是辅助。</summary>
        private void UpdateStatus()
        {
            if (_viewModel == null || _node == null) return;

            var result = _viewModel.ValidateJump(CurrentAddress(), CurrentTargetNodeId());
            _statusLabel.text = result.Message;

            // 状态文字本身已含「未选择 / 找不到 / → 目标」，颜色只是辅助识别
            _statusLabel.style.color = result.Status switch
            {
                JumpStatus.Ok => StatusOkColor,
                JumpStatus.Warning => StatusWarningColor,
                JumpStatus.Error => StatusErrorColor,
                _ => MutedColor
            };
        }

        // ===== 编辑回调 =====

        private void OnBodyChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;
            _node.text = evt.newValue;
            _viewModel?.NotifyNodeEdited(_node);
        }

        private void OnAddressPopupChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;

            string selected = evt.newValue;
            string address = string.IsNullOrEmpty(selected)
                             || selected == DialogueGraphViewModel.JUMP_NONE_LABEL
                ? string.Empty
                : selected.Trim();

            ApplyAddress(address);
        }

        private void OnAddressFieldChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;
            ApplyAddress((evt.newValue ?? string.Empty).Trim());
        }

        /// <summary>
        /// 写入地址并联动：换图后「目标节点」下拉必须重建（不同图的节点 id 不同），
        /// 否则会留下一个在新图里根本不存在的目标节点 id。
        /// </summary>
        private void ApplyAddress(string address)
        {
            if (_node == null) return;
            if (CurrentAddress() == address) return;

            _viewModel?.SetNodeJump(_node.nodeId, address, _node.jumpToNodeId);

            // 跳转节点身份来自 NodeKind（显式）：清空地址时仍以跳转节点存在（只是亮红「未配置目标地址」），
            // 不会退化成普通节点，因此本视图不会被销毁，可继续联动刷新。
            RebuildAddressChoices();
            RebuildTargetChoices();
            UpdateStatus();
        }

        private void OnTargetPopupChanged(ChangeEvent<string> evt)
        {
            if (_node == null) return;

            string selected = evt.newValue;
            string target = string.IsNullOrEmpty(selected)
                            || selected == DialogueGraphViewModel.JUMP_DEFAULT_ENTRY_LABEL
                ? string.Empty
                : selected.Trim();

            if (CurrentTargetNodeId() == target) return;

            _viewModel?.SetNodeJump(_node.nodeId, CurrentAddress(), target);
            RebuildTargetChoices();
            UpdateStatus();
        }

        // ===== 取值 =====

        private string CurrentAddress()
        {
            return _node != null && !string.IsNullOrWhiteSpace(_node.jumpToGraphAddress)
                ? _node.jumpToGraphAddress.Trim()
                : string.Empty;
        }

        private string CurrentTargetNodeId()
        {
            return _node != null && !string.IsNullOrWhiteSpace(_node.jumpToNodeId)
                ? _node.jumpToNodeId.Trim()
                : string.Empty;
        }

        // ===== 删除 =====

        /// <summary>
        /// 右键菜单。跳转节点没有后继，不做级联删除 —— 删掉它只会让指向它的前驱断链，
        /// 而断链由「检查断链」统一报出，不在这里替策划做决定。
        /// </summary>
        private void BuildContextMenu(ContextualMenuPopulateEvent evt)
        {
            evt.menu.AppendAction("删除跳转节点",
                action => _viewModel?.RemoveNode(NodeId));
        }
    }
}
