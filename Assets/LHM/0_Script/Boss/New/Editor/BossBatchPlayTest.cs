using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnMachine.Boss;
using UnMachine.Core.Boss;
using Object = UnityEngine.Object;

namespace UnMachine.EditorTools
{
    /// <summary>
    /// batchmode Play Mode 자동 순회: Chapter_1_Boss 를 메모리에서 열고 v2 연결(저장 안 함) → Play →
    /// P1 → 그로기 → 2P → C1 → C2 → C3 → C4 → 사망 을 강제 실행하며 로그·상태로 판정 → 결과 로그 후 종료.
    /// 플레이어는 가만히 서 있고, 체력은 매 프레임 최대로 채워 죽지 않게 한다 (피격 판정은 그대로).
    /// 실행: Unity.exe -batchmode -projectPath . -executeMethod UnMachine.EditorTools.BossBatchPlayTest.RunChapter1Play -logFile x.log
    /// </summary>
    [InitializeOnLoad]
    public static class BossBatchPlayTest
    {
        private const string ActiveKey = "UnMachine.BossBatchPlay.Active";
        private const string ReloadSceneKey = "UnMachine.BossBatchPlay.ReloadScene"; // 끝나고 다시 열 씬 (메모리 연결 버림)
        private const string ResultKey = "UnMachine.BossBatchPlay.Result";           // Play 종료 후 팝업에 쓸 결과
        private const string LastReportKey = "UnMachine.BossBatchPlay.LastReport";   // 통합 창에 보여 줄 마지막 보고서

        // ── 통합 테스트 창(BossTestPanel) 에서 부르는 입구 ──

        /// <summary>자동 플레이 테스트가 진행 중인지.</summary>
        internal static bool IsRunning => SessionState.GetBool(ActiveKey, false);

        /// <summary>마지막 자동 플레이 보고서 (에디터 세션 동안 유지). 없으면 빈 문자열.</summary>
        internal static string LastReport => SessionState.GetString(LastReportKey, "");

        /// <summary>메뉴 '자동 플레이 테스트 (열린 씬)' 과 같다.</summary>
        internal static void StartOpenSceneTest()
        {
            RunOpenScene();
        }

        /// <summary>메뉴 '자동 플레이 테스트 (Chapter_1_Boss)' 와 같다.</summary>
        internal static void StartChapter1Test()
        {
            RunChapter1InEditor();
        }
        private const string OpenSceneMenu = "UnMachine/Boss Test/자동 플레이 테스트 (열린 씬)";
        private const string Chapter1Menu = "UnMachine/Boss Test/자동 플레이 테스트 (Chapter_1_Boss)";
        private const string ScenePath = "Assets/Scenes_Main/Chapter_1_Boss.unity";
        private const double StepTimeout = 40.0;
        private const double TotalTimeout = 420.0;
        private const double BattleStartTimeout = 30.0;
        private const double DeathCheckDelay = 1.5;
        private const double TransitionCheckDelay = 0.6;

        private enum Step { WaitBattle, P1, Hit, Groggy, Phase2, C1, C1Brake, C2, C3, C4, Kill, Done }

        // C1 Brake 단계: 플레이어를 공중에 띄워 돌진이 지나가게 → Brake → 짓밟기 → Completed (T57 연출)
        private const float PlayerLiftHeight = 9f; // 보스 키(스케일 3 → 약 6.8)보다 높게, Chapter_1_Boss 천장(바닥+14) 아래
        private static bool _isLiftingPlayer;
        private static Vector2 _playerLiftPosition;
        private static Vector2 _playerOriginalPosition;
        private static int _brakeLogs;

        // 연출 확인 (2026-11-30): 걷기 애니·발걸음, 점프 도약(애니·부스터)·착지 애니, 돌진 예고 띠
        private static int _walkLogs;
        private static bool _isWalkAnimSeen;
        private static int _launchFxOk;
        private static int _landAnimOk;
        private static int _chargeWarningLogs;
        private static int _chargeFxLogs;
        private static bool _isChargeFxComplete;
        private static int _stompWarningLogs;
        private static int _stompFxLogs;

