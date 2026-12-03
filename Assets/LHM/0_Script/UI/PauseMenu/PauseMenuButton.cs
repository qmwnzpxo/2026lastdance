using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnMachine.UI
{
    /// <summary>
    /// 일시정지 메뉴 버튼의 강조 표시. 선택(키보드)·마우스 올림을 하나로 다룬다:
    /// 마우스가 올라가면 그 버튼을 선택 상태로 만들고, 선택된 버튼만 노란 띠·밝은 글자·살짝 오른쪽으로.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenuButton : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        private const float ActiveOffsetX = 14f; // 선택 시 글자 밀림 (px, 기준 해상도 1920x1080)

        private Image _accent;
        private TextMeshProUGUI _label;
        private RectTransform _content;
        private Color _idleText;
        private Color _activeText;
        private bool _isSelected;

        /// <summary>표시 요소를 연결한다 (PauseMenuView 가 만들 때 1회).</summary>
        public void Init(Image accent, TextMeshProUGUI label, RectTransform content, Color idleText, Color activeText)
        {
            _accent = accent;
            _label = label;
            _content = content;
            _idleText = idleText;
            _activeText = activeText;
            Refresh();
        }

        private void OnEnable()
        {
            EventSystem system = EventSystem.current;
            _isSelected = system != null && system.currentSelectedGameObject == gameObject;
            Refresh();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
            Refresh();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            EventSystem system = EventSystem.current;
            if (system != null)
            {
                system.SetSelectedGameObject(gameObject);
            }
        }

        private void Refresh()
        {
            if (_accent == null || _label == null || _content == null)
            {
                return;
            }

            _accent.enabled = _isSelected;
            _label.color = _isSelected ? _activeText : _idleText;
            _content.anchoredPosition = new Vector2(_isSelected ? ActiveOffsetX : 0f, 0f);
        }
    }
}
