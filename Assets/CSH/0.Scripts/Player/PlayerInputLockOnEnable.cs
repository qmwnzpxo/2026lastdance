using UnityEngine;

/// <summary>
/// 이 컴포넌트가 붙은 UI 오브젝트가 켜져 있는 동안 플레이어 조작을 막는다.
/// 막고 싶은 UI 패널(SetActive로 켜고 끄는 오브젝트)에 붙이기만 하면 된다.
/// </summary>
public class PlayerInputLockOnEnable : MonoBehaviour
{
    void OnEnable()  => PlayerInputLock.SetLocked(this, true);
    void OnDisable() => PlayerInputLock.SetLocked(this, false);
}
