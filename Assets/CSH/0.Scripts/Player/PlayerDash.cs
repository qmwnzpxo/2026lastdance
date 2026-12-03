using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using CSHPlayer;
using DialogSystem.CinematicDialogue;

// ※ Script Execution Order: PlayerDash = -1 로 설정할 것
//   (Project Settings > Script Execution Order)
//   → PlayerDash.FixedUpdate 가 PlayerMove.FixedUpdate 보다 먼저 실행되어야 return 분기가 정상 동작
/// <summary>
/// 플레이어 대쉬 
/// - 핑크 칩: 기본 대쉬
/// </summary>
[DefaultExecutionOrder(-1)]
public partial class PlayerDash : MonoBehaviour
{
    // ── 대쉬 설정 ────────────────────────────
    [Header("대쉬")]
    [SerializeField] private float dashRange = 8f;
    [SerializeField] private float dashDamage = 5f;
    [SerializeField] private float dashSpeed = 50f;
    [SerializeField] private Vector2 dashBoxSize = new Vector2(1f, 0.4f);

    // ── 대쉬 게이지 회복 ─────────────────────
    [Header("대쉬 게이지 회복 (대쉬 1회 비용 대비 비율, 대쉬 1회당 합계 최대 1회분)")]
    [Tooltip("적 하나를 처음 맞혔을 때 (대쉬 1회당 적 하나에 한 번)")]
    [SerializeField] private float gaugeOnHitRatio = 0.5f;
    [Tooltip("적을 처치했을 때 추가로")]
    [SerializeField] private float gaugeOnKillRatio = 0.5f;
    // ── 빨강 칩 설정 ─────────────────────────
    [Header("빨강 칩 - 프로-모션")]
    [SerializeField] private float redRecordDuration = 5f;
    [SerializeField] private float redRecordFPS = 30f;
    [Tooltip("플레이어:적 속도 비율.\n기록: 플레이어 1 기준 → 적 1/비율\n재생: 적 redPlaybackEnemyScale 기준 → 플레이어 그 값 × 비율")]
    [SerializeField] private float redSpeedRatio = 4f;
    [Tooltip("재생 중 적 기준 배율 (플레이어는 이 값 × redSpeedRatio)")]
    [SerializeField] private float redPlaybackEnemyScale = 0.75f;
    [Tooltip("재생 중 공격하는 동안의 플레이어 배율. 적도 같은 비율로 늦춰짐 (예: 3→1.5이면 적 0.75→0.375)")]
    [SerializeField] private float redPlaybackAttackScale = 1.5f;

    // 기록: 플레이어 1 기준 / 재생: 적 redPlaybackEnemyScale 기준
    private float RedRecordPlayerScale => 1f;
    private float RedRecordEnemyScale => redSpeedRatio > 0f ? 1f / redSpeedRatio : 1f;
    private float RedPlaybackPlayerScale => redPlaybackEnemyScale * redSpeedRatio;
    private float RedPlaybackEnemyScale => redPlaybackEnemyScale;
    private List<GhostMoveData> moveRecords = new List<GhostMoveData>();
    private List<GhostEventData> eventRecords = new List<GhostEventData>();
    private List<EnemySnapshotData> enemySnapshots = new List<EnemySnapshotData>();
    [SerializeField] private GameObject Ghost;
    // ── 초록 칩 설정 ─────────────────────────
    [Header("초록 칩 - 3연 돌진")]
    [SerializeField] private int greenDashCount = 3;
    [SerializeField] private float greenDashRange = 5f;
    [SerializeField] private float greenDashSpeed = 50f;
    [SerializeField] private float _greenDashInterval = 0.75f; // 돌진 사이 입력 대기 시간
    
    // ── 파랑 칩 설정 ─────────────────────────
    [Header("파랑 칩 - 대각 대시 + 낙하 강타")]
    [SerializeField] private float blueFallSpeed = 120f;  // 낙하 속도
    [SerializeField] private float blueSlamRadius = 3f;    // 착지 범위 공격 반지름
    [SerializeField] private float blueSlamDamage = 8f;    // 착지 범위 공격 데미지
    [Tooltip("상승 대시 직후 슬로우 지속 시간 (실제 초)")]
    [SerializeField] private float blueQTEDuration = 0.25f;
    [Tooltip("슬로우 시작 배율 (플레이어·적). 지속 시간 동안 1까지 선형으로 올라감")]
    [SerializeField, Range(0f, 1f)] private float blueQTEStartScale = 0.1f;
    [Tooltip("QTE 동안 천장에서 밀려 내려왔을 때, QTE 종료 시 천장으로 다시 붙여 주는 최대 거리")]
    [SerializeField] private float blueCeilingSnapDistance = 0.6f;

