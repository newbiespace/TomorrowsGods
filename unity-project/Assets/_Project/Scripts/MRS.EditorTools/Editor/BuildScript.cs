using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// Demo 场景集合校验结果。所有字段均来自调用方实际传入的场景集合，
    /// 不含任何预设文本；用于构建硬门禁与隔离测试共用同一份判定逻辑。
    /// </summary>
    public sealed class SceneSetValidation
    {
        public bool Passed;
        public readonly List<string> Errors = new List<string>();
        public string Report;
    }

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
    ///   · Demo 只带 MainMenu（启动）+ PrologueScene + LayerSandbox + FragmentSandbox，不含任何测试/沙盒场景；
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
            "MainMenu",         // TG-DEV-09 正式启动场景：最小主菜单
            "PrologueScene",    // 正式序章 ch0（新游戏入口）
            "LayerSandbox",     // 第一章正式场景（继续游戏 / 序章出口）
            "FragmentSandbox",  // 缩小穿越目的地（由代码 LoadScene 加载）
        };

        /// <summary>供构建门禁测试读取的唯一场景表，避免测试再复制一份常量导致漂移。</summary>
        public static string[] DemoSceneNamesForTests => (string[])DemoSceneNames.Clone();

        /// <summary>永不进 Demo 包的场景（测试与灰盒实验场）。</summary>
        private static readonly string[] ExcludedSceneNames =
        {
            "DialogueTest",
            "Sandbox",
        };

        // ============ 菜单：Demo 打包 ============

        [MenuItem("MRS/构建/Demo/① 配置 Demo 场景表（MainMenu 启动）")]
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

            // 日志真实性：此前用预设的 ExcludedSceneNames 冒充"未启用"，会把白名单之外的
            // 场景（如 PrologueScene）漏报。改为从实际写入结果中派生 enabled/disabled。
            var enabledNow = scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            var disabledNow = scenes.Where(s => !s.enabled).Select(s => s.path).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("[构建] Demo 场景表已写入。");
            sb.AppendLine($"  实际 enabled（{enabledNow.Count}，按顺序）：");
            for (int i = 0; i < enabledNow.Count; i++)
                sb.AppendLine($"    {i}. {enabledNow[i]}");
            sb.AppendLine($"  实际 disabled（{disabledNow.Count}）：{string.Join("、", disabledNow.Select(NameOfScene))}");
            Debug.Log(sb.ToString());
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

            // 与构建门禁共用同一份校验逻辑，避免"自检说 OK 但构建被拦"的两套判定漂移。
            var enabled = EnabledScenePaths();
            var validation = ValidateSceneSet(
                DemoSceneNames,
                ExcludedSceneNames,
                enabled,
                path => File.Exists(path) || AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null,
                AllScenePaths());
            sb.AppendLine(validation.Report);
            if (!validation.Passed)
                foreach (var err in validation.Errors)
                    sb.AppendLine("  ❌ " + err);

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
                false,
                GetEnabledScenes());
            Debug.Log(ok ? "[构建] ✅ 成功" : "[构建] ❌ 失败，详见日志");
        }

        [MenuItem("MRS/构建/构建并运行")]
        public static void BuildAndRun()
        {
            string path = $"{FullOutputDir}/{FullExeName}";
            if (Build(BuildTarget.StandaloneWindows64, path, false, GetEnabledScenes()))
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
                false,
                GetEnabledScenes());
            EditorApplication.Exit(ok ? 0 : 1);
        }

        // ============ 内部实现 ============

        /// <summary>
        /// Demo 构建硬门禁：校验"实际将提交给 BuildPipeline 的场景集合"，失败即阻断。
        ///
        /// 【为什么不再隐式调用 ConfigureDemoScenes】
        /// 旧实现在出包前无条件重写 EditorBuildSettings，把"忘了点 ① 配置"造成的
        /// 多余/缺失/错序场景静默抹平 —— 原始配置异常被自动校正掩盖，门禁形同虚设。
        /// 现在构建入口只读当前配置、严格校验、失败即停；场景表由用户通过菜单 ① 显式配置。
        /// 这样 A（当前 EditorBuildSettings 诊断）与 B（实际打包集合）是同一份数据，
        /// 校验通过的集合与真正交给 BuildPipeline 的集合逐项一致。
        /// </summary>
        private static bool BuildDemoInternal(string outputPath, bool isDev)
        {
            string[] actualScenes = GetEnabledScenes();
            var allKnown = AllScenePaths();

            SceneSetValidation validation;
            bool built = RunDemoBuildGate(
                DemoSceneNames,
                ExcludedSceneNames,
                actualScenes,
                path => File.Exists(path) || AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null,
                scenes => Build(BuildTarget.StandaloneWindows64, outputPath, isDev, scenes),
                allKnown,
                out validation);

            if (!built || validation == null || !validation.Passed) return false;

            WriteBuildInfo(Path.GetDirectoryName(Path.GetFullPath(outputPath)), actualScenes);
            return true;
        }

        /// <summary>
        /// 可注入的构建门禁：先校验场景集合，通过后才调用 buildExecutor。
        /// 纯逻辑入口，供隔离测试直接调用（注入假的 executor，不触发真实发行构建）。
        /// </summary>
        /// <param name="expectedNames">预期场景名（有序，首项为启动场景）。</param>
        /// <param name="excludedNames">禁止启用的场景名。</param>
        /// <param name="actualEnabledPaths">实际 enabled 场景路径（有序）。</param>
        /// <param name="scenePathExists">路径有效性判定（可注入）。</param>
        /// <param name="buildExecutor">构建执行器；仅在校验通过时调用（可注入）。</param>
        /// <param name="allKnownPaths">全部已知场景路径，仅用于报告 disabled 项；可为 null。</param>
        /// <param name="validation">校验结果（含完整报告）。</param>
        /// <returns>校验通过且 executor 返回 true 时为 true；校验失败时返回 false 且不调用 executor。</returns>
        public static bool RunDemoBuildGate(
            IList<string> expectedNames,
            IList<string> excludedNames,
            IList<string> actualEnabledPaths,
            Func<string, bool> scenePathExists,
            Func<string[], bool> buildExecutor,
            IList<string> allKnownPaths,
            out SceneSetValidation validation)
        {
            validation = ValidateSceneSet(expectedNames, excludedNames, actualEnabledPaths,
                scenePathExists, allKnownPaths);

            Debug.Log(validation.Report);

            if (!validation.Passed)
            {
                Debug.LogError(
                    "[构建] ❌ Demo 场景配置硬门禁未通过，已阻断构建（未调用 BuildPipeline）。\n" +
                    "原因：\n  - " + string.Join("\n  - ", validation.Errors) +
                    "\n请先通过菜单「MRS/构建/Demo/① 配置 Demo 场景表」修正配置，再重新构建。");
                return false;
            }

            if (buildExecutor == null)
            {
                Debug.LogError("[构建] ❌ 构建执行器为空，已阻断构建。");
                return false;
            }

            return buildExecutor(actualEnabledPaths.ToArray());
        }

        /// <summary>
        /// 纯场景集合校验：所有输入显式传入，不读取 EditorBuildSettings / AssetDatabase 等全局状态。
        /// 校验精确 enabled 集合、数量、顺序、启动项、重复路径、无效资源、缺失/多余场景与排除项泄漏。
        /// </summary>
        public static SceneSetValidation ValidateSceneSet(
            IList<string> expectedNames,
            IList<string> excludedNames,
            IList<string> actualEnabledPaths,
            Func<string, bool> scenePathExists,
            IList<string> allKnownPaths = null)
        {
            var result = new SceneSetValidation();
            var errors = result.Errors;

            if (expectedNames == null) expectedNames = new string[0];
            if (excludedNames == null) excludedNames = new string[0];
            var actual = actualEnabledPaths ?? new List<string>();

            var expectedSet = new HashSet<string>(expectedNames, StringComparer.OrdinalIgnoreCase);

            // 场景名序列（去掉路径与扩展名）
            var actualNames = actual.Select(NameOfScene).ToList();
            var actualNameSet = new HashSet<string>(actualNames, StringComparer.OrdinalIgnoreCase);

            // 1) 路径有效性
            for (int i = 0; i < actual.Count; i++)
            {
                bool ok = scenePathExists != null && scenePathExists(actual[i]);
                if (!ok)
                    errors.Add($"无效场景资源（第 {i} 项）：{actual[i]}");
            }

            // 2) 重复路径（大小写不敏感）
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in actual)
                if (!seen.Add(p))
                    errors.Add($"重复场景路径：{p}");

            // 3) 缺失必需场景
            var missing = expectedNames.Where(n => !actualNameSet.Contains(n)).ToList();
            foreach (var n in missing)
                errors.Add($"缺少必需场景：{n}");

            // 4) 多余 enabled 场景
            var unexpected = actualNames.Where(n => !expectedSet.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var n in unexpected)
                errors.Add($"多余的 enabled 场景：{n}");

            // 5) 数量精确一致
            if (actual.Count != expectedNames.Count)
                errors.Add($"enabled 场景数量不匹配：实际 {actual.Count}，预期 {expectedNames.Count}");

            // 6) 顺序一致（逐项比较）
            bool orderOk = actualNames.Count == expectedNames.Count;
            if (orderOk)
                for (int i = 0; i < expectedNames.Count; i++)
                    if (!string.Equals(actualNames[i], expectedNames[i], StringComparison.OrdinalIgnoreCase))
                    { orderOk = false; break; }
            if (!orderOk)
                errors.Add($"场景顺序不匹配：实际 [{string.Join(", ", actualNames)}]，预期 [{string.Join(", ", expectedNames)}]");

            // 7) 启动场景为首项
            bool startupOk = actualNames.Count > 0 && expectedNames.Count > 0 &&
                string.Equals(actualNames[0], expectedNames[0], StringComparison.OrdinalIgnoreCase);
            if (!startupOk)
                errors.Add($"启动场景错误：应为 {(expectedNames.Count > 0 ? expectedNames[0] : "<无>")}，实际为 {(actualNames.Count > 0 ? actualNames[0] : "<无>")}");

            // 8) 排除项泄漏（DialogueTest / Sandbox 等；PrologueScene 已是正式入口，由白名单覆盖）
            foreach (var bad in excludedNames)
                if (actualNameSet.Contains(bad))
                    errors.Add($"排除场景被错误启用：{bad}");

            result.Passed = errors.Count == 0;

            // 日志真实性：区分预期 / 实际 enabled / 实际 disabled / 各类差异 / 最终状态
            var sb = new StringBuilder();
            sb.AppendLine("=== Demo 场景集合校验（构建硬门禁）===");
            sb.AppendLine($"预期场景（按顺序，首项启动）：{string.Join(" → ", expectedNames)}");
            sb.AppendLine($"实际 enabled（{actual.Count}）：{string.Join(" → ", actualNames)}");
            if (allKnownPaths != null)
            {
                var enabledPathSet = new HashSet<string>(actual, StringComparer.OrdinalIgnoreCase);
                var disabled = allKnownPaths.Where(p => !enabledPathSet.Contains(p)).Select(NameOfScene).ToList();
                sb.AppendLine($"实际 disabled（{disabled.Count}）：{string.Join("、", disabled)}");
            }
            sb.AppendLine($"缺失场景：{(missing.Count > 0 ? string.Join("、", missing) : "无")}");
            sb.AppendLine($"多余场景：{(unexpected.Count > 0 ? string.Join("、", unexpected) : "无")}");
            sb.AppendLine($"顺序匹配：{(orderOk ? "是" : "否")}；启动场景正确：{(startupOk ? "是" : "否")}");
            sb.AppendLine($"最终检查结果：{(result.Passed ? "PASS" : "FAIL — 构建已阻断")}");
            result.Report = sb.ToString();

            return result;
        }

        private static string NameOfScene(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return Path.GetFileNameWithoutExtension(path);
        }

        /// <summary>
        /// 构建前目标路径门禁（AGENTS.md §9）：输出路径必须落在授权工程根（unity-project）内，
        /// 拒绝 `..` 段、同前缀逃逸与重解析点（junction/symlink）逃逸；无法确认一律拒绝。
        /// 纯静态、无副作用，失败时不创建任何目录、不调用 BuildPipeline。
        /// </summary>
        public static bool TryValidateBuildOutputPath(string outputPath, string projectRoot, out string resolved, out string reason)
        {
            resolved = null;
            reason = null;
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                reason = "输出路径为空";
                return false;
            }
            if (string.IsNullOrWhiteSpace(projectRoot))
            {
                reason = "工程根为空";
                return false;
            }
            foreach (string seg in outputPath.Split('/', '\\'))
            {
                if (seg == "..")
                {
                    reason = "输出路径包含 .. 段";
                    return false;
                }
            }
            try
            {
                string rootFull = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string full = Path.IsPathRooted(outputPath)
                    ? Path.GetFullPath(outputPath)
                    : Path.GetFullPath(Path.Combine(rootFull, outputPath));
                string prefix = rootFull + Path.DirectorySeparatorChar;
                if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    reason = "输出路径不在授权工程根内：" + full;
                    return false;
                }

                // 逐级检查已存在的父级（含目标本身）是否含重解析点，存在即 fail-closed。
                string cursor = full;
                while (!string.IsNullOrEmpty(cursor) &&
                       cursor.Length > rootFull.Length &&
                       cursor.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(cursor) || Directory.Exists(cursor))
                    {
                        FileAttributes attr = File.GetAttributes(cursor);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                        {
                            reason = "输出路径或其父级存在重解析点：" + cursor;
                            return false;
                        }
                    }
                    cursor = Path.GetDirectoryName(cursor);
                }

                resolved = full;
                return true;
            }
            catch (Exception e)
            {
                reason = "输出路径无法解析：" + e.Message;
                return false;
            }
        }

        private static bool Build(BuildTarget target, string outputPath, bool isDev, string[] scenes)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string resolvedOutput;
            string outputReason;
            if (!TryValidateBuildOutputPath(outputPath, projectRoot, out resolvedOutput, out outputReason))
            {
                Debug.LogError("[构建] ❌ 输出路径写入边界门禁未通过，已阻断构建（未调用 BuildPipeline）："
                    + outputReason + "；输出=" + outputPath);
                return false;
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes ?? GetEnabledScenes(),
                locationPathName = resolvedOutput,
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
        private static void WriteBuildInfo(string dir, string[] builtScenes)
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
                sb.AppendLine("场景表（实际提交给 BuildPipeline 的集合，按顺序）：");
                var scenes = builtScenes ?? GetEnabledScenes();
                for (int i = 0; i < scenes.Length; i++)
                    sb.AppendLine($"  {i}. {NameOfScene(scenes[i])}");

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
