using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnMachine.Boss
{
    /// <summary>
    /// 보스 등장 컷씬 (2026-11-30, 현민 요청 — 기존 "위에서 2초 동안 내려옴" 대체). 약 5초, Esc/Enter 로 건너뛰기.
    /// ① 시네마틱 바 + 플레이어 정지 ② 착지 지점 그림자 확대·붉은 깜빡임 + 땅울림 ③ 가속 낙하(Jumping 애니·부스터·잔상)
    /// ④ 착지(히트스톱·강한 흔들림·흰 섬광·충격 고리·흙먼지·파편, Lending 애니) ⑤ 포효(붉은 번쩍임·흔들림·이름 타이틀)
    /// ⑥ 바 빠짐·플레이어 복귀. 끝난 뒤 BGM·전투 시작은 BossController 가 한다.
    /// </summary>
    /// <remarks>
    /// 카메라는 움직이지 않는다 (CameraFollow 줌은 플레이어 추적용이라 꼬임) — 흔들림만.
    /// 플레이어 정지 = CustomTimeManager Player 배율 0 요청 + 이동·대시·공격 컴포넌트 끄기 (CSH 코드 수정 없음).
    /// 배율만 0 이면 점프는 속도를 직접 넣어 그대로 나간다 (BUG-033). 끝나거나 취소되면 반드시 해제.
    /// UI·이펙트는 코드로 만들고 끝나면 파괴한다.
    /// </remarks>
    public sealed class BossIntroCutscene
    {
        /// <summary>BossController 인스펙터에서 넘기는 값.</summary>
        public struct Settings
        {
            public string Title;
            public string Subtitle;
            public Font TitleFont;
            public float FallHeight;
            public float GroundShadowWidth;
        }

        private const float LetterboxSeconds = 0.4f;
        private const float WarningSeconds = 1.3f;
        private const float FallSeconds = 0.45f;
        private const float AfterImpactPause = 0.55f;
        private const float RoarSeconds = 1.4f;
        private const float TitleHoldSeconds = 1.9f;
        private const float LetterboxHeightRatio = 0.12f; // 화면 높이 대비 바 높이
        private const float ImpactHitStopSeconds = 0.12f;
        private const int AfterimageCount = 6;
        private const string PlayerFreezeTag = "BossIntro";

        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color ShadowWarnColor = new Color(0.9f, 0.1f, 0.05f, 0.75f);
        private static readonly Color AfterimageColor = new Color(1f, 0.55f, 0.15f, 0.6f);
        private static readonly Color RoarColor = new Color(1f, 0.25f, 0.2f, 1f);
        private static readonly Color DustColor = new Color(0.55f, 0.5f, 0.42f, 0.95f);
        private static readonly Color DebrisColor = new Color(0.35f, 0.3f, 0.27f, 1f);
        private static readonly Color ShockRingColor = new Color(1f, 0.85f, 0.55f, 0.9f);

        private readonly Settings _settings;

        private BossController _boss;
        private Transform _bossTransform;
        private SpriteRenderer _bodySprite;
        private Color _bodyBaseColor;
        private Vector3 _target;
        private float _groundY;
        private bool _isSkipped;
        private readonly List<Behaviour> _lockedInputs = new List<Behaviour>(3);

        // 만든 오브젝트 (끝나면 파괴)
        private GameObject _canvasRoot;
        private RectTransform _topBar;
        private RectTransform _bottomBar;
        private Image _flash;
        private Text _title;
        private Text _subtitle;
        private SpriteRenderer _shadow;
        private SpriteRenderer _shockRing;
        private ParticleSystem _dust;
        private ParticleSystem _debris;
        private readonly SpriteRenderer[] _afterimages = new SpriteRenderer[AfterimageCount];
        private readonly float[] _afterimageAge = new float[AfterimageCount];
        private int _nextAfterimage;

        /// <summary>컷씬을 만든다.</summary>
        public BossIntroCutscene(Settings settings)
        {
            _settings = settings;
        }

        /// <summary>컷씬 재생. 끝나면(또는 건너뛰면) 보스는 착지 위치에 서 있다. 취소되면 정리 후 예외.</summary>
        public async UniTask RunAsync(BossController boss, CancellationToken ct)
        {
            _boss = boss;
            _bossTransform = boss.transform;
            _target = _bossTransform.position;
            _groundY = _target.y; // 보스 피벗 = 발밑
            if (!boss.TryGetComponent(out _bodySprite))
            {
                _bodySprite = boss.GetComponentInChildren<SpriteRenderer>();
            }

            _bodyBaseColor = _bodySprite != null ? _bodySprite.color : Color.white;

            CustomTimeManager.Handle freeze = default;
            CustomTimeManager timeManager = CustomTimeManager.Instance;
            if (timeManager != null)
            {
                // ★ [현민(LHM) 작업 · 외부 스크립트] Scripts/CustomTimeManager(공용) — 컷씬 동안 Player 시간 0 (원본 수정 없음)
                freeze = timeManager.Request(TimeCategory.Player, 0f, 0f, PlayerFreezeTag);
            }

            GameLog.Info("[BossIntro] 등장 컷씬 시작 (Esc/Enter 건너뛰기)", boss);
            try
            {
                LockPlayerInput(boss.GetPlayer());
                BuildUi();
                _bossTransform.position = _target + Vector3.up * _settings.FallHeight; // 화면 위에서 대기

                // ① 시네마틱 바
                await Play(LetterboxSeconds, t => SetLetterbox(Mathf.SmoothStep(0f, 1f, t)), ct);

                // ② 경고: 착지 지점 그림자 확대·붉은 깜빡임 + 점점 강해지는 땅울림
                ShowShadow();
                float nextRumble = 0f;
                await Play(WarningSeconds, t =>
                {
                    UpdateShadow(t);
                    nextRumble -= Time.deltaTime;
                    if (nextRumble <= 0f)
                    {
                        nextRumble = 0.12f;
                        BossFx.Shake(0.15f, Mathf.Lerp(0.03f, 0.18f, t));
                    }
                }, ct);

                // ③ 가속 낙하: Jumping 애니 + 부스터 + 잔상
                _boss.PlayAnimatorState("Jumping 0");
                _boss.SetBoosterFx(true);
                Vector3 start = _bossTransform.position;
                float nextAfterimage = 0f;
                await Play(FallSeconds, t =>
                {
                    float eased = t * t; // 가속
                    _bossTransform.position = Vector3.Lerp(start, _target, eased);
                    UpdateShadow(1f);
                    nextAfterimage -= Time.deltaTime;
                    if (nextAfterimage <= 0f)
                    {
                        nextAfterimage = 0.03f;
                        SpawnAfterimage();
                    }

                    FadeAfterimages(Time.deltaTime);
                }, ct);

                // ④ 착지
                Impact();
                await Play(AfterImpactPause, t =>
                {
                    FadeAfterimages(Time.deltaTime);
                    UpdateShockRing(t);
                    SetFlash(1f - t);
                }, ct);

                // ⑤ 포효 + 이름 타이틀
                BossFx.Shake(RoarSeconds, 0.35f);
                GameLog.Info($"[BossIntro] 포효 · 타이틀 「{_settings.Title}」", boss);
                await Play(Mathf.Max(RoarSeconds, TitleHoldSeconds), t =>
                {
                    float elapsed = t * Mathf.Max(RoarSeconds, TitleHoldSeconds);
                    UpdateRoarFlash(elapsed);
                    UpdateTitle(elapsed);
                    FadeAfterimages(Time.deltaTime);
                }, ct);
                RestoreBodyColor();
                SetTitleAlpha(0f);

                // ⑥ 시네마틱 바 빠짐
                await Play(LetterboxSeconds, t => SetLetterbox(1f - Mathf.SmoothStep(0f, 1f, t)), ct);
            }
            finally
            {
                // 건너뛰기·취소·정상 종료 모두: 보스는 착지 위치, 불꽃·색 원래대로, 플레이어 복귀, 만든 것 파괴
                if (_bossTransform != null)
                {
                    _bossTransform.position = _target;
                }

                if (_boss != null)
                {
                    _boss.SetBoosterFx(false);
                }

                RestoreBodyColor();
                UnlockPlayerInput();
                if (timeManager != null)
                {
                    timeManager.Release(ref freeze);
                }

                Cleanup();
                GameLog.Info($"[BossIntro] 등장 컷씬 끝 ({(_isSkipped ? "건너뜀" : "완료")})", boss);
            }
        }

        // ───────────── 플레이어 입력 잠금 ─────────────

        private void LockPlayerInput(Transform player)
        {
            if (player == null)
            {
                return;
            }

            // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/PlayerMove·PlayerDash·PlayerCombat — 컷씬 동안 컴포넌트만 끔 (원본 수정 없음)
            PlayerDash dash = player.GetComponentInParent<PlayerDash>();
            if (dash != null)
            {
                dash.CancelAllDashes(); // 대시 도중 시작되면 중력 0 인 채 남지 않게 먼저 끝낸다
            }

            LockInput(dash);
            LockInput(player.GetComponentInParent<PlayerMove>());
            LockInput(player.GetComponentInParent<PlayerCombat>());
        }

        private void LockInput(Behaviour input)
        {
            if (input == null || !input.enabled)
            {
                return; // 원래 꺼져 있던 것은 나중에 켜지 않는다
            }

            input.enabled = false;
            _lockedInputs.Add(input);
        }

        private void UnlockPlayerInput()
        {
            for (int i = 0; i < _lockedInputs.Count; i++)
            {
                if (_lockedInputs[i] != null)
                {
                    _lockedInputs[i].enabled = true;
                }
            }

            _lockedInputs.Clear();
        }

        // ───────────── 진행 ─────────────

        /// <summary>seconds 동안 매 프레임 onTick(0→1). 건너뛰면 즉시 끝 (이후 단계도 전부 건너뜀).</summary>
        private async UniTask Play(float seconds, Action<float> onTick, CancellationToken ct)
        {
            float elapsed = 0f;
            while (!_isSkipped && elapsed < seconds)
            {
                onTick(Mathf.Clamp01(elapsed / seconds));
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
                elapsed += Time.deltaTime;
                CheckSkip();
            }

            if (!_isSkipped)
            {
                onTick(1f);
            }
        }

        private void CheckSkip()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
            {
                _isSkipped = true;
            }
        }

        // ───────────── 착지 ─────────────

        private void Impact()
        {
            _bossTransform.position = _target;
            _boss.SetBoosterFx(false);
            _boss.PlayAnimatorState("Lending");
            UnMachine.Core.GameClock.HitStop(ImpactHitStopSeconds);
            BossFx.Shake(0.6f, 0.8f);
            SetFlash(1f);
            if (_shadow != null)
            {
                _shadow.gameObject.SetActive(false);
            }

            var ground = new Vector3(_target.x, _groundY, 0f);
            if (_dust == null)
            {
                _dust = BossFx.CreateBurst(
                    "IntroDust (임시)", DustColor, 70, new Vector2(3f, 9f), new Vector2(0.3f, 0.8f), new Vector2(0.5f, 1f),
                    0.5f, Vector2.up, 80f, 2.5f, 6);
                _debris = BossFx.CreateBurst(
                    "IntroDebris (임시)", DebrisColor, 24, new Vector2(6f, 13f), new Vector2(0.15f, 0.35f), new Vector2(0.7f, 1.2f),
                    3f, Vector2.up, 45f, 2f, 7);
            }

            BossFx.PlayAt(_dust, ground);
            BossFx.PlayAt(_debris, ground);

            if (_shockRing == null)
            {
                var go = new GameObject("IntroShockRing (임시)");
                _shockRing = go.AddComponent<SpriteRenderer>();
                _shockRing.sprite = BossFx.RingSprite;
                _shockRing.sortingOrder = 7;
            }

            _shockRing.transform.position = ground + Vector3.up * 0.3f;
            _shockRing.gameObject.SetActive(true);
            UpdateShockRing(0f);
            GameLog.Info("[BossIntro] 착지 (히트스톱·흔들림·섬광·충격 고리·흙먼지)", _boss);
        }

        /// <summary>바닥을 따라 납작하게 퍼지는 충격 고리.</summary>
        private void UpdateShockRing(float t)
        {
            if (_shockRing == null)
            {
                return;
            }

            float width = Mathf.Lerp(2f, 18f, 1f - (1f - t) * (1f - t));
            _shockRing.transform.localScale = new Vector3(width, width * 0.18f, 1f);
            Color color = ShockRingColor;
            color.a *= 1f - t;
            _shockRing.color = color;
            if (t >= 1f)
            {
                _shockRing.gameObject.SetActive(false);
            }
        }

        // ───────────── 그림자 ─────────────

        private void ShowShadow()
        {
            if (_shadow == null)
            {
                var go = new GameObject("IntroShadow (임시)");
                _shadow = go.AddComponent<SpriteRenderer>();
                _shadow.sprite = BossFx.SoftCircleSprite;
                _shadow.sortingOrder = _bodySprite != null ? _bodySprite.sortingOrder - 1 : 0;
            }

            _shadow.transform.position = new Vector3(_target.x, _groundY + 0.05f, 0f);
            _shadow.gameObject.SetActive(true);
            UpdateShadow(0f);
        }

        /// <summary>점점 커지고 진해지며 붉게 깜빡임 (가까워질수록 빨리).</summary>
        private void UpdateShadow(float t)
        {
            if (_shadow == null)
            {
                return;
            }

            float width = _settings.GroundShadowWidth * Mathf.Lerp(0.25f, 1f, t);
            _shadow.transform.localScale = new Vector3(width, width * 0.22f, 1f);
            float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(4f, 14f, t) * 2f * Mathf.PI);
            Color color = Color.Lerp(ShadowColor, ShadowWarnColor, blink * t);
            color.a *= Mathf.Lerp(0.3f, 1f, t);
            _shadow.color = color;
        }

        // ───────────── 잔상 ─────────────

        private void SpawnAfterimage()
        {
            if (_bodySprite == null || _bodySprite.sprite == null)
            {
                return;
            }

            SpriteRenderer ghost = _afterimages[_nextAfterimage];
            if (ghost == null)
            {
                var go = new GameObject("IntroAfterimage (임시)");
                ghost = go.AddComponent<SpriteRenderer>();
                Material silhouette = BossFx.SilhouetteMaterial;
                if (silhouette != null)
                {
                    ghost.sharedMaterial = silhouette;
                }

                _afterimages[_nextAfterimage] = ghost;
            }

            Transform source = _bodySprite.transform;
            ghost.transform.SetPositionAndRotation(source.position, source.rotation);
            ghost.transform.localScale = source.lossyScale;
            ghost.sprite = _bodySprite.sprite;
            ghost.flipX = _bodySprite.flipX;
            ghost.sortingLayerID = _bodySprite.sortingLayerID;
            ghost.sortingOrder = _bodySprite.sortingOrder - 1;
            ghost.color = AfterimageColor;
            ghost.gameObject.SetActive(true);
            _afterimageAge[_nextAfterimage] = 0f;
            _nextAfterimage = (_nextAfterimage + 1) % AfterimageCount;
        }

        private void FadeAfterimages(float dt)
        {
            const float Lifetime = 0.25f;
            for (int i = 0; i < AfterimageCount; i++)
            {
                SpriteRenderer ghost = _afterimages[i];
                if (ghost == null || !ghost.gameObject.activeSelf)
                {
                    continue;
                }

                _afterimageAge[i] += dt;
                float t = _afterimageAge[i] / Lifetime;
                if (t >= 1f)
                {
                    ghost.gameObject.SetActive(false);
                    continue;
                }

                Color color = AfterimageColor;
                color.a *= 1f - t;
                ghost.color = color;
            }
        }

        // ───────────── 포효 ─────────────

        /// <summary>몸이 붉게 두 번 번쩍 (0.15~0.35초, 0.55~0.75초).</summary>
        private void UpdateRoarFlash(float elapsed)
        {
            if (_bodySprite == null)
            {
                return;
            }

            bool isRed = (elapsed > 0.15f && elapsed < 0.35f) || (elapsed > 0.55f && elapsed < 0.75f);
            _bodySprite.color = isRed ? _bodyBaseColor * RoarColor : _bodyBaseColor;
        }

        private void RestoreBodyColor()
        {
            if (_bodySprite != null)
            {
                _bodySprite.color = _bodyBaseColor;
            }
        }

        // ───────────── UI ─────────────

        private void BuildUi()
        {
            _canvasRoot = new GameObject("BossIntroCanvas (임시)");
            var canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500; // 게임 UI 위
            var scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _topBar = CreateBar("TopBar", top: true);
            _bottomBar = CreateBar("BottomBar", top: false);

            _flash = CreateImage("Flash", Color.white);
            Stretch(_flash.rectTransform);
            SetFlash(0f);

            Font font = _settings.TitleFont != null
                ? _settings.TitleFont
                : Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Arial" }, 64);

            _title = CreateText("Title", font, 96, _settings.Title, new Vector2(0.5f, 0.22f));
            _subtitle = CreateText("Subtitle", font, 40, _settings.Subtitle, new Vector2(0.5f, 0.15f));
            Text skip = CreateText("Skip", font, 26, "Esc 건너뛰기", new Vector2(0.92f, 0.04f));
            skip.color = new Color(1f, 1f, 1f, 0.6f);
            SetTitleAlpha(0f);
            SetLetterbox(0f);
        }

        private RectTransform CreateBar(string name, bool top)
        {
            Image bar = CreateImage(name, Color.black);
            RectTransform rect = bar.rectTransform;
            rect.anchorMin = new Vector2(0f, top ? 1f - LetterboxHeightRatio : 0f);
            rect.anchorMax = new Vector2(1f, top ? 1f : LetterboxHeightRatio);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        /// <summary>바 들어옴 정도 (0 = 화면 밖, 1 = 다 들어옴). 위 바는 위로, 아래 바는 아래로 빠진다.</summary>
        private void SetLetterbox(float amount)
        {
            if (_topBar == null)
            {
                return;
            }

            float height = Screen.height * LetterboxHeightRatio;
            float scale = _canvasRoot.transform.localScale.y > 0f ? 1f / _canvasRoot.transform.localScale.y : 1f;
            _topBar.anchoredPosition = new Vector2(0f, (1f - amount) * height * scale);
            _bottomBar.anchoredPosition = new Vector2(0f, -(1f - amount) * height * scale);
        }

        private void SetFlash(float amount)
        {
            if (_flash != null)
            {
                _flash.color = new Color(1f, 1f, 1f, 0.7f * Mathf.Clamp01(amount));
            }
        }

        /// <summary>타이틀: 0.3초 동안 아래에서 떠오르며 나타남 → 유지 → 마지막 0.4초 사라짐.</summary>
        private void UpdateTitle(float elapsed)
        {
            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.3f));
            float disappear = Mathf.Clamp01((TitleHoldSeconds - elapsed) / 0.4f);
            float alpha = Mathf.Min(appear, disappear);
            SetTitleAlpha(alpha);
            if (_title != null)
            {
                _title.rectTransform.anchoredPosition = new Vector2(0f, (1f - appear) * -40f);
            }
        }

        private void SetTitleAlpha(float alpha)
        {
            if (_title != null) _title.color = new Color(1f, 0.92f, 0.85f, alpha);
            if (_subtitle != null) _subtitle.color = new Color(1f, 0.45f, 0.35f, alpha);
        }

        private Image CreateImage(string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_canvasRoot.transform, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateText(string name, Font font, int size, string content, Vector2 anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_canvasRoot.transform, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(3f, -3f);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(1400f, 160f);
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void Cleanup()
        {
            if (_canvasRoot != null) Object.Destroy(_canvasRoot);
            if (_shadow != null) Object.Destroy(_shadow.gameObject);
            if (_shockRing != null) Object.Destroy(_shockRing.gameObject);
            if (_dust != null) Object.Destroy(_dust.gameObject, 2f);   // 남은 먼지는 흩어진 뒤 파괴
            if (_debris != null) Object.Destroy(_debris.gameObject, 2f);
            for (int i = 0; i < AfterimageCount; i++)
            {
                if (_afterimages[i] != null)
                {
                    Object.Destroy(_afterimages[i].gameObject);
                    _afterimages[i] = null;
                }
            }
        }
    }
}
