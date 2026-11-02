using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 场景锚点：给剧情一个稳定的"传送落点"。
    ///
    /// 【为什么需要它，而不是在代码里写死坐标】
    /// 剧情要送玩家去"猪圈"，若写成 new Vector3(10, -0.9, 0)，
    /// 美术一旦挪动猪圈，剧情就把人传到空气里 —— 而且这种 bug 只在过场结束后才暴露。
    /// 锚点把"位置"这件事还给场景：Setup 负责摆，剧情只负责按 id 取。
    ///
    /// 【为什么用 id 字符串而不是直接拖引用】
    /// 章节导演是跨场景的，它拿不到另一个场景里的对象引用；
    /// id 是唯一能穿越场景边界的寻址方式（与存档里存 id 不存引用同理）。
    /// </summary>
    public class SceneAnchor : MonoBehaviour
    {
        [Tooltip("锚点 id。剧情按此 id 取位置，同一个场景内不得重复。")]
        [SerializeField] private string anchorId = "";

        public string AnchorId => anchorId;

        /// <summary>按 id 取锚点。找不到返回 null（调用方自行降级，不抛异常）。</summary>
        public static SceneAnchor Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            var all = FindObjectsByType<SceneAnchor>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].AnchorId == id) return all[i];
            }

            return null;
        }

        /// <summary>按 id 取世界坐标。找不到返回 null，由调用方决定是否降级。</summary>
        public static Vector2? FindPosition(string id)
        {
            var anchor = Find(id);
            if (anchor == null) return null;
            return anchor.transform.position;
        }
    }
}
