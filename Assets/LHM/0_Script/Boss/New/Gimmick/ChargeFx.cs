using UnityEngine;

namespace UnMachine.Boss
{
    /// <summary>
    /// 돌진 연출 (2026-11-30, 현민 요청 — 기존 빔·BOO 프리팹 대신): 점화 불똥 폭발, 보스 실루엣 잔상, 몸 높이 속도선,
    /// 몸 앞 공기 파동. 에셋 없이 코드로 만든다 (BossFx). BossAttackPatterns(레거시 돌진)가 소유·호출한다.
    /// </summary>
    /// <remarks>
    /// Begin(달리기 시작) → 매 프레임 Tick → End(정지·벽·중단). 잔상은 End 뒤에도 Tick 동안 끝까지 사라진다.
    /// 시간은 레거시 돌진과 같은 Time.deltaTime (돌진 이동이 그 시계로 움직이므로 맞춘다).
    /// </remarks>
    public sealed class ChargeFx
    {
        /// <summary>조정 값 (BossAttackPatterns 인스펙터에서 넘김).</summary>
        public struct Settings
        {
            public float AfterimageInterval;
            public float AfterimageLifetime;
            public Color AfterimageColorStart;
            public Color AfterimageColorEnd;
            public Color SpeedLineColor;
            public Color BowWaveColor;
            public Color IgnitionColor;
            public float IgnitionShake;
        }

        private const int AfterimagePoolSize = 12;
        private const int SortingOffsetBehind = -1;
        private const float BowWaveFlickerFrequency = 40f;

        private readonly Transform _boss;
        private readonly SpriteRenderer _bodySprite;
        private readonly Collider2D _bodyCollider;
        private readonly Settings _settings;

        private readonly SpriteRenderer[] _afterimages = new SpriteRenderer[AfterimagePoolSize];
        private readonly float[] _afterimageAge = new float[AfterimagePoolSize];
        private int _nextAfterimage;
        private float _spawnTimer;

        private ParticleSystem _speedLines;
        private ParticleSystem _ignition;
        private SpriteRenderer _bowWave;
        private bool _isRunning;
        private float _direction = 1f;
        private float _time;

        /// <summary>연출기를 만든다. 오브젝트는 처음 쓸 때 만든다.</summary>
        public ChargeFx(Transform boss, SpriteRenderer bodySprite, Collider2D bodyCollider, Settings settings)
        {
            _boss = boss;
            _bodySprite = bodySprite;
            _bodyCollider = bodyCollider;
            _settings = settings;
        }

        /// <summary>달리기 시작: 점화 폭발 + 속도선·앞 파동 켜기 + 잔상 시작.</summary>
        public void Begin(float directionX)
        {
            _direction = directionX >= 0f ? 1f : -1f;
            _isRunning = true;
            _spawnTimer = 0f;
            _time = 0f;
            GetBody(out Vector2 center, out Vector2 size);

            // 점화: 등 뒤로 불똥
            if (_ignition == null)
            {
                _ignition = BossFx.CreateBurst(
                    "ChargeIgnition (임시)", _settings.IgnitionColor, 30,
                    new Vector2(4f, 10f), new Vector2(0.1f, 0.3f), new Vector2(0.2f, 0.45f),
                    0.5f, Vector2.left, 35f, 0.5f, SortingOrderBehind() + 2);
            }

            BossFx.SetDirection(_ignition, new Vector2(-_direction, 0.25f));
            BossFx.PlayAt(_ignition, new Vector3(center.x - _direction * size.x * 0.5f, center.y, 0f));
            BossFx.Shake(0.15f, _settings.IgnitionShake);

            // 속도선: 몸 높이 전체, 뒤로 흘러가는 길쭉한 바람선
            EnsureSpeedLines(size.y);
            if (_speedLines != null)
            {
                BossFx.SetDirection(_speedLines, new Vector2(-_direction, 0f));
                _speedLines.transform.position = new Vector3(center.x + _direction * size.x * 0.5f, center.y, 0f);
                _speedLines.Play(true);
            }

            // 앞 파동
            EnsureBowWave();
            if (_bowWave != null)
            {
                _bowWave.gameObject.SetActive(true);
                UpdateBowWave(center, size);
            }

            GameLog.Info(
                $"[ChargeFx] 점화 (잔상 {(_bodySprite != null && BossFx.SilhouetteMaterial != null ? "O" : "없음")}, " +
                $"속도선 {(_speedLines != null ? "O" : "없음")}, 앞 파동 {(_bowWave != null ? "O" : "없음")})");
        }