    // ── 공용 설정 ────────────────────────────
    [Header("공용")]
    [SerializeField] private Vector2 attackBoxSize = new Vector2(1f, 1f);  // Sweep 판정 크기
    [RuntimeOnly] public float DashAttackBoxSize { set { attackBoxSize.x = value; attackBoxSize.y = value; } }
    [SerializeField] private LayerMask enemyLayer;
    private LayerMask bulletLayer;
    private LayerMask combined;
    // CameraFollow.SetCameraDumping 배율 (게임플레이 카메라 인스펙터 댐핑에 곱함)
    private float cameraDumpingScale = 0.2f;    // 대시 중
    private float originalCameraDumping = 1f;   // 1 = 인스펙터 값으로 복구
    public bool dashhitEnemy { get => dashHitEnemy; set => dashHitEnemy = value; }

    // ── 대쉬 내부 상태 ───────────────────────
    private Vector2 dashDirection;
    private Vector2 dashTargetPosition;
    private bool dashHitEnemy;
    private Vector2 dashOrigin;
    private readonly HashSet<Collider2D> hitEnemiesInDash = new HashSet<Collider2D>();

    // 출발 직후 이 거리 안에서 막히면 면을 따라 미끄러지는 방향으로 재계산
    private const float SlideBlockDistance = 0.05f;
    // 미끄러지는 성분이 이보다 작으면 (면과 거의 수직) 재계산하지 않음 (조준 방향이 면의 수직 방향과 약 6° 이내)
    private const float MinSlideSqr = 0.01f;

    // ── 파랑 칩 내부 상태 ────────────────────
    [SerializeField]private bool _blueFalling = false; // 낙하 강타 진행 중
    [SerializeField]private bool _blueDashSecondInput = false; // 대시 도중 재입력 받았는지
    private bool _blueAirAfterDash = false; // 파랑 대시가 끝나고 아직 착지 전 (우클릭/스페이스로 낙하 가능)

    private bool _blueQTEActive = false;   // 파랑 대시 직후 QTE(낙하 입력 대기) 중 → 천장 붙기 보류
    private bool _blueQTEHitCeiling = false; // 이번 파랑 대시가 천장에 닿은 채 끝났는지 (QTE 종료 시 천장 붙기)

    /// <summary>파랑 칩 낙하 강타 진행 중 (PlayerMove에서 벽붙기 금지용)</summary>
    public bool IsBlueFalling => _blueFalling;
    /// <summary>파랑 대시 QTE 진행 중 (PlayerMove에서 천장 붙기 보류용)</summary>
    public bool IsBlueQTEActive => _blueQTEActive;

    // ── 초록 칩 내부 상태 ────────────────────
    private bool _greenDashing = false; // 초록 칩 대시 모션중
    private int  _greenComboStep = 0; // 초록 칩 대시 몇 번째 단계인지
    private bool _greenDashBuffered = false; // 초록 칩 대시 중 입력(버퍼 포함)

    // ── CTS ──────────────────────────────────
    private CancellationTokenSource _pinkDashCts;
    private CancellationTokenSource _redDashCts;
    private CancellationTokenSource _greenDashCts;
    private CancellationTokenSource _blueQTECts;
    private CancellationTokenSource _blueFallCts;

    // ── 참조 ─────────────────────────────────
    private PlayerState state;
    private PlayerMove playerMove;
    private Rigidbody2D rb;
    private Collider2D col;
    private CircleCollider2D circleCol;
    private PlayerAnimation ani;
    private Camera mainCamera;
    private CameraFollow cameraFollow;

    // ────────────────────────────────────────
    #region Unity 생명주기

