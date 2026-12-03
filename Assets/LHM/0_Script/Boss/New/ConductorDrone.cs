using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 지휘자 드론 - 지렁이 드론의 머리 부분
/// ∞ 루트로 움직이며 3초마다 에너지탄 발사
/// 몸체 드론들의 이동 방향을 결정
/// </summary>
public class ConductorDrone : MonoBehaviour, IDamageable
{
    [Header("드론 스탯")]
    [SerializeField] private float droneHP = 100f;
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float infinityPathScale = 5f;
    [SerializeField] private float infinityPathSpeed = 2f;

    [Header("공격 설정")]
    [SerializeField] private float energyBulletInterval = 3f;
    [SerializeField] private float energyBulletDamage = 10f;
    [SerializeField] private GameObject energyBulletPrefab;

    [Header("참조 컴포넌트")]
    [SerializeField] private Transform player;
    [SerializeField] private BossController bossController;
    [SerializeField] private Rigidbody2D rb2d;
    [SerializeField] private Collider2D droneCollider;

    [Header("몸체 드론 관리")]
    [SerializeField] private BodyDrone[] bodyDrones;

    private float currentHP;
    private bool isDead = false;
    private float pathTime = 0f;
    private Vector3 centerPosition;
    private Coroutine attackCoroutine;
    private bool isInitialized = false;
    private GameObject _spawnRoot; // 보스에 등록된 루트 (머리·몸체의 부모)
    private bool _isOrbiting;      // 상승을 마치고 ∞ 궤도를 도는 중 (되감기 때 어느 이동부터 다시 할지)

    // 위치 기록 관련 (지렁이 기차 움직임용)
    private List<Vector3> pathHistory = new List<Vector3>();
    private const float minDistanceBetweenPoints = 0.15f;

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

    private void Start()
    {
        if (!isInitialized)
        {
            Initialize(player, bossController, transform.position);
        }
    }

    /// <summary>보스에 등록된 드론 루트를 기억한다 (전부 부서지면 등록 해제할 대상).</summary>
    public void SetSpawnRoot(GameObject root)
    {
        _spawnRoot = root;
    }

    /// <summary>
    /// 머리나 몸체가 부서져 꺼진 뒤 호출한다. 머리와 몸체가 모두 부서졌으면 드론을 등록 해제한다 → 다음 P6 허용.
    /// </summary>
    public void NotifyMemberDestroyed()
    {
        if (!isDead)
            return;

        if (bodyDrones != null)
        {
            for (int i = 0; i < bodyDrones.Length; i++)
            {
                if (bodyDrones[i] != null && bodyDrones[i].gameObject.activeSelf)
                    return;
            }
        }

        if (bossController != null)
        {
            bossController.ReleaseDrone(_spawnRoot);
        }
    }

    /// <summary>
    /// 드론 초기화
    /// </summary>
    public void Initialize(Transform playerTransform, BossController controller, Vector3 spawnPosition)
    {
        if (isInitialized) return;
        isInitialized = true;

        if (playerTransform != null) player = playerTransform;
        if (controller != null) bossController = controller;
        centerPosition = spawnPosition;
        currentHP = droneHP;
        isDead = false;
        pathTime = 0f;
        _isOrbiting = false;
        pathHistory.Clear(); // 풀 재사용: 지난 소환의 경로가 남으면 몸체가 옛 위치로 날아간다

        // 콜라이더 활성화
        if (droneCollider != null)
        {
            droneCollider.enabled = true;
        }

        // 몸체 드론 초기화
        InitializeBodyDrones();

        // 이동 및 공격 시작
        StartCoroutine(SpawnAndRiseSequence());
        attackCoroutine = StartCoroutine(EnergyBulletAttack());
    }

    /// <summary>
    /// 1단계: 보스 소환 위치에서 빈 오브젝트 중심 좌표(centerPosition)까지 직선 상승 비행
    /// 2단계: 도착한 지점(centerPosition)을 기준으로 무한대(∞) 이동 루프 시작
    /// </summary>
    private IEnumerator SpawnAndRiseSequence()
    {
        // 빈 오브젝트 중심 좌표 부근에 닿을 때까지 이동
        while (Vector3.Distance(transform.position, centerPosition) > 0.2f && !isDead)
        {
            transform.position = Vector3.MoveTowards(transform.position, centerPosition, moveSpeed * UnMachine.Boss.BossTime.DeltaTime);
            UpdatePathHistory();
            yield return null;
        }

        if (!isDead)
        {
            transform.position = centerPosition;
            // 무한대 곡선의 정중앙(0, 0) 좌표 오프셋에서 시작하도록 pathTime을 90도(PI/2)로 설정하여 튀는 현상 방지
            pathTime = Mathf.PI / 2f;
            // 궤도 도착 후 무한대 이동 루프 개시
            _isOrbiting = true;
            StartCoroutine(MovementLoop());
        }
    }


