using UnityEngine;

namespace UnMachine.Boss
{
    /// <summary>
    /// SpriteRenderer 를 커졌다 작아지며 깜빡이게 한다 (2026-11-30, 경고 마커 청록 링 등 코드 생성 연출용).
    /// 기준 크기·색은 <see cref="Setup"/> 으로 정한다. 시간은 Time.deltaTime (레거시 마커와 같은 시계).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class BossFxPulse : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Vector3 _baseScale = Vector3.one;
        private Color _color = Color.white;
        private float _pulsePerSecond = 2f;
        private float _scaleAmount = 0.15f;
        private float _time;

        private void Awake()
        {
            _renderer = GetComponent<SpriteRenderer>();
        }

        private void OnEnable()
        {
            _time = 0f;
        }

        /// <summary>기준 크기·색·박동 설정.</summary>
        /// <param name="baseScale">기준 localScale.</param>
        /// <param name="color">색 (알파는 박동으로 0.45~1배).</param>
        /// <param name="pulsePerSecond">초당 박동 횟수.</param>
        /// <param name="scaleAmount">크기 변화량 (0.15 = ±15%).</param>
        public void Setup(Vector3 baseScale, Color color, float pulsePerSecond, float scaleAmount)
        {
            _baseScale = baseScale;
            _color = color;
            _pulsePerSecond = pulsePerSecond;
            _scaleAmount = scaleAmount;
            Apply();
        }

        private void Update()
        {
            _time += Time.deltaTime;
            Apply();
        }

        private void Apply()
        {
            if (_renderer == null)
            {
                return;
            }

            float wave = 0.5f + 0.5f * Mathf.Sin(_time * _pulsePerSecond * 2f * Mathf.PI);
            transform.localScale = _baseScale * (1f + _scaleAmount * (wave * 2f - 1f));
            Color color = _color;
            color.a *= Mathf.Lerp(0.45f, 1f, wave);
            _renderer.color = color;
        }
    }
}
