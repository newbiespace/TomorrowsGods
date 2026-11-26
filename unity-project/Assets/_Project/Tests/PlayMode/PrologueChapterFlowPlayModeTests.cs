using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MRS.Core.Chapter;
using MRS.Core.Dialogue;
using MRS.Core.Save;
using MRS.Core.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MRS.Tests.PlayMode
{
    /// <summary>
    /// 回归：相邻 startDialogue 步必须能连续推进。
    ///
    /// ch0 的 prologue_arrive → prologue_shop → prologue_reflectia 三步紧邻，
    /// 2026-11-17 前曾因 DialogueRunner.End() 在回调里同步启动新对话后又清空
    /// 新 _onComplete，导致幕②结束后 Director 收不到完成回调，流程静默停住。
    /// 本用例锁死这条路径，防止回调清空时机再次回退。
    /// </summary>
    public class PrologueChapterFlowPlayModeTests
    {
        private const string PrologueScene = "PrologueScene";

        private static string StepId()
        {
            var f = typeof(Chapter1Director).GetField("s_stepId",
                BindingFlags.Static | BindingFlags.NonPublic);
            return f == null ? "<no field>" : (f.GetValue(null) as string) ?? "<null>";
        }

        private static void IsolateSave()
        {
            foreach (var save in Object.FindObjectsByType<SaveSystem>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                save.gameObject.SetActive(false);
        }

        [UnityTest]
        public IEnumerator AdjacentStartDialogueSteps_AdvanceThroughThreeActs()
        {
            Chapter1Director.ResetProgress();
            yield return PlayModeTestSceneLoader.LoadTestScene(PrologueScene, LoadSceneMode.Single);
            yield return null;
            IsolateSave();

            var runner = Object.FindFirstObjectByType<DialogueRunner>();
            var world = Object.FindFirstObjectByType<WorldStateDirector>();
            Assert.That(runner, Is.Not.Null, "PrologueScene 没有 DialogueRunner");
            Assert.That(world, Is.Not.Null, "PrologueScene 没有 WorldStateDirector");

            var nodes = new List<string>();
            int endCount = 0;
            System.Action<DialogueNode> onNode = node => nodes.Add(node.nodeId);
            System.Action onEnd = () => endCount++;
            runner.OnNodeChanged += onNode;
            runner.OnDialogueEnded += onEnd;

            int guard = 0;
            while (endCount < 3 && guard++ < 1200)
            {
                if (runner.CurrentNode != null) runner.Advance();
                yield return null;
            }

            runner.OnNodeChanged -= onNode;
            runner.OnDialogueEnded -= onEnd;

            Assert.That(endCount, Is.EqualTo(3), "ch0 三段对话应各 End 一次，实际=" + endCount);
            Assert.That(nodes, Does.Contain("p30"), "幕② p30 应起播");
            Assert.That(nodes, Does.Contain("p49"), "幕②应走到 p49");
            Assert.That(nodes, Does.Contain("p60"), "幕③ p60 应起播");
            Assert.That(nodes, Does.Contain("p79"), "幕③应走到 p79");
            Assert.That(StepId(), Is.EqualTo("prologue_reflectia"),
                "三幕走完后应停在 prologue_reflectia，实际=" + StepId());
            Assert.That(world.CurrentLayer, Is.EqualTo(WorldLayer.Reflectia),
                "幕③ setLayer 后应处于 Reflectia，实际=" + world.CurrentLayer);
        }
    }
}
