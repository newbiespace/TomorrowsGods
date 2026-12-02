#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Dev12Probe
{
    /// <summary>
    /// 对照组：不请求 Play、不调用门禁，仅观察 batchmode 空闲期间是否出现 playModeStateChange 噪声。
    /// 用于判定 ExitingPlayMode/ExitingEditMode(willChange=False) 是否为 Unity 启动环境事件。
    /// </summary>
    [InitializeOnLoad]
    public static class Dev12IdleProbe
    {
        private const string K_LOG = "d12i.log";
        private const string K_ACTIVE = "d12i.active";
        private const string K_START = "d12i.start";
        private const string K_N = "d12i.n";

        private static string LogPath
        {
            get
            {
                string project = Directory.GetParent(Application.dataPath).FullName;
                return Path.Combine(project, "Logs", SessionState.GetString(K_LOG, "dev12_idle.log"));
            }
        }

        static Dev12IdleProbe()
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
            catch (Exception e) { UnityEngine.Debug.LogError("[Dev12IdleProbe] " + e.Message); }
        }

        public static void Run_Idle()
        {
            SessionState.SetString(K_LOG, "dev12_idle.log");
            string path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Empty);
            Log("=== IDLE OBSERVE (NO PLAY REQUEST, NO GATE CALL) ===");
            SessionState.SetBool(K_ACTIVE, true);
            SessionState.SetInt(K_N, 0);
            SessionState.SetFloat(K_START, (float)EditorApplication.timeSinceStartup);
        }

        private static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            int n = SessionState.GetInt(K_N, 0) + 1;
            SessionState.SetInt(K_N, n);
            Log("IDLE_EVENT state=" + state + " n=" + n
                + " edPlaying=" + EditorApplication.isPlaying
                + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode
                + " appPlaying=" + Application.isPlaying);
        }

        private static void OnUpdate()
        {
            if (!SessionState.GetBool(K_ACTIVE, false)) return;
            float elapsed = (float)(EditorApplication.timeSinceStartup - SessionState.GetFloat(K_START, 0f));
            if (elapsed >= 8d)
            {
                Log("IDLE_EVENT_COUNT=" + SessionState.GetInt(K_N, 0));
                Log("APP_ISPLAYING=" + Application.isPlaying);
                SessionState.SetBool(K_ACTIVE, false);
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
