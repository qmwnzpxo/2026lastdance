using DialogSystem.CinematicDialogue;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace UnMachine.UI
{
    /// <summary>
    /// ESC 일시정지 메뉴. 씬에 배치하지 않아도 게임 씬이 열릴 때 자동으로 생긴다 (메인·로딩 씬 제외, 씬과 함께 사라짐).
    /// 켜지면 모든 게임 시간이 멈춘다:
    ///   - Time.timeScale 0 → 물리·애니메이터·보스 흐름(GameClock World)·코루틴·UniTask 지연
    ///   - CustomTimeManager 전 카테고리 배율 0 → 실제 시간(unscaled) 기준으로 도는 플레이어·적 로직
    ///   - PlayerInputLock → 플레이어 입력 무시 / AudioListener.pause → 소리
    /// 대화 중·보스 등장 컷씬 중에는 ESC 가 원래 동작(건너뛰기)을 하도록 열지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenu : MonoBehaviour
    {
        private const string MainSceneName = "Main";
        private const string FreezeTag = "PauseMenu";

        // 대사·컷신이 끝난 뒤 이 시간(실제 초) 동안은 ESC 로 메뉴를 안 연다 → 건너뛰려고 ESC 를 연타해도 메뉴가 안 켜짐
        private const float SkipGraceSeconds = 0.3f;
        // 한 프레임에 줄어드는 최대치. 컷씬 직후 전투 시작 같은 긴 프레임(0.5초+) 하나로 창이 통째로 사라지지 않게
        private const float MaxGraceStep = 0.05f;

        private static PauseMenu s_current;

        private PauseMenuView _view;
        private AudioMixer _mixer;
        private BossController _boss;
        private PlayerState _player;
        private bool _isPaused;
        private float _timeScaleBeforePause = 1f;
        private CustomTimeManager.Handle _freeze;
        private bool _cursorVisibleBeforePause;
        private CursorLockMode _cursorLockBeforePause;

        // 대사·컷신(ESC = 건너뛰기)이 끝난 뒤 메뉴를 막는 남은 시간 (LateUpdate 에서 갱신)
        private float _skipGraceRemaining;

        /// <summary>지금 일시정지 중인지 (다른 시스템이 ESC 를 피할 때 확인용).</summary>
        public static bool IsPaused => s_current != null && s_current._isPaused;

        // ───────────── 자동 생성 ─────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            CreateFor(SceneManager.GetActiveScene()); // 첫 씬은 sceneLoaded 가 이미 지나감
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                CreateFor(scene);
            }
        }

        private static void CreateFor(Scene scene)
        {
            if (!scene.IsValid() || scene.name == MainSceneName || scene.name == SceneLoader.DefaultLoadingSceneName)
            {
                return;
            }

            if (s_current != null && s_current.gameObject.scene == scene)
            {
                return;
            }

            var go = new GameObject("[PauseMenu]");
            SceneManager.MoveGameObjectToScene(go, scene); // 씬이 바뀌면 함께 사라지도록 (DontDestroyOnLoad 아님)
            s_current = go.AddComponent<PauseMenu>();
        }

        // ───────────── 생명주기 ─────────────

        private void Awake()
        {
            EnsureEventSystem();
            _view = PauseMenuView.Build(transform, new PauseMenuView.Callbacks
            {
                Resume = Resume,
                OpenSettings = OpenSettings,
                AskMain = () => _view.ShowPage(PauseMenuView.Page.ConfirmMain),
                ConfirmMain = GoToMain,
                Back = Back,
                VolumeChanged = (channel, volume) => PauseAudioSettings.Set(_mixer, channel, volume),
                ToggleRunChanged = isOn => RunSettings.ToggleRun = isOn,
            });
        }

        private void Start()
        {
            // 씬 오브젝트 Awake 뒤 1회 (런타임 검색은 초기화에서만)
            _mixer = PauseAudioSettings.FindMixer();
            _boss = FindAnyObjectByType<BossController>();
            _player = FindAnyObjectByType<PlayerState>();
            if (_mixer == null)
            {
                GameLog.Warn("[PauseMenu] 씬에서 AudioMixer 를 못 찾음 → 볼륨은 저장만 하고 메인 메뉴 설정에서 적용됨", this);
            }
        }

        private void OnDestroy()
        {
            if (_isPaused)
            {
                RestoreGameTime(); // 일시정지 중 씬이 닫혀도 시간·소리·입력이 멈춘 채 남지 않게
            }

            if (s_current == this)
            {
                s_current = null;
            }
        }

        // 모든 Update·UniTask 가 끝난 프레임 끝에 기록 → 다음 프레임 ESC 판정에 쓴다.
        // 같은 프레임에서 대사·컷신 쪽이 먼저 ESC 를 처리해 상태가 이미 바뀌었어도,
        // "직전 프레임까지 진행 중이었다"는 기록으로 그 ESC 를 건너뛰기용으로 본다 (Update 실행 순서와 무관).
        private void LateUpdate()
        {
            if (IsSkippableActive())
            {
                _skipGraceRemaining = SkipGraceSeconds;
            }
            else if (_skipGraceRemaining > 0f)
            {
                _skipGraceRemaining -= Mathf.Min(Time.unscaledDeltaTime, MaxGraceStep);
            }
        }

        private void Update()
        {
            // 레거시 Input: 프로젝트 입력 처리 = Both, 플레이어·대화도 레거시 Input 사용
            if (!Input.GetKeyDown(KeyCode.Escape))
            {
                return;
            }

            if (_isPaused)
            {
                Back();
            }
            else if (CanOpen())
            {
                Pause();
            }
        }

        // ───────────── 열기·닫기 ─────────────

        private bool CanOpen()
        {
            if (SceneLoader.HasPendingTarget || Time.timeScale <= 0f)
            {
                return false; // 씬 전환 중이거나 다른 곳에서 이미 멈춤
            }

            // 대사·컷신 중이거나, 직전 프레임까지 진행 중이었거나(같은 ESC 로 방금 건너뜀), 끝난 지 얼마 안 됨(연타)
            if (IsSkippableActive() || _skipGraceRemaining > 0f)
            {
                return false;
            }

            if (_player == null)
            {
                return true;
            }

            // 사망 연출·재시작 중엔 열지 않음.
            // 대시·빨강 칩 중엔 열지 않음: 입력 잠금이 걸리면 PlayerDash 가 진행 중인 대시·기록을 취소하므로 (CSH 동작)
            return !_player.isDead && !_player.isDashing && !_player.isRedDashRecording && !_player.isRedDashPlaying;
        }

        // ESC 가 메뉴 대신 건너뛰기로 쓰이는 상태: 대화 재생 중 / 보스 등장 컷씬(재시작 대기 포함)
        private bool IsSkippableActive()
        {
            DialogueManager dialogue = DialogueManager.Instance;
            if (dialogue != null && dialogue.PlaybackCts != null)
            {
                return true;
            }

            return _boss != null && _boss.gameObject.activeInHierarchy && _boss.GetCurrentState() == BossState.Appearing;
        }

        private void Pause()
        {
            _isPaused = true;
            _timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            PlayerInputLock.SetLocked(this, true);
            // ★ [현민(LHM) 작업 · 외부 스크립트] Scripts/CustomTimeManager(공용) — 전 카테고리 배율 요청·해제만 (원본 수정 없음)
            CustomTimeManager time = CustomTimeManager.Instance;
            if (time != null)
            {
                _freeze = time.RequestAll(0f, 0f, FreezeTag);
            }

            _cursorVisibleBeforePause = Cursor.visible;
            _cursorLockBeforePause = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            _view.SetVisible(true);
            GameLog.Info("[PauseMenu] 일시정지", this);
        }

        private void Resume()
        {
            if (!_isPaused)
            {
                return;
            }

            _view.SetVisible(false);
            RestoreGameTime();
            PlayerPrefs.Save(); // 설정에서 바꾼 볼륨을 디스크에
            GameLog.Info("[PauseMenu] 계속하기", this);
        }

        private void RestoreGameTime()
        {
            _isPaused = false;
            Time.timeScale = _timeScaleBeforePause > 0f ? _timeScaleBeforePause : 1f;
            AudioListener.pause = false;
            PlayerInputLock.SetLocked(this, false);
            CustomTimeManager time = CustomTimeManager.Instance;
            if (time != null)
            {
                time.Release(ref _freeze);
            }

            Cursor.visible = _cursorVisibleBeforePause;
            Cursor.lockState = _cursorLockBeforePause;
        }

        // ESC·뒤로·취소: 확인/설정 → 메인 페이지, 메인 페이지 → 계속하기
        private void Back()
        {
            if (_view.Current == PauseMenuView.Page.Main)
            {
                Resume();
            }
            else
            {
                PlayerPrefs.Save();
                _view.ShowPage(PauseMenuView.Page.Main);
            }
        }

        private void OpenSettings()
        {
            var volumes = new float[PauseAudioSettings.ChannelCount];
            for (int i = 0; i < volumes.Length; i++)
            {
                volumes[i] = PauseAudioSettings.Get((PauseAudioSettings.Channel)i);
            }

            _view.SyncSettings(volumes, RunSettings.ToggleRun);
            _view.ShowPage(PauseMenuView.Page.Settings);
        }

        private void GoToMain()
        {
            Resume(); // 시간·소리·입력을 먼저 되돌린다 (SceneLoader 도 timeScale 을 1 로 맞춤)
            GameLog.Info("[PauseMenu] 메인화면으로", this);
            SceneLoader.LoadScene(MainSceneName);
        }

        // 클릭·키보드 선택에 EventSystem 이 필요. 씬에 없으면 이 오브젝트 밑에 만든다 (씬과 함께 사라짐).
        private void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var go = new GameObject("EventSystem (PauseMenu)", typeof(EventSystem), typeof(StandaloneInputModule));
            go.transform.SetParent(transform, false);
        }
    }
}
