using UnityEngine;

/// <summary>
/// 보스 투사체 스크립트 - 총알 및 대포탄 오브젝트 공통 스크립트
/// 오브젝트 풀 반환 기능 포함
/// </summary>
public class BossProjectile : MonoBehaviour
{
    [Header("투사체 설정")]
    [SerializeField] private float bulletSpeed = 15f;
    [SerializeField] private float cannonballSpeed = 10f;
    [SerializeField] private float lifetime = 5f;

    [Header("충격파 설정")]
    [SerializeField] private GameObject shockwaveEffect;
    [SerializeField] private float shockwaveRange = 3f;

    [Header("스케일 성장 설정 (드론 총알)")]
    [SerializeField] private float initialScale = 5f;
    [SerializeField] private float maxScale = 10f;
    [SerializeField] private float growthRate = 0.4f;

    private const float MinTimeScale = 0.001f; // 완전 정지(0)면 속도를 되살릴 수 없어 하한을 둔다

    private Rigidbody2D rb2d;
    private BossController bossController;
    private float damage;
    private float explosionRange;
    private bool isCannonball = false;
    private bool isBounceBlastPellet = false;
    private bool isAirBurstPellet = false;
    private bool isGrowing = false;
    private float currentScale;
    private float currentLifetime;
    private Vector3 moveDirection = Vector3.zero; // 이동 방향 저장 (rb2d 폴백용)
    private float facingDirectionX = 1f;          // 이미지 좌우 반전 상태 캐싱용 (-1 또는 1)
    private float instanceMaxScale;               // 배율이 적용된 개별 최대 크기
    private float instanceGrowthRate;             // 배율이 적용된 개별 성장 속도
    private float _appliedTimeScale = 1f;         // 지금 속도·중력에 반영돼 있는 적 배율
    private float _baseGravityScale;              // 배율 적용 전 중력

    private void Awake()
    {
        rb2d = GetComponent<Rigidbody2D>();
    }



    private void OnEnable()
    {
        ResetTimeScale();
        currentLifetime = lifetime;
    }

    private void FixedUpdate()
    {
        ApplyTimeScale();
    }

    /// <summary>
    /// 적 배율이 바뀐 만큼 속도(배율)와 중력(배율²)을 바꾼다 → 직선탄·포물선탄 모두 같은 궤적을 느리게 난다.
    /// </summary>
    private void ApplyTimeScale()
    {
        if (rb2d == null)
            return;

        float scale = Mathf.Max(MinTimeScale, UnMachine.Boss.BossTime.Scale);
        if (Mathf.Approximately(scale, _appliedTimeScale))
            return;

        rb2d.linearVelocity *= scale / _appliedTimeScale;
        rb2d.gravityScale = _baseGravityScale * scale * scale;
        _appliedTimeScale = scale;
    }

    /// <summary>초기화에서 원래 속도·중력을 정한 뒤 호출. 배율은 다음 물리 프레임 전에 반영된다.</summary>
    private void ResetTimeScale()
    {
        _appliedTimeScale = 1f;
        _baseGravityScale = rb2d != null ? rb2d.gravityScale : 0f;
    }

    private void Update()
    {
        // 수명 감소
        currentLifetime -= UnMachine.Boss.BossTime.DeltaTime;
        if (currentLifetime <= 0f)
        {
            ReturnToPool();
            return;
        }

        // rb2d가 없거나 Kinematic인 경우 transform으로 직접 이동 (폴백)
        // 포물선 탄도/파편은 각자의 물리 처리를 사용하므로 제외
        if (moveDirection != Vector3.zero && !isCannonball && !isBounceBlastPellet)
        {
            if (rb2d == null || rb2d.isKinematic)
            {
                transform.position += moveDirection * bulletSpeed * UnMachine.Boss.BossTime.DeltaTime;
            }
        }

        // 스케일 성장 (드론 총알 전용)
        if (isGrowing && currentScale < instanceMaxScale)
        {
            currentScale += instanceGrowthRate * UnMachine.Boss.BossTime.DeltaTime;
            currentScale = Mathf.Min(currentScale, instanceMaxScale);
            transform.localScale = new Vector3(facingDirectionX * currentScale, currentScale, currentScale);
        }


    }

