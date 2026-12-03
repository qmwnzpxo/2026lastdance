using UnityEngine;
using System.Collections;

/// <summary>
/// 몸체 드론 - 지렁이 드론의 몸통 부분
/// 지휘자 드론을 따라가며 일정 거리를 유지
/// 지휘자 드론 파괴 시 흩어지며 랜덤 이동 후 총알 발사
/// </summary>
public class BodyDrone : MonoBehaviour, IDamageable
{
    // 개체별 난수 (빨강 칩 되감기 뒤 다시 소환돼도 같은 값이 나오게 보스 난수에서 이어받음)
    private UnMachine.Core.RewindableRandom _rng;
    private UnMachine.Core.RewindableRandom Rng => _rng ??= UnMachine.Boss.BossRandom.CreateChild();

    [Header("드론 스탯")]
    [SerializeField] private float droneHP = 30f;
    [SerializeField] private float followSpeed = 5f;
    [SerializeField] private float scatterSpeed = 3f;
    [SerializeField] private float followDistance = 1.5f;

    [Header("공격 설정")]
    [SerializeField] private float bulletDamage = 5f;
    [SerializeField] private float minFireInterval = 1f;
    [SerializeField] private float maxFireInterval = 3f;
    [SerializeField] private float scatterRange = 10f;

    [Header("참조 컴포넌트")]
    [SerializeField] private Transform player;
    [SerializeField] private BossController bossController;
    [SerializeField] private Rigidbody2D rb2d;
    [SerializeField] private Collider2D droneCollider;

    private float currentHP;
    private bool isDead = false;
    private bool isScattered = false;
    private ConductorDrone conductorDrone;
    private ConductorDrone _owner; // 머리가 죽어도 유지 (conductorDrone 은 흩어질 때 비움) — 파괴 알림용
    private const float ScatterMoveMarginSeconds = 0.5f; // 이동 제한 시간 여유 (예상 이동 시간에 더함)
    private int bodyIndex;
    private int totalBodyCount;
    private Coroutine fireCoroutine;
    private Coroutine scatterCoroutine;
    private Coroutine waveFireCoroutine;
    private bool isInitialized = false;

    private void Awake()
    {
        rb2d = GetComponent<Rigidbody2D>();
        droneCollider = GetComponent<Collider2D>();
        currentHP = droneHP;

        // 자동으로 Player 및 BossController 연결
        if (player == null)
        {
            GameObject pObj = GameObject.FindGameObjectWithTag("Player");
            if (pObj != null) player = pObj.transform;
        }
        if (bossController == null)
        {
            bossController = Object.FindAnyObjectByType<BossController>();
        }
    }

    /// <summary>
    /// 드론 초기화 (기본, totalBodyCount 미지정)
    /// </summary>
    public void Initialize(Transform playerTransform, BossController controller, ConductorDrone conductor, int index)
    {
        Initialize(playerTransform, controller, conductor, index, 0);
    }

    /// <summary>
    /// 드론 초기화 (파도 발사용 totalBodyCount 포함)
    /// </summary>
    public void Initialize(Transform playerTransform, BossController controller, ConductorDrone conductor, int index, int totalCount)
    {
        if (isInitialized) return;
        isInitialized = true;
        _rng = UnMachine.Boss.BossRandom.CreateChild();

        if (playerTransform != null) player = playerTransform;
        if (controller != null) bossController = controller;
        conductorDrone = conductor;
        _owner = conductor;
        bodyIndex = index;
        totalBodyCount = totalCount;
        currentHP = droneHP;
        isDead = false;
        isScattered = false;

        // 시작 시 머리 드론(Conductor)의 위치(보스 좌표)로 순간이동하여 같은 자리에서 출발하게 함
        if (conductorDrone != null)
        {
            transform.position = conductorDrone.transform.position;
        }

        // 콜라이더 활성화

        if (droneCollider != null)
        {
            droneCollider.enabled = true;
        }

        // 지휘자 드론 따라가기 + 파도 발사 동시 시작
        StartCoroutine(FollowConductor());
        if (totalBodyCount > 0)
        {
            waveFireCoroutine = StartCoroutine(WaveFireCoroutine());
        }
    }

