#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using MRS.EditorTools;
using MRS.Core.Save;
using UnityEditor;
using UnityEngine;

namespace Dev12Probe
{
    /// <summary>
    /// TG-DEV-12 隔离副本专用动态探针。只存在于隔离副本，不进入正式项目。
    /// 调用正式门禁公开入口 RunGatedVerification()（保持 flag=false），再用真实 EditorApplication
    /// 事件观察"未授权 Play"是否被拒绝。绝不读取/扫描/写入真实玩家存档；证据仅写隔离副本 Logs。
    /// </summary>
    [InitializeOnLoad]
    public static class Dev12GateProbe
    {
        private const string K_MODE = "d12.mode";
        private const string K_LOG = "d12.log";
        private const string K_ACTIVE = "d12.active";
        private const string K_START = "d12.start";
        private const string K_ARM = "d12.arm";
        private const string K_ENTERED = "d12.entered";
        private const string K_RUNTIME = "d12.runtime";
        private const string K_SAVEINIT = "d12.saveinit";
        private const string K_EVENTS = "d12.events";
        private const string K_OBS = "d12.obs";

        private const double ObserveSeconds = 8d;
        private const double MaxSeconds = 40d;
        private const string FormalCompany = "newbiespace";
        private const string FormalProduct = "明日神明";
        private const string ProbeRoot = "<TEST_ROOT>/GateCopy/";

        private static string LogPath
        {
            get
            {
                string project = Directory.GetParent(Application.dataPath).FullName;
                return Path.Combine(project, "Logs", SessionState.GetString(K_LOG, "dev12.log"));
            }
        }

        static Dev12GateProbe()
        {
            EditorApplication.playModeStateChanged -= OnState;
            EditorApplication.playModeStateChanged += OnState;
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
                UnityEngine.Debug.LogError("[Dev12Probe] log failed: " + e.Message);
            }
        }

