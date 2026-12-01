using Michsky.UI.Heat;
using UnityEngine;

/// <summary>
/// 메인 메뉴 이어하기 버튼에 붙인다. 이어할 저장이 없으면 버튼을 비활성(회색) 상태로 둔다.
/// 클릭 동작은 버튼 OnClick → SectionSaveButton.Continue()로 연결.
/// </summary>
[DefaultExecutionOrder(-50)] // ButtonManager.OnEnable보다 먼저 값을 정해야 처음부터 비활성 표시가 된다
[RequireComponent(typeof(ButtonManager))]
public class MainMenuContinueButton : MonoBehaviour
{
    private void OnEnable() => GetComponent<ButtonManager>().isInteractable = SectionSave.HasSave;
}
