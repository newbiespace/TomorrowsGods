using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using MRS.Core.Dialogue;
// 命名空间末段与运行时类型 DialogueGraph 同名，直接写裸名会被外层命名空间遮蔽（CS0118），
// 故统一走别名。本目录下三个文件都沿用 DialogueGraphAsset 这个别名。
using DialogueGraphAsset = MRS.Core.Dialogue.DialogueGraph;

namespace MRS.EditorTools.DialogueGraph
{
    /// <summary>
    /// 对话图视图模型：<c>DialogueGraph</c>（数据） ⇄ GraphView 元素（视图）的双向转换。
    ///
    /// <para>版本：v1.0｜状态：待评审（T-01 第 1 个交付文件）｜作者角色：AI 智能体｜最后更新：2026-10-29</para>
    ///
    /// 【唯一职责】
    /// 只做数据与视图之间的转换与校验：节点/选项增删、连线 ⇄ <c>nextNodeId</c>、节点坐标、自动布局、文本长度校验。
    /// 不碰窗口 UI（<c>DialogueGraphWindow</c> 负责）、不碰资产落盘（窗口负责 <c>SetDirty + SaveAssetIfDirty</c>）。
    ///
    /// 【为什么直接改资产对象，而不是深拷贝一份临时副本】
    /// 规格 3.2 给了「SerializedObject 或深拷贝」两个选项，这里选第三条：直接操作 <c>graph.nodes</c> + <c>Undo.RecordObject</c>。
    /// 理由是深拷贝会带来两份数据同步的复杂度（删节点要同步清引用、改名要同步两份 id），而它换来的好处
    /// ——「未点保存前资产内存不变」——在本工具里可以由 <c>IsDirty</c> + 关闭窗口三选提示等价达成。
    /// 代价：未点保存时内存中资产已被改动，若 Unity 崩溃则丢失。已由 R8（未保存标识）在窗口层补偿。
    ///
    /// 【为什么节点位置不进资产】
    /// 规格 3.2 允许新增 <c>DialogueGraph.nodePositions</c> 字段，但 R1 红线禁止修改 <c>MRS.Core</c> 下任何文件。
    /// 两者直接冲突，本实现按 R1 让路：位置存 <c>EditorPrefs</c>（按资产 GUID 为键），不进资产、不进运行时。
    /// 若后续人工把 <c>nodePositions</c> 加进 <c>DialogueGraph</c>，只需替换 <c>LoadPositions/SavePositions</c> 两个方法体。
    ///
    /// 【事件选型】依据 <c>90-技术规范/05-数据交互与事件总线规范</c> §1 裁决规则：
    /// 本类是编辑器内单一系统，订阅方（窗口 / 节点视图）在编译期即可确定，故一律用 L1 直连 C# <c>event</c>，
    /// 不用 L2 <c>EventBus</c>（何况 <c>MRS.Core.Messaging.EventBus</c> 尚未实现，用了会编译失败）。
    /// 事件均为本类实例成员，随本类一起回收，不构成静态泄漏；窗口 <c>OnDestroy</c> 必须调用 <c>Dispose()</c>。
    /// </summary>
    public class DialogueGraphViewModel
    {
        // ===== 常量 =====

        /// <summary>单条气泡正文的字数上限。依据 <c>10-核心设计/03</c> §6 准则 9 与 <c>80-体验设计/01</c> §2.2。</summary>
        public const int MAX_BUBBLE_CHARS = 45;

        /// <summary>单条选项文本的字数上限。同上。</summary>
        public const int MAX_CHOICE_CHARS = 20;

        /// <summary>节点内文本摘要的最大显示字数（仅用于节点视图预览）。</summary>
        public const int SUMMARY_CHARS = 20;

        /// <summary>节点视图固定宽度（<c>DialogueNodeView</c> 用，<c>90-技术规范/03</c> §1.3 的「禁止写死宽高」针对运行时 UI 文本容器，编辑器节点不在其列）。</summary>
        public const float NODE_WIDTH = 240f;

        /// <summary>节点视图默认高度。</summary>
        public const float NODE_HEIGHT = 132f;

        /// <summary>自动布局层间水平间距。</summary>
        public const float LAYOUT_SPACING_X = 280f;

        /// <summary>自动布局层内垂直间距（备用；动态高度布局已改用累计位移 + LAYOUT_GAP_Y）。</summary>
        public const float LAYOUT_SPACING_Y = 140f;

