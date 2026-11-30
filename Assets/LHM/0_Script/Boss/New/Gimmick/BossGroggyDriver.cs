using UnityEngine;
using UnMachine.Core;
using UnMachine.Core.Boss;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace UnMachine.Boss
{
    /// <summary>
    /// 그로기 게이지 어댑터 (T61 ✂️): 받은 피해 × 계수, 돌진 벽 충돌 +25 → 100 이면 BossFlowDriver.EnterGroggy (4초, ×1.5).
    /// Groggy 가 끝나면 0. Groggy·PhaseTransition·Dead 중에는 오르지 않는다. spec: boss.md 7장
    /// </summary>
    /// <remarks>
    /// 1주 축소: 출처 구분(일섬 +10·일반 +1)·낙섬 QTE 없음, CSH 수정 없음. 보스 오브젝트에 BossFlowDriver 와 함께 둔다.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class BossGroggyDriver : MonoBehaviour
    {
        [SerializeField] private GroggyConfig _config;
        [SerializeField] private BossController _boss;
        [SerializeField] private BossFlowDriver _flowDriver;
        [SerializeField] private BossAttackPatterns _attackPatterns;

        [Header("읽기 전용 표시")]
        [SerializeField] private float _debugValue;
        [SerializeField] private string _debugLastSource;

        private GroggyGauge _gauge;
        private bool _wasGroggy;

        /// <summary>게이지 0~1 (UI 용). 준비 전에는 0.</summary>
        public float Normalized => _gauge != null ? _gauge.Normalized : 0f;

        private void Awake()
        {
            if (_config == null || _boss == null || _flowDriver == null || _attackPatterns == null)
            {
                GameLog.Error(this,
                    "[BossGroggyDriver] Config·BossController·BossFlowDriver·BossAttackPatterns 참조 누락 → 비활성화");
                enabled = false;
                return;
            }

            _gauge = _config.CreateGauge();
        }

        private void OnEnable()
        {
            if (_gauge == null)
            {
                return;
            }

            _boss.Damaged += OnDamaged;
            _boss.BattleStarted += OnBattleStarted;
            _attackPatterns.ChargeHitWall += OnChargeHitWall;
            _flowDriver.FlowStateChanged += OnFlowStateChanged;
        }

        private void OnDisable()
        {
            if (_gauge == null)
            {
                return;
            }

            _boss.Damaged -= OnDamaged;
            _boss.BattleStarted -= OnBattleStarted;
            _attackPatterns.ChargeHitWall -= OnChargeHitWall;
            _flowDriver.FlowStateChanged -= OnFlowStateChanged;
        }

        private void Update()
        {
            if (!_flowDriver.IsRunning)
            {
                return;
            }

            if (_flowDriver.State != BossFlowState.Groggy)
            {
                _gauge.Tick(GameClock.World.DeltaTime);
            }

            // 가득 찼는데 그때 진입 못 했으면 (전환 중 등) 가능해지는 즉시 진입.
            if (_gauge.IsFull && CanGain())
            {
                _flowDriver.EnterGroggy();
            }

#if UNITY_EDITOR
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f5Key.wasPressedThisFrame)
            {
                Gain(_config.WallHitAmount, "F5");
            }

            _debugValue = _gauge.Value;
#endif
        }

#if UNITY_EDITOR
        /// <summary>(에디터 전용) 테스트 패널에서 게이지를 올린다. 일반 증가와 같은 조건 (Groggy·전환 중 무시).</summary>
        public void DebugGain(float amount)
        {
            Gain(amount, "테스트 패널");
        }

        /// <summary>(에디터 전용) 벽 충돌 1회분.</summary>
        public float DebugWallHitAmount => _config != null ? _config.WallHitAmount : 0f;
#endif

        // ── 빨강 칩(레드대시) 되감기 ─────────────────────────────

        /// <summary>빨강 칩 되감기용 게이지 사본.</summary>
        public readonly struct RewindSnapshot
        {
            internal RewindSnapshot(float value, float sinceLastAdd)
            {
                Value = value;
                SinceLastAdd = sinceLastAdd;
            }

            internal float Value { get; }
            internal float SinceLastAdd { get; }
        }

        /// <summary>현재 게이지를 저장한다. 준비 전이면 false.</summary>
        public bool TryCaptureRewind(out RewindSnapshot snapshot)
        {
            if (_gauge == null)
            {
                snapshot = default;
                return false;
            }

            snapshot = new RewindSnapshot(_gauge.Value, _gauge.SinceLastAdd);
            return true;
        }

        /// <summary>
        /// 저장한 게이지로 되돌린다. 흐름(Groggy 여부)을 되돌린 <b>뒤</b> 호출한다
        /// (Groggy 에서 벗어나는 상태 변경 알림이 게이지를 0으로 만들기 때문).
        /// </summary>
        public void RestoreRewind(in RewindSnapshot snapshot)
        {
            if (_gauge == null)
            {
                return;
            }

            _gauge.Restore(snapshot.Value, snapshot.SinceLastAdd);
            _wasGroggy = _flowDriver.State == BossFlowState.Groggy;
        }

        private void OnBattleStarted()
        {
            _gauge.Reset();
            _wasGroggy = false;
        }

        private void OnDamaged(float rawDamage)
        {
            Gain(rawDamage * _config.DamageToGauge, "피해");
        }

        private void OnChargeHitWall()
        {
            Gain(_config.WallHitAmount, "벽 충돌");
        }

        private void Gain(float amount, string source)
        {
            if (!_flowDriver.IsRunning || !CanGain() || amount <= 0f || float.IsNaN(amount))
            {
                return;
            }

            _gauge.Add(amount);
#if UNITY_EDITOR
            _debugLastSource = source;
#endif
            if (_gauge.IsFull)
            {
                GameLog.Info($"[BossGroggyDriver] 게이지 가득 ({source}) → Groggy", this);
                _flowDriver.EnterGroggy();
            }
        }

        private bool CanGain()
        {
            BossFlowState state = _flowDriver.State;
            return state != BossFlowState.Groggy
                && state != BossFlowState.PhaseTransition
                && state != BossFlowState.Dead;
        }

        private void OnFlowStateChanged(BossFlowState state)
        {
            bool isGroggy = state == BossFlowState.Groggy;
            if (_wasGroggy && !isGroggy)
            {
                _gauge.Reset(); // spec: boss.md 7장 — Groggy 끝나면 0
            }

            _wasGroggy = isGroggy;
        }
    }
}
