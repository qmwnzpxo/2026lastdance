using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Unmachine.UIv5;

namespace UnMachine.UI
{
    /// <summary>
    /// 일시정지 메뉴 화면을 코드로 그린다 (씬·프리팹 없음). 색·폰트는 HUD 와 같은 UI v5 테마.
    /// 페이지 3개: 메인(계속하기·설정·메인화면으로) / 설정(볼륨 4개·달리기 토글) / 메인 이동 확인.
    /// 로직은 없고 버튼 입력을 콜백으로 넘긴다 (PauseMenu 가 처리).
    /// </summary>
    public sealed class PauseMenuView
    {
        /// <summary>보이는 페이지.</summary>
        public enum Page
        {
            Main,
            Settings,
            ConfirmMain,
        }

        /// <summary>버튼·슬라이더 콜백.</summary>
        public struct Callbacks
        {
            public Action Resume;
            public Action OpenSettings;
            public Action AskMain;
            public Action ConfirmMain;
            public Action Back;
            public Action<PauseAudioSettings.Channel, float> VolumeChanged;
            public Action<bool> ToggleRunChanged;
        }

        // ── 배치 (기준 해상도 1920x1080, 왼쪽 정렬 편집 디자인) ──
        private const int SortingOrder = 31000;       // HUD·대화창 위, 보스 재시작 페이드(32000) 아래
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float ColumnX = 160f;           // 왼쪽 여백
        private const float ColumnWidth = 560f;
        private const float HeaderTop = -300f;
        private const float TitleSize = 76f;
        private const float EyebrowSize = 22f;
        private const float ButtonHeight = 68f;
        private const float ButtonGap = 14f;
        private const float ButtonTextSize = 32f;
        private const float AccentWidth = 8f;
        private const float RowHeight = 64f;
        private const float LabelSize = 28f;
        private const float LabelWidth = 220f;
        private const float SliderX = 230f;
        private const float SliderWidth = 300f;
        private const float HintSize = 22f;
        private const float DimAlpha = 0.82f;
        private const float ButtonAlpha = 0.92f;

        private static readonly string[] VolumeLabels = { "전체 볼륨", "음악", "효과음", "UI 소리" };

        private readonly GameObject _root;
        private readonly GameObject[] _pages = new GameObject[3];
        private readonly Selectable[] _firstSelect = new Selectable[3];
        private readonly Slider[] _sliders = new Slider[PauseAudioSettings.ChannelCount];
        private readonly TextMeshProUGUI[] _sliderValues = new TextMeshProUGUI[PauseAudioSettings.ChannelCount];
        private readonly TMP_FontAsset _boldFont;
        private readonly TMP_FontAsset _bodyFont;
        private readonly TMP_FontAsset _numberFont;
        private Toggle _toggleRun;

        /// <summary>지금 보이는 페이지.</summary>
        public Page Current { get; private set; }

        private PauseMenuView(Transform parent, Callbacks callbacks)
        {
            V5Settings theme = V5Settings.Load();
            TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
            _boldFont = theme != null && theme.krBoldFont != null ? theme.krBoldFont : fallback;
            _bodyFont = theme != null && theme.krBodyFont != null ? theme.krBodyFont : _boldFont;
            _numberFont = theme != null && theme.numberFont != null ? theme.numberFont : _boldFont;

            _root = BuildCanvas(parent);
            Image dim = AddImage(_root.transform, "Dim", V5Theme.A(V5Theme.Ink, DimAlpha));
            Stretch(dim.rectTransform);
            dim.raycastTarget = true; // 메뉴 뒤 게임 화면 클릭 막기

            _pages[(int)Page.Main] = BuildMainPage(callbacks);
            _pages[(int)Page.Settings] = BuildSettingsPage(callbacks);
            _pages[(int)Page.ConfirmMain] = BuildConfirmPage(callbacks);
            AddText(_root.transform, "Hint", "ESC  뒤로", _numberFont, HintSize, V5Theme.Steel, TextAlignmentOptions.BottomLeft,
                ColumnX, -ReferenceHeight + 70f, ColumnWidth, 40f);

            _root.SetActive(false);
        }

        /// <summary>화면을 만든다 (꺼진 상태).</summary>
        public static PauseMenuView Build(Transform parent, Callbacks callbacks)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            return new PauseMenuView(parent, callbacks);
        }

        /// <summary>켜면 메인 페이지부터.</summary>
        public void SetVisible(bool isVisible)
        {
            _root.SetActive(isVisible);
            if (isVisible)
            {
                ShowPage(Page.Main);
            }
        }

