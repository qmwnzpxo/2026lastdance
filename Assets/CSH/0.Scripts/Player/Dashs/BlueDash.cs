using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

/// <summary>
/// Blue Dash (파랑 칩) 시스템 구현 - 대각 대시 + 낙하 강타
/// </summary>
public partial class PlayerDash : MonoBehaviour
{
    void ExecuteBlueDash()
  {
        if (state.TryUseDashGauge(state.DashCost))
        {
            // 마우스 방향을 대각선 2방향 중 하나로 스냅
            Vector2 rawDir = GetMouseDirection();
            Vector2 snappedDir = SnapToDiagonal(rawDir);

            dashDirection = snappedDir;
            // 대시 경로 적 판정(SweepDashEnemies)의 시작점. 설정하지 않으면 이전 핑크 대시 시작점(또는 원점)부터 판정됨
            dashOrigin = rb.position;

            // 몸(원형 콜라이더) 크기 그대로 CircleCast 해서 실제로 갈 수 있는 위치까지만 이동.
            // 예전엔 중심에서 가는 Raycast로 목표를 잡아서, 좁은 곳에선 몸이 천장·벽 모서리에 먼저 걸려
            // 실제 위치(모션)는 짧게 멈추는데 공격 판정(SweepDashEnemies)은 레이 끝까지 길게 나갔음.
            GetBodyCircle(out Vector2 bodyCenter, out float bodyRadius);
            Vector2 centerOffset = bodyCenter - rb.position; // rb 위치 → 콜라이더 중심
            RaycastHit2D groundHit = SolidPhysics.CircleCastBlocking(
                bodyCenter, bodyRadius, dashDirection, dashRange, playerMove.GroundLayer);
            // hit.centroid = 원이 지형에 닿는 순간의 원 중심 → 표면에서 살짝 띄우고 rb 위치로 변환
            Vector2 targetCenter = groundHit.collider != null
                ? groundHit.centroid + groundHit.normal * BlueSkin
                : bodyCenter + dashDirection * dashRange;
            dashTargetPosition = targetCenter - centerOffset;

            _blueDashSecondInput = false;

            state.isGrounded = false;
            state.isOnCeiling = false;
            state.isTouchingLWall = false;
            state.isTouchingRWall = false;

            rb.gravityScale = 0f;
            cameraFollow.SetCameraDumping(cameraDumpingScale);
            dashHitEnemy = false;
            hitEnemiesInDash.Clear();
            ResetDashGaugeTargets(); // 대시 + 낙하 강타를 한 번의 대쉬로 취급

            state.isDashing = true;
            // 벽에 붙은 채(스프라이트 90° 회전) 시작하면 대시 내내 옆으로 누운 채 모션이 나옴 → 기본 자세로
            playerMove.ResetSpritePose();
            playerMove.SetFacingRight(dashDirection.x >= 0f);
            ani.Dash(); // 상승 대시는 핑크 대시 모션 (파랑 칩이면 isDash_Pink). 낙섬 모션은 낙하 시작(TriggerBlueFall)에서
            rb.linearVelocity = dashDirection * dashSpeed;
        }
    }

    private const float BlueSkin = 0.01f; // 지형 표면에서 살짝 띄우는 간격 (겹침 방지)
    private readonly HashSet<GameObject> _blueSlamTargets = new(); // 착지 강타 중복 판정 방지용

    /// <summary>
    /// 플레이어 몸(원형 콜라이더)의 월드 중심·반지름 (스케일·오프셋 반영).
    /// circleCol은 첫 번째 콜라이더가 원형일 때만 채워지므로, 없으면 원형 콜라이더를 직접 찾는다.
    /// </summary>
    private void GetBodyCircle(out Vector2 center, out float radius)
    {
        if (circleCol == null) circleCol = GetComponent<CircleCollider2D>();
        if (circleCol != null)
        {
            center = circleCol.bounds.center;
            radius = circleCol.bounds.extents.x;
        }
        else
        {
            center = rb.position;
            radius = 0.5f;
        }
    }

