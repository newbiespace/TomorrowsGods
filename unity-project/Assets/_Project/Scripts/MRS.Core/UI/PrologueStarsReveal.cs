using System.Collections.Generic;
using MRS.Core.Dialogue;
using UnityEngine;

namespace MRS.Core.UI
{
    /// <summary>
    /// 序章幕③「地上星星」程序化特效胶水（方案甲：只补星星，活字维持旁白 + reflectia 淡入现状）。
    ///
    /// 【为什么程序生成而非出图】
    /// 剧本 08 p65「地上有星星。他踩了一脚，星星没有碎」——星点是贴地的暖光点，
    /// 不是具体物件、无可读文字、无复杂美术信息。Interactable.GetMarkerSprite 已确立
    /// 「程序生成图形、零资产依赖、工程 clone 即可跑」的范式，这里沿用：
    /// 生成一张四角星柔光 alpha 贴图，静态缓存跨场景复用，域重载时清空。
    /// 这也天然满足无字底图红线：贴图上没有任何文字。
    ///
    /// 【显隐区间】
    /// 星星是映界环境元素：p64（幕③进入映界首句）起显示，p78「灯往前，人往后。淡出」起隐藏。
    /// 与小灯（p71–p77）各司其职：星星全程铺地、小灯后段才从影子探头；
    /// sortingOrder=5 在背景（-60~-30）之上、小灯（10）之下，互不遮挡。
    /// 对话结束兜底隐藏，防止跳节点残留。
    ///
    /// 【动画】
    /// 显示时 0.8s 淡入，之后每颗星以独立相位的 alpha 缓慢呼吸（breathMin~1）。
    /// 不做位移动画——剧本明确「踩了一脚，星星没有碎」，是静止贴地光点，
    /// 呼吸只表现「光在」，不表现「星在飘」（那是远处小灯的伏笔，非本特效）。
    /// </summary>
    public class PrologueStarsReveal : MonoBehaviour
    {
        [Header("依赖（可留空，自动查找）")]
        [SerializeField] private DialogueRunner runner;

        [Header("显隐节点区间（按 nodeId 数字比较，含首不含尾）")]
        [Tooltip("幕③进入映界首句 p64 起显示")]
        [SerializeField] private string appearNodeId = "p64";
        [Tooltip("p78「灯往前，人往后。淡出」起隐藏")]
        [SerializeField] private string hideNodeId = "p78";

        [Header("星点布局")]
        [SerializeField, Range(1, 40)] private int starCount = 9;
        [SerializeField] private float spreadX = 5.2f;
        [SerializeField] private float groundY = -2.2f;
        [SerializeField] private float starSize = 0.22f;
        [SerializeField] private int sortingOrder = 5;
        [SerializeField] private Color starColor = new Color(0.91f, 0.66f, 0.36f, 1f); // #E8A85C 映界暖琥珀（唯一光源色）

        [Header("动画")]
        [SerializeField, Range(0.1f, 1f)] private float breathMin = 0.45f;
        [SerializeField] private float breathSpeed = 1.1f;
        [SerializeField] private float fadeInSeconds = 0.8f;

        private static Sprite s_StarSprite;
        private readonly List<SpriteRenderer> _stars = new List<SpriteRenderer>();
        private readonly List<float> _phase = new List<float>();
        private int _appear;
        private int _hide;
        private bool _visible;
        private float _fade;

        /// <summary>只读诊断：当前星点是否应显示。供临时探针断言，不影响运行逻辑。</summary>
        public bool StarsVisible => _visible;

        private void Awake()
        {
            _appear = ParseNodeNumber(appearNodeId);
            _hide = ParseNodeNumber(hideNodeId);
            BuildStars();
        }

        private void OnEnable()
        {
            if (runner == null) runner = FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
            {
                Debug.LogError(
                    "[PrologueStars] 找不到 DialogueRunner，星星不会显隐。" +
                    "请确认 PrologueScene 挂了 DialogueRunner。", this);
                return;
            }

            SetStarsVisible(false); // 幕①从 p01 起播，先确保隐藏
            runner.OnNodeChanged += OnNodeChanged;
            runner.OnDialogueEnded += OnDialogueEnded;
        }