    /// <summary>
    /// 지휘자 드론 따라가기
    /// </summary>
    private IEnumerator FollowConductor()
    {
        // 머리로부터의 추적 인덱스 간격 (각 세그먼트 간의 포인트 간격)
        // bodyIndex가 1부터 시작하므로, 첫 번째는 8번째 이전 포인트, 두 번째는 16번째...
        int pointIndex = bodyIndex * 8; 

        while (!isDead && !isScattered && conductorDrone != null)
        {
            var history = conductorDrone.GetPathHistory();

            if (history != null && history.Count > pointIndex)
            {
                Vector3 targetPosition = history[pointIndex];

                // 헤드의 속도보다 너무 느리면 꼬리가 점점 뒤처지므로, 헤드 속도보다 항상 충분히 빠르게 따라가도록 보정
                float speedLimit = Mathf.Max(followSpeed, conductorDrone.GetMoveSpeed() * 1.5f);
                transform.position = Vector3.MoveTowards(transform.position, targetPosition, speedLimit * UnMachine.Boss.BossTime.DeltaTime);
            }
            else
            {
                // 기록이 아직 없을 때는 지휘자 드론의 현재 위치를 바로 추적
                Vector3 targetPosition = conductorDrone.GetCurrentPosition();
                transform.position = Vector3.MoveTowards(transform.position, targetPosition, followSpeed * UnMachine.Boss.BossTime.DeltaTime);
            }

            yield return null;
        }
    }

    /// <summary>
    /// 지휘자 드론 사망 시 호출
    /// </summary>
    public void OnConductorDeath()
    {
        if (isScattered || isDead)
            return;

        isScattered = true;
        conductorDrone = null;

        // 파도 발사 코루틴 중지
        if (waveFireCoroutine != null)
        {
            StopCoroutine(waveFireCoroutine);
            waveFireCoroutine = null;
        }

        // 따라가기 코루틴 중지
        StopAllCoroutines();

        // 흩어지기 동작 시작
        scatterCoroutine = StartCoroutine(ScatterBehavior());
    }

    /// <summary>
    /// 흩어지기 동작
    /// </summary>
    private IEnumerator ScatterBehavior()
    {
        // 플레이어 주변 랜덤 위치로 이동
        if (player != null)
        {
            Vector3 randomOffset = new Vector3(
                Rng.RangeLikeUnity(-scatterRange, scatterRange),
                Rng.RangeLikeUnity(-scatterRange, scatterRange),
                0f
            );
            Vector3 scatterTarget = player.position + randomOffset;
            // Y축 최소 -3f ~ 최대 9f 범위 Clamp 제한
            scatterTarget.y = Mathf.Clamp(scatterTarget.y, -3f, 9f);



            // 랜덤 위치로 이동
            yield return MoveToScatterTarget(scatterTarget);
        }

        // 총알 발사 후 이동 반복
        fireCoroutine = StartCoroutine(ScatterFireAndMove());
    }

    /// <summary>
    /// 흩어진 상태에서 총알 발사 후 이동
    /// </summary>
    /// <param name="firstDelay">첫 발사 전 대기 (빨강 칩 되감기 직후 바로 쏘지 않게).</param>
    private IEnumerator ScatterFireAndMove(float firstDelay = 0f)
    {
        if (firstDelay > 0f)
            yield return UnMachine.Boss.BossTime.Wait(firstDelay);

        while (!isDead)
        {
            // 총알 발사
            FireBullet();

            // 랜덤 대기 시간 (1~3초)
            float waitTime = Rng.RangeLikeUnity(minFireInterval, maxFireInterval);
            yield return UnMachine.Boss.BossTime.Wait(waitTime);

            // 새로운 랜덤 위치로 이동
            if (player != null)
            {
                Vector3 randomOffset = new Vector3(
                    Rng.RangeLikeUnity(-scatterRange, scatterRange),
                    Rng.RangeLikeUnity(-scatterRange, scatterRange),
                    0f
                );
                Vector3 newTarget = player.position + randomOffset;
                // Y축 최소 -3f ~ 최대 9f 범위 Clamp 제한
                newTarget.y = Mathf.Clamp(newTarget.y, -3f, 9f);



                yield return MoveToScatterTarget(newTarget);
            }
        }
    }