        /// <summary>정지·벽·중단: 방출을 멈추고 앞 파동을 끈다. 남은 잔상은 Tick 으로 계속 사라진다. 중복 호출 안전.</summary>
        public void End()
        {
            if (!_isRunning)
            {
                return;
            }

            _isRunning = false;
            if (_speedLines != null)
            {
                _speedLines.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_bowWave != null)
            {
                _bowWave.gameObject.SetActive(false);
            }
        }

        /// <summary>매 프레임 (LateUpdate). 달리는 중엔 잔상 생성·위치 갱신, 항상 잔상 페이드.</summary>
        public void Tick(float dt)
        {
            if (_isRunning)
            {
                _time += dt;
                GetBody(out Vector2 center, out Vector2 size);
                if (_speedLines != null)
                {
                    _speedLines.transform.position = new Vector3(center.x + _direction * size.x * 0.5f, center.y, 0f);
                }

                UpdateBowWave(center, size);

                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    _spawnTimer += Mathf.Max(0.01f, _settings.AfterimageInterval);
                    SpawnAfterimage();
                }
            }

            FadeAfterimages(dt);
        }

        /// <summary>만든 오브젝트 정리 (BossAttackPatterns.OnDestroy).</summary>
        public void Dispose()
        {
            for (int i = 0; i < _afterimages.Length; i++)
            {
                if (_afterimages[i] != null)
                {
                    Object.Destroy(_afterimages[i].gameObject);
                    _afterimages[i] = null;
                }
            }

            if (_speedLines != null) Object.Destroy(_speedLines.gameObject);
            if (_ignition != null) Object.Destroy(_ignition.gameObject);
            if (_bowWave != null) Object.Destroy(_bowWave.gameObject);
        }

        // ── 잔상 ──

        private void SpawnAfterimage()
        {
            if (_bodySprite == null || _bodySprite.sprite == null)
            {
                return;
            }

            SpriteRenderer ghost = _afterimages[_nextAfterimage];
            if (ghost == null)
            {
                var go = new GameObject("ChargeAfterimage (임시)");
                ghost = go.AddComponent<SpriteRenderer>();
                Material silhouette = BossFx.SilhouetteMaterial;
                if (silhouette != null)
                {
                    ghost.sharedMaterial = silhouette; // 보스 모양 그대로 단색
                }

                _afterimages[_nextAfterimage] = ghost;
            }

            Transform source = _bodySprite.transform;
            ghost.transform.SetPositionAndRotation(source.position, source.rotation);
            ghost.transform.localScale = source.lossyScale; // 루트 오브젝트 → 월드 크기·좌우 반전 그대로
            ghost.sprite = _bodySprite.sprite;
            ghost.flipX = _bodySprite.flipX;
            ghost.flipY = _bodySprite.flipY;
            ghost.sortingLayerID = _bodySprite.sortingLayerID;
            ghost.sortingOrder = SortingOrderBehind();
            ghost.color = _settings.AfterimageColorStart;
            ghost.gameObject.SetActive(true);
            _afterimageAge[_nextAfterimage] = 0f;
            _nextAfterimage = (_nextAfterimage + 1) % _afterimages.Length;
        }

