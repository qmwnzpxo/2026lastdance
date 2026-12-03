using System;
using UnityEngine;
using UnMachine.Core;
using UnMachine.Core.Boss;

namespace UnMachine.Boss
{
    /// <summary>
    /// P1 착지 충격파 (풀링). 바닥을 따라 한 방향으로 이동, 플레이어에게 1회 피해, 방 경계에서 풀로 돌아간다.
    /// spec: boss.md 6장 P1 (피해 4, 속도 12, 높이 1 — 점프로 넘으면 0)
    /// </summary>
    /// <remarks>
    /// 시간은 GameClock World 채널 (히트스톱·슬로우를 따름). 풀 반환은 Launch 때 받은 콜백으로만 한다.
    /// 프리팹이 없으면 <see cref="SetupPlaceholder"/> 로 코드 생성 연출(2026-11-30): 휘어진 파동 스프라이트(등장 확대·일렁임·깜빡임)
    /// + 흙먼지·불똥 꼬리 + 벽에서 흩어지는 폭발. 판정 박스(폭·높이)는 연출과 무관하게 그대로.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class BossShockwave : MonoBehaviour
    {
        private const int SortingOrder = 6;
        private const float GrowSeconds = 0.08f;     // 등장 확대
        private const float WobbleFrequency = 30f;   // 높이 일렁임 (rad/s)
        private const float WobbleAmount = 0.08f;
        private const float FlickerFrequency = 45f;  // 밝기 깜빡임 (rad/s)
        private const float FlickerAmount = 0.15f;

        [Tooltip("비우면 자신·자식에서 찾는다 (프리팹용)")]
        [SerializeField] private SpriteRenderer _renderer;

        private readonly ShockwaveModel _model = new ShockwaveModel();
        private BossHitBox _hitBox;
        private Action<BossShockwave> _onExpired;
        private float _groundY;
        private float _height;
        private float _width;
        private float _damage;
        private bool _hasHit;
        private bool _isActive;

        // 코드 생성 연출 (프리팹 없을 때)
        private bool _isPlaceholder;
        private Transform _visual;
        private Vector3 _visualBaseScale;
        private Color _tint = Color.white;
        private float _age;
        private bool _useTrail;
        private ParticleSystem _dustTrail;
        private ParticleSystem _sparkTrail;
        private ParticleSystem _wallBurst;

        private void Awake()
        {
            if (_renderer == null)
            {
                _renderer = GetComponentInChildren<SpriteRenderer>(true);
            }
        }

        private void OnDisable()
        {
            // 풀 반환·씬 정리 모두 다음 생애에 남지 않게 초기화
            _isActive = false;
            _onExpired = null;
            _hasHit = false;
            StopTrails();
        }

        private void OnDestroy()
        {
            DestroyFx(_dustTrail);
            DestroyFx(_sparkTrail);
            DestroyFx(_wallBurst);
        }

        /// <summary>
        /// 프리팹이 없을 때 1회: 자식 'Visual' 에 파동 스프라이트를 만든다 (꼬리·폭발 파티클은 처음 쓸 때).
        /// </summary>
        public void SetupPlaceholder(JumpSlamConfig config)
        {
            if (_isPlaceholder)
            {
                return;
            }

            _isPlaceholder = true;
            var visual = new GameObject("Visual");
            visual.transform.SetParent(transform, false);
            _renderer = visual.AddComponent<SpriteRenderer>();
            _renderer.sprite = BossFx.ShockwaveArcSprite; // 피벗 = 앞-아래
            _renderer.sortingOrder = SortingOrder;
            _visual = visual.transform;
            _tint = config.ShockwaveTint;
        }

        /// <summary>출발시킨다 (풀에서 꺼낸 직후).</summary>
        /// <param name="startX">시작 중심 x.</param>
        /// <param name="direction">+1 오른쪽 / -1 왼쪽.</param>
        /// <param name="config">P1 수치.</param>
        /// <param name="hitBox">공용 판정 (패턴이 소유).</param>
        /// <param name="isPlaceholder">(호환용) 프리팹이 아닌지. 실제 판단은 SetupPlaceholder 여부.</param>
        /// <param name="onExpired">경계 도달 시 호출 (풀 반환).</param>
        public void Launch(
            float startX,
            float direction,
            JumpSlamConfig config,
            BossHitBox hitBox,
            bool isPlaceholder,
            Action<BossShockwave> onExpired)
        {
            _width = config.ShockwaveWidth;
            _height = config.ShockwaveHeight;
            _damage = config.ShockwaveDamage;
            _groundY = config.GroundY;
            _hitBox = hitBox;
            _onExpired = onExpired;
            _hasHit = false;
            _age = 0f;
            _model.Launch(startX, direction, config.ShockwaveSpeed, _width, config.RoomMinX, config.RoomMaxX);

            if (_isPlaceholder)
            {
                LaunchPlaceholder(config);
            }
            else
            {
                // 프리팹: 진행 방향으로 뒤집기 (프리팹 그림이 오른쪽 기준이라고 가정)
                Vector3 scale = transform.localScale;
                scale.x = Mathf.Abs(scale.x) * _model.Direction;
                transform.localScale = scale;
            }

            ApplyPosition();
            _isActive = true;
        }

        private void LaunchPlaceholder(JumpSlamConfig config)
        {
            transform.localScale = Vector3.one;
            _tint = config.ShockwaveTint;
            _useTrail = config.ShockwaveTrail;

            // 앞 끝 = 판정 박스 앞 끝, 아래 끝 = 바닥 (루트는 판정 박스 가운데에 있음)
            Vector2 spriteSize = _renderer.sprite != null ? (Vector2)_renderer.sprite.bounds.size : Vector2.one;
            float length = _width * config.ShockwaveVisualLength;
            float height = _height * config.ShockwaveVisualHeight;
            _visual.localPosition = new Vector3(_model.Direction * _width * 0.5f, -_height * 0.5f, 0f);
            _visualBaseScale = new Vector3(
                _model.Direction * length / Mathf.Max(0.001f, spriteSize.x),
                height / Mathf.Max(0.001f, spriteSize.y),
                1f);
            ApplyPlaceholderVisual();

            if (_useTrail)
            {
                StartTrails();
            }
        }

        private void Update()
        {
            if (!_isActive)
            {
                return;
            }

            float dt = GameClock.World.DeltaTime;
            _model.Tick(dt);
            ApplyPosition();

            if (_isPlaceholder)
            {
                _age += dt;
                ApplyPlaceholderVisual();
                UpdateTrails();
            }

            if (!_hasHit && _hitBox != null)
            {
                var center = new Vector2(_model.X, _groundY + _height * 0.5f);
                _hasHit = _hitBox.DamagePlayers(center, new Vector2(_width, _height), _damage) > 0;
                if (_hasHit)
                {
                    GameLog.Info($"[BossShockwave] 플레이어 적중 (피해 {_damage})", this);
                }
            }

            if (_model.IsExpired)
            {
                PlayWallBurst(); // 벽에 닿아 흩어짐 (정리로 사라질 때는 없음)
                Expire();
            }
        }

        // ── 빨강 칩(레드대시) 되감기 (BUG-035) ─────────────────────────────

        /// <summary>빨강 칩 되감기용 충격파 상태 사본.</summary>
        public readonly struct RewindState
        {
            internal RewindState(float x, float direction, bool hasHit, float age)
            {
                X = x;
                Direction = direction;
                HasHit = hasHit;
                Age = age;
            }

            internal float X { get; }
            internal float Direction { get; }
            internal bool HasHit { get; }
            internal float Age { get; }
        }

        /// <summary>날아가는 중인지 (풀에 있으면 false).</summary>
        public bool IsActive => _isActive;

        /// <summary>현재 위치·방향·적중 여부를 저장한다.</summary>
        public RewindState CaptureRewind()
        {
            return new RewindState(_model.X, _model.Direction, _hasHit, _age);
        }

        /// <summary>저장 상태로 다시 출발시킨다 (풀에서 꺼낸 직후). 이미 맞혔던 충격파는 다시 맞히지 않는다.</summary>
        public void RestoreLaunch(in RewindState state, JumpSlamConfig config, BossHitBox hitBox, Action<BossShockwave> onExpired)
        {
            Launch(state.X, state.Direction, config, hitBox, _isPlaceholder, onExpired);
            _hasHit = state.HasHit;
            _age = state.Age;
            if (_isPlaceholder)
            {
                ApplyPlaceholderVisual();
            }
        }

        /// <summary>즉시 소멸 (페이즈 전환·사망 정리).</summary>
        public void Expire()
        {
            if (!_isActive)
            {
                return;
            }

            _isActive = false;
            StopTrails();
            Action<BossShockwave> onExpired = _onExpired;
            _onExpired = null;
            onExpired?.Invoke(this);
        }

        private void ApplyPosition()
        {
            transform.position = new Vector3(_model.X, _groundY + _height * 0.5f, transform.position.z);
        }

        /// <summary>등장 확대 → 높이 일렁임 + 밝기 깜빡임.</summary>
        private void ApplyPlaceholderVisual()
        {
            if (_visual == null)
            {
                return;
            }

            float grow = Mathf.SmoothStep(0.3f, 1f, Mathf.Clamp01(_age / GrowSeconds));
            float wobble = 1f + WobbleAmount * Mathf.Sin(_age * WobbleFrequency);
            _visual.localScale = new Vector3(_visualBaseScale.x * grow, _visualBaseScale.y * grow * wobble, 1f);

            Color color = _tint;
            color.a *= 1f - FlickerAmount + FlickerAmount * Mathf.Sin(_age * FlickerFrequency);
            _renderer.color = color;
        }

        private void StartTrails()
        {
            float direction = _model.Direction;
            if (_dustTrail == null)
            {
                _dustTrail = BossFx.CreateTrail(
                    "ShockwaveDust (임시)", new Color(0.6f, 0.5f, 0.4f, 0.9f), 50f,
                    new Vector2(1f, 3f), new Vector2(0.12f, 0.3f), new Vector2(0.25f, 0.5f),
                    1.5f, Vector2.up, 35f, SortingOrder);
            }

            if (_sparkTrail == null)
            {
                _sparkTrail = BossFx.CreateTrail(
                    "ShockwaveSparks (임시)", new Color(1f, 0.75f, 0.3f, 1f), 30f,
                    new Vector2(3f, 7f), new Vector2(0.06f, 0.14f), new Vector2(0.15f, 0.35f),
                    2.5f, Vector2.up, 30f, SortingOrder + 1);
            }

            // 진행 반대쪽 위로 튀게
            BossFx.SetDirection(_dustTrail, new Vector2(-direction, 1.2f));
            BossFx.SetDirection(_sparkTrail, new Vector2(-direction * 0.6f, 1f));
            UpdateTrails();
            if (_dustTrail != null) _dustTrail.Play(true);
            if (_sparkTrail != null) _sparkTrail.Play(true);
        }

        /// <summary>꼬리 발생 위치 = 파동 앞-아래 (바닥).</summary>
        private void UpdateTrails()
        {
            var front = new Vector3(_model.X + _model.Direction * _width * 0.5f, _groundY, 0f);
            if (_dustTrail != null) _dustTrail.transform.position = front;
            if (_sparkTrail != null) _sparkTrail.transform.position = front;
        }

        /// <summary>방출만 멈춤 (남은 먼지·불똥은 수명대로 사라짐).</summary>
        private void StopTrails()
        {
            if (_dustTrail != null) _dustTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (_sparkTrail != null) _sparkTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void PlayWallBurst()
        {
            if (!_isPlaceholder || !_useTrail)
            {
                return;
            }

            if (_wallBurst == null)
            {
                _wallBurst = BossFx.CreateBurst(
                    "ShockwaveWallBurst (임시)", new Color(1f, 0.6f, 0.2f, 1f), 18,
                    new Vector2(2f, 6f), new Vector2(0.1f, 0.3f), new Vector2(0.25f, 0.5f),
                    2f, Vector2.up, 50f, 0.3f, SortingOrder + 1);
            }

            BossFx.SetDirection(_wallBurst, new Vector2(-_model.Direction, 1.3f)); // 벽에서 튕겨 나옴
            BossFx.PlayAt(_wallBurst, new Vector3(_model.X + _model.Direction * _width * 0.5f, _groundY + _height * 0.5f, 0f));
        }

        private static void DestroyFx(ParticleSystem ps)
        {
            if (ps != null)
            {
                Destroy(ps.gameObject);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!_isActive)
            {
                return;
            }

            Gizmos.color = _hasHit ? Color.gray : Color.red;
            Gizmos.DrawWireCube(
                new Vector3(_model.X, _groundY + _height * 0.5f, 0f), new Vector3(_width, _height, 0f));
        }
#endif
    }
}