        // 피격 단계 (T35): 보스가 맞을 수 있을 때 TakeDamage(1) → 히트스톱·흰색 번쩍임·복원 확인
        private const string HitWhiteShaderName = "GUI/Text Shader";
        // 점멸은 코루틴(게임 프레임) 기준 → 실제 시간만 보면 에디터가 포커스를 잃어 프레임이 낮을 때 오판 (2026-11-30).
        // 게임 시간 0.4초(점멸 0.2초 + 여유) 와 12프레임(대기 6번 + 여유) 이 둘 다 지난 뒤 검사, 실제 3초면 강제 검사.
        private const float HitCheckGameSeconds = 0.4f;
        private const int HitCheckFrames = 12;
        private const double HitCheckMaxRealSeconds = 3.0;
        private static bool _hasHit;
        private static double _hitAt;
        private static float _hitGameTime;
        private static int _hitFrame;
        private static int _damageLogs;
        private static int _damageLogsBeforeHit;
        private static bool _isHitStopObserved;
        private static bool _isWhiteObserved;
        private static string _hitResult = "(실행 안 됨)";
        private static bool _isHitOk;

        private static Step _step;
        private static double _startTime;
        private static double _stepStart;
        private static int _baseline;
        private static double _nextGroggyTry;
        private static double _transitionCheckAt = -1;
        private static double _deathCheckAt = -1;
        private static bool _isDeathChecked;
        private static bool _isFinished;

        private static BossController _boss;
        private static BossFlowDriver _driver;
        private static BossGroggyDriver _groggy;
        // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState — 자동 테스트 중에만 currentHP 를 최대로 채우고 위치를 옮김 (런타임 값만, CSH 파일 수정 없음)
        private static PlayerState _player;

        // 집계
        private static int _landings;
        private static string _lastLanding = string.Empty;
        private static int _shockwaveHits;
        private static int _offscreenDamage;
        private static int _groggyEntries;
        private static bool _isTintOn;
        private static bool _hasTransition;
        private static readonly int[] ComboEnds = new int[4];
        private static readonly string[] ComboReasons = { "", "", "", "" };
        private static int _signalOk;
        private static int _signalMissing;
        private static bool _hasSignal;
        private static SelectionUnit _signalUnit;
        private static int _errors;
        private static readonly StringBuilder ErrorSamples = new StringBuilder();
        private static readonly StringBuilder StepLog = new StringBuilder();
        private static string _transitionHazards = "(측정 안 됨)";
        private static int _transitionHazardTotal = -1;
        private static string _deathHazards = "(측정 안 됨)";
        private static int _deathHazardTotal = -1;

        static BossBatchPlayTest()
        {
            // 진행 중이거나, 끝난 뒤 Edit 모드 복귀 처리(씬 다시 열기·결과 팝업)가 남아 있으면 다시 연결
            if (!SessionState.GetBool(ActiveKey, false) && string.IsNullOrEmpty(SessionState.GetString(ResultKey, "")))
            {
                return;
            }

            Hook();
            if (SessionState.GetBool(ActiveKey, false) && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // 진행 중이었는데 Edit 모드에서 도메인이 다시 로드됨 = Play 가 도중에 끝남 (Play 중 스크립트 변경 → 재컴파일, Stop 등)
                MarkInterrupted("Play 가 도중에 종료됨 — Play 중 스크립트가 바뀌어 재컴파일됐거나 Stop 을 눌렀습니다. 다시 실행하세요.");
                EditorApplication.delayCall += OnBackToEditMode;
                return;
            }

            if (EditorApplication.isPlaying && SessionState.GetBool(ActiveKey, false))
            {
                BeginRun();
            }
        }

        /// <summary>중단 처리: 진행 끝 표시 + 팝업 문구 + 통합 창 보고서에 이유를 남긴다.</summary>
        private static void MarkInterrupted(string reason)
        {
            SessionState.SetBool(ActiveKey, false);
            SessionState.SetString(ResultKey, "✗ 중단: " + reason);
            SessionState.SetString(LastReportKey, $"[{DateTime.Now:HH:mm}] [BatchPlay] ✗ 중단 — {reason}\n결과: 실패 (중단)");
        }

        // ───────────────────────── 에디터 메뉴 ─────────────────────────

