#if UNITY_EDITOR
using System;
using System.IO;
using MRS.EditorTools;
using MRS.Core.Save;
using UnityEditor;
using UnityEngine;

namespace Dev12Probe
{
    /// <summary>
    /// 精确事件顺序探针：先武装门禁（flag=false），再发起未授权 Play，用单一回调记录真实顺序。
    /// 同时验证重复订阅是否造成多次回调。仅写隔离副本 Logs。
    /// </summary>
    [InitializeOnLoad]
    public static class Dev12OrderProbe
    {
        private const string K_LOG = "d12o.log";
        private const string K_ACTIVE = "d12o.active";
        private const string K_START = "d12o.start";
        private const string K_A = "d12o.a";
        private const string K_B = "d12o.b";
        private const string K_RUNTIME = "d12o.runtime";
        private const string K_ENTERED = "d12o.entered";
        private const string K_SAVEINIT = "d12o.saveinit";
        private const string K_DUP = "d12o.dup";

        private static string LogPath
        {
            get
            {
                string project = Directory.GetParent(Application.dataPath).FullName;
                return Path.Combine(project, "Logs", SessionState.GetString(K_LOG, "dev12_order.log"));
            }
        }

        static Dev12OrderProbe()
        {
            EditorApplication.playModeStateChanged -= OnA;
            EditorApplication.playModeStateChanged += OnA;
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
            catch (Exception e) { UnityEngine.Debug.LogError("[Dev12OrderProbe] " + e.Message); }
        }

        private static void Begin(string name)
        {
            SessionState.SetString(K_LOG, name);
            string path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Empty);
        }

        public static void Run_Order()
        {
            Begin("dev12_order.log");
            Log("=== ORDER PROBE (armed gate, flag=false) ===");
            SessionState.SetBool(K_ACTIVE, true);
            SessionState.SetInt(K_A, 0);
            SessionState.SetInt(K_B, 0);
            SessionState.SetBool(K_RUNTIME, false);
            SessionState.SetBool(K_ENTERED, false);
            SessionState.SetBool(K_SAVEINIT, false);
            SessionState.SetBool(K_DUP, false);
            SessionState.SetFloat(K_START, (float)EditorApplication.timeSinceStartup);

            TGArt19SaveIsolationGate.RunGatedVerification();
            Log("GATE_ARMED_BY_PUBLIC_ENTRY");
            EditorApplication.isPlaying = true;
            Log("UNAUTHORIZED_PLAY_REQUESTED");
        }

        public static void Run_OrderDuplicate()
        {
            Begin("dev12_order_dup.log");
            Log("=== ORDER PROBE + DUPLICATE SUBSCRIBE ===");
            SessionState.SetBool(K_ACTIVE, true);
            SessionState.SetInt(K_A, 0);
            SessionState.SetInt(K_B, 0);
            SessionState.SetBool(K_RUNTIME, false);
            SessionState.SetBool(K_ENTERED, false);
            SessionState.SetBool(K_SAVEINIT, false);
            SessionState.SetBool(K_DUP, true);
            SessionState.SetFloat(K_START, (float)EditorApplication.timeSinceStartup);

            EditorApplication.playModeStateChanged -= OnB;
            EditorApplication.playModeStateChanged += OnB;
            EditorApplication.playModeStateChanged += OnB; // 故意重复订阅
            TGArt19SaveIsolationGate.RunGatedVerification();
            Log("GATE_ARMED + OnB registered twice");
            EditorApplication.isPlaying = true;
            Log("UNAUTHORIZED_PLAY_REQUESTED");
        }

        private static void OnA(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int a = SessionState.GetInt(K_A, 0) + 1;
            SessionState.SetInt(K_A, a);
            Log("A state=" + state + " a=" + a + " b=" + SessionState.GetInt(K_B, 0)
                + " edPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode
                + " appPlaying=" + Application.isPlaying
                + " root=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>"));
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                SessionState.SetBool(K_ENTERED, true);
                if (SaveSystem.Instance != null) SessionState.SetBool(K_SAVEINIT, true);
            }
        }

        private static void OnB(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int b = SessionState.GetInt(K_B, 0) + 1;
            SessionState.SetInt(K_B, b);
            Log("B state=" + state + " b=" + b);
        }

        private static void OnUpdate()
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            float elapsed = (float)(EditorApplication.timeSinceStartup - SessionState.GetFloat(K_START, 0f));
            if (Application.isPlaying)
            {
                SessionState.SetBool(K_RUNTIME, true);
                if (SaveSystem.Instance != null) SessionState.SetBool(K_SAVEINIT, true);
            }
            if (elapsed >= 8d)
            {
                Log("=== SUMMARY ===");
                Log("A_COUNT=" + SessionState.GetInt(K_A, 0) + " B_COUNT=" + SessionState.GetInt(K_B, 0));
                Log("ENTERED_PLAYMODE=" + SessionState.GetBool(K_ENTERED, false));
                Log("EVER_RUNTIME=" + SessionState.GetBool(K_RUNTIME, false));
                Log("SAVE_INITIALIZED=" + SessionState.GetBool(K_SAVEINIT, false));
                SessionState.SetBool(K_ACTIVE, false);
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
