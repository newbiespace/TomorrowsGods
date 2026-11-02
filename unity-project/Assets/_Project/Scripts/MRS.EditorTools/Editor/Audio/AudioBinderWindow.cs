using System.IO;
using MRS.Core.Audio;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.Audio
{
    /// <summary>
    /// 音频一键绑定面板（美术与音频资产快速替换管线 · 其二）。
    ///
    /// 【它解决什么】
    /// 现在音效/BGM 是合成音兜底，真实素材到位后需要填进 <see cref="AudioDatabase"/>。
    /// 以往要翻 AudioManager 代码、手动在资产里加条目、对 id。本窗口把这件事收敛成：
    /// 拖一个 clip、填一个 id、选总线 → 添加；或选个文件夹 → 批量灌入。
    ///
    /// 【id 即契约】代码只认 id（如 "ui.move"、"bgm.surface"），本窗口只改这张表，
    /// 代码一行都不用动。改完即生效（自动 SaveAssets）。
    /// </summary>
    public class AudioBinderWindow : EditorWindow
    {
        private AudioDatabase _db;
        private SerializedObject _so;
        private AudioBusId _newBus = AudioBusId.SFX;
        private AudioClip _newClip;
        private string _newId = "";
        private Vector2 _scroll;

        [MenuItem("MRS/音频/音频绑定面板 %#b")]
        public static void Open()
        {
            var w = GetWindow<AudioBinderWindow>("音频绑定面板");
            w.minSize = new Vector2(440, 560);
        }

        private void OnEnable()
        {
            var guids = AssetDatabase.FindAssets("t:AudioDatabase");
            if (guids.Length > 0)
                _db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (_db != null) _so = new SerializedObject(_db);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "把 .wav / .mp3 绑定到 AudioDatabase，按 id 引用，代码一行不用改。",
                MessageType.Info);

            EditorGUI.BeginChangeCheck();
            var newDb = (AudioDatabase)EditorGUILayout.ObjectField(
                "AudioDatabase", _db, typeof(AudioDatabase), false);
            if (EditorGUI.EndChangeCheck() && newDb != _db)
            {
                _db = newDb;
                _so = _db != null ? new SerializedObject(_db) : null;
            }

            if (_db == null || _so == null)
            {
                EditorGUILayout.HelpBox(
                    "未找到 AudioDatabase，请先创建（菜单 MRS/音频/音频资产表）。",
                    MessageType.Warning);
                return;
            }

            _so.Update();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.PropertyField(_so.FindProperty("bgm"), true);
            EditorGUILayout.PropertyField(_so.FindProperty("sfx"), true);
            EditorGUILayout.EndScrollView();

            if (_so.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(_db);
                AssetDatabase.SaveAssets();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("快速添加（单条）", EditorStyles.boldLabel);
            _newClip = (AudioClip)EditorGUILayout.ObjectField(
                "音频文件", _newClip, typeof(AudioClip), false);
            _newId = EditorGUILayout.TextField("ID", _newId);
            _newBus = (AudioBusId)EditorGUILayout.EnumPopup("总线", _newBus);

            using (new EditorGUI.DisabledScope(_newClip == null || string.IsNullOrWhiteSpace(_newId)))
            {
                if (GUILayout.Button("添加到资产表"))
                {
                    AddCue(_newBus, _newId.Trim(), _newClip);
                    _newClip = null;
                    _newId = "";
                }
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("批量导入文件夹（文件名 = ID）"))
                BatchImport();

            EditorGUILayout.HelpBox(
                "批量导入：扫描文件夹下所有音频，ID = 文件名（去后缀）；文件名含 _bgm / _music 归入 BGM，否则 SFX。",
                MessageType.None);
        }

        private void AddCue(AudioBusId bus, string id, AudioClip clip)
        {
            _so.Update();
            bool isMusic = bus == AudioBusId.Music;
            var listProp = _so.FindProperty(isMusic ? "bgm" : "sfx");

            // 去重：同 id 覆盖，避免重复条目
            bool replaced = false;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                var e = listProp.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("id").stringValue == id)
                {
                    e.FindPropertyRelative("clip").objectReferenceValue = clip;
                    replaced = true;
                    break;
                }
            }

            if (!replaced)
            {
                listProp.InsertArrayElementAtIndex(listProp.arraySize);
                var e = listProp.GetArrayElementAtIndex(listProp.arraySize - 1);
                e.FindPropertyRelative("id").stringValue = id;
                e.FindPropertyRelative("clip").objectReferenceValue = clip;
                e.FindPropertyRelative("volume").floatValue = 1f;
                e.FindPropertyRelative("fadeOverride").floatValue = 0f;
            }

            _so.ApplyModifiedProperties();
            EditorUtility.SetDirty(_db);
            AssetDatabase.SaveAssets();
            Debug.Log(
                $"[音频绑定] 已{(replaced ? "更新" : "新增")} {(isMusic ? "BGM" : "SFX")} 条目：{id}");
        }

        private void BatchImport()
        {
            string folder = EditorUtility.OpenFolderPanel(
                "选择音频文件夹", Application.dataPath, "");
            if (string.IsNullOrEmpty(folder)) return;

            string rel = ToAssetRelative(folder);
            if (string.IsNullOrEmpty(rel))
            {
                Debug.LogError("[音频绑定] 文件夹必须在 Assets 目录下。");
                return;
            }

            int added = 0, skipped = 0;
            foreach (var file in Directory.GetFiles(rel, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".wav" && ext != ".mp3" && ext != ".ogg" &&
                    ext != ".aiff" && ext != ".flac") continue;

                string fileName = Path.GetFileName(file);
                AssetDatabase.ImportAsset(rel + "/" + fileName, ImportAssetOptions.Default);

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(rel + "/" + fileName);
                if (clip == null) { skipped++; continue; }

                string name = Path.GetFileNameWithoutExtension(file);
                bool isBgm = name.ToLowerInvariant().Contains("_bgm") ||
                             name.ToLowerInvariant().Contains("_music");
                AddCue(isBgm ? AudioBusId.Music : AudioBusId.SFX, name, clip);
                added++;
            }

            Debug.Log(
                $"[音频绑定] 批量导入完成：新增/更新 {added} 条，跳过 {skipped} 个无法加载的文件。");
        }

        private static string ToAssetRelative(string absoluteFolder)
        {
            string dataPath = Path.GetFullPath(Application.dataPath).TrimEnd('\\', '/');
            string abs = Path.GetFullPath(absoluteFolder).TrimEnd('\\', '/');
            if (!abs.StartsWith(dataPath, System.StringComparison.OrdinalIgnoreCase)) return null;

            string rel = abs.Substring(dataPath.Length).TrimStart('\\', '/');
            return "Assets/" + rel.Replace('\\', '/');
        }
    }
}