        /// <summary>自动布局相邻节点之间的垂直留白，叠加在估算节点高度之上。</summary>
        public const float LAYOUT_GAP_Y = 64f;

        /// <summary>自动布局折叠周期：每 N 层换一列（X 折叠），避免超长直线串把 X 轴拉爆。</summary>
        public const int LAYOUT_FOLD = 10;

        /// <summary>自动布局原点。</summary>
        public const float LAYOUT_ORIGIN_X = 60f;

        /// <summary>自动布局原点。</summary>
        public const float LAYOUT_ORIGIN_Y = 60f;

        private const string POS_PREFS_PREFIX = "MRS.DialogueGraph.Positions.";

        /// <summary>占位符 <c>{PLY_NAME}</c> 等展开后的默认名按几字计。规格 3.2：默认名按 2 字计。</summary>
        private const string PLACEHOLDER_FILLER = "占位";

        private static readonly Regex PlaceholderPattern =
            new Regex(@"\{[A-Za-z_]+\}", RegexOptions.Compiled);

        // ===== 字段 =====

        private readonly DialogueGraphAsset _graph;

        /// <summary>直接引用 <c>graph.nodes</c>：不另存一份列表，避免两边不同步。</summary>
        private readonly List<DialogueNode> _nodes;

        private readonly Dictionary<string, Rect> _nodePositions =
            new Dictionary<string, Rect>();

        private bool _isDirty;

        /// <summary>未绑定资产时的兜底空列表，避免 <c>Nodes</c> 返回 null 让调用方到处判空。</summary>
        private static readonly List<DialogueNode> EmptyNodes = new List<DialogueNode>();

        // ===== 事件（L1 直连，见类注释的事件选型说明） =====

        /// <summary>图结构发生变化（节点/选项增删、id 改名）时触发。订阅方需重建全部节点视图。</summary>
        public event Action OnStructureChanged;

        /// <summary>单个节点内容发生变化（正文/选项文本/条件）时触发。订阅方只需刷新该节点。</summary>
        public event Action<DialogueNode> OnNodeChanged;

        /// <summary>脏标记变化时触发。窗口据此在标题加 <c>*</c>（R8）。</summary>
        public event Action<bool> OnDirtyChanged;

        // ===== 属性 =====

        /// <summary>当前绑定的资产。可能为 null（未绑定资产时窗口显示引导，不构造本类）。</summary>
        public DialogueGraphAsset Graph => _graph;

        /// <summary>全部节点。未绑定资产时为空列表而非 null，避免调用方到处判空。</summary>
        public IReadOnlyList<DialogueNode> Nodes => _nodes ?? EmptyNodes;

        /// <summary>是否有未落盘的修改。</summary>
        public bool IsDirty => _isDirty;

        /// <summary>节点数量。</summary>
        public int NodeCount => _nodes != null ? _nodes.Count : 0;

        // ===== 构造与释放 =====

        /// <summary>构造视图模型并载入已保存的节点坐标。</summary>
        public DialogueGraphViewModel(DialogueGraphAsset graph)
        {
            _graph = graph;
            if (graph != null)
            {
                // 资产可能是手工创建后 nodes 为 null 的状态，这里补一个空列表而不是到处判空
                if (graph.nodes == null) graph.nodes = new List<DialogueNode>();
                _nodes = graph.nodes;
            }
            LoadPositions();
        }

        /// <summary>
        /// 释放全部订阅者。窗口 <c>OnDestroy</c> 必须调用 —— 依据 <c>90-技术规范/05</c> §4.3 M5：
        /// 编辑器工具订阅事件后必须显式释放，编辑器会话比播放会话长得多，泄漏更致命。
        /// </summary>
        public void Dispose()
        {
            OnStructureChanged = null;
            OnNodeChanged = null;
            OnDirtyChanged = null;
        }

        // ===== 节点查询 =====

