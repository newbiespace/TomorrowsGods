using System;
using System.IO;
using System.Text;
using MRS.Data;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-DEV-18 isolated-only Editor audit. Reads formal assets through AssetDatabase.
    /// It never enters Play Mode and never writes to production assets.
    /// </summary>
    public static class TGDev18EditorAudit
    {
        private const string ResultPath = @"<TEST_ROOT>/Results/editor_asset_audit.json";

        private static readonly string[] NpcGuids =
        {
            "5e389f3de087ef148be42b870ccded1e",
            "01afeb87a8936594989d3117db313e7a",
            "50ab87e066e56a24991632b6073d5f9d",
            "b63c58842b26cd547961024edb3d8ad9",
            "0990a6582a84a404eb73822696fa4ef9"
        };

        public static void Audit()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n  \"schema\": \"tg18.editor.audit.v1\",\n");
            sb.Append("  \"unityVersion\": \"").Append(Application.unityVersion).Append("\",\n");
            sb.Append("  \"projectPath\": \"").Append(Path.GetDirectoryName(Application.dataPath).Replace("\\", "/")).Append("\",\n");
            sb.Append("  \"records\": [");

            int loaded = 0;
            for (int i = 0; i < NpcGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(NpcGuids[i]);
                NpcRecord record = string.IsNullOrEmpty(path)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<NpcRecord>(path);
                if (record != null) loaded++;
                Debug.Log("TG18_EDITOR_NPC guid=" + NpcGuids[i] + " path=" + path
                    + " loaded=" + (record != null)
                    + " type=" + (record == null ? "null" : record.GetType().FullName)
                    + " id=" + (record == null ? "" : record.id)
                    + " portraitId=" + (record == null ? "" : record.portraitId)
                    + " initialHearts=" + (record == null ? "" : record.initialHearts));

                if (i > 0) sb.Append(", ");
                sb.Append("{\"guid\":\"").Append(NpcGuids[i])
                    .Append("\",\"path\":\"").Append(EscapeJson(path))
                    .Append("\",\"loaded\":").Append(record != null ? "true" : "false")
                    .Append(",\"type\":\"").Append(record == null ? "null" : EscapeJson(record.GetType().FullName))
                    .Append("\",\"id\":\"").Append(record == null ? "" : EscapeJson(record.id))
                    .Append("\",\"portraitId\":\"").Append(record == null ? "" : EscapeJson(record.portraitId))
                    .Append("\",\"initialHearts\":\"").Append(record == null ? "" : EscapeJson(record.initialHearts))
                    .Append("\"}");
            }
            sb.Append("],\n  \"loadedCount\": ").Append(loaded).Append("\n}\n");
            File.WriteAllText(ResultPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("TG18_EDITOR_AUDIT_RESULT loaded=" + loaded + "/5 path=" + ResultPath);
            if (loaded != 5) throw new InvalidOperationException("TG18_EDITOR_AUDIT_FAILED loaded=" + loaded);
        }

        private static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }
    }
}