        [MenuItem(OpenSceneMenu)]
        private static void RunOpenScene()
        {
            BossController[] bosses =
                Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (bosses.Length != 1)
            {
                EditorUtility.DisplayDialog("보스 자동 플레이 테스트", $"열린 씬의 BossController 가 {bosses.Length}개입니다.", "확인");
                return;
            }

            if (!bosses[0].TryGetComponent(out BossFlowDriver _))
            {
                EditorUtility.DisplayDialog(
                    "보스 자동 플레이 테스트",
                    "이 씬의 보스에 v2 흐름이 연결되어 있지 않습니다.\n" +
                    "'UnMachine/Boss Setup/열린 씬 보스에 v2 연결' 을 먼저 실행하거나,\n" +
                    "'자동 플레이 테스트 (Chapter_1_Boss)' 메뉴를 쓰세요 (메모리에서만 연결).",
                    "확인");
                return;
            }

            // 연결이 덜 된 씬(참조 누락 → Driver 비활성 → 레거시 BT)이면 시작하지 않는다 (2026-11-30 Test_Boss 에서 P1 무한 대기)
            Selection.activeGameObject = bosses[0].gameObject;
            string check = BossSceneSetupTool.GetCheckReport();
            if (check.Contains("✗"))
            {
                var missing = new StringBuilder();
                foreach (string line in check.Split('\n'))
                {
                    if (line.Contains("✗"))
                    {
                        missing.AppendLine(line.Trim());
                    }
                }

                EditorUtility.DisplayDialog(
                    "보스 자동 플레이 테스트",
                    "이 씬은 연결이 덜 되어 있어 v2 흐름이 켜지지 않습니다:\n\n" + missing +
                    "\n통합 창 ① 준비 → 'v2 연결' 을 누른 뒤 다시 실행하세요.",
                    "확인");
                return;
            }

            SessionState.SetString(ReloadSceneKey, "");
            StartPlay();
        }

        [MenuItem(Chapter1Menu)]
        private static void RunChapter1InEditor()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BossController[] bosses =
                Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (bosses.Length != 1)
            {
                EditorUtility.DisplayDialog("보스 자동 플레이 테스트", $"BossController 가 {bosses.Length}개입니다.", "확인");
                return;
            }

            bool needsSetup = !bosses[0].TryGetComponent(out BossFlowDriver _);
            if (needsSetup)
            {
                Selection.activeGameObject = bosses[0].gameObject;
                InvokeSetup();
            }

            // 메모리에서 연결했으면 끝난 뒤 디스크 상태로 다시 열어 버린다 (저장된 씬은 그대로)
            SessionState.SetString(ReloadSceneKey, needsSetup ? ScenePath : "");
            StartPlay();
        }

        [MenuItem(OpenSceneMenu, true)]
        [MenuItem(Chapter1Menu, true)]
        private static bool ValidateMenu()
        {
            return !EditorApplication.isPlaying && !SessionState.GetBool(ActiveKey, false);
        }

        private static void InvokeSetup()
        {
            MethodInfo setup = typeof(BossSceneSetupTool).GetMethod("Setup", BindingFlags.NonPublic | BindingFlags.Static);
            setup?.Invoke(null, null);
        }

        private static void StartPlay()
        {
            SessionState.SetString(ResultKey, "");
            SessionState.SetBool(ActiveKey, true);
            Hook();
            Debug.Log("[BatchPlay] Play 진입 (자동 플레이 테스트)");
            EditorApplication.EnterPlaymode();
        }

        /// <summary>batchmode 진입점.</summary>
        public static void RunChapter1Play()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BossController[] bosses =
                Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (bosses.Length != 1)
            {
                Debug.LogError($"[BatchPlay] BossController {bosses.Length}개 → 중단");
                EditorApplication.Exit(2);
                return;
            }

