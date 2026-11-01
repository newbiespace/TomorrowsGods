using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// 构建脚本。支持菜单与命令行调用，便于快速出包测试。
    ///
    /// 命令行用法：
    ///   Unity -batchmode -quit -projectPath "&lt;项目路径&gt;" \
    ///         -executeMethod MRS.EditorTools.BuildScript.BuildDemoCommandLine \
    ///         -logFile -
    ///
    /// 【为什么不建议上 CI】
    /// GitHub Actions 跑 Unity 需要处理授权激活（UnityLicense 之类的密文），
    /// 个人项目的收益低于成本。本地一条命令就够了。
    ///
    /// 【P6 新增：Demo 打包档位】
    /// Demo 与"全量构建"是两件事，不能混用同一份场景表：
    ///   · Demo 只带 LayerSandbox（启动）+ FragmentSandbox，不含任何测试/沙盒场景；
    ///   · 场景表由菜单显式写入，而不是"当前 EditorBuildSettings 里启用着的场景"——
    ///     后者取决于上次谁手改过，出包那天最容易翻车（把 DialogueTest 打进玩家包，
    ///     玩家一启动就进测试场景，而打包的人自己完全看不出来）。
    /// </summary>
    public static class BuildScript
    {
        // ===== 输出 =====
        private const string FullOutputDir = "Builds/Windows";
        private const string DemoOutputDir = "Builds/Demo/Windows";
        private const string FullExeName = "TomorrowGods.exe";
        private const string DemoExeName = "TomorrowsGods_Demo.exe";

        /// <summary>Demo 场景表：第一个即启动场景。顺序 = Build Settings 顺序。</summary>
        private static readonly string[] DemoSceneNames =
        {
            "LayerSandbox",     // 启动场景：现实便利店 / 映界 / 猪圈
            "FragmentSandbox",  // 缩小穿越目的地（由代码 LoadScene 加载）
        };

        /// <summary>永不进 Demo 包的场景（测试与灰盒实验场）。</summary>
        private static readonly string[] ExcludedSceneNames =
        {
            "DialogueTest",
            "Sandbox",
        };

        // ============ 菜单：Demo 打包 ============

        [MenuItem("MRS/构建/Demo/① 配置 Demo 场景表（LayerSandbox 启动）")]
        public static void ConfigureDemoScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();

            // 白名单优先：先按序放进 Demo 场景
            foreach (var name in DemoSceneNames)
            {
                string path = FindScenePath(name);
                if (string.IsNullOrEmpty(path))
                {
                    Debug.LogError(
                        $"[构建] 找不到场景 {name}。请先跑一次对应的「创建灰盒场景」菜单。");
                    return;
                }

                scenes.Add(new EditorBuildSettingsScene(path, true));
            }

            // 其余场景保留在列表里但置为未启用：既不进包，也不丢失引用，
            // 开发时手动加回勾选即可（比删掉再重找省事）。
            foreach (var path in AllScenePaths())
            {
                if (scenes.Exists(s => s.path == path)) continue;
                scenes.Add(new EditorBuildSettingsScene(path, false));
            }

            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("[构建] Demo 场景表已写入（启用项按顺序）：\n" +
                      DescribeEnabledScenes() +
                      "\n未启用：" + string.Join("、", ExcludedSceneNames));
        }

        [MenuItem("MRS/构建/Demo/② 构建 Demo（先跑 EditMode 单测，全绿才出包 + 附试玩指南 ZIP） %#D")]
        public static void BuildDemoAfterTests()
        {
            Debug.Log("[构建] 开始：先跑全部 EditMode 单测，全绿才出包并附试玩指南 ZIP。");
            var api = new TestRunnerApi();
            api.RegisterCallbacks(new BuildAfterTestsCallback());
            api.Execute(new ExecutionSettings
            {
                filters = new[] { new Filter { testMode = TestMode.EditMode } }
            });
        }

        [MenuItem("MRS/构建/Demo/④ 仅构建 Demo（跳过单测，快速出包）")]
        public static void BuildDemo()
        {
            string path = $"{DemoOutputDir}/{DemoExeName}";
            if (BuildDemoInternal(path, false))
            {
                Debug.Log($"[构建] ✅ Demo 已出包：{Path.GetFullPath(path)}");
                EditorUtility.RevealInFinder(Path.GetDirectoryName(Path.GetFullPath(path)));
            }
        }

        [MenuItem("MRS/构建/Demo/③ 构建并运行 Demo")]
        public static void BuildAndRunDemo()
        {
            string path = $"{DemoOutputDir}/{DemoExeName}";
            if (!BuildDemoInternal(path, false)) return;

            Debug.Log($"[构建] 正在运行：{path}");
            Application.OpenURL($"file://{Path.GetFullPath(path)}");
        }

        [MenuItem("MRS/构建/Demo/检查打包前配置")]
        public static void CheckDemoConfig()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Demo 打包前自检 ===");
            sb.AppendLine($"产品名：{PlayerSettings.productName}");
            sb.AppendLine($"版本号：{PlayerSettings.bundleVersion}（Application.version 会显示它）");
            sb.AppendLine($"公司名：{PlayerSettings.companyName}");
            sb.AppendLine();

            var enabled = EnabledScenePaths();
            sb.AppendLine($"启用场景数：{enabled.Count}");
            for (int i = 0; i < enabled.Count; i++)
            {
                string mark = i == 0 ? "（启动场景）" : string.Empty;
                sb.AppendLine($"  {i}. {Path.GetFileNameWithoutExtension(enabled[i])}{mark}");
            }

            bool startupOk = enabled.Count > 0 &&
                string.Equals(Path.GetFileNameWithoutExtension(enabled[0]),
                    DemoSceneNames[0], StringComparison.Ordinal);
            sb.AppendLine(startupOk
                ? "✅ 启动场景正确。"
                : $"❌ 启动场景应为 {DemoSceneNames[0]}，请点「① 配置 Demo 场景表」。");

            foreach (var bad in ExcludedSceneNames)
            {
                bool leaked = enabled.Exists(p =>
                    string.Equals(Path.GetFileNameWithoutExtension(p), bad, StringComparison.Ordinal));
                sb.AppendLine(leaked
                    ? $"❌ 测试/沙盒场景 {bad} 被启用了，会进玩家包！"
                    : $"✅ {bad} 未启用。");
            }

            bool missing = false;
            foreach (var name in DemoSceneNames)
            {
                if (!enabled.Exists(p =>
                        string.Equals(Path.GetFileNameWithoutExtension(p), name, StringComparison.Ordinal)))
                {
                    sb.AppendLine($"❌ 缺少必需场景 {name}。");
                    missing = true;
                }
            }

            if (!missing) sb.AppendLine("✅ Demo 必需场景齐备。");

            sb.AppendLine();
            sb.AppendLine("提示：反馈问卷链接在场景物体 DemoEndScreen 上（feedbackUrl / contactEmail），" +
                          "改完记得重新跑「创建双层灰盒场景」。");

            Debug.Log(sb.ToString());
        }

        public static void BuildDemoCommandLine()
        {
            bool ok = BuildDemoInternal($"{DemoOutputDir}/{DemoExeName}", false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        // ============ 菜单：全量构建（保留旧行为） ============

        [MenuItem("MRS/构建/构建 Windows 版本 %#B")]
        public static void BuildWindows()
        {
            bool ok = Build(
                BuildTarget.StandaloneWindows64,
                $"{FullOutputDir}/{FullExeName}",
                false);
            Debug.Log(ok ? "[构建] ✅ 成功" : "[构建] ❌ 失败，详见日志");
        }

        [MenuItem("MRS/构建/构建并运行")]
        public static void BuildAndRun()
        {
            string path = $"{FullOutputDir}/{FullExeName}";
            if (Build(BuildTarget.StandaloneWindows64, path, false))
            {
                Debug.Log($"[构建] 正在运行：{path}");
                Application.OpenURL($"file://{Path.GetFullPath(path)}");
            }
        }

        public static void BuildWindowsCommandLine()
        {
            bool ok = Build(
                BuildTarget.StandaloneWindows64,
                $"{FullOutputDir}/{FullExeName}",
                false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        // ============ 内部实现 ============

        /// <summary>
        /// Demo 构建：先校正场景表，再出包。
        ///
        /// 【为什么这里要自动校正而不是只警告】
        /// 出包那天人是最累的。把"忘了点 ①"变成"自动做正确的事"，
        /// 省下的是一次"发给 20 个人之后才发现启动场景错了"的重发包。
        /// </summary>
        private static bool BuildDemoInternal(string outputPath, bool isDev)
        {
            ConfigureDemoScenes();

            var enabled = EnabledScenePaths();
            if (enabled.Count == 0)
            {
                Debug.LogError("[构建] 没有启用任何场景，Demo 无法出包。");
                return false;
            }

            bool ok = Build(BuildTarget.StandaloneWindows64, outputPath, isDev);
            if (ok) WriteBuildInfo(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
            return ok;
        }

        private static bool Build(BuildTarget target, string outputPath, bool isDev)
        {
            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenes(),
                locationPathName = outputPath,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4 |
                          (isDev ? BuildOptions.Development | BuildOptions.AllowDebugging : BuildOptions.None)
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

        /// <summary>
        /// 在包目录里写一份 BuildInfo.txt。
        ///
        /// 【为什么需要它】
        /// 反馈收集期一定会收到"我玩到某处卡住了"。第一句追问必然是"你玩的是哪一版"。
        /// 玩家不会记得，但包里有这个文件，让他截图发来即可——省掉一轮来回。
        /// </summary>
        private static void WriteBuildInfo(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                var sb = new StringBuilder();
                sb.AppendLine("《明日神明》Demo · 构建信息");
                sb.AppendLine("————————————————————");
                sb.AppendLine($"产品名   ：{PlayerSettings.productName}");
                sb.AppendLine($"版本号   ：{PlayerSettings.bundleVersion}");
                sb.AppendLine($"构建时间 ：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"Unity    ：{Application.unityVersion}");
                sb.AppendLine($"Git      ：{TryGetGitSha()}");
                sb.AppendLine();
                sb.AppendLine("场景表（按顺序）：");
                var enabled = EnabledScenePaths();
                for (int i = 0; i < enabled.Count; i++)
                    sb.AppendLine($"  {i}. {Path.GetFileNameWithoutExtension(enabled[i])}");

                File.WriteAllText(Path.Combine(dir, "BuildInfo.txt"), sb.ToString(), Encoding.UTF8);
                Debug.Log($"[构建] 已写入构建信息：{Path.Combine(dir, "BuildInfo.txt")}");
            }
            catch (Exception e)
            {
                // 写说明文件失败不该让整次出包判定为失败
                Debug.LogWarning($"[构建] 写入 BuildInfo.txt 失败（不影响包本身）：{e.Message}");
            }
        }

        private static string TryGetGitSha()
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD")
                {
                    WorkingDirectory = Application.dataPath,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };

                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return "unknown";
                    string output = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(3000);
                    return string.IsNullOrEmpty(output) ? "unknown" : output;
                }
            }
            catch
            {
                return "unknown";
            }
        }

        private static string[] GetEnabledScenes()
        {
            var scenes = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s.enabled) scenes.Add(s.path);
            }

            if (scenes.Count == 0)
                Debug.LogWarning("[构建] 没有启用任何场景，将使用当前打开的场景。");

            return scenes.ToArray();
        }

        private static List<string> EnabledScenePaths() => new List<string>(GetEnabledScenes());

        private static string DescribeEnabledScenes()
        {
            var sb = new StringBuilder();
            var enabled = EnabledScenePaths();
            for (int i = 0; i < enabled.Count; i++)
                sb.AppendLine($"  {i}. {enabled[i]}");
            return sb.ToString();
        }

        private static string FindScenePath(string sceneName)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Scene"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(Path.GetFileNameWithoutExtension(path), sceneName,
                        StringComparison.Ordinal))
                    return path;
            }

            return null;
        }

        private static List<string> AllScenePaths()
        {
            var list = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Scene"))
                list.Add(AssetDatabase.GUIDToAssetPath(guid));

            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // ============ 出包后：附试玩指南 + 打包 ZIP ============

        /// <summary>
        /// 单测全绿后的收尾：把试玩指南复制进包目录，再把整个包（含 .exe 与指南）压成 ZIP。
        ///
        /// 【为什么指南要随包走】
        /// Demo 发出去，玩家/同事大概率只解压一次就双击 .exe。指南若不进包，
        /// 它就会孤零零躺在仓库里，没人看。随包附上，等于把「怎么玩、怎么反馈」塞到玩家手边。
        ///
        /// 【ZIP 路径】放在 Builds/ 根（包目录的上级），避免「zip 里又套一个同名 zip」的尴尬。
        /// </summary>
        private static void PackageDemoWithGuide(string buildDir)
        {
            if (string.IsNullOrEmpty(buildDir) || !Directory.Exists(buildDir)) return;

            // 1) 复制试玩指南
            string guideSrc = Path.Combine(Application.dataPath, "..", "..", "Docs",
                "70-发行与运营", "02-Demo试玩指南.md");
            if (File.Exists(guideSrc))
            {
                string guideDst = Path.Combine(buildDir, "02-Demo试玩指南.md");
                File.Copy(guideSrc, guideDst, true);
                Debug.Log($"[构建] 已复制试玩指南 → {Path.GetFullPath(guideDst)}");
            }
            else
            {
                Debug.LogWarning($"[构建] 找不到试玩指南（{guideSrc}），跳过复制。");
            }

            // 2) 整个包目录压成 ZIP
            try
            {
                string zipPath = Path.Combine(buildDir, "..", "TomorrowsGods_Demo.zip");
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(buildDir, zipPath);
                Debug.Log($"[构建] 已生成 ZIP → {Path.GetFullPath(zipPath)}");
            }
            catch (Exception e)
            {
                // 压缩失败不该让整次出包判定为失败——包本身已经好了，只是没打成 zip。
                Debug.LogWarning($"[构建] 生成 ZIP 失败（不影响包本身）：{e.Message}");
            }
        }

        /// <summary>
        /// 单测跑完的回调：全绿才继续出包 + 附指南 ZIP；否则中止并告警。
        ///
        /// 【为什么用回调而不是同步等】
        /// TestRunnerApi 是异步的（单测在独立 AppDomain 中跑），没有「阻塞等到结束」的同步 API。
        /// 实现 Unity 测试框架的公开 <see cref="ICallbacks"/> 接口，在 RunFinished 里接棒是最标准做法。
        /// </summary>
        private class BuildAfterTestsCallback : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                int failed = result.FailCount;
                int inconclusive = result.InconclusiveCount;
                int skipped = result.SkipCount;

                if (failed == 0 && inconclusive == 0 && skipped == 0)
                {
                    Debug.Log($"[构建] 单测全绿（通过 {result.PassCount} 项）。继续出包……");
                    string path = $"{DemoOutputDir}/{DemoExeName}";
                    if (BuildDemoInternal(path, false))
                    {
                        PackageDemoWithGuide(Path.GetDirectoryName(Path.GetFullPath(path)));
                        Debug.Log($"[构建] ✅ Demo 已出包并附试玩指南 ZIP：{Path.GetFullPath(path)}");
                        EditorUtility.RevealInFinder(Path.GetDirectoryName(Path.GetFullPath(path)));
                    }
                }
                else
                {
                    Debug.LogError(
                        $"[构建] ❌ 单测未全绿：失败 {failed} / 未定论 {inconclusive} / 跳过 {skipped}，" +
                        "已中止出包。请先修复单测再打包。");
                }
            }
        }
    }
}