    /// <summary>입력 벡터를 가장 가까운 45° 대각선(상단 2방향)으로 스냅</summary>
    private Vector2 SnapToDiagonal(Vector2 dir)
    {
        // 대각선 4방향: (±√0.5, ±√0.5)
        float x = dir.x >= 0f ? 1f : -1f;
        float y = 1f;
        return new Vector2(x, y).normalized;
    }

    void StartBlueQTE()
    {
        _blueQTECts?.Cancel();
        _blueQTECts?.Dispose();
        _blueQTECts = new CancellationTokenSource();
        BlueQTERoutine(_blueQTECts.Token).Forget();
    }

    // QTE 슬로우 요청 (TriggerBlueFall·CtsFree에서 즉시 해제하기 위해 보관)
    private CustomTimeManager.Handle _blueTimePlayer;
    private CustomTimeManager.Handle _blueTimeEnemy;

    private async UniTaskVoid BlueQTERoutine(CancellationToken ct)
    {
        var tmg = CustomTimeManager.Instance;

        // 이전 QTE 요청이 남아 있으면 정리 후 새로 요청 (플레이어 + 적 슬로우)
        ReleaseBlueTimeScale();
        var hPlayer = _blueTimePlayer = tmg.Request(TimeCategory.Player, blueQTEStartScale, tag: "BlueQTE");
        var hEnemy = _blueTimeEnemy = tmg.Request(TimeCategory.Enemy, blueQTEStartScale, tag: "BlueQTE");

        // QTE 시간은 실제 시간 기준 (슬로우·히트스톱 등 타임스케일 영향 없음)
        float startRealTime = Time.realtimeSinceStartup;
        bool completed = false;

        try
        {
            // 낙하 입력(우클릭/스페이스)은 PlayerDash.HandleDash에서 처리 → 여기선 슬로우 연출만
            // 시작 배율 → 1까지 선형 복귀 (끝날 때 배율이 튀지 않도록 1에서 끝냄)
            while (!ct.IsCancellationRequested)
            {
                float elapsed = Time.realtimeSinceStartup - startRealTime;
                if (elapsed >= blueQTEDuration) break;
                float scale = Mathf.Lerp(blueQTEStartScale, 1f, elapsed / blueQTEDuration);
                tmg.SetScale(hPlayer, scale);
                tmg.SetScale(hEnemy, scale);
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: ct);
            }
            completed = !ct.IsCancellationRequested;
        }
        finally
        {
            // 슬로우 해제 (취소돼도 반드시). 지역 복사본이라 그 사이 시작된 새 QTE 요청은 건드리지 않음
            tmg.Release(ref hPlayer);
            tmg.Release(ref hEnemy);
        }

        // 취소된 경우(낙하 입력·새 QTE·대시 취소)는 취소한 쪽에서 상태를 정리함 → 새 QTE 상태를 덮지 않도록 여기선 건드리지 않음
        if (!completed) return;