    /// <summary>
    /// 몸체 드론 초기화
    /// </summary>
    private void InitializeBodyDrones()
    {
        if (bodyDrones == null || bodyDrones.Length == 0)
            return;

        for (int i = 0; i < bodyDrones.Length; i++)
        {
            if (bodyDrones[i] != null)
            {
                // 풀 재사용: 지난 소환에서 부서진 몸체는 꺼져 있다. 켜지 않으면 Initialize 의 코루틴 시작이 에러
                bodyDrones[i].gameObject.SetActive(true);
                bodyDrones[i].Initialize(player, bossController, this, i + 1, bodyDrones.Length);
            }
        }
    }

    /// <summary>
    /// ∞ 루트 이동 루프
    /// </summary>
    private IEnumerator MovementLoop()
    {
        while (!isDead)
        {
            // 실시간 궤도 중심점 업데이트 (보스가 움직이거나 빈 오브젝트 좌표가 바뀌어도 동적 추적)
            if (bossController != null)
            {
                Transform origin = bossController.GetDroneSpawnOrigin();
                if (origin != null)
                {
                    centerPosition = origin.position;
                }
            }

            pathTime += UnMachine.Boss.BossTime.DeltaTime * infinityPathSpeed;

            // ∞ 루트 (Lemniscate) 경로 계산
            float x = centerPosition.x + infinityPathScale * Mathf.Cos(pathTime);
            float y = centerPosition.y + infinityPathScale * Mathf.Sin(2f * pathTime) / 2f;

            Vector3 targetPosition = new Vector3(x, y, 0f);

            // 부드러운 이동
            transform.position = Vector3.MoveTowards(transform.position, targetPosition, moveSpeed * UnMachine.Boss.BossTime.DeltaTime);

            // 위치 기록 갱신
            UpdatePathHistory();

            yield return null;
        }
    }


    /// <summary>
    /// 에너지탄 발사 공격
    /// </summary>
    /// <param name="firstDelay">첫 발사 전 대기 (빨강 칩 되감기 직후 바로 쏘지 않게).</param>
    private IEnumerator EnergyBulletAttack(float firstDelay = 0f)
    {
        if (firstDelay > 0f)
            yield return UnMachine.Boss.BossTime.Wait(firstDelay);

        while (!isDead)
        {
            if (player != null)
            {
                FireEnergyBullet();
            }

            yield return UnMachine.Boss.BossTime.Wait(energyBulletInterval);
        }
    }

    /// <summary>
    /// 에너지탄 발사
    /// </summary>
    private void FireEnergyBullet()
    {
        if (energyBulletPrefab == null || bossController == null || player == null)
            return;

        // 에너지탄 생성 — 보스가 추적·재사용하고 전환·사망 시 함께 끈다 (T23)
        GameObject bullet = bossController.SpawnEnergyBullet(energyBulletPrefab, transform.position);
        if (bullet == null)
            return;

        // 플레이어 방향 계산
        Vector3 direction = (player.position - transform.position).normalized;

        // 에너지탄 스크립트 설정
        EnergyBullet energyBullet = bullet.GetComponent<EnergyBullet>();
        if (energyBullet != null)
        {
            energyBullet.Initialize(direction, energyBulletDamage);
        }
    }

    /// <summary>
    /// 현재 위치 getter (몸체 드론이 추적용)
    /// </summary>
    public Vector3 GetCurrentPosition()
    {
        return transform.position;
    }

    /// <summary>
    /// 위치 기록 Getter
    /// </summary>
    public List<Vector3> GetPathHistory()
    {
        return pathHistory;
    }

    /// <summary>
    /// 속도 Getter
    /// </summary>
    public float GetMoveSpeed()
    {
        return moveSpeed;
    }

