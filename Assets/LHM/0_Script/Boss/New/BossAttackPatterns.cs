using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 곡사포 탄종 열거형
/// </summary>
public enum HowitzerAmmoType
{
    Normal,     // 일반 곡사포 — 낙하 후 단순 폭발
    AirBurst,   // 공중 폭발 — 지면 도달 전 일정 높이에서 터져 파편 다방향 산탄
    BounceBlast // 바운스 폭발 — 지면 1회 충돌 후 여러 갈래로 튀어올라 다시 낙하하여 2차 폭발
}

/// <summary>
/// 드론 패턴 열거형
/// </summary>
public enum DronePattern
{
    LaserBomber,   // 맵 전체 레이저 폭격
    GroundTracker, // 지상 추적 폭격
    StealthSniper  // 은신 저격
}

/// <summary>
/// 보스 공격 패턴 구현 - 각 개별 공격 패턴 메서드 모음
/// </summary>
public class BossAttackPatterns : MonoBehaviour
{
    [Header("참조 컴포넌트")]
    [SerializeField] private BossController bossController;
    [SerializeField] private Transform player;
    [SerializeField] private Animator animator;
    [SerializeField] private Rigidbody2D rb2d;

    [Header("공격 패턴 설정")]
    [SerializeField] private float stompDamage = 3f;
    [SerializeField] private float stompRange = 2f;
    [SerializeField] private float stompAnticipationTime = 0.5f;
    [SerializeField] private float stompCastTime = 1f;

    [SerializeField] private float machinegunDamage = 1f;
    [SerializeField] private float machinegunBurstInterval = 0.2f;
    [SerializeField] private float machinegunRapidInterval = 0.05f;
    [SerializeField] private float machinegunRapidDuration = 0.5f;

    [SerializeField] private float howitzerDamage = 10f;
    [SerializeField] private float howitzerRiseHeight = 8f;      // 수직 상승 목표 높이
    [SerializeField] private float howitzerRiseSpeed = 12f;      // 상승 속도
    [SerializeField] private float howitzerFallSpeed = 20f;      // 낙하 속도
    [SerializeField] private float howitzerWarningRadius = 9f;   // 경고 마커 배치 반경 (원래 6f -> 9f로 증가)
    [SerializeField] private float howitzerWarningDuration = 1f;  // 경고 표시 지속 시간
    [SerializeField] private float howitzerExplosionRange = 3f;   // 착탄 폭발 범위
    [SerializeField] private float howitzerBurstInterval = 0.3f; // 포탄 발사 간격
    [SerializeField] private int howitzerShotCount = 6;          // 발사 포탄 수

    // AirBurst 전용
    [SerializeField] private float airBurstHeight = 4f;         // 폭발 발동 고도
    [SerializeField] private int airBurstPelletCount = 8;        // 파편 수
    [SerializeField] private float airBurstPelletSpeed = 10f;     // 파편 속도
    [SerializeField] private float airBurstPelletRange = 6f;     // 파편 유효 사거리
    [SerializeField] private float airBurstDamage = 5f;          // 파편 1개당 데미지

    // BounceBlast 전용
    [SerializeField] private int bounceCount = 4;                 // 바운스 파편 수
    [SerializeField] private float bounceMinAngle = 45f;          // 솟구침 최소 각도
    [SerializeField] private float bounceMaxAngle = 70f;          // 솟구침 최대 각도
    [SerializeField] private float bounceSpeed = 8f;              // 바운스 파편 초속
    [SerializeField] private float bounceBlastRange = 2.5f;      // 2차 폭발 범위
    [SerializeField] private float bounceBlastDamage = 7f;        // 2차 폭발 데미지

    // 탄종 가중치
    [SerializeField] private float[] howitzerAmmoWeights = { 0.5f, 0.25f, 0.25f };

    [SerializeField] private float cannonDamage = 10f;
    [SerializeField] private float cannonRange = 3f;
    [SerializeField] private float cannonCastTime = 1.5f;

    [SerializeField] private float chargeDamage = 5f;
    [SerializeField] private float chargeRange = 10f;
    [SerializeField] private float chargeCastTime = 0.8f;
    [SerializeField] private float chargeStunDuration = 1f;  // 벽 충돌 후 스턴 지속 시간
    [Tooltip("(v2 콤보 C1) 플레이어를 지나친 뒤 이 시간(초) 후 Brake 정지. spec: boss.md 8장 C1 0.3초")]
    [SerializeField] private float chargeBrakeDelay = 0.3f;
    [Tooltip("(v2 콤보 C1) Brake 감속 미끄러짐 시간(초). 〔임시값〕 기획서 값 없음 (Brake.anim = runboost 기반)")]
    [SerializeField] private float chargeBrakeSlideTime = 0.25f;
    [Tooltip("(v2 콤보 C1) Brake 순간 발밑 흙먼지 이펙트 (선택)")]
    [SerializeField] private GameObject chargeBrakeDustPrefab;

    // Boss.controller 의 Brake 상태 (전이 파라미터 없음 → Animator.Play 로 직접 재생)
    private static readonly int BrakeStateHash = Animator.StringToHash("Brake");

    [Header("돌진 예고·연출 (2026-11-30)")]
    [Tooltip("돌진 예고 동안 돌진 경로(판정 높이 × 벽까지)를 반투명 띠로 표시")]
    [SerializeField] private bool chargeWarningEnabled = true;
    [SerializeField] private Color chargeWarningColor = new Color(1f, 0.15f, 0.15f, 0.4f);
    [Tooltip("예고 띠 깜빡임 횟수(초당)")]
    [SerializeField] private float chargeWarningBlinkPerSecond = 4f;
    [Tooltip("돌진 피해 판정 = 보스 몸체 콜라이더 전체 (예고 띠와 같은 범위). 끄면 예전 chargeHitBox 위치×스케일 " +
             "(Chapter_1_Boss 는 보스 루트라 발밑 3×3 이었음)")]
    [SerializeField] private bool chargeHitUsesBody = true;
    [Tooltip("짓밟기 피해 판정 = 바라보는 쪽으로 몸 가운데 ~ 몸 앞면 + 전방 거리, 세로는 몸 전체. 끄면 예전 stompHitBox 위치×스케일 " +
             "(Chapter_1_Boss 는 보스 루트라 발밑 3×3 이었음)")]
    [SerializeField] private bool stompHitUsesBody = true;
    [Tooltip("짓밟기 전방 거리 (몸 앞면에서). spec: boss.md 6장 P3 '전방 3 Unit'")]
    [SerializeField] private float stompForwardRange = 3f;
    [Tooltip("돌진 최대 거리 (이 거리를 넘으면 정지, 예고 띠 길이 상한). 기존 값 15")]
    [SerializeField] private float chargeMaxDistance = 15f;
    [Tooltip("돌진 중 발밑 먼지 꼬리 색 (코드 생성 임시 파티클)")]
    [SerializeField] private Color chargeDustColor = new Color(0.55f, 0.5f, 0.42f, 0.85f);
    [Tooltip("벽 충돌 화면 흔들림 시간(초). 〔임시값〕")]
    [SerializeField] private float chargeWallShakeSeconds = 0.3f;
    [Tooltip("벽 충돌 화면 흔들림 세기. 〔임시값〕 P1 착지(0.6)보다 조금 약하게")]
    [SerializeField] private float chargeWallShakeMagnitude = 0.45f;

    [Header("돌진 코드 연출 (2026-11-30, 기존 빔·BOO 프리팹 대신)")]
    [Tooltip("켜면 chargeEffectPrefab·chargeSurroundEffectPrefab 대신 코드 연출: 점화 불똥 · 보스 실루엣 잔상 · 몸 높이 속도선 · 몸 앞 공기 파동. 끄면 예전 프리팹")]
    [SerializeField] private bool useCodeChargeFx = true;
    [Tooltip("잔상 남기는 간격(초)")]
    [SerializeField] private float chargeAfterimageInterval = 0.04f;
    [Tooltip("잔상이 사라지는 시간(초)")]
    [SerializeField] private float chargeAfterimageLifetime = 0.25f;
    [SerializeField] private Color chargeAfterimageColorStart = new Color(1f, 0.6f, 0.2f, 0.65f);
    [SerializeField] private Color chargeAfterimageColorEnd = new Color(1f, 0.15f, 0.1f, 0.35f);
    [SerializeField] private Color chargeSpeedLineColor = new Color(1f, 1f, 1f, 0.55f);
    [SerializeField] private Color chargeBowWaveColor = new Color(1f, 0.85f, 0.6f, 0.8f);
    [SerializeField] private Color chargeIgnitionColor = new Color(1f, 0.7f, 0.25f, 1f);
    [Tooltip("점화 순간 흔들림 세기. 〔임시값〕")]
    [SerializeField] private float chargeIgnitionShake = 0.15f;

    private UnMachine.Boss.ChargeFx _chargeFx;

    [Header("짓밟기 예고·연출 (2026-11-30)")]
    [Tooltip("예고 동안 짓밟기 판정 범위를 반투명 박스로 표시 (내려찍는 순간 사라짐)")]
    [SerializeField] private bool stompWarningEnabled = true;
    [SerializeField] private Color stompWarningColor = new Color(1f, 0.5f, 0.1f, 0.4f);
    [Tooltip("범위 박스 깜빡임 횟수(초당) — 시간이 갈수록 빨라짐")]
    [SerializeField] private float stompWarningBlinkPerSecond = 3f;
    [Tooltip("내려찍는 순간 히트스톱(초). spec: boss.md 6장 P3 0.05초")]
    [SerializeField] private float stompHitStopSeconds = 0.05f;
    [SerializeField] private Color stompDustColor = new Color(0.55f, 0.5f, 0.42f, 0.95f);
    [SerializeField] private Color stompDebrisColor = new Color(0.35f, 0.3f, 0.27f, 1f);
    [SerializeField] private Color stompFlashColor = new Color(1f, 0.9f, 0.6f, 0.9f);

    private SpriteRenderer _stompWarning;
    private bool _isStompWarningVisible;
    private float _stompWarningShownAt;
    private ParticleSystem _stompDust;
    private ParticleSystem _stompDebris;
    private SpriteRenderer _stompFlash;
    private float _stompFlashAge = -1f;
    private float _stompFlashBaseWidth;

    [Header("곡사 발사 연출 (2026-11-30)")]
    [Tooltip("포탄 1발 발사마다 화면 흔들림 시간(초). 〔임시값〕")]
    [SerializeField] private float howitzerFireShakeSeconds = 0.08f;
    [Tooltip("포탄 1발 발사마다 화면 흔들림 세기. 〔임시값〕 반동 느낌만")]
    [SerializeField] private float howitzerFireShakeMagnitude = 0.12f;
    [Tooltip("공중 폭발탄이 떨어질 자리의 경고 마커 색 (포탄 외형 청록과 맞춤). 일반·바운스 마커는 원래 색")]
    [SerializeField] private Color howitzerAirBurstMarkerColor = new Color(0.35f, 0.95f, 1f, 1f);

    // 돌진 예고 띠·먼지 (코드 생성, 1개씩 재사용)
    private SpriteRenderer _chargeWarning;
    private bool _isChargeWarningVisible;
    private Collider2D _bodyCollider;
    private Vector2 _lastChargeHitCenter;
    private Vector2 _lastChargeHitSize;
    private float _lastChargeHitTime = -1f;
    private Vector2 _lastStompHitCenter;
    private Vector2 _lastStompHitSize;
    private float _lastStompHitTime = -1f;
    private readonly RaycastHit2D[] _chargeRayHits = new RaycastHit2D[8];
    private ParticleSystem _chargeDustTrail;
    private ParticleSystem _chargeWallDust;

