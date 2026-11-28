using System.Collections;
using System.Linq;
using System.Reflection;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace MRS.Tests.Core
{
    /// <summary>
    /// 对话选择健壮性回归：null 选项安全降级、条件空白字符语义三方一致。
    /// 全部为 EditMode 内存测试，不加载也不修改正式剧情资产。
    /// </summary>
    [TestFixture]
    public class DialogueChoiceRobustnessEditModeTests
    {
        private const BindingFlags InstanceNonPublic =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticNonPublic =
            BindingFlags.Static | BindingFlags.NonPublic;

        private GameObject _saveGo;
        private GameObject _uiGo;
        private GameObject _runnerGo;
        private SaveSystem _save;
        private DialogueUI _ui;
        private DialogueRunner _runner;

        [SetUp]
        public void SetUp()
        {
            typeof(SaveSystem).GetMethod("ResetStatics", StaticNonPublic)?.Invoke(null, null);

            _saveGo = new GameObject("ChoiceRobustnessSave");
            _save = _saveGo.AddComponent<SaveSystem>();
            SetStaticProperty(typeof(SaveSystem), "Instance", _save);
            SetCurrent(new SaveData());

            _uiGo = new GameObject("ChoiceRobustnessUI");
            _ui = _uiGo.AddComponent<DialogueUI>();
            SetField(_ui, "_choices", new VisualElement());

            _runnerGo = new GameObject("ChoiceRobustnessRunner");
            _runner = _runnerGo.AddComponent<DialogueRunner>();
            SetField(_runner, "saveSystem", _save);
        }

        [TearDown]
        public void TearDown()
        {
            if (_runnerGo != null) Object.DestroyImmediate(_runnerGo);
            if (_uiGo != null) Object.DestroyImmediate(_uiGo);
            if (_saveGo != null) Object.DestroyImmediate(_saveGo);
            typeof(SaveSystem).GetMethod("ResetStatics", StaticNonPublic)?.Invoke(null, null);
        }

        // ===== reflection helpers =====

        private static object InvokeInstance(object target, string name, params object[] args)
        {
            var m = target.GetType().GetMethod(name, InstanceNonPublic);
            Assert.IsNotNull(m, "应保留私有方法 " + name);
            return m.Invoke(target, args);
        }

        private static object GetField(object target, string name)
        {
            var f = target.GetType().GetField(name, InstanceNonPublic);
            Assert.IsNotNull(f, "应保留私有字段 " + name);
            return f.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, InstanceNonPublic);
            Assert.IsNotNull(f, "应保留私有字段 " + name);
            f.SetValue(target, value);
        }

        private static void SetStaticProperty(System.Type type, string name, object value)
        {
            var p = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
            Assert.IsNotNull(p, "应保留静态属性 " + name);
            p.GetSetMethod(true).Invoke(null, new[] { value });
        }

        private void SetCurrent(SaveData data)
        {
            var p = typeof(SaveSystem).GetProperty("Current", BindingFlags.Instance | BindingFlags.Public);
            Assert.IsNotNull(p);
            p.GetSetMethod(true).Invoke(_save, new object[] { data });
        }

        private static bool TryParseUi(string condition, out int dimIndex, out string symbol, out int target)
        {
            var m = typeof(DialogueUI).GetMethod("TryParseCondition", StaticNonPublic);
            Assert.IsNotNull(m, "DialogueUI.TryParseCondition 应保留");
            var args = new object[] { condition, 0, "", 0 };
            bool ok = (bool)m.Invoke(null, args);
            dimIndex = (int)args[1];
            symbol = (string)args[2];
            target = (int)args[3];
            return ok;
        }

        private bool EvaluateUi(string condition, out int dimIndex, out string symbol)
        {
            var args = new object[] { condition, 0, "" };
            bool ok = (bool)InvokeInstance(_ui, "EvaluateCondition", args);
            dimIndex = (int)args[1];
            symbol = (string)args[2];
            return ok;
        }

        private bool CheckRunner(string condition)
            => (bool)InvokeInstance(_runner, "CheckCondition", condition);

        private IEnumerator Rows()
            => ((IEnumerable)GetField(_ui, "_rows")).GetEnumerator();

        private static object[] RowsArray(IEnumerator rows)
        {
            var list = new System.Collections.Generic.List<object>();
            while (rows.MoveNext()) list.Add(rows.Current);
            return list.ToArray();
        }

        private static bool RowAvailable(object row) => (bool)GetField(row, "Available");
        private static string RowText(object row) => ((Label)GetField(row, "Label")).text;

        private static DialogueChoice Choice(string condition, string text = "option")
            => new DialogueChoice { text = text, condition = condition };

        private static DialogueNode Node(string id, params DialogueChoice[] choices)
            => new DialogueNode { nodeId = id, text = "line", choices = choices.ToList() };

        // ===== A. null 选项 =====

        [Test]
        public void BuildChoices_NullChoice_DegradesSafelyAndKeepsIndexAlignment()
        {
            SetCurrent(new SaveData { courage = 0 });
            var node = Node("null_ui", null, Choice("courage:ge:1", "勇气选项"));

            InvokeInstance(_ui, "BuildChoices", node);
            var rows = RowsArray(Rows());

            Assert.AreEqual(2, rows.Length, "null 选项也必须占一个下标，保持 runner.Choose(index) 对齐");
            Assert.IsFalse(RowAvailable(rows[0]), "null 选项必须降级为不可用");
            Assert.AreEqual("（无效选项）", RowText(rows[0]));
            Assert.IsFalse(RowAvailable(rows[1]), "勇气 0 时合法选项应灰显");

            SetCurrent(new SaveData { courage = 1 });
            InvokeInstance(_ui, "BuildChoices", node);
            rows = RowsArray(Rows());

            Assert.AreEqual(2, rows.Length);
            Assert.IsFalse(RowAvailable(rows[0]), "null 选项不得因重建而变成可选");
            Assert.IsTrue(RowAvailable(rows[1]), "正常选项仍按条件生效，不受 null 占位影响");
        }

        [Test]
        public void BuildChoices_EmptyChoices_NoRows()
        {
            InvokeInstance(_ui, "BuildChoices", Node("empty"));
            Assert.AreEqual(0, RowsArray(Rows()).Length, "空 choices 不应产生任何选项行");
        }

        [Test]
        public void BuildChoices_NormalChoices_KeepOrderAndAvailability()
        {
            SetCurrent(new SaveData { courage = 0 });
            InvokeInstance(_ui, "BuildChoices", Node("normal", Choice("", "无条件"), Choice("courage:ge:1", "需勇气")));
            var rows = RowsArray(Rows());

            Assert.AreEqual(2, rows.Length);
            Assert.IsTrue(RowAvailable(rows[0]));
            Assert.IsFalse(RowAvailable(rows[1]));
            Assert.IsTrue(RowText(rows[0]).Contains("无条件"), "首个选项文本应保持原样（允许选中标记前缀）");
            Assert.IsTrue(RowText(rows[1]).Contains("需勇气"), "第二个选项文本应保持原样");
        }

        // ===== B. 空白字符语义三方一致 =====

        [TestCase(" courage:ge:101")]
        [TestCase("courage :ge:101")]
        [TestCase("courage: ge:101")]
        public void WhitespaceInDimensionOrOperator_AllLayersTreatAsUnknownAndLenient(string condition)
        {
            SetCurrent(new SaveData { courage = 100 });

            Assert.IsFalse(TryParseUi(condition, out _, out _, out _), "维度/符号位不做 Trim，必须视为未知条件");
            Assert.IsTrue(EvaluateUi(condition, out _, out _), "UI 应按宽容策略放行");
            Assert.IsTrue(CheckRunner(condition), "运行时应按未知条件放行");
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.Selectable,
                DialogueGraph.ClassifyChoice(condition), "静态校验不得把未知条件判为恒假");
        }

        [TestCase("courage:ge: 101")]
        [TestCase("courage:ge:101 ")]
        public void WhitespaceAroundNumber_FollowsExistingIntTryParseTolerance(string condition)
        {
            SetCurrent(new SaveData { courage = 100 });

            Assert.IsTrue(TryParseUi(condition, out _, out _, out _), "数值位沿用 int.TryParse 既有宽容");
            Assert.IsFalse(EvaluateUi(condition, out _, out _), "目标 101 超出值域，UI 应灰显");
            Assert.IsFalse(CheckRunner(condition), "运行时同样按目标 101 判定");
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.Unselectable,
                DialogueGraph.ClassifyChoice(condition), "静态校验应识别为恒不成立");
        }

        [TestCase("badformat")]
        [TestCase("courage:xx:20")]
        [TestCase("courage:ge:abc")]
        [TestCase("warmth:ge:20")]
        [TestCase("courage:ge:20:extra")]
        public void IllegalAndUnknownConditions_AllLayersStayLenient(string condition)
        {
            Assert.IsFalse(TryParseUi(condition, out _, out _, out _));
            Assert.IsTrue(EvaluateUi(condition, out _, out _));
            Assert.IsTrue(CheckRunner(condition));
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.Selectable,
                DialogueGraph.ClassifyChoice(condition));
        }

        [TestCase("courage:ge:1", 0, false)]
        [TestCase("courage:ge:1", 1, true)]
        [TestCase("childlike:ge:2", 1, false)]
        [TestCase("childlike:ge:2", 2, true)]
        [TestCase("protection:le:1", 2, false)]
        [TestCase("protection:le:1", 1, true)]
        public void ValidCondition_UIAndRunnerAgreeAndStaticRemainsRuntimeDependent(
            string condition, int value, bool expected)
        {
            var data = new SaveData();
            if (condition.StartsWith("courage")) data.courage = value;
            else if (condition.StartsWith("childlike")) data.childlike = value;
            else if (condition.StartsWith("protection")) data.protection = value;
            SetCurrent(data);

            Assert.IsTrue(TryParseUi(condition, out _, out _, out _), "合法条件必须可解析");
            Assert.AreEqual(expected, EvaluateUi(condition, out _, out _), "UI 可选状态错误");
            Assert.AreEqual(expected, CheckRunner(condition), "运行时执行结果错误");
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.RuntimeDependent,
                DialogueGraph.ClassifyChoice(condition), "静态校验应保留动态条件语义");
        }

        [Test]
        public void StaticallyUnselectableCondition_AllLayersReject()
        {
            const string condition = "courage:ge:101";
            SetCurrent(new SaveData { courage = 100 });

            Assert.IsTrue(TryParseUi(condition, out _, out _, out _));
            Assert.IsFalse(EvaluateUi(condition, out _, out _));
            Assert.IsFalse(CheckRunner(condition));
            Assert.AreEqual(DialogueGraph.ChoiceStaticState.Unselectable,
                DialogueGraph.ClassifyChoice(condition));
        }
    }
}
