using System.IO;
using MRS.Core.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-DEV-18：AudioDatabase 必须在 Player 构建中保留有效 m_Script 引用。
    /// 旧资产依赖 m_EditorClassIdentifier，Editor 可读但 Player 构建告警并产生
    /// serialization layout mismatch；这里同时校验反序列化结果与序列化引用本身。
    /// </summary>
    [TestFixture]
    public class AudioDatabaseScriptReferenceEditModeTests
    {
        private const string AssetPath = "Assets/_Project/Audio/AudioDatabase.asset";
        private const string ScriptPath = "Assets/_Project/Scripts/MRS.Core/Audio/AudioDatabase.cs";
        private const string ScriptGuid = "0439d11f7fe978b45b00b76ca28c8640";

        [Test]
        public void FormalAudioDatabase_HasResolvableScriptReference()
        {
            MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(ScriptPath);
            Assert.IsNotNull(script, "AudioDatabase.cs 必须可作为 MonoScript 加载");
            Assert.AreEqual(ScriptGuid, AssetDatabase.AssetPathToGUID(ScriptPath),
                "AudioDatabase.cs 的 GUID 不得变化");
            Assert.AreEqual(typeof(AudioDatabase), script.GetClass(),
                "AudioDatabase.cs 的主类型必须是 AudioDatabase，不能回退到同文件中的其他类");

            AudioDatabase database = AssetDatabase.LoadAssetAtPath<AudioDatabase>(AssetPath);
            Assert.IsNotNull(database, "AudioDatabase.asset 必须能反序列化为 AudioDatabase");

            string yaml = File.ReadAllText(Path.Combine(Application.dataPath,
                AssetPath.Substring("Assets/".Length)));
            StringAssert.Contains(
                "m_Script: {fileID: 11500000, guid: " + ScriptGuid + ", type: 3}", yaml,
                "AudioDatabase.asset 必须序列化显式脚本 GUID，不能只依赖 m_EditorClassIdentifier");
            StringAssert.DoesNotContain("m_Script: {fileID: 0}", yaml,
                "m_Script fileID=0 会在 Player 构建中丢失类型映射");
        }
    }
}