    /// <summary>
    /// 위치 기록 갱신 (지정된 최소 거리만큼 이동 시 좌표 추가)
    /// </summary>
    private void UpdatePathHistory()
    {
        if (pathHistory.Count == 0 || Vector2.Distance(transform.position, pathHistory[0]) > minDistanceBetweenPoints)
        {
            pathHistory.Insert(0, transform.position);

            // 메모리 절약을 위해 필요한 개수만큼만 기록 유지
            int maxHistory = (bodyDrones != null ? bodyDrones.Length : 8) * 10 + 10;
            if (pathHistory.Count > maxHistory)
            {
                pathHistory.RemoveAt(pathHistory.Count - 1);
            }
        }
    }

    // ── 빨강 칩(레드대시) 되감기 ─────────────────────────────

    /// <summary>빨강 칩 되감기용 드론 전체(머리 + 몸체) 상태 사본.</summary>
    public sealed class RewindState
    {
        internal bool IsAlive;
        internal float Hp;
        internal Vector3 Position;
        internal Vector3 Center;
        internal float PathTime;
        internal bool IsOrbiting;
        internal readonly List<Vector3> Path = new List<Vector3>();
        internal BodyDrone.RewindState[] Bodies;
    }

    /// <summary>머리·몸체 상태를 저장한다 (빨강 칩 기록 시작).</summary>
    public RewindState CaptureRewind()
    {
        var state = new RewindState
        {
            IsAlive = gameObject.activeSelf && !isDead,
            Hp = currentHP,
            Position = transform.position,
            Center = centerPosition,
            PathTime = pathTime,
            IsOrbiting = _isOrbiting,
            Bodies = new BodyDrone.RewindState[bodyDrones != null ? bodyDrones.Length : 0],
        };
        state.Path.AddRange(pathHistory);

        for (int i = 0; i < state.Bodies.Length; i++)
        {
            if (bodyDrones[i] != null)
                state.Bodies[i] = bodyDrones[i].CaptureRewind();
        }

        return state;
    }

    /// <summary>
    /// 저장 상태로 되돌린다 (빨강 칩 재생 시작). 기록 중 부서진 머리·몸체는 되살리고, 저장 때 부서져 있던 것은 꺼 둔다.
    /// 루트(<see cref="SetSpawnRoot"/>)는 호출자가 먼저 켜고 보스에 다시 등록한다. 사격은 첫 발 전에 한 주기 기다린다.
    /// </summary>
    public void RestoreRewind(RewindState state)
    {
        if (state == null)
            return;

        StopAllCoroutines();
        attackCoroutine = null;
        if (rb2d != null)
            rb2d.linearVelocity = Vector2.zero;

        isInitialized = true;
        isDead = !state.IsAlive;
        pathHistory.Clear();
        pathHistory.AddRange(state.Path);

        if (state.IsAlive)
        {
            gameObject.SetActive(true); // 코루틴 시작 전에 켠다
            currentHP = state.Hp;
            transform.position = state.Position;
            centerPosition = state.Center;
            pathTime = state.PathTime;
            _isOrbiting = state.IsOrbiting;
            if (droneCollider != null)
                droneCollider.enabled = true;

            StartCoroutine(_isOrbiting ? MovementLoop() : SpawnAndRiseSequence());
            attackCoroutine = StartCoroutine(EnergyBulletAttack(energyBulletInterval));
        }

        for (int i = 0; bodyDrones != null && i < bodyDrones.Length && i < state.Bodies.Length; i++)
        {
            if (bodyDrones[i] != null)
                bodyDrones[i].RestoreRewind(state.Bodies[i], this, state.IsAlive);
        }

        if (!state.IsAlive)
            gameObject.SetActive(false); // 몸체 복원 뒤에 끈다 (OnDisable 이 이 머리의 코루틴만 정리)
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

        // 공격 코루틴 중지
        if (attackCoroutine != null)
        {
            StopCoroutine(attackCoroutine);
        }

        // 몸체 드론들에게 사망 통보 (흩어지기)
        NotifyBodyDronesOfDeath();

        // 사망 이펙트 (필요시 추가)
        gameObject.SetActive(false);

        // 몸체가 남아 있으면 등록을 유지한다 (모두 부서져야 해제)
        NotifyMemberDestroyed();
    }

    /// <summary>
    /// 몸체 드론들에게 사망 통보
    /// </summary>
    private void NotifyBodyDronesOfDeath()
    {
        if (bodyDrones == null)
            return;

        foreach (BodyDrone bodyDrone in bodyDrones)
        {
            if (bodyDrone != null)
            {
                bodyDrone.OnConductorDeath();
            }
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
        isInitialized = false; // 풀 재사용을 위해 초기화 상태 리셋
    }
}