        // 낙하 입력 없이 QTE가 끝남 → 이제 천장 붙기 허용
        _blueQTEActive = false;
        bool hitCeiling = _blueQTEHitCeiling;
        _blueQTEHitCeiling = false;
        if (hitCeiling && !IsDestroyed)
            AttachCeilingAfterBlueQTE();
    }

    /// <summary>
    /// QTE 종료 시 천장 붙기. QTE 동안 중력으로 조금 내려왔을 수 있으므로 위쪽 천장까지 몸 크기로 캐스트해서 밀착 후 붙인다.
    /// </summary>
    private void AttachCeilingAfterBlueQTE()
    {
        if (state.isDashing || _blueFalling || state.isOnCeiling || state.isWallSliding
            || state.isGrounded || state.currentChip != PlayerChip.blue)
            return;

        if (!playerMove.CheckCeilingNow())
        {
            GetBodyCircle(out Vector2 center, out float radius);
            Vector2 centerOffset = center - rb.position;
            RaycastHit2D hit = SolidPhysics.CircleCastBlocking(
                center, radius, Vector2.up, blueCeilingSnapDistance, playerMove.GroundLayer);
            if (hit.collider == null || hit.normal.y > -0.5f) return; // 아래를 향한 면(천장)만

            Vector2 snapPos = hit.centroid + hit.normal * BlueSkin - centerOffset;
            rb.position = snapPos;
            transform.position = snapPos;
            if (!playerMove.CheckCeilingNow()) return;
        }

        _blueAirAfterDash = false;
        playerMove.AttachCeilingNow();
    }

    private void ReleaseBlueTimeScale()
    {
        var tmg = CustomTimeManager.Instance;
        if (tmg == null) return;
        tmg.Release(ref _blueTimePlayer);
        tmg.Release(ref _blueTimeEnemy);
    }

    /// <summary>우클릭/스페이스 입력으로 낙하 시작 (QTE 슬로우 중이면 즉시 해제)</summary>
    void TriggerBlueFall()
    {
        _blueAirAfterDash = false;
        _blueDashSecondInput = true; // 낙하 중 추가 대시 입력 차단 (BlueSlamLand에서 해제)

        _blueQTECts?.Cancel();
        _blueQTEActive = false;
        _blueQTEHitCeiling = false;
        ReleaseBlueTimeScale(); // 취소는 다음 프레임에 처리되므로 슬로우는 여기서 즉시 해제

        playerMove.ResetWallState();
        ani.BlueDash(); // 낙섬 모션 (낙하 강타)
        StartBlueFall();
    }

    void StartBlueFall()
    {
        _blueFallCts?.Cancel();
        _blueFallCts?.Dispose();
        _blueFallCts = new CancellationTokenSource();

        _blueFalling = true;
        Debug.Log($"blueFall start");
        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;
        cameraFollow.SetCameraDumping(cameraDumpingScale);

        BlueFallRoutine(_blueFallCts.Token).Forget();
    }

  private async UniTaskVoid BlueFallRoutine(CancellationToken ct)
  {
    var tmg = CustomTimeManager.Instance;
    try
    {
      while (!ct.IsCancellationRequested && _blueFalling)
      {
        float step = blueFallSpeed * tmg.PlayerFixedDeltaTime;
        Vector2 cur = rb.position;
        Vector2 next = cur + Vector2.down * step;

        // 고속 낙하 시 지형 관통 방지: 실제 콜라이더 크기(스케일·오프셋 반영)로 CircleCast
        GetBodyCircle(out Vector2 center, out float radius);
        Vector2 centerOffset = center - cur; // rb 위치 → 콜라이더 중심

        // 위를 향한 면(바닥·완만한 경사)만 착지로 인정 → 벽에 붙어 떨어질 때 벽을 바닥으로 오인하지 않음
        RaycastHit2D hit = SolidPhysics.CircleCastFloor(
            center, radius, Vector2.down, step + 0.1f, playerMove.GroundLayer);

        if (hit.collider != null)
        {
          // 착지 지점에 딱 맞춰 이동 후 강타
          // hit.centroid = 원이 바닥에 닿는 순간의 원 중심 → 콜라이더 오프셋만큼 되돌려 rb 위치로 변환
          Vector2 landPos = hit.centroid - centerOffset + Vector2.up * BlueSkin;
          rb.MovePosition(new Vector2(cur.x, landPos.y));
          await UniTask.WaitForFixedUpdate(cancellationToken: ct);
          BlueSlamLand();
          return;
        }

        rb.MovePosition(next);
        await UniTask.WaitForFixedUpdate(cancellationToken: ct);
      }
    }
    finally
    {
      _blueFalling = false;
    }
  }

    void BlueSlamLand()
    {
        _blueFalling = false;
        Debug.Log($"blueFall end");

        // 범위 내 적 전체 데미지 (적 하나에 콜라이더가 여러 개여도 한 번만)
        Collider2D[] hits = Physics2D.OverlapCircleAll(
            transform.position, blueSlamRadius, enemyLayer);
        _blueSlamTargets.Clear();
        foreach (var hit in hits)
        {
            if (hit == null) continue;
            if (!_blueSlamTargets.Add(EnemyOwner(hit))) continue;
            //    ApplyDamage(hit, state.damage * blueSlamDamage);
            OnDashHitEnemy(hit);
        }
        _blueSlamTargets.Clear();


        // 상태 복구
        state.NotifyDashStopped();
        playerMove.RestoreGravity();
        cameraFollow.SetCameraDumping(originalCameraDumping);
        rb.linearVelocity = Vector2.zero;
        _blueDashSecondInput = false;

        HitstopManager.Instance.TriggerHeavy();
    }
}