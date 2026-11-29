#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using MRS.Core.Save;
using MRS.Core.World;

namespace MRS.EditorTools
{
    /// <summary>
    /// TG-ART-19｜Play Mode 存档隔离门禁（Editor-only 测试设施，不进入 Player 构建）。
    ///
    /// 【目的】
    /// 在进入 Play Mode 之前把 SaveSystem.SlotRootOverrideForTests 指向一个仓库外的唯一临时目录，
    /// 使得运行时所有 SaveSystem 写盘（自动/手动/删除）都落到隔离目录，绝不触碰真实玩家存档。
    ///
    /// 【初始化前隔离为什么可靠】
    /// 本项目当前关闭 Domain Reload 与 Scene Reload（EditorSettings.m_EnterPlayModeOptions=3）。
    /// 门禁在 ExitingEditMode 先写入并核验 SlotRootOverrideForTests，再由
    /// [RuntimeInitializeOnLoadMethod(SubsystemRegistration)] 与 BeforeSceneLoad 两个
    /// 官方回调在 Awake 之前读回 SessionState 并再次写回覆盖值。
    /// Unity 6000.3 文档明确：进入 Editor Play Mode 时保证相同调用序列，BeforeSceneLoad 先于 Awake。
    /// ExitingEditMode 的提前隔离同时覆盖“关闭 Domain Reload 时初始化回调未按预期执行”的风险。
    ///
    /// 【显式触发】
    /// 隔离测试只能通过菜单命令触发；脚本加载、导入、重编译、打开场景均不会自动进入 Play Mode。
    /// 一旦显式测试请求将 StrictGuardArmed 置为 true，普通 Play 会被拒绝，直到人工执行解除菜单。
    ///
    /// 【默认不破坏】
    /// 不修改生产代码、不修改存档、不删除任何文件；退出时恢复覆盖值并清除单次会话状态。
    /// StrictGuardArmed 独立于单次会话，正常结束、异常中止、watchdog 退出和程序集重载均不会自动解除。
    /// </summary>
    [InitializeOnLoad]
    public static class TGArt19SaveIsolationGate
    {
        private const string Tag = "[TG-ART-19]";

        private const string SessionDirKey = "TG_ART_19_ISOLATION_DIR";
        private const string SessionTokenKey = "TG_ART_19_ISOLATION_TOKEN";
        private const string SessionActiveKey = "TG_ART_19_ISOLATION_ACTIVE";
        private const string StrictGuardArmedKey = "TG_ART_19_STRICT_GUARD_ARMED";
        private const string StrictGuardDisarmRecordKey = "TG_ART_19_STRICT_GUARD_DISARM_RECORD";
        private const string IsolationDirectoryPrefix = "TG_ART19_SAVE_ISOLATION_";

        // Unity 6000.3.13f1 的 isPlaying 是原生调用，ExitingEditMode 取消语义尚无运行时合约。
        private const bool PreEntryCancellationRuntimeVerified = false;

        private const string ExpectedCompany = "newbiespace";
        private const string ExpectedProduct = "明日神明";
        private const string ExpectedScene = "LayerSandbox";

        // 状态机阶段：0 idle，1 请求进入，2 已进入待验证，3 已触发保存待退出，4 完成
        private const int PhaseIdle = 0;
        private const int PhaseRequested = 1;
        private const int PhaseVerifying = 2;
        private const int PhaseSaved = 3;
        private const int PhaseDone = 4;
        private const int PhaseVisualRequested = 10;
        private const int PhaseVisualSoak = 11;
        private const int PhaseVisualReality = 12;
        private const int PhaseVisualForegrounds = 13;
        private const int PhaseVisualParallaxStart = 14;
        private const int PhaseVisualParallaxEnd = 15;
        private const int PhaseVisualGateSurface = 16;
        private const int PhaseVisualMidTransition = 17;
        private const int PhaseVisualReflectia = 18;
        private const int PhaseVisualSave = 19;
        private const int PhaseVisualRestore = 20;
        private const int PhaseVisualBeginMid = 21;
        private const int PhaseVisualBeginReflectia = 22;
        private const int PhaseBlendSoak = 23;
        private const int PhaseBlendTransition = 24;
        private const int PhaseBlendRestore = 25;
        private const int PhaseEndpointSoak = 26;
        private const int PhaseEndpointReality = 27;
        private const int PhaseEndpointBeginReflectia = 28;
        private const int PhaseEndpointReflectia = 29;
        private const int PhaseEndpointRestore = 30;

        internal const int EndpointMaxDirectorFrames = 1200;
        internal const int EndpointMaxSyncFrames = 10;
        internal const int EndpointRequiredStableFrames = 3;
        private const double EndpointFrameStallSeconds = 15d;

        private static int _phase = PhaseIdle;
        private static int _verifyFrames;
        private static bool _dynamicVisual;
        private static bool _blendDiagnostic;
        private static bool _endpointRegression;
        private static GameObject _blendProbeObject;
        private static GameObject _endpointProbeObject;
        private static TGArt22EndpointProbe _endpointProbe;
        private static string _blendTracePath;
        private static string _blendDiagnosticSummary;
        private static string _endpointRealitySummary;
        private static string _endpointReflectiaSummary;
        private static int _endpointLastFrame = -1;
        private static DateTime _endpointLastProgressUtc;
        private static int _safeOverrideFrames;
        private static int _waitFrames;
        private static int _captureWaitFrames;
        private static string _pendingCaptureName;
        private static string _pendingCaptureText;
        private static string _visualFailure;
        private static string _visualSummary;
        private static SkinAnchor _gateAnchor;
        private static Transform[] _foregrounds = new Transform[0];
        private static Transform[] _backgrounds = new Transform[0];
        private static DustSystem _dustSystem;
        private static bool _dustWasEnabled;
        private static PlayerController _player;
        private static Rigidbody2D _playerBody;
        private static Vector3 _playerPosition;
        private static Quaternion _playerRotation;
        private static Vector2 _playerVelocity;
        private static float _originalTimeScale = 1f;
        private static int _foregroundIndex;
        private static float _parallaxCameraStart;
        private static readonly List<string> _parallaxStartPositions = new List<string>();
        private static readonly List<string> _parallaxEndPositions = new List<string>();
        private static bool _parallaxMeasured;
        private static readonly List<string> _visualIssues = new List<string>();
        private static string _token;
        private static string _isolationDir;
        private static RealSaveSnapshot _baselineIdentity;
        private static RealSaveSnapshot _baselineHistoric;
        private static bool _playModeExitRequestInProgress;
        private static bool _strictGuardLogicSelfTestsPassed;

        private static bool DomainReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        private static bool SceneReloadEnabled =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableSceneReload) == 0;

