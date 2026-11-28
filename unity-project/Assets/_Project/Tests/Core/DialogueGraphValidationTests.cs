using System.Collections.Generic;
using System.Linq;
using MRS.Core.Dialogue;
using NUnit.Framework;
using UnityEngine;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 对话图「全灰选项」静态校验 EditMode 测试。
    ///
    /// 运行时依据（DialogueRunner.cs）：Advance() 在节点有选项时第一行即 return，
    /// 既不读 nextNodeId，也不执行 IsJumpNode 的跨图跳转；IsTransparentJump 也要求无选项。
    /// 因此有选项节点没有自动出口，全部选项恒假即必然卡死。
    ///
    /// 全部用例只用内存中的 ScriptableObject，不加载也不修改第一章资产。
    /// </summary>
    [TestFixture]
    public class DialogueGraphValidationTests
    {
        private DialogueGraph _graph;
        private List<string> _errors;
        private List<string> _warnings;

        [SetUp]
        public void SetUp()
        {
            _graph = ScriptableObject.CreateInstance<DialogueGraph>();
            _graph.name = "DialogueGraph_TestFixture";
            _graph.nodes = new List<DialogueNode>();
            _errors = new List<string>();
            _warnings = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_graph != null) UnityEngine.Object.DestroyImmediate(_graph);
        }

        private static DialogueChoice Choice(string condition, string next = "")
        {
            return new DialogueChoice
            {
                text = "option",
                condition = condition,
                nextNodeId = next,
            };
        }

        private static DialogueNode Node(string id, params DialogueChoice[] choices)
        {
            return new DialogueNode
            {
                nodeId = id,
                text = "line",
                choices = choices.ToList(),
            };
        }

        private void Check()
        {
            _graph.ValidateChoiceExits(_errors, _warnings);
        }

        private DialogueNode AddDeadNode(string id = "dead_node")
        {
            var node = Node(id, Choice("courage:ge:101"), Choice("courage:lt:0"));
            _graph.nodes.Add(node);
            return node;
        }

        // ===== 1. 全部静态恒假、无任何出口字段 =====

        [Test]
        public void AllChoicesStaticallyFalse_NoExitFields_ReportsDeadlock()
        {
            AddDeadNode();
            Check();

            Assert.AreEqual(1, _errors.Count, "全部恒假且无出口必须报 1 条 ERROR");
            Assert.IsTrue(_errors[0].Contains("dead_node"), "错误必须包含节点 ID");
            Assert.IsTrue(_errors[0].Contains("全灰死锁"), "错误必须标明全灰死锁");
            Assert.IsEmpty(_warnings);
        }

        // ===== 2. 全部静态恒假，但配置了 nextNodeId =====

        [Test]
        public void AllChoicesStaticallyFalse_WithNextNodeId_StillReportsDeadlock()
        {
            var node = AddDeadNode();
            node.nextNodeId = "next_node";
            _graph.nodes.Add(Node("next_node")); // 让整图 Validate() 也无断链噪音

            Check();

            Assert.AreEqual(1, _errors.Count,
                "有选项时 Advance() 直接 return，nextNodeId 不会被读取，不得因此放过");
            Assert.IsTrue(_errors[0].Contains("dead_node"));
        }

        // ===== 3. 全部静态恒假，但配置了无法实际执行的跨图目标 =====

        [Test]
        public void AllChoicesStaticallyFalse_WithUnreachableCrossGraphTarget_StillReportsDeadlock()
        {
            var node = AddDeadNode();
            node.jumpToGraphAddress = "game/dialogue/does_not_exist";

            Check();

            Assert.AreEqual(1, _errors.Count,
                "有选项时跨图跳转不执行，字段存在不等于合法出口");
        }

        [Test]
        public void AllChoicesStaticallyFalse_WithChoiceLevelJump_StillReportsDeadlock()
        {
            // 选项带跨图跳转字段，但恒假选项永远不会被选中 → 仍无出口
            var choice = Choice("courage:ge:101");
            choice.jumpToGraphAddress = "game/dialogue/ch2";
            _graph.nodes.Add(Node("dead_node", choice));

            Check();

            Assert.AreEqual(1, _errors.Count, "不可选的选项携带跳转字段不构成出口");
        }

        // ===== 4. 至少存在一个无条件可选选项 =====

        [Test]
        public void OneUnconditionalChoice_NoError()
        {
            _graph.nodes.Add(Node("ok", Choice("courage:ge:101"), Choice("")));

            Check();

            Assert.IsEmpty(_errors, "存在无条件选项时不得报死锁");
            Assert.IsEmpty(_warnings);
        }

        // ===== 5. 仅存在正常运行时动态条件 =====

        [Test]
        public void OnlyRuntimeDynamicChoices_NoErrorAndNoWarning()
        {
            _graph.nodes.Add(Node("dynamic", Choice("courage:ge:20"), Choice("childlike:ge:2")));

            Check();

            Assert.IsEmpty(_errors, "动态条件不得简单判定为恒假");
            Assert.IsEmpty(_warnings, "正常动态条件是常规内容，不应产生无意义 WARNING");
        }

        // ===== 6. 部分恒假、部分动态条件 =====

        [Test]
        public void MixedStaticFalseAndDynamic_ReportsOnlySpecificWarning()
        {
            _graph.nodes.Add(Node("mixed", Choice("courage:ge:101"), Choice("tenderness:ge:30")));

            Check();

            Assert.IsEmpty(_errors, "存在可满足的动态选项，不是确定死锁");
            Assert.AreEqual(1, _warnings.Count, "只有存在已证明恒假选项时才给具体提示");
            Assert.IsTrue(_warnings[0].Contains("mixed"));
            Assert.IsTrue(_warnings[0].Contains("恒不成立"));
            Assert.IsTrue(_warnings[0].Contains("运行时"));
        }

        // ===== 7. 无选项节点 / 结束节点 / 合法跳转节点 =====

        [Test]
        public void NoChoices_EndNode_ValidJumpNode_NoFalsePositive()
        {
            var talk = Node("talk"); // 空 choices 列表 + nextNodeId：真实可执行的线性续接
            talk.nextNodeId = "end";
            var end = new DialogueNode { nodeId = "end", choices = null };
            var jump = new DialogueNode
            {
                nodeId = "jump",
                choices = null,
                jumpToGraphAddress = "game/dialogue/ch2",
            };
            _graph.nodes.Add(talk);
            _graph.nodes.Add(end);
            _graph.nodes.Add(jump);

            Check();

            Assert.IsEmpty(_errors, "无选项节点不是全灰检测对象");
            Assert.IsEmpty(_warnings);
        }

        // ===== 7b. null 选项：非法数据必须明确报错 =====

        [Test]
        public void NullChoice_ReportsExplicitError()
        {
            _graph.nodes.Add(Node("null_choice", (DialogueChoice)null));

            Check();

            Assert.AreEqual(1, _errors.Count, "null 选项必须产生确定 ERROR");
            Assert.IsTrue(_errors[0].Contains("null_choice"));
            Assert.IsTrue(_errors[0].Contains("null 选项"));
        }

        [Test]
        public void NullChoice_WithValidChoice_StillReportsErrorButNoDeadlock()
        {
            _graph.nodes.Add(Node("mixed_null", null, Choice("")));

            Check();

            Assert.AreEqual(1, _errors.Count, "null 选项 ERROR 不因同节点存在合法选项而消失");
            Assert.IsTrue(_errors[0].Contains("null 选项"));
            Assert.IsEmpty(_warnings, "合法无条件选项不应触发全灰死锁警告");
        }

        // ===== 8. 运行时宽容策略：空条件 / 格式错误 / 未知维度 =====

        [TestCase((string)null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("badformat")]
        [TestCase("courage:xx:20")]
        [TestCase("courage:ge:abc")]
        [TestCase("warmth:ge:20")]
        [TestCase(" courage:ge:101")] // 运行时 CheckCondition 不 Trim → 未知维度 → 放行
        public void TolerantConditions_AreSelectable(string condition)
        {
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.Selectable,
                DialogueGraph.ClassifyChoice(condition));
        }

        [Test]
        public void TolerantConditionNode_NoDeadlockReport()
        {
            _graph.nodes.Add(Node("tolerant",
                Choice(null), Choice("badformat"), Choice("warmth:ge:20")));

            Check();

            Assert.IsEmpty(_errors, "运行时宽容放行的条件不得被判为全灰");
            Assert.IsEmpty(_warnings);
        }

        // ===== 9. 五维值域 [0,100] 边界条件 =====

        [TestCase("courage:ge:0", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("courage:ge:1", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:ge:100", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:ge:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:gt:-1", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("courage:gt:0", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:gt:99", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:gt:100", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:le:-1", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:le:0", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:le:99", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:le:100", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("courage:lt:0", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:lt:1", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:lt:100", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:lt:101", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("courage:eq:-1", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:eq:0", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:eq:100", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:eq:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("courage:ne:-1", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("courage:ne:0", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:ne:100", DialogueGraph.ChoiceStaticState.RuntimeDependent)]
        [TestCase("courage:ne:101", DialogueGraph.ChoiceStaticState.Selectable)]
        [TestCase("childlike:ge:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("tenderness:ge:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("knowledge:ge:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        [TestCase("protection:ge:101", DialogueGraph.ChoiceStaticState.Unselectable)]
        public void HeartDimensionBoundaries_AreClassifiedCorrectly(
            string condition, DialogueGraph.ChoiceStaticState expected)
        {
            Assert.AreEqual(expected, DialogueGraph.ClassifyChoice(condition));
        }

        // ===== 集成：确定死锁必须进入 Validate() 返回的阻断清单 =====

        [Test]
        public void Validate_IntegratesDeadlockIntoBlockingErrors()
        {
            AddDeadNode();

            var issues = _graph.Validate();

            Assert.IsTrue(
                issues.Any(i => i.Contains(_graph.name) && i.Contains("dead_node") && i.Contains("全灰死锁")),
                "Validate() 必须把确定死锁放进返回给 QA 的阻断清单，并带图名与节点 ID");
        }
    }
}
