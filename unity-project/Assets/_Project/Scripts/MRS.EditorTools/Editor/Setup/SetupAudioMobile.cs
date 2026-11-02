using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools.Editor.Setup
{
    /// <summary>
    /// 移动端音频格式预留：批量把工程内 AudioClip 在 Android / iOS 平台切到
    /// Vorbis（压缩、省内存）+ Compressed In Memory 加载。
    ///
    /// 【为什么是导入期处理】
    /// AudioManager.ResolveClip 在运行时只放"已导入的 clip"，格式由 AudioImporter 决定，运行时无法改。
    /// 所以"移动端更省内存的压缩格式"是导入期配置，这里提供一键批量设置 + 还原入口，
    /// 等于把"将来上手机"的音频改造钉成可重复执行的命令，而不是回头手动逐个改 importer。
    ///
    /// 菜单：MRS / 工程配置 / 音频-移动端转Vorbis（及还原项）。
    /// </summary>
    public static class SetupAudioMobile
    {
        private static readonly string[] MobilePlatforms = { "Android", "iOS" };

        [MenuItem("MRS/工程配置/音频-移动端转Vorbis")]
        public static void ApplyMobileVorbis()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip");
            int changed = 0;
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool dirty = false;
                foreach (var plat in MobilePlatforms)
                {
                    var ps = importer.GetOverrideSampleSettings(plat);
                    if (ps.loadType != AudioClipLoadType.CompressedInMemory
                        || ps.compressionFormat != AudioCompressionFormat.Vorbis)
                    {
                        // AudioImporterSampleSettings 在本版本用 loadType（非 format）；
                        // conversionMode 等额外项省略，保留压缩格式 + 内存加载两项核心即可。
                        importer.SetOverrideSampleSettings(plat, new AudioImporterSampleSettings
                        {
                            loadType = AudioClipLoadType.CompressedInMemory,
                            compressionFormat = AudioCompressionFormat.Vorbis,
                            quality = 0.7f,
                        });
                        dirty = true;
                    }
                }

                if (dirty) { importer.SaveAndReimport(); changed++; }
            }

            Debug.Log($"[Audio] 已将 {changed} 个 AudioClip 的移动端格式设为 Vorbis/CompressedInMemory。");
        }

        [MenuItem("MRS/工程配置/音频-还原移动端覆盖")]
        public static void ClearMobileOverrides()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip");
            int changed = 0;
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                foreach (var plat in MobilePlatforms)
                {
                    // 本版本无 ClearSampleOverride：用"重置为该平台默认设置"等效还原 Vorbis 覆盖。
                    importer.SetOverrideSampleSettings(plat, new AudioImporterSampleSettings());
                }

                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log($"[Audio] 已还原 {changed} 个 AudioClip 的移动端格式覆盖（重置为平台默认）。");
        }
    }
}
