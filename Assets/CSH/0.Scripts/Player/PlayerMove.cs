using Cysharp.Threading.Tasks;
using System.Threading;
using UnityEngine;
using DialogSystem.CinematicDialogue;

// Script Execution Order 설정 필요
// PlayerDash: -1  /  PlayerMove: 0
public class PlayerMove : MonoBehaviour
{
    // ── 이동 ─────────────────────────────────
    [Header("이동")]
    [SerializeField] private float moveSpeed = 10f;
    public float MoveSpeed { get => moveSpeed; set => moveSpeed = value; }
    private bool _lastFacingRight = true;

    private float runSpeed = 2f;
    public float RunSpeed { get { return runSpeed; } set { runSpeed = value; } }

    // ── 점프 ─────────────────────────────────
    [Header("점프")]
    [SerializeField] private float jumpForce = 8f;
    public float JumpForce { get => jumpForce; set => jumpForce = value; }
    [SerializeField] private LayerMask groundLayer;
    private LayerMask groundOnlyLayer;
    private LayerMask walkableLayer;

    // ── 고정 오프셋 감지 ────────────────────
    [Header("고정 오프셋 감지")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private Transform ceilingCheck;
    [SerializeField] private Vector2 groundCheckSize = new Vector2(0.44f, 0.1f);
    [SerializeField] private Vector2 ceilingCheckSize = new Vector2(0.44f, 0.1f);

    [Tooltip("발판에서 벗어난 뒤에도 점프를 허용하는 시간(초)")]
    [SerializeField] private float coyoteTime = 0.1f;
    private float _coyoteCounter;
    private float _jumpGroundLock;  // 점프 직후 아직 남아 있는 바닥 판정을 무시하는 시간
    private bool _inJump;           // 점프해서 떠 있는 중 (정점 중력 완화용)

    // 직전 FixedUpdate에서 스크립트가 넣은 상하 속도. 공중에서 이보다 커졌다면(중력은 줄이기만 하므로)
    // 모서리 충돌 해소로 물리 엔진이 밀어 올린 것 → 되돌린다. NaN = 이번엔 검사 안 함
    private float _airVelYGuard = float.NaN;

    // ── 낙하 ─────────────────────────────────
    [Header("낙하")]
    [SerializeField] private float maxFallSpeed = 15f;
    [Tooltip("점프 중 상하 속도가 이 값보다 작으면 정점으로 판정")]
    [SerializeField] private float apexSpeedThreshold = 1.5f;
    [Tooltip("정점에서의 중력 배율 (1 = 완화 없음)")]
    [SerializeField, Range(0f, 1f)] private float apexGravityMultiplier = 0.5f;

    // ── 벽타기 ───────────────────────────────
    [Header("벽타기")]
    [SerializeField] private Transform wallCheck;
    [SerializeField] private float wallCheckDistance = 0.52f;
    [Tooltip("wallCheck 기준 아래 보조 레이 높이 오프셋 (발~무릎 높이 벽 감지용, 음수 = 아래)")]
    [SerializeField] private float wallCheckLowOffset = -0.35f;
    [Tooltip("이 값보다 벽 법선 x 성분이 커야 벽으로 인정 (경사면 오인 방지)")]
    [SerializeField, Range(0f, 1f)] private float wallNormalMinX = 0.7f;
    [SerializeField] private float wallSlideSpeedUp = -15f;
    [SerializeField] private float wallSlideSpeedDown = 10f;
    [SerializeField] private float wallJumpForceX = 6f;
    [SerializeField] private float wallJumpForceY = 12f;
    [Tooltip("벽 오르기 중 벽에서 떨어질 때 남길 수 있는 최대 상승 속도 (솟구침 방지)")]
    [SerializeField] private float wallExitMaxUpSpeed = 4f;
    private bool _wasWallSliding;

    [Tooltip("왼쪽 벽: 꺼짐 = A(벽 쪽) 상승 / D 하강, 켜짐 = A 하강 / D 상승")]
    [SerializeField] private bool invertLeftWallAD = false;
    [Tooltip("오른쪽 벽: 꺼짐 = D(벽 쪽) 상승 / A 하강, 켜짐 = D 하강 / A 상승")]
    [SerializeField] private bool invertRightWallAD = false;
    public bool InvertLeftWallAD { get => invertLeftWallAD; set => invertLeftWallAD = value; }
    public bool InvertRightWallAD { get => invertRightWallAD; set => invertRightWallAD = value; }
    private bool _ceilingWallInvert; // 천장에서 벽으로 넘어온 벽타기 동안 A/D 반전

    [Tooltip("벽붙기 판정을 켜기 위해 스페이스바를 눌러야 하는 최소 시간")]
    [SerializeField] private float wallGrabHoldTime = 0.1f;
    [Tooltip("스페이스바를 뗀 뒤 벽붙기 판정이 유지되는 시간")]
    [SerializeField] private float wallGrabReleaseTime = 0.5f;
    private float _spaceHoldTimer;      // 스페이스바를 누르고 있는 시간
    private float _wallGrabReleaseTimer; // 뗀 뒤 남은 벽붙기 유지 시간
    private bool _wallGrabActive;        // 현재 벽붙기 판정 가능 여부

    [Tooltip("대시가 끝난 뒤 스페이스 홀드 없이 벽에 붙을 수 있는 시간")]
    [SerializeField] private float dashWallGrabTime = 0.1f;
    [Tooltip("대시 종료 지점에서 이 거리 안에 벽이 있으면 벽에 밀착시켜 붙임 (대시는 벽 앞에서 멈추므로)")]
    [SerializeField] private float dashWallSnapDistance = 1.2f;
    private float _dashWallGrabTimer;    // 대시 후 벽붙기 허용 남은 시간
    private bool _dashWallSnapPending;   // 대시 종료 직후 벽 밀착 시도 대기

    // ── 벽 끝 자동 등반 ──────────────────────
    [Header("벽 끝 자동 등반")]
    [SerializeField] private float _climbEdgeCheckDist = 0.6f; // 벽 상단 모서리 감지 레이 길이
    [SerializeField] private float _climbSpeed = 8f; // 등반 시 위로 올라가는 속도
    [SerializeField] private float _climbHorizSpeed = 8f; // 등반 시 옆으로 이동하는 속도
    [SerializeField] private float _climbHeight = 1.0f; // 등반 완료 목표 높이 (이 값만큼 올라가면 종료)

    // ── 천장 붙기 ────────────────────────────
    [Header("천장 붙기")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [EditorOnly, SerializeField] private Transform spriteTransform;

    // ── 내부 필드 ────────────────────────────
    private Rigidbody2D rb;
    private Collider2D bodyCollider;
    private float moveInput;
    private float verticalInput;

    private bool isTouchingCeiling;   // PlayerMove 전용 (외부에 불필요)
    private bool wasTouchingCeiling;
    
    private bool isWallSlideDown; // 벽 슬라이딩 중 아래 입력을 하는지 여부 (애니메이션 전환용)

    private bool isClimbing;
    private float climbTargetY;
    private float climbDirX;

    private float wallJumpTime = 0.1f;
    private float wallJumpCounter = 0f;
    private CancellationTokenSource wallJumpCts;

    private Vector3 normalSpriteScale;
    private Vector3 flipSpriteScale;

    private PlayerState state;
    private PlayerDash playerDash;
    private PlayerAnimation ani;

    // ── PlayerDash에서 필요한 공개 접근자 ───
    public Rigidbody2D Rb => rb;
    public LayerMask GroundLayer => walkableLayer;
    public SpriteRenderer SpriteRenderer => spriteRenderer;
    public Transform SpriteTransform => spriteTransform;
    /// <summary>벽 끝 자동 등반 중 (이 동안 플레이어 입력 무시)</summary>
    public bool IsClimbing => isClimbing;
    private float _dashCeilingGrabTimer; // 대시 후 천장붙기 허용 남은 시간

    void OnDashStopped()
    {
        // 대시는 한 물리 프레임에 끝날 수 있어, 땅에서 쌓인 코요테 시간을 여기서 비움 (대시 후 공중 점프 방지)
        _coyoteCounter = 0f;
        _inJump = false;

        // 대시로 천장·벽에 닿으면 스페이스 홀드 없이 바로 붙기
        _dashCeilingGrabTimer = dashWallGrabTime;
        _dashWallGrabTimer = dashWallGrabTime;
        _dashWallSnapPending = true;

        // 대시 종료 지점(rb.position)에서 즉시 천장·벽 판정 (보간 지연·중력 낙하 전에 바로 붙임)
        TryAttachAfterDash();
    }

    [Tooltip("옵션: true = 토글 방식, false = 홀드 방식. 바꾸면 옵션 저장값(PlayerPrefs)에도 반영된다")]
    [SerializeField] private bool _toggleRunMode;
    [Tooltip("토글 방식 달리기가 현재 켜져 있는지 (홀드 방식에선 항상 꺼짐)")]
    [SerializeField] private bool _runToggled; // 토글 방식 달리기가 켜져 있는지
    private bool _syncedToggleRunMode; // 마지막으로 RunSettings와 맞춘 값 (인스펙터 변경 감지용)

    // ────────────────────────────────────────
    #region Unity 생명주기
    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        state = GetComponent<PlayerState>();
        ani = GetComponent<PlayerAnimation>();
        playerDash = GetComponent<PlayerDash>();
        _toggleRunMode = _syncedToggleRunMode = RunSettings.ToggleRun; // 프리팹 직렬화 값이 옵션을 덮어쓰지 않도록

        var timeScaleReceiver = GetComponent<TimeScaleReceiver>();
        timeScaleReceiver._animator = ani.ani;
        timeScaleReceiver._rb = rb;

        rb.gravityScale = state.defaultGravityScale;

        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        normalSpriteScale = spriteTransform.localScale;
        flipSpriteScale = new Vector3(normalSpriteScale.x,-normalSpriteScale.y,normalSpriteScale.z);
        if(groundLayer == 0)
        {
            groundLayer = LayerMask.GetMask("ground");
        }
        LayerMask _default = LayerMask.GetMask("Default");
        groundOnlyLayer = LayerMask.GetMask("groundOnly") | _default;
        walkableLayer = groundLayer | groundOnlyLayer;
        state.OnDashStopped += OnDashStopped;
    }

    private void Update()
    {
        if (UpdateDialogueState()) return;

        moveInput = Input.GetAxis("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");

        CheckGround();
        CheckCeiling();
        CheckWall();

        // 빨강 칩 재생 중: 기록 경로만 따라가고 플레이어 행동(이동·점프·벽붙기·등반) 입력은 받지 않음
        // (지형 감지는 위에서 계속 갱신 → 착지 애니메이션 등은 유지)
        if (state.isRedDashPlaying)
        {
            moveInput = 0f;
            verticalInput = 0f;
            state.isPowerRun = false;
            _runToggled = false;
            _coyoteCounter = 0f;
            _inJump = false;
            return;
        }

        // 벽 끝 자동 등반 중: 플레이어 입력은 모두 무시하고 등반 완료 체크만
        if (isClimbing)
        {
            moveInput = 0f;
            verticalInput = 0f;
            _spaceHoldTimer = 0f;
            HandleClimbEdge();
            return;
        }

        HandlePowerRun();
        HandleCeilingAttach();
        HandleWallGrabInput();
        HandleDashWallGrab();
        HandleWallSlide();
        UpdateCoyoteTime();
        HandleJump();
        HandleClimbEdge();

        // 천장→벽, 대시→벽처럼 Update에서 상태가 바뀐 프레임에도 자세를 바로 맞춤
        // (FixedUpdate까지 기다리면 이전 자세가 한두 프레임 보여 튐)
        if (!state.isDashing && !isClimbing)
        {
            if (state.isWallSliding && !state.isWallJumping)
                UpdateWallSlideFacing(WallVerticalDir());
            RotateSprite();
        }
#if UNITY_EDITOR
        HandleGetDamage();
#endif
    }

    void FixedUpdate()
    {
        // 대화 중: 입력 없이 수평 정지, 중력만 작용 (공중이면 착지)
        if (UpdateDialogueState())
        {
            _airVelYGuard = float.NaN;
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        // 히트스탑 중: TimeScaleReceiver가 Rigidbody를 묶어 두고(속도 0) 끝나면 속도째 복원한다.
        // 이 동안 속도를 다시 쓰거나 튕김 방지 기준(_airVelYGuard)을 0 근처로 기록하면,
        // 복원된 점프 상승 속도를 "충돌로 튕긴 것"으로 보고 잘라 버려 상승이 되다 만다 → 아무것도 하지 않음
        if (CustomTimeManager.Instance != null && CustomTimeManager.Instance.IsHitstopActive)
        {
            _airVelYGuard = float.NaN;
            return;
        }

        bool skipAutoFlip = state.isAttacking || state.isDashing;

        if (!skipAutoFlip)
        {
            float velX = rb.linearVelocityX;
            if (Mathf.Abs(velX) >= 0.01f)
            {
                bool facingRight = velX > 0f;
                _lastFacingRight = facingRight;
                FlipXSprite(facingRight);
            }
        }

        // Dash / Tackle 중에는 PlayerDash가 물리를 전담
        if (state.isDashing || state.isRedDashPlaying)
        {
            _airVelYGuard = float.NaN;
            return;
        }

        // 등반 중에는 등반 물리만 처리
        if (isClimbing)
        {
            _airVelYGuard = float.NaN;
            ApplyClimbMovement();
            return;
        }

        ApplyMovement();
        ApplyWallSlide();
        _airVelYGuard = rb.linearVelocityY;
        RotateSprite(); // ApplyWallSlide가 갱신한 바라보는 방향을 같은 프레임에 반영
        ApplyAnimation();
    }

    #endregion

    // ────────────────────────────────────────
    #region 대화 상태

    private bool _inDialogue;

    // 대화 중이거나 외부 UI가 조작을 잠갔으면(PlayerInputLock) 같은 방식으로 정지
    private static bool IsDialoguePlaying =>
        (DialogueManager.Instance != null && DialogueManager.Instance.PlaybackCts != null)
        || PlayerInputLock.IsLocked;

    /// <summary>대화 상태를 갱신하고, 대화 중이면 true. 진입하는 순간 입력·물리를 초기화한다.</summary>
    private bool UpdateDialogueState()
    {
        bool playing = IsDialoguePlaying;
        if (playing && !_inDialogue)
            OnEnterDialogue();
        _inDialogue = playing;
        return playing;
    }

    private void OnEnterDialogue()
    {
        // 입력 초기화 (마지막 입력이 남아 계속 걷는 것 방지)
        moveInput = 0f;
        verticalInput = 0f;
        state.isPowerRun = false;
        _runToggled = false;
        _coyoteCounter = 0f;
        _inJump = false;

        // 물리 초기화 (벽등반·벽타기 상태와 중력은 유지)
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;

        ani.Run_off();
        ani.Power_Run_off();
    }

    #endregion

    // ────────────────────────────────────────
    #region 물리 체크
    // Rigidbody2D 보간(Interpolate)으로 transform.position이 한 물리 프레임 뒤처져 있어도
    // 물리 기준 위치(rb.position)로 감지 좌표를 계산한다.
    Vector2 CheckPos(Transform check) => rb.position + (Vector2)(check.position - transform.position);

    void CheckGround()
    {
        state.isGrounded = SolidPhysics.OverlapBox(CheckPos(groundCheck), groundCheckSize, 0f, walkableLayer);
    }

    void CheckCeiling()
    {
        isTouchingCeiling = SolidPhysics.OverlapBox(CheckPos(ceilingCheck), ceilingCheckSize, 0f, groundLayer);
        ani.IsGrounded();
    }
    void CheckWall()
    {
        // 기존 레이 + 발~무릎 높이 보조 레이. 둘 중 하나라도 벽이면 벽으로 판정
        Vector2 top = CheckPos(wallCheck);
        Vector2 low = top + Vector2.up * wallCheckLowOffset;

        state.isTouchingLWall = IsWallHit(top, Vector2.left) || IsWallHit(low, Vector2.left);
        state.isTouchingRWall = IsWallHit(top, Vector2.right) || IsWallHit(low, Vector2.right);
    }

    bool IsWallHit(Vector2 origin, Vector2 dir)
    {
        RaycastHit2D hit = SolidPhysics.Raycast(origin, dir, wallCheckDistance, groundLayer);
        // 경사면이 낮은 레이에 걸려 벽으로 오인되지 않도록 거의 수직인 면만 인정
        // distance 0 = 레이 시작점이 이미 콜라이더 안(바닥 속 등) → 벽 아님
        return hit.collider != null && hit.distance > 0f
            && Mathf.Abs(hit.normal.x) >= wallNormalMinX;
    }

    #endregion

    // ────────────────────────────────────────
    #region 이동

    private float _airRunMul = 1f; // 공중에서 유지할 달리기 속도 배율 (도약 순간 값)
    private bool _wantsRun;        // Shift 달리기 의도 (방향 입력과 무관, HandlePowerRun에서 갱신)

    /// <summary>
    /// 실제로 달리기 속도가 적용 중인지 (카메라 추적용).
    /// 땅·천장·벽타기: isPowerRun 그대로 / 공중: 도약 때 유지한 달리기 배율이 남아 있을 때만
    /// </summary>
    public bool IsRunSpeedActive =>
        IsInAir && !state.isWallSliding ? _airRunMul > 1f : state.isPowerRun;

    // 땅·천장 어디에도 서 있지 않음 (벽타기 중도 포함)
    bool IsInAir => !state.isGrounded && !state.isOnCeiling;
    // 달리기 중이면 RunSpeed, 아니면 1
    float PowerRunMul => state.isPowerRun ? RunSpeed : 1f;

    void ApplyMovement()
    {
        if (state.isWallJumping) return;
        bool inAir = IsInAir;
        // 벽타기·천장 붙기는 항상 소모. 달리기는 땅에서만 소모 (공중에서는 스태미나 소모 없음)
        bool runDrain = state.isPowerRun && moveInput != 0 && !inAir;
        if ((state.isWallSliding && !state.isGrounded) || state.isOnCeiling || runDrain)
        {
            float gaugeChange = CustomTime.ScaledFixedDeltaTime(state.category) * PowerRunMul;
            state.ModifyGauge(-gaugeChange);
        }
        else
        {
            state.ModifyGauge(CustomTime.ScaledFixedDeltaTime(state.category) * 5);
        }
        FlipYSprite(state.isOnCeiling);

        float scale = CustomTimeManager.Instance.PlayerTimeScale;
        float xMove = moveInput * moveSpeed * scale;

        // 공중에서는 벽 "쪽으로" 미는 이동만 막음 (마찰로 벽에 달라붙는 것 방지).
        // 벽 반대쪽 이동은 허용 → 발판 끝에서 떨어질 때 뒤쪽 벽(발판 옆면)에 걸려 흘러내리지 않음
        if (inAir)
        {
            if (state.isTouchingLWall && xMove < 0f) xMove = 0f;
            if (state.isTouchingRWall && xMove > 0f) xMove = 0f;
        }
        // 달리기 속도 배율: 땅·천장에서는 그대로. 공중에서는 도약 순간의 배율만 유지하고 새로 가속하지 않음
        //  - 달리다 점프/낙하 → 달리기 속도 유지
        //  - 공중에서 달리기 시작 → 가속 없음
        //  - 방향키를 놓았다 다시 눌러도 착지까지 유지 (isPowerRun은 방향 입력이 없으면 꺼지므로 Shift 의도로 판단)
        //  - 공중에서 Shift(달리기)를 끄면 배율을 잃고, 다시 켜도 착지 전까지 복구되지 않음
        float runMul;
        if (!inAir)
        {
            runMul = PowerRunMul;
            _airRunMul = runMul; // 도약 순간 값으로 쓰기 위해 매 프레임 기록
        }
        else
        {
            if (!_wantsRun || state.isExhausted) _airRunMul = 1f;
            runMul = _airRunMul;
        }
        rb.linearVelocity = new Vector2(xMove * runMul, NextVerticalSpeed());
    }

    /// <summary>
    /// 땅 판정 중 높이를 고정하는 상태 (중력·상하 속도 0).
    ///   - 입력 없이 가만히 서 있을 때
    ///   - 몸 중심이 발판 끝을 넘어가 원형 콜라이더가 모서리에 걸쳐 있을 때 (이동 중 포함)
    /// 모서리에서 원이 굴러 흘러내리지 않고, 땅 판정 박스가 발판을 완전히 벗어나는 순간 바로 떨어진다.
    /// 평지·경사면에서 이동 중일 때는 중심 아래에 땅이 있으므로 고정하지 않는다 (경사 내려가기 유지).
    /// </summary>
    bool IsRestingOnGround =>
        state.isGrounded && _jumpGroundLock <= 0f && !_inJump
        && rb.linearVelocityY <= 0.01f
        && !state.isWallSliding && !state.isOnCeiling && !state.isDashing
        && !IsBlueFalling && !isClimbing
        && (Mathf.Abs(moveInput) < 0.01f || IsOverLedgeEdge());

    // 몸 중심 바로 아래에 땅이 없으면 발판 모서리에 걸친 상태
    bool IsOverLedgeEdge()
    {
        if (bodyCollider == null) return false;
        Bounds b = bodyCollider.bounds;
        // 경사면에서도 닿도록 몸 높이 절반의 1.5배 + 여유
        float dist = b.extents.y * 1.5f + 0.05f;
        return !SolidPhysics.Raycast(b.center, Vector2.down, dist, walkableLayer);
    }

    // 낙하 가속, 점프 정점 중력 완화, 최대 낙하 속도
    float NextVerticalSpeed()
    {
        if (IsRestingOnGround) return 0f;

        float y = rb.linearVelocity.y;
        bool airborne = !state.isGrounded && !state.isOnCeiling && !state.isWallSliding && !IsBlueFalling;

        // 공중에서 모서리에 걸리면 원형 콜라이더가 밀려나며 위로 튕김(점프 중 살짝 솟음, 대시 후 급상승)
        // → 직전에 넣은 속도보다 위로 커진 만큼은 충돌로 생긴 것이므로 버림
        if (airborne && !float.IsNaN(_airVelYGuard) && y > _airVelYGuard + 0.01f)
            y = _airVelYGuard;

        if (airborne && _inJump && Mathf.Abs(y) < apexSpeedThreshold)
        {
            // 중력은 물리 엔진이 적용하므로 줄일 만큼만 되돌려 줌
            // (gravityScale은 HandleWallSlide가 매 프레임 복원하므로 직접 바꾸지 않음)
            y -= Physics2D.gravity.y * rb.gravityScale * (1f - apexGravityMultiplier) * Time.fixedDeltaTime;
        }
        else if (y < 0f)
        {
            y -= CustomTime.ScaledFixedDeltaTime(state.category) * 10;
        }

        return airborne ? Mathf.Max(y, -maxFallSpeed) : y;
    }
    /// <summary>
    /// 인스펙터에서 _toggleRunMode를 바꾸면 RunSettings에 저장하고,
    /// 옵션 UI 등에서 RunSettings가 바뀌면 인스펙터 값을 따라가게 한다.
    /// </summary>
    void SyncToggleRunMode()
    {
        if (_toggleRunMode != _syncedToggleRunMode)
        {
            RunSettings.ToggleRun = _toggleRunMode; // 인스펙터에서 변경됨
        }
        else
        {
            _toggleRunMode = RunSettings.ToggleRun; // 외부(옵션 UI)에서 변경됐을 수 있음
        }
        _syncedToggleRunMode = _toggleRunMode;
    }

    void HandlePowerRun()
    {
        bool wantsRun;
        SyncToggleRunMode();
        if (_toggleRunMode)
        {
            // 토글: Shift를 누를 때마다 전환. 멈춰도 유지되고, 탈진·사망 시 해제
            if (Input.GetKeyDown(KeyCode.LeftShift)) _runToggled = !_runToggled;
            if (state.isExhausted || state.isDead) _runToggled = false;
            wantsRun = _runToggled;
        }
        else
        {
            // 홀드: Shift를 누르는 동안만
            _runToggled = false;
            wantsRun = Input.GetKey(KeyCode.LeftShift);
        }
        _wantsRun = wantsRun;
        state.isPowerRun = wantsRun && (moveInput != 0 || verticalInput != 0) && !state.isExhausted;
    }

    void ApplyWallSlide()
    {
        if (!state.isWallSliding) return;
        // 벽 점프 직후엔 벽 점프 속도를 유지 (벽 오르기 속도로 덮어쓰면 그대로 하늘로 솟구침)
        if (state.isWallJumping) return;

        int dir = WallVerticalDir();
        UpdateWallSlideFacing(dir);

        float targetSlideSpeed = dir > 0 ? -wallSlideSpeedUp
                               : dir < 0 ? -wallSlideSpeedDown
                               : 0f;
        targetSlideSpeed *= PowerRunMul;

        rb.linearVelocity = new Vector2(rb.linearVelocity.x, targetSlideSpeed * (state.isPowerRun?1f:runSpeed));
    }

    // 벽타기 중 상하 입력 방향 (1 = 상승, -1 = 하강, 0 = 정지). 벽 방향별 A/D 반전 설정 반영
    int WallVerticalDir()
    {
        bool pressingTowardWall   = (state.isTouchingLWall && moveInput < -0.1f)
                                  ||(state.isTouchingRWall && moveInput >  0.1f);
        bool pressingAwayFromWall = (state.isTouchingLWall && moveInput >  0.1f)
                                  ||(state.isTouchingRWall && moveInput < -0.1f);

        bool invert = state.isTouchingLWall ? invertLeftWallAD : invertRightWallAD;
        if (_ceilingWallInvert)
            invert = !invert;
        bool pressingUp   = invert ? pressingAwayFromWall : pressingTowardWall;
        bool pressingDown = invert ? pressingTowardWall   : pressingAwayFromWall;

        if (verticalInput > 0 || pressingUp) return 1;
        if (verticalInput < 0 || pressingDown) return -1;
        return 0;
    }

    // 벽타기 중 스프라이트가 바라볼 방향 (하강 중이면 아래, 그 외엔 위)
    void UpdateWallSlideFacing(int dir)
    {
        isWallSlideDown = dir < 0 ? !state.isTouchingRWall : state.isTouchingRWall;
    }


    #endregion

    // ────────────────────────────────────────
    #region 벽타기

    // 스페이스바를 wallGrabHoldTime 이상 누른 순간부터 판정 ON,
    // 누르는 동안 유지, 뗀 뒤 wallGrabReleaseTime 동안 유지 후 OFF
    void HandleWallGrabInput()
    {
        float dt = CustomTime.ScaledDeltaTime(state.category);

        if (Input.GetKey(KeyCode.Space))
        {
            if (Input.GetKeyDown(KeyCode.Space))
                _spaceHoldTimer = 0f;
            _spaceHoldTimer += dt;

            if (_spaceHoldTimer >= wallGrabHoldTime)
            {
                _wallGrabActive = true;
                _wallGrabReleaseTimer = wallGrabReleaseTime;
            }
        }
        else
        {
            _spaceHoldTimer = 0f;
            if (_wallGrabActive)
            {
                _wallGrabReleaseTimer -= dt;
                if (_wallGrabReleaseTimer <= 0f)
                    _wallGrabActive = false;
            }
        }
    }

    // 대시 종료 후 dashWallGrabTime 동안 벽붙기 허용. 종료 직후 한 번, 대시 방향 앞의 벽에 밀착시킴
    void HandleDashWallGrab()
    {
        if (_dashWallGrabTimer <= 0f) return;

        // 연속 대시·천장 붙기·파랑 낙하 중이면 취소
        if (state.isDashing || state.isOnCeiling || IsBlueFalling)
        {
            _dashWallGrabTimer = 0f;
            _dashWallSnapPending = false;
            return;
        }

        _dashWallGrabTimer -= CustomTime.ScaledDeltaTime(state.category);

        if (_dashWallSnapPending)
        {
            _dashWallSnapPending = false;
            TrySnapToWall();
        }
    }

    // 대시 종료 직후 물리 위치(rb.position)에서 천장·벽을 즉시 판정해 붙인다.
    // Update까지 기다리면 보간·중력으로 천장/벽에서 떨어지거나 판정 창이 소모될 수 있다.
    void TryAttachAfterDash()
    {
        if (state.isDashing || IsBlueFalling || state.isExhausted) return;

        CheckCeiling();
        if (isTouchingCeiling && !IsBlueQTE) // 파랑 QTE 중엔 천장 붙기 보류 (QTE 종료 시 PlayerDash가 붙임)
        {
            AttachCeilingNow();
            return;
        }

        CheckWall();
        if (!state.isTouchingLWall && !state.isTouchingRWall && _dashWallSnapPending)
        {
            _dashWallSnapPending = false;
            TrySnapToWall();
        }

        if (state.isTouchingLWall || state.isTouchingRWall)
        {
            state.isWallSliding = true;
            _wasWallSliding = true;
            _dashWallGrabTimer = 0f;
            _dashWallSnapPending = false;
            rb.gravityScale = 0f;
            rb.linearVelocity = Vector2.zero;
        }
    }

    void TrySnapToWall()
    {
        if (state.isTouchingLWall || state.isTouchingRWall) return;

        Vector2 primaryDir = _lastFacingRight ? Vector2.right : Vector2.left;
        if (TrySnapToWallInDir(primaryDir)) return;
        TrySnapToWallInDir(-primaryDir);
    }

    bool TrySnapToWallInDir(Vector2 dir)
    {
        Vector2 top = CheckPos(wallCheck);
        Vector2 low = top + Vector2.up * wallCheckLowOffset;

        RaycastHit2D hit = SolidPhysics.Raycast(top, dir, dashWallSnapDistance, groundLayer);
        if (hit.collider == null || hit.distance <= 0f || Mathf.Abs(hit.normal.x) < wallNormalMinX)
            hit = SolidPhysics.Raycast(low, dir, dashWallSnapDistance, groundLayer);
        if (hit.collider == null || hit.distance <= 0f || Mathf.Abs(hit.normal.x) < wallNormalMinX)
            return false;

        // 콜라이더 반지름 안쪽으로 파고들지 않으면서 벽 감지 레이(wallCheckDistance) 안에 들어오는 거리까지 밀착
        float bodyRadius = bodyCollider != null ? bodyCollider.bounds.extents.x : 0f;
        float targetDist = Mathf.Max(bodyRadius + 0.01f, wallCheckDistance * 0.95f);
        float delta = hit.distance - targetDist;
        if (delta > 0f)
        {
            rb.position += dir * delta;
            transform.position += (Vector3)(dir * delta);
        }

        if (dir.x > 0f) state.isTouchingRWall = true;
        else state.isTouchingLWall = true;
        return true;
    }

    // 파랑 칩 낙하 강타 중에는 벽붙기 금지
    bool IsBlueFalling => playerDash != null && playerDash.IsBlueFalling;
    // 파랑 대시 QTE 중에는 천장 붙기 보류
    bool IsBlueQTE => playerDash != null && playerDash.IsBlueQTEActive;

    void HandleWallSlide()
    {
        // 천장에 붙은 상태에서 벽 쪽으로 이동하면 스페이스 홀드 없이 바로 벽타기로 전환
        bool ceilingToWall = state.isOnCeiling
            && ((state.isTouchingLWall && moveInput < -0.1f)
             || (state.isTouchingRWall && moveInput >  0.1f))
            && !state.isDashing && !IsBlueFalling && !state.isExhausted;
        if (ceilingToWall)
        {
            DetachFromCeiling();
            // 천장에서 벽으로 넘어간 경우, 이번 벽타기 동안 A/D 상승·하강 반전 (벽 쪽 키를 계속 누르면 하강)
            _ceilingWallInvert = true;
        }

        // 벽에 새로 붙는 순간만 스페이스 판정 창(_wallGrabActive)을 요구하고,
        // 이미 붙어 있는 상태는 기존 조건대로 유지
        state.isWallSliding =
            (_wallGrabActive || _wasWallSliding || ceilingToWall || _dashWallGrabTimer > 0f)
            && (state.isTouchingLWall || state.isTouchingRWall)
            //&& !state.isGrounded
            && !state.isOnCeiling
            && !state.isDashing
            && !IsBlueFalling
            && !state.isExhausted;
        if(state.isWallSliding)
        {
            _dashWallGrabTimer = 0f; // 붙었으면 대시 벽붙기 창 종료
            rb.gravityScale = 0f;
            if (verticalInput == 0 && moveInput == 0 && !state.isWallJumping)
            {
                rb.linearVelocityY = 0f;
            }
        }
        else
        {
            RestoreGravity();
            // 땅에 가만히 서 있으면 중력 끔 (원형 콜라이더가 모서리에서 천천히 미끄러져 떨어지는 것 방지)
            if (IsRestingOnGround)
                rb.gravityScale = 0f;

            // 벽 오르기(빠른 상승 속도) 중 벽에서 떨어지면 그 속도가 공중에 남아 솟구친다 → 상한 적용.
            // 벽 점프·자동 등반은 자체 속도를 쓰므로 제외
            if (_wasWallSliding && !state.isWallJumping && !isClimbing
                && rb.linearVelocityY > wallExitMaxUpSpeed)
            {
                rb.linearVelocityY = wallExitMaxUpSpeed;
            }
        }
        // 벽에서 떨어지면 천장→벽 반전 해제
        if (!state.isWallSliding)
            _ceilingWallInvert = false;
        _wasWallSliding = state.isWallSliding;
    }

    #endregion

    // ────────────────────────────────────────
    #region 벽 끝 자동 등반
    /// <summary>
    /// 벽 슬라이딩 중 벽 상단 모서리를 감지하면 자동으로 등반 시작.
    /// 감지 원리: 벽에 붙어 있는데(CheckWall) 머리 위 높이에서 벽 방향으로 쏜 Raycast가 비어 있으면 "모서리 발견".
    /// 허리 높이 벽 유무는 보지 않음 → 이미 허리보다 높이 올라와 벽이 발 쪽에만 걸려 있어도 등반
    /// </summary>
    void HandleClimbEdge()
    {
        // 등반 중이면 완료 체크만
        if (isClimbing)
        {
            if (rb.position.y >= climbTargetY || state.isGrounded)
                FinishClimb();
            return;
        }

        // 대쉬 중·파랑 낙하 중·벽 슬라이딩 아님(벽 터치 없음 포함) → 무시
        if (state.isDashing || IsBlueFalling || !state.isWallSliding) return;

        // 벽 위쪽으로 상승 입력 중일 때만 등반 (하강·정지·벽 반대쪽 입력으로는 오르지 않음)
        // WallVerticalDir: W 또는 벽 방향별 A/D 반전 설정까지 반영한 상승 방향
        if (WallVerticalDir() <= 0) return;

        float dirX = state.isTouchingRWall ? 1f : -1f;
        Vector2 origin = rb.position;

        // 머리 위(_climbEdgeCheckDist만큼) 높이에서 벽 방향으로 쏴서 벽이 없으면 모서리
        Vector2 topOrigin = origin + Vector2.up * _climbEdgeCheckDist;
        RaycastHit2D topHit = SolidPhysics.Raycast(
            topOrigin, new Vector2(dirX, 0f), wallCheckDistance + 0.1f, groundLayer);

        if (topHit.collider == null)
            StartClimb(dirX, origin.y + 0.5f);
    }

    void StartClimb(float dirX, float currentY)
    {
        isClimbing = true;
        climbDirX = dirX;
        climbTargetY = currentY + _climbHeight;

        // 등반 중 벽 슬라이딩 상태 해제
        state.isWallSliding = false;
        state.isWallJumping = false;

        rb.gravityScale = 0f; // 등반 중 중력 제거
    }

    void ApplyClimbMovement()
    {
        // 위로 + 벽 방향(벽 위로 올라가면서 살짝 앞으로)
        rb.linearVelocity = new Vector2(
            climbDirX * _climbHorizSpeed,
            _climbSpeed
        );
    }

    /// <summary>벽 끝 자동 등반을 이동 없이 즉시 취소한다 (빨강 칩 재생 시작 등)</summary>
    public void CancelClimb()
    {
        if (!isClimbing) return;
        isClimbing = false;
        RestoreGravity();
    }

    void FinishClimb()
    {
        isClimbing = false;

        rb.linearVelocity = new Vector2(climbDirX * _climbHorizSpeed, 0f);
        RestoreGravity();
    }


    #endregion
    
    // ────────────────────────────────────────
    #region 점프

    void UpdateCoyoteTime()
    {
        float dt = CustomTime.ScaledDeltaTime(state.category);
        if (_jumpGroundLock > 0f) _jumpGroundLock -= dt;

        bool grounded = state.isGrounded && _jumpGroundLock <= 0f;
        bool otherState = state.isDashing || IsBlueFalling || state.isOnCeiling || state.isWallSliding;

        if (grounded || otherState) _inJump = false;

        if (otherState) _coyoteCounter = 0f;
        else if (grounded) _coyoteCounter = coyoteTime;
        else if (_coyoteCounter > 0f) _coyoteCounter -= dt;
    }

    void HandleJump()
    {
        // 파랑 칩 내려찍기(스페이스)와 키가 겹치므로 낙하 중에는 점프 무시
        if (!Input.GetKeyDown(KeyCode.Space) || state.isDashing || IsBlueFalling) return;

        // 점프로 넣는 위쪽 속도는 정상 → 다음 FixedUpdate의 튕김 방지 검사에서 제외
        _airVelYGuard = float.NaN;

        // 천장 붙기 상태에서 Space → 분리 후 아래로
        if (state.isOnCeiling)
        {
            DetachFromCeiling();
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, -jumpForce);
            return;
        }

        if (state.isGrounded || _coyoteCounter > 0f)
        {
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
            _coyoteCounter = 0f;
            _jumpGroundLock = 0.1f;
            RestoreGravity(); // 서 있는 동안 꺼 둔 중력을 점프 즉시 복구
            _inJump = true;
        }
        else if (state.isWallSliding && wallJumpCounter <= 0f)
        {
            int wallJumpDirection = state.isTouchingLWall ? 1 : -1;
            rb.linearVelocity = new Vector2(
                wallJumpDirection * wallJumpForceX, wallJumpForceY);
            state.isWallJumping = true;
            _inJump = true;

            wallJumpCts?.Cancel();
            wallJumpCts = new CancellationTokenSource();
            StartWallJumpCooldown(wallJumpCts.Token).Forget();
        }
    }

    private async UniTaskVoid StartWallJumpCooldown(CancellationToken ct)
    {
        wallJumpCounter = wallJumpTime;
        await CustomTime.WaitForScaledSeconds(wallJumpTime, state.category, ct);
        wallJumpCounter = 0f;
        state.isWallJumping = false;
    }

    #endregion

    // ────────────────────────────────────────
    #region 천장 붙기

    void HandleCeilingAttach()
    {
        if (_dashCeilingGrabTimer > 0f)
            _dashCeilingGrabTimer -= CustomTime.ScaledDeltaTime(state.category);

        bool justTouchedCeiling = isTouchingCeiling && !wasTouchingCeiling;

        if (!state.isOnCeiling && !state.isExhausted && !IsBlueFalling && !IsBlueQTE
            && ((justTouchedCeiling && state.isDashing) || (isTouchingCeiling && _dashCeilingGrabTimer > 0f)))
        {
            AttachToCeiling();
        }

        if (state.isOnCeiling && (!isTouchingCeiling || state.isExhausted))
            DetachFromCeiling();

        wasTouchingCeiling = isTouchingCeiling;
    }

    /// <summary>물리 위치(rb.position) 기준으로 천장 감지를 즉시 갱신하고 결과를 반환</summary>
    public bool CheckCeilingNow()
    {
        CheckCeiling();
        return isTouchingCeiling;
    }

    /// <summary>천장에 즉시 붙이고 정지 (대시 종료 직후·파랑 QTE 종료 시). 천장에 닿아 있는지 확인한 뒤 호출</summary>
    public void AttachCeilingNow()
    {
        if (state.isExhausted) return;
        AttachToCeiling();
        wasTouchingCeiling = true;
        rb.linearVelocity = Vector2.zero;
    }

    void AttachToCeiling()
    {
        state.isOnCeiling = true;
        state.isWallSliding = false;
        _wasWallSliding = false;
        _dashCeilingGrabTimer = 0f;
        _dashWallGrabTimer = 0f;
        _dashWallSnapPending = false;
        RestoreGravity();
        FlipYSprite(true);
    }

    void DetachFromCeiling()
    {
        state.isOnCeiling = false;
        RestoreGravity();
        FlipYSprite(state.isOnCeiling);
    }

    #endregion

    // ────────────────────────────────────────
    #region 스프라이트 플립 및 회전

    // 스프라이트 플립
    void FlipXSprite(bool flipX)
    {
        if (spriteRenderer == null) return;

        // 벽 슬라이딩 중에는 이동 방향과 상관없이 스프라이트를 고정 (벽 방향으로 회전하기 때문)
        if(state.isWallSliding) return;

        spriteRenderer.flipX = flipX;
    }

    void FlipYSprite(bool flipY)
    {
        if (spriteRenderer == null) return;
        spriteTransform.localScale = flipY ? flipSpriteScale : normalSpriteScale;
    }

    // 스프라이트 벽 방향에 따른 회전
    void RotateSprite()
    {
        if (spriteRenderer == null) return;

        // 천장 상태에서는 localScale.y가 음수(FlipYSprite)라 회전 방향이 뒤집혀 보이므로 각도 부호를 반전
        float rotSign = state.isOnCeiling ? -1f : 1f;

        // 벽에 실제로 붙어 있을 때(또는 기존처럼 천장 상태일 때)만 벽 방향 회전
        // 땅에 서 있을 때는 벽에 붙어 있어도 회전하지 않음
        bool canRotateToWall = (state.isWallSliding && !state.isGrounded) || state.isOnCeiling;

        if (!canRotateToWall)
        {
            spriteTransform.rotation = Quaternion.Euler(0, 0, 0);
            if (!state.isOnCeiling)
                spriteRenderer.flipY = false;
            // 땅에서 벽에 붙은 상태: FlipXSprite가 벽타기 중엔 막히므로 여기서 벽 쪽을 바라보게 함
            if (state.isWallSliding)
                spriteRenderer.flipX = state.isTouchingRWall;
        }
        else if (state.isTouchingLWall && (!state.isGrounded || !state.isOnCeiling))
        {
            spriteTransform.rotation = Quaternion.Euler(0, 0, -90 * rotSign);
            // 천장에서는 벽 슬라이드가 아니므로 isWallSlideDown이 갱신되지 않음 → 이동 방향 기반 flipX 유지
            if (!state.isOnCeiling)
                spriteRenderer.flipX = isWallSlideDown;
        }
        else if (state.isTouchingRWall && (!state.isGrounded || !state.isOnCeiling))
        {
            spriteTransform.rotation = Quaternion.Euler(0, 0, 90 * rotSign);
            if (!state.isOnCeiling)
                spriteRenderer.flipX = isWallSlideDown;
        }
        else
        {
            spriteTransform.rotation = Quaternion.Euler(0, 0, 0);
            if (!state.isOnCeiling)
                spriteRenderer.flipY = false;
        }

        // 벽에 붙어 공격하는 동안은 위의 벽 방향 flipX 대신 공격(마우스) 방향을 바라보게 함
        if (state.isWallSliding && state.isAttacking)
            ApplyWallAttackFacing();
    }

    // ── 벽 공격 방향 ──
    private Vector2 _wallAttackDir;

    /// <summary>
    /// 공격 시작 시 PlayerCombat이 호출. 벽에 붙어 있으면 FlipXSprite가 막히므로
    /// 회전된 스프라이트 기준으로 공격 방향을 바라보도록 flipX를 직접 정한다.
    /// </summary>
    public void FaceAttackDirection(Vector2 dir)
    {
        _wallAttackDir = dir;
        if (state.isWallSliding) ApplyWallAttackFacing();
    }

    void ApplyWallAttackFacing()
    {
        if (spriteRenderer == null || spriteTransform == null) return;
        // flipX = true 일 때 스프라이트는 로컬 +x(spriteTransform.right)를 바라봄 (땅: 오른쪽 이동 → flipX true)
        float dot = Vector2.Dot(spriteTransform.right, _wallAttackDir);
        // 벽과 수직(벽 안쪽·바깥쪽)으로 조준하면 위아래 어느 쪽도 아니므로 현재 방향 유지
        if (Mathf.Abs(dot) < 0.01f) return;
        spriteRenderer.flipX = dot > 0f;
    }


    #endregion
    // ────────────────────────────────────────
    #region 애니메이션 이벤트

    void ApplyAnimation()
    {
        Ani_Run();
        // 일섬 애니메이션은 PlayerCombat에서 트리거하므로 여기서는 처리하지 않음
    }

    void Ani_Run()
    {
        if (!state.isWallSliding)
        {
            if (Mathf.Abs(moveInput) > 0f)
            {
                ani.Run_on();
                if (state.isPowerRun)
                    ani.Power_Run_on();
                else ani.Power_Run_off();
            }
            // 멈추면 달리기·파워런 둘 다 끈다
            // (A/D를 Shift보다 먼저 떼면 Power_Run_off가 호출되지 않아 모션이 고정되던 문제)
            if (Mathf.Abs(rb.linearVelocityX) <= 0.01)
            {
                ani.Run_off();
                ani.Power_Run_off();
            }
        }
        else if (verticalInput != 0f || moveInput != 0f)
        {
            ani.Run_on();
        }
        else
        {
            ani.Run_off();
            ani.Power_Run_off();
        }

        if (state.isAttacking)
        {
            ani.Run_off();
            ani.Power_Run_off();
        }
    }

    #endregion
    // ────────────────────────────────────────
    #region 공개 메서드 (PlayerDash에서 호출)

    // 벽타기 관련 상태를 초기화한다. Dash / Tackle 시작 시 호출
    public void ResetWallState()
    {
        state.isWallJumping = false;
        state.isWallSliding = false;
        wallJumpCounter = 0f;
        wallJumpCts?.Cancel();
    }

    // 중력 스케일을 현재 상태(벽/천장/일반)에 맞게 복원한다
    public void RestoreGravity()
    {
        if (state.isWallSliding)
            rb.gravityScale = 0f;
        else
            rb.gravityScale = state.isOnCeiling
                ? state.ceilingGravityScale
                : state.defaultGravityScale;
    }

#if UNITY_EDITOR
    // 디버그: P 키로 데미지 (에디터 전용)
    void HandleGetDamage()
    {
        if (Input.GetKeyDown(KeyCode.P))
            state.TakeDamage(0f);
    }
#endif
    // 벽(±90° 회전)·천장(상하 반전) 자세를 기본 자세로 되돌린다.
    // 대시 중엔 FixedUpdate가 RotateSprite를 건너뛰므로, 대시 시작 시 직접 호출해야 함
    public void ResetSpritePose()
    {
        if (spriteTransform == null) return;
        spriteTransform.rotation = Quaternion.identity;
        spriteTransform.localScale = normalSpriteScale;
    }
    public void SetFacingRight(bool facingRight)
    {
        _lastFacingRight = facingRight;
        FlipXSprite(facingRight);
    }
    #endregion

    // ────────────────────────────────────────
    #region Gizmos
    void OnDrawGizmosSelected()
    {
        if (groundCheck != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(groundCheck.position, groundCheckSize);
        }
        if (ceilingCheck != null)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireCube(ceilingCheck.position, ceilingCheckSize);
        }
        if (wallCheck != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawRay(wallCheck.position, Vector2.right * wallCheckDistance);
            Gizmos.DrawRay(wallCheck.position, Vector2.left * wallCheckDistance);
            // 발~무릎 보조 레이
            Gizmos.color = new Color(1f, 0.4f, 0.4f);
            Vector3 low = wallCheck.position + Vector3.up * wallCheckLowOffset;
            Gizmos.DrawRay(low, Vector2.right * wallCheckDistance);
            Gizmos.DrawRay(low, Vector2.left * wallCheckDistance);
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(wallCheck.position + Vector3.up * (-_climbEdgeCheckDist / 0.9f), Vector2.right * wallCheckDistance);
            Gizmos.color = Color.green;
            Gizmos.DrawRay(wallCheck.position + Vector3.up * (-_climbEdgeCheckDist / 0.9f), Vector2.left * wallCheckDistance);

            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(
                wallCheck.position + Vector3.up * _climbEdgeCheckDist,
                Vector2.right * wallCheckDistance);
            Gizmos.DrawRay(
                wallCheck.position + Vector3.up * _climbEdgeCheckDist,
                Vector2.left * wallCheckDistance);
        }
    }

    #endregion

    // ────────────────────────────────────────
    #region Lifecycle

    void OnDestroy()
    {
        state.OnDashStopped -= OnDashStopped;
        wallJumpCts?.Cancel();
        wallJumpCts?.Dispose();
    }

    #endregion
}
