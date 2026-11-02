using UnityEditor;
using UnityEngine;
using MRS.Core.Audio;

// 【命名空间必须是 MRS.EditorTools.Setup，不能写成 MRS.EditorTools.Editor.Setup】
// 后者会凭空造出一个叫 MRS.EditorTools.Editor 的子命名空间，
// 于是整个 MRS.EditorTools 命名空间里的 "Editor" 这个名字全部被它遮蔽 ——
// 任何 `: Editor` 的自定义检查器都会报 CS0118 "'Editor' is a namespace but is used like a type"。
// 这个坑在本工程踩过两次，改动命名空间前务必确认没有制造新的遮蔽层。
namespace MRS.EditorTools.Setup
{
    /// <summary>
    /// 音频系统的场景装配。
    ///
    /// 【纪律】AudioManager 是 DontDestroyOnLoad 常驻单例，必须<b>独占一个 GameObject</b>。
    /// 绝不把它挂进 Systems / Systems_Persistent 之类的共享容器 ——
    /// 常驻时整个容器连兄弟组件一起被拖进常驻场景，会重演"新场景实例被守卫销毁"的故疾。
    /// </summary>
    internal static class SetupAudio
    {
        private const string Root = "MRS/音频/";
        private const string AudioDir = "Assets/_Project/Audio";
        private const string DatabasePath = AudioDir + "/AudioDatabase.asset";

        private const string HostName = "Audio";

        [MenuItem(Root + "创建音频资产表 (AudioDatabase)", priority = 100)]
        public static void CreateDatabase()
        {
            var db = EnsureDatabase();
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = db;
            Debug.Log($"[Setup] 音频资产表：{DatabasePath}\n" +
                      "往里面填 id → 素材即可；代码只认 id。表里的 id 会优先于合成音。");
        }

        [MenuItem(Root + "在当前场景装配音频管理器", priority = 110)]
        public static void BuildCurrentScene()
        {
            var go = Build();
            if (go == null) return;

            EditorUtility.DisplayDialog(
                "音频管理器已就绪",
                $"已在当前场景创建「{HostName}」物体并挂载 AudioManager。\n\n" +
                "它现在就会响：\n" +
                "· 启动播放 bgm.surface（当前是程序合成的柔和垫底音）\n" +
                "· 按 T 切层 / 走进界域之门 → 听觉自动变闷（低通 900Hz）\n" +
                "· 共鸣对决开始 → 音乐退后、音效上前\n" +
                "· 切到别的窗口 → 音量压低到 35%，不是静音\n\n" +
                "想换成真素材：往 AudioDatabase 里填同样的 id 即可，代码不用改。\n" +
                "注意：本物体是常驻单例容器，勿往其上添加其它组件。",
                "知道了");
        }

        /// <summary>在<b>当前活动场景</b>装配音频管理器。幂等：已有则复用。</summary>
        internal static GameObject Build()
        {
            var db = EnsureDatabase();

            var existing = UnityEngine.Object.FindFirstObjectByType<AudioManager>();
            if (existing != null)
            {
                var so = new SerializedObject(existing);
                so.FindProperty("database").objectReferenceValue = db;
                so.ApplyModifiedPropertiesWithoutUndo();
                return existing.gameObject;
            }

            var go = new GameObject(HostName);
            var mgr = go.AddComponent<AudioManager>();

            var so2 = new SerializedObject(mgr);
            so2.FindProperty("database").objectReferenceValue = db;
            so2.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log($"[Setup] 音频管理器已装配（物体名 {HostName}，独占容器）。");
            return go;
        }

        private static AudioDatabase EnsureDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(DatabasePath);
            if (db != null) return db;

            if (!AssetDatabase.IsValidFolder(AudioDir))
                AssetDatabase.CreateFolder("Assets/_Project", "Audio");

            db = ScriptableObject.CreateInstance<AudioDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[Setup] 已创建音频资产表：{DatabasePath}");
            return db;
        }
    }
}
