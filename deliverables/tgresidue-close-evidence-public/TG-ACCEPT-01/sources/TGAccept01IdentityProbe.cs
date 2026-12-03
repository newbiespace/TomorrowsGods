using UnityEngine;
using UnityEngine.SceneManagement;

namespace TGAccept01
{
    /// <summary>
    /// Runtime-only identity probe for the isolated manual acceptance Player.
    /// Logs the active test identity and isolated save root into Player.log.
    /// Exists only in the repository-external test workspace.
    /// </summary>
    public static class IdentityProbe
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LogIdentity()
        {
            Debug.Log(
                "TGACCEPT01_RUNTIME_IDENTITY company=" + Application.companyName
                + " product=" + Application.productName
                + " persistent=" + Application.persistentDataPath
                + " dataPath=" + Application.dataPath
                + " scene=" + SceneManager.GetActiveScene().name);
        }
    }
}
