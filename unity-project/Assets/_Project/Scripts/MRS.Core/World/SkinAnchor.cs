using UnityEngine;

namespace MRS.Core.World
{
    /// <summary>锚点类别，用于分类统计与内容检查。</summary>
    public enum AnchorKind
    {
        Building,   // 建筑
        Plant,      // 植物
        Prop,       // 道具
        Light,      // 光源
        Character,  // 角色
        Other,

        // 阈门 / 切层入口（2026-11-15 追加，用于界域之门）。
        // 【必须追加在末尾】枚举按 int 序列化，插在中间会改变 Other 及之后的值，
        // 已入库场景里的 kind 会静默串位，且没有任何报错。
        // 它既不是建筑也不是道具：两套表现的形态差异最大，独立成类便于分类统计。
        Gate
    }

    /// <summary>
    /// 表现层替换锚点。
    ///
    /// 【核心机制】这是同图异层的基本单元。
    /// 同一个场景、同一个碰撞体，只在视觉层面把「现实表现」与「映界表现」交叉淡入淡出。
    /// 不做网格变形、不做骨骼、不做换场景。
    ///
    /// 【为什么这样设计】
    /// 顶点变形需要骨骼资产 + 动画状态机 + 调试工具，成本高一个数量级，
    /// 而我们要的只是呼吸感 —— 靠贴图变化 + 光照变化 + 色调变化已经足够让玩家感到世界变了。
    ///
    /// 【成本收益】
    /// 美术成本：每个锚点多画 1 张映界版贴图。
    /// 逻辑成本：0（碰撞、交互、状态全部复用）。
    ///
    /// 【渲染实现】
    /// 使用配套着色器 MRS/SkinAnchor，由 _Blend 在两张贴图间插值。
    /// 这样只需一个 SpriteRenderer 即可完成真正的交叉淡入，
    /// 避免「换 Sprite」的瞬切（瞬切会被玩家感知为跳变）。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class SkinAnchor : MonoBehaviour
    {
        [Header("身份（全局唯一，AnchorValidator 会检查重复）")]
        [Tooltip("全局唯一 id，命名规则：区域_对象，如 oldstreet_shopA")]
        public string anchorId;

        public AnchorKind kind = AnchorKind.Other;

        [Header("两套表现（缺一即视为内容漏做）")]
        [Tooltip("现实层贴图")]
        public Sprite surfaceSprite;

        [Tooltip("映界层贴图。留空则该锚点只换光照不换贴图")]
        public Sprite reflectiaSprite;

        [Header("附加物（可选，用于表现差异更大的物件）")]
        [Tooltip("现实专属附加物，如晾衣杆、空调外机")]
        public GameObject surfaceExtra;

        [Tooltip("映界专属附加物，如发光文字、悬浮纸鸟")]
        public GameObject reflectiaExtra;

        [Header("呼吸动画（廉价形变）")]
        [Tooltip("是否启用 UV 正弦波纹。极小幅度即可产生活着的感觉")]
        public bool breatheEnabled = true;

        [Tooltip("波纹幅度。0.01~0.02 足够，超过 0.03 会显得像果冻")]
        [Range(0f, 0.05f)] public float breatheAmplitude = 0.012f;

        [Tooltip("波纹速度（Hz）。0.3~0.4 是呼吸，超过 1 会像抖动")]
        [Range(0.1f, 1.5f)] public float breatheSpeed = 0.35f;

        [Header("视差")]
        [Tooltip("相对视差系数。1.0 = 与角色同速；小于 1 更远；大于 1 更近")]
        public float parallaxFactor = 1f;

        // ---- 运行时引用 ----
        private SpriteRenderer _renderer;
        private MaterialPropertyBlock _block;
        private float _appliedBlend = -1f;

        /// <summary>配套着色器名。材质自检与运行时兜底都靠它定位。</summary>
        private const string SkinShaderName = "MRS/SkinAnchor";

        /// <summary>所有锚点共用的兜底材质（仅在渲染器上没有正确材质时才创建）。</summary>
        private static Material s_SkinMaterial;

        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int SurfaceTex = Shader.PropertyToID("_SurfaceTex");
        private static readonly int ReflectiaTex = Shader.PropertyToID("_ReflectiaTex");
        private static readonly int BlendProp = Shader.PropertyToID("_Blend");
        private static readonly int BreatheAmp = Shader.PropertyToID("_BreatheAmplitude");
        private static readonly int BreatheSpeed = Shader.PropertyToID("_BreatheSpeed");
        private static readonly int BreatheTime = Shader.PropertyToID("_BreatheTime");

        /// <summary>
        /// 呼吸相位偏移。避免所有锚点同步呼吸 —— 那会看起来非常假。
        /// 必须在 OnValidate 时重算，因为 anchorId 常在 Inspector 里后填。
        /// </summary>
        private float _phaseOffset;

        private void OnValidate()
        {
            _phaseOffset = Mathf.Abs(anchorId?.GetHashCode() ?? 0) % 1000 * 0.006f;
            _appliedBlend = -1f;   // 强制下次 Update 重新应用
        }

        private void OnEnable()
        {
            _renderer = GetComponent<SpriteRenderer>();
            _block = new MaterialPropertyBlock();
            _phaseOffset = Mathf.Abs(anchorId?.GetHashCode() ?? 0) % 1000 * 0.006f;
            EnsureSkinMaterial();
            ApplyImmediate(WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.Blend
                : 0f);
        }

        /// <summary>
        /// 确保渲染器用的是 <c>MRS/SkinAnchor</c> 材质。
        ///
        /// 【为什么必须在运行时兜这一层】
        /// 本类只往材质写 <c>MaterialPropertyBlock</c>，从不指定材质。
        /// 若渲染器上挂的是默认的 Sprites/Default，那几个属性在该材质上根本不存在 ——
        /// 于是贴图传了、_Blend 传了、代码全绿、画面一动不动。
        /// 这类失败没有任何报错，是最难查的一类。
        ///
        /// 【为什么所有锚点共用一份材质】
        /// 差异全部由 per-renderer 的 PropertyBlock 承载，材质本身无需多份，
        /// 共用一份既省内存也让 SRP Batcher 有机会生效。
        /// </summary>
        private void EnsureSkinMaterial()
        {
            if (_renderer == null) return;

            var current = _renderer.sharedMaterial;
            if (current != null && current.HasProperty(BlendProp)) return;

            if (s_SkinMaterial == null)
            {
                var shader = Shader.Find(SkinShaderName);
                if (shader == null)
                {
                    Debug.LogWarning(
                        $"[SkinAnchor] 找不到着色器 {SkinShaderName}，" +
                        "锚点将不产生交叉淡入效果。", this);
                    return;
                }
                s_SkinMaterial = new Material(shader)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    name = "SkinAnchor (Runtime)",
                };
            }

            _renderer.sharedMaterial = s_SkinMaterial;
        }