    [Header("드론 소환 설정")]
    [SerializeField] private float droneSpawnAnticipationTime = 0.4f;

    // 패턴 A (LaserBomber)
    [SerializeField] private int dronePatternA_Count = 10;
    [SerializeField] private float droneAimDuration = 0.5f;
    [SerializeField] private float droneLaserDuration = 0.8f;
    [SerializeField] private float droneLaserDamage = 5f;

    // 패턴 B (GroundTracker)
    [SerializeField] private int dronePatternB_Count = 1;
    [SerializeField] private float droneTrackDuration = 3f;   // 추적 후 좌표 저장까지 시간
    [SerializeField] private float droneStrikeDuration = 1f;   // 경고→폭격 딜레이
    [SerializeField] private float droneStrikeDamage = 15f;

    // 패턴 C (StealthSniper)
    [SerializeField] private int dronePatternC_Count = 5;
    [SerializeField] private float droneActiveDuration = 3f;
    [SerializeField] private float droneInactiveDuration = 1f;
    [SerializeField] private float droneSnipeInterval = 0.5f;
    [SerializeField] private float droneSnipeDamage = 3f;
    [SerializeField] private int dronePatternC_MaxCycles = 5;

    // 패턴 가중치
    [SerializeField] private float[] dronePatternWeights = { 0.33f, 0.34f, 0.33f };

    [Header("판정 박스 설정")]
    [SerializeField] private Transform stompHitBox;
    [SerializeField] private Transform chargeHitBox;
    [SerializeField] private LayerMask playerLayer;

    [Header("발사 위치 설정")]
    [Tooltip("기관총 총알 발사 위치 목록 (비어있으면 폴백 사용)")]
    [SerializeField] private Transform[] bulletFirePoints;
    [Tooltip("곡사포/대포 포탄 발사 위치 목록 (비어있으면 폴백 사용)")]
    [SerializeField] private Transform[] cannonballFirePoints;
    [Tooltip("기관총, 곡사포, 대포 발사 시 포구 위치에 생성할 발사/폭발 이펙트")]
    [SerializeField] private GameObject launchExplosionEffect;

    [Header("곡사포 파편 프리팹")]
    [SerializeField] private GameObject airBurstPelletPrefab;   // AirBurst 파편 프리팹
    [SerializeField] private GameObject bouncePelletPrefab;     // BounceBlast 파편 프리팹

    [Header("돌진/짓밟기 이펙트 설정")]
    [Tooltip("돌진 시 생성할 이펙트 프리팹 (부스터 화염 등)")]
    [SerializeField] private GameObject chargeEffectPrefab;
    [Tooltip("돌진 시 보스 주변을 감싸는 추가 이펙트 프리팹 (배리어, 바람막 등)")]
    [SerializeField] private GameObject chargeSurroundEffectPrefab;
    [Tooltip("돌진 이펙트 생성 및 부착 위치 (Transform)")]
    [SerializeField] private Transform chargeEffectSpawnPoint;
    [Tooltip("돌진 주변 이펙트의 생성 위치 및 각도를 조절할 빈 오브젝트 위치 (Transform)")]
    [SerializeField] private Transform chargeSurroundEffectSpawnPoint;
    [Tooltip("짓밟기(Stomp) 충격 시 생성할 폭발/충격 이펙트")]
    [SerializeField] private GameObject stompEffectPrefab;

    [Header("공격 패턴 연속 제어 설정")]
    [Tooltip("동일 패턴을 연속해서 사용할 수 있는 최대 횟수 (지정 횟수 이상 도달 시 랜덤 대체 패턴 실행)")]
    [SerializeField] private int maxConsecutiveSamePattern = 2;

    /// <summary>돌진이 벽에 부딪혀 스턴에 들어갈 때 (v2 그로기 게이지용, T61).</summary>
    public event System.Action ChargeHitWall;

    /// <summary>(v2 P1 착지 연출 기본값, T51) 짓밟기 충격 이펙트 프리팹. 없으면 null.</summary>
    public GameObject StompEffectPrefab => stompEffectPrefab;

    // Animator 에 실제로 있는 파라미터 (처음 쓸 때 1회 수집). 없는 이름을 부르면 매번 경고가 나서 걸러낸다 (2026-11-30)
    private HashSet<int> _animatorParameterHashes;

    private bool HasAnimatorParameter(int hash)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;

        if (_animatorParameterHashes == null)
        {
            _animatorParameterHashes = new HashSet<int>();
            foreach (AnimatorControllerParameter parameter in animator.parameters)
                _animatorParameterHashes.Add(parameter.nameHash);
        }