    void Awake()
    {
        mainCamera = Camera.main;
        cameraFollow = mainCamera.transform.parent.GetComponent<CameraFollow>();
        state = GetComponent<PlayerState>();
        playerMove = GetComponent<PlayerMove>();
        // 대시 경로 라인은 쓰지 않음 → 프리팹에서 켜져 있어도 숨김
        var line = GetComponent<LineRenderer>();
        if (line != null) line.enabled = false;
        ani = GetComponent<PlayerAnimation>();
        col = GetComponent<Collider2D>();

        if (enemyLayer == 0)
            enemyLayer = LayerMask.GetMask("enemy");
        if (bulletLayer == 0)
            bulletLayer = LayerMask.GetMask("enemyBullet");
        combined = enemyLayer | bulletLayer;
        if (Ghost == null && ghostSprite == null)
        {
            Ghost = new GameObject("PlayerGhost");
            ghostSprite = Ghost.AddComponent<SpriteRenderer>();
        }
        if(ghostSprite == null)
            ghostSprite = Ghost.GetComponent<SpriteRenderer>();
        playerSprite = playerMove.SpriteRenderer;

        if (col is CircleCollider2D)
            circleCol = (CircleCollider2D)col;
    }

    void Start()
    {
        // Awake 이후 PlayerMove.Rb 접근이 안전
        rb = playerMove.Rb;
        Ghost.SetActive(false);
    }

    void Update()
    {
        if (UpdateDialogueState()) return;
        HandleDash();
    }

     void FixedUpdate()
    {
        if (UpdateDialogueState()) return;

        if (_blueFalling)
        {
            return;
        }

        if (state.isDashing)
        {
            if (_greenDashing) return;
            FixedUpdateDash();
            return;
        }
    }
    
    void CtsFree()
    {
        try
        {
            _pinkDashCts?.Cancel();
            _redDashCts?.Cancel();
            _greenDashCts?.Cancel();
            _blueQTECts?.Cancel();
            _blueFallCts?.Cancel();

            _pinkDashCts?.Dispose();
            _redDashCts?.Dispose();
            _greenDashCts?.Dispose();
            _blueQTECts?.Dispose();
            _blueFallCts?.Dispose();

            if (CustomTimeManager.Instance != null)
            {
                // 대시가 건 배율 요청만 해제 (ResetAll은 다른 시스템의 요청까지 지움)
                ReleaseBlueTimeScale();
                ReleaseRedTimeScale();
                CustomTimeManager.Instance.ResetHitstopMultiplier();
            }
        }
        finally
        {
            _pinkDashCts = null;
            _redDashCts = null;
            _greenDashCts = null;
            _blueQTECts = null;
            _blueFallCts = null;
            _blueQTEActive = false;
            _blueQTEHitCeiling = false;
        }
    }
    void OnDestroy()
    {
        CtsFree();
    }

    /// <summary>
    /// 이 컴포넌트가 파괴됐는지 (Unity null 비교).
    /// 씬 전환 시 OnDestroy에서 CTS를 취소해도 대시 루틴의 정리(finally)는 다음 프레임에 돌기 때문에,
    /// 그때는 rb·스프라이트 등이 이미 파괴돼 있음 → 정리 코드에서 이걸로 확인
    /// </summary>
    private bool IsDestroyed => this == null;

    // ── 대화 상태 ────────────────────────────
    private bool _inDialogue;

    /// <summary>대화 상태를 갱신하고, 대화 중이면 true. 진입하는 순간 진행 중인 대시를 끊는다.</summary>
    private bool UpdateDialogueState()
    {
        bool playing = (DialogueManager.Instance != null && DialogueManager.Instance.PlaybackCts != null)
                       || PlayerInputLock.IsLocked; // 외부 UI 잠금도 대화와 동일하게 처리
        if (playing && !_inDialogue)
            CancelAllDashes();
        _inDialogue = playing;
        return playing;
    }