        private void Update()
        {
            float blend = WorldStateDirector.Instance != null
                ? WorldStateDirector.Instance.Blend
                : 0f;

            // 值变化时才写属性，避免无谓的 SetPropertyBlock 调用
            if (!Mathf.Approximately(blend, _appliedBlend)) ApplyImmediate(blend);
        }

        /// <summary>立即应用指定混合值的表现。</summary>
        private void ApplyImmediate(float blend)
        {
            _appliedBlend = blend;
            if (_renderer == null) return;

            // 贴图交给着色器插值，CPU 不换 Sprite
            _block.Clear();
            // 必须显式回写 _MainTex：SetPropertyBlock 是**整块替换**，
            // 会把 SpriteRenderer 自己塞进来的 _MainTex（精灵纹理）一并清掉。
            // 着色器拿 _MainTex 当 alpha 遮罩，丢了它镂空精灵会被画成实心方块。
            _block.SetTexture(MainTex,
                _renderer.sprite != null ? _renderer.sprite.texture : Texture2D.whiteTexture);
            _block.SetTexture(SurfaceTex, surfaceSprite != null ? surfaceSprite.texture : Texture2D.whiteTexture);
            _block.SetTexture(ReflectiaTex, reflectiaSprite != null ? reflectiaSprite.texture : Texture2D.blackTexture);
            _block.SetFloat(BlendProp, blend);
            _block.SetFloat(BreatheAmp, breatheEnabled ? breatheAmplitude : 0f);
            _block.SetFloat(BreatheSpeed, breatheSpeed);
            _block.SetFloat(BreatheTime, Time.time + _phaseOffset);
            _renderer.SetPropertyBlock(_block);

            // 附加物：交叉显隐。用平滑切换避免瞬间闪现。
            bool showSurface = blend < 0.5f;
            if (surfaceExtra != null && surfaceExtra.activeSelf != showSurface)
                surfaceExtra.SetActive(showSurface);
            if (reflectiaExtra != null && reflectiaExtra.activeSelf == showSurface)
                reflectiaExtra.SetActive(!showSurface);
        }

        /// <summary>
        /// 内容完整性检查。供 AnchorValidator 与自动化测试调用。
        /// </summary>
        /// <returns>缺失项描述；无缺失返回 null。</returns>
        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(anchorId))
                return $"{name}: anchorId 为空";

            if (surfaceSprite == null)
                return $"{name} ({anchorId}): 缺少现实贴图";

            if (reflectiaSprite == null)
                return $"{name} ({anchorId}): 缺少映界贴图";

            return null;
        }
    }
}