        return _animatorParameterHashes.Contains(hash);
    }

    /// <summary>Animator 에 그 Trigger 가 있을 때만 켠다 (레거시가 대소문자 둘 다 부르는 곳의 경고 방지).</summary>
    private void SetTriggerIfExists(string name)
    {
        int hash = Animator.StringToHash(name);
        if (HasAnimatorParameter(hash))
            animator.SetTrigger(hash);
    }

    /// <summary>Animator 에 그 Trigger 가 있을 때만 리셋한다.</summary>
    private void ResetTriggerIfExists(string name)
    {
        int hash = Animator.StringToHash(name);
        if (HasAnimatorParameter(hash))
            animator.ResetTrigger(hash);
    }

    /// <summary>(v2 콤보 C1, T57) 마지막 돌진이 플레이어를 맞혔는지.</summary>
    public bool LastChargeHitPlayer { get; private set; }

    /// <summary>(v2 콤보 C1, T57) 마지막 돌진이 플레이어를 지나치기 전에 벽에 닿았는지.</summary>
    public bool LastChargeHitWallBeforePass { get; private set; }

    // (v2 콤보 옵션, T57) ExecutePattern 이 설정하고 각 패턴이 시작할 때 지역 변수로 복사한다.
    private bool _chargeBrakeAfterPass;
    private bool _howitzerDetachFall;

    // 진행 중인 곡사의 포탄·경고 마커 (패턴이 끊길 때 회수). C4 로 분리된 낙하는 여기서 빼서 계속 진행시킨다
    private readonly List<GameObject> _howitzerShells = new List<GameObject>();
    private readonly List<GameObject> _howitzerMarkers = new List<GameObject>();

    // 곡사 착탄 위치 (방 범위·플레이어 발밑)
    private const float HowitzerFloorRayDistance = 40f;
    private float _roomMinX = float.NegativeInfinity;
    private float _roomMaxX = float.PositiveInfinity;
    private PlayerState _playerState;
    private Collider2D _playerCollider;
    private readonly RaycastHit2D[] _floorRayHits = new RaycastHit2D[1];

    private AttackPattern lastExecutedPattern = AttackPattern.Wait3Sec; // 보조용 값으로 초기화
    private int consecutivePatternCount = 0;


    [Header("사운드 설정")]
    [Tooltip("발사 음향을 출력할 AudioSource (지정 안하면 자생 자동 검색)")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("기관총 발사 사운드")]
    [SerializeField] private AudioClip machinegunFireSound;
    [Tooltip("곡사포 / 대포 발사 사운드")]
    [SerializeField] private AudioClip howitzerFireSound;
    [Tooltip("돌진 부스터 사운드")]
    [SerializeField] private AudioClip chargeSound;
    [Tooltip("짓밟기 충격 사운드")]
    [SerializeField] private AudioClip stompSound;






    // ── Animation Event 콜백 플래그 (중복 호출 방지) ──
    private bool _stompImpactCalled = false;
    private bool _howitzerLaunchPending = false;

    // ── 돌진 벽 충돌 감지 플래그 (OnTriggerEnter2D → Charge 코루틴 통신용) ──
    private bool _chargeHitWall = false;

    // 돌진 루프 소리 재생 중 (강제 중단 때 끄기용)
    private bool _isChargeSoundPlaying = false;

    // ── Howitzer 포격 자세 유지 플래그 (TriggerStopHowitzer() 호출 시 해제) ──
    private bool _howitzerStopped = false;

    private void Awake()
    {
        if (bossController == null)
            bossController = GetComponent<BossController>();
        
        if (animator == null)
            animator = GetComponent<Animator>();
        
        if (rb2d == null)
            rb2d = GetComponent<Rigidbody2D>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if(playerLayer == 0)
            playerLayer = LayerMask.GetMask("player");
    }


    /// <summary>
    /// 페이즈 전환 등 외부 강제 중단 시 호출 —
    /// BossController.StopAllCoroutines()는 BossController에서 시작된 코루틴만 멈추고
    /// BossAttackPatterns 에서 시작된 Charge/Howitzer/DroneSpawn 등은 그대로 살아있으므로
    /// 이 메서드를 반드시 별도로 호출해야 함.
    /// </summary>
    public void ForceStopAllPatterns()
    {
        StopAllCoroutines();

        // 내부 플래그 전부 초기화 (다음 패턴 시작 시 오염 방지)
        _chargeHitWall       = false;
        _stompImpactCalled   = false;
        _howitzerLaunchPending = false;
        _howitzerStopped     = false;
        _chargeBrakeAfterPass = false;
        _howitzerDetachFall  = false;

        // 고착 방지: 모든 애니메이터 트리거 리셋
        if (animator != null)
        {
            animator.ResetTrigger("StompAnticipation");
            animator.ResetTrigger("MachinegunAnticipation");
            animator.ResetTrigger("HowitzerAnticipation");
            animator.ResetTrigger("CannonAnticipation");
            animator.ResetTrigger("ChargeAnticipation");
            animator.ResetTrigger("DroneSpawnAnticipation");
            ResetTriggerIfExists("stopHowitzer"); // Boss.controller 엔 대문자 StopHowitzer 만 있음
            animator.ResetTrigger("StopHowitzer");
            ResetTriggerIfExists("AttackStart");
            ResetTriggerIfExists("ChargeStun"); // 그로기 뒤에 스턴 애니가 덮지 않게
        }

        // 물리 속도 강제 정지 (Charge 도중 중단 시 관성 남음 방지)
        if (rb2d != null)
            rb2d.linearVelocity = Vector2.zero;

        // 돌진·짓밟기 예고와 연출 정리 (2026-11-30)
        HideStompWarning();
        HideChargeWarning();
        StopChargeDust();
        _chargeFx?.End();
        StopChargeSound();
        ReleaseInterruptedHowitzer();

        // Facing 잠금 해제 (Charge 도중 중단 시 _facingLocked 고착 방지)
        if (bossController != null)
            bossController.UnlockFacing();
    }

    /// <summary>
    /// 끊긴 곡사의 포탄·경고 마커를 회수한다 (그로기 등). 코루틴이 멈추면 마커를 치울 곳이 없어 화면에 남는다.
    /// 이미 터져 반환된 포탄은 풀 반환 쪽에서 걸러진다.
    /// </summary>
    private void ReleaseInterruptedHowitzer()
    {
        if (bossController != null)
        {
            for (int i = 0; i < _howitzerShells.Count; i++)
                bossController.ReturnCannonballToPool(_howitzerShells[i]);

            for (int i = 0; i < _howitzerMarkers.Count; i++)
                bossController.ReturnWarningMarkerToPool(_howitzerMarkers[i]);
        }

        ClearHowitzerTracking();
    }

    private void ClearHowitzerTracking()
    {
        _howitzerShells.Clear();
        _howitzerMarkers.Clear();
    }

    /// <summary>
    /// 돌진 루프 소리를 끈다 (정상 종료·강제 중단 공용, 중복 호출 안전).
    /// 부스터와 AudioSource·클립이 같을 수 있어 클립 비교가 아니라 플래그로 판단한다 (부스터 소리를 끄지 않게).
    /// </summary>
    private void StopChargeSound()
    {
        if (!_isChargeSoundPlaying)
            return;

        _isChargeSoundPlaying = false;
        if (audioSource == null)
            return;

        audioSource.Stop();
        audioSource.loop = false;
        audioSource.clip = null;
    }


    /// <summary>
    /// 발사 위치 배열에서 랜덤으로 하나 선택.
    /// 배열이 비어있거나 null이면 fallback 반환
    /// </summary>
    private Vector3 GetRandomFirePoint(Transform[] points, Vector3 fallback)
    {
        if (points == null || points.Length == 0)
            return fallback;

        // null 아닌 항목만 추려서 랜덤 선택
        var valid = System.Array.FindAll(points, p => p != null);
        if (valid.Length == 0)
            return fallback;

        return valid[UnMachine.Boss.BossRandom.Pattern.RangeLikeUnity(0, valid.Length)].position;
    }

    /// <summary>
    /// 가중치 기반 랜덤 탄종 결정
    /// </summary>
    private HowitzerAmmoType SelectRandomAmmoType()
    {
        if (howitzerAmmoWeights == null || howitzerAmmoWeights.Length == 0)
            return HowitzerAmmoType.Normal;

        float totalWeight = 0f;
        foreach (float weight in howitzerAmmoWeights)
        {
            totalWeight += weight;
        }

        float randomValue = UnMachine.Boss.BossRandom.Pattern.RangeLikeUnity(0f, totalWeight);
        float cumulativeWeight = 0f;

        for (int i = 0; i < howitzerAmmoWeights.Length; i++)
        {
            cumulativeWeight += howitzerAmmoWeights[i];
            if (randomValue <= cumulativeWeight)
            {
                return (HowitzerAmmoType)i;
            }
        }

        return HowitzerAmmoType.Normal;
    }

    /// <summary>
    /// 가중치 기반 랜덤 드론 패턴 결정
    /// </summary>
    private DronePattern SelectRandomDronePattern()
    {
        if (dronePatternWeights == null || dronePatternWeights.Length == 0)
            return DronePattern.LaserBomber;

        float totalWeight = 0f;
        foreach (float weight in dronePatternWeights)
        {
            totalWeight += weight;
        }

        float randomValue = UnMachine.Boss.BossRandom.Pattern.RangeLikeUnity(0f, totalWeight);
        float cumulativeWeight = 0f;

        for (int i = 0; i < dronePatternWeights.Length; i++)
        {
            cumulativeWeight += dronePatternWeights[i];
            if (randomValue <= cumulativeWeight)
            {
                return (DronePattern)i;
            }
        }

        return DronePattern.LaserBomber;
    }

    /// <summary>
    /// 공격 패턴 실행
    /// </summary>
    /// <param name="useRepeatGuard">false 면 동일 패턴 연속 대체를 건너뛴다 (v2 선택기가 반복 방지를 맡을 때, T38).</param>
    /// <param name="chargeBrakeAfterPass">(v2 C1) 돌진이 플레이어를 지나친 뒤 chargeBrakeDelay 후 정지 (T57).</param>
    /// <param name="howitzerDetachFall">(v2 C4) 곡사 발사가 끝나면 패턴 종료, 경고·낙하는 BossController 에서 계속 (T57).</param>
    public IEnumerator ExecutePattern(
        AttackPattern pattern,
        BossController controller,
        bool useRepeatGuard = true,
        bool chargeBrakeAfterPass = false,
        bool howitzerDetachFall = false)
    {
        bossController = controller;
        _chargeBrakeAfterPass = chargeBrakeAfterPass;
        _howitzerDetachFall = howitzerDetachFall;

        // 보조 대기 패턴(Wait3Sec)이 아닐 때만 동일 패턴 연속 실행 검사 실행
        if (useRepeatGuard && pattern != AttackPattern.Wait3Sec && bossController != null)
        {
            if (pattern == lastExecutedPattern)
            {
                consecutivePatternCount++;
                if (consecutivePatternCount >= maxConsecutiveSamePattern)
                {
                    AttackPattern replacementPattern = GetRandomPatternForPhase(bossController.GetCurrentPhase(), pattern);
                    Debug.Log($"[Boss] 패턴 '{pattern}'이 {consecutivePatternCount}회 연속 도달하여 랜덤 대체 패턴 '{replacementPattern}'(으)로 전환 실행합니다.");
                    pattern = replacementPattern;
                    
                    lastExecutedPattern = pattern;
                    consecutivePatternCount = 1;
                }
            }
            else
            {
                lastExecutedPattern = pattern;
                consecutivePatternCount = 1;
            }
        }

        Debug.Log($"[Boss] 패턴 실행 시작: {pattern}");

        // ── 공통 Animator 파라미터 설정 및 고착 트리거 리셋 ──
        if (animator != null)
        {
            // 이전 패턴들의 잔여 트리거가 오작동을 유발하지 않도록 일괄 리셋
            animator.ResetTrigger("StompAnticipation");
            animator.ResetTrigger("MachinegunAnticipation");
            animator.ResetTrigger("HowitzerAnticipation");
            animator.ResetTrigger("CannonAnticipation");
            animator.ResetTrigger("ChargeAnticipation");
            animator.ResetTrigger("DroneSpawnAnticipation");
            ResetTriggerIfExists("stopHowitzer"); // Boss.controller 엔 대문자 StopHowitzer 만 있음
            animator.ResetTrigger("StopHowitzer");

            animator.SetInteger("AttackType", (int)pattern);
            SetTriggerIfExists("AttackStart"); // Boss.controller 에 없으면 건너뜀 (경고 방지)
        }

        switch (pattern)
        {
            case AttackPattern.Stomp:
                yield return StartCoroutine(Stomp());
                break;
            case AttackPattern.MachinegunBurst:
                yield return StartCoroutine(MachinegunBurst());
                break;
            case AttackPattern.MachinegunRapid:
                yield return StartCoroutine(MachinegunRapid());
                break;
            case AttackPattern.Howitzer:
                yield return StartCoroutine(Howitzer());
                break;
            case AttackPattern.Cannon:
                yield return StartCoroutine(Cannon());
                break;
            case AttackPattern.Charge:
                yield return StartCoroutine(Charge());
                break;
            case AttackPattern.DroneSpawn:
                yield return StartCoroutine(DroneSpawn());
                break;
        }

        Debug.Log($"[Boss] 패턴 실행 완료: {pattern}");
    }

    /// <summary>
    /// 현재 보스 페이즈에 따라 연속 패턴을 방지할 랜덤 대체 공격 패턴을 반환합니다.
    /// </summary>
    private AttackPattern GetRandomPatternForPhase(int phase, AttackPattern excludePattern)
    {
        List<AttackPattern> available = new List<AttackPattern>();

        // 1페이즈 기본 패턴 후보군
        available.Add(AttackPattern.Stomp);
        available.Add(AttackPattern.MachinegunBurst);
        available.Add(AttackPattern.MachinegunRapid);
        available.Add(AttackPattern.Howitzer);
        available.Add(AttackPattern.Charge);

        // 2페이즈 전용 패턴 후보군 추가
        if (phase >= 2)
        {
            available.Add(AttackPattern.Cannon);
            available.Add(AttackPattern.DroneSpawn);
        }

        // 연속 사용된 패턴은 랜덤 후보군에서 차단
        available.Remove(excludePattern);

        // 만약을 대비한 예외 안전장치
        if (available.Count == 0)
        {
            return AttackPattern.Stomp;
        }

        int randomIndex = UnMachine.Boss.BossRandom.Pattern.RangeLikeUnity(0, available.Count);
        return available[randomIndex];
    }

    /// <summary>
    /// 1. 밟기 (Stomp)
    /// </summary>
    private IEnumerator Stomp()
    {
        Debug.Log("[Boss] 밟기 패턴 시작");
        _stompImpactCalled = false;

        // 전조 애니메이션 재생
        if (animator != null)
        {
            animator.SetTrigger("StompAnticipation");
        }

        // 짓밟기 범위 예고 (v2 예고 상태부터 이미 켜져 있을 수 있음 — C1 처럼 예고 없이 들어오면 여기서 켬)
        ShowStompWarning();

        // 클립 길이 자동 조회 (폴백: 인스펙터 stompAnticipationTime)
        float anticipationDur = GetClipLength(animator, "Boss_Stomp_Anticipation");
        if (anticipationDur <= 0f) anticipationDur = stompAnticipationTime;
        yield return UnMachine.Boss.BossTime.Wait(anticipationDur);

        // 수직 내리찍기 공격
        if (animator != null)
        {
            animator.SetTrigger("StompAttack");
        }

        // 클립 길이 자동 조회 (폴백: 인스펙터 잔여 시간)
        float attackDur = GetClipLength(animator, "Boss_Stomp_Attack");
        if (attackDur <= 0f) attackDur = Mathf.Max(0f, stompCastTime - stompAnticipationTime);
        yield return UnMachine.Boss.BossTime.Wait(attackDur);

        // 폴백: Animation Event(OnStompImpact)가 발동하지 않은 경우 직접 호출
        if (!_stompImpactCalled)
            OnStompImpact();
    }

    /// <summary>
    /// 2. 기관총 3연발 (MachinegunBurst)
    /// </summary>
    private IEnumerator MachinegunBurst()
    {
        Debug.Log("[Boss] 기관총 3연발 패턴 시작");
        // 장전 전조 애니메이션
        if (animator != null)
        {
            animator.SetTrigger("MachinegunAnticipation");
        }

        // 0.2초 간격으로 3발 발사
        for (int i = 0; i < 3; i++)
        {
            yield return UnMachine.Boss.BossTime.Wait(machinegunBurstInterval);
            FireBullet();
        }

        yield return UnMachine.Boss.BossTime.Wait(0.1f); // 여유 시간
    }

    /// <summary>
    /// 3. 기관총 연사 (MachinegunRapid)
    /// </summary>
    private IEnumerator MachinegunRapid()
    {
        Debug.Log("[Boss] 기관총 연사 패턴 시작");
        // 장전 전조 애니메이션
        if (animator != null)
        {
            animator.SetTrigger("MachinegunAnticipation");
        }

        // 0.05초 간격으로 0.5초 동안 연사
        float elapsedTime = 0f;
        while (elapsedTime < machinegunRapidDuration)
        {
            FireBullet();
            yield return UnMachine.Boss.BossTime.Wait(machinegunRapidInterval);
            elapsedTime += machinegunRapidInterval;
        }

        yield return UnMachine.Boss.BossTime.Wait(0.1f); // 여유 시간
    }

    /// <summary>
    /// 방향이 잠긴 공격 중 플레이어가 등 뒤로 넘어갔으면 조준을 앞쪽으로 뒤집는다 (높이는 유지, BUG-038).
    /// 발사구가 아니라 몸 중심 기준으로 판단한다 (몸에 붙은 플레이어는 발사구보다 뒤에 있어도 앞으로 본다).
    /// </summary>
    private Vector3 KeepInFront(Vector3 direction)
    {
        if (bossController == null || !bossController.IsFacingLocked)
            return direction;

        float facing = GetFacingX();
        bool isBehind = (player.position.x - transform.position.x) * facing < 0f;
        if (isBehind)
            direction.x = Mathf.Abs(direction.x) * facing;

        return direction;
    }

    /// <summary>
    /// 총알 발사
    /// </summary>
    private void FireBullet()
    {
        if (bossController == null || player == null)
            return;

        // 배열에서 랜덤 발사 위치 선택
        Vector3 firePosition = GetRandomFirePoint(
            bulletFirePoints,
            transform.position + Vector3.right * 1.5f
        );

        // 총알 오브젝트 풀에서 가져오기
        GameObject bullet = bossController.GetBulletFromPool();
        if (bullet == null)
            return;
        bullet.transform.position = firePosition;

        // 발사 폭발 이펙트 생성
        if (launchExplosionEffect != null)
        {
            GameObject fx = Instantiate(launchExplosionEffect, firePosition, Quaternion.identity);
            fx.SetActive(true);
            Destroy(fx, 1f);
        }

        // 발사 사운드 재생
        if (audioSource != null && machinegunFireSound != null)
        {
            audioSource.PlayOneShot(machinegunFireSound);
        }


        // 플레이어 방향 계산 (등 뒤면 앞쪽으로)
        Vector3 direction = KeepInFront((player.position - firePosition).normalized);

        // 총알 스크립트 설정
        BossProjectile projectile = bullet.GetComponent<BossProjectile>();
        if (projectile != null)
        {
            // Initialize()에서 direction.x 기준으로 스케일이 올바르게 설정됨.
            // SetFacingToPlayer()는 player.position 기준으로 덮어쓰므로,
            // 플레이어가 천장·벽에 있을 때 direction과 부호가 달라져 역방향 버그가 발생함 → 제거.
            projectile.Initialize(direction, machinegunDamage, bossController);
        }
    }




    /// <summary>
    /// 4. 곡사포 (Howitzer) [1페이즈] - 5단계 사양
    /// Step 1: 발사 전조 및 발사 (0.3초 간격 3연발)
    /// Step 2: 포탄 수직 상승
    /// Step 3: 경고 마커 표시
    /// Step 4: 포탄 낙하 (순서대로 돌진)
    /// Step 5: 착탄 및 폭발
    /// </summary>
    private IEnumerator Howitzer()
    {
        Debug.Log("[Boss] 곡사포 패턴 시작");
        bool detachFall = _howitzerDetachFall; // v2 C4 (T57), 시작 시점 값으로 고정
        ClearHowitzerTracking();
        if (player == null)
        {
            Debug.LogError("[Boss] Howitzer: player 참조가 누락되었습니다. 패턴을 시작할 수 없습니다.");
            yield break;
        }
        
        // 등뒤 곡사포 장전 전조 애니메이션
        if (animator != null)
        {
            animator.SetTrigger("HowitzerAnticipation");
        }

        // Step 1: 발사 전조 및 발사 (0.3초 간격 3연발)
        List<GameObject> cannonballs = new List<GameObject>();
        List<HowitzerAmmoType> ammoTypes = new List<HowitzerAmmoType>();

        for (int i = 0; i < howitzerShotCount; i++)
        {
            yield return UnMachine.Boss.BossTime.Wait(howitzerBurstInterval);

            // 발사 위치: 각 포탄마다 cannonballFirePoints 배열에서 랜덤 선택
            Vector3 firePosition = GetRandomFirePoint(
                cannonballFirePoints,
                transform.position - Vector3.right * 1f
            );

            // 탄종 결정 (각 포탄마다 독립적으로 결정)
            HowitzerAmmoType ammoType = SelectRandomAmmoType();
            ammoTypes.Add(ammoType);

            GameObject cannonball = bossController.GetCannonballFromPool();
            if (cannonball != null)
            {
                cannonball.transform.position = firePosition;
                cannonballs.Add(cannonball);
                _howitzerShells.Add(cannonball);

                // 발사 폭발 이펙트 생성
                if (launchExplosionEffect != null)
                {
                    GameObject fx = Instantiate(launchExplosionEffect, firePosition, Quaternion.identity);
                    fx.SetActive(true);
                    Destroy(fx, 1f);
                }

                // 발사 사운드 재생
                if (audioSource != null && howitzerFireSound != null)
                {
                    audioSource.PlayOneShot(howitzerFireSound);
                }

                // 발사 반동 흔들림 (2026-11-30)
                UnMachine.Boss.BossFx.Shake(howitzerFireShakeSeconds, howitzerFireShakeMagnitude);

                // HowitzerCannonball 컴포넌트 확인
                HowitzerCannonball howitzerCannonball = cannonball.GetComponent<HowitzerCannonball>();
                if (howitzerCannonball != null)
                {
                    // BossController 참조 설정
                    howitzerCannonball.SetBossController(bossController);

                    // 탄종 정보 설정
                    howitzerCannonball.SetAmmoType(ammoType);

                    // AirBurst/BounceBlast 관련 파라미터 설정
                    if (ammoType == HowitzerAmmoType.AirBurst)
                    {
                        howitzerCannonball.SetAirBurstParameters(
                            airBurstHeight,
                            airBurstPelletCount,
                            airBurstPelletSpeed,
                            airBurstPelletRange,
                            airBurstDamage,
                            airBurstPelletPrefab
                        );
                    }
                    else if (ammoType == HowitzerAmmoType.BounceBlast)
                    {
                        howitzerCannonball.SetBounceBlastParameters(
                            bounceCount,
                            bounceMinAngle,
                            bounceMaxAngle,
                            bounceSpeed,
                            bounceBlastRange,
                            bounceBlastDamage,
                            bouncePelletPrefab
                        );
                    }

                    // 수직 상승 시작
                    Vector3 targetHeight = transform.position + Vector3.up * howitzerRiseHeight;
                    howitzerCannonball.StartRising(targetHeight, howitzerRiseSpeed);

                    // 발사 시 1회 플레이어 방향으로 좌우 전환 (이후 고정)
                    howitzerCannonball.SetFacingToPlayer(player);
                }
                else
                {
                    // HowitzerCannonball 컴포넌트가 없으면 기본 동작
                    BossProjectile projectile = cannonball.GetComponent<BossProjectile>();
                    if (projectile != null)
                    {
                        Vector3 direction = player != null ? (player.position - firePosition).normalized : Vector3.down;
                        projectile.InitializeCannonball(direction, howitzerDamage, howitzerExplosionRange, bossController);
                    }
                }
            }
        }

        // Step 2: 포탄 수직 상승 중인 상태에서 바로 다음 단계 진행

        if (detachFall && bossController != null)
        {
            // v2 C4 (T57): 발사 끝 = 패턴 끝 → 바로 다음 단계(돌진). 자세는 지금 풀고, 경고·낙하는 BossController 가 이어서 진행
            // (이 컴포넌트의 ForceStopAllPatterns 로 끊기지 않게. 전환·사망 시 ClearAllActiveProjectiles 가 멈춘다)
            if (animator != null)
            {
                SetTriggerIfExists("stopHowitzer");
                animator.SetTrigger("StopHowitzer");
            }

            ClearHowitzerTracking(); // 낙하를 넘긴다 → 이후 ForceStopAllPatterns 가 회수하지 않게
            bossController.StartDetachedHowitzerFall(HowitzerFallSequence(cannonballs, false));
            Debug.Log("[Boss] Howitzer 발사 완료 → 낙하 분리 (C4)");
            yield break;
        }

        yield return HowitzerFallSequence(cannonballs, true);
    }

    /// <summary>
    /// 곡사포 Step 3~5: 경고 마커 → 순서대로 낙하 → 마커 회수 → (선택) 포격 자세 종료 트리거.
    /// T57 에서 Howitzer() 에서 분리 (C4 는 BossController 위에서 따로 실행).
    /// </summary>
    private IEnumerator HowitzerFallSequence(List<GameObject> cannonballs, bool setStopTrigger)
    {
        // Step 3: 경고 마커 표시
        List<GameObject> warningMarkers = new List<GameObject>();
        List<Vector3> targetPositions = new List<Vector3>();
        
        for (int i = 0; i < howitzerShotCount; i++)
        {
            // 플레이어 근처 발판 찾기
            GameObject[] platforms = GameObject.FindGameObjectsWithTag("Platform");
            GameObject nearestPlatform = null;
            float nearestDistance = float.MaxValue;

            if (player != null)
            {
                foreach (var platform in platforms)
                {
                    float distance = Vector3.Distance(platform.transform.position, player.position);
                    if (distance < nearestDistance && distance < (howitzerWarningRadius + 3f))
                    {
                        nearestDistance = distance;
                        nearestPlatform = platform;
                    }
                }
            }

            // 플레이어 또는 발판 위치 기준 (Null 방어)
            Vector3 basePos = transform.position;
            if (nearestPlatform != null)
            {
                basePos = nearestPlatform.transform.position;
            }
            else if (player != null)
            {
                basePos = player.position;
            }

            // X축 랜덤 좌표 선정 (+3 범위 증가 적용)
            // 방 범위를 알면 그 안에서만 고른다 (벽 밖 착탄 방지). 난수는 1회만 써서 빨강 칩 재생 순서 유지
            float spread = howitzerWarningRadius + 3f;
            float centerX = Mathf.Clamp(basePos.x, _roomMinX, _roomMaxX);
            float targetX = UnMachine.Boss.BossRandom.Pattern.RangeLikeUnity(
                Mathf.Max(centerX - spread, _roomMinX), Mathf.Min(centerX + spread, _roomMaxX));

            // Y 좌표는 발판이 아닌 플레이어 높이 기준 (점프·낙하 중이면 발밑 바닥에 섰을 때의 높이)
            float targetY = player != null ? GetHowitzerTargetY() : basePos.y;
            Vector3 targetPos = new Vector3(targetX, targetY, 0f);
            targetPositions.Add(targetPos);
            
            // 경고 마커 활성화
            GameObject marker = bossController.GetWarningMarkerFromPool();
            if (marker != null)
            {
                marker.transform.position = targetPos;
                warningMarkers.Add(marker);
                if (setStopTrigger) // 분리된 낙하(C4)는 추적하지 않음
                    _howitzerMarkers.Add(marker);

                // 공중 폭발탄 자리 마커는 청록 (포탄 외형과 같은 색, 2026-11-30). 마커 i = 포탄 i 의 낙하 지점
                if (i < cannonballs.Count && cannonballs[i] != null
                    && cannonballs[i].TryGetComponent(out HowitzerCannonball shell)
                    && shell.AmmoType == HowitzerAmmoType.AirBurst)
                {
                    bossController.TintWarningMarker(marker, howitzerAirBurstMarkerColor);
                }
            }
        }

        // 경고 표시 지속 시간 대기
        yield return UnMachine.Boss.BossTime.Wait(howitzerWarningDuration);

        // Step 4: 포탄 낙하 (순서대로 돌진)
        Debug.Log($"[Boss] Howitzer 포탄 낙하 시작 (포탄 수: {cannonballs.Count})");
        for (int i = 0; i < cannonballs.Count && i < targetPositions.Count; i++)
        {
            GameObject cannonball = cannonballs[i];
            Vector3 targetPos = targetPositions[i];
            
            HowitzerCannonball howitzerCannonball = cannonball.GetComponent<HowitzerCannonball>();
            if (howitzerCannonball != null)
            {
                // 낙하 시작
                howitzerCannonball.StartFalling(targetPos, howitzerFallSpeed, howitzerDamage, howitzerExplosionRange);
            }
            
            // 이전 포탄 착탄 대기
            yield return UnMachine.Boss.BossTime.Wait(0.5f);
        }

        // Step 5: 경고 마커 비활성화
        foreach (var marker in warningMarkers)
        {
            if (marker != null)
            {
                bossController.ReturnWarningMarkerToPool(marker);
            }
        }

        // 모든 포탄 착탄 대기
        yield return UnMachine.Boss.BossTime.Wait(1f);
        if (setStopTrigger)
            ClearHowitzerTracking(); // 다 떨어짐
        Debug.Log("[Boss] Howitzer 모든 포탄 낙하 완료, stopHowitzer 트리거 작동");

        // 포격 자세 종료 애니메이션 트리거 (대소문자 둘 다 대비)
        // 코루틴 내에서 포탄 투하가 다 끝나면 자동으로 트리거를 호출하여 
        // 애니메이터가 루프 자세를 풀고 Idle로 돌아가게 합니다.
        if (setStopTrigger && animator != null)
        {
            SetTriggerIfExists("stopHowitzer");
            animator.SetTrigger("StopHowitzer");
        }
    }

    /// <summary>(v2) 곡사 착탄 x 를 제한할 방 범위. 지정하지 않으면 제한 없음 (예전과 같음).</summary>
    public void SetRoomRange(float minX, float maxX)
    {
        if (minX >= maxX)
            return;

        _roomMinX = minX;
        _roomMaxX = maxX;
    }

    /// <summary>
    /// 곡사 착탄 높이 = 플레이어 높이. 공중(점프·낙하)이면 발밑 바닥에 섰을 때의 높이 → 공중에 착탄하지 않게.
    /// 천장·벽에 붙어 있으면 그 높이 그대로 (거기 있는 플레이어를 노리는 기존 동작).
    /// </summary>
    private float GetHowitzerTargetY()
    {
        if (_playerState == null)
        {
            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState — 이동 상태 읽기 (원본 수정 없음)
            _playerState = player.GetComponentInParent<PlayerState>();
            _playerCollider = player.GetComponentInParent<Collider2D>();
        }

        float playerY = player.position.y;
        if (_playerState == null || _playerState.isGrounded || _playerState.isOnCeiling || _playerState.isWallSliding)
            return playerY;

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(LayerMask.GetMask("ground", "groundOnly")); // PlayerMove 의 걷는 바닥과 같은 레이어
        int count = Physics2D.Raycast(player.position, Vector2.down, filter, _floorRayHits, HowitzerFloorRayDistance);
        if (count == 0)
            return playerY;

        float footOffset = _playerCollider != null ? playerY - _playerCollider.bounds.min.y : 0f;
        return Mathf.Min(playerY, _floorRayHits[0].point.y + footOffset);
    }

    /// <summary>
    /// 5. 대포 (Cannon) [2페이즈 전용]
    /// </summary>
    private IEnumerator Cannon()
    {
        Debug.Log("[Boss] 대포 패턴 시작");
        // 머리 대포 장전 전조 애니메이션
        if (animator != null)
        {
            animator.SetTrigger("CannonAnticipation");
        }

        yield return UnMachine.Boss.BossTime.Wait(0.5f);

        // 배열에서 랜덤 발사 위치 선택
        Vector3 firePosition = GetRandomFirePoint(
            cannonballFirePoints,
            transform.position + Vector3.up * 2f
        );
        FireCannonball(firePosition, cannonDamage, cannonRange);

        yield return UnMachine.Boss.BossTime.Wait(cannonCastTime - 0.5f);
    }

    /// <summary>
    /// 대포탄 발사 - bulletPool 사용 (BossProjectile 기반 포물선 탄도)
    /// </summary>
    private void FireCannonball(Vector3 firePosition, float damage, float range)
    {
        if (bossController == null || player == null)
            return;

        // 총알 풀에서 꺼내기 (BossProjectile 컴포넌트 보장)
        GameObject cannonball = bossController.GetBulletFromPool();
        if (cannonball == null)
            return;

        cannonball.transform.position = firePosition;

        // 발사 폭발 이펙트 생성
        if (launchExplosionEffect != null)
        {
            GameObject fx = Instantiate(launchExplosionEffect, firePosition, Quaternion.identity);
            fx.SetActive(true);
            Destroy(fx, 1f);
        }

        // 발사 사운드 재생
        if (audioSource != null && howitzerFireSound != null)
        {
            audioSource.PlayOneShot(howitzerFireSound);
        }



        // 플레이어 방향 계산 (등 뒤면 앞쪽으로)
        Vector3 direction = KeepInFront((player.position - firePosition).normalized);

        // BossProjectile로 포물선 탄도 발사
        BossProjectile projectile = cannonball.GetComponent<BossProjectile>();
        if (projectile != null)
        {
            projectile.InitializeCannonball(direction, damage, range, bossController);
        }
        else
        {
            // BossProjectile 없으면 즉시 반환
            bossController.ReturnBulletToPool(cannonball);
            Debug.LogWarning("[Boss] Cannon: BossProjectile 컴포넌트 없음 - 발사 실패");
        }
    }

    /// <summary>
    /// 6. 돌진 (Charge) - 벽 충돌까지 돌진 + 스턴
    /// </summary>
    private IEnumerator Charge()
    {
        Debug.Log("[Boss] 돌진 패턴 시작");
        // v2 C1 옵션·결과 (T57). 옵션은 시작 시점 값으로 고정 (다음 ExecutePattern 이 필드를 덮어써도 영향 없음)
        bool brakeAfterPass = _chargeBrakeAfterPass;
        LastChargeHitPlayer = false;
        LastChargeHitWallBeforePass = false;

        // 등뒤 부스터 시동 전조 애니메이션
        if (animator != null)
        {
            animator.SetTrigger("ChargeAnticipation");
        }

        // 돌진 경로 예고 (v2 예고 상태부터 이미 켜져 있을 수 있음 — C4 처럼 예고 없이 들어오면 여기서 켬)
        ShowChargeWarning();

        yield return UnMachine.Boss.BossTime.Wait(0.3f);

        // 플레이어 방향 계산 (X축 부호만 사용)
        // normalize()를 쓰면 플레이어가 위에 있을 때 direction.x 가 0에 수렴해
        // 부동소수점 오차로 부호가 뒤집혀 반대 방향으로 돌진하는 버그가 발생함.
        if (player == null)
        {
            HideChargeWarning();
            yield break;
        }

        float chargeDirectionX = player.position.x >= transform.position.x ? 1f : -1f;
        float chargeSpeed = bossController != null ? bossController.GetBoosterJumpSpeed() : 10f;

        // 돌진 방향으로 스프라이트 고정 (FacePlayer() 억제)
        if (bossController != null)
            bossController.LockFacing(chargeDirectionX);

        // 돌진 시작 (최대 3초 또는 벽 충돌까지)
        bool isCharging = true;
        bool hasHitWall = false;
        _chargeHitWall = false;  // 돌진 시작 시 플래그 초기화
        float chargeElapsed = 0f; // 적 배율 시간 (칩 슬로우 중에는 천천히 흐름)
        const float MAX_CHARGE_TIME = 3f;
        Vector3 startPosition = transform.position;
        bool hasPassedPlayer = false;
        float passedElapsed = 0f;

        // 돌진 이펙트 생성 및 부착 (보스를 따라가도록 부모 지정)
        GameObject chargeFX = null;
        if (!useCodeChargeFx && chargeEffectPrefab != null && chargeEffectSpawnPoint != null)
        {
            chargeFX = Instantiate(chargeEffectPrefab, chargeEffectSpawnPoint.position, Quaternion.identity, chargeEffectSpawnPoint);
            chargeFX.SetActive(true);
        }

        // 보스 주변을 감싸는 추가 이펙트 생성 및 부착
        GameObject chargeSurroundFX = null;
        if (!useCodeChargeFx && chargeSurroundEffectPrefab != null)
        {
            // 빈 오브젝트(SpawnPoint)가 지정되어 있으면 그 위치와 각도에 180도 회전을 더하고, 없으면 보스 위치 + 180도 회전 기준
            if (chargeSurroundEffectSpawnPoint != null)
            {
                chargeSurroundFX = Instantiate(
                    chargeSurroundEffectPrefab, 
                    chargeSurroundEffectSpawnPoint.position, 
                    chargeSurroundEffectSpawnPoint.rotation * Quaternion.Euler(0f, 0f, 180f), 
                    chargeSurroundEffectSpawnPoint
                );
            }
            else
            {
                chargeSurroundFX = Instantiate(
                    chargeSurroundEffectPrefab, 
                    transform.position, 
                    Quaternion.Euler(0f, 0f, 180f), 
                    transform
                );
            }
            chargeSurroundFX.SetActive(true);
        }

        // 돌진 부스터 루프 사운드 재생
        if (audioSource != null && chargeSound != null)
        {
            audioSource.clip = chargeSound;
            audioSource.loop = true;
            audioSource.Play();
            _isChargeSoundPlaying = true;
        }

        // 달리기 시작 = 예고 끝 → 예고 띠 끄고 발밑 먼지 꼬리 (2026-11-30)
        HideChargeWarning();
        StartChargeDust(chargeDirectionX);
        if (useCodeChargeFx)
        {
            GetChargeFx().Begin(chargeDirectionX); // 점화·잔상·속도선·앞 파동
        }

        while (isCharging && !hasHitWall)
        {
            // 타임아웃 체크
            if (chargeElapsed > MAX_CHARGE_TIME)
            {
                Debug.LogWarning("[Boss] 돌진 타임아웃 - 강제 종료");
                break;
            }

            // 최대 거리 체크 (chargeMaxDistance 초과 시 종료, 기본 15 — 예고 띠 길이와 같은 값)
            if (Vector3.Distance(transform.position, startPosition) > chargeMaxDistance)
            {
                Debug.LogWarning("[Boss] 돌진 최대 거리 도달 - 강제 종료");
                break;
            }

            // 이동
            if (rb2d != null)
            {
                rb2d.linearVelocity = new Vector2(chargeDirectionX * chargeSpeed * UnMachine.Boss.BossTime.Scale, rb2d.linearVelocity.y);
            }

            // 판정 박스 활성화 (OnChargeImpactCheck로 위임)
            OnChargeImpactCheck();

            // v2 C1 (T57): 플레이어를 지나친 시점 기록 → brakeAfterPass 면 chargeBrakeDelay 뒤 정지 (스턴 없음)
            if (!hasPassedPlayer && player != null && (player.position.x - transform.position.x) * chargeDirectionX < 0f)
            {
                hasPassedPlayer = true;
                passedElapsed = chargeElapsed;
            }

            if (brakeAfterPass && hasPassedPlayer && chargeElapsed - passedElapsed >= chargeBrakeDelay)
            {
                Debug.Log("[Boss] 돌진 Brake 정지 (C1)");
                yield return BrakeSlide(chargeDirectionX, chargeSpeed);
                break;
            }

            // 벽 충돌 감지 방법 1: OnTriggerEnter2D 플래그 (isTrigger 환경)
            if (_chargeHitWall)
            {
                hasHitWall = true;
                break;
            }

            // 벽 충돌 감지 방법 2: Raycast (레이어 무관, tag 기준)
            Vector2 rayOrigin    = (Vector2)transform.position + new Vector2(chargeDirectionX * 0.5f, 0f);
            Vector2 rayDirection = new Vector2(chargeDirectionX, 0f);
            float rayDistance = 1.5f;

            RaycastHit2D[] wallHits = Physics2D.RaycastAll(rayOrigin, rayDirection, rayDistance);
            foreach (RaycastHit2D hit in wallHits)
            {
                if (hit.collider != null && hit.collider.CompareTag("Wall"))
                {
                    hasHitWall = true;
                    break;
                }
            }
            if (hasHitWall) break;

            yield return null;
            chargeElapsed += UnMachine.Boss.BossTime.DeltaTime;
        }

        // 돌진 종료 후 속도 정지
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
        }

        StopChargeDust();
        _chargeFx?.End();

        // 돌진 사운드 정지
        StopChargeSound();


        // 돌진 이펙트 소멸 처리
        if (chargeFX != null)
        {
            Destroy(chargeFX, 0.5f); // 스턴 상태나 정지 시 자연스럽게 사라지도록 0.5초 딜레이 소멸
        }

        if (chargeSurroundFX != null)
        {
            Destroy(chargeSurroundFX, 0.5f);
        }

        // 벽 충돌 시 스턴 처리

        if (hasHitWall)
        {
            LastChargeHitWallBeforePass = !hasPassedPlayer; // v2 C1 예외 (T57)
            Debug.Log("[Boss] 돌진 벽 충돌 - 스턴 시작");
            PlayChargeWallImpact(chargeDirectionX); // 벽 쪽 먼지 폭발 + 흔들림 (2026-11-30)

            // 충돌 이펙트 (필요시 추가)
            // 스턴 애니메이션 트리거
            if (animator != null)
            {
                SetTriggerIfExists("ChargeStun");
            }

            // 맨 끝: 게이지가 차면 여기서 바로 그로기 → ForceStopAllPatterns 가 위 트리거까지 정리한다
            ChargeHitWall?.Invoke(); // v2 그로기 +25 (T61)

            // 1초 동안 스턴
            yield return UnMachine.Boss.BossTime.Wait(chargeStunDuration);

            Debug.Log("[Boss] 돌진 스턴 해제");
        }

        // 돌진 종료 — facing 잠금 해제 (이후 FacePlayer()가 플레이어 방향으로 복귀)
        if (bossController != null)
            bossController.UnlockFacing();
    }

    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    // 돌진 예고 띠·먼지·벽 충돌 연출 (2026-11-30)
    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

    /// <summary>
    /// 돌진 경로 예고 띠를 켠다 (보스 → 플레이어 쪽, 판정 높이 × 벽까지, 깜빡임). 켜져 있는 동안 플레이어 쪽을 따라간다.
    /// v2 예고(P2·C1)에서 BossFlowDriver 가, 예고 없이 들어오는 돌진(C4)은 Charge() 가 켠다. 달리기 시작하면 꺼진다.
    /// </summary>
    public void ShowChargeWarning()
    {
        if (!chargeWarningEnabled)
        {
            return;
        }

        if (_chargeWarning == null)
        {
            var go = new GameObject("ChargeWarning (임시)");
            _chargeWarning = go.AddComponent<SpriteRenderer>();
            _chargeWarning.sprite = UnMachine.Boss.BossFx.WhiteSpriteLeft; // 왼쪽 기준 → 스케일 x 부호로 좌우

            // 보스 스프라이트 바로 뒤에 그린다
            SpriteRenderer bossSprite = GetComponentInChildren<SpriteRenderer>();
            if (bossSprite != null)
            {
                _chargeWarning.sortingLayerID = bossSprite.sortingLayerID;
                _chargeWarning.sortingOrder = bossSprite.sortingOrder - 1;
            }
        }

        bool wasVisible = _isChargeWarningVisible;
        _isChargeWarningVisible = true;
        _chargeWarning.gameObject.SetActive(true);
        UpdateChargeWarning();
        if (!wasVisible)
        {
            Debug.Log($"[Boss] 돌진 예고 띠 ON (길이 {Mathf.Abs(_chargeWarning.transform.localScale.x):F1})");
        }
    }

    /// <summary>돌진 예고 띠를 끈다 (중복 호출 안전).</summary>
    public void HideChargeWarning()
    {
        _isChargeWarningVisible = false;
        if (_chargeWarning != null)
        {
            _chargeWarning.gameObject.SetActive(false);
        }
    }

    private void LateUpdate()
    {
        if (_isChargeWarningVisible)
        {
            UpdateChargeWarning();
        }

        // 먼지 꼬리가 발밑(보스 피벗)을 따라감
        if (_chargeDustTrail != null && _chargeDustTrail.isEmitting)
        {
            _chargeDustTrail.transform.position = transform.position;
        }

        // 잔상 생성·페이드, 속도선·앞 파동 위치 (돌진 이동과 같은 적 배율 시간)
        _chargeFx?.Tick(UnMachine.Boss.BossTime.DeltaTime);

        if (_isStompWarningVisible)
        {
            UpdateStompWarning();
        }

        UpdateStompFlash(Time.deltaTime);
    }

    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    // 짓밟기 예고 범위·내려찍기 연출 (2026-11-30)
    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

    /// <summary>
    /// 짓밟기 판정 범위를 반투명 박스로 켠다 (보스가 돌아서면 따라감, 갈수록 빨리 깜빡임). 내려찍는 순간 꺼진다.
    /// v2 예고(P3)에서 BossFlowDriver 가, 예고 없이 들어오는 짓밟기(C1 두 번째 단계)는 Stomp() 가 켠다.
    /// </summary>
    public void ShowStompWarning()
    {
        if (!stompWarningEnabled)
        {
            return;
        }

        if (_stompWarning == null)
        {
            var go = new GameObject("StompWarning (임시)");
            _stompWarning = go.AddComponent<SpriteRenderer>();
            _stompWarning.sprite = UnMachine.Boss.BossFx.WhiteSpriteCenter;
            SpriteRenderer bossSprite = GetComponentInChildren<SpriteRenderer>();
            if (bossSprite != null)
            {
                _stompWarning.sortingLayerID = bossSprite.sortingLayerID;
                _stompWarning.sortingOrder = bossSprite.sortingOrder - 1;
            }
        }

        if (!_isStompWarningVisible)
        {
            _stompWarningShownAt = Time.time;
            Debug.Log("[Boss] 짓밟기 예고 범위 ON");
        }

        _isStompWarningVisible = true;
        _stompWarning.gameObject.SetActive(true);
        UpdateStompWarning();
    }

    /// <summary>짓밟기 예고 범위를 끈다 (중복 호출 안전).</summary>
    public void HideStompWarning()
    {
        _isStompWarningVisible = false;
        if (_stompWarning != null)
        {
            _stompWarning.gameObject.SetActive(false);
        }
    }

    private void UpdateStompWarning()
    {
        if (_stompWarning == null || !TryGetStompHitBox(out Vector2 center, out Vector2 size))
        {
            return;
        }

        _stompWarning.transform.position = new Vector3(center.x, center.y, transform.position.z);
        _stompWarning.transform.localScale = new Vector3(size.x, size.y, 1f);

        // 내려찍기 직전으로 갈수록 빨리 깜빡임
        float elapsed = Time.time - _stompWarningShownAt;
        float frequency = stompWarningBlinkPerSecond * (1f + elapsed * 2f);
        float blink = 0.5f + 0.5f * Mathf.Sin(elapsed * frequency * 2f * Mathf.PI);
        Color color = stompWarningColor;
        color.a *= Mathf.Lerp(0.4f, 1f, blink);
        _stompWarning.color = color;
    }

    /// <summary>
    /// 내려찍는 순간: 히트스톱 + 발 앞 흙먼지 폭발 + 튀어 오르는 돌 파편 + 바닥을 따라 퍼지는 충격 섬광.
    /// spec: boss.md 6장 P3 "내려찍는 프레임 히트스톱 0.05초, 발밑 흙먼지"
    /// </summary>
    /// <returns>로그용 요약.</returns>
    private string PlayStompImpactFx(Vector2 hitCenter, Vector2 hitSize)
    {
        bool isHitStop = stompHitStopSeconds > 0f && UnMachine.Core.GameClock.HitStop(stompHitStopSeconds);

        // 발이 닿는 곳 = 판정 박스 앞쪽 절반의 바닥
        float facing = GetFacingX();
        var foot = new Vector3(hitCenter.x + facing * hitSize.x * 0.25f, hitCenter.y - hitSize.y * 0.5f, 0f);

        if (_stompDust == null)
        {
            _stompDust = UnMachine.Boss.BossFx.CreateBurst(
                "StompDust (임시)", stompDustColor, 34,
                new Vector2(2f, 6f), new Vector2(0.25f, 0.6f), new Vector2(0.35f, 0.7f),
                0.6f, Vector2.up, 75f, 1f, 6);
            _stompDebris = UnMachine.Boss.BossFx.CreateBurst(
                "StompDebris (임시)", stompDebrisColor, 14,
                new Vector2(5f, 10f), new Vector2(0.12f, 0.28f), new Vector2(0.5f, 0.9f),
                3f, Vector2.up, 40f, 0.8f, 7);
        }

        UnMachine.Boss.BossFx.PlayAt(_stompDust, foot);
        UnMachine.Boss.BossFx.PlayAt(_stompDebris, foot);

        // 바닥 섬광: 판정 폭만큼 얇은 띠가 넓어지며 사라짐
        if (_stompFlash == null)
        {
            var go = new GameObject("StompFlash (임시)");
            _stompFlash = go.AddComponent<SpriteRenderer>();
            _stompFlash.sprite = UnMachine.Boss.BossFx.WhiteSpriteCenter;
            _stompFlash.sortingOrder = 7;
        }

        _stompFlashBaseWidth = hitSize.x;
        _stompFlashAge = 0f;
        _stompFlash.transform.position = new Vector3(hitCenter.x, foot.y + 0.1f, 0f);
        _stompFlash.gameObject.SetActive(true);
        UpdateStompFlash(0f);

        return $"히트스톱 {(isHitStop ? stompHitStopSeconds.ToString("F2") : "없음")} · 흙먼지·파편 O · 바닥 섬광 O";
    }

    private void UpdateStompFlash(float dt)
    {
        if (_stompFlash == null || _stompFlashAge < 0f)
        {
            return;
        }

        const float Duration = 0.25f;
        _stompFlashAge += dt;
        float t = _stompFlashAge / Duration;
        if (t >= 1f)
        {
            _stompFlashAge = -1f;
            _stompFlash.gameObject.SetActive(false);
            return;
        }

        _stompFlash.transform.localScale = new Vector3(_stompFlashBaseWidth * (1f + t * 0.8f), 0.35f * (1f - t), 1f);
        Color color = stompFlashColor;
        color.a *= 1f - t;
        _stompFlash.color = color;
    }

    /// <summary>돌진 코드 연출기 (처음 쓸 때 생성). 몸 스프라이트 = 루트 → 없으면 자식 첫 SpriteRenderer.</summary>
    private UnMachine.Boss.ChargeFx GetChargeFx()
    {
        if (_chargeFx != null)
        {
            return _chargeFx;
        }

        if (!TryGetComponent(out SpriteRenderer body))
        {
            body = GetComponentInChildren<SpriteRenderer>();
        }

        if (_bodyCollider == null)
        {
            TryGetComponent(out _bodyCollider);
        }

        var settings = new UnMachine.Boss.ChargeFx.Settings
        {
            AfterimageInterval = chargeAfterimageInterval,
            AfterimageLifetime = chargeAfterimageLifetime,
            AfterimageColorStart = chargeAfterimageColorStart,
            AfterimageColorEnd = chargeAfterimageColorEnd,
            SpeedLineColor = chargeSpeedLineColor,
            BowWaveColor = chargeBowWaveColor,
            IgnitionColor = chargeIgnitionColor,
            IgnitionShake = chargeIgnitionShake,
        };
        _chargeFx = new UnMachine.Boss.ChargeFx(transform, body, _bodyCollider, settings);
        return _chargeFx;
    }

    private void OnDestroy()
    {
        _chargeFx?.Dispose();
        if (_stompWarning != null) Destroy(_stompWarning.gameObject);
        if (_stompDust != null) Destroy(_stompDust.gameObject);
        if (_stompDebris != null) Destroy(_stompDebris.gameObject);
        if (_stompFlash != null) Destroy(_stompFlash.gameObject);
        if (_chargeWarning != null) Destroy(_chargeWarning.gameObject);
        if (_chargeDustTrail != null) Destroy(_chargeDustTrail.gameObject);
        if (_chargeWallDust != null) Destroy(_chargeWallDust.gameObject);
    }

    /// <summary>띠 위치·길이·깜빡임 갱신. 방향 = 플레이어 쪽 (돌진 방향 계산과 같은 규칙).</summary>
    private void UpdateChargeWarning()
    {
        if (_chargeWarning == null)
        {
            return;
        }

        float directionX = player != null
            ? (player.position.x >= transform.position.x ? 1f : -1f)
            : (transform.localScale.x >= 0f ? 1f : -1f);

        // 높이·세로 위치 = 보스 몸 전체 (몸체 콜라이더 바닥~머리, 2026-11-30 현민 요청). 콜라이더가 없거나 꺼져 있으면 판정 박스
        GetChargeWarningBand(out float centerY, out float height);
        float length = MeasureChargeLength(directionX, centerY);

        _chargeWarning.transform.position = new Vector3(transform.position.x, centerY, transform.position.z);
        _chargeWarning.transform.localScale = new Vector3(length * directionX, height, 1f);

        float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * chargeWarningBlinkPerSecond * 2f * Mathf.PI);
        Color color = chargeWarningColor;
        color.a *= Mathf.Lerp(0.45f, 1f, blink);
        _chargeWarning.color = color;
    }

    /// <summary>
    /// 돌진 피해 판정 박스. 기본(chargeHitUsesBody) = 보스 몸체 콜라이더 전체 = 예고 띠와 같은 범위.
    /// 끄면 예전 방식 (chargeHitBox 의 위치 × localScale).
    /// </summary>
    /// <remarks>
    /// 2026-11-30: Chapter_1_Boss 의 chargeHitBox 가 보스 루트 자체라 판정이 "발밑 중심 3×3"(절반은 땅속, 몸 위쪽 없음)이었다
    /// → 예고 띠(몸 전체)보다 훨씬 작게 나가던 문제 수정.
    /// </remarks>
    private bool TryGetChargeHitBox(out Vector2 center, out Vector2 size)
    {
        if (chargeHitUsesBody)
        {
            if (_bodyCollider == null)
            {
                TryGetComponent(out _bodyCollider);
            }

            if (_bodyCollider != null && _bodyCollider.enabled)
            {
                Bounds bounds = _bodyCollider.bounds;
                center = bounds.center;
                size = bounds.size;
                return true;
            }
        }

        if (chargeHitBox != null)
        {
            center = chargeHitBox.position;
            size = chargeHitBox.localScale;
            return true;
        }

        center = Vector2.zero;
        size = Vector2.zero;
        return false;
    }

    /// <summary>
    /// 짓밟기 피해 판정 박스. 기본(stompHitUsesBody) = 바라보는 쪽으로 몸 가운데 ~ 몸 앞면 + stompForwardRange,
    /// 세로는 바닥 ~ 머리 (점프로 피하는 공격이 아님 — 정답은 거리 벌리기·일섬). spec: boss.md 6장 P3 "전방 3 Unit"
    /// </summary>
    /// <remarks>2026-11-30: stompHitBox 가 보스 루트 자체라 "발밑 중심 3×3"(절반 땅속)이던 문제 수정 (돌진과 같은 원인).</remarks>
    private bool TryGetStompHitBox(out Vector2 center, out Vector2 size)
    {
        if (stompHitUsesBody)
        {
            if (_bodyCollider == null)
            {
                TryGetComponent(out _bodyCollider);
            }

            if (_bodyCollider != null && _bodyCollider.enabled)
            {
                Bounds bounds = _bodyCollider.bounds;
                float facing = GetFacingX();
                float width = bounds.extents.x + stompForwardRange;          // 몸 가운데 → 앞면 + 전방 거리
                center = new Vector2(bounds.center.x + facing * width * 0.5f, bounds.center.y);
                size = new Vector2(width, bounds.size.y);
                return true;
            }
        }

        if (stompHitBox != null)
        {
            center = stompHitBox.position;
            size = stompHitBox.localScale;
            return true;
        }

        center = Vector2.zero;
        size = Vector2.zero;
        return false;
    }

    /// <summary>보스가 바라보는 방향 (+1 오른쪽 / -1 왼쪽). BossController.FacePlayer 가 localScale.x 부호로 정한다.</summary>
    private float GetFacingX()
    {
        return transform.localScale.x >= 0f ? 1f : -1f;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        // 마지막 돌진 판정 박스 (0.5초 동안, 빨강) — Scene 뷰에서 예고 띠와 겹치는지 확인
        if (Time.time - _lastChargeHitTime < 0.5f)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(_lastChargeHitCenter, _lastChargeHitSize);
        }

        // 마지막 짓밟기 판정 박스 (1초 동안, 노랑)
        if (Time.time - _lastStompHitTime < 1f)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(_lastStompHitCenter, _lastStompHitSize);
        }
    }
