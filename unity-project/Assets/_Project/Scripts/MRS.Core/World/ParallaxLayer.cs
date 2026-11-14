using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 视差层。由正交摄像机位移驱动，系数随世界层变化。
    ///
    /// 【为什么视差对本项目特别重要】
    /// 玩家移动一下，画面各层以不同速度移动 —— 这句「移动一下画面就变了」
    /// 是 2.5D 方案里最廉价也最有效的冲击感来源。
    /// 玩家会下意识地来回走动，梦境感在几乎无美术成本下成立。
    /// </summary>
    [ExecuteAlways]
    public class ParallaxLayer : MonoBehaviour
    {
        [Tooltip("现实层的视差系数。0 = 无限远，1 = 与角色同速")]
        public float surfaceFactor = 0.5f;

        [Tooltip("映界层的视差系数。映界通常压缩，让空间显得更挤")]
        public float reflectiaFactor = 0.3f;

        private Transform _camTransform;
        private Vector3 _lastCamPos;
        private float _blend;

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                var cam = Camera.main;
                if (cam != null) _camTransform = cam.transform;
                _lastCamPos = _camTransform != null ? _camTransform.position : Vector3.zero;
            }
        }

        private void LateUpdate()
        {
            if (_camTransform == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                _camTransform = cam.transform;
                _lastCamPos = _camTransform.position;
            }

            float blend = WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.Blend
                : 0f;
            _blend = blend;

            float factor = Mathf.Lerp(surfaceFactor, reflectiaFactor, blend);

            // 只取摄像机 X 位移。Y 不做视差，纵向视差容易让人眩晕。
            float camDelta = _camTransform.position.x - _lastCamPos.x;
            _lastCamPos = _camTransform.position;

            // 只改 X，保持 Y/Z 不动，避免层漂移。
            // 层跟随摄像机同向补偿：屏幕位移 = camDelta*(1-f) - camDelta = -camDelta*f，
            // f=0 时层在屏幕上几乎不动（无限远），f=1 与角色同速，与字段注释一致。
            // （2026-11-14 修复：原写法为 -=，导致远景反而移动最快，视差倒置）
            var pos = transform.localPosition;
            pos.x += camDelta * (1f - factor);
            transform.localPosition = pos;
        }

        /// <summary>供编辑器工具读取当前混合值。</summary>
        public float CurrentBlend => _blend;
    }
}
