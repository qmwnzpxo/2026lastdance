using UnityEngine;
using UnMachine.Core.Boss;

namespace UnMachine.Boss
{
    /// <summary>
    /// 콤보 시작 신호: 콤보 예고가 시작되는 순간 증기 분출 + 경고음 1회. 단독 패턴에서는 나오지 않는다.
    /// 눈 색은 BossTelegraphView 가 신호 구간(BossFlowConfig 콤보 신호 선행 시간) 뒤에 켠다. spec: boss.md 9장 (T58)
    /// </summary>
    /// <remarks>
    /// T59: 프로젝트에 증기·경고음 에셋이 없어, 칸이 비어 있으면 코드로 만든 임시 증기 파티클(1개 재사용)과
    /// 임시 비프음(짧게 2회, 런타임 생성 AudioClip)을 쓴다. 에셋을 넣으면 그것이 우선.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class ComboSignalView : MonoBehaviour
    {
        private const string PlaceholderShader = "Sprites/Default"; // 기본 내장 셰이더 (빌드에 항상 포함)
        private const int BeepSampleRate = 44100;

        [SerializeField] private BossFlowDriver _driver;

        [Tooltip("증기 파티클 (보스 자식에 배치한 것). 비어 있으면 임시 파티클")]
        [SerializeField] private ParticleSystem _steam;

        [Tooltip("경고음. 비어 있으면 임시 비프음")]
        [SerializeField] private AudioClip _warningClip;

        [Tooltip("경고음을 낼 AudioSource. 비우면 Awake 때 자신에서 찾는다")]
        [SerializeField] private AudioSource _audioSource;

        [SerializeField, Range(0f, 1f)] private float _warningVolume = 1f;

        [Header("임시 증기·경고음 (칸이 비어 있을 때, T59)")]
        [Tooltip("끄면 칸이 비었을 때 아무것도 안 나옴 (로그만)")]
        [SerializeField] private bool _usePlaceholders = true;

        [Tooltip("임시 증기 위치 (보스 위치 기준 월드 오프셋). 〔임시값〕 등 쪽 부스터 높이")]
        [SerializeField] private Vector2 _placeholderSteamOffset = new Vector2(0f, 4f);

        [SerializeField] private Color _placeholderSteamColor = new Color(0.9f, 0.9f, 0.95f, 0.8f);

        [Tooltip("임시 비프음 높이(Hz)")]
        [SerializeField, Range(200f, 2000f)] private float _placeholderBeepFrequency = 880f;

        [Tooltip("임시 비프음 한 번 길이(초) — 같은 간격 쉬고 한 번 더")]
        [SerializeField, Range(0.03f, 0.3f)] private float _placeholderBeepSeconds = 0.08f;

        private ParticleSystem _placeholderSteam;
        private Material _placeholderMaterial;
        private AudioClip _placeholderBeep;

        private void Awake()
        {
            if (_driver == null)
            {
                GameLog.Error(this, "[ComboSignalView] BossFlowDriver 참조 누락 → 비활성화");
                enabled = false;
                return;
            }

            if (_audioSource == null && !TryGetComponent(out _audioSource))
            {
                // 보스 오브젝트에 AudioSource 가 없는 씬 (Chapter_1_Boss: BGM 은 다른 오브젝트) → 신호 전용으로 하나 만든다.
                // 레거시 부스터 사운드와 같은 방식 (BossController.SetBoosterActive).
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.loop = false;
                _audioSource.spatialBlend = 0f; // 2D: 화면 어디서든 같은 크기
            }
        }

        private void OnEnable()
        {
            if (_driver != null)
            {
                _driver.FlowStateChanged += OnFlowStateChanged;
            }
        }

        private void OnDisable()
        {
            if (_driver != null)
            {
                _driver.FlowStateChanged -= OnFlowStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (_placeholderSteam != null)
            {
                Destroy(_placeholderSteam.gameObject);
            }

            if (_placeholderMaterial != null)
            {
                Destroy(_placeholderMaterial);
            }

            if (_placeholderBeep != null)
            {
                Destroy(_placeholderBeep);
            }
        }

        private void OnFlowStateChanged(BossFlowState state)
        {
            if (state != BossFlowState.Telegraph || !_driver.IsCurrentCombo)
            {
                return;
            }

            string steam = PlaySteam();
            string sound = PlayWarning();
            GameLog.Info(
                $"[ComboSignal] {_driver.CurrentUnit} 시작 신호 (증기 {steam}, 경고음 {sound}, " +
                $"눈 색까지 {_driver.CurrentSignalLead:F2}초)",
                this);
        }

        private string PlaySteam()
        {
            if (_steam != null)
            {
                _steam.Clear(true);
                _steam.Play(true);
                return "O";
            }

            if (!_usePlaceholders)
            {
                return "없음";
            }

            ParticleSystem placeholder = GetPlaceholderSteam();
            if (placeholder == null)
            {
                return "없음";
            }

            placeholder.transform.position = transform.position + (Vector3)_placeholderSteamOffset;
            placeholder.Clear(true);
            placeholder.Play(true);
            return "임시";
        }

        private string PlayWarning()
        {
            if (_audioSource == null)
            {
                return "없음(AudioSource 없음)";
            }

            if (_warningClip != null)
            {
                _audioSource.PlayOneShot(_warningClip, _warningVolume);
                return "O";
            }

            if (!_usePlaceholders)
            {
                return "없음";
            }

            _audioSource.PlayOneShot(GetPlaceholderBeep(), _warningVolume);
            return "임시";
        }

        /// <summary>위로 퍼지는 흰 증기 (1개 만들어 재사용).</summary>
        private ParticleSystem GetPlaceholderSteam()
        {
            if (_placeholderSteam != null)
            {
                return _placeholderSteam;
            }

            Shader shader = Shader.Find(PlaceholderShader);
            if (shader == null)
            {
                return null;
            }

            var go = new GameObject("ComboSteam (임시)");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = _placeholderSteamColor;
            main.gravityModifier = -0.3f; // 살짝 떠오름
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)30) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f); // 위(+Y)

            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            _placeholderMaterial = new Material(shader);
            var particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = _placeholderMaterial;
            particleRenderer.sortingOrder = 6;

            _placeholderSteam = ps;
            return ps;
        }

        /// <summary>짧은 사인파 비프 2회 (삐-삐). 1회 생성 후 재사용.</summary>
        private AudioClip GetPlaceholderBeep()
        {
            if (_placeholderBeep != null)
            {
                return _placeholderBeep;
            }

            int beepSamples = Mathf.CeilToInt(_placeholderBeepSeconds * BeepSampleRate);
            int total = beepSamples * 3; // 삐 · 쉼 · 삐
            var data = new float[total];
            for (int i = 0; i < beepSamples; i++)
            {
                // 끝을 부드럽게 (클릭음 방지)
                float envelope = Mathf.Min(1f, Mathf.Min(i, beepSamples - i) / (BeepSampleRate * 0.005f));
                float sample = Mathf.Sin(2f * Mathf.PI * _placeholderBeepFrequency * i / BeepSampleRate) * 0.5f * envelope;
                data[i] = sample;
                data[i + beepSamples * 2] = sample;
            }

            _placeholderBeep = AudioClip.Create("ComboWarningBeep (임시)", total, 1, BeepSampleRate, false);
            _placeholderBeep.SetData(data, 0);
            return _placeholderBeep;
        }
    }
}
