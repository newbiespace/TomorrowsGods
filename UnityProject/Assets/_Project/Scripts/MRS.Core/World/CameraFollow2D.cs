using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 2D 摄像机跟随。灰盒阶段只做一件事：让玩家走多远都还在画面里。
    ///
    /// 【为什么必须单独存在】
    /// 没有跟随，玩家走出屏幕只剩一块背景 —— 「能不能走动」这件事当场无法验证，
    /// 也就无法验证视差（ParallaxLayer 是靠摄像机 X 位移驱动的）。
    /// 它是 P0 里成本最低、但缺了就什么都测不了的一环。
    ///
    /// 【为什么用指数平滑而不是固定 Lerp 系数】
    /// 固定系数（Lerp(a, b, 0.1f)）的实际跟随速度会随帧率变化：
    /// 120Hz 下跟得紧、30Hz 下拖得远。指数形式 1 - e^(-k·dt) 与帧率无关，
    /// Steam Deck（可变帧率）与 PC 上看起来一致。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFollow2D : MonoBehaviour
    {
        [Header("跟随")]
        [SerializeField] private Transform target;

        [Tooltip("相对目标的偏移。Z 取负值把摄像机拉到场景前面")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 1f, -10f);

        [Tooltip("跟随刚度。越大跟得越紧，越小越飘")]
        [SerializeField, Range(0.5f, 20f)] private float followSmooth = 8f;

        [SerializeField] private bool followY = true;

        [Tooltip("没手动指定目标时，自动抓场景里的 PlayerController")]
        [SerializeField] private bool autoFindPlayer = true;

        private void LateUpdate()
        {
            if (target == null && autoFindPlayer)
            {
                var player = PlayerController.Instance;
                if (player != null) target = player.transform;
            }

            if (target == null) return;

            var desired = target.position + offset;
            if (!followY) desired.y = transform.position.y;

            float t = 1f - Mathf.Exp(-followSmooth * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, t);
        }

        /// <summary>过场/切场景时改跟随目标。</summary>
        public void SetTarget(Transform newTarget) => target = newTarget;
    }
}
