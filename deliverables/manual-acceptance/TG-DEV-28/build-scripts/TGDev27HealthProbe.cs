using System;
using UnityEditor;
using UnityEngine;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-DEV-27 isolated-only startup health probe. Never copy into production.
    /// Reaching this executeMethod proves: licensing init, UPM connect, AssetDatabase
    /// initial import and C# compilation all completed (Unity runs -executeMethod
    /// only after those stages). A normal Exit(0) proves clean editor shutdown.
    /// </summary>
    public static class TGDev27HealthProbe
    {
        public static void Run()
        {
            Debug.Log("TG27_HEALTH_PROBE_ENTER");
            Debug.Log("TG27_HEALTH_UNITY_VERSION=" + Application.unityVersion);
            Debug.Log("TG27_HEALTH_IMPORT_WORKER=" + AssetDatabase.IsAssetImportWorkerProcess());

            string[] required =
            {
                "Assets/_Project/Scenes/MainMenu.unity",
                "Assets/_Project/Scenes/PrologueScene.unity",
                "Assets/_Project/Scenes/LayerSandbox.unity",
                "Assets/_Project/Scenes/FragmentSandbox.unity"
            };
            int loaded = 0;
            foreach (string path in required)
            {
                var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                Debug.Log("TG27_HEALTH_SCENE=" + path + " loaded=" + (asset != null));
                if (asset != null) loaded++;
            }
            Debug.Log("TG27_HEALTH_SCENES_LOADED=" + loaded + "/" + required.Length);
            Debug.Log("TG27_HEALTH_COMPILE_OK=true");
            Debug.Log("TG27_HEALTH_PROBE_COMPLETE scenes=" + loaded + "/" + required.Length);
            EditorApplication.Exit(0);
        }
    }
}
