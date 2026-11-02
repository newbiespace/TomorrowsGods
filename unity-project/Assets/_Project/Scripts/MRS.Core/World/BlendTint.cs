using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>
    /// 按世界层混合值插值的染色器。
    ///
    /// 【为什么 SkinAnchor 之外还需要它】
    /// <c>SkinAnchor</c> 负责「同一个物件换一套贴图」，成本是每个锚点多一张映界贴图。
    /// 但场景里还有大量不需要换贴图、只需要换氛围的东西：天空、远山、地面、环境光。
    /// 给它们每张都画映界版是浪费 —— 颜色插值就够了，而且更平滑。
    ///
    /// 【为什么用轮询 + 变化检测，而不是订阅 OnBlendChanged】
    /// 与 <c>SkinAnchor</c> 保持一致：过渡中每帧都会触发事件，
    /// 而 <c>Color</c> 的写入开销极低，真正要避免的是「值没变也写」。
    /// 一处写法两种实现只会给后人增加困惑。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class BlendTint : MonoBehaviour
    {
        [Header("精灵染色")]
        [Tooltip("现实层颜色")]
        [SerializeField] private Color surfaceColor = Color.white;

        [Tooltip("映界层颜色")]
        [SerializeField] private Color reflectiaColor = new Color(0.42f, 0.40f, 0.72f);

        [Header("摄像机背景（可选）")]
        [Tooltip("要一起插值的摄像机。留空则取本物体上的 Camera")]
        [SerializeField] private Camera targetCamera;

        [SerializeField] private Color surfaceBackground = new Color(0.16f, 0.15f, 0.19f);
        [SerializeField] private Color reflectiaBackground = new Color(0.05f, 0.05f, 0.09f);

        private SpriteRenderer _renderer;
        private Camera _camera;
        private float _appliedBlend = -1f;

        private void OnEnable()
        {
            _renderer = GetComponent<SpriteRenderer>();
            _camera = targetCamera != null ? targetCamera : GetComponent<Camera>();
            _appliedBlend = -1f;
            Apply(WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.Blend
                : 0f);
        }

        private void Update()
        {
            float blend = WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.Blend
                : 0f;

            if (Mathf.Approximately(blend, _appliedBlend)) return;
            Apply(blend);
        }

        private void Apply(float blend)
        {
            _appliedBlend = blend;

            if (_renderer != null)
                _renderer.color = Color.Lerp(surfaceColor, reflectiaColor, blend);

            if (_camera != null)
                _camera.backgroundColor =
                    Color.Lerp(surfaceBackground, reflectiaBackground, blend);
        }
    }
}
