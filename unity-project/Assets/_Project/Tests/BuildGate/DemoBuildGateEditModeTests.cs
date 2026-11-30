using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MRS.EditorTools;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// Demo 构建硬门禁的隔离单元测试。
    ///
    /// 所有场景集合都在内存中构造，不读取也不修改正式 EditorBuildSettings，
    /// 不启动 Unity Editor、不调用真实 BuildPipeline / 发行构建。
    /// 被测入口 BuildScript.ValidateSceneSet / RunDemoBuildGate 的
    /// 场景存在性与构建执行均通过委托注入，因此测试完全自包含。
    /// </summary>
    public class DemoBuildGateEditModeTests
    {
        private static readonly string[] Expected = BuildScript.DemoSceneNamesForTests;

        private static readonly string[] Excluded =
        {
            "DialogueTest",
            "Sandbox",
        };

        private static string[] Paths(params string[] names)
        {
            var result = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                result[i] = "Assets/_Project/Scenes/" + names[i] + ".unity";
            return result;
        }

        private static Func<string, bool> AllValid => _ => true;

        private static SceneSetValidation Validate(
            string[] actual,
            Func<string, bool> exists = null,
            string[] allKnown = null)
        {
            return BuildScript.ValidateSceneSet(
                Expected, Excluded, actual, exists ?? AllValid, allKnown);
        }

        [SetUp]
        public void SetUp()
        {
            // 负例会触发被测门禁的 Debug.LogError（这是它的预期行为）。
            // Unity Test Framework 默认把未预期的 LogError 判为测试失败，这里显式忽略。
            LogAssert.ignoreFailingMessages = true;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
        }

        // 1) 精确匹配 → PASS
        [Test]
        public void ExactMatch_Passes()
        {
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox"));
            Assert.IsTrue(result.Passed, string.Join("; ", result.Errors));
            Assert.AreEqual(0, result.Errors.Count);
            StringAssert.Contains("最终检查结果：PASS", result.Report);
            StringAssert.Contains("实际 enabled（4）", result.Report);
        }

        // 2) 缺少必需场景 → FAIL
        [Test]
        public void MissingRequiredScene_Fails()
        {
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("缺少必需场景") && e.Contains("FragmentSandbox")),
                string.Join("; ", result.Errors));
        }

        // 3) 增加额外 enabled 场景 → FAIL
        [Test]
        public void UnexpectedEnabledScene_Fails()
        {
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox", "ExtraScene"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("多余的 enabled 场景") && e.Contains("ExtraScene")),
                string.Join("; ", result.Errors));
        }

        // 4) ExcludedSceneNames 场景被启用 → FAIL
        [Test]
        public void ExcludedSceneEnabled_Fails()
        {
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox", "DialogueTest"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("排除场景被错误启用") && e.Contains("DialogueTest")),
                string.Join("; ", result.Errors));
        }

        // 5) 正式入口缺少 PrologueScene → FAIL（TG-DEV-09 已把序章纳入正式场景表）
        [Test]
        public void MissingPrologueScene_Fails()
        {
            var result = Validate(Paths("MainMenu", "LayerSandbox", "FragmentSandbox"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("缺少必需场景") && e.Contains("PrologueScene")),
                string.Join("; ", result.Errors));
            StringAssert.Contains("FAIL", result.Report);
        }

        // 6) 场景顺序错误 → FAIL
        [Test]
        public void WrongOrder_Fails()
        {
            var result = Validate(Paths("MainMenu", "LayerSandbox", "PrologueScene", "FragmentSandbox"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("场景顺序不匹配")),
                string.Join("; ", result.Errors));
        }

        // 7) 启动场景错误 → FAIL
        [Test]
        public void WrongStartupScene_Fails()
        {
            var result = Validate(Paths("PrologueScene", "MainMenu", "LayerSandbox", "FragmentSandbox"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("启动场景错误")),
                string.Join("; ", result.Errors));
        }

        // 8) 重复场景路径 → FAIL
        [Test]
        public void DuplicateScenePath_Fails()
        {
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox", "LayerSandbox"));
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("重复场景路径")),
                string.Join("; ", result.Errors));
        }

        // 9) 无效场景资源 → FAIL
        [Test]
        public void InvalidSceneAsset_Fails()
        {
            Func<string, bool> rejectFragment = path => !path.Contains("FragmentSandbox");
            var result = Validate(Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox"), rejectFragment);
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("无效场景资源")),
                string.Join("; ", result.Errors));
        }

        // 10) 门禁失败时不会调用实际构建管线（通过注入 executor 计数验证）
        [Test]
        public void GateFailure_DoesNotInvokeBuildExecutor()
        {
            // 门禁失败时生产代码会输出一条 Error（BuildScript.cs:274）。
            // 按 Unity Test Framework 推荐方式显式声明该预期日志，避免被判为未处理错误。
            LogAssert.Expect(LogType.Error, new Regex("Demo 场景配置硬门禁未通过"));

            int buildCalls = 0;
            SceneSetValidation validation;
            bool ok = BuildScript.RunDemoBuildGate(
                Expected,
                Excluded,
                Paths("MainMenu", "PrologueScene", "LayerSandbox"), // 缺 FragmentSandbox → 校验失败
                AllValid,
                scenes => { buildCalls++; return true; },
                Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox", "DialogueTest"),
                out validation);

            Assert.IsFalse(ok);
            Assert.AreEqual(0, buildCalls, "校验失败时构建执行器不得被调用");
            Assert.IsFalse(validation.Passed);
        }

        // 10b) 对照：校验通过时构建执行器恰好调用一次（证明门禁不是恒定阻断）
        [Test]
        public void GateSuccess_InvokesBuildExecutorOnce()
        {
            int buildCalls = 0;
            string[] passedScenes = null;
            SceneSetValidation validation;
            bool ok = BuildScript.RunDemoBuildGate(
                Expected,
                Excluded,
                Paths("MainMenu", "PrologueScene", "LayerSandbox", "FragmentSandbox"),
                AllValid,
                scenes => { buildCalls++; passedScenes = scenes; return true; },
                null,
                out validation);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, buildCalls);
            Assert.IsTrue(validation.Passed);
            Assert.IsNotNull(passedScenes);
            Assert.AreEqual(4, passedScenes.Length);
            Assert.AreEqual("MainMenu", System.IO.Path.GetFileNameWithoutExtension(passedScenes[0]));
        }
    }
}
