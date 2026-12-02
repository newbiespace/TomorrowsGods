using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using MRS.Core.Save;
using MRS.Core.UI;

namespace MRS.Core.Dev
{
    /// <summary>
    /// TG-DEV-13 隔离 Player 冒烟探针。只读观察，不写存档、不注入输入、不切场景。
    /// 日志写到测试目录 <TEST_ROOT>\Logs，不写入 persistentDataPath。
    /// </summary>
    public sealed class TGDev13RuntimeProbe : MonoBehaviour
    {
        private const string LogPath = @"<TEST_ROOT>\Logs\probe.log";
        private static readonly List<string> Errors = new List<string>();
        private static bool _handlerInstalled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InstallEarlyLogHandler()
        {
            if (_handlerInstalled) return;
            Application.logMessageReceived += OnLogMessage;
            _handlerInstalled = true;
            Write("PROBE_SUBSYSTEM_REGISTRATION");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<TGDev13RuntimeProbe>() != null) return;
            var go = new GameObject("TGDev13RuntimeProbe");
            go.AddComponent<TGDev13RuntimeProbe>();
        }

        private void Start()
        {
            StartCoroutine(ObserveAndQuit());
        }

        private IEnumerator ObserveAndQuit()
        {
            Write("PROBE_BOOT");
            Write("IDENTITY company=" + Application.companyName
                + " product=" + Application.productName
                + " version=" + Application.version
                + " isEditor=" + Application.isEditor);
            Write("PATH persistent=" + Application.persistentDataPath);
            Write("PATH data=" + Application.dataPath);

            Scene active = SceneManager.GetActiveScene();
            Write("SCENE name=" + active.name + " path=" + active.path + " buildIndex=" + active.buildIndex);

            yield return new WaitForSecondsRealtime(4f);

            try
            {
                UIDocument[] docs = Resources.FindObjectsOfTypeAll<UIDocument>();
                int rootChildren = docs.Sum(doc => doc.rootVisualElement != null ? doc.rootVisualElement.childCount : 0);
                int buttonCount = docs.Sum(doc => doc.rootVisualElement != null
                    ? doc.rootVisualElement.Query<Button>().ToList().Count
                    : 0);
                VisualElement overlay = docs
                    .Select(doc => doc.rootVisualElement)
                    .Where(root => root != null)
                    .SelectMany(root => root.Children())
                    .FirstOrDefault(child => child.name == "main-menu-overlay");

                MainMenuUI menu = FindFirstObjectByType<MainMenuUI>();
                Write("UITK docs=" + docs.Length + " rootChildren=" + rootChildren + " buttons=" + buttonCount);
                Write("MENU found=" + (menu != null)
                    + " overlay=" + (overlay != null)
                    + " visible=" + (menu != null && menu.IsMenuVisible)
                    + " hint=" + (menu != null ? menu.LastMessage : "<null>"));

                SaveSystem save = SaveSystem.Instance;
                Write("SAVE instance=" + (save != null)
                    + " manual0=" + (save != null && save.HasSave(0))
                    + " auto=" + (save != null && save.HasSave(save.AutoSlotIndex)));
                Write("SAVE_DIR exists=" + Directory.Exists(Application.persistentDataPath));
                if (Directory.Exists(Application.persistentDataPath))
                {
                    string[] files = Directory.GetFiles(Application.persistentDataPath)
                        .Select(Path.GetFileName)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    Write("SAVE_DIR files=" + string.Join("|", files));
                }

                Write("ERRORS count=" + Errors.Count);
                foreach (string error in Errors.Take(20)) Write("ERROR " + error);
            }
            catch (Exception ex)
            {
                Write("PROBE_OBSERVE_EXCEPTION " + ex.GetType().FullName + ": " + ex.Message);
            }

            Write("PROBE_QUIT_REQUESTED");
            Application.Quit();
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Errors.Add(type + ": " + condition);
        }

        private static void Write(string line)
        {
            try
            {
                string dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(LogPath,
                    DateTimeOffset.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            }
            catch (Exception)
            {
                // 探针日志失败不得影响被测 Player。
            }
        }
    }
}
