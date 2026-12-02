using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

/// <summary>
/// Green Dash (초록 칩) 시스템 구현 - 3연속 돌진
/// </summary>
public partial class PlayerDash : MonoBehaviour
{
    void StartGreenDash()
    {
        if (_greenDashing || _greenComboStep > 0) return; // 이미 돌진 중이면 무시
        if (!state.TryUseDashGauge(state.DashCost)) return;

        _greenDashCts?.Cancel();
        _greenDashCts?.Dispose();
        _greenDashCts = new CancellationTokenSource();
        GreenDashComboRoutine(_greenDashCts.Token).Forget();
    }

    // 이번 초록 콤보에서 이미 대시 게이지를 준 적 (같은 적을 3타 모두 맞혀도 게이지는 한 번만)
    private readonly HashSet<GameObject> _greenGaugeTargets = new();

    private async UniTaskVoid GreenDashComboRoutine(CancellationToken ct)
    {
        _greenComboStep = 0;
        _greenDashBuffered = false;
        _greenGaugeTargets.Clear(); // 새 콤보 시작 → 게이지 지급 기록 초기화

        try
        {
            while (_greenComboStep < greenDashCount && !ct.IsCancellationRequested)
            {
                _greenComboStep++;
                // 1회 대쉬 수행
                await GreenDashSegment(ct);

                // 취소(씬 전환·대화 등)면 바로 종료 → 정리는 finally에서
                if (ct.IsCancellationRequested) break;
                if (_greenComboStep >= greenDashCount) break; // 마지막 대쉬 완료 → 종료

                playerMove.RestoreGravity();

                bool advanced = await WaitGreenWindow(ct);
                if (!advanced) break; // 입력 없음 → 콤보 종료(초기화)
            }
        }
        finally
        {
            EndGreenCombo();
        }
    }

    private async UniTask<bool> WaitGreenWindow(CancellationToken ct)
    {
        float elapsed = 0f;
        while (elapsed < _greenDashInterval)
        {
            if (ct.IsCancellationRequested) return false;
            if (_greenDashBuffered) return true; // 입력(또는 이동 중 버퍼된 입력) 감지

            bool canceled = await UniTask
                .WaitForFixedUpdate(cancellationToken: ct)
                .SuppressCancellationThrow();
            if (canceled) return false;

            elapsed += CustomTime.ScaledFixedDeltaTime(state.category);
        }
        return _greenDashBuffered;
    }

    private async UniTask GreenDashSegment(CancellationToken ct)
    {
        _greenDashing = true;
        _greenDashBuffered = false; // 이번 대쉬를 트리거한 입력 소모
        ani.Dash(_greenComboStep); // 0707 애니메이션용으로 추가

        dashDirection = GetMouseDirection();
        cameraFollow.SetCameraDumping(cameraDumpingScale);
        playerMove.SetFacingRight(dashDirection.x >= 0f);

        Vector2 start = rb.position;
        // 몸 크기로 캐스트 (얇은 Raycast + hit.point 목표는 몸 절반이 지형에 박혀 위로 튕겨 나갔음)
        Vector2 target = GetBodyCastTarget(start, dashDirection, greenDashRange);

        state.isOnCeiling = false;
        playerMove.ResetWallState();
        rb.gravityScale = 0f;
        state.isDashing = true;
        rb.linearVelocity = Vector2.zero;

        HashSet<Collider2D> hitThisDash = new HashSet<Collider2D>();
        var timeManager = CustomTimeManager.Instance;
        float traveled = 0f;
        float dist = Vector2.Distance(start, target);

        while (!ct.IsCancellationRequested && traveled < dist)
        {
            Vector2 cur = rb.position;
            Vector2 next = Vector2.MoveTowards(cur, target, greenDashSpeed * timeManager.PlayerFixedDeltaTime);

            // 스윕 판정
            Vector2 sweepDir = next - cur;
            float sweepDist = sweepDir.magnitude;
            if (sweepDist > 0f)
            {
                var hits = Physics2D.BoxCastAll(
                    cur, attackBoxSize + Vector2.one * 0.1f * _greenComboStep, 0f,
                    sweepDir.normalized, sweepDist, enemyLayer);
                foreach (var h in hits)
                {
                    if (h.collider != null && !hitThisDash.Contains(h.collider))
                    {
                        hitThisDash.Add(h.collider);
                        // 콤보(3연타) 전체에서 적 하나당 게이지는 한 번만 회복
                        // 같은 적의 콜라이더가 여러 개여도 한 번만: 리지드바디가 있으면 그 오브젝트 기준
                        GameObject owner = h.collider.attachedRigidbody != null
                            ? h.collider.attachedRigidbody.gameObject
                            : h.collider.gameObject;
                        if (_greenGaugeTargets.Add(owner))
                            state.AddDashGauge(state.DashCost); // 대쉬 게이지 회복
                        //ApplyDamage(h.collider, state.damage * dashDamage);
                        OnDashHitEnemy(h.collider);
                    }
                }
            }

            rb.MovePosition(next);
            traveled += greenDashSpeed * timeManager.PlayerFixedDeltaTime;

            // 벽 충돌 시 돌진 중단
            Collider2D wallHit = SolidPhysics.OverlapBox(
                rb.position, dashBoxSize, 0f, playerMove.GroundLayer);
            if (wallHit != null) break;

            bool canceled = await UniTask
                .WaitForFixedUpdate(cancellationToken: ct)
                .SuppressCancellationThrow();
            if (canceled) break;
        }

        state.isDashing = false;
        _greenDashing = false;

        // 각 구간 종료 시점에 바로 알려 1·2타에서 벽·천장에 닿아도 대기 시간 없이 즉시 붙도록 함
        if (!ct.IsCancellationRequested)
            state.NotifyDashStopped();
    }

    void EndGreenCombo()
    {
        bool wasDashing = state.isDashing || _greenDashing;
        _greenComboStep = 0;
        _greenDashBuffered = false;
        _greenDashing = false;
        _greenGaugeTargets.Clear(); // 파괴된 적 참조를 들고 있지 않도록

        // 씬 전환으로 파괴된 뒤 취소 처리가 다음 FixedUpdate에 도착하면 rb·카메라가 이미 없음
        if (IsDestroyed) return;

        if (ani != null) ani.ResetCombo();

        state.isDashing = false;
        if (wasDashing)
            state.NotifyDashStopped();
        playerMove.RestoreGravity();
        cameraFollow.SetCameraDumping(originalCameraDumping);
        if (!state.isOnCeiling && !state.isWallSliding)
            rb.linearVelocity = Vector2.up * 0.05f;
    }
}