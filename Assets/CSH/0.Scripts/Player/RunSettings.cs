using UnityEngine;

/// <summary>
/// 달리기 입력 방식 설정. PlayerPrefs에 저장되어 씬이 바뀌거나 게임을 다시 켜도 유지된다.
/// </summary>
public static class RunSettings
{
    private const string Key = "Option_ToggleRun";

    /// <summary>true = 토글(Shift를 누를 때마다 전환), false = 홀드(누르는 동안만). 기본값 홀드</summary>
    public static bool ToggleRun
    {
        get => PlayerPrefs.GetInt(Key, 0) == 1;
        set
        {
            PlayerPrefs.SetInt(Key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