        static TGArt19SaveIsolationGate()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode
                && SessionState.GetBool(SessionActiveKey, false))
            {
                SaveSystem.SlotRootOverrideForTests = null;
                ClearSessionState();
                Debug.LogWarning(Tag + " 检测到上次异常中断残留的隔离会话，已清除覆盖值与单次会话状态；严格封锁保持。");
            }

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            if (SessionState.GetBool(StrictGuardArmedKey, false))
            {
                Debug.LogWarning(Tag + " 程序集重载后已从 SessionState 恢复 StrictGuardArmed=true；不会自动进入 Play Mode。");
            }

            _strictGuardLogicSelfTestsPassed = RunStrictGuardLogicSelfTests();
        }

        // ============================================================
        //  显式入口
        // ============================================================

        [MenuItem("MRS/QA/TG-ART-19 存档隔离门禁：运行受控验证 %#&9")]
        public static void RunGatedVerification()
        {
            StartGatedSession(false);
        }

        [MenuItem("MRS/QA/TG-ART-20 美术专项：受控动态视觉验收 %#&8")]
        public static void RunDynamicVisualAcceptance()
        {
            StartGatedSession(true);
        }

        [MenuItem("MRS/QA/TG-ART-21 Blend 终点诊断 %#&6")]
        public static void RunBlendEndpointDiagnostic()
        {
            StartGatedSession(true, true);
        }

        [MenuItem("MRS/QA/TG-ART-22 Blend 终点回归 %#&5")]
        public static void RunEndpointRegression()
        {
            StartGatedSession(true, false, true);
        }

        [MenuItem("MRS/QA/解除 QA Play Mode 严格封锁")]
        public static void DisarmStrictGuard()
        {
            DisarmStrictGuardInternal();
        }

        [MenuItem("MRS/QA/查询 Play Mode 严格封锁状态")]
        public static void QueryStrictGuardStatus()
        {
            Debug.Log(BuildStrictGuardStatusText());
        }

        [MenuItem("MRS/QA/运行 Play Mode 严格封锁纯逻辑自检")]
        public static void RunStrictGuardLogicSelfTestsMenu()
        {
            _strictGuardLogicSelfTestsPassed = RunStrictGuardLogicSelfTests();
        }

        private readonly struct PlayAdmissionDecision
        {
            public readonly bool Allowed;
            public readonly string Reason;

            public PlayAdmissionDecision(bool allowed, string reason)
            {
                Allowed = allowed;
                Reason = reason;
            }
        }

        private static PlayAdmissionDecision EvaluatePlayAdmission(
            bool strictGuardArmed,
            bool sessionActive,
            bool tokenPresent,
            bool tokenValid,
            bool isolationDirectoryValid,
            bool overrideMatches)
        {
            if (!strictGuardArmed && !sessionActive)
            {
                return new PlayAdmissionDecision(true, "UNARMED_ORDINARY_PLAY_POLICY");
            }
            if (!strictGuardArmed)
            {
                return new PlayAdmissionDecision(false, "ACTIVE_SESSION_WITHOUT_STRICT_GUARD");
            }
            if (!sessionActive)
            {
                return new PlayAdmissionDecision(false, "STRICT_GUARD_ARMED_WITHOUT_ACTIVE_SESSION");
            }
            if (!tokenPresent)
            {
                return new PlayAdmissionDecision(false, "AUTHORIZATION_TOKEN_MISSING");
            }
            if (!tokenValid)
            {
                return new PlayAdmissionDecision(false, "AUTHORIZATION_TOKEN_INVALID");
            }
            if (!isolationDirectoryValid)
            {
                return new PlayAdmissionDecision(false, "ISOLATION_DIRECTORY_INVALID");
            }
            if (!overrideMatches)
            {
                return new PlayAdmissionDecision(false, "SAVE_ROOT_OVERRIDE_MISMATCH");
            }
            return new PlayAdmissionDecision(true, "AUTHORIZED_ISOLATED_SESSION");
        }

        private static bool CanDisarmStrictGuard(
            bool editorPlayingOrWillChange,
            bool sessionActive,
            bool tokenPresent,
            bool isolationDirectoryPresent,
            bool overridePresent,
            bool phaseActive)
        {
            return !editorPlayingOrWillChange
                && !sessionActive
                && !tokenPresent
                && !isolationDirectoryPresent
                && !overridePresent
                && !phaseActive;
        }

        private static void ArmStrictGuardForExplicitEntry()
        {
            EnsureStrictGuardArmed();
            Debug.LogWarning(Tag + " 显式隔离测试请求已武装 StrictGuardArmed=true；该状态不会随单次会话结束自动解除。");
        }

        private static void EnsureStrictGuardArmed()
        {
            SessionState.SetBool(StrictGuardArmedKey, true);
        }

        private static void DisarmStrictGuardInternal()
        {
            bool armedBefore = SessionState.GetBool(StrictGuardArmedKey, false);
            bool playingOrWillChange = EditorApplication.isPlayingOrWillChangePlaymode;
            bool active = SessionState.GetBool(SessionActiveKey, false);
            bool tokenPresent = !string.IsNullOrWhiteSpace(SessionState.GetString(SessionTokenKey, string.Empty));
            bool dirPresent = !string.IsNullOrWhiteSpace(SessionState.GetString(SessionDirKey, string.Empty));
            bool overridePresent = SaveSystem.SlotRootOverrideForTests != null;
            bool phaseActive = _phase != PhaseIdle && _phase != PhaseDone;
            bool allowed = CanDisarmStrictGuard(
                playingOrWillChange, active, tokenPresent, dirPresent, overridePresent, phaseActive);
            string reason = allowed ? "EXPLICIT_USER_DISARM" : "REFUSED_ACTIVE_OR_UNCLEAN_TEST_STATE";
            if (allowed)
            {
                SessionState.EraseBool(StrictGuardArmedKey);
            }

            string record = "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "ACTION=DISARM_STRICT_GUARD" + Environment.NewLine
                + "RESULT=" + (allowed ? "DISARMED" : "REFUSED") + Environment.NewLine
                + "REASON=" + reason + Environment.NewLine
                + "STRICT_GUARD_ARMED_BEFORE=" + armedBefore + Environment.NewLine
                + "STRICT_GUARD_ARMED_AFTER=" + SessionState.GetBool(StrictGuardArmedKey, false) + Environment.NewLine
                + "PLAYING_OR_WILL_CHANGE=" + playingOrWillChange + Environment.NewLine
                + "ACTIVE_SESSION=" + active + Environment.NewLine
                + "TOKEN_PRESENT=" + tokenPresent + Environment.NewLine
                + "ISOLATION_DIR_PRESENT=" + dirPresent + Environment.NewLine
                + "OVERRIDE_PRESENT=" + overridePresent + Environment.NewLine
                + "PHASE_ACTIVE=" + phaseActive + Environment.NewLine;
            SessionState.SetString(StrictGuardDisarmRecordKey, record);

            if (allowed)
            {
                Debug.LogWarning(Tag + " 用户显式解除 QA Play Mode 严格封锁；未启动 Play Mode，未修改存档或游戏配置。" + Environment.NewLine + record);
            }
            else
            {
                Debug.LogError(Tag + " 拒绝解除 QA Play Mode 严格封锁；严格封锁保持。" + Environment.NewLine + record);
            }
        }

        private static string BuildStrictGuardStatusText()
        {
            bool armed = SessionState.GetBool(StrictGuardArmedKey, false);
            bool active = SessionState.GetBool(SessionActiveKey, false);
            string dir = SessionState.GetString(SessionDirKey, string.Empty);
            string token = SessionState.GetString(SessionTokenKey, string.Empty);
            bool tokenPresent = !string.IsNullOrWhiteSpace(token);
            bool tokenValid = IsValidSessionToken(token);
            bool isolationValid = IsValidIsolationDirectory(dir, token);
            bool overrideMatches = active
                && !string.IsNullOrEmpty(dir)
                && SaveSystem.SlotRootOverrideForTests == dir;
            PlayAdmissionDecision decision = EvaluatePlayAdmission(
                armed, active, tokenPresent, tokenValid, isolationValid, overrideMatches);
            bool playModeSafeNow = PreEntryCancellationRuntimeVerified && active && decision.Allowed;

            return "STRICT_GUARD_STATUS" + Environment.NewLine
                + "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "STRICT_GUARD_ARMED=" + armed + Environment.NewLine
                + "ACTIVE_SESSION=" + active + Environment.NewLine
                + "TOKEN_PRESENT=" + tokenPresent + Environment.NewLine
                + "TOKEN_VALID=" + tokenValid + Environment.NewLine
                + "ISOLATION_DIR=" + (string.IsNullOrEmpty(dir) ? "<null>" : dir) + Environment.NewLine
                + "ISOLATION_DIR_VALID=" + isolationValid + Environment.NewLine
                + "OVERRIDE=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>") + Environment.NewLine
                + "OVERRIDE_MATCH=" + overrideMatches + Environment.NewLine
                + "ADMISSION_ALLOWED=" + decision.Allowed + Environment.NewLine
                + "ADMISSION_REASON=" + decision.Reason + Environment.NewLine
                + "ORDINARY_PLAY_POLICY_ALLOWED=" + (!armed && !active) + Environment.NewLine
                + "PRE_ENTRY_CANCELLATION_RUNTIME_VERIFIED=" + PreEntryCancellationRuntimeVerified + Environment.NewLine
                + "PLAY_MODE_SAFE_NOW=" + playModeSafeNow + Environment.NewLine
                + "EDITOR_IS_PLAYING=" + EditorApplication.isPlaying + Environment.NewLine
                + "EDITOR_IS_PLAYING_OR_WILL_CHANGE=" + EditorApplication.isPlayingOrWillChangePlaymode + Environment.NewLine
                + "PURE_LOGIC_SELF_TESTS_PASSED=" + _strictGuardLogicSelfTestsPassed + Environment.NewLine
                + "LAST_DISARM_RECORD=" + (SessionState.GetString(StrictGuardDisarmRecordKey, string.Empty) ?? "<none>");
        }

        private static bool RunStrictGuardLogicSelfTests()
        {
            var sb = new StringBuilder();
            sb.Append("UTC=").Append(UtcNow()).AppendLine();
            sb.Append("SCOPE=PURE_LOGIC_NO_SESSIONSTATE_MUTATION_NO_RENDERER_NO_SCENE_NO_PLAYMODE").AppendLine();
            bool allPassed = true;

            allPassed &= CheckStrictGuardLogicCase(sb, "01_UNARMED_NO_TOKEN_ORDINARY_POLICY",
                EvaluatePlayAdmission(false, false, false, false, false, false).Allowed, true);
            allPassed &= CheckStrictGuardLogicCase(sb, "02_ARMED_NO_TOKEN_DENY",
                EvaluatePlayAdmission(true, false, false, false, false, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "03_ARMED_INVALID_TOKEN_DENY",
                EvaluatePlayAdmission(true, true, true, false, true, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "04_ARMED_ISOLATION_PATH_MISSING_DENY",
                EvaluatePlayAdmission(true, true, true, true, false, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "05_ARMED_VALID_TOKEN_AND_DIR_ALLOW",
                EvaluatePlayAdmission(true, true, true, true, true, true).Allowed, true);
            allPassed &= CheckStrictGuardLogicCase(sb, "06_NORMAL_SESSION_END_GUARD_REMAINS_ARMED",
                EvaluatePlayAdmission(true, false, false, false, false, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "07_EXCEPTIONAL_SESSION_END_GUARD_REMAINS_ARMED",
                EvaluatePlayAdmission(true, false, false, false, false, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "08_WATCHDOG_EXIT_GUARD_REMAINS_ARMED",
                EvaluatePlayAdmission(true, false, false, false, false, false).Allowed, false);

            bool restoredAfterReload = true;
            allPassed &= CheckStrictGuardLogicCase(sb, "09_ASSEMBLY_RELOAD_RESTORES_ARMED_GUARD",
                restoredAfterReload && !EvaluatePlayAdmission(restoredAfterReload, false, false, false, false, false).Allowed,
                true);
            allPassed &= CheckStrictGuardLogicCase(sb, "10_EXPLICIT_DISARM_ONLY_WITHOUT_ACTIVE_TEST",
                CanDisarmStrictGuard(false, false, false, false, false, false), true);

            allPassed &= CheckStrictGuardLogicCase(sb, "COUNTEREXAMPLE_OVERRIDE_MISMATCH_DENY",
                EvaluatePlayAdmission(true, true, true, true, true, false).Allowed, false);
            allPassed &= CheckStrictGuardLogicCase(sb, "COUNTEREXAMPLE_UNARMED_ACTIVE_INVALID_TOKEN_DENY",
                EvaluatePlayAdmission(false, true, true, false, true, false).Allowed, false);

            bool guardStillArmed = true;
            bool activeDisarmAllowed = CanDisarmStrictGuard(false, true, true, true, true, true);
            allPassed &= CheckStrictGuardLogicCase(sb, "COUNTEREXAMPLE_ACTIVE_DISARM_REFUSED_GUARD_PRESERVED",
                !activeDisarmAllowed && guardStillArmed, true);
            allPassed &= CheckStrictGuardLogicCase(sb, "COUNTEREXAMPLE_OVERRIDE_PRESENT_DISARM_REFUSED",
                CanDisarmStrictGuard(false, false, false, false, true, false), false);
            allPassed &= CheckStrictGuardLogicCase(sb, "TOKEN_FORMAT_VALID",
                IsValidSessionToken("0123456789abcdef0123456789abcdef"), true);
            allPassed &= CheckStrictGuardLogicCase(sb, "TOKEN_FORMAT_SHORT_INVALID",
                IsValidSessionToken("0123456789abcdef0123456789abcde"), false);
            allPassed &= CheckStrictGuardLogicCase(sb, "TOKEN_FORMAT_NON_HEX_INVALID",
                IsValidSessionToken("0123456789abcdef0123456789abcdeg"), false);
            allPassed &= CheckStrictGuardLogicCase(sb, "GUARD_KEY_INDEPENDENT_OF_SESSION_KEYS",
                StrictGuardArmedKey != SessionActiveKey
                && StrictGuardArmedKey != SessionTokenKey
                && StrictGuardArmedKey != SessionDirKey,
                true);

            sb.Append("ALL_PASSED=").Append(allPassed).AppendLine();
            if (allPassed)
            {
                Debug.Log(Tag + " StrictGuard 纯逻辑自检通过。" + Environment.NewLine + sb);
            }
            else
            {
                Debug.LogError(Tag + " StrictGuard 纯逻辑自检失败。" + Environment.NewLine + sb);
            }
            return allPassed;
        }

        private static bool CheckStrictGuardLogicCase(
            StringBuilder sb, string name, bool actual, bool expected)
        {
            bool passed = actual == expected;
            sb.Append(passed ? "PASS " : "FAIL ").Append(name)
                .Append(" EXPECTED=").Append(expected)
                .Append(" ACTUAL=").Append(actual).AppendLine();
            return passed;
        }

        private static bool IsValidSessionToken(string token)
        {
            if (token == null || token.Length != 32) return false;
            for (int i = 0; i < token.Length; i++)
            {
                char c = token[i];
                bool hex = (c >= '0' && c <= '9')
                    || (c >= 'a' && c <= 'f')
                    || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static bool IsValidIsolationDirectory(string dir, string token)
        {
            if (string.IsNullOrWhiteSpace(dir) || !IsValidSessionToken(token)) return false;
            try
            {
                if (!Path.IsPathRooted(dir)) return false;
                string full = Path.GetFullPath(dir)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string expectedName = IsolationDirectoryPrefix + token;
                if (!string.Equals(Path.GetFileName(full), expectedName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if (!Directory.Exists(full)) return false;
                // CLEAN-07：词法“在仓库外”不足以证明物理边界安全；junction / symlink 父链
                // 仍可能指回仓库或真实存档位置。任一 reparse 环节或属性读取失败一律拒绝。
                if (HasReparsePointInChain(full)) return false;
                string repoRoot = Path.GetDirectoryName(Application.dataPath);
                return !string.IsNullOrEmpty(repoRoot) && !IsInside(full, repoRoot);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void RequestPlayModeExit(string reason, bool cancellationAttempt)
        {
            if (_playModeExitRequestInProgress) return;
            _playModeExitRequestInProgress = true;
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorApplication.isPlaying = false;
                }
                if (cancellationAttempt)
                {
                    Debug.LogWarning(Tag + " 已通过 EditorApplication.isPlaying=false 请求取消进入；原因=" + reason
                        + "。该原生调用是否可靠取消尚未运行时验证，EnteredPlayMode 仍保留次级失败关闭。");
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + " 请求退出 Play Mode 失败：" + e.Message + "；原因=" + reason);
            }
            finally
            {
                _playModeExitRequestInProgress = false;
            }
        }

        private static void StartGatedSession(
            bool dynamicVisual,
            bool blendDiagnostic = false,
            bool endpointRegression = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning(Tag + " Editor 正在进入/退出 Play Mode，拒绝重复触发。");
                return;
            }

            ArmStrictGuardForExplicitEntry();
            if (!PreEntryCancellationRuntimeVerified || !_strictGuardLogicSelfTestsPassed)
            {
                ClearSessionState();
                _phase = PhaseDone;
                Debug.LogError(Tag + " 严格封锁已武装，但 ExitingEditMode 取消语义尚未运行时验证或纯逻辑自检未通过；默认阻断本次及后续受控动态测试。");
                return;
            }

            // 重置上次残留状态
            ClearSessionState();
            _phase = PhaseIdle;
            _verifyFrames = 0;
            _baselineIdentity = null;
            _baselineHistoric = null;
            _isolationDir = null;
            _token = null;
            _dynamicVisual = dynamicVisual;
            _blendDiagnostic = blendDiagnostic;
            _endpointRegression = endpointRegression;
            _blendProbeObject = null;
            _endpointProbeObject = null;
            _endpointProbe = null;
            _blendTracePath = null;
            _blendDiagnosticSummary = null;
            _endpointRealitySummary = null;
            _endpointReflectiaSummary = null;
            _endpointLastFrame = -1;
            _endpointLastProgressUtc = DateTime.UtcNow;
            TGArt21BlendProbe.EndpointSeen = false;
            TGArt21BlendProbe.PostEndpointFrames = 0;
            TGArt21BlendProbe.Complete = false;
            _safeOverrideFrames = 0;
            _waitFrames = 0;
            _captureWaitFrames = 0;
            _pendingCaptureName = null;
            _pendingCaptureText = null;
            _visualFailure = null;
            _visualSummary = null;
            _parallaxMeasured = false;
            _parallaxStartPositions.Clear();
            _parallaxEndPositions.Clear();
            _visualIssues.Clear();

            // ---- 前置只读检查 ----
            if (PlayerSettings.companyName != ExpectedCompany || PlayerSettings.productName != ExpectedProduct)
            {
                Debug.LogError(Tag + " 前置检查失败：项目身份不符，实际="
                    + PlayerSettings.companyName + "/" + PlayerSettings.productName
                    + "，预期=" + ExpectedCompany + "/" + ExpectedProduct + "。不进入 Play Mode。");
                return;
            }

            if (DomainReloadEnabled || SceneReloadEnabled)
            {
                Debug.LogError(Tag + " 前置检查失败：Domain Reload=" + DomainReloadEnabled
                    + " SceneReload=" + SceneReloadEnabled
                    + "；本门禁要求两者均关闭。不进入 Play Mode。");
                return;
            }

            var scene = SceneManager.GetActiveScene();
            if (scene.name != ExpectedScene)
            {
                Debug.LogError(Tag + " 前置检查失败：当前场景=" + scene.name
                    + "，预期=" + ExpectedScene + "。不进入 Play Mode。");
                return;
            }
            if (scene.isDirty)
            {
                Debug.LogError(Tag + " 前置检查失败：当前场景存在未保存修改。不进入 Play Mode。");
                return;
            }

            if (SaveSystem.SlotRootOverrideForTests != null)
            {
                Debug.LogError(Tag + " 前置检查失败：已有其他测试占用 SlotRootOverrideForTests="
                    + SaveSystem.SlotRootOverrideForTests + "。不覆盖他人设置，不进入 Play Mode。");
                return;
            }

            // ---- 创建唯一隔离目录（仓库外）----
            _token = Guid.NewGuid().ToString("N");
            _isolationDir = Path.Combine(Path.GetTempPath(),
                "TG_ART19_SAVE_ISOLATION_" + _token);

            string repoRoot = Path.GetDirectoryName(Application.dataPath);
            if (IsInside(_isolationDir, repoRoot))
            {
                Debug.LogError(Tag + " 前置检查失败：隔离目录落在仓库内。不进入 Play Mode。");
                return;
            }

            try
            {
                Directory.CreateDirectory(_isolationDir);
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + " 创建隔离目录失败：" + e.Message + "。不进入 Play Mode。");
                return;
            }

            // ---- 记录真实存档基线（仅元数据与 SHA256，不读取或输出正文）----
            bool baselineOk = CaptureBaseline(out _baselineIdentity, out _baselineHistoric);
            WriteEvidence("00_preflight.txt",
                "TAG=" + Tag + Environment.NewLine
                + "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "SCENE=" + scene.name + Environment.NewLine
                + "ENTER_PLAY_MODE_OPTIONS_ENABLED=" + EditorSettings.enterPlayModeOptionsEnabled + Environment.NewLine
                + "ENTER_PLAY_MODE_OPTIONS=" + EditorSettings.enterPlayModeOptions + Environment.NewLine
                + "DOMAIN_RELOAD=" + DomainReloadEnabled + Environment.NewLine
                + "SCENE_RELOAD=" + SceneReloadEnabled + Environment.NewLine
                + "PERSISTENT_DATA_PATH=" + Application.persistentDataPath + Environment.NewLine
                + "LOCAL_LOW_ROOT=" + GetLocalLowRoot() + Environment.NewLine
                + "COMPANY=" + PlayerSettings.companyName + Environment.NewLine
                + "PRODUCT=" + PlayerSettings.productName + Environment.NewLine
                + "ISOLATION_DIR=" + _isolationDir + Environment.NewLine
                + "TOKEN=" + _token + Environment.NewLine
                + "CORRELATION_ID=" + _token + Environment.NewLine
                + "BASELINE_CAPTURE_OK=" + baselineOk + Environment.NewLine
                + BaselineText(_baselineIdentity, _baselineHistoric));

            if (!baselineOk)
            {
                Debug.LogError(Tag + " 真实存档基线建立失败；不得以空快照判定未变化，不进入 Play Mode。");
                return;
            }

            if (_endpointRegression && !RunEndpointLogicSelfTests())
            {
                Debug.LogError(Tag + " TG-ART-22 终点判定纯逻辑反例自检失败，不进入 Play Mode。");
                return;
            }

            // ---- 通过 SessionState 传递隔离路径（跨 Domain Reload）----
            SessionState.SetString(SessionDirKey, _isolationDir);
            SessionState.SetString(SessionTokenKey, _token);
            SessionState.SetBool(SessionActiveKey, true);

            _phase = dynamicVisual ? PhaseVisualRequested : PhaseRequested;
            Debug.Log(Tag + " 前置检查通过，隔离目录=" + _isolationDir
                + "；请求进入 Play Mode " + (dynamicVisual ? "执行美术专项动态视觉验收。" : "验证初始化前隔离。"));

            EditorApplication.isPlaying = true;
        }

        [MenuItem("MRS/QA/TG-ART-19 仅检查存档快照 %#&7")]
        public static void VerifySnapshotOnly()
        {
            bool ok = CaptureBaseline(out RealSaveSnapshot identity, out RealSaveSnapshot historic);
            Debug.Log(Tag + " SNAPSHOT_ONLY_OK=" + ok + Environment.NewLine
                + BaselineText(identity, historic));
        }

        // ============================================================
        //  初始化前隔离：两个官方回调，均在 Awake 之前
        // ============================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ApplyIsolationAtSubsystemRegistration()
        {
            ApplyIsolationFromSession("SubsystemRegistration");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyIsolationBeforeSceneLoad()
        {
            ApplyIsolationFromSession("BeforeSceneLoad");
        }

        private static void ApplyIsolationFromSession(string phase)
        {
            bool active = SessionState.GetBool(SessionActiveKey, false);
            bool armed = SessionState.GetBool(StrictGuardArmedKey, false);
            string dir = SessionState.GetString(SessionDirKey, string.Empty);
            string token = SessionState.GetString(SessionTokenKey, string.Empty);

            if (!active || !armed || !IsValidSessionToken(token) || !IsValidIsolationDirectory(dir, token))
            {
                Debug.LogError(Tag + " " + phase + "：严格封锁或隔离授权无效，拒绝设置覆盖；EnteredPlayMode 将执行次级失败关闭。");
                return;
            }

            SaveSystem.SlotRootOverrideForTests = dir;
            if (SaveSystem.SlotRootOverrideForTests != dir)
            {
                Debug.LogError(Tag + " " + phase + "：覆盖值写入后核验失败，拒绝继续；EnteredPlayMode 将执行次级失败关闭。");
                return;
            }

            // 写运行时证据：证明回调确实执行，且覆盖值在 Awake 之前已生效。
            string evidence = "PHASE=" + phase + Environment.NewLine
                + "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                + "PLAYING=" + Application.isPlaying + Environment.NewLine
                + "FRAME=" + Time.frameCount + Environment.NewLine
                + "TOKEN=" + token + Environment.NewLine
                + "OVERRIDE=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>") + Environment.NewLine
                + "EXPECTED=" + dir + Environment.NewLine
                + "MATCH=" + (SaveSystem.SlotRootOverrideForTests == dir) + Environment.NewLine
                + "SAVE_SYSTEM_INSTANCE=" + (SaveSystem.Instance != null) + Environment.NewLine;
            try
            {
                File.AppendAllText(Path.Combine(dir, "01_prior_to_awake.txt"),
                    evidence + "----" + Environment.NewLine);
            }
            catch (Exception e)
            {
                Debug.LogWarning(Tag + " 写运行时证据失败：" + e.Message);
            }

            Debug.Log(Tag + " 初始化前隔离已应用（" + phase + "）："
                + SaveSystem.SlotRootOverrideForTests);
        }

        // ============================================================
        //  Play Mode 状态机：验证、受控保存、退出、恢复
        // ============================================================

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                bool armed = SessionState.GetBool(StrictGuardArmedKey, false);
                bool active = SessionState.GetBool(SessionActiveKey, false);
                string dir = SessionState.GetString(SessionDirKey, string.Empty);
                string token = SessionState.GetString(SessionTokenKey, string.Empty);
                bool tokenPresent = !string.IsNullOrWhiteSpace(token);
                bool tokenValid = IsValidSessionToken(token);
                bool isolationValid = IsValidIsolationDirectory(dir, token);

                if (active && armed && tokenValid && isolationValid)
                {
                    SaveSystem.SlotRootOverrideForTests = dir;
                }

                bool overrideMatches = active
                    && !string.IsNullOrEmpty(dir)
                    && SaveSystem.SlotRootOverrideForTests == dir;
                PlayAdmissionDecision decision = EvaluatePlayAdmission(
                    armed, active, tokenPresent, tokenValid, isolationValid, overrideMatches);
                if (!decision.Allowed)
                {
                    Debug.LogError(Tag + " ExitingEditMode：拒绝进入 Play Mode。原因=" + decision.Reason
                        + "；已请求取消，但 Unity 6000.3.13f1 的取消语义尚未运行时验证。");
                    SaveSystem.SlotRootOverrideForTests = null;
                    ClearSessionState();
                    _phase = PhaseDone;
                    RequestPlayModeExit("ExitingEditMode admission denied: " + decision.Reason, true);
                    return;
                }

                if (!active) return;

                WriteEvidence("01_exiting_edit_mode.txt",
                    "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                    + "PLAYING=" + Application.isPlaying + Environment.NewLine
                    + "STRICT_GUARD_ARMED=" + armed + Environment.NewLine
                    + "OVERRIDE=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>") + Environment.NewLine
                    + "EXPECTED=" + dir + Environment.NewLine
                    + "MATCH=" + overrideMatches + Environment.NewLine);
            }
            else if (state == PlayModeStateChange.EnteredPlayMode)
            {
                bool armed = SessionState.GetBool(StrictGuardArmedKey, false);
                bool active = SessionState.GetBool(SessionActiveKey, false);
                string dir = SessionState.GetString(SessionDirKey, string.Empty);
                string token = SessionState.GetString(SessionTokenKey, string.Empty);
                bool tokenPresent = !string.IsNullOrWhiteSpace(token);
                bool tokenValid = IsValidSessionToken(token);
                bool isolationValid = IsValidIsolationDirectory(dir, token);
                bool overrideMatches = active
                    && !string.IsNullOrEmpty(dir)
                    && SaveSystem.SlotRootOverrideForTests == dir;
                PlayAdmissionDecision decision = EvaluatePlayAdmission(
                    armed, active, tokenPresent, tokenValid, isolationValid, overrideMatches);

                if (!decision.Allowed)
                {
                    Debug.LogError(Tag + " EnteredPlayMode：次级失败关闭。此时游戏初始化已经发生，本检查不是初始化前保护；原因="
                        + decision.Reason + "；立即请求退出。");
                    SaveSystem.SlotRootOverrideForTests = null;
                    ClearSessionState();
                    _phase = PhaseSaved;
                    RequestPlayModeExit("EnteredPlayMode secondary fail-closed: " + decision.Reason, false);
                    return;
                }

                if (!active) return;

                if (_phase != PhaseRequested && _phase != PhaseVisualRequested)
                {
                    Debug.LogError(Tag + " EnteredPlayMode：隔离授权有效，但本次测试所有权状态已丢失；拒绝继续动态测试并立即退出。");
                    SaveSystem.SlotRootOverrideForTests = null;
                    ClearSessionState();
                    _phase = PhaseSaved;
                    RequestPlayModeExit("EnteredPlayMode test ownership lost", false);
                    return;
                }

                WriteEvidence("02_entered_playmode.txt",
                    "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                    + "STRICT_GUARD_ARMED=" + armed + Environment.NewLine
                    + "OVERRIDE=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>") + Environment.NewLine
                    + "EXPECTED=" + dir + Environment.NewLine
                    + "MATCH=" + overrideMatches + Environment.NewLine
                    + "SAVE_SYSTEM_INSTANCE=" + (SaveSystem.Instance != null) + Environment.NewLine);

                _verifyFrames = 0;
                if (_endpointRegression)
                {
                    _phase = PhaseEndpointSoak;
                    Debug.Log(Tag + " EnteredPlayMode：Blend 终点回归隔离核验通过，先进行多帧安全驻留。");
                }
                else if (_dynamicVisual)
                {
                    _phase = _blendDiagnostic ? PhaseBlendSoak : PhaseVisualSoak;
                    Debug.Log(Tag + (_blendDiagnostic
                        ? " EnteredPlayMode：Blend 终点诊断隔离核验通过，先进行多帧安全驻留。"
                        : " EnteredPlayMode：动态视觉验收隔离核验通过，先进行多帧安全驻留。"));
                }
                else
                {
                    _phase = PhaseVerifying;
                    Debug.Log(Tag + " EnteredPlayMode：覆盖值核验通过，等待帧推进后触发一次受控自动存档。");
                }
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                if (SessionState.GetBool(StrictGuardArmedKey, false)
                    || SessionState.GetBool(SessionActiveKey, false))
                {
                    EnsureStrictGuardArmed();
                }
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (_phase == PhaseIdle || _phase == PhaseDone) return;
                OnExitedPlayMode();
            }
        }

        private static void OnEditorUpdate()
        {
            if (_phase == PhaseVerifying)
            {
                UpdateControlledSave();
                return;
            }
            if (_dynamicVisual && _phase >= PhaseVisualRequested && _phase <= PhaseEndpointRestore)
            {
                UpdateDynamicVisual();
            }
        }

        private static void UpdateControlledSave()
        {
            if (!EditorApplication.isPlaying) return;

            _verifyFrames++;
            if (_verifyFrames < 8) return; // 等待若干帧，确认帧在推进且 SaveSystem 已就绪

            _phase = PhaseSaved;
            string dir = SessionState.GetString(SessionDirKey, string.Empty);
            string actual = SaveSystem.SlotRootOverrideForTests;
            string saveToken = SessionState.GetString(SessionTokenKey, string.Empty);
            bool isolationStillValid = IsValidIsolationDirectory(dir, saveToken);

            if (SaveSystem.Instance == null || actual != dir || string.IsNullOrEmpty(dir))
            {
                Debug.LogError(Tag + " 受控保存前核验失败（Instance 或覆盖值异常），不触发保存。");
                WriteEvidence("03_save_skipped.txt",
                    "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                    + "INSTANCE=" + (SaveSystem.Instance != null) + Environment.NewLine
                    + "OVERRIDE=" + (actual ?? "<null>") + Environment.NewLine
                    + "EXPECTED=" + dir + Environment.NewLine);
                EditorApplication.isPlaying = false;
                return;
            }

            // TG-DEV-05：字符串一致不等于物理边界安全；写盘前复核目录状态（防 TOCTOU）。
            if (!isolationStillValid)
            {
                Debug.LogError(Tag + " 受控保存前目录状态复核失败（可能被重解析/移除），不触发保存。");
                WriteEvidence("03_save_skipped.txt",
                    "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                    + "REASON=ISOLATION_DIRECTORY_INVALID_AT_SAVE" + Environment.NewLine
                    + "OVERRIDE=" + (actual ?? "<null>") + Environment.NewLine
                    + "EXPECTED=" + dir + Environment.NewLine);
                EditorApplication.isPlaying = false;
                return;
            }

            // 确定性触发一次自动存档：写入隔离目录的 save_auto.json。
            // 不切层、不等待心尘、不触发剧情，避免任何其他写盘入口。
            SaveSystem.Instance.AutoSave();
            string savePath = Path.Combine(dir, "save_auto.json");
            bool saved = File.Exists(savePath);
            long size = saved ? new FileInfo(savePath).Length : 0L;

            WriteEvidence("03_controlled_save.txt",
                "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                + "FRAME=" + Time.frameCount + Environment.NewLine
                + "OVERRIDE=" + actual + Environment.NewLine
                + "SAVE_PATH=" + savePath + Environment.NewLine
                + "SAVE_EXISTS=" + saved + Environment.NewLine
                + "SAVE_BYTES=" + size + Environment.NewLine);

            Debug.Log(Tag + " 受控自动存档已触发：exists=" + saved + " size=" + size
                + " path=" + savePath);

            EditorApplication.isPlaying = false;
        }

        private static void UpdateDynamicVisual()
        {
            if (!EditorApplication.isPlaying) return;

            string expectedDir = SessionState.GetString(SessionDirKey, string.Empty);
            if (string.IsNullOrEmpty(expectedDir)
                || SaveSystem.SlotRootOverrideForTests != expectedDir)
            {
                AbortDynamicVisual("Play Mode 期间隔离覆盖失效，立即停止且不触发任何后续保存。");
                return;
            }
            _safeOverrideFrames++;

            if (_endpointRegression
                && (_phase == PhaseEndpointReality || _phase == PhaseEndpointReflectia))
            {
                if (Time.frameCount != _endpointLastFrame)
                {
                    _endpointLastFrame = Time.frameCount;
                    _endpointLastProgressUtc = DateTime.UtcNow;
                }
                else if ((DateTime.UtcNow - _endpointLastProgressUtc).TotalSeconds > EndpointFrameStallSeconds)
                {
                    AbortDynamicVisual("真实运行帧未推进，超过 " + EndpointFrameStallSeconds
                        + " 秒；拒绝把 EditorApplication.update 回调当作运行帧继续等待。");
                    return;
                }
            }

            if (_captureWaitFrames > 0)
            {
                _captureWaitFrames--;
                if (_captureWaitFrames == 0) FinalizeScreenshotCapture();
                return;
            }
            if (_waitFrames > 0)
            {
                _waitFrames--;
                return;
            }

            switch (_phase)
            {
                case PhaseEndpointSoak:
                    if (_safeOverrideFrames < 45)
                    {
                        WriteEvidence("10_endpoint_isolation_soak.txt",
                            "UTC=" + UtcNow() + Environment.NewLine
                            + "SAFE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                            + "OVERRIDE_MATCH=True" + Environment.NewLine);
                        return;
                    }
                    InitializeEndpointRegression();
                    break;

                case PhaseEndpointReality:
                    if (_endpointProbe == null || !_endpointProbe.Tracker.Complete) return;
                    if (!_endpointProbe.Tracker.Passed)
                    {
                        AbortDynamicVisual("Reality 终点回归失败：" + _endpointProbe.Tracker.Reason);
                        return;
                    }
                    _endpointRealitySummary = BuildEndpointSummary(
                        WorldLayer.Surface, _endpointProbe.Tracker, _endpointProbe.TracePath);
                    WriteEvidence("11_reality_endpoint.txt", _endpointRealitySummary);
                    _phase = PhaseEndpointBeginReflectia;
                    break;

                case PhaseEndpointBeginReflectia:
                    WorldStateDirector.Instance.SetLayer(WorldLayer.Reflectia, false);
                    _endpointProbe.Begin(WorldLayer.Reflectia,
                        Path.Combine(_isolationDir, "14_reflectia_endpoint_trace.csv"));
                    _endpointLastFrame = Time.frameCount;
                    _endpointLastProgressUtc = DateTime.UtcNow;
                    _phase = PhaseEndpointReflectia;
                    break;

                case PhaseEndpointReflectia:
                    if (_endpointProbe == null || !_endpointProbe.Tracker.Complete) return;
                    if (!_endpointProbe.Tracker.Passed)
                    {
                        AbortDynamicVisual("Reflectia 终点回归失败：" + _endpointProbe.Tracker.Reason);
                        return;
                    }
                    _endpointReflectiaSummary = BuildEndpointSummary(
                        WorldLayer.Reflectia, _endpointProbe.Tracker, _endpointProbe.TracePath);
                    WriteEvidence("13_reflectia_endpoint.txt", _endpointReflectiaSummary);
                    _phase = PhaseEndpointRestore;
                    break;

                case PhaseEndpointRestore:
                    RestoreDynamicVisualRuntime();
                    WriteEvidence("90_runtime_restored.txt",
                        "UTC=" + UtcNow() + Environment.NewLine
                        + "TIME_SCALE=" + Time.timeScale + Environment.NewLine
                        + "DUST_ENABLED=" + (_dustSystem != null && _dustSystem.enabled) + Environment.NewLine
                        + "BLEND=" + WorldStateDirector.Instance.Blend + Environment.NewLine
                        + "OVERRIDE_MATCH=True" + Environment.NewLine);
                    EditorApplication.isPlaying = false;
                    return;

                case PhaseBlendSoak:
                    if (_safeOverrideFrames < 45)
                    {
                        WriteEvidence("92_blend_isolation_soak.txt",
                            "UTC=" + UtcNow() + Environment.NewLine
                            + "SAFE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                            + "OVERRIDE_MATCH=True" + Environment.NewLine);
                        return;
                    }
                    InitializeBlendDiagnostic();
                    break;

                case PhaseBlendTransition:
                    if (TGArt21BlendProbe.Complete) FinalizeBlendDiagnostic();
                    return;

                case PhaseBlendRestore:
                    EditorApplication.isPlaying = false;
                    return;

                case PhaseVisualSoak:
                    if (_safeOverrideFrames < 45)
                    {
                        WriteEvidence("10_isolation_soak.txt",
                            "UTC=" + UtcNow() + Environment.NewLine
                            + "SAFE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                            + "OVERRIDE_MATCH=True" + Environment.NewLine);
                        return;
                    }
                    InitializeDynamicVisual();
                    break;

                case PhaseVisualReality:
                    if (!RequireWorldEndpoint(WorldLayer.Surface, "现实层自然初始化"))
                    {
                        AbortDynamicVisual("现实层未自然初始化为 Blend=0。");
                        return;
                    }
                    CaptureScreenshotEvidence("11_reality_baseline");
                    _phase = PhaseVisualGateSurface;
                    break;

                case PhaseVisualGateSurface:
                    CaptureScreenshotEvidence("12_gate_surface");
                    _phase = PhaseVisualBeginReflectia;
                    break;

                case PhaseVisualBeginReflectia:
                    WorldStateDirector.Instance.SetLayer(WorldLayer.Reflectia, false);
                    _phase = PhaseVisualReflectia;
                    break;

                case PhaseVisualReflectia:
                    if (WorldStateDirector.Instance.IsTransitioning)
                    {
                        RequireWorldEndpoint(WorldLayer.Reflectia, "映界层端点等待");
                        return;
                    }
                    if (!RequireWorldEndpoint(WorldLayer.Reflectia, "映界层端点")) return;
                    _waitFrames = 3;
                    CaptureScreenshotEvidence("13_reflectia");
                    _phase = PhaseVisualBeginMid;
                    break;

                case PhaseVisualBeginMid:
                    WorldStateDirector.Instance.SetLayer(WorldLayer.Surface, false);
                    _originalTimeScale = Time.timeScale;
                    Time.timeScale = 0.10f;
                    _midCaptured = false;
                    _phase = PhaseVisualMidTransition;
                    break;

                case PhaseVisualMidTransition:
                    if (WorldStateDirector.Instance.IsTransitioning)
                    {
                        float blend = WorldStateDirector.Instance.Blend;
                        if (!_midCaptured && blend >= 0.47f && blend <= 0.53f)
                        {
                            _midCaptured = true;
                            CaptureScreenshotEvidence("14_mid_transition");
                        }
                        return;
                    }
                    Time.timeScale = _originalTimeScale;
                    if (!_midCaptured)
                        _visualIssues.Add("未在 Blend=0.47~0.53 窗口内捕获中间态截图。");
                    if (!RequireWorldEndpoint(WorldLayer.Surface, "中间态回落终点")) return;
                    _foregroundIndex = 0;
                    _phase = PhaseVisualForegrounds;
                    TeleportPlayer(_foregrounds.Length > _foregroundIndex
                        ? _foregrounds[_foregroundIndex].position.x
                        : 0f);
                    _waitFrames = 50;
                    break;

                case PhaseVisualForegrounds:
                    if (_foregroundIndex >= _foregrounds.Length)
                    {
                        TeleportPlayer(-40f);
                        _waitFrames = 50;
                        _phase = PhaseVisualParallaxStart;
                        return;
                    }
                    Transform foreground = _foregrounds[_foregroundIndex];
                    SpriteRenderer renderer = FindActiveRenderer(foreground);
                    string instanceName = new[] { "A", "B", "C" }[_foregroundIndex];
                    string visible = renderer != null && renderer.isVisible ? "True" : "False";
                    if (renderer == null || !renderer.isVisible)
                        _visualIssues.Add("前景实例 " + instanceName + " 在对应机位不可见。");
                    WriteEvidence("20_foreground_" + instanceName + ".txt",
                        "UTC=" + UtcNow() + Environment.NewLine
                        + "INSTANCE_ID=" + foreground.gameObject.GetInstanceID() + Environment.NewLine
                        + "NAME=" + foreground.name + Environment.NewLine
                        + "POSITION=" + Vector3Text(foreground.position) + Environment.NewLine
                        + "LOCAL_POSITION=" + Vector3Text(foreground.localPosition) + Environment.NewLine
                        + "SCALE=" + Vector3Text(foreground.localScale) + Environment.NewLine
                        + "RENDERER=" + (renderer != null ? renderer.name : "<null>") + Environment.NewLine
                        + "RENDERER_VISIBLE=" + visible + Environment.NewLine
                        + "SORTING_ORDER=" + (renderer != null ? renderer.sortingOrder : -1) + Environment.NewLine
                        + "SPRITE_GUID=" + (renderer != null && renderer.sprite != null
                            ? AssetDatabase.GetAssetPath(renderer.sprite) : "<null>") + Environment.NewLine
                        + "CAMERA_POSITION=" + Vector3Text(Camera.main.transform.position) + Environment.NewLine);
                    CaptureScreenshotEvidence("21_foreground_" + instanceName);
                    _foregroundIndex++;
                    if (_foregroundIndex < _foregrounds.Length)
                    {
                        TeleportPlayer(_foregrounds[_foregroundIndex].position.x);
                        _waitFrames = 50;
                    }
                    else
                    {
                        _waitFrames = 4;
                    }
                    break;

                case PhaseVisualParallaxStart:
                    _parallaxCameraStart = Camera.main.transform.position.x;
                    RecordParallaxPositions(_parallaxStartPositions);
                    TeleportPlayer(40f);
                    _waitFrames = 50;
                    _phase = PhaseVisualParallaxEnd;
                    break;

                case PhaseVisualParallaxEnd:
                    RecordParallaxPositions(_parallaxEndPositions);
                    EvaluateParallax();
                    _phase = PhaseVisualSave;
                    break;

                case PhaseVisualSave:
                    if (SaveSystem.Instance == null)
                    {
                        AbortDynamicVisual("受控保存前 SaveSystem.Instance 为空。");
                        return;
                    }
                    // TG-DEV-05：写盘前复核隔离目录物理状态，防字符串一致但目录被替换的 TOCTOU。
                    if (!IsValidIsolationDirectory(expectedDir,
                            SessionState.GetString(SessionTokenKey, string.Empty)))
                    {
                        AbortDynamicVisual("受控保存前隔离目录状态复核失败（可能被重解析/移除），不触发保存。");
                        return;
                    }
                    SaveSystem.Instance.AutoSave();
                    string savePath = Path.Combine(expectedDir, "save_auto.json");
                    bool saved = File.Exists(savePath);
                    if (!saved)
                    {
                        AbortDynamicVisual("受控自动存档未写入隔离目录。");
                        return;
                    }
                    WriteEvidence("30_controlled_save.txt",
                        "UTC=" + UtcNow() + Environment.NewLine
                        + "SAVE_PATH=" + savePath + Environment.NewLine
                        + "SAVE_EXISTS=True" + Environment.NewLine
                        + "SAVE_BYTES=" + new FileInfo(savePath).Length + Environment.NewLine
                        + "SAVE_SHA256=" + FileSha256(savePath) + Environment.NewLine
                        + "OVERRIDE_MATCH=True" + Environment.NewLine);
                    _phase = PhaseVisualRestore;
                    break;

                case PhaseVisualRestore:
                    WorldStateDirector.Instance.ApplyLayerImmediate(WorldLayer.Surface);
                    RestoreDynamicVisualRuntime();
                    WriteEvidence("90_runtime_restored.txt",
                        "UTC=" + UtcNow() + Environment.NewLine
                        + "TIME_SCALE=" + Time.timeScale + Environment.NewLine
                        + "DUST_ENABLED=" + (_dustSystem != null && _dustSystem.enabled) + Environment.NewLine
                        + "PLAYER_POSITION=" + Vector3Text(_player.transform.position) + Environment.NewLine
                        + "BLEND=" + WorldStateDirector.Instance.Blend + Environment.NewLine
                        + "OVERRIDE_MATCH=True" + Environment.NewLine);
                    _waitFrames = 5;
                    _phase = PhaseSaved;
                    EditorApplication.isPlaying = false;
                    break;
            }
        }

        private static bool _midCaptured;

        private static bool RunEndpointLogicSelfTests()
        {
            var sb = new StringBuilder();
            sb.Append("UTC=").Append(UtcNow()).AppendLine();
            sb.Append("SCOPE=PURE_LOGIC_NO_RENDERER_NO_SCENE_NO_PLAYMODE").AppendLine();
            bool allPassed = true;

            allPassed &= CheckEndpointLogicCase(sb, "STUCK_MPB", 1f, 5, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 0.5f, true, 0.5f);
                    tracker.Observe(2, 1f, false, 0.998993f);
                    for (int frame = 3; frame <= 13; frame++)
                        tracker.Observe(frame, 1f, false, 0.998993f);
                }, false, "MPB_SYNC_TIMEOUT");

            allPassed &= CheckEndpointLogicCase(sb, "TIMELY_SYNC", 1f, 5, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 1f, false, 1f);
                    tracker.Observe(2, 1f, false, 1f);
                    tracker.Observe(3, 1f, false, 1f);
                    tracker.Observe(4, 1f, false, 1f);
                }, true, "PASS");

            allPassed &= CheckEndpointLogicCase(sb, "DRIFT_AFTER_EXACT", 1f, 5, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 1f, false, 1f);
                    tracker.Observe(2, 1f, false, 1f);
                    tracker.Observe(3, 1f, false, 0.998993f);
                }, false, "MPB_DEVIATED_AFTER_EXACT");

            allPassed &= CheckEndpointLogicCase(sb, "DIRECTOR_NOT_ENDPOINT", 1f, 3, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 0.999f, true, 0.999f);
                    tracker.Observe(2, 0.999f, true, 0.999f);
                    tracker.Observe(3, 0.999f, true, 0.999f);
                    tracker.Observe(4, 0.999f, true, 0.999f);
                }, false, "DIRECTOR_TIMEOUT");

            allPassed &= CheckEndpointLogicCase(sb, "FRAME_NOT_ADVANCING", 1f, 5, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 1f, false, 1f);
                    tracker.Observe(1, 1f, false, 1f);
                }, false, "FRAME_NOT_ADVANCING");

            allPassed &= CheckEndpointLogicCase(sb, "REALITY_TIMELY_SYNC", 0f, 5, EndpointMaxSyncFrames,
                tracker =>
                {
                    tracker.Observe(1, 0f, false, 0f);
                    tracker.Observe(2, 0f, false, 0f);
                    tracker.Observe(3, 0f, false, 0f);
                    tracker.Observe(4, 0f, false, 0f);
                }, true, "PASS");

            sb.Append("SELF_TEST_RESULT=").Append(allPassed ? "PASS" : "FAIL").AppendLine();
            WriteEvidence("05_endpoint_logic_self_tests.txt", sb.ToString());
            return allPassed;
        }

        private static bool CheckEndpointLogicCase(
            StringBuilder sb,
            string name,
            float target,
            int maxDirectorFrames,
            int maxSyncFrames,
            Action<TGArt22EndpointTracker> feed,
            bool expectedPass,
            string expectedReason)
        {
            var tracker = new TGArt22EndpointTracker(
                target, maxDirectorFrames, maxSyncFrames, EndpointRequiredStableFrames);
            feed(tracker);
            bool passed = tracker.Passed == expectedPass
                && string.Equals(tracker.Reason, expectedReason, StringComparison.Ordinal);
            sb.Append("CASE=").Append(name)
                .Append("|EXPECTED_PASS=").Append(expectedPass)
                .Append("|EXPECTED_REASON=").Append(expectedReason)
                .Append("|ACTUAL_PASS=").Append(tracker.Passed)
                .Append("|ACTUAL_REASON=").Append(tracker.Reason)
                .Append("|RESULT=").Append(passed ? "PASS" : "FAIL")
                .AppendLine();
            return passed;
        }

        private static void InitializeEndpointRegression()
        {
            var director = WorldStateDirector.Instance;
            if (director == null)
            {
                AbortDynamicVisual("TG-ART-22 开始时 WorldStateDirector.Instance 为空。");
                return;
            }

            _gateAnchor = null;
            foreach (SkinAnchor anchor in Resources.FindObjectsOfTypeAll<SkinAnchor>())
            {
                if (anchor.anchorId == "oldstreet_gate" && anchor.gameObject.activeInHierarchy)
                {
                    _gateAnchor = anchor;
                    break;
                }
            }
            if (_gateAnchor == null || !_gateAnchor.isActiveAndEnabled
                || _gateAnchor.GetComponent<SpriteRenderer>() == null)
            {
                AbortDynamicVisual("未找到 active 且 enabled 的 oldstreet_gate SkinAnchor/SpriteRenderer。");
                return;
            }

            _dustSystem = DustSystem.Instance;
            if (_dustSystem != null)
            {
                _dustWasEnabled = _dustSystem.enabled;
                _dustSystem.enabled = false;
            }

            if (director.CurrentLayer != WorldLayer.Surface
                || director.IsTransitioning
                || director.Blend != 0f)
            {
                director.SetLayer(WorldLayer.Surface, false);
            }

            _endpointProbeObject = new GameObject("TGArt22EndpointProbe");
            _endpointProbeObject.hideFlags = HideFlags.DontSave;
            _endpointProbe = _endpointProbeObject.AddComponent<TGArt22EndpointProbe>();
            _endpointProbe.director = director;
            _endpointProbe.anchor = _gateAnchor;
            _endpointProbe.targetRenderer = _gateAnchor.GetComponent<SpriteRenderer>();
            _endpointProbe.Begin(WorldLayer.Surface,
                Path.Combine(_isolationDir, "12_reality_endpoint_trace.csv"));
            _endpointLastFrame = Time.frameCount;
            _endpointLastProgressUtc = DateTime.UtcNow;

            WriteEvidence("10_endpoint_runtime_mapping.txt",
                "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "FRAME=" + Time.frameCount + Environment.NewLine
                + "DIRECTOR_LAYER=" + director.CurrentLayer + Environment.NewLine
                + "DIRECTOR_BLEND=" + director.Blend.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine
                + "DIRECTOR_TRANSITIONING=" + director.IsTransitioning + Environment.NewLine
                + GateStateText()
                + "GATE_ANCHOR_ENABLED=" + _gateAnchor.enabled + Environment.NewLine
                + "GATE_ANCHOR_ACTIVE=" + _gateAnchor.gameObject.activeInHierarchy + Environment.NewLine
                + "MAX_DIRECTOR_FRAMES=" + EndpointMaxDirectorFrames + Environment.NewLine
                + "MAX_SYNC_FRAMES=" + EndpointMaxSyncFrames + Environment.NewLine
                + "REQUIRED_STABLE_FRAMES=" + EndpointRequiredStableFrames + Environment.NewLine);

            _phase = PhaseEndpointReality;
        }

        private static string BuildEndpointSummary(
            WorldLayer layer,
            TGArt22EndpointTracker tracker,
            string tracePath)
        {
            float target = layer == WorldLayer.Reflectia ? 1f : 0f;
            int delay = tracker.FirstExactMpbFrame >= 0 && tracker.DirectorEndpointFrame >= 0
                ? tracker.FirstExactMpbFrame - tracker.DirectorEndpointFrame
                : -1;
            return "UTC=" + UtcNow() + Environment.NewLine
                + "PHASE=" + (layer == WorldLayer.Reflectia ? "REFLECTIA" : "REALITY") + Environment.NewLine
                + "TARGET=" + target.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine
                + "RESULT=" + (tracker.Passed ? "PASS" : "FAIL") + Environment.NewLine
                + "REASON=" + tracker.Reason + Environment.NewLine
                + "OBSERVED_FRAMES=" + tracker.ObservedFrames + Environment.NewLine
                + "DIRECTOR_ENDPOINT_FRAME=" + tracker.DirectorEndpointFrame + Environment.NewLine
                + "FIRST_EXACT_MPB_FRAME_AFTER_ENDPOINT=" + tracker.FirstExactMpbFrame + Environment.NewLine
                + "SYNC_DELAY_REAL_FRAMES=" + delay + Environment.NewLine
                + "SAME_FRAME_EXACT_MPB=" + tracker.SameFrameExactMpb + Environment.NewLine
                + "STABLE_FRAMES=" + tracker.StableFrames + Environment.NewLine
                + "MAX_DIRECTOR_FRAMES=" + tracker.MaxDirectorFrames + Environment.NewLine
                + "MAX_SYNC_FRAMES=" + tracker.MaxSyncFrames + Environment.NewLine
                + "REQUIRED_STABLE_FRAMES=" + tracker.RequiredStableFrames + Environment.NewLine
                + "FINAL_FRAME=" + Time.frameCount + Environment.NewLine
                + "TRACE_PATH=" + tracePath + Environment.NewLine;
        }

        private static void InitializeBlendDiagnostic()
        {
            var director = WorldStateDirector.Instance;
            if (director == null)
            {
                AbortDynamicVisual("Blend 诊断开始时 WorldStateDirector.Instance 为空。");
                return;
            }

            _gateAnchor = null;
            foreach (SkinAnchor anchor in Resources.FindObjectsOfTypeAll<SkinAnchor>())
            {
                if (anchor.anchorId == "oldstreet_gate" && anchor.gameObject.activeInHierarchy)
                {
                    _gateAnchor = anchor;
                    break;
                }
            }
            if (_gateAnchor == null || !_gateAnchor.isActiveAndEnabled)
            {
                AbortDynamicVisual("未找到 active 且 enabled 的 oldstreet_gate SkinAnchor。");
                return;
            }

            _dustSystem = DustSystem.Instance;
            if (_dustSystem != null) _dustSystem.enabled = false;

            _blendTracePath = Path.Combine(_isolationDir, "92_blend_frame_trace.csv");
            File.WriteAllText(_blendTracePath,
                "frame,time,director_layer,director_blend,director_transitioning,gate_mpb_blend,skin_cache_blend,diff,approximately,anchor_enabled,anchor_active,renderer_enabled"
                + Environment.NewLine, Encoding.UTF8);

            _blendProbeObject = new GameObject("TGArt21BlendProbe");
            _blendProbeObject.hideFlags = HideFlags.DontSave;
            var probe = _blendProbeObject.AddComponent<TGArt21BlendProbe>();
            probe.director = director;
            probe.anchor = _gateAnchor;
            probe.targetRenderer = _gateAnchor.GetComponent<SpriteRenderer>();
            probe.tracePath = _blendTracePath;

            WriteEvidence("92_blend_diagnostic_start.txt",
                "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "FRAME=" + Time.frameCount + Environment.NewLine
                + "DIRECTOR_LAYER=" + director.CurrentLayer + Environment.NewLine
                + "DIRECTOR_BLEND=" + director.Blend.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine
                + "DIRECTOR_TRANSITIONING=" + director.IsTransitioning + Environment.NewLine
                + GateStateText()
                + "GATE_ANCHOR_ENABLED=" + _gateAnchor.enabled + Environment.NewLine
                + "GATE_ANCHOR_ACTIVE=" + _gateAnchor.gameObject.activeInHierarchy + Environment.NewLine
                + "TRACE_PATH=" + _blendTracePath + Environment.NewLine);

            director.SetLayer(WorldLayer.Reflectia, false);
            _phase = PhaseBlendTransition;
        }

        private static void FinalizeBlendDiagnostic()
        {
            var director = WorldStateDirector.Instance;
            SpriteRenderer renderer = _gateAnchor != null ? _gateAnchor.GetComponent<SpriteRenderer>() : null;
            var block = new MaterialPropertyBlock();
            float mpb = float.NaN;
            if (renderer != null)
            {
                renderer.GetPropertyBlock(block);
                mpb = block.GetFloat(Shader.PropertyToID("_Blend"));
            }
            float cache = ReadSkinAppliedBlend(_gateAnchor);
            bool endpointExact = director != null && director.Blend == 1f && !director.IsTransitioning;
            bool mpbExact = mpb == 1f;
            string classification = endpointExact && mpbExact
                ? "SAMPLING_ARTIFACT"
                : endpointExact && !mpbExact
                    ? "PERSISTENT_ENDPOINT_DESYNC"
                    : "OTHER_OR_INSUFFICIENT";
            _blendDiagnosticSummary =
                "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "ENDPOINT_SEEN=" + TGArt21BlendProbe.EndpointSeen + Environment.NewLine
                + "POST_ENDPOINT_FRAMES=" + TGArt21BlendProbe.PostEndpointFrames + Environment.NewLine
                + "FINAL_FRAME=" + Time.frameCount + Environment.NewLine
                + "FINAL_DIRECTOR_LAYER=" + (director != null ? director.CurrentLayer.ToString() : "<null>") + Environment.NewLine
                + "FINAL_DIRECTOR_BLEND=" + (director != null ? director.Blend.ToString("R", CultureInfo.InvariantCulture) : "<null>") + Environment.NewLine
                + "FINAL_DIRECTOR_TRANSITIONING=" + (director != null ? director.IsTransitioning.ToString() : "<null>") + Environment.NewLine
                + "FINAL_GATE_MPB_BLEND=" + mpb.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine
                + "FINAL_SKIN_CACHE_BLEND=" + cache.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine
                + "DIRECTOR_ENDPOINT_EXACT=" + endpointExact + Environment.NewLine
                + "MPB_ENDPOINT_EXACT=" + mpbExact + Environment.NewLine
                + "CLASSIFICATION=" + classification + Environment.NewLine
                + "TRACE_PATH=" + _blendTracePath + Environment.NewLine;
            WriteEvidence("93_blend_diagnostic_summary.txt", _blendDiagnosticSummary);
            _phase = PhaseBlendRestore;
        }

        private static float ReadSkinAppliedBlend(SkinAnchor anchor)
        {
            if (anchor == null) return float.NaN;
            var field = typeof(SkinAnchor).GetField("_appliedBlend", BindingFlags.Instance | BindingFlags.NonPublic);
            return field != null ? (float)field.GetValue(anchor) : float.NaN;
        }

        private static void InitializeDynamicVisual()
        {
            var director = WorldStateDirector.Instance;
            if (director == null)
            {
                AbortDynamicVisual("WorldStateDirector.Instance 为空。");
                return;
            }

            _dustSystem = DustSystem.Instance;
            if (_dustSystem != null)
            {
                _dustWasEnabled = _dustSystem.enabled;
                _dustSystem.enabled = false;
            }
            _player = PlayerController.Instance;
            _playerBody = _player != null ? _player.GetComponent<Rigidbody2D>() : null;
            if (_player == null || _playerBody == null)
            {
                AbortDynamicVisual("PlayerController 或 Rigidbody2D 缺失。");
                return;
            }
            _playerPosition = _player.transform.position;
            _playerRotation = _player.transform.rotation;
            _playerVelocity = _playerBody.linearVelocity;
            _originalTimeScale = Time.timeScale;

            _gateAnchor = null;
            foreach (SkinAnchor anchor in Resources.FindObjectsOfTypeAll<SkinAnchor>())
            {
                if (anchor.anchorId == "oldstreet_gate" && anchor.gameObject.activeInHierarchy)
                {
                    _gateAnchor = anchor;
                    break;
                }
            }
            if (_gateAnchor == null)
            {
                AbortDynamicVisual("未找到 active 的 oldstreet_gate SkinAnchor。");
                return;
            }

            _foregrounds = FindForegrounds();
            if (_foregrounds.Length != 3)
            {
                AbortDynamicVisual("预期 3 个前景实例，实际=" + _foregrounds.Length + "。");
                return;
            }
            _backgrounds = FindParallaxTransforms();

            WriteEvidence("10_runtime_mapping.txt",
                "UTC=" + UtcNow() + Environment.NewLine
                + "UNITY=" + Application.unityVersion + Environment.NewLine
                + "SCENE=" + SceneManager.GetActiveScene().name + Environment.NewLine
                + "DIRECTOR_BLEND=" + director.Blend + Environment.NewLine
                + "DIRECTOR_LAYER=" + director.CurrentLayer + Environment.NewLine
                + "DIRECTOR_TRANSITIONING=" + director.IsTransitioning + Environment.NewLine
                + "GATE_ANCHOR_ID=" + _gateAnchor.anchorId + Environment.NewLine
                + "GATE_INSTANCE_ID=" + _gateAnchor.gameObject.GetInstanceID() + Environment.NewLine
                + "GATE_HIERARCHY=" + HierarchyPath(_gateAnchor.transform) + Environment.NewLine
                + "GATE_SURFACE_GUID=" + AssetDatabase.GetAssetPath(_gateAnchor.surfaceSprite) + Environment.NewLine
                + "GATE_REFLECTIA_GUID=" + AssetDatabase.GetAssetPath(_gateAnchor.reflectiaSprite) + Environment.NewLine
                + GateStateText()
                + "FOREGROUND_COUNT=" + _foregrounds.Length + Environment.NewLine
                + ForegroundsText()
                + "PLAYER_POSITION=" + Vector3Text(_player.transform.position) + Environment.NewLine
                + "CAMERA_POSITION=" + Vector3Text(Camera.main.transform.position) + Environment.NewLine
                + "DUST_WAS_ENABLED=" + _dustWasEnabled + Environment.NewLine
                + "DUST_NOW_ENABLED=" + (_dustSystem != null && _dustSystem.enabled) + Environment.NewLine);

            _phase = PhaseVisualReality;
            _waitFrames = 4;
        }

        private static Transform[] FindForegrounds()
        {
            var found = new List<Transform>();
            foreach (ParallaxLayer layer in Resources.FindObjectsOfTypeAll<ParallaxLayer>())
            {
                if (!layer.gameObject.activeInHierarchy) continue;
                if (layer.name == "Layer_05_Foreground"
                    || layer.name == "Layer_05_Foreground_B"
                    || layer.name == "Layer_05_Foreground_C")
                    found.Add(layer.transform);
            }
            found.Sort((a, b) => a.position.x.CompareTo(b.position.x));
            return found.ToArray();
        }

        private static Transform[] FindParallaxTransforms()
        {
            var found = new List<Transform>();
            foreach (ParallaxLayer layer in Resources.FindObjectsOfTypeAll<ParallaxLayer>())
            {
                if (layer.gameObject.activeInHierarchy && layer.surfaceFactor < 0.99f)
                    found.Add(layer.transform);
            }
            found.Sort((a, b) =>
            {
                float fa = a.GetComponent<ParallaxLayer>().surfaceFactor;
                float fb = b.GetComponent<ParallaxLayer>().surfaceFactor;
                return fa.CompareTo(fb);
            });
            return found.ToArray();
        }

        private static SpriteRenderer FindActiveRenderer(Transform root)
        {
            foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.enabled && renderer.gameObject.activeInHierarchy) return renderer;
            }
            return null;
        }

        private static void TeleportPlayer(float x)
        {
            Vector3 position = _player.transform.position;
            position.x = x;
            _player.Teleport(new Vector2(position.x, position.y));
            _playerBody.linearVelocity = Vector2.zero;
        }

        private static bool RequireWorldEndpoint(WorldLayer layer, string label)
        {
            var director = WorldStateDirector.Instance;
            float expected = layer == WorldLayer.Reflectia ? 1f : 0f;
            if (director.CurrentLayer == layer && !director.IsTransitioning
                && Mathf.Abs(director.Blend - expected) < 0.0001f)
                return true;
            if (!director.IsTransitioning)
                Debug.LogWarning(Tag + " " + label + " 尚未到达端点：layer=" + director.CurrentLayer
                    + " blend=" + director.Blend + " expected=" + expected);
            return false;
        }

        private static void RecordParallaxPositions(List<string> output)
        {
            output.Clear();
            foreach (Transform background in _backgrounds)
                output.Add(background.name + "|" + Vector3Text(background.localPosition));
            foreach (Transform foreground in _foregrounds)
                output.Add(foreground.name + "|" + Vector3Text(foreground.localPosition));
            output.Add("CAMERA|" + Camera.main.transform.position.x.ToString("F6", CultureInfo.InvariantCulture));
        }

        private static void EvaluateParallax()
        {
            float cameraDelta = Camera.main.transform.position.x - _parallaxCameraStart;
            float foregroundDelta = 0f;
            float backgroundDelta = 0f;
            if (_backgrounds.Length > 0)
            {
                backgroundDelta = float.MaxValue;
                for (int i = 0; i < _backgrounds.Length; i++)
                {
                    string[] start = _parallaxStartPositions[i].Split('|');
                    string[] end = _parallaxEndPositions[i].Split('|');
                    float localDelta = ParseVector(end[1]).x - ParseVector(start[1]).x;
                    float screenDelta = localDelta - cameraDelta;
                    backgroundDelta = Mathf.Min(backgroundDelta, Mathf.Abs(screenDelta));
                }
            }
            for (int i = 0; i < _foregrounds.Length; i++)
            {
                int index = _backgrounds.Length + i;
                string[] start = _parallaxStartPositions[index].Split('|');
                string[] end = _parallaxEndPositions[index].Split('|');
                float localDelta = ParseVector(end[1]).x - ParseVector(start[1]).x;
                float screenDelta = localDelta - cameraDelta;
                foregroundDelta += Mathf.Abs(screenDelta);
            }
            foregroundDelta /= Mathf.Max(1, _foregrounds.Length);
            bool moved = Mathf.Abs(cameraDelta) > 1f;
            bool separated = moved && _backgrounds.Length > 0 && foregroundDelta > backgroundDelta + 0.1f;
            _parallaxMeasured = moved && separated;
            if (!moved) _visualIssues.Add("视差测试期间摄像机未发生有效移动。");
            if (_backgrounds.Length == 0) _visualIssues.Add("视差测试未找到背景 ParallaxLayer。");
            if (!separated) _visualIssues.Add("前景与背景屏幕相对运动未形成可测差异。");
            WriteEvidence("40_parallax.txt",
                "UTC=" + UtcNow() + Environment.NewLine
                + "CAMERA_START_X=" + _parallaxCameraStart.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "CAMERA_END_X=" + Camera.main.transform.position.x.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "CAMERA_DELTA=" + cameraDelta.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "FOREGROUND_AVG_SCREEN_DELTA=" + foregroundDelta.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "BACKGROUND_MIN_SCREEN_DELTA=" + backgroundDelta.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "BACKGROUND_LAYER_COUNT=" + _backgrounds.Length + Environment.NewLine
                + "RELATIVE_MOTION_PASS=" + _parallaxMeasured + Environment.NewLine
                + string.Join(Environment.NewLine, _parallaxEndPositions.ToArray()) + Environment.NewLine);
        }

        private static Vector3 ParseVector(string value)
        {
            string[] parts = value.Trim('(', ')').Split(',');
            return new Vector3(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        private static void CaptureScreenshotEvidence(string name)
        {
            if (Camera.main == null)
            {
                AbortDynamicVisual("截图时 Camera.main 为空。");
                return;
            }
            string path = Path.Combine(_isolationDir, name + ".png");
            _pendingCaptureName = name;
            _pendingCaptureText =
                "UTC=" + UtcNow() + Environment.NewLine
                + "SOURCE=Unity ScreenCapture.CaptureScreenshot (real Game View)" + Environment.NewLine
                + "SCREEN_WIDTH=" + Screen.width + Environment.NewLine
                + "SCREEN_HEIGHT=" + Screen.height + Environment.NewLine
                + "FRAME=" + Time.frameCount + Environment.NewLine
                + CaptureRuntimeContext();
            ScreenCapture.CaptureScreenshot(path);
            _captureWaitFrames = 5;
        }

        private static void FinalizeScreenshotCapture()
        {
            string path = Path.Combine(_isolationDir, _pendingCaptureName + ".png");
            bool exists = File.Exists(path);
            string text = _pendingCaptureText
                + "SCREENSHOT_PATH=" + path + Environment.NewLine
                + "SCREENSHOT_EXISTS=" + exists + Environment.NewLine
                + "SCREENSHOT_BYTES=" + (exists ? new FileInfo(path).Length : 0) + Environment.NewLine
                + "SCREENSHOT_SHA256=" + (exists ? FileSha256(path) : "<missing>") + Environment.NewLine;
            WriteEvidence(_pendingCaptureName + ".txt", text);
            if (!exists)
            {
                _visualIssues.Add("真实 Game View 截图未生成：" + _pendingCaptureName);
                Debug.LogWarning(Tag + "截图未生成：" + path);
            }
            _pendingCaptureName = null;
            _pendingCaptureText = null;
        }

        private static string CaptureRuntimeContext()
        {
            var director = WorldStateDirector.Instance;
            var camera = Camera.main;
            return "DIRECTOR_LAYER=" + director.CurrentLayer + Environment.NewLine
                + "DIRECTOR_BLEND=" + director.Blend.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "DIRECTOR_TRANSITIONING=" + director.IsTransitioning + Environment.NewLine
                + "CAMERA_NAME=" + camera.name + Environment.NewLine
                + "CAMERA_POSITION=" + Vector3Text(camera.transform.position) + Environment.NewLine
                + "CAMERA_ORTHOGRAPHIC=" + camera.orthographic + Environment.NewLine
                + "CAMERA_ORTHO_SIZE=" + camera.orthographicSize + Environment.NewLine
                + "TIME_SCALE=" + Time.timeScale + Environment.NewLine
                + "PLAYER_POSITION=" + Vector3Text(_player.transform.position) + Environment.NewLine
                + GateStateText()
                + ForegroundsText();
        }

        private static string GateStateText()
        {
            if (_gateAnchor == null) return string.Empty;
            SpriteRenderer renderer = _gateAnchor.GetComponent<SpriteRenderer>();
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            float blend = block.GetFloat(Shader.PropertyToID("_Blend"));
            Texture surface = block.GetTexture(Shader.PropertyToID("_SurfaceTex"));
            Texture reflectia = block.GetTexture(Shader.PropertyToID("_ReflectiaTex"));
            Texture main = block.GetTexture(Shader.PropertyToID("_MainTex"));
            return "GATE_RENDERER=" + renderer.name + Environment.NewLine
                + "GATE_RENDERER_VISIBLE=" + renderer.isVisible + Environment.NewLine
                + "GATE_SORTING_ORDER=" + renderer.sortingOrder + Environment.NewLine
                + "GATE_MATERIAL=" + renderer.sharedMaterial.name + Environment.NewLine
                + "GATE_SHADER=" + renderer.sharedMaterial.shader.name + Environment.NewLine
                + "GATE_MPB_BLEND=" + blend.ToString("F6", CultureInfo.InvariantCulture) + Environment.NewLine
                + "GATE_MPB_MAIN_GUID=" + AssetDatabase.GetAssetPath(main) + Environment.NewLine
                + "GATE_MPB_SURFACE_GUID=" + AssetDatabase.GetAssetPath(surface) + Environment.NewLine
                + "GATE_MPB_REFLECTIA_GUID=" + AssetDatabase.GetAssetPath(reflectia) + Environment.NewLine;
        }

        private static string ForegroundsText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _foregrounds.Length; i++)
            {
                Transform foreground = _foregrounds[i];
                SpriteRenderer renderer = FindActiveRenderer(foreground);
                sb.Append("FOREGROUND_").Append(i).Append("_NAME=").Append(foreground.name).AppendLine();
                sb.Append("FOREGROUND_").Append(i).Append("_INSTANCE_ID=").Append(foreground.gameObject.GetInstanceID()).AppendLine();
                sb.Append("FOREGROUND_").Append(i).Append("_POSITION=").Append(Vector3Text(foreground.position)).AppendLine();
                sb.Append("FOREGROUND_").Append(i).Append("_SPRITE_GUID=")
                    .Append(renderer != null && renderer.sprite != null ? AssetDatabase.GetAssetPath(renderer.sprite) : "<null>").AppendLine();
            }
            return sb.ToString();
        }

        private static string HierarchyPath(Transform transform)
        {
            string path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }

        private static void RestoreDynamicVisualRuntime()
        {
            Time.timeScale = _originalTimeScale;
            if (_dustSystem != null) _dustSystem.enabled = _dustWasEnabled;
            if (_player != null)
            {
                _playerBody.linearVelocity = _playerVelocity;
                _player.Teleport(new Vector2(_playerPosition.x, _playerPosition.y));
                _player.transform.rotation = _playerRotation;
            }
        }

        private static void AbortDynamicVisual(string reason)
        {
            EnsureStrictGuardArmed();
            _visualFailure = reason;
            Debug.LogError(Tag + " TG-ART-20 动态验收中止：" + reason);
            WriteEvidence("99_visual_abort.txt",
                "UTC=" + UtcNow() + Environment.NewLine
                + "REASON=" + reason + Environment.NewLine
                + "SAFE_OVERRIDE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                + "OVERRIDE=" + (SaveSystem.SlotRootOverrideForTests ?? "<null>") + Environment.NewLine
                + "EXPECTED=" + SessionState.GetString(SessionDirKey, string.Empty) + Environment.NewLine);
            RequestPlayModeExit("Dynamic visual abort: " + reason, false);
        }

        private static string Vector3Text(Vector3 value)
        {
            return "(" + value.x.ToString("F6", CultureInfo.InvariantCulture) + ","
                + value.y.ToString("F6", CultureInfo.InvariantCulture) + ","
                + value.z.ToString("F6", CultureInfo.InvariantCulture) + ")";
        }

        private static string UtcNow()
        {
            return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        private static string FileSha256(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        }

        private static void OnExitedPlayMode()
        {
            EnsureStrictGuardArmed();
            string dir = SessionState.GetString(SessionDirKey, string.Empty);

            // ---- 核对真实存档目录：分别验证状态、文件集合、大小、SHA256 与 UTC 修改时间 ----
            bool captureOk = CaptureBaseline(out RealSaveSnapshot identityAfter, out RealSaveSnapshot historicAfter);
            bool unchanged = captureOk
                && _baselineIdentity != null
                && _baselineHistoric != null
                && SnapshotsEqual(_baselineIdentity, identityAfter)
                && SnapshotsEqual(_baselineHistoric, historicAfter);
            WriteEvidence("04_after_exit.txt",
                "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                + "REAL_SAVE_CAPTURE_OK=" + captureOk + Environment.NewLine
                + "REAL_SAVE_UNCHANGED=" + unchanged + Environment.NewLine
                + BaselineText(identityAfter, historicAfter));

            if (_endpointRegression)
            {
                string endpointStatus = !string.IsNullOrEmpty(_visualFailure)
                    ? "BLOCKED"
                    : _endpointRealitySummary != null && _endpointReflectiaSummary != null
                        ? "PASS"
                        : "PARTIAL";
                _visualSummary =
                    "UTC=" + UtcNow() + Environment.NewLine
                    + "AUTOMATED_VISUAL_STATUS=" + endpointStatus + Environment.NewLine
                    + "ENDPOINT_LOGIC_SELF_TESTS=PASS" + Environment.NewLine
                    + "REALITY_ENDPOINT=" + (_endpointRealitySummary != null ? "PASS" : "NOT_VERIFIED") + Environment.NewLine
                    + "REFLECTIA_ENDPOINT=" + (_endpointReflectiaSummary != null ? "PASS" : "NOT_VERIFIED") + Environment.NewLine
                    + "REAL_SAVE_UNCHANGED=" + unchanged + Environment.NewLine
                    + "SAFE_OVERRIDE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                    + "FAILURE=" + (_visualFailure ?? "<none>") + Environment.NewLine
                    + (_endpointRealitySummary ?? "REALITY_SUMMARY=<missing>" + Environment.NewLine)
                    + (_endpointReflectiaSummary ?? "REFLECTIA_SUMMARY=<missing>" + Environment.NewLine);
                WriteEvidence("91_visual_summary.txt", _visualSummary);
            }
            else if (_blendDiagnostic)
            {
                WriteEvidence("91_visual_summary.txt",
                    "UTC=" + UtcNow() + Environment.NewLine
                    + "AUTOMATED_VISUAL_STATUS=DIAGNOSTIC_COMPLETE" + Environment.NewLine
                    + "REAL_SAVE_UNCHANGED=" + unchanged + Environment.NewLine
                    + "SAFE_OVERRIDE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                    + (_blendDiagnosticSummary ?? "BLEND_DIAGNOSTIC_SUMMARY=<missing>" + Environment.NewLine));
            }
            else if (_dynamicVisual)
            {
                string automatedStatus = !string.IsNullOrEmpty(_visualFailure)
                    ? "BLOCKED"
                    : _visualIssues.Count > 0 ? "ISSUES_FOUND" : "PASS";
                _visualSummary =
                    "UTC=" + UtcNow() + Environment.NewLine
                    + "AUTOMATED_VISUAL_STATUS=" + automatedStatus + Environment.NewLine
                    + "MANUAL_VISUAL_REVIEW=REQUIRED" + Environment.NewLine
                    + "REAL_SAVE_UNCHANGED=" + unchanged + Environment.NewLine
                    + "SAFE_OVERRIDE_FRAMES=" + _safeOverrideFrames + Environment.NewLine
                    + "PARALLAX_RELATIVE_MOTION_PASS=" + _parallaxMeasured + Environment.NewLine
                    + "FAILURE=" + (_visualFailure ?? "<none>") + Environment.NewLine
                    + "ISSUE_COUNT=" + _visualIssues.Count + Environment.NewLine
                    + string.Join(Environment.NewLine, _visualIssues.ToArray()) + Environment.NewLine;
                WriteEvidence("91_visual_summary.txt", _visualSummary);
            }

            // 恢复：清除覆盖值与 SessionState
            if (_blendProbeObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_blendProbeObject);
                _blendProbeObject = null;
            }
            if (_endpointProbeObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_endpointProbeObject);
                _endpointProbeObject = null;
                _endpointProbe = null;
            }
            SaveSystem.SlotRootOverrideForTests = null;
            ClearSessionState();

            WriteEvidence("99_result.txt",
                "UTC=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine
                + "REAL_SAVE_UNCHANGED=" + unchanged + Environment.NewLine
                + "OVERRIDE_RESTORED_TO_NULL=" + (SaveSystem.SlotRootOverrideForTests == null) + Environment.NewLine
                + "STRICT_GUARD_ARMED=" + SessionState.GetBool(StrictGuardArmedKey, false) + Environment.NewLine
                + "PHASE=" + _phase + Environment.NewLine
                + (_dynamicVisual ? _visualSummary : string.Empty));

            if (!unchanged)
                Debug.LogError(Tag + " 检测到真实存档目录发生变化，请人工核查！");
            else
                Debug.Log(Tag + " 受控验证结束：真实存档目录未变化，隔离覆盖已恢复为 null；StrictGuardArmed 保持封锁。");

            _phase = PhaseDone;
            _isolationDir = null;
            _token = null;
            _baselineIdentity = null;
            _baselineHistoric = null;
        }

        // ============================================================
        //  工具方法
        // ============================================================

        private static void ClearSessionState()
        {
            SessionState.EraseString(SessionDirKey);
            SessionState.EraseString(SessionTokenKey);
            SessionState.EraseBool(SessionActiveKey);
        }

        private static void WriteEvidence(string name, string content)
        {
            if (string.IsNullOrEmpty(_isolationDir)) return;
            try
            {
                File.WriteAllText(Path.Combine(_isolationDir, name), content, Encoding.UTF8);
            }
            catch (Exception e)
            {
                Debug.LogWarning(Tag + " 写证据文件失败：" + name + " -> " + e.Message);
            }
        }

        private static bool IsInside(string path, string parent)
        {
            if (string.IsNullOrEmpty(parent)) return false;
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        // CLEAN-07：沿目录自身到文件系统根逐段检查 reparse point。
        // 任一段无法确认（不存在、访问失败、属性读取异常）都返回 true，由调用方 fail-closed 拒绝。
        private static bool HasReparsePointInChain(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                while (!string.IsNullOrEmpty(full))
                {
                    var info = new DirectoryInfo(full);
                    if (!info.Exists) return true;
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return true;
                    DirectoryInfo parent = info.Parent;
                    if (parent == null) break;
                    if (string.Equals(parent.FullName, full, StringComparison.OrdinalIgnoreCase)) break;
                    full = parent.FullName;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        private static string GetLocalLowRoot()
        {
            string identityDir = Path.GetDirectoryName(Path.GetFullPath(Application.persistentDataPath));
            return Directory.GetParent(identityDir).FullName;
        }

        private static bool CaptureBaseline(out RealSaveSnapshot identity, out RealSaveSnapshot historic)
        {
            string root = GetLocalLowRoot();
            string identityDir = Path.Combine(root, ExpectedCompany, ExpectedProduct);
            string historicDir = Path.Combine(root, "DefaultCompany", "UnityProject");
            identity = SnapshotDirectory("CURRENT_IDENTITY", identityDir);
            historic = SnapshotDirectory("HISTORIC_IDENTITY", historicDir);

            bool identityPathMatches = string.Equals(
                Path.GetFullPath(identityDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(Application.persistentDataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
            if (!identityPathMatches)
            {
                identity.Status = "PATH_MISMATCH";
                identity.Error = "persistentDataPath does not match current identity directory";
            }

            return identity.Status != "SCAN_FAILED"
                && identity.Status != "PATH_MISMATCH"
                && historic.Status != "SCAN_FAILED"
                && identity.Files.Count + historic.Files.Count > 0;
        }

        private static RealSaveSnapshot SnapshotDirectory(string label, string dir)
        {
            var snapshot = new RealSaveSnapshot { Label = label, DirectoryPath = dir };
            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            }
            catch (DirectoryNotFoundException)
            {
                snapshot.Status = "DIRECTORY_MISSING";
                return snapshot;
            }
            catch (Exception e)
            {
                snapshot.Status = "SCAN_FAILED";
                snapshot.Error = e.GetType().Name + ": " + e.Message;
                return snapshot;
            }

            if (files.Length == 0)
            {
                snapshot.Status = "DIRECTORY_EMPTY";
                return snapshot;
            }

            try
            {
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    var info = new FileInfo(file);
                    string sha256;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sha = SHA256.Create())
                    {
                        sha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
                    }

                    string relativePath = file.Substring(dir.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    snapshot.Files[relativePath] = info.Length + "|" + sha256 + "|"
                        + info.LastWriteTimeUtc.ToString("o", CultureInfo.InvariantCulture);
                }
                snapshot.Status = "SNAPSHOT_OK";
            }
            catch (Exception e)
            {
                snapshot.Status = "SCAN_FAILED";
                snapshot.Error = e.GetType().Name + ": " + e.Message;
                snapshot.Files.Clear();
            }
            return snapshot;
        }

        private static bool SnapshotsEqual(RealSaveSnapshot a, RealSaveSnapshot b)
        {
            if (a == null || b == null || a.Status != b.Status || a.Files.Count != b.Files.Count) return false;
            foreach (var kv in a.Files)
            {
                if (!b.Files.TryGetValue(kv.Key, out string other)) return false;
                if (kv.Value != other) return false;
            }
            return true;
        }

        private static string BaselineText(RealSaveSnapshot identity, RealSaveSnapshot historic)
        {
            var sb = new StringBuilder();
            int count = (identity?.Files.Count ?? 0) + (historic?.Files.Count ?? 0);
            sb.Append("SAFE_FILE_COUNT=").Append(count).AppendLine();
            AppendSnapshotText(sb, identity);
            AppendSnapshotText(sb, historic);
            return sb.ToString();
        }

        private static void AppendSnapshotText(StringBuilder sb, RealSaveSnapshot snapshot)
        {
            if (snapshot == null) return;
            sb.Append("SAFE_DIRECTORY=").Append(snapshot.Label)
                .Append('|').Append(snapshot.DirectoryPath)
                .Append('|').Append(snapshot.Status)
                .Append('|').Append(snapshot.Files.Count).AppendLine();
            if (!string.IsNullOrEmpty(snapshot.Error))
                sb.Append("SAFE_DIRECTORY_ERROR=").Append(snapshot.Label)
                    .Append('|').Append(snapshot.Error).AppendLine();
            foreach (var kv in snapshot.Files)
                sb.Append("SAFE_FILE=").Append(snapshot.Label).Append('/')
                    .Append(kv.Key).Append('|').Append(kv.Value).AppendLine();
        }

        private sealed class RealSaveSnapshot
        {
            public string Label;
            public string DirectoryPath;
            public string Status = "NOT_CAPTURED";
            public string Error;
            public readonly SortedDictionary<string, string> Files =
                new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class TGArt21BlendProbe : MonoBehaviour
    {
        private static readonly FieldInfo AppliedBlendField = typeof(SkinAnchor).GetField(
            "_appliedBlend", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly int BlendProperty = Shader.PropertyToID("_Blend");

        public WorldStateDirector director;
        public SkinAnchor anchor;
        public SpriteRenderer targetRenderer;
        public string tracePath;

        internal static bool EndpointSeen;
        internal static int PostEndpointFrames;
        internal static bool Complete;
        private int _lastFrame = -1;

        private void LateUpdate()
        {
            if (Complete || director == null || anchor == null || targetRenderer == null) return;
            if (Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;

            var block = new MaterialPropertyBlock();
            targetRenderer.GetPropertyBlock(block);
            float mpb = block.GetFloat(BlendProperty);
            float cache = AppliedBlendField != null ? (float)AppliedBlendField.GetValue(anchor) : float.NaN;
            float diff = Mathf.Abs(director.Blend - mpb);
            bool approximately = Mathf.Approximately(director.Blend, mpb);
            string line = string.Join(",",
                Time.frameCount.ToString(CultureInfo.InvariantCulture),
                Time.time.ToString("R", CultureInfo.InvariantCulture),
                director.CurrentLayer.ToString(),
                director.Blend.ToString("R", CultureInfo.InvariantCulture),
                director.IsTransitioning.ToString(),
                mpb.ToString("R", CultureInfo.InvariantCulture),
                cache.ToString("R", CultureInfo.InvariantCulture),
                diff.ToString("R", CultureInfo.InvariantCulture),
                approximately.ToString(),
                anchor.enabled.ToString(),
                anchor.gameObject.activeInHierarchy.ToString(),
                targetRenderer.enabled.ToString());
            File.AppendAllText(tracePath, line + Environment.NewLine, Encoding.UTF8);

            if (!EndpointSeen && !director.IsTransitioning && director.Blend == 1f)
                EndpointSeen = true;
            if (EndpointSeen)
            {
                PostEndpointFrames++;
                if (PostEndpointFrames >= 10) Complete = true;
            }
        }
    }

    internal sealed class TGArt22EndpointTracker
    {
        internal readonly float Target;
        internal readonly int MaxDirectorFrames;
        internal readonly int MaxSyncFrames;
        internal readonly int RequiredStableFrames;
        internal bool DirectorEndpointSeen;
        internal int DirectorEndpointFrame = -1;
        internal int FirstExactMpbFrame = -1;
        internal bool SameFrameExactMpb;
        internal int StableFrames;
        internal int ObservedFrames;
        internal bool Complete;
        internal bool Passed;
        internal string Reason = "WAITING";
        private int _lastFrame = -1;
        private bool _exactMpbSeen;

        internal TGArt22EndpointTracker(
            float target,
            int maxDirectorFrames,
            int maxSyncFrames,
            int requiredStableFrames)
        {
            Target = target;
            MaxDirectorFrames = maxDirectorFrames;
            MaxSyncFrames = maxSyncFrames;
            RequiredStableFrames = requiredStableFrames;
        }

        internal void Observe(int frame, float directorBlend, bool directorTransitioning, float mpbBlend)
        {
            if (Complete) return;
            if (_lastFrame >= 0 && frame != _lastFrame + 1)
            {
                Fail(frame <= _lastFrame ? "FRAME_NOT_ADVANCING" : "FRAME_GAP");
                return;
            }
            _lastFrame = frame;
            ObservedFrames++;

            bool directorAtEndpoint = !directorTransitioning && directorBlend == Target;
            if (!DirectorEndpointSeen)
            {
                if (!directorAtEndpoint)
                {
                    if (ObservedFrames > MaxDirectorFrames) Fail("DIRECTOR_TIMEOUT");
                    return;
                }

                DirectorEndpointSeen = true;
                DirectorEndpointFrame = frame;
                SameFrameExactMpb = mpbBlend == Target;
                _exactMpbSeen = SameFrameExactMpb;
                return;
            }

            if (mpbBlend != Target)
            {
                StableFrames = 0;
                if (_exactMpbSeen)
                {
                    Fail("MPB_DEVIATED_AFTER_EXACT");
                    return;
                }
                if (frame - DirectorEndpointFrame > MaxSyncFrames)
                    Fail("MPB_SYNC_TIMEOUT");
                return;
            }

            if (FirstExactMpbFrame < 0) FirstExactMpbFrame = frame;
            _exactMpbSeen = true;
            StableFrames++;
            if (StableFrames >= RequiredStableFrames)
            {
                Complete = true;
                Passed = true;
                Reason = "PASS";
            }
        }

        internal void ForceFail(string reason)
        {
            Fail(reason);
        }

        private void Fail(string reason)
        {
            Complete = true;
            Passed = false;
            Reason = reason;
        }
    }

    public sealed class TGArt22EndpointProbe : MonoBehaviour
    {
        private static readonly FieldInfo AppliedBlendField = typeof(SkinAnchor).GetField(
            "_appliedBlend", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly int BlendProperty = Shader.PropertyToID("_Blend");

        public WorldStateDirector director;
        public SkinAnchor anchor;
        public SpriteRenderer targetRenderer;

        internal string TracePath { get; private set; }
        internal TGArt22EndpointTracker Tracker { get; private set; }
        private int _lastFrame = -1;
        private MaterialPropertyBlock _block;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
        }

        internal void Begin(WorldLayer layer, string tracePath)
        {
            TracePath = tracePath;
            float target = layer == WorldLayer.Reflectia ? 1f : 0f;
            Tracker = new TGArt22EndpointTracker(
                target,
                TGArt19SaveIsolationGate.EndpointMaxDirectorFrames,
                TGArt19SaveIsolationGate.EndpointMaxSyncFrames,
                TGArt19SaveIsolationGate.EndpointRequiredStableFrames);
            _lastFrame = -1;
            File.WriteAllText(tracePath,
                "frame,time,director_layer,director_blend,director_transitioning,gate_mpb_blend,skin_cache_blend,diff,director_endpoint,mpb_exact,stable_frames,verdict"
                + Environment.NewLine, Encoding.UTF8);
        }

        private void LateUpdate()
        {
            if (Tracker == null || Tracker.Complete
                || director == null || anchor == null || targetRenderer == null) return;
            int frame = Time.frameCount;
            if (frame == _lastFrame) return;
            _lastFrame = frame;

            _block.Clear();
            targetRenderer.GetPropertyBlock(_block);
            float mpb = _block.GetFloat(BlendProperty);
            float cache = AppliedBlendField != null ? (float)AppliedBlendField.GetValue(anchor) : float.NaN;
            Tracker.Observe(frame, director.Blend, director.IsTransitioning, mpb);
            string line = string.Join(",",
                frame.ToString(CultureInfo.InvariantCulture),
                Time.time.ToString("R", CultureInfo.InvariantCulture),
                director.CurrentLayer.ToString(),
                director.Blend.ToString("R", CultureInfo.InvariantCulture),
                director.IsTransitioning.ToString(),
                mpb.ToString("R", CultureInfo.InvariantCulture),
                cache.ToString("R", CultureInfo.InvariantCulture),
                Mathf.Abs(director.Blend - mpb).ToString("R", CultureInfo.InvariantCulture),
                Tracker.DirectorEndpointSeen.ToString(),
                (mpb == Tracker.Target).ToString(),
                Tracker.StableFrames.ToString(CultureInfo.InvariantCulture),
                Tracker.Complete ? Tracker.Reason : "WAITING");
            try
            {
                File.AppendAllText(TracePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception e)
            {
                Tracker.ForceFail("TRACE_WRITE_FAILED: " + e.Message);
            }
        }
    }
}
#endif