        private void OnDisable()
        {
            if (runner == null) return;
            runner.OnNodeChanged -= OnNodeChanged;
            runner.OnDialogueEnded -= OnDialogueEnded;
        }

        private void OnNodeChanged(DialogueNode node)
        {
            if (node == null) return;
            int n = ParseNodeNumber(node.nodeId);
            // 出场节点无效时（解析失败返回 -1）保持隐藏，避免误显
            SetStarsVisible(_appear >= 0 && n >= _appear && n < _hide);
        }

        /// <summary>对话结束兜底隐藏：防止 p78 因跳转/跳过被越过而留下残留星点。</summary>
        private void OnDialogueEnded()
        {
            SetStarsVisible(false);
        }

        private void Update()
        {
            if (!_visible) return;

            _fade = Mathf.MoveTowards(_fade, 1f, Time.deltaTime / Mathf.Max(0.01f, fadeInSeconds));
            float t = Time.time * breathSpeed;
            for (int i = 0; i < _stars.Count; i++)
            {
                SpriteRenderer sr = _stars[i];
                if (sr == null) continue;
                float breath = Mathf.Lerp(breathMin, 1f, 0.5f + 0.5f * Mathf.Sin(t + _phase[i]));
                Color c = starColor;
                c.a = breath * _fade;
                sr.color = c;
            }
        }

        private void SetStarsVisible(bool visible)
        {
            if (!visible) _fade = 0f;
            _visible = visible;
            for (int i = 0; i < _stars.Count; i++)
            {
                if (_stars[i] != null) _stars[i].enabled = visible;
            }
        }

        private void BuildStars()
        {
            Sprite sprite = GetStarSprite();
            for (int i = 0; i < starCount; i++)
            {
                var go = new GameObject("Star_" + i);
                go.transform.SetParent(transform, false);
                // 确定性布点：均匀铺开 + 小幅错位，避免机械排列
                float x = starCount == 1 ? 0f : Mathf.Lerp(-spreadX, spreadX, i / (float)(starCount - 1));
                x += Mathf.Sin(i * 2.4f) * 0.28f;
                float y = groundY + Mathf.Cos(i * 1.7f) * 0.12f;
                go.transform.localPosition = new Vector3(x, y, 0f);
                go.transform.localScale = Vector3.one * starSize;

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.color = starColor;
                sr.sortingOrder = sortingOrder;
                sr.enabled = false; // 由显隐逻辑统一驱动

                _stars.Add(sr);
                _phase.Add(i * 0.85f); // 每颗星独立呼吸相位
            }
        }

        /// <summary>
        /// 程序生成的四角星柔光贴图：中心柔光 + 四向星芒，边缘自然衰减到透明。
        /// 零资产依赖；Bilinear 过滤对齐水彩绘本风，避免硬边（无纯白纯黑高对比）。
        /// </summary>
        private static Sprite GetStarSprite()
        {
            if (s_StarSprite != null) return s_StarSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float center = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - center) / center;
                    float ny = (y - center) / center;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float core = Mathf.Clamp01(1f - r);
                    float cross = Mathf.Min(Mathf.Abs(nx), Mathf.Abs(ny));
                    float spike = Mathf.Clamp01(1f - cross * 7f) * Mathf.Clamp01(1f - r);
                    float a = Mathf.Clamp01(core * 0.55f + spike * 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, true);

            s_StarSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return s_StarSprite;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_StarSprite = null;
        }

        /// <summary>"p64" -> 64；无法解析返回 -1。</summary>
        private static int ParseNodeNumber(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nodeId.Length < 2 || nodeId[0] != 'p')
                return -1;
            return int.TryParse(nodeId.Substring(1), out int n) ? n : -1;
        }
    }
}