        private void FadeAfterimages(float dt)
        {
            float lifetime = Mathf.Max(0.01f, _settings.AfterimageLifetime);
            for (int i = 0; i < _afterimages.Length; i++)
            {
                SpriteRenderer ghost = _afterimages[i];
                if (ghost == null || !ghost.gameObject.activeSelf)
                {
                    continue;
                }

                _afterimageAge[i] += dt;
                float t = _afterimageAge[i] / lifetime;
                if (t >= 1f)
                {
                    ghost.gameObject.SetActive(false);
                    continue;
                }

                Color color = Color.Lerp(_settings.AfterimageColorStart, _settings.AfterimageColorEnd, t);
                color.a *= 1f - t;
                ghost.color = color;
            }
        }

        // ── 속도선 ──

        private void EnsureSpeedLines(float bodyHeight)
        {
            if (_speedLines != null)
            {
                return;
            }

            _speedLines = BossFx.CreateTrail(
                "ChargeSpeedLines (임시)", _settings.SpeedLineColor, 70f,
                new Vector2(14f, 22f), new Vector2(0.05f, 0.09f), new Vector2(0.12f, 0.22f),
                0f, Vector2.left, 0f, SortingOrderBehind() + 3);
            if (_speedLines == null)
            {
                return;
            }

            // 몸 높이 전체에서 발생 (원뿔 대신 얇은 박스), 이동 방향으로 늘어난 선
            ParticleSystem.ShapeModule shape = _speedLines.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(bodyHeight * 0.9f, 0.1f, 0.1f); // 회전 후 세로가 되도록 (축 +Z 가 진행 반대쪽)
            ParticleSystem.SizeOverLifetimeModule size = _speedLines.sizeOverLifetime;
            size.enabled = false;

            var particleRenderer = _speedLines.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            particleRenderer.velocityScale = 0.06f;
            particleRenderer.lengthScale = 2f;
        }

        // ── 앞 파동 ──

        private void EnsureBowWave()
        {
            if (_bowWave != null)
            {
                return;
            }

            var go = new GameObject("ChargeBowWave (임시)");
            _bowWave = go.AddComponent<SpriteRenderer>();
            _bowWave.sprite = BossFx.ShockwaveArcSprite; // 피벗 = 앞-아래, 오른쪽이 앞
            if (_bodySprite != null)
            {
                _bowWave.sortingLayerID = _bodySprite.sortingLayerID;
                _bowWave.sortingOrder = _bodySprite.sortingOrder + 1; // 몸 앞에
            }

            go.SetActive(false);
        }

        private void UpdateBowWave(Vector2 center, Vector2 size)
        {
            if (_bowWave == null || !_bowWave.gameObject.activeSelf)
            {
                return;
            }

            Vector2 spriteSize = _bowWave.sprite != null ? (Vector2)_bowWave.sprite.bounds.size : Vector2.one;
            float length = size.x * 0.6f;
            float height = size.y;
            float front = center.x + _direction * (size.x * 0.5f + 0.3f);
            _bowWave.transform.position = new Vector3(front, center.y - size.y * 0.5f, 0f);
            _bowWave.transform.localScale = new Vector3(
                _direction * length / Mathf.Max(0.001f, spriteSize.x),
                height / Mathf.Max(0.001f, spriteSize.y),
                1f);

            Color color = _settings.BowWaveColor;
            color.a *= 0.75f + 0.25f * Mathf.Sin(_time * BowWaveFlickerFrequency);
            _bowWave.color = color;
        }

        // ── 보조 ──

        private void GetBody(out Vector2 center, out Vector2 size)
        {
            if (_bodyCollider != null && _bodyCollider.enabled)
            {
                Bounds bounds = _bodyCollider.bounds;
                center = bounds.center;
                size = bounds.size;
                return;
            }

            center = (Vector2)_boss.position + Vector2.up * 1.5f;
            size = new Vector2(2f, 3f);
        }

        private int SortingOrderBehind()
        {
            return _bodySprite != null ? _bodySprite.sortingOrder + SortingOffsetBehind : 0;
        }
    }
}
