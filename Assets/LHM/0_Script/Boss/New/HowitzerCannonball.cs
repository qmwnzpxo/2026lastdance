using UnityEngine;
using System.Collections;

/// <summary>
/// 곡사포 포탄 상태 열거형
/// </summary>
public enum HowitzerState
{
    Idle,        // 대기
    Rising,      // 수직 상승 중
    Waiting,     // 낙하 신호 대기 중
    Falling,     // 낙하 중
    AirBursting, // 공중 폭발 중 (AirBurst 전용)
    Exploded     // 폭발 완료
}

/// <summary>
/// 곡사포 포탄 전용 상태 머신
/// 5단계 곡사포 사양을 위한 포탄 제어
/// </summary>
public class HowitzerCannonball : MonoBehaviour
{
    [Header("폭발 설정")]
    [SerializeField] private GameObject explosionEffect;
    [SerializeField] private float explosionRange = 3f;
    [Tooltip("착탄 폭발 시 재생할 사운드")]
    [SerializeField] private AudioClip explosionSound;

    [Header("연출 (2026-11-30)")]
    [Tooltip("상승·낙하 동안 연기 꼬리 (코드 생성 임시 파티클). 포탄이 터진 뒤에도 연기는 흩어지며 사라진다")]
    [SerializeField] private bool smokeTrail = true;
    [SerializeField] private Color smokeTrailColor = new Color(0.75f, 0.75f, 0.75f, 0.7f);
    [Tooltip("착탄 폭발 화면 흔들림 시간(초). 〔임시값〕")]
    [SerializeField] private float explosionShakeSeconds = 0.18f;
    [Tooltip("착탄 폭발 화면 흔들림 세기. 〔임시값〕 P1 착지(0.6)보다 약하게")]
    [SerializeField] private float explosionShakeMagnitude = 0.22f;

    [Header("탄종 외형 — 공중 폭발탄 구분 (2026-11-30)")]
    [Tooltip("공중 폭발탄(AirBurst, 땅에 닿기 전 터짐) 몸체 색. 일반·바운스는 프리팹 색 그대로")]
    [SerializeField] private Color airBurstTint = new Color(0.35f, 0.95f, 1f, 1f);
    [Tooltip("공중 폭발탄의 빛나는 테두리 색 (포탄 모양 그대로, 깜빡임)")]
    [SerializeField] private Color airBurstGlowColor = new Color(0.5f, 1f, 1f, 0.85f);
    [Tooltip("테두리 크기 배율 (1.25 = 포탄보다 25% 크게)")]
    [SerializeField] private float airBurstGlowScale = 1.35f;
    [Tooltip("테두리 깜빡임 횟수(초당)")]
    [SerializeField] private float airBurstBlinkPerSecond = 6f;
    [Tooltip("공중 폭발탄 연기 꼬리 색")]
    [SerializeField] private Color airBurstSmokeColor = new Color(0.45f, 0.9f, 1f, 0.75f);

    // 연기 꼬리: 포탄과 별개 루트 오브젝트 (포탄이 꺼져도 남은 연기가 바로 사라지지 않게). LateUpdate 에서 위치를 따라간다
    private ParticleSystem _smokeTrail;

    // 탄종 외형: 몸체 스프라이트 원래 색 + 공중 폭발탄 테두리 (자식, 처음 쓸 때 생성)
    private SpriteRenderer _bodySprite;
    private Color _bodyBaseColor = Color.white;
    private bool _hasBodyBaseColor;
    private SpriteRenderer _airBurstGlow;
    private float _glowTime;


    private HowitzerState currentState = HowitzerState.Idle;
    private Rigidbody2D rb2d;
    private BossController bossController;

    private Vector3 targetHeight;
    private float riseSpeed;
    private Vector3 fallTarget;
    private float fallSpeed;
    private float damage;
    private Coroutine currentCoroutine;

    // 탄종 관련
    private HowitzerAmmoType ammoType = HowitzerAmmoType.Normal;

    // AirBurst 파라미터
    private float airBurstHeight;
    private int airBurstPelletCount;
    private float airBurstPelletSpeed;
    private float airBurstPelletRange;
    private float airBurstDamage;
    private GameObject airBurstPelletPrefab;

    // BounceBlast 파라미터
    private int bounceCount;
    private float bounceMinAngle;
    private float bounceMaxAngle;
    private float bounceSpeed;
    private float bounceBlastRange;
    private float bounceBlastDamage;
    private GameObject bouncePelletPrefab;

