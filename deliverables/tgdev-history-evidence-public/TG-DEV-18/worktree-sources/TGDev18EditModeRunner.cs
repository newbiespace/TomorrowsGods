using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>Temporary TG-DEV-18 worktree-only runner. Not part of the production change.</summary>
    public static class TGDev18EditModeRunner
    {
        private const string ResultPath = @"<TEST_ROOT>/Results/editmode_worktree.json";

        public static void RunAndExit()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            var api = new TestRunnerApi();
            api.RegisterCallbacks(new Callback());
            api.Execute(new ExecutionSettings
            {
                filters = new[] { new Filter { testMode = TestMode.EditMode } }
            });
        }

        private sealed class Callback : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                string summary = string.Format(
                    "{{\"schema\":\"tg18.editmode.v1\",\"passed\":{0},\"failed\":{1},\"skipped\":{2},\"result\":\"{3}\"}}\n",
                    result.PassCount, result.FailCount, result.SkipCount, result.ResultState);
                File.WriteAllText(ResultPath, summary, new UTF8Encoding(false));
                Debug.Log("TG18_EDITMODE_RESULT " + summary.Trim());
                EditorApplication.Exit(result.FailCount == 0 ? 0 : 1);
            }

            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.ResultState == "Failed")
                    Debug.LogError("TG18_EDITMODE_TEST_FAILED " + result.Test.FullName + " " + result.Message);
            }
        }
    }
}
