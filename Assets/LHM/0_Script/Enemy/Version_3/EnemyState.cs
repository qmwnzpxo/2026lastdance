using UnityEngine;
using System.Collections;

public class EnemyState : MonoBehaviour, IDamageable
{
    [Header("체력")]
    public float maxHp = 10f;
    public float currentHp;

    public float deathDelay = 2.0f; // 2초 뒤 오브젝트 삭제되도록 변수 추가

    [Tooltip("(BUG-058) On = 죽으면 시체가 바닥까지 떨어진 뒤 사라짐 (공격·플레이어·적과는 안 부딪힘). Off = 예전처럼 죽은 자리에 고정")]
    [SerializeField] private bool fallToGroundOnDeath = true;

    // 시체 루트를 옮길 레이어: 플레이어 공격 판정(enemy·enemyBullet 마스크)·기본 Raycast 에 안 잡힌다
    private const string CorpseLayerName = "Ignore Raycast";
    // 시체가 몸으로 밀거나 막지 않을 레이어 (바닥·벽만 남긴다)
    private static readonly string[] CorpseIgnoredLayers = { "player", "enemy", "enemyBullet" };

    protected EnemyBTController BTController;
    protected EnemyCombat Combat;

    // LockdownRoom이 구독하는 사망 이벤트
    public event System.Action<EnemyState> OnDeath;

    protected virtual void Awake()
    {
        currentHp = maxHp;
        BTController = GetComponent<EnemyBTController>();
        Combat = GetComponent<EnemyCombat>();
    }

    public virtual void Init()
    {
        currentHp = maxHp;
    }

    public bool IsDead => currentHp <= 0;

    public virtual void TakeDamage(float damage)
    {
        // 이미 죽은 적은 무시 (Die·OnDeath·비활성화 코루틴 중복 실행 방지)
        if (currentHp <= 0) return;

        currentHp -= damage;
        if (currentHp <= 0)
        {
            Die();
        }
    }

    public virtual void Die()
    {
        /*BTController.enabled = false; // BT 비활성화
        BTController.requireInit = true;
        var col = GetComponent<Collider2D>().enabled = false; // 충돌체 비활성화
        var rb = GetComponent<Rigidbody2D>().simulated = false; // 물리 시뮬레이션 비활성화

        OnDeath?.Invoke(this);

        gameObject.SetActive(false);*/

        if (BTController != null)
        {
            BTController.enabled = false;
            BTController.requireInit = true;
        }

        Collider2D col = GetComponent<Collider2D>();
        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (fallToGroundOnDeath && col != null && rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
        {
            BecomeFallingCorpse(col, rb);
        }
        else
        {
            if (col != null) col.enabled = false;
            if (rb != null) rb.simulated = false;
        }

        // 2. 이벤트를 발생시켜 방(Room) 등 시스템에 사망 사실을 즉시 알립니다.
        OnDeath?.Invoke(this);

        // 3. 바로 꺼버리지 않고 2초(deathDelay)를 기다리는 코루틴을 실행합니다.
        StartCoroutine(DeactivateAfterDelay());
    }

    /// <summary>
    /// (BUG-058) 예전엔 콜라이더를 끄고 물리를 멈춰(simulated = false) 공중(턱에서 떨어지는 중·등장 낙하 중)에서 죽으면
    /// 시체가 그 자리에 떠 있었다. 물리는 그대로 두고 바닥·벽과만 부딪히게 해서 떨어지게 한다.
    /// 루트는 공격 판정에서 빠지도록 레이어를 옮긴다 (콜라이더가 켜져 있으면 죽은 몸에 일섬이 맞아 히트스톱이 걸리므로).
    /// </summary>
    private void BecomeFallingCorpse(Collider2D col, Rigidbody2D rb)
    {
        int corpseLayer = LayerMask.NameToLayer(CorpseLayerName);
        if (corpseLayer < 0)
        {
            Debug.LogWarning($"[EnemyState] '{CorpseLayerName}' 레이어가 없어 시체를 그 자리에 고정합니다.", this);
            col.enabled = false;
            rb.simulated = false;
            return;
        }

        gameObject.layer = corpseLayer;
        col.excludeLayers = col.excludeLayers | LayerMask.GetMask(CorpseIgnoredLayers);
        rb.linearVelocity = new Vector2(0f, Mathf.Min(rb.linearVelocity.y, 0f)); // 옆으로 미끄러지거나 위로 솟지 않게
    }

    protected virtual IEnumerator DeactivateAfterDelay()
    {
        // deathDelay(2초) 대기 — 적 배율 시간 기준 (슬로우·히트스톱 중엔 그만큼 늦게, 일시정지 중엔 멈춤)
        float elapsed = 0f;
        while (elapsed < deathDelay)
        {
            yield return null;
            var tmg = CustomTimeManager.Instance;
            elapsed += Time.deltaTime * (tmg != null ? tmg.EnemyTimeScale : 1f);
        }
        gameObject.SetActive(false);                 // 오브젝트 비활성화 (삭제)
    }
}
