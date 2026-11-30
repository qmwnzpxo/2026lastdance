using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnMachine.Boss
{
    /// <summary>
    /// 보스전 중 플레이어가 죽으면 화면을 어둡게 한 뒤 보스 씬을 다시 불러 처음부터 시작한다 (BUG-037).
    /// 예전에는 PlayerState 가 0.85초 뒤 체력을 채워 부활시키고 보스 HP 는 그대로 이어졌다.
    /// </summary>
    /// <remarks>
    /// PlayerState.Respawn(사망 0.85초 뒤)보다 먼저 씬을 불러와야 부활 장면이 보이지 않는다 → 대기 + 페이드 합을 그보다 짧게 둔다.
    /// 칩은 SectionSave 가 씬을 열 때 복원한다. HP·스태미나·게이지는 기존 부활처럼 가득 채운다
    /// (저장 시점 HP 가 낮으면 재도전할 때마다 낮은 HP 로 시작하게 되므로).
    /// </remarks>
    public sealed class BossBattleRestart
    {
        private const int OverlaySortingOrder = 32000; // HUD·대화창보다 위

        // 재시작으로 다시 연 씬의 경로. 그 씬의 보스가 시작할 때 1회 쓰고 비운다.
        private static string _pendingScenePath;

        private readonly BossController _boss;
        private readonly PlayerState _player;
        private readonly float _delaySeconds;
        private readonly float _fadeSeconds;
        private bool _isRestarting;
        private bool _isUnavailable;

        /// <summary>재시작 감시를 만든다.</summary>
        /// <param name="delaySeconds">사망 후 페이드 시작까지 (실제 초).</param>
        /// <param name="fadeSeconds">페이드 길이 (실제 초).</param>
        public BossBattleRestart(BossController boss, PlayerState player, float delaySeconds, float fadeSeconds)
        {
            if (boss == null)
            {
                throw new ArgumentNullException(nameof(boss));
            }

            if (player == null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            _boss = boss;
            _player = player;
            _delaySeconds = Mathf.Max(0f, delaySeconds);
            _fadeSeconds = Mathf.Max(0f, fadeSeconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _pendingScenePath = null;
        }

        /// <summary>
        /// 이 씬이 사망 후 재시작으로 열렸는지 (<see cref="ApplyPendingRestore"/> 뒤에 읽는다). 등장 컷씬 건너뛰기용.
        /// (2026-11-30 최상희 추가: BossController 가 재시작 때 등장 컷씬을 건너뛰도록. 재시작 판정 자체는 그대로)
        /// </summary>
        public bool IsRestarted { get; private set; }

        /// <summary>재시작으로 열린 씬이면 플레이어 HP·스태미나·게이지를 채운다 (보스 Start 에서 1회).</summary>
        public void ApplyPendingRestore()
        {
            bool isRestarted = _pendingScenePath != null && _pendingScenePath == _boss.gameObject.scene.path;
            _pendingScenePath = null;
            IsRestarted = isRestarted; // 2026-11-30 최상희 추가
            if (!isRestarted)
            {
                return;
            }

            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState — 공개 값만 설정 (원본 수정 없음)
            _player.currentHP = _player.maxHP;
            _player.stamina = _player.maxStamina;
            _player.isExhausted = false;
            _player.AddDashGauge(_player.MaxDashGauge);
            GameLog.Info("[BossRestart] 보스전 다시 시작 (플레이어 HP·스태미나·게이지 회복)", _boss);
        }

        /// <summary>매 프레임: 전투 중 사망을 감지하면 재시작을 시작한다.</summary>
        public void Tick()
        {
            if (_isRestarting || _isUnavailable || _player == null || !_player.isDead || !IsBattleRunning())
            {
                return;
            }

            string scenePath = _boss.gameObject.scene.path;
            if (!Application.CanStreamedLevelBeLoaded(scenePath))
            {
                _isUnavailable = true; // 테스트 씬 등 Build Settings 에 없는 씬: 기존 부활 그대로
                GameLog.Warn($"[BossRestart] '{scenePath}' 가 Build Settings 에 없음 → 재시작 안 함", _boss);
                return;
            }

            _isRestarting = true;
            RestartAsync(scenePath, _boss.destroyCancellationToken).Forget();
        }

        private bool IsBattleRunning()
        {
            if (_boss == null)
            {
                return false;
            }

            BossState state = _boss.GetCurrentState();
            return state != BossState.Appearing && state != BossState.Dead;
        }

        private async UniTaskVoid RestartAsync(string scenePath, CancellationToken ct)
        {
            GameLog.Info("[BossRestart] 플레이어 사망 → 보스전 다시 시작", _boss);
            GameObject overlay = null;
            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(_delaySeconds), ignoreTimeScale: true, cancellationToken: ct);
                overlay = CreateOverlay(out Image image);

                float elapsed = 0f;
                while (elapsed < _fadeSeconds && IsBattleRunning())
                {
                    image.color = new Color(0f, 0f, 0f, elapsed / _fadeSeconds);
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                    elapsed += Time.unscaledDeltaTime;
                }

                if (!IsBattleRunning())
                {
                    // 동시에 보스도 죽음: 클리어가 우선 (BossDeathSceneTransition 이 다음 씬으로)
                    GameLog.Info("[BossRestart] 보스 사망 → 다시 시작 취소", _boss);
                    return;
                }

                image.color = Color.black;
                _pendingScenePath = scenePath;
                overlay = null; // 씬과 함께 파괴됨. 새 씬이 뜰 때까지 검은 화면 유지
                SceneManager.LoadScene(scenePath);
            }
            catch (OperationCanceledException)
            {
                // 씬 종료
            }
            finally
            {
                if (overlay != null)
                {
                    Object.Destroy(overlay);
                }
            }
        }

        private static GameObject CreateOverlay(out Image image)
        {
            var root = new GameObject("BossRestartFade");
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = OverlaySortingOrder;

            var child = new GameObject("Black", typeof(RectTransform));
            child.transform.SetParent(root.transform, false);
            image = child.AddComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return root;
        }
    }
}