        /// <summary>按 id 取节点。</summary>
        public DialogueNode GetNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || _nodes == null) return null;
            foreach (var n in _nodes)
                if (n != null && n.nodeId == nodeId) return n;
            return null;
        }

        /// <summary>该 id 是否已被占用。新增节点与改名都要先问它（验收 B7）。</summary>
        public bool ContainsNodeId(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || _nodes == null) return false;
            foreach (var n in _nodes)
                if (n != null && n.nodeId == nodeId) return true;
            return false;
        }

        // ===== 节点增删与改名 =====

        /// <summary>
        /// 新增节点并返回一个不冲突的 id（形如 <c>n_3</c>）。
        /// 命名规则 <c>n_&lt;序号&gt;</c>，但必须逐个试到不冲突为止 ——
        /// 只用计数器会在「手工把某节点改名成 n_1」之后撞车（验收 B7）。
        /// </summary>
        public DialogueNode AddNode(string speaker, string text, Vector2 position)
        {
            if (_graph == null) return null;

            RecordUndo("添加对话节点");
            var node = new DialogueNode
            {
                nodeId = GenerateNodeId(),
                speaker = speaker ?? string.Empty,
                text = text ?? string.Empty,
                portraitId = string.Empty,
                choices = new List<DialogueChoice>()
            };
            _nodes.Add(node);
            _nodePositions[node.nodeId] = new Rect(position.x, position.y, NODE_WIDTH, NODE_HEIGHT);

            MarkDirty(true);
            OnStructureChanged?.Invoke();
            return node;
        }

        /// <summary>
        /// 删除节点，并把其他节点里指向它的 <c>nextNodeId</c> 置空。
        /// 注意是「置空」而不是留悬空 id：留着会在 <c>DialogueGraph.Validate()</c> 里报断链，
        /// 而选项文本本身要保留（策划写过的字不能因为删了个节点就丢）。
        /// </summary>
        public bool RemoveNode(string nodeId)
        {
            if (_graph == null || string.IsNullOrEmpty(nodeId)) return false;
            int index = IndexOfNode(nodeId);
            if (index < 0) return false;

            RecordUndo("删除对话节点");
            _nodes.RemoveAt(index);

            foreach (var n in _nodes)
            {
                if (n?.choices == null) continue;
                for (int i = 0; i < n.choices.Count; i++)
                {
                    var c = n.choices[i];
                    if (c == null) continue;
                    if (c.nextNodeId == nodeId) c.nextNodeId = string.Empty;
                }
            }

            _nodePositions.Remove(nodeId);
            MarkDirty(true);
            OnStructureChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// 改节点 id，并同步所有指向它的 <c>nextNodeId</c> 与坐标缓存。
        /// 存档只存 <c>nodeId</c> 字符串（契约 C4），改名等于让老存档的跳转失效 —— 窗口必须在调用前二次确认。
        /// 冲突或空 id 时返回 false，不改动任何数据。
        /// </summary>
        public bool RenameNodeId(string oldId, string newId)
        {
            if (_graph == null) return false;
            if (string.IsNullOrWhiteSpace(newId)) return false;
            if (newId == oldId) return false;
            if (ContainsNodeId(newId)) return false;

            var node = GetNode(oldId);
            if (node == null) return false;

            RecordUndo("重命名节点 id");
            node.nodeId = newId;

            foreach (var n in _nodes)
            {
                if (n?.choices == null) continue;
                foreach (var c in n.choices)
                {
                    if (c == null) continue;
                    if (c.nextNodeId == oldId) c.nextNodeId = newId;
                }
            }

            if (_nodePositions.TryGetValue(oldId, out var rect))
            {
                _nodePositions.Remove(oldId);
                _nodePositions[newId] = rect;
            }

            MarkDirty(true);
            OnStructureChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// 生成不冲突的节点 id。从 1 开始逐个试，跳过任何已被占用的号。
        /// </summary>
        private string GenerateNodeId()
        {
            string candidate;
            int i = 1;
            do
            {
                candidate = "n_" + i;
                i++;
            }
            while (ContainsNodeId(candidate) && i < 1000000);
            return candidate;
        }

        private int IndexOfNode(string nodeId)
        {
            if (_nodes == null) return -1;
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i] != null && _nodes[i].nodeId == nodeId) return i;
            return -1;
        }

        // ===== 选项 ⇄ 连线 =====

        /// <summary>
        /// 在 <paramref name="fromNodeId"/> 上追加一条指向 <paramref name="toNodeId"/> 的选项，返回其索引。
        /// 一条输出连线 = 一个选项，顺序即连线创建顺序（规格 3.2）。
        /// 选项文本留空由策划填 —— 工具不替编剧写字，也不预填任何剧情字面量（R5）。
        /// </summary>
        public int AddChoice(string fromNodeId, string toNodeId)
        {
            var from = GetNode(fromNodeId);
            if (from == null || string.IsNullOrEmpty(toNodeId)) return -1;

            RecordUndo("新增对话选项");
            if (from.choices == null) from.choices = new List<DialogueChoice>();
            from.choices.Add(new DialogueChoice
            {
                text = string.Empty,
                nextNodeId = toNodeId,
                condition = string.Empty,
                diaryNote = string.Empty
            });

            int index = from.choices.Count - 1;
            MarkDirty(true);
            OnNodeChanged?.Invoke(from);
            return index;
        }

        /// <summary>删除某条选项（即删除一条连线）。其后选项索引自动前移。</summary>
        public void RemoveChoice(string fromNodeId, int choiceIndex)
        {
            var from = GetNode(fromNodeId);
            if (from?.choices == null) return;
            if (choiceIndex < 0 || choiceIndex >= from.choices.Count) return;

            RecordUndo("删除对话选项");
            from.choices.RemoveAt(choiceIndex);
            MarkDirty(true);
            OnNodeChanged?.Invoke(from);
        }

        /// <summary>改某条选项的跳转目标（重新连一条线）。</summary>
        public void SetChoiceTarget(string fromNodeId, int choiceIndex, string toNodeId)
        {
            var from = GetNode(fromNodeId);
            if (from?.choices == null) return;
            if (choiceIndex < 0 || choiceIndex >= from.choices.Count) return;
            var choice = from.choices[choiceIndex];
            if (choice == null) return;

            RecordUndo("修改选项跳转");
            choice.nextNodeId = toNodeId ?? string.Empty;
            MarkDirty(true);
            OnNodeChanged?.Invoke(from);
        }

        /// <summary>
        /// 节点视图里编辑完正文/选项文本后调用：登记 Undo、置脏、通知刷新。
        /// </summary>
        public void NotifyNodeEdited(DialogueNode node)
        {
            if (node == null) return;
            RecordUndo("编辑对话节点");
            MarkDirty(true);
            OnNodeChanged?.Invoke(node);
        }

        // ===== 坐标 =====

        /// <summary>取节点坐标矩形。没有记录时给一个默认位置（不会抛异常，R10）。</summary>
        public Rect GetNodeRect(string nodeId)
        {
            if (!string.IsNullOrEmpty(nodeId) && _nodePositions.TryGetValue(nodeId, out var rect))
                return rect;
            return new Rect(LAYOUT_ORIGIN_X, LAYOUT_ORIGIN_Y, NODE_WIDTH, NODE_HEIGHT);
        }

        /// <summary>
        /// 记录拖拽后的坐标。刻意不登记 Undo —— 与规格第 9 节的退让一致：
        /// 节点增删可撤销，位置拖动不撤销（否则拖一下产生几十条 Undo 记录，Ctrl+Z 直接不可用）。
        /// 这个限制必须写进 README（G3）。
        /// </summary>
        public void SetNodePosition(string nodeId, Vector2 position)
        {
            if (string.IsNullOrEmpty(nodeId)) return;
            var rect = GetNodeRect(nodeId);
            _nodePositions[nodeId] = new Rect(position.x, position.y, rect.width, rect.height);
            MarkDirty(true);
        }

        /// <summary>
        /// 从 <c>EditorPrefs</c> 载入坐标。
        /// 键用资产 GUID 而非工程路径 —— GUID 是资产的稳定标识；资产被移动后缓存会失效，
        /// 此时全部节点退回默认坐标，窗口点「整理布局」即可恢复，不会报错也不会丢数据。
        /// 这里不是资产引用，不受 <c>90-技术规范/03</c> §3.1「按 address 引用」约束。
        /// </summary>
        public void LoadPositions()
        {
            _nodePositions.Clear();
            string key = GetPrefsKey();
            if (string.IsNullOrEmpty(key) || !EditorPrefs.HasKey(key)) return;

            NodePositionFile file = null;
            try
            {
                file = JsonUtility.FromJson<NodePositionFile>(EditorPrefs.GetString(key, string.Empty));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[对话图] 坐标缓存解析失败，退回默认布局：{e.Message}");
                return;
            }

            if (file?.items == null) return;
            foreach (var entry in file.items)
            {
                if (entry == null || string.IsNullOrEmpty(entry.nodeId)) continue;
                _nodePositions[entry.nodeId] =
                    new Rect(entry.x, entry.y, NODE_WIDTH, NODE_HEIGHT);
            }
        }

        /// <summary>把坐标写入 <c>EditorPrefs</c>。窗口点「保存」时调用。</summary>
        public void SavePositions()
        {
            string key = GetPrefsKey();
            if (string.IsNullOrEmpty(key)) return;

            var file = new NodePositionFile();
            foreach (var kv in _nodePositions)
                file.items.Add(new NodePositionEntry
                {
                    nodeId = kv.Key,
                    x = kv.Value.x,
                    y = kv.Value.y
                });

            EditorPrefs.SetString(key, JsonUtility.ToJson(file));
        }

        private string GetPrefsKey()
        {
            if (_graph == null) return null;
            string path = AssetDatabase.GetAssetPath(_graph);
            if (string.IsNullOrEmpty(path)) return null;
            string guid = AssetDatabase.AssetPathToGUID(path);
            return string.IsNullOrEmpty(guid) ? null : POS_PREFS_PREFIX + guid;
        }

        // ===== 自动布局 =====

        /// <summary>
        /// 估算单个节点在编辑器图里的实际（近似）高度。
        /// 整理布局据此累计 Y 位移，避免选项多的节点被下一层压住（验收 UX）。
        /// <para>说明：节点视图（<c>DialogueNodeView</c>）不直接把像素高度回传 ViewModel，
        /// 这里按「基准高度 + 每个选项行占用」估算，已覆盖绝大多数堆叠场景；
        /// 若未来节点视图高度随条件/奖励字段变化更大，再改为由视图上报高度。</para>
        /// </summary>
        private float EstimateNodeHeight(DialogueNode node)
        {
            if (node == null) return NODE_HEIGHT;
            int choices = node.choices != null ? node.choices.Count : 0;
            // 基准（标题 + 说话人 + 正文 + 字数/选项角标）约 NODE_HEIGHT；
            // 每行选项约占用 84px（序号/条件圆点 + 多行文本框 + 目标摘要）。
            return NODE_HEIGHT + choices * 110f;
        }

        /// <summary>
        /// 自动布局：无环时按入边深度分层，有环时退化为网格。
        /// 对话图允许环（「再问一次」这类分支天然成环），所以有环不报错、不删边（验收 B5）。
        /// 调用后窗口需自行把坐标刷到节点视图上。
        /// </summary>
        public void AutoLayout()
        {
            if (_nodes == null || _nodes.Count == 0) return;

            if (HasCycle()) LayoutAsGrid();
            else LayoutByDepth();

            MarkDirty(true);
        }

        /// <summary>
        /// 求每个节点的层级：入边前驱的最大深度 + 1，没有入边则为 0。
        /// 用迭代而非递归：无环时最多 N 轮收敛，且不会栈溢出。
        /// </summary>
        private void LayoutByDepth()
        {
            var depth = new Dictionary<string, int>();
            foreach (var n in _nodes)
                if (n != null && !string.IsNullOrEmpty(n.nodeId)) depth[n.nodeId] = 0;

            for (int round = 0; round < _nodes.Count; round++)
            {
                bool changed = false;
                foreach (var n in _nodes)
                {
                    if (n == null || string.IsNullOrEmpty(n.nodeId)) continue;

                    int d = 0;
                    foreach (var p in _nodes)
                    {
                        if (p == null || string.IsNullOrEmpty(p.nodeId)) continue;
                        // 选项边：p 的某个选项指向 n
                        if (p.choices != null)
                        {
                            foreach (var c in p.choices)
                            {
                                if (c == null || c.nextNodeId != n.nodeId) continue;
                                int pd = depth.TryGetValue(p.nodeId, out var v) ? v : 0;
                                if (pd + 1 > d) d = pd + 1;
                            }
                        }
                        // 线性续接边（nextNodeId）：旁白/长段靠它串联，必须计入前驱深度
                        if (!string.IsNullOrEmpty(p.nextNodeId) && p.nextNodeId == n.nodeId)
                        {
                            int pd = depth.TryGetValue(p.nodeId, out var v) ? v : 0;
                            if (pd + 1 > d) d = pd + 1;
                        }
                    }

                    if (depth.TryGetValue(n.nodeId, out var cur) && cur == d) continue;
                    depth[n.nodeId] = d;
                    changed = true;
                }
                if (!changed) break;
            }

            var layers = new Dictionary<int, List<string>>();
            foreach (var n in _nodes)
            {
                if (n == null || string.IsNullOrEmpty(n.nodeId)) continue;
                int d = depth.TryGetValue(n.nodeId, out var v) ? v : 0;
                if (!layers.TryGetValue(d, out var list))
                {
                    list = new List<string>();
                    layers[d] = list;
                }
                list.Add(n.nodeId);
            }

            // 层沿 X 递增、每 LAYOUT_FOLD 层折叠换列 —— 见 LayoutByDepthPlace 的折叠说明。
            LayoutByDepthPlace(layers);
        }

        /// <summary>
        /// 按「折叠深度」放置节点：每 <see cref="LAYOUT_FOLD"/> 层作为一个区块，区块内第 k 层落在第 k 列，
        /// 区块之间在 Y 方向顺序排开。区块内同一层的多个节点沿 Y 堆叠，区块高度取该区块最高一列。
        /// 这样既能表达「对话从左到右」的推进，又能把一条直线长串折成网格，避免 X 轴无限拉长、Y 轴全空。
        /// <para>为什么需要折叠：第 1 章大量旁白节点靠 nextNodeId 串联成一条长直线，
        /// 若不折叠，116 个节点会全部沿 X 轴排开，既看不全又难导航。</para>
        /// </summary>
        private void LayoutByDepthPlace(Dictionary<int, List<string>> layers)
        {
            const int fold = LAYOUT_FOLD;

            // 先按区块（depth / fold）分组并收集区块内的层号（升序）
            var blocks = new Dictionary<int, List<int>>();
            foreach (var d in layers.Keys)
            {
                int b = d / fold;
                if (!blocks.TryGetValue(b, out var list)) { list = new List<int>(); blocks[b] = list; }
                list.Add(d);
            }
            foreach (var list in blocks.Values) list.Sort();

            var blockKeys = new List<int>(blocks.Keys);
            blockKeys.Sort();

            float blockTop = LAYOUT_ORIGIN_Y;
            foreach (int b in blockKeys)
            {
                float colMaxBottom = blockTop;
                foreach (int d in blocks[b])
                {
                    float baseX = LAYOUT_ORIGIN_X + (d % fold) * LAYOUT_SPACING_X;
                    float y = blockTop;
                    foreach (var id in layers[d])
                    {
                        _nodePositions[id] = new Rect(baseX, y, NODE_WIDTH, NODE_HEIGHT);
                        y += EstimateNodeHeight(GetNode(id)) + LAYOUT_GAP_Y;
                    }
                    if (y > colMaxBottom) colMaxBottom = y;
                }
                // 下一区块从本区块最高一列之下开始，避免跨区块重叠
                blockTop = colMaxBottom + LAYOUT_GAP_Y;
            }
        }

        /// <summary>
        /// 有环时的退化布局：按节点顺序排成近似正方形网格。
        /// Y 按「行内最高节点」累计，避免多选项行把下一行节点压住（同深度布局的累计逻辑）。
        /// </summary>
        private void LayoutAsGrid()
        {
            int cols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(_nodes.Count)));

            // 先按行分组（保留列顺序），空列/缺 id 的节点自然跳过
            var rows = new List<List<string>>();
            for (int i = 0; i < _nodes.Count; i++)
            {
                var n = _nodes[i];
                int row = i / cols;
                while (rows.Count <= row) rows.Add(new List<string>());
                if (n != null && !string.IsNullOrEmpty(n.nodeId)) rows[row].Add(n.nodeId);
            }

            float y = LAYOUT_ORIGIN_Y;
            foreach (var rowIds in rows)
            {
                for (int c = 0; c < rowIds.Count; c++)
                {
                    _nodePositions[rowIds[c]] = new Rect(
                        LAYOUT_ORIGIN_X + c * LAYOUT_SPACING_X,
                        y, NODE_WIDTH, NODE_HEIGHT);
                }
                float maxH = NODE_HEIGHT;
                foreach (var id in rowIds) maxH = Mathf.Max(maxH, EstimateNodeHeight(GetNode(id)));
                y += maxH + LAYOUT_GAP_Y;
            }
        }

        /// <summary>三色标记法检测环（0=未访问，1=在当前路径上，2=已完成）。</summary>
        private bool HasCycle()
        {
            var state = new Dictionary<string, int>();
            foreach (var n in _nodes)
            {
                if (n == null || string.IsNullOrEmpty(n.nodeId)) continue;
                if (state.TryGetValue(n.nodeId, out var s) && s == 2) continue;
                if (DfsHasCycle(n.nodeId, state)) return true;
            }
            return false;
        }

        private bool DfsHasCycle(string nodeId, Dictionary<string, int> state)
        {
            if (state.TryGetValue(nodeId, out var s))
            {
                if (s == 1) return true;   // 回到当前路径上的节点 = 有环
                if (s == 2) return false;
            }

            state[nodeId] = 1;
            var node = GetNode(nodeId);
            if (node != null)
            {
                // 选项边
                if (node.choices != null)
                {
                    foreach (var c in node.choices)
                    {
                        // 指向不存在节点的 nextNodeId 会被 GetNode 判为 null，递归自然终止
                        if (c == null || string.IsNullOrEmpty(c.nextNodeId)) continue;
                        if (DfsHasCycle(c.nextNodeId, state)) return true;
                    }
                }
                // 线性续接边（nextNodeId）：必须与选项边一样纳入环检测，否则环判不出来
                if (!string.IsNullOrEmpty(node.nextNodeId))
                {
                    if (DfsHasCycle(node.nextNodeId, state)) return true;
                }
            }
            state[nodeId] = 2;
            return false;
        }

        // ===== 校验 =====

        /// <summary>
        /// 复用 <c>DialogueGraph.Validate()</c> 收集断链问题。
        /// ⚠️ 已知副作用：<c>Validate()</c> 内部会逐条 <c>Debug.LogWarning</c>，
        /// 窗口再按 <c>AnchorValidator.Report()</c> 格式汇总一次，Console 会有重复输出。
        /// 这是既有运行时代码的行为，R1 禁止本任务修改 <c>MRS.Core</c>，故保留原样。
        /// </summary>
        public List<string> CollectBrokenLinks()
        {
            return _graph != null ? _graph.Validate() : new List<string>();
        }

        /// <summary>
        /// 收集超长文本：节点正文 &gt; 45 字、选项 &gt; 20 字。
        /// **只告警，不阻断保存** —— 是否拆条由编剧决定（规格 3.2、验收 D3）。
        /// </summary>
        public List<TextLengthIssue> CollectTextLengthIssues()
        {
            var issues = new List<TextLengthIssue>();
            if (_nodes == null) return issues;

            foreach (var n in _nodes)
            {
                if (n == null) continue;

                int bodyLen = CountDisplayChars(n.text);
                if (bodyLen > MAX_BUBBLE_CHARS)
                {
                    issues.Add(new TextLengthIssue
                    {
                        nodeId = n.nodeId,
                        choiceIndex = -1,
                        charCount = bodyLen,
                        limit = MAX_BUBBLE_CHARS,
                        preview = TruncateForPreview(n.text, SUMMARY_CHARS)
                    });
                }

                if (n.choices == null) continue;
                for (int i = 0; i < n.choices.Count; i++)
                {
                    var c = n.choices[i];
                    if (c == null) continue;
                    int len = CountDisplayChars(c.text);
                    if (len <= MAX_CHOICE_CHARS) continue;
                    issues.Add(new TextLengthIssue
                    {
                        nodeId = n.nodeId,
                        choiceIndex = i,
                        charCount = len,
                        limit = MAX_CHOICE_CHARS,
                        preview = TruncateForPreview(c.text, SUMMARY_CHARS)
                    });
                }
            }
            return issues;
        }

        /// <summary>
        /// 按 <c>AnchorValidator.Report()</c> 的既有格式输出超长文本汇总（Console，不弹窗）。
        /// 与既有工具保持一致：在 Console 里比弹窗更利于连续修多条。
        /// </summary>
        public static void ReportTextLengthIssues(List<TextLengthIssue> issues)
        {
            if (issues == null || issues.Count == 0) return;

            var sb = new StringBuilder();
            sb.AppendLine($"[对话图] ⚠️ 发现 {issues.Count} 条超长文本（只告警，不阻断保存）：");
            foreach (var it in issues)
            {
                string where = it.choiceIndex < 0 ? "正文" : "选项 " + (it.choiceIndex + 1);
                sb.AppendLine($"  · {it.nodeId} {where} {it.charCount} 字（上限 {it.limit}）「{it.preview}」");
            }
            Debug.LogWarning(sb.ToString());
        }

        /// <summary>
        /// 统计显示字数：占位符 <c>{PLY_NAME}</c> 等按展开后的默认名长度计（2 字），其余按字符长度计。
        /// 依据规格 3.2 的字数统计规则与 <c>10-核心设计/05</c> §4 的占位符清单。
        /// </summary>
        public static int CountDisplayChars(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return PlaceholderPattern.Replace(text, PLACEHOLDER_FILLER).Length;
        }

        /// <summary>
        /// 生成单行预览文本（压平换行与制表符后硬截断）。
        /// **不追加省略号**：<c>90-技术规范/03</c> §1.2 明确规定严禁用省略号截断叙事文本，
        /// 「是否被截断」由字数角标表达，不靠 <c>…</c>。
        /// </summary>
        public static string TruncateForPreview(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (maxChars <= 0) return string.Empty;

            var sb = new StringBuilder(text.Length);
            foreach (char ch in text)
                sb.Append(ch == '\r' || ch == '\n' || ch == '\t' ? ' ' : ch);

            string flat = sb.ToString().Trim();
            return flat.Length <= maxChars ? flat : flat.Substring(0, maxChars);
        }

        /// <summary>取某节点正文的单行摘要，供节点视图显示。</summary>
        public string GetNodePreview(string nodeId)
        {
            var node = GetNode(nodeId);
            return node == null ? string.Empty : TruncateForPreview(node.text, SUMMARY_CHARS);
        }

        /// <summary>
        /// 取某条选项的摘要：<c>选项文本 → 目标节点首行摘要</c>。
        /// 这是 R7 的落地 —— 策划在 200 节点里不能靠记忆连线，必须一眼看出这一支通向哪里。
        /// </summary>
        public string GetChoiceSummary(DialogueChoice choice)
        {
            if (choice == null) return string.Empty;

            string label = string.IsNullOrEmpty(choice.text)
                ? "（未填）"
                : TruncateForPreview(choice.text, SUMMARY_CHARS);

            string target = string.IsNullOrEmpty(choice.nextNodeId)
                ? "（结束）"
                : "→ " + GetNodePreview(choice.nextNodeId);

            return label + " " + target;
        }

        // ===== 脏标记 =====

        /// <summary>窗口落盘成功后调用，清除未保存标识。</summary>
        public void ClearDirty()
        {
            MarkDirty(false);
        }

        private void MarkDirty(bool dirty)
        {
            if (_isDirty == dirty) return;
            _isDirty = dirty;
            OnDirtyChanged?.Invoke(dirty);
        }

        /// <summary>
        /// 登记撤销点。所有结构性修改都必须先走这里（R11）。
        /// 纯坐标拖动刻意不走这里，理由见 <c>SetNodePosition</c>。
        /// </summary>
        private void RecordUndo(string label)
        {
            if (_graph == null) return;
            // 一次修改 = 一条撤销记录。刻意不合并组：验收 E1 要求「建节点 → 连线 → 改文本」能被 Ctrl+Z 分三步回退。
            Undo.RecordObject(_graph, label);
        }
    }

    /// <summary>一条超长文本问题。供 <c>CollectTextLengthIssues()</c> 返回。</summary>
    public sealed class TextLengthIssue
    {
        /// <summary>所属节点 id。</summary>
        public string nodeId;

        /// <summary>选项索引；<c>-1</c> 表示节点正文。</summary>
        public int choiceIndex = -1;

        /// <summary>实际字数。</summary>
        public int charCount;

        /// <summary>该类型的上限（正文 45 / 选项 20）。</summary>
        public int limit;

        /// <summary>单行预览，便于在 Console 里认出是哪一条。</summary>
        public string preview;
    }

    /// <summary>单个节点的坐标缓存条目（<c>JsonUtility</c> 可序列化的扁平结构）。</summary>
    [Serializable]
    public sealed class NodePositionEntry
    {
        public string nodeId;
        public float x;
        public float y;
    }

    /// <summary>整张图的坐标缓存。<c>JsonUtility</c> 不支持 Dictionary，故用列表包裹一层。</summary>
    [Serializable]
    public sealed class NodePositionFile
    {
        public List<NodePositionEntry> items = new List<NodePositionEntry>();
    }
}