        /// <summary>페이지 전환 + 첫 항목 선택 (키보드 조작용).</summary>
        public void ShowPage(Page page)
        {
            Current = page;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].SetActive(i == (int)page);
            }

            EventSystem system = EventSystem.current;
            if (system != null && _firstSelect[(int)page] != null)
            {
                system.SetSelectedGameObject(null);
                system.SetSelectedGameObject(_firstSelect[(int)page].gameObject);
            }
        }

        /// <summary>설정 값을 표시에 반영한다 (콜백은 부르지 않음).</summary>
        public void SyncSettings(float[] volumes, bool toggleRun)
        {
            for (int i = 0; i < _sliders.Length && i < volumes.Length; i++)
            {
                _sliders[i].SetValueWithoutNotify(volumes[i]);
                SetPercent(i, volumes[i]);
            }

            _toggleRun.SetIsOnWithoutNotify(toggleRun);
        }

        private void SetPercent(int channel, float volume)
        {
            _sliderValues[channel].text = Mathf.RoundToInt(volume * 100f) + "%";
        }

        // ───────────── 페이지 ─────────────

        private GameObject BuildMainPage(Callbacks cb)
        {
            RectTransform page = NewPage("MainPage");
            float y = BuildHeader(page, "PAUSE", "일시정지");
            Button resume = AddMenuButton(page, "Resume", "계속하기", y, cb.Resume, V5Theme.Signal);
            y -= ButtonHeight + ButtonGap;
            AddMenuButton(page, "Settings", "설정", y, cb.OpenSettings, V5Theme.Signal);
            y -= ButtonHeight + ButtonGap;
            AddMenuButton(page, "ToMain", "메인화면으로", y, cb.AskMain, V5Theme.Danger);
            _firstSelect[(int)Page.Main] = resume;
            return page.gameObject;
        }

        private GameObject BuildSettingsPage(Callbacks cb)
        {
            RectTransform page = NewPage("SettingsPage");
            float y = BuildHeader(page, "SETTINGS", "설정");
            for (int i = 0; i < _sliders.Length; i++)
            {
                var channel = (PauseAudioSettings.Channel)i;
                int index = i;
                _sliders[i] = AddSliderRow(page, VolumeLabels[i], y, out _sliderValues[i]);
                _sliders[i].onValueChanged.AddListener(v =>
                {
                    SetPercent(index, v);
                    cb.VolumeChanged?.Invoke(channel, v);
                });
                y -= RowHeight;
            }

            _toggleRun = AddToggleRow(page, "달리기 토글 (Shift 를 누를 때마다 전환)", y);
            _toggleRun.onValueChanged.AddListener(v => cb.ToggleRunChanged?.Invoke(v));
            y -= RowHeight + ButtonGap;
            AddMenuButton(page, "Back", "뒤로", y, cb.Back, V5Theme.Signal);
            _firstSelect[(int)Page.Settings] = _sliders[0];
            return page.gameObject;
        }

        private GameObject BuildConfirmPage(Callbacks cb)
        {
            RectTransform page = NewPage("ConfirmPage");
            float y = BuildHeader(page, "RETURN TO TITLE", "메인화면으로 갈까요?");
            AddText(page, "Desc", "마지막 저장 지점 이후 진행은 사라집니다.", _bodyFont, LabelSize, V5Theme.Mist,
                TextAlignmentOptions.Left, 0f, y, ColumnWidth + 200f, 48f);
            y -= 48f + ButtonGap * 2f;
            Button cancel = AddMenuButton(page, "Cancel", "취소", y, cb.Back, V5Theme.Signal);
            y -= ButtonHeight + ButtonGap;
            AddMenuButton(page, "Confirm", "메인화면으로", y, cb.ConfirmMain, V5Theme.Danger);
            _firstSelect[(int)Page.ConfirmMain] = cancel; // 실수로 Enter 를 눌러도 안전한 쪽
            return page.gameObject;
        }

        // 작은 영문 머리말 + 큰 제목 + 노란 띠. 다음 요소를 둘 y 를 돌려준다.
        private float BuildHeader(RectTransform page, string eyebrow, string title)
        {
            AddText(page, "Eyebrow", eyebrow, _numberFont, EyebrowSize, V5Theme.Signal, TextAlignmentOptions.Left,
                0f, HeaderTop, ColumnWidth, 30f);
            AddText(page, "Title", title, _boldFont, TitleSize, V5Theme.Paper, TextAlignmentOptions.Left,
                0f, HeaderTop - 34f, ColumnWidth + 400f, 96f);
            Image bar = AddImage(page, "TitleBar", V5Theme.Signal);
            Place(bar.rectTransform, 0f, HeaderTop - 140f, 120f, 6f);
            return HeaderTop - 176f;
        }

        // ───────────── 요소 ─────────────

        private Button AddMenuButton(RectTransform parent, string name, string label, float y, Action onClick, Color accent)
        {
            Image bg = AddImage(parent, name, V5Theme.A(V5Theme.Graphite, ButtonAlpha));
            bg.raycastTarget = true;
            Place(bg.rectTransform, 0f, y, ColumnWidth, ButtonHeight);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(1.25f, 1.25f, 1.25f, 1f); // Graphite → 살짝 밝게
            colors.pressedColor = new Color(1.6f, 1.6f, 1.6f, 1f);
            colors.colorMultiplier = 1.6f;
            colors.fadeDuration = 0.08f; // Selectable 색 전환은 unscaled → 일시정지 중에도 동작
            button.colors = colors;
            if (onClick != null)
            {
                button.onClick.AddListener(() => onClick());
            }

            Image bar = AddImage(bg.transform, "Accent", accent);
            Place(bar.rectTransform, 0f, 0f, AccentWidth, ButtonHeight);

            RectTransform content = NewRect(bg.transform, "Content");
            Stretch(content);
            TextMeshProUGUI text = AddText(content, "Label", label, _boldFont, ButtonTextSize, V5Theme.Mist,
                TextAlignmentOptions.MidlineLeft, 32f, 0f, ColumnWidth - 40f, ButtonHeight);

            bg.gameObject.AddComponent<PauseMenuButton>().Init(bar, text, content, V5Theme.Mist, V5Theme.Paper);
            return button;
        }

        private Slider AddSliderRow(RectTransform parent, string label, float y, out TextMeshProUGUI value)
        {
            RectTransform row = NewRect(parent, label);
            Place(row, 0f, y, ColumnWidth + 120f, RowHeight);
            AddText(row, "Label", label, _bodyFont, LabelSize, V5Theme.Paper, TextAlignmentOptions.MidlineLeft,
                0f, 0f, LabelWidth, RowHeight);

            RectTransform root = NewRect(row, "Slider");
            Place(root, SliderX, -RowHeight * 0.5f + 14f, SliderWidth, 28f);
            Image hitArea = root.gameObject.AddComponent<Image>(); // 클릭·드래그 받는 투명 영역
            hitArea.color = Color.clear;
            Image track = AddImage(root, "Track", V5Theme.Slate);
            Place(track.rectTransform, 0f, -10f, SliderWidth, 8f);

            RectTransform fillArea = NewRect(root, "FillArea");
            Place(fillArea, 0f, -10f, SliderWidth, 8f);
            Image fill = AddImage(fillArea, "Fill", V5Theme.Signal);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            fill.rectTransform.sizeDelta = Vector2.zero;

            RectTransform handleArea = NewRect(root, "HandleArea");
            Stretch(handleArea);
            Image handle = AddImage(handleArea, "Handle", V5Theme.Paper);
            handle.rectTransform.sizeDelta = new Vector2(14f, 0f);

            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            ColorBlock colors = slider.colors;
            colors.selectedColor = V5Theme.Signal;
            colors.highlightedColor = V5Theme.Signal;
            slider.colors = colors;

            value = AddText(row, "Value", "100%", _numberFont, LabelSize, V5Theme.Mist, TextAlignmentOptions.MidlineRight,
                SliderX + SliderWidth + 10f, 0f, 90f, RowHeight);
            return slider;
        }

        private Toggle AddToggleRow(RectTransform parent, string label, float y)
        {
            RectTransform row = NewRect(parent, "ToggleRun");
            Place(row, 0f, y, ColumnWidth + 300f, RowHeight);
            Image box = AddImage(row, "Box", V5Theme.Slate);
            box.raycastTarget = true;
            Place(box.rectTransform, 0f, -RowHeight * 0.5f + 16f, 32f, 32f);
            Image check = AddImage(box.transform, "Check", V5Theme.Signal);
            Place(check.rectTransform, 7f, -7f, 18f, 18f);
            AddText(row, "Label", label, _bodyFont, LabelSize, V5Theme.Paper, TextAlignmentOptions.MidlineLeft,
                48f, 0f, ColumnWidth + 240f, RowHeight);

            var toggle = box.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            ColorBlock colors = toggle.colors;
            colors.selectedColor = new Color(1.5f, 1.5f, 1.5f, 1f);
            colors.highlightedColor = new Color(1.5f, 1.5f, 1.5f, 1f);
            colors.colorMultiplier = 1.5f;
            toggle.colors = colors;
            return toggle;
        }

        // ───────────── 기본 도구 ─────────────

        private static GameObject BuildCanvas(Transform parent)
        {
            var go = new GameObject("PauseCanvas", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return go;
        }

        private RectTransform NewPage(string name)
        {
            RectTransform page = NewRect(_root.transform, name);
            Place(page, ColumnX, 0f, ColumnWidth, ReferenceHeight);
            return page;
        }

        private static RectTransform NewRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        // 부모 왼쪽 위 기준 배치 (x 오른쪽 +, y 아래 -)
        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Image AddImage(Transform parent, string name, Color color)
        {
            RectTransform rt = NewRect(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI AddText(Transform parent, string name, string text, TMP_FontAsset font, float size,
            Color color, TextAlignmentOptions align, float x, float y, float w, float h)
        {
            RectTransform rt = NewRect(parent, name);
            Place(rt, x, y, w, h);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
            {
                tmp.font = font;
            }

            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
