using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using BossBT;
using BossSystem;
using UnMachine;

/// <summary>
/// 보스 상태 열거형
/// </summary>
public enum BossState
{
    Idle,        // 기본 대기
    Appearing,   // 등장 연출 (무적 판정)
    Attacking,   // 공격/콤보 진행 중
    Resting,     // 콤보 후 2초 휴식
    BoosterJump, // 부스터 점프 이동 중
    Hit,         // 피격
    Dead,        // 사망
    Walk,        // 걷기 이동 상태 추가

    // ── v2 흐름 상태 (T31, useFlowV2 On 일 때만 사용). Animator State 정수와 같아서 맨 끝에 고정값으로 둔다 ──
    Telegraph = 8,       // 패턴 예고
    Punishable = 9,      // 반격 틈 (피해 ×1.2)
    Stunned = 10,        // 벽 충돌 기절 (피해 ×1.2)
    Groggy = 11,         // 그로기 (피해 ×1.5)
    PhaseTransition = 12 // 페이즈 전환 〔임시값: 상태명〕
}


/// <summary>
/// 공격 패턴 열거형
/// </summary>
public enum AttackPattern
{
    Stomp,
    MachinegunBurst,
    MachinegunRapid,
    Howitzer,
    Cannon,
    Charge,
    DroneSpawn,          // 드론 소환 (보스 내부 → 머리 위 상승 등장)
    Wait3Sec             // 돌진-대기-돌진 콤보 내 3초 대기 전용
}


/// <summary>
/// 보스 컨트롤러 - FSM 상태 머신 + Behavior Tree 하이브리드 구조
/// FSM: 보스 생애주기와 페이즈 전환 관리
/// BT: Attacking 상태 내부에서 공격 패턴 결정
/// </summary>
public class BossController : MonoBehaviour, IDamageable
{
    [Header("보스 기본 스탯")]
    [SerializeField] private float maxHP = 500f;
    [SerializeField] private float walkSpeed = 3f;
    [SerializeField] private float boosterJumpSpeed = 10f;
    [SerializeField] private float attackPower = 3f;

    [Header("참조 컴포넌트")]
    [SerializeField] private Transform player;
    [SerializeField] private Animator animator;
    [SerializeField] private Rigidbody2D rb2d;
    [SerializeField] private BossHealthBar healthBar;
    [SerializeField] private BossAttackPatterns attackPatterns;

