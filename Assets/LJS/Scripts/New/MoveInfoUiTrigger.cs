using UnityEngine;

/// <summary>
/// Player 태그가 트리거 영역에 진입하면 지정된 게임 설명 오브젝트를 켜고,
/// 영역을 벗어나면 끄는 컴포넌트.
/// </summary>
public class AreaDescriptionTrigger : MonoBehaviour
{
    [Header("연결 오브젝트")]
    [Tooltip("등장시킬 게임 설명 오브젝트 (월드 UI, 말풍선, 안내 표지판 등)")]
    [SerializeField] private GameObject descriptionObject;

    [Header("위치 설정")]
    [Tooltip("체크하면 트리거 오브젝트의 위치(+오프셋)로 설명 오브젝트를 이동시킨 뒤 켭니다.")]
    [SerializeField] private bool moveToTriggerPosition = false;
    [SerializeField] private Vector3 positionOffset = new Vector3(0f, 1.5f, 0f);

    private bool isPlayerInside = false;

    private void Awake()
    {
        // 시작 시 설명 오브젝트가 꺼져 있도록 초기화
        if (descriptionObject != null)
        {
            descriptionObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        // 플레이어가 안에 있는 상태로 트리거가 꺼질 경우 설명 오브젝트도 함께 숨김
        if (isPlayerInside && descriptionObject != null)
        {
            descriptionObject.SetActive(false);
        }
        isPlayerInside = false;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player")) return;

        isPlayerInside = true;
        ShowDescription();
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag("Player")) return;

        isPlayerInside = false;
        HideDescription();
    }

    private void ShowDescription()
    {
        if (descriptionObject == null) return;

        if (moveToTriggerPosition)
        {
            descriptionObject.transform.position = transform.position + positionOffset;
        }

        descriptionObject.SetActive(true);
    }

    private void HideDescription()
    {
        if (descriptionObject == null) return;

        descriptionObject.SetActive(false);
    }
}