    private void Awake()
    {
        rb2d = GetComponent<Rigidbody2D>();
    }

    private void LateUpdate()
    {
        // 연기 꼬리가 포탄을 따라감 (포탄 이동 코루틴이 끝난 뒤 위치)
        if (_smokeTrail != null && _smokeTrail.isEmitting)
        {
            _smokeTrail.transform.position = transform.position;
        }

        UpdateAirBurstGlow();
    }

    /// <summary>
    /// (2026-11-30) 탄종 외형 적용: 공중 폭발탄 = 청록 몸체 + 깜빡이는 테두리 (+ StartSmokeTrail 의 청록 연기).
    /// 일반·바운스 = 프리팹 원래 색, 테두리 없음.
    /// </summary>
    private void ApplyAmmoLook()
    {
        if (_bodySprite == null)
        {
            _bodySprite = GetComponentInChildren<SpriteRenderer>();
        }

        if (_bodySprite == null)
        {
            return;
        }

        if (!_hasBodyBaseColor)
        {
            _bodyBaseColor = _bodySprite.color; // 프리팹 원래 색 (howitzer_missile_0 = 빨강)
            _hasBodyBaseColor = true;
        }

        bool isAirBurst = ammoType == HowitzerAmmoType.AirBurst;
        _bodySprite.color = isAirBurst ? airBurstTint : _bodyBaseColor;

        if (!isAirBurst)
        {
            if (_airBurstGlow != null) _airBurstGlow.enabled = false;
            return;
        }

        if (_airBurstGlow == null)
        {
            var go = new GameObject("AirBurstGlow (임시)");
            go.transform.SetParent(_bodySprite.transform, false);
            _airBurstGlow = go.AddComponent<SpriteRenderer>();
            Material silhouette = UnMachine.Boss.BossFx.SilhouetteMaterial; // 포탄 모양 그대로 단색
            if (silhouette != null)
            {
                _airBurstGlow.sharedMaterial = silhouette;
            }
        }

        _airBurstGlow.transform.localPosition = Vector3.zero;
        _airBurstGlow.transform.localRotation = Quaternion.identity;
        _airBurstGlow.transform.localScale = Vector3.one * airBurstGlowScale;
        _airBurstGlow.sortingLayerID = _bodySprite.sortingLayerID;
        _airBurstGlow.sortingOrder = _bodySprite.sortingOrder - 1; // 몸체 뒤 = 테두리처럼 보임
        _airBurstGlow.enabled = true;
        _glowTime = 0f;
        UpdateAirBurstGlow();
    }

    private void UpdateAirBurstGlow()
    {
        if (_airBurstGlow == null || !_airBurstGlow.enabled || _bodySprite == null)
        {
            return;
        }

        _glowTime += UnMachine.Boss.BossTime.DeltaTimeIgnoringHitstop;
        _airBurstGlow.sprite = _bodySprite.sprite; // 애니메이션되는 스프라이트도 따라감
        _airBurstGlow.flipX = _bodySprite.flipX;
        _airBurstGlow.flipY = _bodySprite.flipY;
        float blink = 0.5f + 0.5f * Mathf.Sin(_glowTime * airBurstBlinkPerSecond * 2f * Mathf.PI);
        Color color = airBurstGlowColor;
        color.a *= Mathf.Lerp(0.3f, 1f, blink);
        _airBurstGlow.color = color;
    }