#endif

    /// <summary>예고 띠 세로 범위: 보스 몸체 콜라이더(켜진 것) 높이 전체. 없으면 돌진 판정 박스, 그것도 없으면 기본값.</summary>
    private void GetChargeWarningBand(out float centerY, out float height)
    {
        if (_bodyCollider == null)
        {
            TryGetComponent(out _bodyCollider); // 보스 루트의 몸체 콜라이더 (1회 캐시)
        }

        if (_bodyCollider != null && _bodyCollider.enabled)
        {
            Bounds bounds = _bodyCollider.bounds;
            centerY = bounds.center.y;
            height = bounds.size.y;
            return;
        }

        centerY = chargeHitBox != null ? chargeHitBox.position.y : transform.position.y + 1.5f;
        height = chargeHitBox != null ? Mathf.Abs(chargeHitBox.localScale.y) : 3f;
    }

    /// <summary>보스에서 그 방향으로 "Wall" 태그 콜라이더까지 거리 (없으면 chargeMaxDistance). 할당 없는 레이캐스트.</summary>
    private float MeasureChargeLength(float directionX, float y)
    {
        var filter = new ContactFilter2D { useTriggers = true };
        filter.NoFilter();
        int count = Physics2D.Raycast(
            new Vector2(transform.position.x, y), new Vector2(directionX, 0f), filter, _chargeRayHits, chargeMaxDistance);

        float nearest = chargeMaxDistance;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = _chargeRayHits[i].collider;
            if (hit != null && hit.CompareTag("Wall") && _chargeRayHits[i].distance < nearest)
            {
                nearest = _chargeRayHits[i].distance;
            }
        }

        return Mathf.Max(0.5f, nearest);
    }

    /// <summary>달리는 동안 발밑에서 뒤쪽으로 뿜는 먼지 꼬리.</summary>
    private void StartChargeDust(float directionX)
    {
        if (_chargeDustTrail == null)
        {
            _chargeDustTrail = UnMachine.Boss.BossFx.CreateTrail(
                "ChargeDust (임시)", chargeDustColor, 45f,
                new Vector2(1.5f, 4f), new Vector2(0.2f, 0.5f), new Vector2(0.3f, 0.6f),
                0.8f, Vector2.left, 25f, 6);
        }

        // 진행 반대쪽 + 살짝 위로
        UnMachine.Boss.BossFx.SetDirection(_chargeDustTrail, new Vector2(-directionX, 0.35f));
        if (_chargeDustTrail != null)
        {
            _chargeDustTrail.transform.position = transform.position;
            _chargeDustTrail.Play(true);
        }
    }

    private void StopChargeDust()
    {
        if (_chargeDustTrail != null)
        {
            _chargeDustTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    /// <summary>벽 충돌: 벽 쪽(몸 앞) 먼지·파편 폭발 + 강한 흔들림.</summary>
    private void PlayChargeWallImpact(float directionX)
    {
        if (_chargeWallDust == null)
        {
            _chargeWallDust = UnMachine.Boss.BossFx.CreateBurst(
                "ChargeWallDust (임시)", chargeDustColor, 28,
                new Vector2(3f, 8f), new Vector2(0.2f, 0.55f), new Vector2(0.4f, 0.8f),
                1.5f, Vector2.up, 60f, 0.8f, 6);
        }

        // 몸 앞면·몸 가운데 높이 (돌진 판정과 같은 박스)
        float front = 1.5f;
        float centerY = transform.position.y + 1.5f;
        if (TryGetChargeHitBox(out Vector2 hitCenter, out Vector2 hitSize))
        {
            front = Mathf.Abs(hitSize.x) * 0.5f;
            centerY = hitCenter.y;
        }
        UnMachine.Boss.BossFx.SetDirection(_chargeWallDust, new Vector2(-directionX, 1f)); // 벽에서 튕겨 나오는 방향
        UnMachine.Boss.BossFx.PlayAt(_chargeWallDust, new Vector3(transform.position.x + directionX * front, centerY, 0f));
        UnMachine.Boss.BossFx.Shake(chargeWallShakeSeconds, chargeWallShakeMagnitude);
    }

    /// <summary>
    /// (v2 C1, T57 연출) Brake: Brake 애니 재생 + 흙먼지 + 돌진 속도에서 0 까지 감속 미끄러짐.
    /// 미끄러지는 동안에도 돌진 판정·벽 충돌 감지는 유지한다. spec: boss.md 8장 C1 "0.3초 뒤 Brake 로 정지"
    /// </summary>
    private IEnumerator BrakeSlide(float directionX, float startSpeed)
    {
        if (animator != null && animator.HasState(0, BrakeStateHash))
        {
            animator.Play(BrakeStateHash, 0, 0f);
        }

        if (chargeBrakeDustPrefab != null)
        {
            GameObject dust = Instantiate(chargeBrakeDustPrefab, transform.position, Quaternion.identity);
            dust.SetActive(true);
            Destroy(dust, 1.5f);
        }

        float elapsed = 0f;
        while (elapsed < chargeBrakeSlideTime)
        {
            float speed = Mathf.Lerp(startSpeed, 0f, elapsed / chargeBrakeSlideTime);
            if (rb2d != null)
            {
                rb2d.linearVelocity = new Vector2(directionX * speed * UnMachine.Boss.BossTime.Scale, rb2d.linearVelocity.y);
            }

            OnChargeImpactCheck();
            if (_chargeHitWall)
            {
                break; // 미끄러지다 벽에 닿으면 그 자리에서 멈춤 (지나친 뒤라 C1 벽 예외 아님)
            }

            elapsed += UnMachine.Boss.BossTime.DeltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// isTrigger 환경에서 "Wall" 태그 오브젝트 충돌 시 돌진 중단 플래그 세팅
    /// </summary>
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Wall"))
        {
            _chargeHitWall = true;
        }
    }

    /// <summary>
    /// 플레이어 참조 설정
    /// </summary>
    public void SetPlayer(Transform playerTransform)
    {
        player = playerTransform;
    }

    /// <summary>
    /// 7. 드론 소환 (DroneSpawn) [2페이즈 전용]
    /// 활성 드론이 1마리 이상 있으면 소환을 건너뛰고 기관총 연사로 대체.
    /// Step 1: 소환 전조
    /// Step 2: 드론 상승
    /// Step 3: 등장 완료 및 패턴 실행
    /// </summary>
    private IEnumerator DroneSpawn()
    {
        Debug.Log("[Boss] 드론 소환 패턴 시작");

        // 드론이 이미 1마리 이상 활성화 중이면 기관총 연사로 대체
        if (bossController.GetActiveDroneCount() >= 1)
        {
            Debug.Log("[Boss] 드론 이미 활성 → 기관총 연사로 대체");
            yield return StartCoroutine(MachinegunRapid());
            yield break;
        }

        // Step 1: 소환 전조
        if (animator != null)
        {
            animator.SetTrigger("DroneSpawnAnticipation");
        }

        yield return UnMachine.Boss.BossTime.Wait(droneSpawnAnticipationTime);

        Transform spawnOrigin = bossController.GetDroneSpawnOrigin();

        if (spawnOrigin != null)
        {
            // 지렁이 드론 소환 (기존 BossDrone)
            DronePattern selectedPattern = SelectRandomDronePattern();

            GameObject drone = bossController.GetDroneFromPool();
            if (drone != null)
            {
                // 보스의 현재 위치에서 드론 생성 (보스에게서 출발)
                drone.transform.position = transform.position;
                bossController.RegisterDrone(drone);

                // 지렁이 드론의 머리(ConductorDrone) 컴포넌트가 있는지 확인
                // 머리는 빈 루트의 자식 (Drone.prefab). 루트에서만 찾으면 초기화가 안 불려, 풀에서 재사용한 드론이 멈춰 있다
                ConductorDrone conductor = drone.GetComponentInChildren<ConductorDrone>(true);
                if (conductor != null)
                {
                    // 풀 재사용: 부서져 꺼진 머리를 켜고, 지난 소환 때의 위치에서 보스 위치로 되돌린다
                    conductor.gameObject.SetActive(true);
                    conductor.transform.position = transform.position;
                    conductor.SetSpawnRoot(drone); // 머리·몸체가 모두 부서지면 이 루트를 등록 해제
                    // 빈 오브젝트(spawnOrigin)의 위치값을 중심으로 무한대를 도는 centerPosition 설정
                    conductor.Initialize(bossController.GetPlayer(), bossController, spawnOrigin.position);
                    Debug.Log("[Boss] 지렁이 지휘자 드론 소환 완료 (보스 위치에서 생성, 빈 오브젝트 기준 무한대 궤도)");
                }
                else
                {
                    // 일반 드론(BossDrone)인 경우 기존과 동일하게 초기화
                    BossDrone droneScript = drone.GetComponent<BossDrone>();
                    if (droneScript != null)
                    {
                        droneScript.Initialize(bossController.GetPlayer(), bossController, selectedPattern, GetDronePatternParameters(selectedPattern));
                        Debug.Log($"[Boss] 일반 드론 소환 완료: 패턴={selectedPattern}");
                    }
                }
            }
        }

        // 드론 상승 대기
        yield return UnMachine.Boss.BossTime.Wait(1f);
    }

    /// <summary>
    /// 드론 패턴별 파라미터 반환
    /// </summary>
    private BossDrone.DronePatternParameters GetDronePatternParameters(DronePattern pattern)
    {
        BossDrone.DronePatternParameters parameters = new BossDrone.DronePatternParameters();

        switch (pattern)
        {
            case DronePattern.LaserBomber:
                parameters.count = dronePatternA_Count;
                parameters.duration1 = droneAimDuration;
                parameters.duration2 = droneLaserDuration;
                parameters.damage = droneLaserDamage;
                break;
            case DronePattern.GroundTracker:
                parameters.count = dronePatternB_Count;
                parameters.duration1 = droneTrackDuration;
                parameters.duration2 = droneStrikeDuration;
                parameters.damage = droneStrikeDamage;
                break;
            case DronePattern.StealthSniper:
                parameters.count = dronePatternC_Count;
                parameters.duration1 = droneActiveDuration;
                parameters.duration2 = droneInactiveDuration;
                parameters.damage = droneSnipeDamage;
                parameters.interval = droneSnipeInterval;
                parameters.maxCycles = dronePatternC_MaxCycles;
                break;
        }

        return parameters;
    }

    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    // Animation Event 공개 콜백 메서드
    // 애니메이션 클립의 이벤트 트랙(Animation Event)에서 함수명으로 직접 호출
    // 또는 코루틴 내부 폴백으로도 호출됨
    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

    /// <summary>
    /// [Animation Event] 밟기 충돌 판정
    /// Boss_Stomp_Attack 클립에서 내리찍는 프레임에 Animation Event로 연결
    /// _stompImpactCalled 플래그로 코루틴 폴백과 중복 호출 방지
    /// </summary>
    public void OnStompImpact()
    {
        _stompImpactCalled = true;
        HideStompWarning(); // 내려찍는 순간 = 예고 끝

        // 짓밟기 사운드 재생
        if (audioSource != null && stompSound != null)
        {
            audioSource.PlayOneShot(stompSound);
        }

        // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/CameraFollow 사용 (레거시 짓밟기 흔들림) — CSH 파일은 수정하지 않음
        // 카메라 흔들기 (지진 효과)
        CameraFollow cameraFollow = Object.FindAnyObjectByType<CameraFollow>();
        if (cameraFollow != null)
        {
            cameraFollow.ShakeCamera(0.4f, 0.3f);
        }


        bool hasHitBox = TryGetStompHitBox(out Vector2 hitCenter, out Vector2 hitSize);

        // 짓밟기 충격 이펙트 생성 (내려찍는 앞쪽 바닥)
        if (stompEffectPrefab != null)
        {
            Vector3 spawnPos = hasHitBox
                ? new Vector3(hitCenter.x + GetFacingX() * hitSize.x * 0.25f, hitCenter.y - hitSize.y * 0.5f, 0f)
                : transform.position;
            GameObject stompFX = Instantiate(stompEffectPrefab, spawnPos, Quaternion.identity);
            stompFX.SetActive(true);
            Destroy(stompFX, 2f);
        }

        if (!hasHitBox) return;

        string stompFx = PlayStompImpactFx(hitCenter, hitSize); // 히트스톱·흙먼지·파편·바닥 섬광 (2026-11-30)
        _lastStompHitCenter = hitCenter; // Gizmo 표시용
        _lastStompHitSize = hitSize;
        _lastStompHitTime = Time.time;

        Collider2D[] hitTargets = Physics2D.OverlapBoxAll(hitCenter, hitSize, 0f, playerLayer);

        foreach (Collider2D target in hitTargets)
        {
            if (target.CompareTag("Player"))
            {
                target.GetComponent<IDamageable>()?.TakeDamage(stompDamage);
            }
        }
        Debug.Log($"[Boss] OnStompImpact: 밟기 판정 실행 (사운드 및 이펙트 생성 완료), 연출 {stompFx}");
    }


    /// <summary>
    /// [Animation Event] 기관총 단발 발사
    /// MachinegunBurst/Rapid 클립의 발사 프레임에 Animation Event로 연결 (선택)
    /// 코루틴의 for/while 루프 대신 이벤트 주도 발사가 필요할 때 사용
    /// </summary>
    public void OnMachinegunFire()
    {
        FireBullet();
    }

    /// <summary>
    /// [Animation Event / 외부 스크립트 호출] 곡사포 포격 자세 종료 신호
    /// 애니메이션의 특정 지점이나 Behavior Tree 등에서 이 메서드를 호출하면
    /// 곡사포 포격 후 대기 상태를 풀고 종료 애니메이션 트리거(stopHowitzer)를 발동합니다.
    /// </summary>
    public void TriggerStopHowitzer()
    {
        _howitzerStopped = true;
        Debug.Log("[Boss] TriggerStopHowitzer: 곡사포 자세 유지 종료 요청 수신");
    }

    /// [Animation Event] 곡사포 발사 훅
    /// Boss_Howitzer 클립의 발사 프레임에 Animation Event로 연결 (선택)
    /// 기존 Howitzer() 코루틴 타이밍은 유지되며, 추가 이펙트/사운드 트리거 용도
    /// _howitzerLaunchPending 을 true로 설정 → Howitzer 코루틴에서 폴링 가능
    /// </summary>
    public void OnHowitzerLaunch()
    {
        _howitzerLaunchPending = true;
        Debug.Log("[Boss] OnHowitzerLaunch: 곡사포 발사 이벤트 수신");
    }

    /// <summary>
    /// [Animation Event / 코루틴 내부] 돌진 충돌 판정
    /// Charge() 코루틴 내 while 루프에서 매 프레임 호출
    /// 또는 Boss_Charge_Anticipation 클립에 Animation Event로 연결 가능
    /// </summary>
    public void OnChargeImpactCheck()
    {
        if (!TryGetChargeHitBox(out Vector2 center, out Vector2 size)) return;

        _lastChargeHitCenter = center; // Gizmo 표시용
        _lastChargeHitSize = size;
        _lastChargeHitTime = Time.time;

        Collider2D[] hitTargets = Physics2D.OverlapBoxAll(center, size, 0f);

        foreach (Collider2D target in hitTargets)
        {
            if (!target.CompareTag("Player") || !target.TryGetComponent(out IDamageable damageable))
                continue;

            // v2 C1 예외 (T57): 실제로 피해가 들어갔을 때만 명중. 대시·피격 무적·빨강 칩 기록 중엔 PlayerState 가
            // 피해를 무시하는데, 겹침만 보면 뚫고 지나간 것도 명중이 되어 콤보가 끊겼다
            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerState — HP 읽기 (원본 수정 없음)
            PlayerState playerState = target.GetComponentInParent<PlayerState>();
            float hpBefore = playerState != null ? playerState.currentHP : 0f;
            damageable.TakeDamage(chargeDamage);

            if (playerState == null || playerState.currentHP < hpBefore)
                LastChargeHitPlayer = true; // PlayerState 가 없는 대상은 예전처럼 겹침 = 명중
        }
    }

    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    // 클립 길이 자동 조회 유틸리티
    // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

    /// <summary>
    /// Animator Controller에서 clipName과 일치하는 AnimationClip의 길이(초)를 반환
    /// 클립을 찾지 못하면 0f 반환 + Debug.LogWarning → 인스펙터 폴백 값 사용 권장
    /// </summary>
    /// <param name="anim">대상 Animator</param>
    /// <param name="clipName">조회할 클립 이름 (확장자 제외)</param>
    private float GetClipLength(Animator anim, string clipName)
    {
        if (anim == null || anim.runtimeAnimatorController == null)
        {
            Debug.LogWarning($"[Boss] GetClipLength: Animator 또는 Controller가 null. clipName={clipName}");
            return 0f;
        }

        foreach (AnimationClip clip in anim.runtimeAnimatorController.animationClips)
        {
            if (clip.name == clipName)
                return clip.length;
        }

        Debug.LogWarning($"[Boss] GetClipLength: '{clipName}' 클립을 찾지 못했습니다. 인스펙터 폴백 값을 사용합니다.");
        return 0f;
    }
}