    [Header("오브젝트 풀")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private GameObject cannonballPrefab;
    [SerializeField] private GameObject warningMarkerPrefab;  // 곡사포 경고 마커
    [SerializeField] private GameObject airBurstPelletPrefab; // AirBurst 파편 프리팹
    [SerializeField] private GameObject bouncePelletPrefab;   // BounceBlast 파편 프리팹
    [SerializeField] private int poolSize = 50;

    [Header("이펙트")]
    [SerializeField] private GameObject phaseTransitionEffect;
    [SerializeField] private GameObject deathEffect;

    [Header("피격 무적 설정")]
    [Tooltip("피격 시 깜빡일 SpriteRenderer 목록 (비워두면 자신 및 자식 자동 검색)")]
    [SerializeField] private SpriteRenderer[] hitFlashSprites;
    [Tooltip("피격 후 무적 지속 시간 (초)")]
    [SerializeField] private float hitInvincibilityDuration = 0.2f;
    [Tooltip("무적 중 깜빡임 횟수")]
    [SerializeField] private int hitFlashCount = 3;

    [Header("v2 피격 연출 (T35)")]
    [Tooltip("v2: 피격 히트스톱(초). spec: boss.md 5장 Hit 0.05초. 플레이어 공격 히트스톱과 겹치면 긴 쪽 유지")]
    [SerializeField] private float _hitStopSeconds = 0.05f;
    [Tooltip("v2: 점멸의 '꺼짐' 대신 쓸 흰색 머티리얼. 비우면 GUI/Text Shader 로 흰 실루엣을 만든다. spec: boss.md 5장 Hit 흰색 번쩍임")]
    [SerializeField] private Material _hitWhiteMaterial;

    [Header("v2 기절·그로기 자세")]
    [Tooltip("Stunned·Groggy 동안 멈춰 둘 Animator 상태. spec: boss.md 2장 lending = 벽 충돌 기절·그로기")]
    [SerializeField] private string _downPoseState = "Lending";
    [Tooltip("그 상태의 이 지점(0~1)에서 멈춘다. Lending → Idle 전이 Exit Time(0.5)보다 앞이어야 일어서지 않음 (0.4 = 주저앉은 3번째 프레임)")]
    [SerializeField, Range(0f, 1f)] private float _downPoseHoldNormalized = 0.4f;

    private bool _isDownPoseHeld;   // Stunned·Groggy 자세 유지 중
    private bool _isDownPoseFrozen; // 멈춤 지점에 도달해 속도 0

    private Material _runtimeHitWhiteMaterial;
    private Material[] _hitOriginalMaterials;
    private bool _isHitWhite;

    [Header("오디오 설정")]
    [Tooltip("배틀 BGM 재생용 AudioSource (지정 안할 시 자동 검색)")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("보스 전투용 루프형 배경음악(BGM)")]
    [SerializeField] private AudioClip battleBGM;

    [Header("부스터 설정 (비행 이동)")]
    [Tooltip("보스 부스터용 이펙트 GameObject (활성화/비활성화로 제어)")]
    [SerializeField] private GameObject boosterEffect;
    [Tooltip("부스터 이펙트가 위치할 기준점 (보스 뒤편 등에 배치한 빈 GameObject의 Transform)")]
    [SerializeField] private Transform boosterEffectPoint;
    [Tooltip("부스터 이펙트의 크기(Scale) 조절 변수")]
    [SerializeField] private Vector3 boosterEffectScale = Vector3.one;
    [Tooltip("부스터 이펙트의 회전(Euler Angles) 조절 변수 (X축 등 회전 각도 제어용)")]
    [SerializeField] private Vector3 boosterEffectRotation = Vector3.zero;




    [Tooltip("보스 이동 시 출력할 부스터 사운드")]
    [SerializeField] private AudioClip boosterSound;
    [Tooltip("부스터 사운드 전용 AudioSource (지정 안할 시 자동 생성하여 루핑 재생)")]
    [SerializeField] private AudioSource boosterAudioSource;

    private bool isBoosterActive = false;
    private bool _isBoosterFxOn = false; // 부스터 이펙트·소리만 (v2 SetBoosterFx, 2026-11-30)
    private GameObject instantiatedBoosterEffect;






    [Header("드론 설정")]
    [SerializeField] private GameObject dronePrefab;
    [SerializeField] private Transform droneSpawnOrigin;
    [SerializeField] private Vector3 droneRiseTargetOffset = new Vector3(0f, 3f, 0f);
    [SerializeField] private float droneRiseSpeed = 5f;
    [SerializeField] private float droneSpawnAnticipationTime = 0.4f;
    [SerializeField] private int maxDroneCount = 2;

    [Header("등장 컷씬 (2026-11-30)")]
    [Tooltip("켜면 새 등장 컷씬 (시네마틱 바·그림자 경고·가속 낙하·충격·포효·이름 타이틀, Esc/Enter 건너뛰기). 끄면 예전 2초 낙하")]
    [SerializeField] private bool _useIntroCutscene = true;
    [SerializeField] private string _introTitle = "판타스틱 베이비";
    [SerializeField] private string _introSubtitle = "CHAPTER 1  ·  BOSS";
    [Tooltip("타이틀 글꼴 (비우면 OS 한글 글꼴). 예: SYS/Font/GalmuriMono")]
    [SerializeField] private Font _introTitleFont;
    [Tooltip("낙하 시작 높이 (착지 위치 위로, 화면 밖)")]
    [SerializeField] private float _introFallHeight = 18f;
    [Tooltip("착지 지점 경고 그림자 최대 폭")]
    [SerializeField] private float _introShadowWidth = 7f;

    [Header("플레이어 사망 시 다시 시작 (v2, BUG-037)")]
    [Tooltip("On = 보스전 중 플레이어가 죽으면 이 씬을 다시 불러 처음부터. Off = 기존 부활 (보스 HP 유지)")]
    [SerializeField] private bool _restartOnPlayerDeath = true;
    [Tooltip("사망 후 화면이 어두워지기 시작할 때까지 (초). 페이드와 합쳐 0.85초(PlayerState 부활)보다 짧게")]
    [SerializeField] private float _restartDelaySeconds = 0.35f;
    [Tooltip("화면이 어두워지는 시간 (초)")]
    [SerializeField] private float _restartFadeSeconds = 0.4f;
    // 2026-11-30 최상희 추가: 다시 시작할 때 등장 컷씬 건너뛰기 (BossBattleRestart.IsRestarted 사용)
    [Tooltip("On = 사망 후 다시 시작할 때 등장 컷씬을 건너뛰고 바로 전투 (처음 입장 때는 그대로 재생)")]
    [SerializeField] private bool _skipIntroOnRestart = true;
    [Tooltip("컷씬을 건너뛴 재시작에서 전투 시작까지 대기 (초, 그동안 보스 무적). 0 = 바로 시작. 〔임시값〕")]
    [SerializeField, Min(0f)] private float _restartBattleDelaySeconds = 1f;
    [Tooltip("(BUG-019) On = 재시작 후 첫 공격에서 돌진 계열(P2·C1·C4) 제외. 스폰(왼쪽 벽 앞)에서 바로 돌진에 깔리는 것 방지")]
    [SerializeField] private bool _noChargeFirstAfterRestart = true;
    [Tooltip("(BUG-025) On = 보스 처치(클리어) 때 구역 저장 초기화 → 메인 Continue 비활성. Off = 저장이 보스 씬에 남음(Continue → 보스전)")]
    [SerializeField] private bool _clearSectionSaveOnClear = true;

    private UnMachine.Boss.BossBattleRestart _battleRestart;

    [Header("v2 흐름 (T31, BACKLOG Q19 C)")]
    [Tooltip("On = 전투 시작 후 BossFlowDriver 가 Idle~Resting 루프를 소유. Off = 기존 코루틴 흐름 그대로")]
    [SerializeField] private bool _useFlowV2 = false;
    [SerializeField] private UnMachine.Boss.BossFlowDriver _flowDriver;

    [Tooltip("(v2, BUG-031) On = 보스 Rigidbody2D 의 Y 위치를 물리로는 못 바꾸게 고정. 중력 0 이라 플레이어와 부딪혀 생긴 Y 속도가 " +
             "남아 보스가 떠올랐다. 점프·등장·되감기는 transform 을 직접 옮기므로 영향 없음")]
    [SerializeField] private bool _freezeBodyY = true;

    // Start 에서 토글 + Driver 준비 상태로 확정. Driver 가 없거나 꺼져 있으면 기존 흐름으로 동작한다.
    private bool _isFlowV2Active;

    private const int IgnoreRaycastLayer = 2; // Unity 기본 레이어 (무적 동안 사용)
    private int _hittableLayer;               // 씬에 설정된 보스 레이어 (enemy)

    // 현재 상태
    private BossState currentState = BossState.Appearing;
    private float currentHP;
    private int currentPhase = 1;

    // 오브젝트 풀
    private Queue<GameObject> bulletPool = new Queue<GameObject>();
    private Queue<GameObject> cannonballPool = new Queue<GameObject>();
    private Queue<GameObject> warningMarkerPool = new Queue<GameObject>();
    private Queue<GameObject> airBurstPelletPool = new Queue<GameObject>();
    private Queue<GameObject> bouncePelletPool = new Queue<GameObject>();
    private Queue<GameObject> dronePool = new Queue<GameObject>();


    // 씬에 활성화된 발사체 추적 (페이즈 전환 시 일괄 회수용)
    private List<GameObject> activeCannonballs = new List<GameObject>();
    private List<GameObject> activeBullets = new List<GameObject>();
    private List<GameObject> activeWarningMarkers = new List<GameObject>();
    private List<GameObject> activeAirBurstPellets = new List<GameObject>(); // T23
    private List<GameObject> activeBouncePellets = new List<GameObject>();   // T23
    private List<GameObject> energyBullets = new List<GameObject>();         // T23 (켜짐·꺼짐 모두, 재사용)

    // Behavior Tree
    private BossBT.BTNode _phase1BT;
    private BossBT.BTNode _phase2BT;
    private BossBT.BTNode _activeBT;

    // 드론 관리
    private List<GameObject> activeDrones = new List<GameObject>();

    // 페이즈 전환 추적
    private bool hasPhaseTransitioned = false;

    // 피격 무적
    private bool _isInvincible = false;

    // P1 점프 화면 밖 피해 거부 (T46). 체력바 자물쇠(IsInvulnerable)에는 넣지 않는다 — spec: boss.md 15장
    private bool _isUntargetable = false;

    // C4 곡사포 분리 낙하 코루틴 (T57)
    private Coroutine _detachedHowitzerFall;
    private Coroutine _hitInvincibilityCoroutine;

    // 런타임 콘텍스트 (SO 기반 패턴 공유 참조 및 AnimationEventBridge)
    private BossContext _bossContext;

    // 돌진 등 패턴 중 FacePlayer() 억제 플래그
    private bool _facingLocked = false;

    // ── 외부 알림 이벤트 (T2: 기믹 Director·체력바 연동용) ──
    // 기존 FSM 흐름은 그대로 두고 발생 지점에서 호출만 한다.

    /// <summary>등장 연출이 끝나고 전투가 시작될 때 1회.</summary>
    public event System.Action BattleStarted;

    /// <summary>페이즈가 바뀐 직후 (인자: 새 페이즈 번호). 전환은 최초 1회만 일어난다.</summary>
    public event System.Action<int> PhaseChanged;

    /// <summary>Dead 상태 최초 진입 시 1회.</summary>
    public event System.Action Died;

    /// <summary>
    /// 무적(체력바 자물쇠 표시 대상) 여부가 바뀔 때. 0.2초 피격 무적은 포함하지 않는다 (BACKLOG Q4).
    /// 구독 직후에는 이벤트를 기다리지 말고 <see cref="IsInvulnerable"/> 를 먼저 읽는다.
    /// </summary>
    public event System.Action<bool> InvulnerableChanged;

    /// <summary>피해가 실제로 들어갔을 때 (인자: 상태 배율 적용 전 피해). 그로기 게이지용 (T61).</summary>
    public event System.Action<float> Damaged;

    /// <summary>현재 무적(자물쇠 표시 대상) 여부. 등장 중·(v2) 페이즈 전환 중 true. (T19에서 2페이즈 쉴드 추가 예정)</summary>
    public bool IsInvulnerable => ComputeInvulnerable();

    // 마지막으로 알린 값 (변화 감지용). false로 시작해서 Start의 Appearing 진입 때 true 알림이 1회 나간다.
    private bool _isInvulnerableNotified = false;
    private bool _hasDied = false;

    /// <summary>
    /// HP UI 이벤트(온HpChanged) 연동용.
    /// 구시스템 DamageHandler와 HP UI가 연결되어 있으므로 제거 안 함.
    /// GetComponents<IDamageable>()의 중복 사굴를 막기 위해
    /// Awake에서 AcquireInvincibility().하여 영구 무적으로 설정함.
    /// </summary>
    private DamageHandler damageHandler;


    private void Awake()
    {
        _hittableLayer = gameObject.layer;
        currentHP = maxHP;
        InitializeObjectPools();

        // DamageHandler를 영구 무적으로 설정 —
        // PlayerCombat/PlayerDash의 GetComponents<IDamageable>()에서
        // 중복으로 호출될 때 DamageHandler.TakeDamage()는 즉시 return.
        // HP 실질 변경은 BossController.TakeDamage()에서만 수행.
        damageHandler = gameObject.GetComponent<DamageHandler>();
        if (damageHandler != null)
            damageHandler.AcquireInvincibility();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }


    /// <summary>
    /// 씰 주입 - SO 패턴 및 AnimationEventBridge 연동 전용
    /// BossContext를 생성하고 현재사 Animator/Player를 주입
    /// </summary>
    private void InjectSceneDependencies()
    {
        _bossContext = BossContext.Create(this, animator, player);
        Debug.Log("[Boss] BossContext 주입 완료");
    }

    private void Start()
    {
        if (healthBar != null)
        {
            healthBar.Initialize(maxHP);
        }

        // 런타임 콘텍스트 주입 (SO 패턴 및 AnimationEventBridge 주입)
        InjectSceneDependencies();

        // Behavior Tree 빌드
        BuildBehaviorTrees();

        // v2 흐름 확정 — Driver.Awake 가 끝난 뒤(Start)에 준비 상태를 읽는다.
        _isFlowV2Active = _useFlowV2 && _flowDriver != null && _flowDriver.IsReady;
        if (_useFlowV2 && !_isFlowV2Active)
            GameLog.Error(this, "[Boss] useFlowV2 On 이지만 BossFlowDriver 가 없거나 준비되지 않음 → 기존 흐름으로 동작");

        // (BUG-031) 물리로 생긴 Y 이동 차단. 의도된 높이 변화(P1 점프·등장 컷씬·되감기)는 모두 transform 직접 이동이라 그대로 동작
        if (_isFlowV2Active && _freezeBodyY && rb2d != null)
        {
            rb2d.constraints |= RigidbodyConstraints2D.FreezePositionY;
            rb2d.linearVelocity = new Vector2(rb2d.linearVelocity.x, 0f);
        }

        SetupBattleRestart();

        // (2026-11-30 최상희 추가) 사망 후 다시 시작: 등장 연출 없이 바로 전투 (컷씬 건너뛰기와 같음 — 보스는 씬 배치 위치 그대로)
        if (_skipIntroOnRestart && _battleRestart != null && _battleRestart.IsRestarted)
        {
            GameLog.Info("[Boss] 다시 시작 → 등장 컷씬 건너뜀", this);
            RunRestartDelayAsync().Forget();
        }
        // 등장 연출 시작 (2026-11-30: 컷씬 On 이면 새 등장 컷씬, Off 면 예전 낙하)
        else if (_useIntroCutscene)
            RunIntroCutsceneAsync().Forget();
        else
            StartCoroutine(AppearingSequence());
    }

    /// <summary>(BUG-037) 플레이어 사망 감시를 준비한다. 시네마틱 씬(레거시 흐름)에서는 쓰지 않는다.</summary>
    private void SetupBattleRestart()
    {
        if (!_restartOnPlayerDeath || !_isFlowV2Active || player == null)
            return;

        // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState — 사망 여부 읽기 (원본 수정 없음)
        PlayerState playerState = player.GetComponentInParent<PlayerState>();
        if (playerState == null)
        {
            GameLog.Warn("[Boss] player 에 PlayerState 가 없음 → 사망 시 다시 시작 안 함", this);
            return;
        }

        _battleRestart = new UnMachine.Boss.BossBattleRestart(
            this, playerState, _restartDelaySeconds, _restartFadeSeconds);
        _battleRestart.ApplyPendingRestore();
    }

    /// <summary>컷씬 없는 재시작: 화면을 볼 시간을 준 뒤 전투 시작. 대기 중에는 Appearing(무적).</summary>
    private async Cysharp.Threading.Tasks.UniTaskVoid RunRestartDelayAsync()
    {
        ChangeState(BossState.Appearing);

        try
        {
            await Cysharp.Threading.Tasks.UniTask.Delay(
                System.TimeSpan.FromSeconds(Mathf.Max(0f, _restartBattleDelaySeconds)),
                cancellationToken: destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return; // 보스 파괴 (씬 종료)
        }

        if (currentState != BossState.Appearing)
            return; // 대기 중 사망 (테스트 패널 즉시 사망)

        if (_noChargeFirstAfterRestart && _isFlowV2Active && _flowDriver != null)
            _flowDriver.SuppressChargeOnNextPick(); // (BUG-019) FinishAppearing → 첫 선택 전에 걸어 둔다

        FinishAppearing();
    }

    /// <summary>(2026-11-30) 등장 컷씬 → 끝나면(건너뛰어도) 전투 시작. 무적(Appearing)은 컷씬 내내 유지.</summary>
    private async Cysharp.Threading.Tasks.UniTaskVoid RunIntroCutsceneAsync()
    {
        ChangeState(BossState.Appearing);
        var cutscene = new UnMachine.Boss.BossIntroCutscene(new UnMachine.Boss.BossIntroCutscene.Settings
        {
            Title = _introTitle,
            Subtitle = _introSubtitle,
            TitleFont = _introTitleFont,
            FallHeight = _introFallHeight,
            GroundShadowWidth = _introShadowWidth,
        });

        try
        {
            await cutscene.RunAsync(this, destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return; // 보스 파괴 (씬 종료)
        }

        FinishAppearing();
    }

    /// <summary>
    /// 오브젝트 풀 초기화
    /// </summary>
    private void InitializeObjectPools()
    {
        if (bulletPrefab != null)
        {
            for (int i = 0; i < poolSize; i++)
            {
                GameObject bullet = Instantiate(bulletPrefab);
                bullet.SetActive(false);
                bulletPool.Enqueue(bullet);
            }
        }

        if (cannonballPrefab != null)
        {
            for (int i = 0; i < poolSize; i++)
            {
                GameObject cannonball = Instantiate(cannonballPrefab);
                cannonball.SetActive(false);
                cannonballPool.Enqueue(cannonball);
            }
        }

        if (warningMarkerPrefab != null)
        {
            for (int i = 0; i < poolSize; i++)
            {
                GameObject marker = Instantiate(warningMarkerPrefab);
                marker.SetActive(false);
                warningMarkerPool.Enqueue(marker);
            }
        }

        if (airBurstPelletPrefab != null)
        {
            for (int i = 0; i < poolSize; i++)
            {
                GameObject pellet = Instantiate(airBurstPelletPrefab);
                pellet.SetActive(false);
                airBurstPelletPool.Enqueue(pellet);
            }
        }

        if (bouncePelletPrefab != null)
        {
            for (int i = 0; i < poolSize; i++)
            {
                GameObject pellet = Instantiate(bouncePelletPrefab);
                pellet.SetActive(false);
                bouncePelletPool.Enqueue(pellet);
            }
        }

        // 드론 풀 초기화
        if (dronePrefab != null)
        {
            for (int i = 0; i < maxDroneCount + 2; i++)
            {
                GameObject drone = Instantiate(dronePrefab);
                drone.SetActive(false);
                dronePool.Enqueue(drone);
            }
        }
    }


    /// <summary>
    /// 총알 오브젝트 풀에서 가져오기
    /// </summary>
    public GameObject GetBulletFromPool()
    {
        GameObject bullet = null;
        if (bulletPool.Count > 0)
        {
            bullet = bulletPool.Dequeue();
            bullet.SetActive(true);
        }
        else if (bulletPrefab != null)
        {
            bullet = Instantiate(bulletPrefab);
            bullet.SetActive(true);
        }
        if (bullet != null) activeBullets.Add(bullet);
        return bullet;
    }


    /// <summary>
    /// 총알 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnBulletToPool(GameObject bullet)
    {
        if (bullet != null && bullet.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            bullet.SetActive(false);
            bulletPool.Enqueue(bullet);
            activeBullets.Remove(bullet);
        }
    }

    /// <summary>
    /// 대포탄 오브젝트 풀에서 가져오기
    /// </summary>
    public GameObject GetCannonballFromPool()
    {
        GameObject cannonball = null;
        if (cannonballPool.Count > 0)
        {
            cannonball = cannonballPool.Dequeue();
            cannonball.SetActive(true);

            // 이전 상태 완전 초기화 (Waiting/Falling 상태로 남아있으면 머리 위에 고정되는 문제 방지)
            HowitzerCannonball hw = cannonball.GetComponent<HowitzerCannonball>();
            if (hw != null) hw.ResetForPool();
        }
        else if (cannonballPrefab != null)
        {
            cannonball = Instantiate(cannonballPrefab);
            cannonball.SetActive(true);
        }
        if (cannonball != null) activeCannonballs.Add(cannonball);
        return cannonball;
    }


    /// <summary>
    /// 대포탄 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnCannonballToPool(GameObject cannonball)
    {
        if (cannonball != null && cannonball.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            cannonball.SetActive(false);
            cannonballPool.Enqueue(cannonball);
            activeCannonballs.Remove(cannonball);
        }
    }

    /// <summary>
    /// 경고 마커 오브젝트 풀에서 가져오기
    /// </summary>
    public GameObject GetWarningMarkerFromPool()
    {
        GameObject marker = null;
        if (warningMarkerPool.Count > 0)
        {
            marker = warningMarkerPool.Dequeue();
            marker.SetActive(true);
        }
        else if (warningMarkerPrefab != null)
        {
            marker = Instantiate(warningMarkerPrefab);
            marker.SetActive(true);
        }
        if (marker != null)
        {
            activeWarningMarkers.Add(marker);
            ResetWarningMarkerTint(marker); // 이전 사용(공중 폭발탄 청록)의 색이 남지 않게 (드론도 같은 풀을 씀)
        }
        return marker;
    }

    // ── 경고 마커 색 (2026-11-30: 공중 폭발탄 자리 = 청록) ──
    // 스프라이트만 바꾼다: 원래 그림이 빨간 계열이라 색 곱셈(빨강 × 청록)은 거의 검정 → 안 보임.
    // 그래서 피격 흰색과 같은 단색 실루엣 재질로 "청록 단색"을 만든다. 메시(바닥 표시)는 건드리지 않는다
    // (재질 색 속성을 덮어쓰거나 비우면 셰이더에 따라 마커 전체가 안 보였음 — 현민 확인 2026-11-30).

    private sealed class MarkerSpriteState
    {
        public SpriteRenderer[] Sprites;
        public Material[] Materials; // 원래 재질 (처음 수집 때 = 프리팹 그대로)
        public Color[] Colors;       // 원래 색
        public UnMachine.Boss.BossFxPulse Ring; // 공중 폭발탄 청록 링 (자식, 처음 칠할 때 생성)
    }

    private const float MarkerRingSizeScale = 1.4f;  // 마커 크기 대비 링 지름
    private const float MarkerRingFallbackSize = 2.5f;
    private const float MarkerRingPulsePerSecond = 2.5f;

    private readonly Dictionary<GameObject, MarkerSpriteState> _markerStates = new Dictionary<GameObject, MarkerSpriteState>();

    /// <summary>경고 마커 스프라이트를 단색으로 칠한다 (실루엣 재질, 원래 재질 에셋은 그대로). 풀에서 꺼낼 때 자동으로 원래대로.</summary>
    public void TintWarningMarker(GameObject marker, Color tint)
    {
        if (marker == null)
            return;

        MarkerSpriteState state = GetMarkerState(marker);
        Material silhouette = UnMachine.Boss.BossFx.SilhouetteMaterial;
        for (int i = 0; i < state.Sprites.Length; i++)
        {
            SpriteRenderer sprite = state.Sprites[i];
            if (sprite == null)
                continue;

            if (silhouette != null)
                sprite.sharedMaterial = silhouette; // 그림 모양 그대로 단색 → 밝은 청록
            sprite.color = tint;
        }

        ShowMarkerRing(marker, state, tint);
    }

    /// <summary>마커 둘레에 커졌다 작아지며 깜빡이는 청록 링 (마커 원본과 별개 자식 오브젝트).</summary>
    private void ShowMarkerRing(GameObject marker, MarkerSpriteState state, Color tint)
    {
        if (state.Ring == null)
        {
            var go = new GameObject("AirBurstRing (임시)");
            go.transform.SetParent(marker.transform, false);
            var ringSprite = go.AddComponent<SpriteRenderer>();
            ringSprite.sprite = UnMachine.Boss.BossFx.RingSprite;
            if (state.Sprites.Length > 0 && state.Sprites[0] != null)
            {
                ringSprite.sortingLayerID = state.Sprites[0].sortingLayerID;
                ringSprite.sortingOrder = state.Sprites[0].sortingOrder + 1;
            }

            state.Ring = go.AddComponent<UnMachine.Boss.BossFxPulse>();
        }

        // 링 지름 = 마커 그림 크기 × 1.4 (월드 기준 → 마커 스케일로 나눠 로컬로)
        float size = MarkerRingFallbackSize;
        bool hasBounds = false;
        Bounds bounds = default;
        foreach (SpriteRenderer sprite in state.Sprites)
        {
            if (sprite == null) continue;
            if (!hasBounds) { bounds = sprite.bounds; hasBounds = true; }
            else bounds.Encapsulate(sprite.bounds);
        }

        if (hasBounds)
            size = Mathf.Max(bounds.size.x, bounds.size.y) * MarkerRingSizeScale;

        float parentScale = Mathf.Max(0.0001f, Mathf.Abs(marker.transform.lossyScale.x));
        Transform ring = state.Ring.transform;
        ring.localPosition = hasBounds ? marker.transform.InverseTransformPoint(bounds.center) : Vector3.zero;
        state.Ring.gameObject.SetActive(true);
        state.Ring.Setup(Vector3.one * (size / parentScale), tint, MarkerRingPulsePerSecond, 0.15f);
    }

    /// <summary>경고 마커 스프라이트를 원래 재질·색으로.</summary>
    public void ResetWarningMarkerTint(GameObject marker)
    {
        if (marker == null)
            return;

        MarkerSpriteState state = GetMarkerState(marker);
        for (int i = 0; i < state.Sprites.Length; i++)
        {
            SpriteRenderer sprite = state.Sprites[i];
            if (sprite == null)
                continue;

            sprite.sharedMaterial = state.Materials[i];
            sprite.color = state.Colors[i];
        }

        if (state.Ring != null)
            state.Ring.gameObject.SetActive(false);
    }

    /// <summary>마커별 스프라이트와 원래 재질·색 (처음 꺼낼 때 1회 수집 = 아직 칠하기 전).</summary>
    private MarkerSpriteState GetMarkerState(GameObject marker)
    {
        if (_markerStates.TryGetValue(marker, out MarkerSpriteState state))
            return state;

        SpriteRenderer[] sprites = marker.GetComponentsInChildren<SpriteRenderer>(true);
        state = new MarkerSpriteState
        {
            Sprites = sprites,
            Materials = new Material[sprites.Length],
            Colors = new Color[sprites.Length],
        };

        for (int i = 0; i < sprites.Length; i++)
        {
            state.Materials[i] = sprites[i].sharedMaterial;
            state.Colors[i] = sprites[i].color;
        }

        _markerStates[marker] = state;
        return state;
    }


    /// <summary>
    /// 경고 마커 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnWarningMarkerToPool(GameObject marker)
    {
        if (marker != null && marker.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            marker.SetActive(false);
            warningMarkerPool.Enqueue(marker);
            activeWarningMarkers.Remove(marker);
        }
    }

    /// <summary>
    /// AirBurst 파편 오브젝트 풀에서 가져오기
    /// </summary>
    /// <param name="fallbackPrefab">풀이 비고 보스에 프리팹도 없을 때 쓸 프리팹 (포탄이 가진 것, T23).</param>
    public GameObject GetAirBurstPelletFromPool(GameObject fallbackPrefab = null)
    {
        GameObject pellet = TakeFromPool(airBurstPelletPool, airBurstPelletPrefab, fallbackPrefab);
        if (pellet != null)
            activeAirBurstPellets.Add(pellet); // 전환·사망 회수용 (T23)
        return pellet;
    }

    /// <summary>풀에서 꺼내거나(파괴된 항목은 건너뜀) 프리팹 → 대체 프리팹 순으로 새로 만든다. 활성 상태로 돌려준다.</summary>
    private GameObject TakeFromPool(Queue<GameObject> pool, GameObject prefab, GameObject fallbackPrefab)
    {
        while (pool.Count > 0)
        {
            GameObject pooled = pool.Dequeue();
            if (pooled != null)
            {
                pooled.SetActive(true);
                return pooled;
            }
        }

        GameObject source = prefab != null ? prefab : fallbackPrefab;
        if (source == null)
            return null;

        GameObject created = Instantiate(source);
        created.SetActive(true);
        return created;
    }


    /// <summary>
    /// AirBurst 파편 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnAirBurstPelletToPool(GameObject pellet)
    {
        if (pellet != null && pellet.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            pellet.SetActive(false);
            airBurstPelletPool.Enqueue(pellet);
            activeAirBurstPellets.Remove(pellet);
        }
    }

    /// <summary>
    /// BounceBlast 파편 오브젝트 풀에서 가져오기
    /// </summary>
    /// <param name="fallbackPrefab">풀이 비고 보스에 프리팹도 없을 때 쓸 프리팹 (포탄이 가진 것, T23).</param>
    public GameObject GetBouncePelletFromPool(GameObject fallbackPrefab = null)
    {
        GameObject pellet = TakeFromPool(bouncePelletPool, bouncePelletPrefab, fallbackPrefab);
        if (pellet != null)
            activeBouncePellets.Add(pellet); // 전환·사망 회수용 (T23)
        return pellet;
    }


    /// <summary>
    /// BounceBlast 파편 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnBouncePelletToPool(GameObject pellet)
    {
        if (pellet != null && pellet.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            pellet.SetActive(false);
            bouncePelletPool.Enqueue(pellet);
            activeBouncePellets.Remove(pellet);
        }
    }

    /// <summary>
    /// (T23) 드론 에너지탄 생성. 꺼진(수명·명중으로 스스로 꺼진) 것을 재사용하고, 전환·사망 시 함께 끈다.
    /// EnergyBullet 은 스스로 SetActive(false) 로 끝나므로 반환 호출이 필요 없다.
    /// </summary>
    public GameObject SpawnEnergyBullet(GameObject prefab, Vector3 position)
    {
        if (prefab == null)
            return null;

        GameObject bullet = null;
        for (int i = energyBullets.Count - 1; i >= 0; i--)
        {
            GameObject candidate = energyBullets[i];
            if (candidate == null)
            {
                energyBullets.RemoveAt(i);
                continue;
            }

            if (!candidate.activeSelf)
            {
                bullet = candidate;
                break;
            }
        }

        if (bullet == null)
        {
            bullet = Instantiate(prefab, position, Quaternion.identity);
            energyBullets.Add(bullet);
        }
        else
        {
            bullet.transform.SetPositionAndRotation(position, Quaternion.identity);
            bullet.SetActive(true);
        }

        return bullet;
    }

    /// <summary>
    /// 드론 오브젝트 풀에서 가져오기
    /// </summary>
    public GameObject GetDroneFromPool()
    {
        if (dronePool.Count > 0)
        {
            GameObject drone = dronePool.Dequeue();
            drone.SetActive(true);
            return drone;
        }
        else if (dronePrefab != null)
        {
            GameObject drone = Instantiate(dronePrefab);
            drone.SetActive(true);
            return drone;
        }
        return null;
    }


    /// <summary>
    /// 드론 오브젝트 풀에 반환하기
    /// </summary>
    public void ReturnDroneToPool(GameObject drone)
    {
        if (drone != null && drone.activeSelf) // 이미 꺼짐 = 반환됨 → 풀에 두 번 넣지 않는다
        {
            drone.SetActive(false);
            dronePool.Enqueue(drone);
        }
    }



    /// <summary>
    /// 씬에 남아있는 모든 활성 발사체를 풀로 회수 (페이즈 전환 시 호출)
    /// 캐논볼/총알/경고마커가 보스 이동을 막는 문제 방지
    /// FindObjectsByType 대신 직접 추적 리스트를 사용 (Unity 버전 호환)
    /// </summary>
    /// <summary>활성 파편을 끄고 풀에 넣는다. 이미 꺼졌거나 파괴된 항목은 건너뛴다 (T23).</summary>
    private static void ReturnActivePellets(List<GameObject> active, Queue<GameObject> pool)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            GameObject pellet = active[i];
            if (pellet != null && pellet.activeSelf)
            {
                pellet.SetActive(false);
                pool.Enqueue(pellet);
            }
        }

        active.Clear();
    }

    /// <summary>
    /// (v2 C4, T57) 곡사포 경고·낙하 단계를 이 컴포넌트 위에서 실행한다 → BossAttackPatterns.ForceStopAllPatterns 로 끊기지 않는다.
    /// 전환·사망의 ClearAllActiveProjectiles 에서 멈춘다. 이전 것이 남아 있으면 그대로 두고 마지막 것만 추적한다.
    /// </summary>
    public void StartDetachedHowitzerFall(IEnumerator routine)
    {
        if (routine == null)
            return;

        _detachedHowitzerFall = StartCoroutine(routine); // guard-allow: 레거시 곡사포 코루틴 이어 실행
    }

    private void StopDetachedHowitzerFall()
    {
        if (_detachedHowitzerFall == null)
            return;

        StopCoroutine(_detachedHowitzerFall);
        _detachedHowitzerFall = null;
    }

    public void ClearAllActiveProjectiles()
    {
        // 분리된 곡사포 낙하가 회수된 포탄·마커를 다시 쓰지 않게 먼저 멈춘다 (T57)
        StopDetachedHowitzerFall();

        // 활성 캐논볼 전체 회수 (추적 리스트 기반)
        for (int i = activeCannonballs.Count - 1; i >= 0; i--)
        {
            GameObject cb = activeCannonballs[i];
            if (cb != null && cb.activeSelf)
            {
                cb.SetActive(false);
                cannonballPool.Enqueue(cb);
            }
        }
        activeCannonballs.Clear();

        // 활성 총알 전체 회수 (추적 리스트 기반)
        for (int i = activeBullets.Count - 1; i >= 0; i--)
        {
            GameObject bullet = activeBullets[i];
            if (bullet != null && bullet.activeSelf)
            {
                bullet.SetActive(false);
                bulletPool.Enqueue(bullet);
            }
        }
        activeBullets.Clear();

        // 경고 마커 전체 회수 (추적 리스트 기반)
        for (int i = activeWarningMarkers.Count - 1; i >= 0; i--)
        {
            GameObject marker = activeWarningMarkers[i];
            if (marker != null && marker.activeSelf)
            {
                marker.SetActive(false);
                warningMarkerPool.Enqueue(marker);
            }
        }
        activeWarningMarkers.Clear();

        // T23: 곡사 파편 (AirBurst·Bounce) 회수
        ReturnActivePellets(activeAirBurstPellets, airBurstPelletPool);
        ReturnActivePellets(activeBouncePellets, bouncePelletPool);

        // T23: 드론 에너지탄 끄기 (목록은 재사용을 위해 유지)
        for (int i = energyBullets.Count - 1; i >= 0; i--)
        {
            GameObject bullet = energyBullets[i];
            if (bullet == null)
                energyBullets.RemoveAt(i);
            else if (bullet.activeSelf)
                bullet.SetActive(false);
        }

        Debug.Log("[Boss] 페이즈 전환: 씬의 모든 발사체 회수 완료");
    }

    /// <summary>
    /// 등장 연출 시퀀스
    /// </summary>
    private IEnumerator AppearingSequence()
    {
        ChangeState(BossState.Appearing);

        // 하늘 위에서 낙하
        Vector3 startPosition = transform.position + Vector3.up * 20f;
        transform.position = startPosition;

        // 낙하 애니메이션
        float fallDuration = 2f;
        float elapsedTime = 0f;
        Vector3 targetPosition = startPosition - Vector3.up * 20f;

        while (elapsedTime < fallDuration)
        {
            transform.position = Vector3.Lerp(startPosition, targetPosition, elapsedTime / fallDuration);
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        transform.position = targetPosition;

        // 착지 모션 대기
        yield return new WaitForSeconds(1f);

        FinishAppearing();
    }

    /// <summary>등장이 끝나면: 배틀 BGM → BattleStarted → 전투 루프 (예전 낙하·새 컷씬 공용).</summary>
    private void FinishAppearing()
    {
        // 배틀 BGM 루프 재생
        if (audioSource != null && battleBGM != null)
        {
            audioSource.clip = battleBGM;
            audioSource.loop = true;
            audioSource.Play();
        }

        // 전투 시작 알림 (Idle 전이 직전 — 구독자가 1페이즈 기믹을 시작한다)
        GameLog.Info("[Boss] BattleStarted", this);
        BattleStarted?.Invoke();

        // Appearing 상태 해제 후 Idle로 전이 (v2 면 Driver 가 루프 시작)
        StartBattleLoop();
    }


    /// <summary>
    /// 상태 변경
    /// </summary>
    private void ChangeState(BossState newState)
    {
        if (currentState == BossState.Dead && newState != BossState.Dead)
            return;

        currentState = newState;

        // 무적 표시 여부 갱신 (바뀐 경우에만 알림)
        UpdateInvulnerableNotification();
        UpdateHittableLayer();

        // Dead 최초 진입 알림 — Dead→Dead 재진입은 무시
        if (newState == BossState.Dead && !_hasDied)
        {
            _hasDied = true;
            GameLog.Info("[Boss] Died", this);
            Died?.Invoke();
        }

        // 애니메이터 파라미터 설정
        if (animator != null)
        {
            // Idle 및 Attacking 대기 상태로 바뀔 때 애니메이션을 강제로 롤백하지 않고 
            // 실제 공격 패턴이나 구체적인 비행이 작동할 때만 애니메이션 상태를 명시적으로 제어하도록 변경
            if (newState != BossState.Idle && newState != BossState.Attacking)
            {
                animator.SetInteger("State", (int)newState);
            }
        }


        // 상태별 초기화 로직

        // v2: Idle·Attacking·Resting 등은 BossFlowDriver 가 소유 → 레거시 코루틴을 시작하지 않는다 (Dead 만 기존 처리)
        if (_isFlowV2Active && newState != BossState.Dead)
            return;

        switch (newState)
        {
            case BossState.Idle:
                StartCoroutine(IdleState());
                break;
            case BossState.Attacking:
                StartCoroutine(AttackingState());
                break;
            case BossState.Resting:
                StartCoroutine(RestingState());
                break;
            case BossState.Dead:
                StartCoroutine(DeadState());
                break;
        }
    }

    /// <summary>
    /// Behavior Tree 빌드 - 페이즈별 BT 트리 조립
    /// </summary>
    private void BuildBehaviorTrees()
    {
        // 1페이즈 BT
        _phase1BT = new BossBT.Selector(new List<BossBT.BTNode>
        {
            // 콤보 A - 근거리 (2m 미만): 밟기 → 0.2초 정지 → 기관총 3연발
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 0f, 2f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Stomp, this, this),
                new BossBT.WaitNode(0.2f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.MachinegunBurst, this, this)
            }),
            // 콤보 B - 중거리 (2m~8m): 기관총 3연발 → 0.2초 정지 → 기관총 연사
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 2f, 8f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.MachinegunBurst, this, this),
                new BossBT.WaitNode(0.2f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.MachinegunRapid, this, this)
            }),
            // 콤보 C - 원거리 (9m 이상): 곡사포 → 0.2초 정지 → 돌진
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 9f, 9999f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Howitzer, this, this),
                new BossBT.WaitNode(0.2f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Charge, this, this)
            })
        });

        // 2페이즈 BT
        _phase2BT = new BossBT.Selector(new List<BossBT.BTNode>
        {
            // 콤보 D - 근거리 (2m 미만): 밟기 → 0.1초 정지 → 밟기
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 0f, 2f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Stomp, this, this),
                new BossBT.WaitNode(0.1f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Stomp, this, this)
            }),
            // 콤보 E - 중거리 (2m~8m): 기관총 연사 → 0.1초 정지 → 드론 소환
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 2f, 8f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.MachinegunRapid, this, this),
                new BossBT.WaitNode(0.1f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.DroneSpawn, this, this)
            }),
            // 콤보 F - 원거리 (9m 이상): 곡사포 → 0.2초 정지 → 돌진
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.CheckDistance(transform, player, 9f, 9999f),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Howitzer, this, this),
                new BossBT.WaitNode(0.2f, this),
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Charge, this, this)
            }),
            // 콤보 G - 폴백: 거리 무관 곡사포 (D/E/F 모두 거리 조건 불일치 시)
            // 8m~9m 데드존 방지 역할
            new BossBT.Sequence(new List<BossBT.BTNode>
            {
                new BossBT.ExecuteAttackNode(attackPatterns, AttackPattern.Howitzer, this, this)
            })
        });

    }

    /// <summary>
    /// Idle 상태 - BT 트리 준비
    /// </summary>
    private IEnumerator IdleState()
    {
        while (currentState == BossState.Idle)
        {
            // 페이즈에 맞는 BT 트리 선택
            _activeBT = GetCurrentPhase() == 1 ? _phase1BT : _phase2BT;

            // 트리 내 모든 노드 Reset
            ResetBehaviorTree(_activeBT);

            // Attacking 상태로 전이
            ChangeState(BossState.Attacking);
            yield break;
        }
    }

    /// <summary>
    /// Behavior Tree 전체 Reset
    /// BTComposite는 override된 Reset()이 자동으로 자식들을 재귀 리셋함
    /// </summary>
    private void ResetBehaviorTree(BTNode node)
    {
        node?.Reset();
    }

    /// <summary>
    /// Attacking 상태 - BT 틱 실행
    /// </summary>
    private IEnumerator AttackingState()
    {
        while (currentState == BossState.Attacking)
        {
            // 매 프레임 BT 틱
            BossBT.NodeStatus status = _activeBT.Evaluate();

            if (status == BossBT.NodeStatus.Success || status == BossBT.NodeStatus.Failure)
            {
                // BT 완료, Resting 상태로 전이
                ChangeState(BossState.Resting);
                yield break;
            }

            yield return null;
        }
    }

    /// <summary>
    /// Resting 상태 - 2초 휴식 + 플레이어 방향으로 이동 (1·2페이즈 공통)
    /// </summary>
    private IEnumerator RestingState()
    {
        // 2페이즈는 휴식 시간을 1초로 단축하여 보스를 더 공격적으로 만듦 (1페이즈는 2초 유지)
        float restDuration = GetCurrentPhase() == 1 ? 2f : 1f;
        float elapsed = 0f;

        // 현재 이동 상태 캐싱 (0: 정지, 1: 걷기, 2: 비행)
        // 매 프레임 애니메이션 트리거가 재발동되어 리셋되는 현상 방지
        int currentMoveMode = -1;

        while (elapsed < restDuration && currentState == BossState.Resting)
        {
            // 플레이어 방향으로 이동
            if (player != null && rb2d != null)
            {
                float diffX = player.position.x - transform.position.x;
                // 플레이어와의 거리가 1.5f 이하로 가까우면 더 쫓아가지 않고 제자리 정지 (달달달 떠는 현상 방지)
                if (Mathf.Abs(diffX) <= 1.5f)
                {
                    rb2d.linearVelocity = new Vector2(0f, rb2d.linearVelocity.y);
                    
                    if (currentMoveMode != 0)
                    {
                        currentMoveMode = 0;
                        SetBoosterActive(false);
                        if (animator != null)
                        {
                            // 걷기 정지 시 애니메이터 State를 강제로 3(대기)으로 되돌리지 않고 Walk 포즈로 고정
                            animator.SetTrigger("StopWalk"); // 걷기 중지 트리거만 발동
                            animator.SetTrigger("Idle");     // 대기 전환 트리거만 발동 (사용 시)
                        }
                    }

                }
                else
                {
                    float dirX = Mathf.Sign(diffX);
                    rb2d.linearVelocity = new Vector2(dirX * walkSpeed, rb2d.linearVelocity.y);
                    
                    if (currentMoveMode != 1)
                    {
                        currentMoveMode = 1;
                        // 이동 모드로 전환 (이펙트 활성화 및 내부 애니메이션 자동 분기)
                        SetBoosterActive(true);
                    }
                }

            }

            elapsed += Time.deltaTime;
            yield return null;
        }



        // 이동 정지
        if (rb2d != null)
        {
            rb2d.linearVelocity = new Vector2(0f, rb2d.linearVelocity.y);
        }
        SetBoosterActive(false);

        ChangeState(BossState.Idle);
    }


    /// <summary>
    /// 보스의 부스터 불꽃 이펙트, 사운드, 비행 애니메이션(BoosterJump) 상태를 켜고 끕니다.
    /// </summary>
    public void SetBoosterActive(bool active)
    {
        if (isBoosterActive == active && _isBoosterFxOn == active) return;
        isBoosterActive = active;
        _isBoosterFxOn = active;
        ApplyBoosterFx(active);
        ApplyBoosterAnimator(active);
    }

    /// <summary>
    /// (v2 연출, 2026-11-30) 부스터 불꽃 이펙트·소리만 켜고 끈다. 애니메이터는 건드리지 않는다
    /// (레거시 SetBoosterActive 는 Walk/BoosterJump 트리거까지 바꿔 v2 패턴 애니와 충돌).
    /// </summary>
    public void SetBoosterFx(bool on)
    {
        if (_isBoosterFxOn == on) return;
        _isBoosterFxOn = on;
        ApplyBoosterFx(on);
    }

    /// <summary>부스터 이펙트(프리팹 대응·위치 동기화) + 루프 사운드. SetBoosterActive / SetBoosterFx 공용.</summary>
    private void ApplyBoosterFx(bool active)
    {
        // 1. 이펙트 오브젝트 제어 및 위치 동기화 (프리팹 대응 포함)
        if (boosterEffect != null)
        {
            if (instantiatedBoosterEffect == null)
            {
                // boosterEffect가 씬 상에 배치된 것이 아닌 프리팹 에셋인 경우 동적 생성
                if (boosterEffect.scene.name == null)
                {
                    instantiatedBoosterEffect = Instantiate(boosterEffect);
                }
                else
                {
                    instantiatedBoosterEffect = boosterEffect;
                }
            }

            if (active && boosterEffectPoint != null && instantiatedBoosterEffect != null)
            {
                // 기준점을 부모로 설정하여 보스 이동 시 항상 따라다니도록 세팅
                instantiatedBoosterEffect.transform.SetParent(boosterEffectPoint, false);
                instantiatedBoosterEffect.transform.localPosition = Vector3.zero;
                instantiatedBoosterEffect.transform.localRotation = Quaternion.Euler(boosterEffectRotation); // 설정한 회전 오일러 각도 적용
                instantiatedBoosterEffect.transform.localScale = boosterEffectScale; // 설정한 스케일 적용 (부모 크기 영향 방지)


            }

            if (instantiatedBoosterEffect != null)
            {
                instantiatedBoosterEffect.SetActive(active);

                // 하위 파티클 시스템 재출력 보장
                var particles = instantiatedBoosterEffect.GetComponentsInChildren<ParticleSystem>();
                foreach (var ps in particles)
                {
                    if (active)
                    {
                        ps.Clear();
                        ps.Play(true);
                    }
                    else
                    {
                        ps.Stop(true);
                    }
                }

                // 하위 트레일 렌더러의 잔상 꼬임 방지 및 방출 제어
                var trails = instantiatedBoosterEffect.GetComponentsInChildren<TrailRenderer>();
                foreach (var tr in trails)
                {
                    if (active)
                    {
                        tr.Clear();
                        tr.emitting = true;
                    }
                    else
                    {
                        tr.emitting = false;
                        tr.Clear();
                    }
                }
            }
        }





        // 2. 오디오 소스 초기화 및 제어
        if (boosterSound != null)
        {
            if (boosterAudioSource == null)
            {
                // BGM 오디오 소스와 분리하기 위해 런타임에 동적으로 AudioSource 추가
                boosterAudioSource = gameObject.AddComponent<AudioSource>();
                boosterAudioSource.playOnAwake = false;
                boosterAudioSource.spatialBlend = 1f; // 3D 사운드
                boosterAudioSource.loop = true;
            }

            if (active)
            {
                boosterAudioSource.clip = boosterSound;
                boosterAudioSource.loop = true; // 돌진과 같은 AudioSource 를 쓰는 씬: 돌진이 끝나며 loop 를 끈다
                boosterAudioSource.Play();
            }
            else
            {
                boosterAudioSource.Stop();
            }
        }
    }

    /// <summary>레거시 이동 애니 (SetBoosterActive 전용). 컨트롤러에 없는 트리거는 건너뛴다 (경고 방지, 2026-11-30).</summary>
    private void ApplyBoosterAnimator(bool active)
    {
        // 3. 애니메이터 상태 업데이트 (이동 중일 때 1페이즈=Walk(8), 2페이즈=BoosterJump(4) 자동 분기)
        if (animator != null)
        {
            if (active)
            {
                if (GetCurrentPhase() == 1)
                {
                    // 1페이즈: 걷기 애니메이션
                    animator.SetInteger("State", 8);
                    SetAnimatorTriggerIfExists("Walk");
                }
                else
                {
                    // 2페이즈: 비행(점프) 애니메이션
                    animator.SetInteger("State", 4);
                    SetAnimatorTriggerIfExists("BoosterJump");
                }
            }
            else
            {
                // 이동 정지 트리거 발동
                SetAnimatorTriggerIfExists("StopBooster");
                SetAnimatorTriggerIfExists("StopWalk");

                // 이동 완료 후 강제로 대기(3 또는 0)로 리셋하지 않고 직전의 자세를 고정 유지함
            }
        }
    }

    private HashSet<int> _animatorParameterHashes;

    /// <summary>Animator 에 그 파라미터가 있는지 (처음 쓸 때 1회 수집).</summary>
    public bool HasAnimatorParameter(string name)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;

        if (_animatorParameterHashes == null)
        {
            _animatorParameterHashes = new HashSet<int>();
            foreach (AnimatorControllerParameter parameter in animator.parameters)
                _animatorParameterHashes.Add(parameter.nameHash);
        }

        return _animatorParameterHashes.Contains(Animator.StringToHash(name));
    }

    /// <summary>Animator 에 그 Trigger 가 있을 때만 켠다 (없는 이름은 매번 경고가 나서 건너뜀).</summary>
    public void SetAnimatorTriggerIfExists(string name)
    {
        if (HasAnimatorParameter(name))
            animator.SetTrigger(name);
    }

    /// <summary>(v2 연출) Animator 상태를 직접 재생한다 (전이 파라미터가 없는 Jumping·Lending·Brake 등). 상태가 없으면 false.</summary>
    public bool PlayAnimatorState(string stateName)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;

        int hash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, hash))
            return false;

        animator.Play(hash, 0, 0f);
        return true;
    }

    /// <summary>
    /// 끊긴 패턴의 애니 자세를 풀고 Idle 로 되돌린다 (빨강 칩 되감기·페이즈 전환).
    /// Boss.controller 의 공격 전이는 모두 Idle 에서만 시작하고 `포격`(StopHowitzer)·짓밟기 예고(StompAttack)·Walk(StopWalk) 는
    /// 해당 트리거로만 빠져나온다 → 패턴이 끊긴 채 두면 그 자세로 굳고 이후 공격 트리거를 받지 못한다 (BUG-033·037).
    /// 남은 트리거(StopWalk 등)가 다음 전이를 바로 끊지 않게 전부 리셋한다.
    /// </summary>
    public void ResetAnimatorToIdle()
    {
        _isDownPoseHeld = false; // 기절·그로기 자세 유지도 함께 푼다 (속도는 다음 Update 에서 BossTime 배율로)
        _isDownPoseFrozen = false;

        if (animator == null || animator.runtimeAnimatorController == null)
            return;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Trigger)
                animator.ResetTrigger(parameter.nameHash);
        }

        if (!PlayAnimatorState(IdleStateName))
            GameLog.Warn($"[Boss] Animator 에 '{IdleStateName}' 상태가 없어 자세를 되돌리지 못함", this);
    }

    /// <summary>
    /// (v2 Stunned·Groggy) 끊긴 패턴 자세를 지우고 주저앉는 자세를 재생한 뒤 멈춤 지점에서 유지한다.
    /// 상태를 벗어나면 <see cref="ReleaseDownPose"/>. spec: boss.md 2장·5장 Stunned "lending 정지"
    /// </summary>
    public void HoldDownPose()
    {
        ResetAnimatorToIdle();
        if (!PlayAnimatorState(_downPoseState))
        {
            GameLog.Warn($"[Boss] Animator 에 '{_downPoseState}' 상태가 없어 기절·그로기 자세를 재생하지 못함", this);
            return;
        }

        _isDownPoseHeld = true;
    }

    /// <summary>(v2) 기절·그로기 자세를 풀고 Idle 로 되돌린다. 유지 중이 아니면 아무것도 하지 않는다.</summary>
    public void ReleaseDownPose()
    {
        if (_isDownPoseHeld)
            ResetAnimatorToIdle();
    }

    /// <summary>자세 유지 중 매 프레임: 멈춤 지점까지는 BossTime 배율로 재생, 도달하면 그 지점에 고정 (속도 0 → 전이 시간도 안 흐름).</summary>
    private void UpdateDownPose()
    {
        if (_isDownPoseFrozen)
        {
            animator.speed = 0f;
            return;
        }

        animator.speed = UnMachine.Boss.BossTime.Scale;
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        if (info.shortNameHash != Animator.StringToHash(_downPoseState)
            || info.normalizedTime < _downPoseHoldNormalized)
            return;

        // 큰 프레임에 Exit Time 을 넘겨 전이가 시작됐어도 멈춤 지점으로 다시 맞춘다
        animator.Play(info.shortNameHash, 0, _downPoseHoldNormalized);
        animator.speed = 0f;
        _isDownPoseFrozen = true;
    }

    private const string IdleStateName = "Idle";
    private const string DeathClipName = "Lending";
    private const float DeathEffectDelaySeconds = 2f; // 사망 → 폭발·비활성화 (기존 값)

    /// <summary>Animator 컨트롤러에 들어 있는 클립을 이름으로 찾는다. 없으면 null.</summary>
    private AnimationClip FindAnimatorClip(string clipName)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return null;

        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name == clipName)
                return clip;
        }

        return null;
    }


    /// <summary>
    /// 2페이즈 경계 HP 비율 (boss.md 5장 "HP 50% 최초 하회"). 정확히 50%는 1페이즈.
    /// </summary>
    public const float Phase2HpRatio = 0.5f;

    /// <summary>
    /// HP 비율 → 페이즈. 비율 >= 50% 이면 1, 미만이면 2. 체력바 표시도 이 함수를 쓴다.
    /// </summary>
    public static int PhaseForRatio(float hpRatio)
    {
        return hpRatio >= Phase2HpRatio ? 1 : 2;
    }

    /// <summary>현재 HP 비율 0~1. 체력바 UI(V5Root) 등 런타임 표시용.</summary>
    public float HpRatio => maxHP > 0f ? currentHP / maxHP : 0f;

    /// <summary>
    /// 현재 페이즈 계산
    /// </summary>
    public int GetCurrentPhase()
    {
        return PhaseForRatio(currentHP / maxHP);
    }

    /// <summary>
    /// 플레이어 방향으로 보스 좌우 방향 전환 (localScale.x flip)
    /// Dead/Appearing 상태 또는 _facingLocked 중에는 동작하지 않음
    /// </summary>
    private void FacePlayer()
    {
        if (_facingLocked) return;
        if (player == null || currentState == BossState.Dead || currentState == BossState.Appearing)
            return;

        // (v2) 기절·그로기 중에는 쓰러진 방향 그대로 (플레이어를 따라 돌아보지 않음)
        if (currentState == BossState.Stunned || currentState == BossState.Groggy)
            return;

        float dirX = player.position.x - transform.position.x;
        if (Mathf.Abs(dirX) > 0.1f)
        {
            Vector3 scale = transform.localScale;
            float absX = Mathf.Abs(scale.x);
            scale.x = dirX > 0 ? absX : -absX;
            transform.localScale = scale;
        }
    }

    /// <summary>
    /// 돌진 등 패턴 진행 중 facing 잠금 — dirX > 0이면 오른쪽, < 0이면 왼쪽으로 고정
    /// </summary>
    public void LockFacing(float dirX)
    {
        _facingLocked = true;
        if (Mathf.Abs(dirX) > 0.01f)
        {
            Vector3 scale = transform.localScale;
            float absX = Mathf.Abs(scale.x);
            scale.x = dirX > 0 ? absX : -absX;
            transform.localScale = scale;
        }
    }

    /// <summary>facing 이 잠겨 있는지 (공격 중). 사격이 등 뒤로 나가지 않게 할 때 쓴다 (BUG-038).</summary>
    public bool IsFacingLocked => _facingLocked;

    /// <summary>
    /// (v2 P1) 화면 밖 동안 피해를 거부한다. 자물쇠 표시(IsInvulnerable)·InvulnerableChanged 는 바뀌지 않는다. (T46)
    /// </summary>
    public void SetUntargetable(bool value)
    {
        _isUntargetable = value;
    }

    /// <summary>
    /// facing 잠금 해제 — 이후 FacePlayer()가 다시 동작함
    /// </summary>
    public void UnlockFacing()
    {
        _facingLocked = false;
    }

    private void Update()
    {
        // 매 프레임 플레이어 방향으로 보스 회전
        FacePlayer();

        // 칩 슬로우·히트스톱에 애니도 맞춘다 (짓밟기 판정이 애니 이벤트라 대기 시간과 같은 배율이어야 함)
        if (_isFlowV2Active && animator != null && animator.enabled)
        {
            if (_isDownPoseHeld)
                UpdateDownPose();
            else
                animator.speed = UnMachine.Boss.BossTime.Scale;
        }

        _battleRestart?.Tick();

#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F6))
            DebugSetHpToPhaseBoundary();

        if (Input.GetKeyDown(KeyCode.F1))
        {
            float targetHP = maxHP * 0.49f;
            currentHP = targetHP;

            if (healthBar != null)
                healthBar.UpdateHealth(currentHP);

            Debug.Log($"[Debug] F1: 보스 HP를 {targetHP:F0} (49%)로 강제 설정 → 2페이즈 전환 유도");

            // v2: TakeDamage 와 같은 경로 (BossFlowMachine PhaseTransition, Groggy 면 보류) — T33
            if (_isFlowV2Active)
            {
                TryRequestFlowPhaseTransition();
                return;
            }

            // 페이즈 전환 트리거 (이미 Attacking 중이라면 즉시 전환)
            int newPhase = GetCurrentPhase();
            if (newPhase != currentPhase && !hasPhaseTransitioned)
            {
                currentPhase = newPhase;
                hasPhaseTransitioned = true;

                BossBT.BTNode oldBT = _activeBT;
                _activeBT = _phase2BT;
                ResetBehaviorTree(oldBT);
                ResetBehaviorTree(_activeBT);

                // BossAttackPatterns 코루틴 강제 종료
                if (attackPatterns != null)
                    attackPatterns.ForceStopAllPatterns();

                SetBoosterActive(false);

                CancelHitInvincibility();
                StopAllCoroutines();

                SpawnPhaseTransitionEffect();

                NotifyPhaseChanged();

                StartBattleLoop();
                Debug.Log("[Debug] F1: 2페이즈 전환 완료 → 드론 패턴 활성화됨");
            }
        }
#endif
    }

