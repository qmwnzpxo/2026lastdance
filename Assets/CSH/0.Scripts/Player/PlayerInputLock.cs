using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 외부(UI 등)에서 플레이어 조작을 막는 API.
/// 잠겨 있는 동안 플레이어는 대화 중과 똑같이 멈춘다 (이동·점프·대시·공격 입력 무시, 진행 중 대시 중단, 수평 정지, 중력만 작용).
///
/// 사용 예 (UI 스크립트):
///   void OnEnable()  => PlayerInputLock.SetLocked(this, true);
///   void OnDisable() => PlayerInputLock.SetLocked(this, false);
///
/// 잠근 쪽(source)별로 기록하므로 UI 여러 개가 동시에 열려 있으면 전부 풀려야 다시 움직인다.
/// source가 파괴되면 자동으로 풀린다.
/// </summary>
public static class PlayerInputLock
{
    private static readonly HashSet<Object> _sources = new();

    /// <summary>source 기준으로 플레이어 조작을 잠그거나(true) 푼다(false).</summary>
    public static void SetLocked(Object source, bool locked)
    {
        if (source == null) return;
        if (locked) _sources.Add(source);
        else _sources.Remove(source);
    }

    /// <summary>하나라도 잠겨 있으면 true.</summary>
    public static bool IsLocked
    {
        get
        {
            if (_sources.Count == 0) return false;
            _sources.RemoveWhere(s => s == null); // 잠근 채로 파괴된 UI 정리
            return _sources.Count > 0;
        }
    }

    /// <summary>모든 잠금 해제 (씬 전환·리스폰 등 비상용)</summary>
    public static void ClearAll() => _sources.Clear();

    // 도메인 리로드를 끈 에디터 설정에서도 플레이 시작 시 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => _sources.Clear();
}
