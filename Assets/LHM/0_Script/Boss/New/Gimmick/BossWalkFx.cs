using UnityEngine;

namespace UnMachine.Boss
{
    /// <summary>
    /// v2 휴식 걷기 연출 (2026-11-30): 움직이는 동안 Walk 애니, 멈추면 StopWalk.
    /// 1P = 발걸음마다 발밑 먼지 + 약한 흔들림 / 2P = 부스터 불꽃·소리 (발걸음 없음).
    /// BossLocomotion 은 몸만 움직이고 애니를 건드리지 않아 v2 에서 미끄러지듯 보이던 문제 보완. BossFlowDriver 가 소유.
    /// </summary>
    public sealed class BossWalkFx
    {
        private const string WalkTrigger = "Walk";
        private const string StopWalkTrigger = "StopWalk";
        private const int DustSortingOrder = 6;
        private const float FootstepShakeSeconds = 0.08f;

        private readonly BossFlowConfig _config;
        private readonly BossController _boss;
        private ParticleSystem _dust;
        private bool _isWalking;
        private int _walkPhase;
        private float _stepTimer;

        /// <summary>연출기를 만든다. 파티클은 첫 발걸음 때 만든다.</summary>
        public BossWalkFx(BossFlowConfig config, BossController boss)
        {
            _config = config;
            _boss = boss;
        }

        /// <summary>디버그: 지금 걷기 연출 중인지.</summary>
        public bool IsWalking => _isWalking;

        /// <summary>매 프레임 (Update). isMoving = 휴식 걷기로 실제 움직이는 중.</summary>
        /// <param name="dt">World 채널 dt (히트스톱·슬로우를 따름).</param>
        public void Tick(bool isMoving, int phase, float dt)
        {
            if (!_config.WalkAnimation || _boss == null)
            {
                return;
            }

            if (isMoving != _isWalking)
            {
                if (isMoving)
                {
                    Begin(phase);
                }
                else
                {
                    Stop();
                }
            }

            if (!_isWalking || _walkPhase != 1)
            {
                return;
            }

            // 1P 발걸음: 첫 걸음은 바로, 이후 간격마다
            _stepTimer -= dt;
            if (_stepTimer <= 0f)
            {
                _stepTimer += _config.FootstepInterval;
                Footstep();
            }
        }

        /// <summary>걷기 연출을 끈다 (휴식 끝·인터럽트·전환·사망). 중복 호출 안전.</summary>
        public void Stop()
        {
            if (!_isWalking)
            {
                return;
            }

            _isWalking = false;
            if (_boss == null)
            {
                return;
            }

            _boss.SetAnimatorTriggerIfExists(StopWalkTrigger);
            if (_walkPhase >= 2)
            {
                _boss.SetBoosterFx(false);
            }
        }

        /// <summary>파티클 정리 (Driver.OnDestroy).</summary>
        public void Dispose()
        {
            if (_dust != null)
            {
                Object.Destroy(_dust.gameObject);
                _dust = null;
            }
        }

        private void Begin(int phase)
        {
            _isWalking = true;
            _walkPhase = phase;
            _stepTimer = 0f;
            _boss.SetAnimatorTriggerIfExists(WalkTrigger);
            GameLog.Info(
                $"[BossWalkFx] 걷기 시작 (P{phase}: Walk 애니 {(_boss.HasAnimatorParameter(WalkTrigger) ? "O" : "없음")}, " +
                $"{(phase >= 2 ? "부스터" : "발걸음 먼지")})",
                _boss);
            if (phase >= 2)
            {
                _boss.SetBoosterFx(true); // 2P: 부스터로 이동하는 느낌 (레거시와 같은 이펙트·소리)
            }
        }

        private void Footstep()
        {
            if (_dust == null)
            {
                _dust = BossFx.CreateBurst(
                    "BossFootstepDust (임시)", _config.FootstepDustColor, 8,
                    new Vector2(1f, 2.5f), new Vector2(0.15f, 0.35f), new Vector2(0.3f, 0.55f),
                    1.2f, Vector2.up, 60f, 0.6f, DustSortingOrder);
            }

            BossFx.PlayAt(_dust, _boss.transform.position); // 보스 피벗 = 발밑 (몸체 콜라이더 아래 끝)
            BossFx.Shake(FootstepShakeSeconds, _config.FootstepShake);
        }
    }
}