    /// <summary>풀 반환 시 원래 외형으로.</summary>
    private void ResetAmmoLook()
    {
        if (_bodySprite != null && _hasBodyBaseColor)
        {
            _bodySprite.color = _bodyBaseColor;
        }

        if (_airBurstGlow != null)
        {
            _airBurstGlow.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (_smokeTrail != null)
        {
            Destroy(_smokeTrail.gameObject);
        }
    }

    /// <summary>(2026-11-30) 연기 꼬리 시작. 1개 만들어 재사용.</summary>
    private void StartSmokeTrail()
    {
        if (!smokeTrail)
        {
            return;
        }

        if (_smokeTrail == null)
        {
            _smokeTrail = UnMachine.Boss.BossFx.CreateTrail(
                "CannonballSmoke (임시)", smokeTrailColor, 30f,
                new Vector2(0.2f, 0.6f), new Vector2(0.25f, 0.5f), new Vector2(0.5f, 0.9f),
                -0.05f, Vector2.up, 20f, 4);
        }

        if (_smokeTrail != null)
        {
            // 탄종별 연기 색 (공중 폭발탄 = 청록)
            ParticleSystem.MainModule main = _smokeTrail.main;
            main.startColor = ammoType == HowitzerAmmoType.AirBurst ? airBurstSmokeColor : smokeTrailColor;
            _smokeTrail.transform.position = transform.position;
            _smokeTrail.Play(true);
        }
    }

    /// <summary>연기 꼬리 방출만 멈춤 (남은 연기는 수명대로 사라짐).</summary>
    private void StopSmokeTrail()
    {
        if (_smokeTrail != null)
        {
            _smokeTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    /// <summary>(2026-11-30) 착탄 화면 흔들림.</summary>
    private void PlayExplosionShake()
    {
        UnMachine.Boss.BossFx.Shake(explosionShakeSeconds, explosionShakeMagnitude);
    }

    /// <summary>
    /// 수직 상승 시작
    /// </summary>
    public void StartRising(Vector3 target, float speed)
    {
        targetHeight = target;
        riseSpeed = speed;
        currentState = HowitzerState.Rising;
        StartSmokeTrail();

        if (currentCoroutine != null)
        {
            StopCoroutine(currentCoroutine);
        }
        currentCoroutine = StartCoroutine(RisingCoroutine());
    }

    /// <summary>
    /// 수직 상승 코루틴
    /// </summary>
    private IEnumerator RisingCoroutine()
    {
        // 탄두가 위를 향하도록 회전 (Z=-90° → 스프라이트 -X방향(탄두)이 위를 가리탔)
        transform.rotation = Quaternion.Euler(0f, 0f, -90f);

        while (Vector2.Distance(transform.position, targetHeight) > 0.1f)
        {
            transform.position = Vector3.MoveTowards(transform.position, targetHeight, riseSpeed * UnMachine.Boss.BossTime.DeltaTimeIgnoringHitstop);
            yield return null;
        }

        transform.position = targetHeight;
        currentState = HowitzerState.Waiting;

        // 안전장치: Waiting 상태에서 5초 이상 대기하면 자동 풀 반환
        // (페이즈 전환/코루틴 중단 등으로 StartFalling이 호출되지 않는 경우 대비)
        float waitedTime = 0f;
        while (currentState == HowitzerState.Waiting)
        {
            waitedTime += UnMachine.Boss.BossTime.DeltaTime;
            if (waitedTime > 5f)
            {
                Debug.LogWarning("[HowitzerCannonball] Waiting 타임아웃 - 풀로 자동 반환");
                ReturnToPool();
                yield break;
            }
            yield return null;
        }
    }

    /// <summary>
    /// 낙하 시작
    /// </summary>
    public void StartFalling(Vector3 target, float speed, float dmg, float range)
    {
        fallTarget = target;
        fallSpeed = speed;
        damage = dmg;
        explosionRange = range;
        currentState = HowitzerState.Falling;
        
        if (currentCoroutine != null)
        {
            StopCoroutine(currentCoroutine);
        }
        currentCoroutine = StartCoroutine(FallingCoroutine());
    }

    /// <summary>
    /// 낙하 코루틴 - 포물선 궤적
    /// </summary>
    private IEnumerator FallingCoroutine()
    {
        Vector3 startPos = transform.position;
        Vector3 endPos = fallTarget;
        float distance = Vector2.Distance(startPos, endPos);
        float duration = distance / fallSpeed;
        float elapsedTime = 0f;

        if (ammoType == HowitzerAmmoType.AirBurst)
        {
            // AirBurst: 낙하 중 낙하 목표 Y + airBurstHeight 고도에서 폭발
            // (burstY = 지면에서 airBurstHeight만큼 위에서 폭발 발동)
            float burstY = fallTarget.y + airBurstHeight;

            while (transform.position.y > burstY && elapsedTime < duration)
            {
                Vector3 prevPos = transform.position;
                elapsedTime += UnMachine.Boss.BossTime.DeltaTimeIgnoringHitstop;
                float t = elapsedTime / duration;

                // 포물선 궤적 계산
                Vector3 currentPos = Vector3.Lerp(startPos, endPos, t);
                // 포물선 높이 보정
                float arcHeight = Mathf.Sin(t * Mathf.PI) * (startPos.y - endPos.y) * 0.5f;
                currentPos.y += arcHeight;

                transform.position = currentPos;
                UpdateFallingRotation(prevPos);  // 탄두가 warning marker 방향을 향하도록 회전
                yield return null;
            }

            // 공중 폭발
            currentState = HowitzerState.AirBursting;
            ExecuteAirBurst();
        }
        else if (ammoType == HowitzerAmmoType.BounceBlast)
        {
            // BounceBlast: 지면 충돌까지 낙하
            while (Vector2.Distance(transform.position, fallTarget) > 0.1f && elapsedTime < duration)
            {
                Vector3 prevPos = transform.position;
                elapsedTime += UnMachine.Boss.BossTime.DeltaTimeIgnoringHitstop;
                float t = elapsedTime / duration;

                // 포물선 궤적 계산
                Vector3 currentPos = Vector3.Lerp(startPos, endPos, t);
                // 포물선 높이 보정
                float arcHeight = Mathf.Sin(t * Mathf.PI) * (startPos.y - endPos.y) * 0.5f;
                currentPos.y += arcHeight;

                transform.position = currentPos;
                UpdateFallingRotation(prevPos);  // 탄두가 warning marker 방향을 향하도록 회전
                yield return null;
            }

            transform.position = fallTarget;
            currentState = HowitzerState.Exploded;

            // 지면 충돌 후 바운스 파편 생성
            ExecuteBounceBlast();
        }
        else
        {
            // Normal: 기존 로직
            while (Vector2.Distance(transform.position, fallTarget) > 0.1f && elapsedTime < duration)
            {
                Vector3 prevPos = transform.position;
                elapsedTime += UnMachine.Boss.BossTime.DeltaTimeIgnoringHitstop;
                float t = elapsedTime / duration;

                // 포물선 궤적 계산
                Vector3 currentPos = Vector3.Lerp(startPos, endPos, t);
                // 포물선 높이 보정
                float arcHeight = Mathf.Sin(t * Mathf.PI) * (startPos.y - endPos.y) * 0.5f;
                currentPos.y += arcHeight;

                transform.position = currentPos;
                UpdateFallingRotation(prevPos);  // 탄두가 warning marker 방향을 향하도록 회전
                yield return null;
            }

            transform.position = fallTarget;
            currentState = HowitzerState.Exploded;

            // 폭발 실행
            Explode();
        }
    }

    /// <summary>
    /// 폭발
    /// </summary>
    private void Explode()
    {
        PlayExplosionShake(); // 착탄 흔들림 (2026-11-30)

        // 폭발 이펙트
        if (explosionEffect != null)
        {
            GameObject explosion = Instantiate(explosionEffect, transform.position, Quaternion.identity);
            explosion.SetActive(true);
            Destroy(explosion, 1f);
        }

        // 폭발 사운드 재생
        if (explosionSound != null)
        {
            AudioSource.PlayClipAtPoint(explosionSound, transform.position);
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

        // 오브젝트 풀 반환
        ReturnToPool();
    }

    /// <summary>
    /// 오브젝트 풀에 반환
    /// </summary>
    private void ReturnToPool()
    {
        // BossController 참조가 없으면 그냥 비활성화
        if (bossController == null)
        {
            gameObject.SetActive(false);
            return;
        }

        bossController.ReturnCannonballToPool(gameObject);
    }

    /// <summary>
    /// AirBurst 폭발 실행 - 공중에서 파편 다방향 산탄
    /// </summary>
    private void ExecuteAirBurst()
    {
        PlayExplosionShake(); // 착탄 흔들림 (2026-11-30)

        // 폭발 이펙트
        if (explosionEffect != null)
        {
            GameObject explosion = Instantiate(explosionEffect, transform.position, Quaternion.identity);
            explosion.SetActive(true);
            Destroy(explosion, 1f);
        }

        // 폭발 사운드 재생
        if (explosionSound != null)
        {
            AudioSource.PlayClipAtPoint(explosionSound, transform.position);
        }


        // 파편 생성 및 발사
        if (airBurstPelletPrefab != null)
        {
            float angleStep = 360f / airBurstPelletCount;
            for (int i = 0; i < airBurstPelletCount; i++)
            {
                GameObject pellet = SpawnPellet(isAirBurst: true);
                Rigidbody2D pelletRb = pellet.GetComponent<Rigidbody2D>();
                if (pelletRb != null)
                {
                    float angle = i * angleStep * Mathf.Deg2Rad;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                    // velocity 먼저 설정 (초기화보다 앞에 해야 velocity가 덮이지 않음)
                    pelletRb.gravityScale = 0f;
                    pelletRb.linearVelocity = direction * airBurstPelletSpeed;

                    // 파편에 데미지 정보 전달 — InitializeAirBurstPellet 사용(velocity 바체 없음)
                    BossProjectile projectile = pellet.GetComponent<BossProjectile>();
                    float rangeSeconds = airBurstPelletRange / airBurstPelletSpeed;
                    if (projectile != null)
                    {
                        projectile.InitializeAirBurstPellet(airBurstDamage, bossController);
                        // 파편 사거리 제한: 파편 자신의 수명으로 (끝나면 풀 반환). 포탄 쪽 코루틴은
                        // 포탄이 바로 풀로 돌아가며 멈춰 파편이 남던 문제 (T23)
                        projectile.SetLifetime(rangeSeconds);
                    }
                    else
                    {
                        // BossProjectile 없는 파편 (예전 방식 유지)
                        StartCoroutine(DestroyPelletAfterDelay(pellet, rangeSeconds));
                    }
                }
            }
        }

        // 오브젝트 풀 반환
        ReturnToPool();
    }

    /// <summary>
    /// BounceBlast 폭발 실행 - 지면 충돌 후 바운스 파편 생성
    /// </summary>
    private void ExecuteBounceBlast()
    {
        PlayExplosionShake(); // 착탄 흔들림 (2026-11-30)

        // 폭발 이펙트
        if (explosionEffect != null)
        {
            GameObject explosion = Instantiate(explosionEffect, transform.position, Quaternion.identity);
            explosion.SetActive(true);
            Destroy(explosion, 1f);
        }

        // 폭발 사운드 재생
        if (explosionSound != null)
        {
            AudioSource.PlayClipAtPoint(explosionSound, transform.position);
        }


        // 바운스 파편 생성
        if (bouncePelletPrefab != null)
        {
            for (int i = 0; i < bounceCount; i++)
            {
                GameObject pellet = SpawnPellet(isAirBurst: false);
                Rigidbody2D pelletRb = pellet.GetComponent<Rigidbody2D>();
                if (pelletRb != null)
                {
                    // 랜덤 각도로 위로 솟구침
                    float angle = Rng.RangeLikeUnity(bounceMinAngle, bounceMaxAngle) * Mathf.Deg2Rad;
                    // 왼쪽 또는 오른쪽 랜덤 방향
                    float directionX = Rng.RangeLikeUnity(0, 2) == 0 ? -1f : 1f;
                    Vector2 direction = new Vector2(directionX * Mathf.Cos(angle), Mathf.Sin(angle));
                    pelletRb.linearVelocity = direction * bounceSpeed;

                    // 중력 영향 받도록 설정
                    pelletRb.gravityScale = 1f;

                    // 파편에 2차 폭발 정보 전달 (BossProjectile 컴포넌트가 있다면)
                    BossProjectile projectile = pellet.GetComponent<BossProjectile>();
                    if (projectile != null)
                    {
                        projectile.InitializeForBounceBlast(bounceBlastDamage, bounceBlastRange, bossController);
                    }
                }
            }
        }

        // 오브젝트 풀 반환
        ReturnToPool();
    }

    /// <summary>
    /// 파편을 보스 파편 풀에서 꺼내 이 위치에 둔다 (T23: 전환·사망 시 ClearAllActiveProjectiles 로 회수되게).
    /// 보스 참조가 없으면 예전처럼 Instantiate.
    /// </summary>
    private GameObject SpawnPellet(bool isAirBurst)
    {
        GameObject fallbackPrefab = isAirBurst ? airBurstPelletPrefab : bouncePelletPrefab;
        GameObject pellet = null;
        if (bossController != null)
        {
            pellet = isAirBurst
                ? bossController.GetAirBurstPelletFromPool(fallbackPrefab)
                : bossController.GetBouncePelletFromPool(fallbackPrefab);
        }

        if (pellet == null)
        {
            pellet = Instantiate(fallbackPrefab);
        }

        pellet.transform.SetPositionAndRotation(transform.position, Quaternion.identity);
        return pellet;
    }

    /// <summary>
    /// 파편 지연 파괴
    /// </summary>
    private IEnumerator DestroyPelletAfterDelay(GameObject pellet, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (pellet != null)
        {
            Destroy(pellet);
        }
    }

    /// <summary>
    /// BossController 참조 설정
    /// </summary>
    public void SetBossController(BossController controller)
    {
        bossController = controller;
    }

    /// <summary>
    /// 생성 시 1회만 플레이어 방향으로 좌우 방향 전환 (이후 고정)
    /// localScale.x의 부호를 flip해 스프라이트 방향 결정
    /// </summary>
    public void SetFacingToPlayer(Transform player)
    {
        // 곡사포탄은 Atan2 물리 회전 각도로 비행 방향을 표현하므로, 
        // scale.x를 뒤집을 경우 회전 행렬이 꼬여 탄두가 반대로 날아가는 버그가 발생합니다.
        // 따라서 항상 절대값(양수) 상태를 유지하여 정방향 회전이 적용되도록 처리합니다.
        Vector3 scale = transform.localScale;
        scale.x = Mathf.Abs(scale.x);
        transform.localScale = scale;
    }


    /// <summary>
    /// 탄종 설정
    /// </summary>
    /// <summary>현재 탄종 (경고 마커 색 구분용, 2026-11-30).</summary>
    public HowitzerAmmoType AmmoType => ammoType;

    // 개체별 난수 (빨강 칩 되감기 뒤 다시 발사돼도 바운스 파편이 같은 방향으로 튀게 보스 난수에서 이어받음)
    private UnMachine.Core.RewindableRandom _rng;
    private UnMachine.Core.RewindableRandom Rng => _rng ??= UnMachine.Boss.BossRandom.CreateChild();

    public void SetAmmoType(HowitzerAmmoType type)
    {
        _rng = UnMachine.Boss.BossRandom.CreateChild(); // 발사 때 1회 (패턴 흐름 순서로 호출됨)
        ammoType = type;
        ApplyAmmoLook(); // 공중 폭발탄 외형 구분 (2026-11-30)
    }

    /// <summary>
    /// AirBurst 파라미터 설정
    /// </summary>
    public void SetAirBurstParameters(float height, int pelletCount, float pelletSpeed, float pelletRange, float pelletDamage, GameObject pelletPrefab)
    {
        airBurstHeight = height;
        airBurstPelletCount = pelletCount;
        airBurstPelletSpeed = pelletSpeed;
        airBurstPelletRange = pelletRange;
        airBurstDamage = pelletDamage;
        airBurstPelletPrefab = pelletPrefab;
    }

    /// <summary>
    /// BounceBlast 파라미터 설정
    /// </summary>
    public void SetBounceBlastParameters(int count, float minAngle, float maxAngle, float speed, float blastRange, float blastDamage, GameObject pelletPrefab)
    {
        bounceCount = count;
        bounceMinAngle = minAngle;
        bounceMaxAngle = maxAngle;
        bounceSpeed = speed;
        bounceBlastRange = blastRange;
        bounceBlastDamage = blastDamage;
        bouncePelletPrefab = pelletPrefab;
    }

    /// <summary>
    /// 풀 재사용 전 상태 완전 초기화 (풀에서 꺼낼 때 호출)
    /// </summary>
    public void ResetForPool()
    {
        currentState = HowitzerState.Idle;
        ammoType = HowitzerAmmoType.Normal;
        targetHeight = Vector3.zero;
        fallTarget = Vector3.zero;
        riseSpeed = 0f;
        fallSpeed = 0f;
        damage = 0f;

        if (currentCoroutine != null)
        {
            StopCoroutine(currentCoroutine);
            currentCoroutine = null;
        }

        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
        }

        // 회전 초기화
        transform.rotation = Quaternion.identity;
    }

    /// <summary>
    /// 낙하 중 매 프레임 이동 방향으로 탄두 회전 갱신 (warning marker를 향하도록)
    /// 탄두가 스프라이트 -X 방향에 있으므로 Atan2 + 180° 보정.
    /// </summary>
    private void UpdateFallingRotation(Vector3 prevPos)
    {
        Vector3 moveDelta = transform.position - prevPos;
        if (moveDelta.sqrMagnitude > 0.0001f)
        {
            float angle = Mathf.Atan2(moveDelta.y, moveDelta.x) * Mathf.Rad2Deg + 180f;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    private void OnDisable()
    {
        StopSmokeTrail(); // 풀 반환·착탄·전환 회수 모두
        ResetAmmoLook();

        // 상태 초기화 (풀 반환 시)
        currentState = HowitzerState.Idle;

        // 코루틴 중지
        if (currentCoroutine != null)
        {
            StopCoroutine(currentCoroutine);
            currentCoroutine = null;
        }

        // 속도 정지
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
        }

        // 회전 초기화
        transform.rotation = Quaternion.identity;
    }
}
