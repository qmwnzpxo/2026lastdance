using Michsky.UI.Heat;
using UnityEngine;

/// <summary>
/// 설정창의 Heat UI 스위치를 달리기 토글 설정(RunSettings)에 연결한다.
/// 스위치 오브젝트나 그 부모(Settings Element)에 붙이면 된다. On = 토글, Off = 홀드.
/// </summary>
public class RunToggleOption : MonoBehaviour
{
    private SwitchManager _switch;

    private void Start()
    {
        _switch = FindSwitch();
        if (_switch == null)
        {
            Debug.LogError("[RunToggleOption] 하위에서 동작하는 스위치(SwitchManager + Animator)를 찾지 못했습니다. " +
                           "'Settings Element (Switch)' 프리팹을 사용해 주세요.", this);
            return;
        }

        // 스위치의 Awake 이후에 저장된 값을 표시에 반영
        _switch.isOn = RunSettings.ToggleRun;
        _switch.UpdateUI();
        _switch.onValueChanged.AddListener(SetToggleRun);
    }

    private void OnDestroy()
    {
        if (_switch != null) _switch.onValueChanged.RemoveListener(SetToggleRun);
    }

    // Animator가 없는 SwitchManager(스크립트만 추가한 경우)는 동작하지 않으므로 제외
    private SwitchManager FindSwitch()
    {
        foreach (var candidate in GetComponentsInChildren<SwitchManager>(true))
            if (candidate.TryGetComponent<Animator>(out _)) return candidate;
        return null;
    }

    private void SetToggleRun(bool isOn) => RunSettings.ToggleRun = isOn;
}