    /// <summary>
    /// 발사 시 1회 플레이어 방향으로 좌우 방향 전환 (HowitzerCannonball과 동일 방식)
    /// Initialize() 이후에 호출해야 localScale 덮어쓰기 방지 가능
    /// </summary>
    public void SetFacingToPlayer(Transform player)
    {
        if (player == null) return;

        float dirX = player.position.x - transform.position.x;
        facingDirectionX = dirX >= 0f ? -1f : 1f;

        Vector3 scale = transform.localScale;
        float absX = Mathf.Abs(scale.x);
        scale.x = facingDirectionX * absX;
        transform.localScale = scale;
    }


    /// <summary>
    /// 일반 총알 초기화
    /// </summary>
    public void Initialize(Vector3 direction, float projectileDamage, BossController controller)
    {
        isCannonball = false;
        isBounceBlastPellet = false;
        isGrowing = false;
        damage = projectileDamage;
        bossController = controller;
        moveDirection = direction; // 이동 방향 저장 (폴백 이동용)

        // 방향 저장 및 스케일 초기화
        facingDirectionX = direction.x >= 0f ? -1f : 1f;
        transform.localScale = new Vector3(facingDirectionX * 5f, 5f, 5f);
        ApplyAimRotation(direction);

        if (rb2d != null)
        {
            // 총알은 중력 영향을 받지 않음
            rb2d.gravityScale = 0f;
            rb2d.linearVelocity = direction * bulletSpeed;
        }

        ResetTimeScale();
        currentLifetime = lifetime;
    }



    /// <summary>
    /// 드론 총알 초기화 (플레이어 방향 + 스케일 성장)
    /// </summary>
    public void InitializeGrowing(Vector3 direction, float projectileDamage, BossController controller, float scaleMultiplier = 1f)
    {
        isCannonball = false;
        isBounceBlastPellet = false;
        isGrowing = true;
        damage = projectileDamage;
        bossController = controller;
        moveDirection = direction.normalized; // 플레이어 방향 저장

        // 방향 저장 및 스케일 초기화 (배율 반영)
        facingDirectionX = direction.x >= 0f ? -1f : 1f;
        currentScale = initialScale * scaleMultiplier;
        instanceMaxScale = maxScale * scaleMultiplier;
        instanceGrowthRate = growthRate * scaleMultiplier;
        transform.localScale = new Vector3(facingDirectionX * currentScale, currentScale, currentScale);
        ApplyAimRotation(direction);

        if (rb2d != null)
        {
            rb2d.gravityScale = 0f;
            rb2d.linearVelocity = direction.normalized * bulletSpeed;
        }

        ResetTimeScale();
        currentLifetime = lifetime;
    }



    /// <summary>
    /// 진행 방향으로 탄을 기울인다. (이전엔 스케일 좌우 반전만 해서 항상 수평으로 날아갔음)
    /// 좌우는 localScale.x 부호로 이미 뒤집혀 있으므로, 뒤집힌 기준에서의 각도만 준다.
    /// </summary>
    private void ApplyAimRotation(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f) return;
        float s = direction.x >= 0f ? 1f : -1f;
        float angle = Mathf.Atan2(direction.y * s, direction.x * s) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    /// <summary>
    /// 대포탄 초기화 (포물선 탄도)
    /// </summary>
    public void InitializeCannonball(Vector3 direction, float projectileDamage, float range, BossController controller)
    {
        isCannonball = true;
        damage = projectileDamage;
        explosionRange = range;
        bossController = controller;

        if (rb2d != null)
        {
            // 중력 적용
            rb2d.gravityScale = 1f;
            
            // 포물선 탄도를 위한 초기 속도 계산
            Vector2 velocity = CalculateParabolicVelocity(direction, cannonballSpeed);
            rb2d.linearVelocity = velocity;
        }

        ResetTimeScale();
        currentLifetime = lifetime;
        Debug.Log($"[BossProjectile] 대포탄 발사: 방향={direction}, 속도={cannonballSpeed}");
    }

    /// <summary>
    /// 포물선 탄도 속도 계산
    /// </summary>
    private Vector2 CalculateParabolicVelocity(Vector3 direction, float speed)
    {
        // 수평 속도: 방향의 x 성분
        float horizontalSpeed = direction.x * speed;

        // 수직 속도: 위로 발사하여 포물선 형성
        // 중력에 의해 자연스럽게 떨어지도록 충분한 상향 속도 부여
        float verticalSpeed = speed * 0.8f;

        return new Vector2(horizontalSpeed, verticalSpeed);
    }