#if UNITY_EDITOR
    /// <summary>
    /// [디버그 F6] HP를 정확히 경계값(maxHP × 50%)으로 설정. 페이즈 전환은 하지 않는다.
    /// 이 상태에서 1P 유지를 확인한 뒤, 실제 타격으로 TakeDamage 경로의 2P 전환을 확인한다.
    /// </summary>
    private void DebugSetHpToPhaseBoundary()
    {
        currentHP = maxHP * Phase2HpRatio;

        if (damageHandler != null)
            damageHandler.SetHP(currentHP / maxHP);

        if (healthBar != null)
            healthBar.UpdateHealth(currentHP);

        GameLog.Info(
            $"[Debug] F6: 보스 HP {currentHP:F0}/{maxHP:F0} (경계) → 계산 페이즈 {GetCurrentPhase()}, 현재 {currentPhase}",
            this);
    }

    // ── 테스트 패널 (Editor/BossTestPanel) 전용 ──

    /// <summary>(에디터 전용) HP 비율 0~1.</summary>
    public float DebugHpRatio => HpRatio;

    /// <summary>(에디터 전용) P1 화면 밖 피해 거부 중인지.</summary>
    public bool DebugIsUntargetable => _isUntargetable;

    /// <summary>(에디터 전용) v2 흐름이 실제로 켜졌는지.</summary>
    public bool DebugIsFlowV2Active => _isFlowV2Active;

    /// <summary>(에디터 전용) HP 를 비율로 맞춘다. v2 면 50% 미만일 때 TakeDamage 와 같은 경로로 전환 요청.</summary>
    public void DebugSetHpRatio(float ratio)
    {
        currentHP = maxHP * Mathf.Clamp01(ratio);
        if (damageHandler != null)
            damageHandler.SetHP(currentHP / maxHP);
        if (healthBar != null)
            healthBar.UpdateHealth(currentHP);

        GameLog.Info($"[TestPanel] 보스 HP {currentHP:F0}/{maxHP:F0} ({ratio:P0})", this);
        if (_isFlowV2Active)
            TryRequestFlowPhaseTransition();
    }

    /// <summary>(에디터 전용) 즉시 사망 (HP 0 → Dead, 사망 정리 경로 그대로).</summary>
    public void DebugKill()
    {
        currentHP = 0f;
        if (damageHandler != null)
            damageHandler.SetHP(0f);
        if (healthBar != null)
            healthBar.UpdateHealth(currentHP);

        GameLog.Info("[TestPanel] 보스 즉시 사망", this);
        ChangeState(BossState.Dead);
    }

    /// <summary>(에디터 전용) 켜져 있는 경고 마커 수.</summary>
    public int DebugCountActiveWarningMarkers()
    {
        int count = 0;
        for (int i = 0; i < activeWarningMarkers.Count; i++)
        {
            if (activeWarningMarkers[i] != null && activeWarningMarkers[i].activeSelf)
                count++;
        }

        return count;
    }
