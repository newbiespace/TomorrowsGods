using System;
using UnityEngine;
using UnityEngine.Profiling;

namespace MRS.Core.UI
{
    /// <summary>
    /// 移动端性能预警（【预留位】，PC 默认关闭）。
    ///
    /// 当以下任一指标越线时，在 Console 飘红告警（error 级），用于上线前发现明显性能问题，
    /// 而非精打细算每帧：
    ///  · 帧时间持续超标（默认 &gt;22ms，约低于 45fps）持续 N 帧；
    ///  · 单帧 GC 分配过大（默认 &gt;1MB）；
    ///  · Draw Call 超过阈值（默认 &gt;150，移动端常见红线）。
    ///
    /// Draw Call 计数依赖开发构建（Development Build）里的 Profiler Recorder；
    /// 非开发构建或计数器不可用时静默跳过该项，不报错。其余两项（帧时间 / GC）随时可用。
    /// </summary>
    public class MobilePerfMonitor : MonoBehaviour
    {
        [Header("开关")]
        [Tooltip("PC 上建议关；移动端构建时开。勾上后非移动平台也监控。")]
        [SerializeField] private bool enableOnNonMobile;

        [Header("预警阈值")]
        [Tooltip("平均帧时间（毫秒）超过此值持续 sustainFrames 帧 → 飘红。60fps≈16.7ms，这里放宽到 22ms 预警。")]
        [SerializeField] private float frameMsWarn = 22f;
        [Tooltip("需要连续多少帧超标才告警，避免偶发抖动误报。")]
        [SerializeField] private int sustainFrames = 60;
        [Tooltip("单帧 GC 分配超过此字节数 → 飘红（默认 1MB）。")]
        [SerializeField] private long gcAllocWarnBytes = 1_048_576;
        [Tooltip("Draw Call 超过此数 → 飘红（移动端建议 < 150）。")]
        [SerializeField] private int drawCallWarn = 150;

        private Recorder _drawCallRecorder;
        private bool _recorderValid;

        private int _slowFrameStreak;
        private long _lastGc;

        private void Awake()
        {
            if (!enableOnNonMobile && !IsMobilePlatform())
            {
                enabled = false;
                return;
            }

            _lastGc = GC.GetTotalMemory(false);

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
                Debug.LogWarning($"[Perf] Draw Call 计数器不可用（仅开发构建有）：{e.Message}");
                _recorderValid = false;
            }
        }

        private static bool IsMobilePlatform()
        {
#if UNITY_IOS || UNITY_ANDROID
            return true;
#else
            return false;
#endif
        }

        private void Update()
        {
            // —— 帧时间 ——
            float ms = Time.unscaledDeltaTime * 1000f;
            if (ms > frameMsWarn) _slowFrameStreak++;
            else _slowFrameStreak = 0;

            if (_slowFrameStreak >= sustainFrames)
            {
                Debug.LogError(
                    $"[Perf·移动端预警] 帧时间持续超标：{ms:F1}ms（阈值 {frameMsWarn}ms，已连续 {_slowFrameStreak} 帧）。" +
                    "考虑降分辨率 / 减后处理 / 提升合批。");
                _slowFrameStreak = 0; // 重置，避免每帧刷屏，下一轮再累计
            }

            // —— GC 分配 ——
            long now = GC.GetTotalMemory(false);
            long delta = now - _lastGc;
            _lastGc = now;
            if (delta > gcAllocWarnBytes)
            {
                Debug.LogError(
                    $"[Perf·移动端预警] 单帧 GC 分配过大：{(delta / 1024f):F0}KB（阈值 {gcAllocWarnBytes / 1024}KB）。" +
                    "检查本帧的堆分配（闭包 / 装箱 / new 容器 / foreach 装箱）。");
            }

            // —— Draw Call ——
            if (_recorderValid && _drawCallRecorder != null)
            {
                int count = GetDrawCallCount();
                if (count > drawCallWarn)
                    Debug.LogError(
                        $"[Perf·移动端预警] Draw Call = {count} 超过阈值 {drawCallWarn}。" +
                        "检查合批 / 共享材质 / 静态合批 / 减少透明叠加。");
            }
        }

        private int GetDrawCallCount()
        {
            // 不同 Unity 版本的 Recorder API 取值属性名不同（lastValue / sampleBlockCount）。
            // 这里用 sampleBlockCount（稳定存在）；计数器 recorder 在开发构建里会填充它，
            // 若返回 0 表示不可用 —— 此时阈值判断恒为假，不会误报。
            try { return _drawCallRecorder != null ? _drawCallRecorder.sampleBlockCount : 0; }
            catch { return 0; }
        }
    }
}