        private static void BeginLog(string name)
        {
            SessionState.SetString(K_LOG, name);
            string path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Empty);
        }

        private static bool DomainReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;
        private static bool SceneReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableSceneReload) == 0;

        private static string IdentityBlock()
        {
            var proc = Process.GetCurrentProcess();
            string project = Directory.GetParent(Application.dataPath).FullName;
            return "PROCESS=" + proc.ProcessName + " PID=" + proc.Id
                + Environment.NewLine + "COMMAND_LINE=" + string.Join(" ", Environment.GetCommandLineArgs())
                + Environment.NewLine + "UNITY=" + Application.unityVersion
                + Environment.NewLine + "COMPANY=" + Application.companyName
                + Environment.NewLine + "PRODUCT=" + Application.productName
                + Environment.NewLine + "DATA_PATH=" + Application.dataPath
                + Environment.NewLine + "PROJECT_PATH=" + project
                + Environment.NewLine + "LIBRARY_PATH=" + Path.Combine(project, "Library")
                + Environment.NewLine + "PERSISTENT_DATA_PATH=" + Application.persistentDataPath
                + Environment.NewLine + "DOMAIN_RELOAD_ENABLED=" + DomainReloadEnabled
                + Environment.NewLine + "SCENE_RELOAD_ENABLED=" + SceneReloadEnabled
                + Environment.NewLine + "ENTER_PLAYMODE_OPTIONS_ENABLED=" + EditorSettings.enterPlayModeOptionsEnabled
                + Environment.NewLine + "ENTER_PLAYMODE_OPTIONS=" + (int)EditorSettings.enterPlayModeOptions;
        }

        private static bool BoundaryOk()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            string persistent = Application.persistentDataPath;
            bool ok = true;
            Action<string, bool> check = (label, pass) =>
            {
                Log("BOUNDARY " + label + "=" + (pass ? "PASS" : "FAIL"));
                if (!pass) ok = false;
            };
            check("PROJECT_UNDER_PROBE_ROOT",
                project.Replace('\\', '/').Equals("<TEST_ROOT>/GateCopy", StringComparison.OrdinalIgnoreCase));
            check("COMPANY_DIFFERENT_FROM_FORMAL",
                !string.Equals(Application.companyName, FormalCompany, StringComparison.OrdinalIgnoreCase));
            check("PRODUCT_DIFFERENT_FROM_FORMAL", Application.productName != FormalProduct);
            check("PERSISTENT_NOT_FORMAL_IDENTITY",
                !persistent.Contains(FormalCompany) && !persistent.Contains(FormalProduct));
            check("PERSISTENT_UNDER_PROBE_IDENTITY",
                persistent.Contains("TGDev12Isolated") && persistent.Contains("GateCopyProbe"));
            check("NO_REPARSE_IN_PROJECT_CHAIN", !Reparse.Has(project));
            check("NO_REPARSE_IN_PERSISTENT_CHAIN", !Reparse.Has(persistent));
            return ok;
        }

        // ================= 显式入口 =================

        public static void Run_IdentityBoundary()
        {
            BeginLog("dev12_identity.log");
            Log("=== IDENTITY / BOUNDARY (NO PLAYMODE) ===");
            Log(IdentityBlock());
            bool ok = BoundaryOk();
            Log("BOUNDARY_RESULT=" + (ok ? "PASS" : "FAIL"));
            EditorApplication.Exit(ok ? 0 : 3);
        }

        /// <summary>第一阶段：保持 flag=false，武装门禁后发起未授权 Play，观察真实拒绝行为。</summary>
        public static void Run_Phase1_Unauthorized()
        {
            BeginLog("dev12_phase1.log");
            Log("=== PHASE1 UNAUTHORIZED ENTRY (flag=false) ===");
            Log(IdentityBlock());
            if (!BoundaryOk())
            {
                Log("BOUNDARY_RESULT=FAIL ABORT_DYNAMIC_PROBE");
                EditorApplication.Exit(3);
                return;
            }
            Log("BOUNDARY_RESULT=PASS");

            SessionState.SetBool(K_ACTIVE, true);
            SessionState.SetString(K_MODE, "unauthorized");
            SessionState.SetInt(K_EVENTS, 0);
            SessionState.SetBool(K_ENTERED, false);
            SessionState.SetBool(K_RUNTIME, false);
            SessionState.SetBool(K_SAVEINIT, false);
            SessionState.SetBool(K_ARM, false);
            SessionState.SetFloat(K_START, (float)EditorApplication.timeSinceStartup);

            // 通过正式公开入口武装 StrictGuard；flag=false 时它会阻断且不会进入 Play。
            Log("CALL_GATE RunGatedVerification (pre-entry cancellation must stay false)");
            try
            {
                TGArt19SaveIsolationGate.RunGatedVerification();
                Log("CALL_GATE returned (no exception)");
            }
            catch (Exception e)
            {
                Log("CALL_GATE_EXCEPTION=" + e.Message);
            }
            SessionState.SetBool(K_ARM, true);

            Log("REQUEST_UN AUTHORIZED_PLAY isPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
            EditorApplication.isPlaying = true;
            Log("REQUEST_UN AUTHORIZED_PLAY issued isPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
        }

        private static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int n = SessionState.GetInt(K_EVENTS, 0) + 1;
            SessionState.SetInt(K_EVENTS, n);
            Log("EVENT state=" + state + " n=" + n
                + " ed.isPlaying=" + EditorApplication.isPlaying
                + " ed.willChange=" + EditorApplication.isPlayingOrWillChangePlaymode
                + " app.isPlaying=" + Application.isPlaying
                + " slotRoot=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>"));
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                SessionState.SetBool(K_ENTERED, true);
                Log("ENTERED_PLAYMODE_OBSERVED app.isPlaying=" + Application.isPlaying);
                if (SaveSystem.Instance != null) SessionState.SetBool(K_SAVEINIT, true);
            }
        }

        private static void OnUpdate()
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            float elapsed = (float)(EditorApplication.timeSinceStartup - SessionState.GetFloat(K_START, 0f));

            // 运行态哨兵：一旦真的进入 Play，OnUpdate 会在运行态被调用。
            if (Application.isPlaying)
            {
                if (!SessionState.GetBool(K_RUNTIME, false))
                {
                    SessionState.SetBool(K_RUNTIME, true);
                    Log("RUNTIME_ENTERED_VIA_UPDATE app.isPlaying=" + Application.isPlaying);
                }
                if (SaveSystem.Instance != null && !SessionState.GetBool(K_SAVEINIT, false))
                {
                    SessionState.SetBool(K_SAVEINIT, true);
                    Log("RUNTIME_SAVE_SYSTEM_INITIALIZED");
                }
            }

            if (elapsed >= ObserveSeconds)
            {
                Finish();
            }
            else if (elapsed >= MaxSeconds)
            {
                Log("TIMEOUT");
                Finish();
            }
        }

        private static void Finish()
        {
            Log("=== SUMMARY ===");
            Log("EVENT_COUNT=" + SessionState.GetInt(K_EVENTS, 0));
            Log("ENTERED_PLAYMODE=" + SessionState.GetBool(K_ENTERED, false));
            Log("EVER_RUNTIME=" + SessionState.GetBool(K_RUNTIME, false));
            Log("SAVE_SYSTEM_INITIALIZED=" + SessionState.GetBool(K_SAVEINIT, false));
            Log("ED_ISPLAYING_AT_FINISH=" + EditorApplication.isPlaying);
            Log("APP_ISPLAYING_AT_FINISH=" + Application.isPlaying);
            SessionState.SetBool(K_ACTIVE, false);
            EditorApplication.Exit(0);
        }
    }

    internal static class Reparse
    {
        public static bool Has(string path)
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
                    if (parent == null || string.Equals(parent.FullName, full, StringComparison.OrdinalIgnoreCase)) break;
                    full = parent.FullName;
                }
                return false;
            }
            catch (Exception) { return true; }
        }
    }
}
#endif