#endif

    /// <summary>
    /// 피격 처리
    /// </summary>
    public void TakeDamage(float damage)
    {
        // Appearing 상태에서는 무적
        if (currentState == BossState.Appearing)
            return;

        // 피격 무적 프레임 중이면 무시
        if (_isInvincible)
            return;

        // v2 P1 화면 밖: 피해 거부 (자물쇠 표시 없음 — IsInvulnerable 과 별개, T46)
        if (_isUntargetable)
            return;

        // Attacking, Resting, Idle 상태에서만 피격 판정 (v2 는 예고·반격 틈·기절·그로기도 포함)
        if (currentState != BossState.Attacking &&
            currentState != BossState.Resting &&
            currentState != BossState.Idle &&
            !(_isFlowV2Active && IsFlowV2DamageableState(currentState)))
            return;

        // 피격 무적 + 깜빡임 시작 (이전 코루틴 중복 방지)
        if (_hitInvincibilityCoroutine != null)
            StopCoroutine(_hitInvincibilityCoroutine);
        _hitInvincibilityCoroutine = StartCoroutine(HitInvincibilityCoroutine());

        float rawDamage = damage;

        // v2: 상태별 받는 피해 배율 (spec: boss.md 4장)
        if (_isFlowV2Active)
        {
            float multiplier = _flowDriver.DamageMultiplier;
            float scaled = damage * multiplier;
            GameLog.Info($"[Boss] 피해 {damage:F1} × {multiplier:F2} = {scaled:F1} ({currentState})", this);
            damage = scaled;
        }

        currentHP -= damage;
        Damaged?.Invoke(rawDamage);

        // v2: 피격 히트스톱 (World 채널 정지 + HitstopManager 위임, 긴 쪽 유지). spec: boss.md 5장 Hit (T35)
        if (_isFlowV2Active && _hitStopSeconds > 0f)
            UnMachine.Core.GameClock.HitStop(_hitStopSeconds);

        // DamageHandler HP 동기화 — OnHPChanged 이벤트를 통해 HP UI 갱신
        if (damageHandler != null)
            damageHandler.SetHP(currentHP / maxHP);

        // 체력 바 업데이트
        if (healthBar != null)
        {
            healthBar.UpdateHealth(currentHP);
        }

        // 페이즈 재계산
        int newPhase = GetCurrentPhase();
        if (_isFlowV2Active)
        {
            // v2: 정리·무적·2P 시작은 BossFlowMachine PhaseTransition 이 맡는다 (T33, spec: boss.md 8장)
            TryRequestFlowPhaseTransition();
        }
        else if (newPhase != currentPhase && !hasPhaseTransitioned)
        {
            currentPhase = newPhase;
            hasPhaseTransitioned = true;

            // 1) 실행 중인 BT 노드 플래그 선초기화 (코루틴 중단 전에 수행)
            BossBT.BTNode oldBT = _activeBT;
            _activeBT = GetCurrentPhase() == 1 ? _phase1BT : _phase2BT;
            ResetBehaviorTree(oldBT);
            ResetBehaviorTree(_activeBT);

            // 2) BossAttackPatterns 코루틴 강제 종료
            //    StopAllCoroutines()는 BossController 코루틴만 멈추므로
            //    BossAttackPatterns(별개 MonoBehaviour)는 반드시 별도 정리해야 함
            if (attackPatterns != null)
                attackPatterns.ForceStopAllPatterns();  // Charge 관성/facing lock/플래그 포함 정리

            // 3) 부스터 이펙트 비활성화 (RestingState 도중 중단 시 이펙트가 남는 현상 방지)
            SetBoosterActive(false);

            // 4) 무적/깜빡임 즉시 해제 후 BossController 코루틴 전체 중단
            CancelHitInvincibility();
            StopAllCoroutines();

            // 3) 씬에 남은 발사체 전부 회수 → 보스 이동 막힘 방지
            ClearAllActiveProjectiles();

            // 4) 페이즈 전환 이펙트
            SpawnPhaseTransitionEffect();

            // 페이즈 전환 알림 (정리 완료 후, 새 루프 시작 전 — 구독자가 이전 페이즈 기믹을 회수하고 다음 기믹을 시작)
            NotifyPhaseChanged();

            // 5) 새 상태 시작 (레거시 Idle 코루틴. v2 는 위 분기에서 처리)
            StartBattleLoop();
        }

        // 사망 체크
        if (currentHP <= 0)
        {
            ChangeState(BossState.Dead);
        }
    }

    /// <summary>
    /// 페이즈 전환 연출
    /// </summary>
    /// <summary>
    /// 피격 무적 코루틴 — hitInvincibilityDuration 동안 깜빡임 + 무적 처리
    /// </summary>
    private IEnumerator HitInvincibilityCoroutine()
    {
        _isInvincible = true;

        // SpriteRenderer 자동 검색 (인스펙터 미지정 시 한 번만 수행)
        if (hitFlashSprites == null || hitFlashSprites.Length == 0)
            hitFlashSprites = GetComponentsInChildren<SpriteRenderer>();

        // 깜빡임 간격: 무적 시간을 (횟수 × 2)로 나눠 켜고/끄기 반복
        float flashInterval = hitInvincibilityDuration / (hitFlashCount * 2);

        for (int i = 0; i < hitFlashCount; i++)
        {
            SetHitBlink(true);
            yield return new WaitForSeconds(flashInterval);
            SetHitBlink(false);
            yield return new WaitForSeconds(flashInterval);
        }

        _isInvincible = false;
        _hitInvincibilityCoroutine = null;
    }

    /// <summary>
    /// 피격 무적 즉시 취소 — StopAllCoroutines() 전에 반드시 호출하여
    /// 스프라이트 가시성과 무적 플래그를 안전하게 복원
    /// </summary>
    private void CancelHitInvincibility()
    {
        if (_hitInvincibilityCoroutine != null)
        {
            StopCoroutine(_hitInvincibilityCoroutine);
            _hitInvincibilityCoroutine = null;
        }
        _isInvincible = false;
        SetSpritesVisible(true);
        SetSpritesWhite(false);
    }

    /// <summary>
    /// 지정된 SpriteRenderer 배열의 활성/비활성 일괄 전환
    /// </summary>
    private void SetSpritesVisible(bool visible)
    {
        if (hitFlashSprites == null) return;
        foreach (var sr in hitFlashSprites)
            if (sr != null) sr.enabled = visible;
    }

    /// <summary>
    /// 피격 점멸 한 칸. 레거시 = 숨김/보임, v2 = 흰색/원래 (스프라이트가 꺼져 있으면 흰색이 안 보이므로 숨기지 않는다, T35).
    /// </summary>
    private void SetHitBlink(bool isOff)
    {
        if (_isFlowV2Active && GetHitWhiteMaterial() != null)
            SetSpritesWhite(isOff);
        else
            SetSpritesVisible(!isOff);
    }

    /// <summary>흰 실루엣 머티리얼로 바꾸거나 원래 머티리얼로 되돌린다. 색(예고 틴트)은 건드리지 않는다.</summary>
    private void SetSpritesWhite(bool white)
    {
        if (white == _isHitWhite || hitFlashSprites == null)
            return;

        Material whiteMaterial = GetHitWhiteMaterial();
        if (white && whiteMaterial == null)
            return;

        if (white)
        {
            if (_hitOriginalMaterials == null || _hitOriginalMaterials.Length != hitFlashSprites.Length)
                _hitOriginalMaterials = new Material[hitFlashSprites.Length];

            for (int i = 0; i < hitFlashSprites.Length; i++)
            {
                SpriteRenderer sr = hitFlashSprites[i];
                if (sr == null) continue;
                _hitOriginalMaterials[i] = sr.sharedMaterial;
                sr.sharedMaterial = whiteMaterial;
            }
        }
        else if (_hitOriginalMaterials != null)
        {
            for (int i = 0; i < hitFlashSprites.Length && i < _hitOriginalMaterials.Length; i++)
            {
                SpriteRenderer sr = hitFlashSprites[i];
                if (sr != null && _hitOriginalMaterials[i] != null)
                    sr.sharedMaterial = _hitOriginalMaterials[i];
            }
        }

        _isHitWhite = white;
    }

    /// <summary>지정 머티리얼 → 없으면 GUI/Text Shader 흰색 (스프라이트 알파만 쓰는 단색 = 흰 실루엣). 셰이더가 없으면 null.</summary>
    private Material GetHitWhiteMaterial()
    {
        if (_hitWhiteMaterial != null)
            return _hitWhiteMaterial;

        if (_runtimeHitWhiteMaterial == null)
        {
            Shader shader = Shader.Find("GUI/Text Shader");
            if (shader == null)
                return null;

            _runtimeHitWhiteMaterial = new Material(shader) { color = Color.white };
        }

        return _runtimeHitWhiteMaterial;
    }

    private void OnDestroy()
    {
        if (_runtimeHitWhiteMaterial != null)
            Destroy(_runtimeHitWhiteMaterial);
    }

    private IEnumerator PhaseTransitionEffect()
    {
        if (phaseTransitionEffect != null)
        {
            GameObject fx = Instantiate(phaseTransitionEffect, transform.position, Quaternion.identity);
            
            // 카메라 자식으로 들어가되 월드 Z가 0.16f로 유지되도록 카메라 Z 기반 fallbackDistance 동적 계산
            // ★ [현민(LHM) 작업 · 외부 스크립트] Hovl/HS_ScreenEffect(외부 에셋) 설정값을 바꿔 사용 — 에셋 스크립트 수정 없음 (프리팹 파티클 크기가 화면 비율로 바뀌는 건 에셋 자체 동작)
            Hovl.HS_ScreenEffect hsEffect = fx.GetComponent<Hovl.HS_ScreenEffect>();
            if (hsEffect != null)
            {
                Camera cam = Camera.main;
                float camZ = cam != null ? cam.transform.position.z : -10f;
                hsEffect.snapOnStart = true;
                hsEffect.parentToCameraOnStart = true;
                hsEffect.fallbackDistance = 0.16f - camZ;
            }

            Vector3 pos = fx.transform.position;
            pos.z = 0.16f;
            fx.transform.position = pos;
        }





        // 카메라 쉐이크 등 추가 연출 가능
        yield return new WaitForSeconds(0.5f);
    }






    /// <summary>
    /// (BUG-025) 보스 처치 = 챕터 클리어 → 구역 저장을 지운다. 지우지 않으면 사망 컷씬은 저장 대상이 아니라
    /// 저장이 이 보스 씬에 남아 메인 Continue 가 보스전부터 다시 시작했다 (현민 결정 2026-12-03: 클리어 뒤 Continue 비활성).
    /// 실제 보스 씬(v2 + Build Settings 에 있는 씬)에서만 — 테스트 씬에서 개발용 저장을 지우지 않게.
    /// </summary>
    private void ClearSectionSaveOnClear()
    {
        if (!_clearSectionSaveOnClear || !_isFlowV2Active)
            return;

        if (!Application.CanStreamedLevelBeLoaded(gameObject.scene.path))
            return;

        // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/SectionSave.Clear — 공개 API 호출만 (원본 수정 없음)
        SectionSave.Clear();
        GameLog.Info("[Boss] 클리어 → 구역 저장 초기화 (Continue 비활성)", this);
    }

    /// <summary>
    /// Dead 상태 - 사망 처리
    /// </summary>
    private IEnumerator DeadState()
    {
        Debug.Log("[Boss] 보스 사망 상태 진입 - 오브젝트 정리 시작");

        ClearSectionSaveOnClear();

        // 1. 모든 공격 코루틴 및 물리 이동/Facing 고정 강제 중단
        if (attackPatterns != null)
        {
            attackPatterns.ForceStopAllPatterns();
        }

        // 2. 씬에 남아있는 모든 발사체 (총알, 캐논볼, 경고 마커) 비활성화 및 회수
        ClearAllActiveProjectiles();

        // 3. 씬에 남아있는 모든 드론 비활성화 및 회수
        for (int i = activeDrones.Count - 1; i >= 0; i--)
        {
            GameObject drone = activeDrones[i];
            if (drone != null)
            {
                ReturnDroneToPool(drone);
            }
        }
        activeDrones.Clear();

        // 사망 자세: Boss.controller 에 Dead 상태·전이가 없어 트리거만으로는 끊긴 공격 자세(포격·짓밟기 예고)로 굳는다.
        // Lending 상태로 재생하면 Lending → Idle 전이(0.25초부터)로 다시 일어서므로, Animator 를 끄고 클립을 직접 샘플해
        // 끝 프레임(주저앉음)에서 멈춘다. spec: boss.md 2장 lending = 사망. 클립이 없으면 예전 트리거
        ResetAnimatorToIdle();
        AnimationClip deathPose = FindAnimatorClip(DeathClipName);
        if (deathPose != null)
        {
            animator.enabled = false;
        }
        else
        {
            GameLog.Warn($"[Boss] Animator 에 '{DeathClipName}' 클립이 없어 사망 자세를 재생하지 못함", this);
            SetAnimatorTriggerIfExists("Dead");
        }

        // 배틀 BGM 정지
        if (audioSource != null && audioSource.clip == battleBGM)
        {
            audioSource.Stop();
        }

        // 기존 WaitForSeconds(2f) 와 같은 시계로 기다리며 자세를 진행 → 클립 길이 뒤로는 끝 프레임 유지
        float deathElapsed = 0f;
        while (deathElapsed < DeathEffectDelaySeconds)
        {
            if (deathPose != null)
                deathPose.SampleAnimation(animator.gameObject, Mathf.Min(deathElapsed, deathPose.length));

            yield return null;
            deathElapsed += Time.deltaTime; // guard-allow: 레거시 사망 대기와 같은 시계 (WaitForSeconds 대체)
        }


        // 사망 이펙트
        if (deathEffect != null)
        {
            Instantiate(deathEffect, GetBodyCenter(), Quaternion.identity); // 피벗(발밑)이 아니라 몸통 중심 (BUG-032)
        }

        // 보스 오브젝트 비활성화
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 몸통 중심 월드 위치. 보스 피벗은 발밑이라 이펙트를 그대로 두면 몸 아래에 터진다.
    /// 콜라이더가 꺼져 있어도(P1 화면 밖 등) 쓸 수 있게 bounds 대신 오프셋을 변환한다.
    /// </summary>
    private Vector3 GetBodyCenter()
    {
        if (TryGetComponent(out BoxCollider2D box))
            return transform.TransformPoint(box.offset);

        if (TryGetComponent(out SpriteRenderer sprite) && sprite.sprite != null)
            return sprite.bounds.center;

        return transform.position;
    }

    /// <summary>
    /// 페이즈 전환 알림. 레거시 전환 블록(TakeDamage, 에디터 F1) 또는 v2 ApplyFlowPhase 에서 currentPhase 갱신 후 호출한다.
    /// </summary>
    private void NotifyPhaseChanged()
    {
        GameLog.Info($"[Boss] PhaseChanged → {currentPhase}", this);
        PhaseChanged?.Invoke(currentPhase);
    }

    /// <summary>
    /// 전투 루프를 시작한다 (전투 시작, 페이즈 전환 직후). v2 면 BossFlowDriver 가 현재 페이즈로 루프를 (다시) 시작하고,
    /// 아니면 기존처럼 Idle 코루틴으로 들어간다.
    /// </summary>
    private void StartBattleLoop()
    {
        if (_isFlowV2Active)
        {
            _flowDriver.StartLoop(currentPhase);
            return;
        }

        ChangeState(BossState.Idle);
    }

    /// <summary>(useFlowV2) BossFlowDriver 가 흐름 상태를 반영한다. 상태값·Animator 만 바꾸고 코루틴은 시작하지 않는다.</summary>
    public void ApplyFlowState(BossState state)
    {
        if (!_isFlowV2Active)
        {
            GameLog.Warn($"[Boss] useFlowV2 가 꺼져 있는데 ApplyFlowState({state}) 호출 → 무시", this);
            return;
        }

        ChangeState(state);
    }

    /// <summary>
    /// (useFlowV2) HP 가 50% 아래로 처음 내려갔으면 Driver 에 페이즈 전환을 요청한다 (1회). Groggy 중이면 Driver 가 보류한다.
    /// spec: boss.md 8장 전환 1 "HP 50% 최초 하회"
    /// </summary>
    private void TryRequestFlowPhaseTransition()
    {
        if (hasPhaseTransitioned || GetCurrentPhase() != 2)
            return;

        // 받아들여졌을 때만 1회 소진 (루프 시작 전·Dead 로 거절되면 다음 판정에서 다시 시도)
        if (_flowDriver.RequestPhaseTransition())
            hasPhaseTransitioned = true;
    }

    /// <summary>
    /// (useFlowV2) PhaseTransition 진입 시 BossFlowDriver 가 호출한다. 패턴 강제 종료·발사체 회수·부스터 끄기·
    /// 피격 깜빡임 해제·기존 전환 이펙트. 무적은 상태값(PhaseTransition)으로 <see cref="ComputeInvulnerable"/> 가 판정한다.
    /// spec: boss.md 8장 전환 2 "진행 중 패턴 중단, 화면의 탄 제거, 완전 무적"
    /// </summary>
    public void EnterFlowPhaseTransition()
    {
        if (!_isFlowV2Active)
        {
            GameLog.Warn("[Boss] useFlowV2 가 꺼져 있는데 EnterFlowPhaseTransition 호출 → 무시", this);
            return;
        }

        if (attackPatterns != null)
            attackPatterns.ForceStopAllPatterns(); // Charge 관성·facing lock 포함 정리

        SetBoosterActive(false);
        ResetAnimatorToIdle(); // 끊긴 패턴 자세로 굳지 않게 (BUG-033). 부스터 끄기의 StopWalk 트리거도 여기서 지움
        CancelHitInvincibility();
        ClearAllActiveProjectiles();
        SpawnPhaseTransitionEffect(); // 기존 화면 이펙트 유지. 역재생·증기·틴트는 T34

        GameLog.Info("[Boss] PhaseTransition 진입: 패턴 중단·발사체 회수·무적", this);
    }

    /// <summary>
    /// (useFlowV2) BossFlowMachine 의 페이즈가 바뀌면(PhaseTransition 종료) Driver 가 호출한다 → PhaseChanged 알림.
    /// 호출 직후 Driver 가 새 페이즈로 Idle → 다음 패턴을 시작한다 (기존 "알림 후 새 루프" 순서 유지).
    /// </summary>
    public void ApplyFlowPhase(int phase)
    {
        if (!_isFlowV2Active)
        {
            GameLog.Warn($"[Boss] useFlowV2 가 꺼져 있는데 ApplyFlowPhase({phase}) 호출 → 무시", this);
            return;
        }

        if (phase == currentPhase)
            return;

        currentPhase = phase;
        NotifyPhaseChanged();
    }

    /// <summary>페이즈 전환 화면 이펙트 생성 (레거시·v2 공용). 카메라 자식으로 붙고 월드 Z 0.16 유지.</summary>
    private void SpawnPhaseTransitionEffect()
    {
        if (phaseTransitionEffect == null)
            return;

        GameObject fx = Instantiate(phaseTransitionEffect, transform.position, Quaternion.identity);

        // 카메라 자식으로 들어가되 월드 Z가 0.16f로 유지되도록 카메라 Z 기반 fallbackDistance 동적 계산
        // ★ [현민(LHM) 작업 · 외부 스크립트] Hovl/HS_ScreenEffect(외부 에셋) 설정값을 바꿔 사용 — 에셋 스크립트 수정 없음
        Hovl.HS_ScreenEffect hsEffect = fx.GetComponent<Hovl.HS_ScreenEffect>();
        if (hsEffect != null)
        {
            Camera cam = Camera.main;
            float camZ = cam != null ? cam.transform.position.z : -10f;
            hsEffect.snapOnStart = true;
            hsEffect.parentToCameraOnStart = true;
            hsEffect.fallbackDistance = 0.16f - camZ;
        }

        Vector3 pos = fx.transform.position;
        pos.z = 0.16f;
        fx.transform.position = pos;
    }

    /// <summary>v2 에서 기존 3상태(Idle·Attacking·Resting) 외에 피격을 받는 상태. PhaseTransition 은 제외 (T33 무적).</summary>
    private static bool IsFlowV2DamageableState(BossState state)
    {
        return state == BossState.Telegraph
            || state == BossState.Punishable
            || state == BossState.Stunned
            || state == BossState.Groggy;
    }

    /// <summary>무적 표시 대상 판정의 단일 기준. T19에서 2페이즈 쉴드 조건을 여기에 더한다.</summary>
    private bool ComputeInvulnerable()
    {
        // spec: boss.md 8장 전환 2 "완전 무적" (v2 PhaseTransition — 피격 판정에서도 제외됨, T33)
        return currentState == BossState.Appearing
            || currentState == BossState.PhaseTransition;
    }

    /// <summary>
    /// 현재 상태 기준 무적 표시 여부를 계산하고, 바뀌었으면 InvulnerableChanged 를 발생시킨다.
    /// 피격 0.2초 무적(_isInvincible)은 체력바에 표시하지 않으므로 제외한다 (BACKLOG Q4).
    /// </summary>
    private void UpdateInvulnerableNotification()
    {
        bool invulnerable = ComputeInvulnerable();
        if (invulnerable == _isInvulnerableNotified)
            return;

        _isInvulnerableNotified = invulnerable;
        GameLog.Info($"[Boss] InvulnerableChanged → {invulnerable}", this);
        InvulnerableChanged?.Invoke(invulnerable);
    }

    /// <summary>
    /// (v2, BUG-034) 피해를 받지 않는 동안(등장·페이즈 전환·사망) 보스를 타격 레이어에서 뺀다.
    /// 플레이어 공격·대시는 enemy 레이어에 닿기만 해도 게이지를 채우므로, 무적 보스는 판정에 걸리지 않게 한다 (CSH 원본 수정 없음).
    /// </summary>
    private void UpdateHittableLayer()
    {
        if (!_isFlowV2Active)
            return;

        bool isHittable = !ComputeInvulnerable() && currentState != BossState.Dead;
        gameObject.layer = isHittable ? _hittableLayer : IgnoreRaycastLayer;
    }

    /// <summary>
    /// 플레이어 참조 설정
    /// </summary>
    public void SetPlayer(Transform playerTransform)
    {
        player = playerTransform;
    }

    /// <summary>
    /// 현재 상태 getter
    /// </summary>
    public BossState GetCurrentState()
    {
        return currentState;
    }

    /// <summary>
    /// 공격력 getter
    /// </summary>
    public float GetAttackPower()
    {
        return attackPower;
    }

    /// <summary>
    /// 부스터 점프 속도 getter
    /// </summary>
    public float GetBoosterJumpSpeed()
    {
        return boosterJumpSpeed;
    }

    /// <summary>
    /// 드론 등록
    /// </summary>
    public void RegisterDrone(GameObject drone)
    {
        if (drone != null && !activeDrones.Contains(drone))
        {
            activeDrones.Add(drone);
        }
    }

    /// <summary>
    /// 드론 제거
    /// </summary>
    public void UnregisterDrone(GameObject drone)
    {
        if (drone != null && activeDrones.Contains(drone))
        {
            activeDrones.Remove(drone);
        }
    }

    /// <summary>
    /// 전부 부서진 드론을 등록 해제하고 풀에 돌려준다. 등록돼 있을 때만 한다
    /// (사망 정리·되감기가 이미 회수한 드론이 풀에 두 번 들어가지 않게).
    /// </summary>
    public void ReleaseDrone(GameObject drone)
    {
        if (drone != null && activeDrones.Remove(drone))
        {
            ReturnDroneToPool(drone);
        }
    }

    /// <summary>
    /// 현재 활성 드론 수 getter
    /// </summary>
    public int GetActiveDroneCount()
    {
        return activeDrones.Count;
    }

    /// <summary>
    /// 드론 소환 위치 getter
    /// </summary>
    public Transform GetDroneSpawnOrigin()
    {
        return droneSpawnOrigin;
    }

    /// <summary>
    /// 드론 상승 목표 위치 getter
    /// </summary>
    public Vector3 GetDroneRiseTarget()
    {
        return transform.position + droneRiseTargetOffset;
    }

    /// <summary>
    /// 드론 상승 속도 getter
    /// </summary>
    public float GetDroneRiseSpeed()
    {
        return droneRiseSpeed;
    }

    /// <summary>
    /// 드론 소환 전조 시간 getter
    /// </summary>
    public float GetDroneSpawnAnticipationTime()
    {
        return droneSpawnAnticipationTime;
    }

    /// <summary>
    /// 드론 프리팹 getter
    /// </summary>
    public GameObject GetDronePrefab()
    {
        return dronePrefab;
    }

    /// <summary>
    /// 플레이어 Transform getter
    /// </summary>
    public Transform GetPlayer()
    {
        return player;
    }

    // ── 빨강 칩(레드대시) 되감기 ─────────────────────────────
    // ★ [CSH 요청] 빨강 칩 기록 시작 때 CaptureRewind, 재생 시작 때 RestoreRewind (CSH/PlayerDash 의 RedDash.cs 에서 호출).
    //   일반 적(EnemyManager)의 스냅샷과 같은 방식: 기록 시작 시점 상태로 덮어쓰고, 진행 중이던 패턴은 처음(예고)부터 다시.

    /// <summary>빨강 칩 되감기용 보스 상태 사본.</summary>
    public sealed class RewindSnapshot
    {
        internal BossState State;
        internal Vector3 Position;
        internal Vector3 LocalScale;
        internal bool HasBody;
        internal float Hp;
        internal ulong RandomState; // 레거시 흐름용 BossRandom 상태 (v2 는 Flow 안에 따로 저장)
        internal readonly List<GameObject> Drones = new List<GameObject>();
        internal readonly List<ConductorDrone.RewindState> DroneStates = new List<ConductorDrone.RewindState>(); // Drones 와 같은 순서, 지렁이 드론이 아니면 null

        internal bool HasFlow;
        internal UnMachine.Boss.BossFlowDriver.RewindSnapshot Flow;

        internal UnMachine.Boss.BossGroggyDriver Groggy;
        internal bool HasGroggy;
        internal UnMachine.Boss.BossGroggyDriver.RewindSnapshot GroggyGauge;
    }

    /// <summary>
    /// 현재 상태를 저장한다 (빨강 칩 기록 시작). 꺼져 있거나 등장·사망 중이면 null (되감지 않음).
    /// </summary>
    public RewindSnapshot CaptureRewind()
    {
        if (!isActiveAndEnabled || currentState == BossState.Appearing || currentState == BossState.Dead)
            return null;

        var snapshot = new RewindSnapshot
        {
            State = currentState,
            Position = transform.position,
            LocalScale = transform.localScale,
            HasBody = rb2d != null,
            Hp = currentHP,
            RandomState = UnMachine.Boss.BossRandom.CaptureState(),
        };

        for (int i = 0; i < activeDrones.Count; i++)
        {
            GameObject drone = activeDrones[i];
            if (drone == null)
                continue;

            // 머리·몸체 HP·생존·위치까지 저장 → 기록 중 부서져도 되감으면 되살아남 (보스 HP 와 같은 기준)
            ConductorDrone conductor = drone.GetComponentInChildren<ConductorDrone>(true);
            snapshot.Drones.Add(drone);
            snapshot.DroneStates.Add(conductor != null ? conductor.CaptureRewind() : null);
        }

        if (_isFlowV2Active)
        {
            snapshot.HasFlow = _flowDriver.TryCaptureRewind(out snapshot.Flow);
            if (!snapshot.HasFlow)
                return null; // 루프 시작 전 → 되감을 흐름이 없음

            // P1 점프 중이면 공중 높이를 저장하지 않는다 (BUG-031·032: 되감은 뒤 천장 위에 갇힘)
            if (_flowDriver.TryGetRewindPosition(out Vector3 groundedPosition))
                snapshot.Position = groundedPosition;

            snapshot.Groggy = GetComponent<UnMachine.Boss.BossGroggyDriver>();
            snapshot.HasGroggy = snapshot.Groggy != null && snapshot.Groggy.TryCaptureRewind(out snapshot.GroggyGauge);
        }

        return snapshot;
    }

    /// <summary>
    /// 저장한 상태로 덮어쓴다 (빨강 칩 재생 시작): 패턴·발사체·기록 중 소환된 드론 정리 → 위치·방향·HP (속도는 0) → 흐름·그로기.
    /// 진행 중이던 패턴은 같은 단위를 예고부터 다시 한다 (v2). 레거시 흐름은 Idle 부터 다시.
    /// 기록 중 사망·페이즈 전환이 끝났거나(페이즈가 바뀜) 루프가 새로 시작됐으면 되돌리지 않고 그대로 둔다.
    /// </summary>
    /// <returns>되돌렸으면 true.</returns>
    public bool RestoreRewind(RewindSnapshot snapshot)
    {
        if (snapshot == null || !isActiveAndEnabled)
            return false;

        if (currentState == BossState.Dead || currentState == BossState.Appearing)
            return false;

        if (_isFlowV2Active && (!snapshot.HasFlow || !_flowDriver.CanRestoreRewind(snapshot.Flow)))
        {
            GameLog.Warn($"[Boss] 빨강 칩 되감기 생략: 흐름을 되돌릴 수 없음 (저장 {snapshot.Flow.State} → 지금 {_flowDriver.State})", this);
            return false;
        }

        // 1) 진행 중 패턴·피격 깜빡임 정리 (발사체를 회수하기 전에 멈춰야 회수 뒤 다시 쏘지 않음)
        if (attackPatterns != null)
            attackPatterns.ForceStopAllPatterns();
        CancelHitInvincibility();
        if (!_isFlowV2Active)
        {
            StopAllCoroutines(); // 레거시 Idle·Attacking·Resting 코루틴
            SetBoosterActive(false);
        }

        // 2) 발사체 전부 회수 + 기록 중 새로 소환된 드론 회수 (일반 적 되감기의 탄 회수와 같은 기준)
        ClearAllActiveProjectiles();
        for (int i = activeDrones.Count - 1; i >= 0; i--)
        {
            GameObject drone = activeDrones[i];
            if (drone != null && snapshot.Drones.Contains(drone))
                continue;

            activeDrones.RemoveAt(i);
            if (drone != null)
                ReturnDroneToPool(drone);
        }

        RestoreRewindDrones(snapshot);

        // 3) 위치·방향 복원, 속도 0 (리지드바디 위치도 같이 맞춰야 다음 물리 스텝에서 되돌아가지 않음)
        transform.position = snapshot.Position;
        transform.localScale = snapshot.LocalScale;
        if (snapshot.HasBody && rb2d != null)
        {
            rb2d.position = snapshot.Position;
            rb2d.linearVelocity = Vector2.zero; // 저장 당시 속도(돌진 등)는 되돌리지 않는다: 패턴을 예고부터 다시 하므로 예고 동안 미끄러진다 (걷기는 흐름이 다시 넣음)
        }

        // 4) HP — 페이즈 경계를 넘나드는 복원은 하지 않는다 (페이즈·전환 요청은 되돌리지 않음)
        if (PhaseForRatio(snapshot.Hp / maxHP) == PhaseForRatio(currentHP / maxHP) && !Mathf.Approximately(snapshot.Hp, currentHP))
        {
            currentHP = snapshot.Hp;
            if (damageHandler != null)
                damageHandler.SetHP(currentHP / maxHP);
            if (healthBar != null)
                healthBar.UpdateHealth(currentHP);
        }

        // 5) 흐름 (위치를 먼저 되돌려야 예고 띠가 저장 위치에 그려짐) → 그로기 (흐름 뒤: Groggy 이탈 알림이 게이지를 0으로 만듦)
        if (_isFlowV2Active)
        {
            _flowDriver.RestoreRewind(snapshot.Flow);
            if (snapshot.HasGroggy && snapshot.Groggy != null)
                snapshot.Groggy.RestoreRewind(snapshot.GroggyGauge);
        }
        else
        {
            UnMachine.Boss.BossRandom.RestoreState(snapshot.RandomState);
            ResetAnimatorToIdle(); // 끊긴 패턴 자세로 굳지 않게 (BUG-037, v2 는 BossFlowDriver.RestoreRewind 에서)
            ChangeState(BossState.Idle);
        }

        GameLog.Info($"[Boss] 빨강 칩 되감기 완료 (저장 상태 {snapshot.State}, 위치 {snapshot.Position})", this);
        return true;
    }

    /// <summary>
    /// 저장 당시 있던 드론을 그 상태로 되돌린다. 기록 중 전부 부서져 풀에 들어간 드론은 풀에서 빼 다시 켜고 등록한다.
    /// 기록 중 풀에서 재사용돼 다른 소환이 된 경우도 저장 상태로 덮어쓴다. 지렁이 드론이 아니면 예전처럼 남은 것만 유지.
    /// </summary>
    private void RestoreRewindDrones(RewindSnapshot snapshot)
    {
        for (int i = 0; i < snapshot.Drones.Count; i++)
        {
            GameObject drone = snapshot.Drones[i];
            ConductorDrone.RewindState state = snapshot.DroneStates[i];
            if (drone == null || state == null)
                continue;

            ConductorDrone conductor = drone.GetComponentInChildren<ConductorDrone>(true);
            if (conductor == null)
                continue;

            if (!drone.activeSelf)
            {
                TakeDroneOutOfPool(drone);
                drone.SetActive(true);
            }

            RegisterDrone(drone);
            conductor.SetSpawnRoot(drone);
            conductor.RestoreRewind(state);
        }
    }

    /// <summary>풀 대기열에서 그 드론만 뺀다 (되감기로 되살릴 때 다음 소환이 같은 오브젝트를 꺼내지 않게).</summary>
    private void TakeDroneOutOfPool(GameObject drone)
    {
        int count = dronePool.Count;
        for (int i = 0; i < count; i++)
        {
            GameObject pooled = dronePool.Dequeue();
            if (pooled != drone)
                dronePool.Enqueue(pooled);
        }
    }

    /// <summary>
    /// 빨강 칩이 끝났을 때 (재생 완료·기록 중 취소·되감기 실패 모두). 기록된 패턴 순서 재생을 끝내고 평소 선택으로.
    /// 그 사이 새 빨강 칩이 시작됐으면 새 기록은 건드리지 않는다.
    /// </summary>
    public void EndRewind(RewindSnapshot snapshot)
    {
        if (snapshot == null || !snapshot.HasFlow || _flowDriver == null)
            return;

        _flowDriver.EndRewind(snapshot.Flow);
    }
}