    /// <summary>
    /// 흩어진 상태의 이동. 목표가 벽 밖이면 도달할 수 없으므로, 막힘 없이 갈 때 걸릴 시간 + 여유가 지나면
    /// 그 자리에서 멈추고 다음 행동(사격)으로 넘어간다.
    /// </summary>
    private IEnumerator MoveToScatterTarget(Vector3 target)
    {
        float expectedSeconds = scatterSpeed > 0f
            ? Vector2.Distance(transform.position, target) / scatterSpeed
            : 0f;
        float limitSeconds = expectedSeconds + ScatterMoveMarginSeconds;
        float elapsed = 0f;

        while (Vector2.Distance(transform.position, target) > 0.5f && !isDead && elapsed < limitSeconds)
        {
            // x·y 만: 루트 z 가 0 이 아니면 정규화에 z 가 섞여 속도가 줄어든다
            Vector2 direction = ((Vector2)target - (Vector2)transform.position).normalized;
            if (rb2d != null)
            {
                rb2d.linearVelocity = direction * (scatterSpeed * UnMachine.Boss.BossTime.Scale);
            }

            elapsed += UnMachine.Boss.BossTime.DeltaTime;
            yield return null;
        }

        // 속도 정지
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
        }
    }

    /// <summary>
    /// 파도 총알 발사 (지휘자 추적 중 순차 발사 — 스케일 성장 없음)
    /// </summary>
    private void FireWaveBullet()
    {
        if (bossController == null || player == null)
            return;

        GameObject bullet = bossController.GetBulletFromPool();
        if (bullet == null)
            return;

        bullet.transform.position = transform.position;
        Vector3 direction = (player.position - transform.position).normalized;

        BossProjectile projectile = bullet.GetComponent<BossProjectile>();
        if (projectile != null)
        {
            // 스케일 성장 없이 일반 발사
            projectile.Initialize(direction, bulletDamage, bossController);
        }
    }

    /// <summary>
    /// 파도 발사 코루틴 — bodyIndex 순서(낮을수록 머리에 가까움)에 따라
    /// 0.5초씩 초기 딜레이를 두고 totalBodyCount * 0.5초 주기로 반복 발사
    /// </summary>
    private IEnumerator WaveFireCoroutine()
    {
        // 머리와의 거리 순서 기반 초기 딜레이 (bodyIndex 1 = 0초, 2 = 0.5초, ...)
        float initialDelay = (bodyIndex - 1) * 0.5f;
        yield return UnMachine.Boss.BossTime.Wait(initialDelay);

        float period = Mathf.Max(totalBodyCount * 0.5f, 0.5f);

        while (!isDead && !isScattered)
        {
            FireWaveBullet();
            yield return UnMachine.Boss.BossTime.Wait(period);
        }
    }

    /// <summary>
    /// 총알 발사 (흩어진 후 사용 — 스케일 성장)
    /// </summary>
    private void FireBullet()
    {
        if (bossController == null || player == null)
            return;

        // 총알 오브젝트 풀에서 가져오기
        GameObject bullet = bossController.GetBulletFromPool();
        if (bullet == null)
            return;

        // 발사 위치 설정
        bullet.transform.position = transform.position;

        // 플레이어 방향 계산
        Vector3 direction = (player.position - transform.position).normalized;

        // 총알 스크립트 설정 (플레이어 방향 + 스케일 성장, 기본 배율 적용)
        BossProjectile projectile = bullet.GetComponent<BossProjectile>();
        if (projectile != null)
        {
            projectile.InitializeGrowing(direction, bulletDamage, bossController);
        }


    }

    // ── 빨강 칩(레드대시) 되감기 ─────────────────────────────

    /// <summary>빨강 칩 되감기용 몸체 상태 사본.</summary>
    public readonly struct RewindState
    {
        internal RewindState(bool isAlive, float hp, Vector3 position, bool isScattered, ulong randomState)
        {
            IsAlive = isAlive;
            Hp = hp;
            Position = position;
            IsScattered = isScattered;
            RandomState = randomState;
        }

        internal bool IsAlive { get; }
        internal float Hp { get; }
        internal Vector3 Position { get; }
        internal bool IsScattered { get; }
        internal ulong RandomState { get; }
    }

    /// <summary>현재 상태를 저장한다 (빨강 칩 기록 시작).</summary>
    public RewindState CaptureRewind()
    {
        return new RewindState(gameObject.activeSelf && !isDead, currentHP, transform.position, isScattered, Rng.State);
    }

    /// <summary>
    /// 저장 상태로 되돌린다 (빨강 칩 재생 시작): 부서졌으면 꺼 두고, 살아 있었으면 HP·위치를 되돌려 따라가기(머리 살아 있음)
    /// 또는 흩어진 사격을 다시 시작한다. 흩어진 사격은 첫 발 전에 최소 간격만큼 기다린다.
    /// </summary>
    /// <param name="owner">이 몸체의 머리.</param>
    /// <param name="isConductorAlive">되돌린 머리가 살아 있는지 (죽었으면 흩어진 상태로).</param>
    public void RestoreRewind(in RewindState state, ConductorDrone owner, bool isConductorAlive)
    {
        StopAllCoroutines();
        fireCoroutine = null;
        scatterCoroutine = null;
        waveFireCoroutine = null;
        if (rb2d != null)
            rb2d.linearVelocity = Vector2.zero;

        if (!state.IsAlive)
        {
            isDead = true;
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true); // 코루틴 시작 전에 켠다
        isInitialized = true;
        isDead = false;
        currentHP = state.Hp;
        _owner = owner;
        isScattered = state.IsScattered || !isConductorAlive;
        conductorDrone = isScattered ? null : owner;
        transform.position = state.Position;
        Rng.State = state.RandomState;
        if (droneCollider != null)
            droneCollider.enabled = true;

        if (isScattered)
        {
            fireCoroutine = StartCoroutine(ScatterFireAndMove(minFireInterval));
            return;
        }

        StartCoroutine(FollowConductor());
        if (totalBodyCount > 0)
            waveFireCoroutine = StartCoroutine(WaveFireCoroutine());
    }

    /// <summary>
    /// 피격 처리
    /// </summary>
    public bool IsDead => isDead;

    public void TakeDamage(float damage)
    {
        if (isDead)
            return;

        currentHP -= damage;

        if (currentHP <= 0)
        {
            Die();
        }
    }

    /// <summary>
    /// 사망 처리
    /// </summary>
    private void Die()
    {
        isDead = true;

        // 파도 발사 코루틴 개별 중지
        if (waveFireCoroutine != null)
        {
            StopCoroutine(waveFireCoroutine);
            waveFireCoroutine = null;
        }

        // 코루틴 중지
        StopAllCoroutines();

        // 사망 이펙트 (필요시 추가)
        gameObject.SetActive(false);

        // 머리까지 모두 부서졌으면 드론 등록 해제 (꺼진 뒤에 호출해야 남은 수에 자신이 안 잡힘)
        if (_owner != null)
        {
            _owner.NotifyMemberDestroyed();
        }
    }

    private void OnDisable()
    {
        // 속도 정지
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
        }

        StopAllCoroutines();
        isInitialized = false; // 풀 재사용을 위해 초기화 플래그 리셋
    }

    private void Update()
    {
        if (isScattered)
        {
            // 플레이어를 바라보게 만듦 (좌우 스케일 반전)
            if (player != null)
            {
                float dirX = player.position.x - transform.position.x;
                if (Mathf.Abs(dirX) > 0.1f)
                {
                    Vector3 scale = transform.localScale;
                    float absX = Mathf.Abs(scale.x);
                    scale.x = dirX > 0f ? absX : -absX;
                    transform.localScale = scale;
                }
            }

            // Y축 최소값 -3f 및 최대값 9f 한계 설정 (관성 뚫고 나감 방지)
            float clampedY = Mathf.Clamp(transform.position.y, -3f, 9f);
            if (transform.position.y != clampedY)
            {
                transform.position = new Vector3(transform.position.x, clampedY, transform.position.z);
                if (rb2d != null)
                {
                    if (transform.position.y <= -3f && rb2d.linearVelocity.y < 0f)
                    {
                        rb2d.linearVelocity = new Vector2(rb2d.linearVelocity.x, 0f);
                    }
                    else if (transform.position.y >= 9f && rb2d.linearVelocity.y > 0f)
                    {
                        rb2d.linearVelocity = new Vector2(rb2d.linearVelocity.x, 0f);
                    }
                }
            }
        }
    }


    /// <summary>
    /// 흩어진 상태에서 "Wall" 또는 "Ground" 태그 오브젝트를 관통하지 못하도록 제어
    /// </summary>
    private void OnTriggerStay2D(Collider2D other)
    {
        if (isScattered && !isDead && (other.CompareTag("Wall") || other.CompareTag("Ground")))
        {
            // 가장 가까운 콜라이더 경계선 좌표 계산
            Vector2 closestPoint = other.ClosestPoint(transform.position);
            Vector2 pushDir = ((Vector2)transform.position - closestPoint);

            // 완전히 겹쳐서 방향을 잡기 힘든 경우 위로 밀어냄
            if (pushDir.sqrMagnitude < 0.001f)
            {
                pushDir = Vector2.up;
            }
            else
            {
                pushDir.Normalize();
            }

            // 콜라이더 바깥 방향으로 약간 밀어내기 (관통 방지)
            transform.position += (Vector3)(pushDir * 0.1f);

            // 벽/바닥을 뚫고 들어가려는 속도 성분 상쇄 (슬라이딩 이동 구현)
            if (rb2d != null)
            {
                float dot = Vector2.Dot(rb2d.linearVelocity, pushDir);
                if (dot < 0f)
                {
                    rb2d.linearVelocity -= dot * pushDir;
                }
            }
        }
    }
}