    /// <summary>
    /// 진행 중인 모든 대시(핑크/빨강/초록/파랑)를 즉시 중단한다.
    /// 빨강 칩 녹화·재생은 각 루틴의 finally에서 물리·색상·타임스케일이 복구된다.
    /// </summary>
    public void CancelAllDashes()
    {
        // 파랑 QTE는 중력을 건드리지 않으므로 제외 (슬로우는 CtsFree에서 초기화)
        bool wasDashing = state.isDashing || _blueFalling || _greenDashing || _greenComboStep > 0;

        CtsFree(); // 모든 대시 CTS 취소 + 타임스케일 초기화

        state.dashBuffered = false;
        _blueDashSecondInput = false;
        _blueAirAfterDash = false;
        _greenDashBuffered = false;

        if (!wasDashing) return;

        // 대시가 0으로 만든 중력·카메라 등을 즉시 복구
        state.isDashing = false;
        _blueFalling = false;
        _greenDashing = false;
        _greenComboStep = 0;
        if (ani != null) ani.ResetCombo();

        state.NotifyDashStopped();
        playerMove.RestoreGravity();
        cameraFollow.SetCameraDumping(originalCameraDumping);
        rb.linearVelocity = Vector2.zero;
    }

    void OnDisable()
    {
        CtsFree();
    }

    #endregion
    // ────────────────────────────────────────
    #region 대쉬 – Update 입력