            Selection.activeGameObject = bosses[0].gameObject;
            InvokeSetup(); // 메모리에서만 연결 (저장 안 함)
            SessionState.SetString(ReloadSceneKey, "");
            StartPlay();
        }

        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                BeginRun();
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                OnBackToEditMode();
            }
        }

        /// <summary>(에디터) Play 종료 후: 메모리 연결 버리기(씬 다시 열기) → 결과 팝업.</summary>
        private static void OnBackToEditMode()
        {
            if (SessionState.GetBool(ActiveKey, false))
            {
                // 테스트 도중 Play 가 멈춤 (Stop, 또는 Play 중 스크립트 변경으로 재컴파일)
                MarkInterrupted("Play 가 도중에 종료됨 — Stop 을 눌렀거나 Play 중 스크립트가 바뀌었습니다. 다시 실행하세요.");
            }

            string reload = SessionState.GetString(ReloadSceneKey, "");
            if (!string.IsNullOrEmpty(reload))
            {
                SessionState.SetString(ReloadSceneKey, "");
                EditorSceneManager.OpenScene(reload, OpenSceneMode.Single); // 저장하지 않은 연결은 버림
            }

            string result = SessionState.GetString(ResultKey, "");
            if (!string.IsNullOrEmpty(result))
            {
                SessionState.SetString(ResultKey, "");
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorUtility.DisplayDialog("보스 자동 플레이 테스트", result, "확인");
            }
        }

        private static void BeginRun()
        {
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            ResetState();
            _startTime = EditorApplication.timeSinceStartup;
            _stepStart = _startTime;
            _step = Step.WaitBattle;
            _isFinished = false;
            Debug.Log("[BatchPlay] 자동 순회 시작 (전투 시작 대기)");
        }

        /// <summary>에디터에서 여러 번 돌려도 이전 결과가 섞이지 않게 (도메인 리로드가 꺼져 있을 수 있음).</summary>
        private static void ResetState()
        {
            _boss = null;
            _driver = null;
            _groggy = null;
            _player = null;
            _baseline = 0;
            _transitionCheckAt = _deathCheckAt = -1;
            _isDeathChecked = false;
            _landings = _shockwaveHits = _offscreenDamage = _groggyEntries = 0;
            _lastLanding = string.Empty;
            _isTintOn = _hasTransition = false;
            Array.Clear(ComboEnds, 0, ComboEnds.Length);
            for (int i = 0; i < ComboReasons.Length; i++)
            {
                ComboReasons[i] = string.Empty;
            }

            _signalOk = _signalMissing = 0;
            _hasSignal = false;
            _hasHit = _isHitStopObserved = _isWhiteObserved = _isHitOk = false;
            _damageLogs = _damageLogsBeforeHit = 0;
            _isLiftingPlayer = false;
            _brakeLogs = 0;
            _walkLogs = _launchFxOk = _landAnimOk = _chargeWarningLogs = _chargeFxLogs = 0;
            _isChargeFxComplete = false;
            _stompWarningLogs = _stompFxLogs = 0;
            _isWalkAnimSeen = false;
            _hitResult = "(실행 안 됨)";
            _errors = 0;
            ErrorSamples.Clear();
            StepLog.Clear();
            _transitionHazards = _deathHazards = "(측정 안 됨)";
            _transitionHazardTotal = _deathHazardTotal = -1;
        }

        // ───────────────────────── 매 틱 ─────────────────────────

        private static void Tick()
        {
            if (_isFinished || !EditorApplication.isPlaying)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            FindReferences();
            KeepPlayerAlive();
            HoldPlayerLift();
            RunTimedChecks(now);

            if (now - _startTime > TotalTimeout)
            {
                StepLog.AppendLine($"✗ 전체 타임아웃 ({TotalTimeout:F0}초) — 단계 {_step}");
                Finish();
                return;
            }

            if (_driver == null || _boss == null)
            {
                return;
            }

            if (IsStepDone(now))
            {
                StepLog.AppendLine($"✓ {_step} ({now - _stepStart:F1}초)");
                Advance(now);
            }
            else if (now - _stepStart > (_step == Step.WaitBattle ? BattleStartTimeout : StepTimeout))
            {
                StepLog.AppendLine($"✗ {_step} 타임아웃 (보스 상태 {_driver.State}, 패턴 {_driver.DebugPatternName})");
                Advance(now);
            }
        }

        private static void FindReferences()
        {
            if (_driver == null)
            {
                _driver = Object.FindAnyObjectByType<BossFlowDriver>(); // guard-allow: 에디터 테스트 도구
                if (_driver != null)
                {
                    _driver.TryGetComponent(out _boss);
                    _driver.TryGetComponent(out _groggy);
                }
            }

            if (_player == null)
            {
                _player = Object.FindAnyObjectByType<PlayerState>(); // guard-allow: 에디터 테스트 도구
            }
        }

        private static void KeepPlayerAlive()
        {
            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState.currentHP 를 테스트 동안 최대로 유지 (런타임 값만)
            if (_player != null && _player.currentHP < _player.maxHP)
            {
                _player.currentHP = _player.maxHP;
            }
        }

        private static bool IsStepDone(double now)
        {
            switch (_step)
            {
                case Step.WaitBattle:
                    // 등장이 끝났는데 v2 가 꺼져 있으면(Driver 준비 실패 → 레거시 BT) 기다려도 소용없음 → 바로 실패 보고서
                    if (_boss.GetCurrentState() != BossState.Appearing && !_boss.DebugIsFlowV2Active)
                    {
                        StepLog.AppendLine(
                            "✗ v2 흐름이 꺼져 있음 — BossFlowDriver 준비 실패로 레거시 BT 로 동작 중. " +
                            "통합 창 ① 준비 → '연결 상태 검사' 로 ✗ 항목 확인 → 'v2 연결' (Console 의 [BossFlowDriver] 오류 참고)");
                        Finish();
                        return false;
                    }

                    return _boss.DebugIsFlowV2Active && _driver.IsRunning;
                case Step.P1:
                    return _landings > _baseline;
                case Step.Hit:
                    return UpdateHitStep(now);
                case Step.Groggy:
                    if (_groggyEntries <= _baseline && _groggy != null && now >= _nextGroggyTry)
                    {
                        _nextGroggyTry = now + 1.0;
                        for (int i = 0; i < 4; i++)
                        {
                            _groggy.DebugGain(_groggy.DebugWallHitAmount);
                        }
                    }

                    return _groggyEntries > _baseline && _driver.State != BossFlowState.Groggy;
                case Step.Phase2:
                    return _driver.DebugPhase >= 2 && _driver.State != BossFlowState.PhaseTransition;
                case Step.C1:
                    return ComboEnds[0] > _baseline;
                case Step.C1Brake:
                    if (ComboEnds[0] <= _baseline)
                    {
                        return false;
                    }

                    EndPlayerLift();
                    return true;
                case Step.C2:
                case Step.C3:
                case Step.C4:
                    return ComboEnds[ComboIndex(_step)] > _baseline;
                case Step.Kill:
                    return _isDeathChecked;
                default:
                    return false;
            }
        }

        private static void Advance(double now)
        {
            EndPlayerLift(); // C1Brake 가 타임아웃으로 넘어가도 플레이어를 내려놓는다
            _step++;
            _stepStart = now;
            switch (_step)
            {
                case Step.P1:
                    _baseline = _landings;
                    _driver.DebugForceUnit(true, SelectionUnit.P1);
                    break;
                case Step.Hit:
                    _driver.DebugForceUnit(false, SelectionUnit.P1);
                    _hasHit = false;
                    break;
                case Step.Groggy:
                    _driver.DebugForceUnit(false, SelectionUnit.P1);
                    _baseline = _groggyEntries;
                    _nextGroggyTry = now;
                    break;
                case Step.Phase2:
                    if (_driver.DebugPhase < 2)
                    {
                        _boss.DebugSetHpRatio(0.49f);
                    }

                    break;
                case Step.C1Brake:
                    _baseline = ComboEnds[0];
                    BeginPlayerLift();
                    _driver.DebugForceUnit(true, SelectionUnit.C1);
                    break;
                case Step.C1:
                case Step.C2:
                case Step.C3:
                case Step.C4:
                    int index = ComboIndex(_step);
                    _baseline = ComboEnds[index];
                    _driver.DebugForceUnit(true, (SelectionUnit)((int)SelectionUnit.C1 + index));
                    break;
                case Step.Kill:
                    _driver.DebugForceUnit(false, SelectionUnit.P1);
                    _boss.DebugKill();
                    break;
                case Step.Done:
                    Finish();
                    break;
            }

            Debug.Log($"[BatchPlay] 단계 → {_step}");
        }

        private static int ComboIndex(Step step)
        {
            switch (step)
            {
                case Step.C2: return 1;
                case Step.C3: return 2;
                case Step.C4: return 3;
                default: return 0; // C1, C1Brake
            }
        }

        private static void BeginPlayerLift()
        {
            if (_player == null)
            {
                return;
            }

            _playerOriginalPosition = _player.transform.position;
            _playerLiftPosition = _playerOriginalPosition + Vector2.up * PlayerLiftHeight;
            _isLiftingPlayer = true;
        }

        private static void EndPlayerLift()
        {
            if (!_isLiftingPlayer)
            {
                return;
            }

            _isLiftingPlayer = false;
            if (_player != null)
            {
                _player.transform.position = _playerOriginalPosition;
            }
        }

        /// <summary>매 틱 플레이어를 공중에 고정 (돌진 판정 박스 위로). 물리 속도도 0.</summary>
        private static void HoldPlayerLift()
        {
            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH 플레이어 위치·Rigidbody2D 속도를 테스트 동안 덮어씀 (런타임 값만)
            if (!_isLiftingPlayer || _player == null)
            {
                return;
            }

            if (_player.TryGetComponent(out Rigidbody2D body))
            {
                body.position = _playerLiftPosition;
                body.linearVelocity = Vector2.zero;
            }

            _player.transform.position = _playerLiftPosition;
        }

        /// <summary>피격 단계: 맞을 수 있는 상태가 되면 1회 때리고, 번쩍임 동안 흰색을 관찰, 0.5초 뒤 복원을 검사.</summary>
        private static bool UpdateHitStep(double now)
        {
            if (!_hasHit)
            {
                BossFlowState state = _driver.State;
                bool isDamageable = (state == BossFlowState.Resting || state == BossFlowState.Punishable
                                     || state == BossFlowState.Telegraph || state == BossFlowState.Idle)
                                    && !_boss.DebugIsUntargetable;
                if (!isDamageable)
                {
                    return false;
                }

                _damageLogsBeforeHit = _damageLogs;
                _boss.TakeDamage(1f);
                _isHitStopObserved = UnMachine.Core.GameClock.IsHitStopped;
                _isWhiteObserved = CountWhiteOrHidden(out _) > 0;
                _hitAt = now;
                _hitGameTime = Time.time;
                _hitFrame = Time.frameCount;
                _hasHit = true;
                return false;
            }

            bool isBlinkWindowOver = Time.time >= _hitGameTime + HitCheckGameSeconds
                                     && Time.frameCount >= _hitFrame + HitCheckFrames;
            if (!isBlinkWindowOver && now < _hitAt + HitCheckMaxRealSeconds)
            {
                _isWhiteObserved |= CountWhiteOrHidden(out _) > 0;
                return false;
            }

            int stuck = CountWhiteOrHidden(out int total);
            bool isDamaged = _damageLogs > _damageLogsBeforeHit;
            _isHitOk = isDamaged && _isHitStopObserved && _isWhiteObserved && stuck == 0;
            _hitResult = $"피해 로그 {(isDamaged ? "O" : "X")} · 히트스톱 {(_isHitStopObserved ? "O" : "X")} · " +
                         $"흰색 번쩍임 {(_isWhiteObserved ? "O" : "X")} · 점멸 뒤(게임 {Time.time - _hitGameTime:F2}초 · " +
                         $"{Time.frameCount - _hitFrame}프레임) 흰색/숨김 남음 {stuck}/{total}";
            return true;
        }

        /// <summary>보스 스프라이트 중 흰 실루엣 머티리얼이거나 꺼진 것의 수.</summary>
        private static int CountWhiteOrHidden(out int total)
        {
            SpriteRenderer[] renderers = _boss.GetComponentsInChildren<SpriteRenderer>();
            total = renderers.Length;
            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Material material = renderers[i].sharedMaterial;
                bool isWhite = material != null && material.shader != null && material.shader.name == HitWhiteShaderName;
                if (isWhite || !renderers[i].enabled)
                {
                    count++;
                }
            }

            return count;
        }

        private static void RunTimedChecks(double now)
        {
            if (_boss != null && _deathCheckAt < 0 && !_isDeathChecked && _boss.GetCurrentState() == BossState.Dead)
            {
                _deathCheckAt = now + DeathCheckDelay;
            }

            if (_transitionCheckAt > 0 && now >= _transitionCheckAt)
            {
                _transitionCheckAt = -1;
                _transitionHazards = CountHazards(false, out _transitionHazardTotal);
            }

            if (_deathCheckAt > 0 && now >= _deathCheckAt)
            {
                _deathCheckAt = -1;
                _isDeathChecked = true;
                _deathHazards = CountHazards(true, out _deathHazardTotal);
            }
        }

        // ───────────────────────── 로그 판정 ─────────────────────────

        private static void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errors++;
                if (_errors <= 5)
                {
                    int nl = message.IndexOf('\n');
                    ErrorSamples.AppendLine("    - " + (nl >= 0 ? message.Substring(0, nl) : message));
                }
            }

            if (string.IsNullOrEmpty(message) || message.StartsWith("[BatchPlay]", StringComparison.Ordinal))
            {
                return;
            }

            if (message.StartsWith("[Boss] 돌진 Brake 정지", StringComparison.Ordinal))
            {
                _brakeLogs++;
            }
            else if (message.StartsWith("[BossWalkFx] 걷기 시작", StringComparison.Ordinal))
            {
                _walkLogs++;
                _isWalkAnimSeen |= message.Contains("Walk 애니 O");
            }
            else if (message.StartsWith("[Boss] 돌진 예고 띠 ON", StringComparison.Ordinal))
            {
                _chargeWarningLogs++;
            }
            else if (message.StartsWith("[ChargeFx] 점화", StringComparison.Ordinal))
            {
                _chargeFxLogs++;
                _isChargeFxComplete |= !message.Contains("없음");
            }
            else if (message.StartsWith("[Boss] 짓밟기 예고 범위 ON", StringComparison.Ordinal))
            {
                _stompWarningLogs++;
            }
            else if (message.StartsWith("[Boss] OnStompImpact", StringComparison.Ordinal) && message.Contains("바닥 섬광 O"))
            {
                _stompFxLogs++;
            }
            else if (message.StartsWith("[JumpSlam] 도약", StringComparison.Ordinal))
            {
                if (message.Contains("애니 O") && message.Contains("부스터 O"))
                {
                    _launchFxOk++;
                }
            }
            else if (message.StartsWith("[JumpSlam] 착지", StringComparison.Ordinal))
            {
                _landings++;
                _lastLanding = message;
                if (message.Contains("착지 애니 O"))
                {
                    _landAnimOk++;
                }
            }
            else if (message.StartsWith("[BossShockwave] 플레이어 적중", StringComparison.Ordinal))
            {
                _shockwaveHits++;
            }
            else if (message.StartsWith("[Boss] 피해", StringComparison.Ordinal))
            {
                _damageLogs++;
                if (_driver != null && (_driver.DebugJumpSlamPhase == JumpSlamPhase.Tracking
                                        || _driver.DebugJumpSlamPhase == JumpSlamPhase.Locked))
                {
                    _offscreenDamage++;
                }
            }
            else if (message.Contains("EnterGroggy → True"))
            {
                _groggyEntries++;
            }
            else if (message.Contains("2P 붉은 틴트 On"))
            {
                _isTintOn = true;
            }
            else if (message.StartsWith("[Boss] PhaseTransition 진입", StringComparison.Ordinal))
            {
                _hasTransition = true;
                _transitionCheckAt = EditorApplication.timeSinceStartup + TransitionCheckDelay;
            }
            else if (message.StartsWith("[ComboSignal] ", StringComparison.Ordinal))
            {
                _hasSignal = Enum.TryParse(message.Substring("[ComboSignal] ".Length, 2), out _signalUnit);
            }
            else if (message.StartsWith("[Combo ", StringComparison.Ordinal)
                     && Enum.TryParse(message.Substring("[Combo ".Length, 2), out SelectionUnit unit)
                     && unit >= SelectionUnit.C1)
            {
                int index = unit - SelectionUnit.C1;
                if (message.Contains("단계 1/"))
                {
                    if (_hasSignal && _signalUnit == unit)
                    {
                        _signalOk++;
                    }
                    else
                    {
                        _signalMissing++;
                    }

                    _hasSignal = false;
                }
                else
                {
                    int start = message.IndexOf("끝 (", StringComparison.Ordinal);
                    if (start >= 0)
                    {
                        start += 3;
                        int end = message.IndexOf(')', start);
                        string reason = end > start ? message.Substring(start, end - start) : "?";
                        ComboEnds[index]++;
                        if (!ComboReasons[index].Contains(reason))
                        {
                            ComboReasons[index] += (ComboReasons[index].Length > 0 ? "," : "") + reason;
                        }
                    }
                }
            }
        }

        // ───────────────────────── 결과 ─────────────────────────

        private static string CountHazards(bool includeDrones, out int total)
        {
            int cannonballs = CountActive<HowitzerCannonball>();
            int projectiles = CountActive<BossProjectile>();
            int energy = CountActive<EnergyBullet>();
            int markers = _boss != null ? _boss.DebugCountActiveWarningMarkers() : 0;
            int shockwaves = _driver != null ? _driver.DebugActiveShockwaveCount : 0;
            int drones = includeDrones
                ? CountActive<BossDrone>() + CountActive<BodyDrone>() + CountActive<ConductorDrone>()
                : 0;
            total = cannonballs + projectiles + energy + markers + shockwaves + drones;
            return $"합계 {total} = 포탄 {cannonballs} · 총알/파편 {projectiles} · 에너지탄 {energy} · 마커 {markers} · " +
                   $"충격파 {shockwaves}" + (includeDrones ? $" · 드론 {drones}" : "");
        }

        private static int CountActive<T>() where T : Component
        {
            T[] found = Object.FindObjectsByType<T>(FindObjectsSortMode.None); // guard-allow: 에디터 테스트 도구
            int count = 0;
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i].gameObject.activeInHierarchy)
                {
                    count++;
                }
            }

            return count;
        }

        private static void Finish()
        {
            if (_isFinished)
            {
                return;
            }

            _isFinished = true;
            int fails = 0;
            var r = new StringBuilder("[BatchPlay] ===== 보스 자동 플레이 결과 (Chapter_1_Boss, 저장 안 함) =====\n");

            void Check(bool ok, string label)
            {
                if (!ok)
                {
                    fails++;
                }

                r.AppendLine($"  {(ok ? "✓" : "✗")} {label}");
            }

            Check(_landings > 0, $"P1 착지 {_landings}회 (마지막: {_lastLanding})");
            Check(_launchFxOk > 0, $"점프 도약 연출 (Jumping 애니 + 부스터) {_launchFxOk}회");
            Check(_landAnimOk > 0, $"착지 Lending 애니 {_landAnimOk}회");
            Check(_walkLogs > 0 && _isWalkAnimSeen, $"휴식 걷기 연출 {_walkLogs}회 · Walk 애니 {(_isWalkAnimSeen ? "O" : "X")}");
            Check(_chargeWarningLogs > 0, $"돌진 예고 띠 {_chargeWarningLogs}회");
            Check(_chargeFxLogs > 0 && _isChargeFxComplete, $"돌진 코드 연출 (잔상·속도선·앞 파동) {_chargeFxLogs}회");
            Check(_stompWarningLogs > 0, $"짓밟기 예고 범위 {_stompWarningLogs}회");
            Check(_stompFxLogs > 0, $"짓밟기 내려찍기 연출 (히트스톱·흙먼지·파편·섬광) {_stompFxLogs}회");
            Check(_offscreenDamage == 0, $"화면 밖 피해 {_offscreenDamage} (플레이어가 공격하지 않으므로 참고용)");
            r.AppendLine($"  · 충격파 적중 {_shockwaveHits}회 (플레이어가 그림자 안에 서 있으면 0 이 정상)");
            Check(_isHitOk, $"T35 피격: {_hitResult}");
            Check(_groggyEntries > 0, $"그로기 진입 {_groggyEntries}회");
            Check(_hasTransition && _isTintOn, $"2P 전환 {_hasTransition} + 붉은 틴트 {_isTintOn}");
            Check(_transitionHazardTotal == 0, $"전환 직후 남은 탄 (드론 제외): {_transitionHazards}");
            for (int i = 0; i < 4; i++)
            {
                Check(ComboEnds[i] > 0, $"C{i + 1} 끝 {ComboEnds[i]}회 ({ComboReasons[i]})");
            }

            // C1 두 경로: 지나침 → Brake → 짓밟기 (Completed) / 돌진 명중 → 짓밟기 생략 (ChargeHitPlayer). 2회 실행 합산
            bool isBraked = _brakeLogs > 0;
            bool isC1Completed = ComboReasons[0].Contains("Completed");
            Check(isBraked && isC1Completed,
                $"C1 Brake 경로: Brake 로그 {_brakeLogs}회 · Completed {(isC1Completed ? "O" : "X")}");
            r.AppendLine($"  · C1 명중 경로(ChargeHitPlayer) {(ComboReasons[0].Contains("ChargeHitPlayer") ? "O" : "이번엔 안 나옴")}");
            Check(_signalMissing == 0 && _signalOk > 0, $"콤보 신호 먼저 {_signalOk} / 없음 {_signalMissing}");
            Check(_deathHazardTotal == 0, $"사망 후 남은 것: {_deathHazards}");
            Check(_errors == 0, $"Console 에러·예외 {_errors}개");
            if (_errors > 0)
            {
                r.Append(ErrorSamples);
            }

            r.AppendLine("  단계:");
            r.Append(StepLog);
            r.AppendLine($"[BatchPlay] 결과: 실패 {fails}, 소요 {EditorApplication.timeSinceStartup - _startTime:F0}초");
            string report = r.ToString();
            Debug.Log(report);
            SessionState.SetString(LastReportKey, $"[{DateTime.Now:HH:mm}] " + report);

            SessionState.SetBool(ActiveKey, false);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(fails == 0 ? 0 : 1);
                return;
            }

            // 에디터: 보고서 클립보드 복사 → Play 종료 → (Edit 모드에서) 씬 복원·팝업
            EditorGUIUtility.systemCopyBuffer = report;
            SessionState.SetString(
                ResultKey,
                (fails == 0 ? "✓ 전부 통과" : $"✗ 실패 {fails}개") +
                $" ({EditorApplication.timeSinceStartup - _startTime:F0}초)\n\n" +
                "자세한 보고서는 Console 과 클립보드에 있습니다 (채팅에 붙여넣기).");
            EditorApplication.ExitPlaymode();
        }
    }
}
