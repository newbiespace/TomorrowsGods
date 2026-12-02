#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TGProbe
{
    /// <summary>
    /// DEV-10 最小 Play Mode 事件探针。仅存在于独立探针工程，不引用正式游戏任何程序集、资产或存档。
    /// 所有证据写入本探针工程自己的 Logs 目录；不读取、不扫描、不写入真实玩家存档。
    /// </summary>
    [InitializeOnLoad]
    public static class PlayModeEventProbe
    {
        // SessionState 键：跨越 Domain Reload 保持会话状态（正式门禁同款机制）。
        private const string K_MODE = "tp.mode";
        private const string K_CANCEL = "tp.cancel";
        private const string K_DUP = "tp.dup";
        private const string K_LOG = "tp.log";
        private const string K_ACTIVE = "tp.active";
        private const string K_A = "tp.a";
        private const string K_B = "tp.b";
        private const string K_RUNTIME = "tp.runtime";
        private const string K_START = "tp.start";
        private const string K_EXITREQ = "tp.exitreq";

        private const double MaxSeconds = 30d;
        private const double CancelObserveSeconds = 6d;
        private const double BaselinePlaySeconds = 3d;

        private static string LogPath
        {
            get
            {
                string dir = Directory.GetParent(Application.dataPath).FullName;
                return Path.Combine(dir, "Logs", SessionState.GetString(K_LOG, "probe.log"));
            }
        }

        static PlayModeEventProbe()
        {
            EditorApplication.playModeStateChanged -= OnStateA;
            EditorApplication.playModeStateChanged += OnStateA;
            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
        }

        private static void Log(string line)
        {
            try
            {
                string path = LogPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[TGProbe] log failed: " + e.Message);
            }
        }

        private static void BeginLog(string name)
        {
            SessionState.SetString(K_LOG, name);
            string path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Empty);
        }

        private static string IdentityBlock()
        {
            var proc = Process.GetCurrentProcess();
            string project = Directory.GetParent(Application.dataPath).FullName;
            string lib = Path.Combine(project, "Library");
            return "PROCESS=" + proc.ProcessName + " PID=" + proc.Id
                + Environment.NewLine + "COMMAND_LINE=" + string.Join(" ", Environment.GetCommandLineArgs())
                + Environment.NewLine + "UNITY=" + Application.unityVersion
                + Environment.NewLine + "COMPANY=" + Application.companyName
                + Environment.NewLine + "PRODUCT=" + Application.productName
                + Environment.NewLine + "DATA_PATH=" + Application.dataPath
                + Environment.NewLine + "PROJECT_PATH=" + project
                + Environment.NewLine + "LIBRARY_PATH=" + lib
                + Environment.NewLine + "PERSISTENT_DATA_PATH=" + Application.persistentDataPath
                + Environment.NewLine + "DOMAIN_RELOAD_ENABLED=" + DomainReloadEnabled
                + Environment.NewLine + "SCENE_RELOAD_ENABLED=" + SceneReloadEnabled
                + Environment.NewLine + "ENTER_PLAYMODE_OPTIONS_ENABLED=" + EditorSettings.enterPlayModeOptionsEnabled
                + Environment.NewLine + "ENTER_PLAYMODE_OPTIONS=" + (int)EditorSettings.enterPlayModeOptions;
        }

        private static bool DomainReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        private static bool SceneReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableSceneReload) == 0;

        private static bool BoundaryOk()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            string persistent = Application.persistentDataPath;
            string lib = Path.Combine(project, "Library");
            bool ok = true;
            Action<string, bool> check = (label, pass) =>
            {
                Log("BOUNDARY " + label + "=" + (pass ? "PASS" : "FAIL"));
                if (!pass) ok = false;
            };
            check("PROJECT_UNDER_PROBE_ROOT",
                project.Replace('\\', '/').StartsWith("<TEST_ROOT>/", StringComparison.OrdinalIgnoreCase));
            check("COMPANY_DIFFERENT_FROM_FORMAL",
                !string.Equals(Application.companyName, "newbiespace", StringComparison.OrdinalIgnoreCase));
            check("PRODUCT_DIFFERENT_FROM_FORMAL", Application.productName != "明日神明");
            check("PERSISTENT_NOT_FORMAL_IDENTITY",
                !persistent.Contains("newbiespace") && !persistent.Contains("明日神明"));
            check("PERSISTENT_UNDER_PROBE_IDENTITY",
                persistent.Contains("TGProbeIsolated") && persistent.Contains("DEV10EventProbe"));
            check("LIBRARY_UNDER_PROBE_PROJECT", lib.StartsWith(project, StringComparison.OrdinalIgnoreCase));
            check("NO_REPARSE_IN_PROJECT_CHAIN", !SavePathPolicyLike.HasReparse(project));
            check("NO_REPARSE_IN_PERSISTENT_CHAIN", !SavePathPolicyLike.HasReparse(persistent));
            return ok;
        }

        // ================= 显式 executeMethod 入口 =================

        public static void Run_IdentityBoundary()
        {
            BeginLog("identity.log");
            Log("=== IDENTITY / BOUNDARY (NO PLAYMODE) ===");
            Log(IdentityBlock());
            bool ok = BoundaryOk();
            Log("BOUNDARY_RESULT=" + (ok ? "PASS" : "FAIL"));
            EditorApplication.Exit(ok ? 0 : 3);
        }

        public static void Run_Baseline() { StartSession("baseline", false, false); }
        public static void Run_Cancel() { StartSession("cancel", true, false); }
        public static void Run_Duplicate() { StartSession("duplicate", false, true); }

        private static void StartSession(string mode, bool cancel, bool dup)
        {
            BeginLog("probe_" + mode + ".log");
            Log("=== IDENTITY / BOUNDARY ===");
            Log(IdentityBlock());
            if (!BoundaryOk())
            {
                Log("BOUNDARY_RESULT=FAIL ABORT_DYNAMIC_PROBE");
                EditorApplication.Exit(3);
                return;
            }
            Log("BOUNDARY_RESULT=PASS");

            SessionState.SetString(K_MODE, mode);
            SessionState.SetBool(K_CANCEL, cancel);
            SessionState.SetBool(K_DUP, dup);
            SessionState.SetBool(K_ACTIVE, true);
            SessionState.SetInt(K_A, 0);
            SessionState.SetInt(K_B, 0);
            SessionState.SetBool(K_RUNTIME, false);
            SessionState.SetBool(K_EXITREQ, false);
            SessionState.SetFloat(K_START, (float)EditorApplication.timeSinceStartup);

            if (dup)
            {
                // 不同注册方式：具名方法订阅两次，验证是否双调用。
                EditorApplication.playModeStateChanged -= OnStateB;
                EditorApplication.playModeStateChanged += OnStateB;
                EditorApplication.playModeStateChanged += OnStateB;
                Log("SUBSCRIPTION OnStateB registered twice (duplicate subscribe test)");
            }

            Log("REQUEST_ENTER_PLAYMODE before isPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
            EditorApplication.isPlaying = true;
            Log("REQUEST_ENTER_PLAYMODE issued isPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
        }

        private static void OnStateA(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int a = SessionState.GetInt(K_A, 0) + 1;
            SessionState.SetInt(K_A, a);
            Log("EVENT_A state=" + state + " A=" + a + " B=" + SessionState.GetInt(K_B, 0)
                + " ed.isPlaying=" + EditorApplication.isPlaying
                + " ed.willChange=" + EditorApplication.isPlayingOrWillChangePlaymode
                + " app.isPlaying=" + Application.isPlaying);
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                SessionState.SetBool(K_RUNTIME, true);
                Log("RUNTIME_ENTERED app.isPlaying=" + Application.isPlaying);
            }
            if (state == PlayModeStateChange.ExitingEditMode && SessionState.GetBool(K_CANCEL, false))
            {
                Log("CANCEL_REQUEST in ExitingEditMode: setting EditorApplication.isPlaying=false");
                EditorApplication.isPlaying = false;
                Log("CANCEL_REQUEST issued ed.isPlaying=" + EditorApplication.isPlaying
                    + " ed.willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
            }
        }

        private static void OnStateB(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int b = SessionState.GetInt(K_B, 0) + 1;
            SessionState.SetInt(K_B, b);
            Log("EVENT_B state=" + state + " B=" + b + " A=" + SessionState.GetInt(K_A, 0));
        }

        private static void OnUpdate()
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            float elapsed = (float)(EditorApplication.timeSinceStartup - SessionState.GetFloat(K_START, 0f));
            if (Application.isPlaying && !SessionState.GetBool(K_RUNTIME, false))
            {
                SessionState.SetBool(K_RUNTIME, true);
                Log("RUNTIME_ENTERED_VIA_UPDATE app.isPlaying=" + Application.isPlaying);
            }

            string mode = SessionState.GetString(K_MODE, "");
            bool runtime = SessionState.GetBool(K_RUNTIME, false);
            bool exitReq = SessionState.GetBool(K_EXITREQ, false);

            if (mode == "baseline" || mode == "duplicate")
            {
                if (runtime && !exitReq && elapsed >= BaselinePlaySeconds)
                {
                    Log("REQUEST_EXIT_PLAYMODE after observed runtime elapsed=" + elapsed.ToString("F2"));
                    SessionState.SetBool(K_EXITREQ, true);
                    EditorApplication.isPlaying = false;
                }
                if (runtime && exitReq && !EditorApplication.isPlaying && elapsed >= BaselinePlaySeconds + 1d)
                {
                    Finish("BASELINE_DONE");
                    return;
                }
            }
            else if (mode == "cancel")
            {
                if (elapsed >= CancelObserveSeconds)
                {
                    Finish(runtime ? "CANCEL_FAILED_ENTERED_RUNTIME" : "CANCEL_SUCCEEDED_NEVER_ENTERED_RUNTIME");
                    return;
                }
            }

            if (elapsed >= MaxSeconds)
            {
                Finish("TIMEOUT");
            }
        }

        private static void Finish(string verdict)
        {
            Log("=== SUMMARY ===");
            Log("VERDICT=" + verdict);
            Log("EVENT_A_COUNT=" + SessionState.GetInt(K_A, 0)
                + " EVENT_B_COUNT=" + SessionState.GetInt(K_B, 0));
            Log("EVER_ENTERED_RUNTIME=" + SessionState.GetBool(K_RUNTIME, false));
            Log("APP_ISPLAYING_AT_FINISH=" + Application.isPlaying);
            Log("ED_ISPLAYING_AT_FINISH=" + EditorApplication.isPlaying);
            SessionState.SetBool(K_ACTIVE, false);
            EditorApplication.Exit(0);
        }
    }

    /// <summary>探针内自带的重解析点检测，逻辑与正式 SavePathPolicy 一致，不引用正式程序集。</summary>
    internal static class SavePathPolicyLike
    {
        public static bool HasReparse(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                while (!string.IsNullOrEmpty(full))
                {
                    var info = new DirectoryInfo(full);
                    if (!info.Exists) return true;
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return true;
                    var parent = info.Parent;
                    if (parent == null) break;
                    if (string.Equals(parent.FullName, full, StringComparison.OrdinalIgnoreCase)) break;
                    full = parent.FullName;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}
#endif