    void HandleDash()
    {
        // 빨강 칩 재생 중엔 모든 대시 입력 불가
        // (아래 분기 중 일부가 빨강 재생 확인보다 먼저 있어서 맨 앞에서 막음)
        if (state.isRedDashPlaying) return;

        // 벽 끝 자동 등반 중엔 입력 무시
        if (playerMove != null && playerMove.IsClimbing) return;

        if (_blueDashSecondInput) return;

        // ─── 파랑 칩: 대시가 끝난 뒤 착지 전이면 우클릭/스페이스 → 낙하 ───
        if (_blueAirAfterDash)
        {
            if (state.currentChip != PlayerChip.blue || state.isGrounded || state.isOnCeiling)
            {
                _blueAirAfterDash = false;
            }
            else if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Space))
            {
                TriggerBlueFall();
                return;
            }
        }

        if (Input.GetMouseButtonDown(1))
        {
            // ─── 파랑 칩: 대시 도중 재입력 ───
            if (state.currentChip == PlayerChip.blue && state.isDashing)
            {
                StopDash();
                TriggerBlueFall();
                return;
            }

            // ─── 초록 칩: 콤보 진행 중이면 다음 대쉬 입력으로 처리 ───
            if (state.currentChip == PlayerChip.green && (_greenDashing || _greenComboStep > 0))
            {
                _greenDashBuffered = true;
                return;
            }

            if (state.isRedDashRecording || state.isRedDashPlaying) return;

            // 대시 중 입력 → 버퍼
            if (state.isDashing)
            {
                playerMove.ResetWallState();
                ani.Dash();
                state.dashBuffered = true;
                return;
            }

            // 게이지 부족이면 모션·벽 상태 해제 없이 무시
            // (이전엔 게이지 확인 전에 ani.Dash()가 재생돼 공격 모션만 반복됐음)
            if (state.DashGauge < state.DashCost) return;

            playerMove.ResetWallState();
            // 파랑은 ExecuteBlueDash에서 상승 모션(isDash_Pink)을, 낙하 시작에서 낙섬 모션(isDash_Blue)을 따로 건다.
            // 게이지 부족으로 ExecuteBlueDash가 대시를 안 하면 모션도 나오지 않도록 여기서는 부르지 않음
            if (state.currentChip != PlayerChip.blue)
                ani.Dash();

            // ─── 칩별 분기 ───────────────────
            switch (state.currentChip)
            {
                case PlayerChip.red:
                    if (!state.isRedDashRecording && !state.isRedDashPlaying)
                        StartRedDash();
                    return;

                case PlayerChip.green:
                    // 초록: 3연 돌진 비동기 시작
                    StartGreenDash();
                    return;

                case PlayerChip.blue:
                    // 파랑: 대각선 방향으로만 대시
                    ExecuteBlueDash();
                    return;

                default:
                    // 핑크(기본): 기존 대시
                    ExecutePinkDash(GetMouseDirection());
                    return;
            }
        }
    }

    #endregion
    // ────────────────────────────────────────
    #region 핑크(기본) 대쉬
    private void ExecutePinkDash(Vector2 dir)
    {
        if (!state.TryUseDashGauge(state.DashCost)) return;
        if (state.isDashing) return;

        _pinkDashCts?.Cancel();
        _pinkDashCts?.Dispose();
        _pinkDashCts = new CancellationTokenSource();

        ExecuteDash(dir, _pinkDashCts).Forget();
    }


    private async UniTaskVoid ExecuteDash(Vector2 dir,CancellationTokenSource cts)
    {
        dashDirection = dir;

        await CustomTime.WaitForScaledSeconds(0.06f, state.category, cts);

        // 대기(0.06초) 동안 움직였을 수 있으므로 현재 위치 기준으로 목표 계산
        Vector2 origin = rb.position;
        dashTargetPosition = GetSlidingDashTarget(origin, ref dashDirection, dashRange);

        //if (state.TryUseDashGauge(state.DashCost))
        TriggerDash(origin);
    }

    void TriggerDash(Vector2 origin)
    {
        dashOrigin = origin;
        playerMove.SetFacingRight(dashDirection.x >= 0f);

        state.isGrounded = false;
        state.isOnCeiling = false;
        state.isTouchingLWall = false;
        state.isTouchingRWall = false;

        rb.gravityScale = 0f;
        cameraFollow.SetCameraDumping(cameraDumpingScale);

        dashHitEnemy = false;
        hitEnemiesInDash.Clear();
        ResetDashGaugeTargets();

        rb.linearVelocity = Vector2.zero;
        state.isDashing = true;
    }

    void StopDash()
    {
        state.isDashing = false;
        state.StartImmunity(0.06f);
        // 파랑: QTE가 끝날 때까지 천장 붙기 보류 (NotifyDashStopped → TryAttachAfterDash보다 먼저 세워야 함)
        bool isBlue = state.currentChip == PlayerChip.blue;
        if (isBlue) _blueQTEActive = true;
        state.NotifyDashStopped();
        playerMove.RestoreGravity();
        // 핑크: 대시가 한 물리 프레임에 끝나므로 낮은 댐핑을 잠깐 유지했다가 부드럽게 복구
        // 파랑(상승 대시): 낙하 시작(StartBlueFall)에서 다시 낮추므로 기존처럼 즉시 복구
        if (state.currentChip == PlayerChip.blue)
            cameraFollow.SetCameraDumping(originalCameraDumping);
        else
            cameraFollow.HoldThenRestoreDamping(cameraDumpingScale);

        if (!state.isOnCeiling && !state.isWallSliding)
            rb.linearVelocity = Vector2.up * 0.05f;
        if (isBlue)
        {
            // 천장에 닿은 채 끝났는지 기록 → QTE가 끝나면 그때 천장에 붙임
            _blueQTEHitCeiling = playerMove.CheckCeilingNow();
            // isGrounded는 PlayerMove(실행 순서상 뒤)가 갱신하므로 지금은 대시 전 값(땅이면 true)이 남아 있음.
            // 그대로 두면 다음 HandleDash가 "착지함"으로 보고 낙하 입력 창을 바로 닫아 버림 → 대시 직후는 공중으로 취급
            // (실제로 땅에 있으면 PlayerMove.CheckGround가 이번 프레임에 다시 true로 고침)
            state.isGrounded = false;
            _blueAirAfterDash = true;
            StartBlueQTE();
            return;

        }
        if (!_blueDashSecondInput && state.dashBuffered)
        {
            state.dashBuffered = false;
            _pinkDashCts?.Cancel();
            _pinkDashCts?.Dispose();
            _pinkDashCts = new CancellationTokenSource();
            ExecuteDash(GetMouseDirection(),_pinkDashCts).Forget();
        }
    }

    void FixedUpdateDash()
    {
        // MovePosition은 물리 스텝 뒤에 적용되고 Interpolate로 transform.position이 한 프레임 뒤처져
        // StopDash 직후 천장·벽 붙기 판정이 출발 위치에서 실행되므로 목표 위치로 즉시 반영한다.
        rb.position = dashTargetPosition;
        transform.position = dashTargetPosition;

        // 원래 위치 → 목표 위치 구간 전체를 한 번에 공격 판정
        SweepDashEnemies(dashOrigin, dashTargetPosition);
        
        // 이동·판정 완료, 즉시 종료
        StopDash();
    }

    void SweepDashEnemies(Vector2 from, Vector2 to)
    {
        Vector2 dir = to - from;
        float distance = dir.magnitude;

        // 제자리 대시(바로 아래 바닥 조준 등): 캐스트할 경로가 없으므로 몸 주변만 판정
        if (distance <= 0.001f)
        {
            Collider2D[] overlaps = col is CircleCollider2D c
                ? Physics2D.OverlapCircleAll(from, c.radius, combined)
                : Physics2D.OverlapBoxAll(from, attackBoxSize, 0f, combined);
            foreach (Collider2D o in overlaps)
            {
                if (o != null && !hitEnemiesInDash.Contains(o))
                    OnDashHitEnemy(o);
            }
            return;
        }

        dir /= distance;
        RaycastHit2D[] hits = null;

        if (col is BoxCollider2D boxCol)
        {
            Vector2 size = boxCol.size;
            hits = Physics2D.BoxCastAll(
               from, attackBoxSize, 0f, dir, distance, combined);
        }
        else if (col is CircleCollider2D circleCol)
        {
            float radius = circleCol.radius;
            hits = Physics2D.CircleCastAll(
                from, radius, dir, distance, combined);
        }

        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && !hitEnemiesInDash.Contains(hit.collider))
                OnDashHitEnemy(hit.collider);
        }
    }

    /// <summary>같은 적 판별용 오브젝트: 리지드바디가 있으면 그 오브젝트, 없으면 콜라이더 오브젝트 (적 하나에 콜라이더가 여러 개여도 하나로)</summary>
    static GameObject EnemyOwner(Collider2D col) =>
        col.attachedRigidbody != null ? col.attachedRigidbody.gameObject : col.gameObject;

    void OnDashHitEnemy(Collider2D hit)
    {
        if (hit == null) return;
        hitEnemiesInDash.Add(hit);

        var targets = hit.GetComponents<IDamageable>();
        bool wasDead = IsAnyDead(targets);
        // 게이지는 적(enemy 레이어)만. 탄환 등은 제외
        // 레이어는 데미지 전에 확인: 이번 타격으로 죽으면 EnemyState.Die(BUG-058)가 시체 레이어(Ignore Raycast)로 바꿔서
        // 데미지 뒤에 보면 적이 아닌 것으로 판정돼 처치 시 게이지가 전혀 차지 않았음
        bool isEnemy = ((1 << hit.gameObject.layer) & enemyLayer) != 0;

        float damage = state.damage * dashDamage;
        ApplyDamage(hit, damage);
        Debug.Log($"대쉬 공격 적중: {hit.name}");

        if (!wasDead && isEnemy)
        {
            GameObject owner = EnemyOwner(hit);
            // 타격: 이번 대쉬에서 이 적을 처음 맞혔을 때만
            if (_gaugeHitTargets.Add(owner))
                AddDashGaugeCapped(state.DashCost * gaugeOnHitRatio);
            // 처치: 이번 타격으로 죽었으면 추가 지급 (보스 본체는 죽지 않으므로 타격분만 → 무한 대쉬 불가)
            if (IsAnyDead(targets) && _gaugeKillTargets.Add(owner))
                AddDashGaugeCapped(state.DashCost * gaugeOnKillRatio);
        }

        if (!dashHitEnemy)
        {
            dashHitEnemy = true;
            HitstopManager.Instance.TriggerHitstop();
        }
    }

    // 이번 대쉬(초록은 콤보 전체, 파랑은 대시+강타)에서 게이지를 준 적 → 같은 적 중복 지급 방지
    private readonly HashSet<GameObject> _gaugeHitTargets = new();
    private readonly HashSet<GameObject> _gaugeKillTargets = new();

    // 이번 대쉬에서 이미 회복한 게이지 양. 대쉬 1회당 최대 회복량은 대쉬 1회 비용(DashCost)
    private float _gaugeGainedThisDash;

    void ResetDashGaugeTargets()
    {
        _gaugeHitTargets.Clear();
        _gaugeKillTargets.Clear();
        _gaugeGainedThisDash = 0f;
    }

    /// <summary>대쉬 1회에서 회복한 총량이 DashCost를 넘지 않도록 잘라서 지급</summary>
    void AddDashGaugeCapped(float amount)
    {
        float remaining = state.DashCost - _gaugeGainedThisDash;
        float gain = Mathf.Min(amount, remaining);
        if (gain <= 0f) return;
        _gaugeGainedThisDash += gain;
        state.AddDashGauge(gain);
    }

    static bool IsAnyDead(IDamageable[] targets)
    {
        if (targets == null) return false;
        foreach (var t in targets)
            if (t != null && t.IsDead) return true;
        return false;
    }
    #endregion
    // ────────────────────────────────────────
    #region 공통 유틸

    /// <summary>
    /// 몸(원형 콜라이더) 크기 그대로 CircleCast 해서, from(rb 위치)에서 dir로 distance만큼 갈 때
    /// 지형에 박히지 않고 실제로 도달할 수 있는 rb 위치를 반환한다.
    /// 중심에서 쏘는 얇은 Raycast는 몸 옆의 모서리를 못 보고 지나쳐 목표가 모서리 속에 잡히고,
    /// 물리 엔진이 겹침을 밀어내면서 플레이어가 위로 폭발적으로 튀어 오르던 문제의 원인이었음.
    /// </summary>
    private Vector2 GetBodyCastTarget(Vector2 from, Vector2 dir, float distance)
        => GetBodyCastTarget(from, dir, distance, out _);

    /// <summary>
    /// GetBodyCastTarget + 출발하자마자 막히는 경우 처리 (핑크·초록 공용).
    /// 예: 바닥을 밟은 채 아래 대각선으로 조준 → 거리 0이라 이동·공격 판정이 모두 없어짐.
    /// 막은 면을 따라 미끄러지는 방향으로 dir을 바꿔 다시 계산한다. 면과 거의 수직(바로 아래 등)이면 그대로 제자리.
    /// </summary>
    private Vector2 GetSlidingDashTarget(Vector2 from, ref Vector2 dir, float distance)
    {
        Vector2 target = GetBodyCastTarget(from, dir, distance, out RaycastHit2D blockHit);
        if (blockHit.collider == null || blockHit.distance >= SlideBlockDistance) return target;

        Vector2 slide = dir - Vector2.Dot(dir, blockHit.normal) * blockHit.normal;
        if (slide.sqrMagnitude <= MinSlideSqr) return target;

        dir = slide.normalized;
        return GetBodyCastTarget(from, dir, distance);
    }

    /// <param name="hit">경로를 막은 면 (없으면 collider == null)</param>
    private Vector2 GetBodyCastTarget(Vector2 from, Vector2 dir, float distance, out RaycastHit2D hit)
    {
        GetBodyCircle(out Vector2 bodyCenter, out float bodyRadius);
        Vector2 centerOffset = bodyCenter - rb.position;
        bodyCenter = from + centerOffset;

        hit = SolidPhysics.CircleCastBlocking(
            bodyCenter, bodyRadius, dir, distance, playerMove.GroundLayer);
        Vector2 targetCenter = hit.collider != null
            ? hit.centroid + hit.normal * BlueSkin
            : bodyCenter + dir * distance;
        return targetCenter - centerOffset;
    }

    /// <summary>현재 마우스 커서 방향의 normalized 벡터를 반환한다.</summary>
    private Vector2 GetMouseDirection()
    {
        Vector3 mouseScreenPos = Input.mousePosition;
        mouseScreenPos.z = -mainCamera.transform.position.z;
        Vector2 mouseWorldPos = mainCamera.ScreenToWorldPoint(mouseScreenPos);
        Vector2 dir = (mouseWorldPos - (Vector2)transform.position).normalized;
        return dir == Vector2.zero ? Vector2.right : dir;
    }

    /// <summary>대상 컴포넌트에 맞게 데미지를 전달한다.</summary>
    private void ApplyDamage(Collider2D target, float damage)
    {
        if (target == null) return;
        try
        {
            //target.gameObject.GetComponent<IDamageable>()?.TakeDamage(damage);
            var damaged = target.GetComponents<IDamageable>();
            if (damaged == null) return;
            else
            {
                foreach (IDamageable damageable in damaged)
                {
                    damageable.TakeDamage(damage);
                }
            }
        }
        catch (System.NullReferenceException ex)
        {
            Debug.LogError($"데미지 적용 중 오류: {ex.Message}");
        }
    }

    #endregion
    // ────────────────────────────────────────
    #region Gizmos

    void OnDrawGizmosSelected()
    {
        // 대쉬 박스 (벽 충돌 판정용)
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(transform.position, dashBoxSize);

        if (_blueFalling)
        {
            Gizmos.color = new Color(0f, 0.5f, 1f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, blueSlamRadius);
        }
    }

    #endregion
}
