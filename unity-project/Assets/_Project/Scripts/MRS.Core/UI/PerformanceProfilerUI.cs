using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.UIElements;
using MRS.Core.World;

namespace MRS.Core.UI
{
    /// <summary>
    /// 实时性能基准测试面板（任务 G 补全）。F1 呼出 / 隐藏。
    ///
    /// 显示：实时 FPS、当前帧 Draw Call 数、Mono 堆内存占用(MB)、当前世界层。
    /// 当 FPS &lt; 55 或 Draw Call &gt; 150 时，对应文字变柔红警告。
    ///
    /// 【设计意图：它是"观察工具"，不暂停游戏、不锁输入】
    /// 目的是让你在切换「现实 / 映界」或打共鸣对决时，亲眼看到性能开销的真实变化。
    /// 世界切换本身由现有 LayerSwitchInput / 界域之门负责，本面板只负责"看"。
    ///
    /// Draw Call 计数依赖开发构建（Development Build）里的 Profiler Recorder；
    /// 非开发构建或计数器不可用时显示 N/A，不报错。其余两项（FPS / Mono 堆）随时可用。
    /// </summary>
    public class PerformanceProfilerUI : MonoBehaviour
    {
        [Header("预警阈值")]
        [Tooltip("FPS 低于此值 → 飘红。默认 55，给 60 帧留一点余量。")]
        [SerializeField] private float fpsWarn = 55f;
        [Tooltip("Draw Call 超过此数 → 飘红（移动端常见红线 150）。")]
        [SerializeField] private int drawCallWarn = 150;

        private UIDocument _doc;
        private VisualElement _panel;
        private Label _fpsLabel;
        private Label _dcLabel;
        private Label _memLabel;
        private Label _layerLabel;

        private Recorder _drawCallRecorder;
        private bool _recorderValid;
        private bool _isOpen;

        // FPS 平滑：每 0.25s 刷新一次读数，避免数字乱跳
        private float _fpsAccum;
        private int _fpsFrames;
        private float _fpsTimer;

        // 配色：守"无纯黑纯白"红线（柔米白文字 / 柔红警告 / 深靛底）
        private static readonly Color ColText = new Color(0.92f, 0.90f, 0.85f, 1f);
        private static readonly Color ColWarn = new Color(0.88f, 0.34f, 0.31f, 1f);
        private static readonly Color ColMuted = new Color(0.60f, 0.60f, 0.66f, 1f);
        private static readonly Color ColBg = new Color(0.09f, 0.09f, 0.13f, 0.82f);

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = FindFirstObjectByType<UIDocument>();
            if (_doc == null || _doc.rootVisualElement == null)
            {
                Debug.LogError("[PerfUI] 场景里没有可用的 UIDocument，性能面板无法挂载。");
                enabled = false;
                return;
            }

            BuildUI();
            _panel.style.display = DisplayStyle.None;

            try
            {
                _drawCallRecorder = Recorder.Get("Draw Calls Count");
                if (_drawCallRecorder != null)
                {
                    _drawCallRecorder.enabled = true;
                    _recorderValid = _drawCallRecorder.isValid;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PerfUI] Draw Call 计数器不可用（仅开发构建有）：{e.Message}");
                _recorderValid = false;
            }
        }

        private void OnDisable()
        {
            if (_drawCallRecorder != null) _drawCallRecorder.enabled = false;
        }

        private void BuildUI()
        {
            var root = _doc.rootVisualElement;

            _panel = new VisualElement();
            _panel.style.position = Position.Absolute;
            _panel.style.top = 8f;
            _panel.style.left = 8f;
            _panel.style.minWidth = 210f;
            _panel.style.paddingTop = 8f;
            _panel.style.paddingBottom = 8f;
            _panel.style.paddingLeft = 12f;
            _panel.style.paddingRight = 12f;
            _panel.style.backgroundColor = new StyleColor(ColBg);
            _panel.style.borderTopLeftRadius = 6f;
            _panel.style.borderTopRightRadius = 6f;
            _panel.style.borderBottomLeftRadius = 6f;
            _panel.style.borderBottomRightRadius = 6f;
            _panel.style.flexDirection = FlexDirection.Column;
            _panel.pickingMode = PickingMode.Ignore; // 不挡玩法点击

            _fpsLabel = MakeLine("FPS  --");
            _dcLabel = MakeLine("Draw Calls  --");
            _memLabel = MakeLine("Mono 堆  --");
            _layerLabel = MakeLine("世界  --");

            var hint = new Label("F1 显隐 · 不暂停游戏");
            hint.style.color = new StyleColor(ColMuted);
            hint.style.fontSize = 11;
            hint.style.marginTop = 4;

            _panel.Add(_fpsLabel);
            _panel.Add(_dcLabel);
            _panel.Add(_memLabel);
            _panel.Add(_layerLabel);
            _panel.Add(hint);

            root.Add(_panel);
        }

        private Label MakeLine(string text)
        {
            var l = new Label(text);
            l.style.color = new StyleColor(ColText);
            l.style.fontSize = 14;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginBottom = 2;
            return l;
        }

        private void Update()
        {
            // F1 切换显隐：走 Input System 轮询（与 DebugConsole 同路，运行期稳定可达）
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            bool toggle = kb != null && kb.f1Key.wasPressedThisFrame;
#else
            bool toggle = Input.GetKeyDown(KeyCode.F1);
#endif
            if (toggle)
            {
                _isOpen = !_isOpen;
                _panel.style.display = _isOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!_isOpen) return;
            UpdateMetrics();
        }

        private void UpdateMetrics()
        {
            // 用真实帧时间（不受 timeScale 影响），这样即使别的系统暂停了游戏，
            // 这里看到的仍是真实渲染帧率——这正是基准测试想要的。
            float dt = Time.unscaledDeltaTime;
            _fpsAccum += dt;
            _fpsFrames++;
            _fpsTimer += dt;
            if (_fpsTimer < 0.25f) return;

            float fps = _fpsFrames / _fpsAccum;
            _fpsAccum = 0f; _fpsFrames = 0; _fpsTimer = 0f;

            _fpsLabel.text = $"FPS  {fps:F0}";
            _fpsLabel.style.color = new StyleColor(fps < fpsWarn ? ColWarn : ColText);

            if (_recorderValid && _drawCallRecorder != null)
            {
                int dc = GetDrawCalls();
                _dcLabel.text = $"Draw Calls  {dc}";
                _dcLabel.style.color = new StyleColor(dc > drawCallWarn ? ColWarn : ColText);
            }
            else
            {
                _dcLabel.text = "Draw Calls  N/A(需开发构建)";
                _dcLabel.style.color = new StyleColor(ColMuted);
            }

            float mb = GC.GetTotalMemory(false) / (1024f * 1024f);
            _memLabel.text = $"Mono 堆  {mb:F1} MB";
            _memLabel.style.color = new StyleColor(ColText);

            var layer = WorldStateDirector.Instance?.CurrentLayer;
            _layerLabel.text = layer != null ? $"世界  {layer}" : "世界  --";
            _layerLabel.style.color = new StyleColor(ColText);
        }

        private int GetDrawCalls()
        {
            try { return _drawCallRecorder != null ? _drawCallRecorder.sampleBlockCount : 0; }
            catch { return 0; }
        }
    }
}
