using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// 构建脚本。支持命令行调用，便于快速出包测试。
    ///
    /// 命令行用法：
    ///   Unity -batchmode -quit -projectPath "&lt;项目路径&gt;" \
    ///         -executeMethod MRS.EditorTools.BuildScript.BuildWindows \
    ///         -logFile -
    ///
    /// 【为什么不建议上 CI】
    /// GitHub Actions 跑 Unity 需要处理授权激活（UnityLicense 之类的密文），
    /// 个人项目的收益低于成本。本地一条命令就够了。
    /// </summary>
    public static class BuildScript
    {
        private const string OutputDir = "Builds/Windows";
        private const string ExecutableName = "TomorrowGods.exe";

        [MenuItem("MRS/构建/构建 Windows 版本 %#B")]
        public static void BuildWindows()
        {
            bool ok = Build(
                BuildTarget.StandaloneWindows64,
                $"{OutputDir}/{ExecutableName}",
                false);
            Debug.Log(ok ? "[构建] ✅ 成功" : "[构建] ❌ 失败，详见日志");
        }

        [MenuItem("MRS/构建/构建并运行")]
        public static void BuildAndRun()
        {
            string path = $"{OutputDir}/{ExecutableName}";
            if (Build(BuildTarget.StandaloneWindows64, path, false))
            {
                Debug.Log($"[构建] 正在运行：{path}");
                Application.OpenURL($"file://{System.IO.Path.GetFullPath(path)}");
            }
        }

        public static void BuildWindowsCommandLine()
        {
            bool ok = Build(
                BuildTarget.StandaloneWindows64,
                $"{OutputDir}/{ExecutableName}",
                false);
            // 命令行模式下用退出码表达结果，方便外部脚本判断
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Build(BuildTarget target, string outputPath, bool isDev)
        {
            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenes(),
                locationPathName = outputPath,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = isDev
                    ? BuildOptions.Development | BuildOptions.AllowDebugging
                    : BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(
                    $"[构建] 成功：{summary.outputPath}\n" +
                    $"  大小：{summary.totalSize / (1024 * 1024)} MB\n" +
                    $"  耗时：{summary.totalTime.TotalSeconds:F1} 秒");
                return true;
            }

            Debug.LogError($"[构建] 失败（{summary.result}），错误 {summary.totalErrors} 个：");
            foreach (var step in report.steps)
            {
                foreach (var msg in step.messages)
                {
                    if (msg.type == LogType.Error || msg.type == LogType.Exception)
                        Debug.LogError($"  [{step.name}] {msg.content}");
                }
            }
            return false;
        }

        private static string[] GetEnabledScenes()
        {
            var scenes = new System.Collections.Generic.List<string>();
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s.enabled) scenes.Add(s.path);
            }

            if (scenes.Count == 0)
                Debug.LogWarning("[构建] 没有启用任何场景，将使用当前打开的场景。");

            return scenes.ToArray();
        }
    }
}