    /// <summary>
    /// AirBurst 파편 초기화 — velocity는 호출 측에서 별도로 설정하므로 여기서는 설정 안 함
    /// </summary>
    public void InitializeAirBurstPellet(float projectileDamage, BossController controller)
    {
        isCannonball = false;
        isBounceBlastPellet = false;
        isAirBurstPellet = true;
        damage = projectileDamage;
        bossController = controller;
        moveDirection = Vector3.zero; // AirBurst는 HowitzerCannonball에서 velocity 설정하므로 폴백 비활성

        // 중력 없이 직선 비행
        if (rb2d != null)
        {
            rb2d.gravityScale = 0f;
            // velocity는 HowitzerCannonball.ExecuteAirBurst()에서 이미 설정함
        }

        ResetTimeScale();
        currentLifetime = lifetime;
    }

    /// <summary>
    /// 남은 수명(초)을 덮어쓴다. Initialize* 뒤에 호출. AirBurst 파편 사거리 제한용 (T23: 포탄 쪽 코루틴은 포탄이 풀로 돌아가면 멈춰서 대체).
    /// </summary>
    public void SetLifetime(float seconds)
    {
        currentLifetime = seconds;
    }

    /// <summary>
    /// BounceBlast 파편 초기화 (2차 폭발용)
    /// </summary>
    public void InitializeForBounceBlast(float projectileDamage, float range, BossController controller)
    {
        isBounceBlastPellet = true;
        damage = projectileDamage;
        explosionRange = range;
        bossController = controller;
        moveDirection = Vector3.zero; // BounceBlast는 HowitzerCannonball에서 velocity 설정하므로 폴백 비활성

        // 중력은 이미 HowitzerCannonball에서 설정됨
        // 수명은 기본값 사용

        ResetTimeScale();
        currentLifetime = lifetime;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // 플레이어 충돌 시
        if (other.CompareTag("Player"))
        {
            if (isCannonball)
            {
                // 대포탄은 충격파 발생 후 사라짐
                Explode();
            }
            else if (isBounceBlastPellet)
            {
                // BounceBlast 파편은 2차 폭발 후 사라짐
                Explode();
            }
            else
            {
                // 총알은 직접 데미지 적용
                other.GetComponent<IDamageable>()?.TakeDamage(damage);
                ReturnToPool();
            }
        }
        // 지면 충돌 시 (대포탄 또는 BounceBlast 파편)
        else if (other.CompareTag("Ground") && (isCannonball || isBounceBlastPellet))
        {
            Explode();
        }
    }

    /// <summary>
    /// 대포탄 폭발
    /// </summary>
    private void Explode()
    {
        // 충격파 이펙트
        if (shockwaveEffect != null)
        {
            GameObject shockwave = Instantiate(shockwaveEffect, transform.position, Quaternion.identity);
            Destroy(shockwave, 1f);
        }

        // 범위 내 플레이어 데미지 적용
        Collider2D[] hitTargets = Physics2D.OverlapCircleAll(transform.position, explosionRange);
        foreach (Collider2D target in hitTargets)
        {
            if (target.CompareTag("Player"))
            {
                target.GetComponent<IDamageable>()?.TakeDamage(damage);
            }
        }

        ReturnToPool();
    }

    /// <summary>
    /// 오브젝트 풀에 반환
    /// </summary>
    private void ReturnToPool()
    {
        if (bossController != null)
        {
            if (isCannonball)
            {
                bossController.ReturnCannonballToPool(gameObject);
            }
            else if (isBounceBlastPellet)
            {
                // BounceBlast 파편은 bouncePelletPool에 반환 (bulletPool 오염 방지)
                bossController.ReturnBouncePelletToPool(gameObject);
            }
            else if (isAirBurstPellet)
            {
                // AirBurst 파편은 airBurstPelletPool에 반환 (bulletPool 오염 방지)
                bossController.ReturnAirBurstPelletToPool(gameObject);
            }
            else
            {
                bossController.ReturnBulletToPool(gameObject);
            }
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        // 속도 및 중력 초기화
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
            rb2d.gravityScale = 0f;
        }
        moveDirection = Vector3.zero; // 이동 방향 리셋
        isGrowing = false;
        isAirBurstPellet = false;
        facingDirectionX = 1f;
        transform.localScale = Vector3.one * 5f; // 스케일 초기화 (5f 고정)
        instanceMaxScale = maxScale;
        instanceGrowthRate = growthRate;
    }


}
