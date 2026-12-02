using Cysharp.Threading.Tasks;
using System.Threading;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// ※ 카메라 구조를 크게 바꾸거나 연출을 추가할 때는 같은 폴더의 CameraRefactorPlan.md 를 먼저 읽을 것

public class CameraFollow : MonoBehaviour
{
    [Header("메인 카메라")]
    [SerializeField] private Camera mainCamera;
    private CinemachineBrain cmBrain;
    private PixelPerfectCamera _pixelPerfect; // 메인 카메라의 URP Pixel Perfect (cmGamePlay 출력 크기 보정용)
    float defaultBlendTime;

    [Header("버추얼 카메라")]
    [SerializeField] private CinemachineCamera cmZoom;
    [SerializeField] private CinemachineCamera cmGamePlay;

    [Header("줌 설정")]
    [SerializeField] private float duration = 3f;
    [SerializeField] private float fromOrtho = 1.5f;
    [SerializeField] private float toOrtho = 8.4375f;
    [Tooltip("인트로 줌 최종 크기(toOrtho)가 게임플레이 카메라 크기와 다를 때, 전환 전에 맞추는 시간")]
    [SerializeField] private float introSettleDuration = 0.5f;

    public Transform target;
    bool isZooming = false;
    bool isfirstZooming = false;
    CinemachineFollow cinemachineFollow;    // cmZoom의 Follow
    private CinemachineFollow _gameplayFollow;

    // 인스펙터에 설정된 댐핑 (복구 기준). 고정값 1로 덮어쓰지 않기 위해 시작 시 저장
    private Vector3 _gameplayBaseDamping = Vector3.one;
    private Vector3 _zoomBaseDamping = Vector3.one;

    private CancellationTokenSource zoom_cts;

    private CancellationTokenSource _lockdownCts;
    private float _savedOrthoSize;
    private bool _isLockdown = false;
    private bool _lockdownExiting = false; // 락다운 해제 줌아웃 진행 중
    private Transform _lockdownPivot;

    // 카메라 흔들림(지진) 기능용 CancellationTokenSource
    private CancellationTokenSource shakeCts;

    [Header("대시 후 댐핑 복구 (핑크 대시)")]
    [Tooltip("대시가 끝난 뒤 낮은 댐핑을 유지하는 시간 (초)")]
    [SerializeField] private float dashDampingHold = 0.1f;
    [Tooltip("유지가 끝난 뒤 인스펙터 댐핑으로 부드럽게 되돌리는 시간 (초)")]
    [SerializeField] private float dashDampingRecover = 0.2f;
    private CancellationTokenSource _dashDampingCts;

    [Header("달리기 댐핑")]
    [Tooltip("달리기 중 게임플레이 카메라 댐핑 배율 (낮을수록 빨리 따라옴, 1 = 변화 없음)")]
    [SerializeField, Range(0f, 1f)] private float runDampingScale = 0.4f;
    [Tooltip("달리기 시작/종료 시 댐핑이 목표 배율까지 바뀌는 시간 (초)")]
    [SerializeField] private float runDampingBlendTime = 0.3f;
    private PlayerState _playerState;
    private PlayerMove _playerMove;
    private float _dashDampingScale = 1f; // 대시가 SetCameraDumping으로 지정한 배율
    private float _runDampingScale = 1f;  // 달리기 상태에 따라 부드럽게 변하는 배율

    public static bool ZoomRequest { get; set; } = false;



    // ────────────────────────────────────────
    #region 초기화 
    private void Awake()
    {
        if (target == null)
            target = FindFirstObjectByType<PlayerMove>().transform;

        cmZoom.Follow = target;
        cmGamePlay.Follow = target;
        _playerState = target.GetComponent<PlayerState>();
        _playerMove = target.GetComponent<PlayerMove>();

        cmBrain = mainCamera.GetComponent<CinemachineBrain>();
        _pixelPerfect = mainCamera.GetComponent<PixelPerfectCamera>();
        defaultBlendTime = cmBrain.DefaultBlend.Time;
        try
        {
            cinemachineFollow = cmZoom.GetComponent<CinemachineFollow>();
        }
        catch (System.Exception e)
        {
            Debug.LogError("CinemachineFollow 컴포넌트를 찾을 수 없습니다: " + e.Message);
        }

        _gameplayFollow = cmGamePlay.GetComponent<CinemachineFollow>();
        if (_gameplayFollow != null) _gameplayBaseDamping = _gameplayFollow.TrackerSettings.PositionDamping;
        if (cinemachineFollow != null) _zoomBaseDamping = cinemachineFollow.TrackerSettings.PositionDamping;
    }

    private void Start()
    {
        cmZoom.gameObject.SetActive(false);
        cmGamePlay.gameObject.SetActive(true);
        SnapToTarget(); // 씬 시작 시 배치 위치에서 플레이어까지 댐핑으로 끌려오는 것 방지
#if UNITY_EDITOR
        if(ZoomRequest)
#endif
            startWhenZoom().Forget();

    }
    #endregion

    // ──────────────────────────────────────
    #region 생명주기
    private void LateUpdate()
    {
        if (isfirstZooming == false)
        {
            isfirstZooming = true;
        }
    }

    private void Update()
    {
#if UNITY_EDITOR
    if (Input.GetKeyDown(KeyCode.R)&&!isZooming)
            ZoomCamera(fromOrtho, toOrtho, duration);
#endif
        UpdateRunDamping();
  }
    #endregion

    // ────────────────────────────────────
    #region 줌 
    public void Zoom(float targetOrtho, float zoomDuration)
    {
        if(isZooming) return; // 이미 줌 중이면 무시
        ZoomCamera(cmZoom.Lens.OrthographicSize, targetOrtho, zoomDuration);
    }

    private bool _introZoomSuppressed = false;

    /// <summary>
    /// 씬 시작 인트로 줌을 건너뛴다. 이어하기로 락다운을 복원할 때(LockdownRoom.RestoreLockdown) 호출.
    /// 인트로 줌이 끝나면서 cmZoom을 꺼 버려 락다운 카메라 고정이 풀리는 것 방지.
    /// </summary>
    public void SuppressIntroZoom() => _introZoomSuppressed = true;

    async UniTask startWhenZoom()
    {
        if (_introZoomSuppressed) return;
        await UniTask.Delay(50, cancellationToken:this.destroyCancellationToken);
        if (_introZoomSuppressed || _isLockdown) return;
        Debug.Log("zoomStart");
        ZoomCamera(fromOrtho, toOrtho, duration);

        return;
    }

    private void ZoomCamera(float from, float to, float zoomDuration)
    {
        cmBrain.DefaultBlend.Time = 0f;
        // 기존 줌 취소 후 새 줌 시작 → 동시 실행 없음
        zoom_cts?.Cancel();
        zoom_cts?.Dispose();
        zoom_cts = new CancellationTokenSource();
        ZoomAsync(from, to, zoomDuration, zoom_cts.Token).Forget();
    }

    private async UniTaskVoid ZoomAsync(float from, float to, float zoomDuration, CancellationToken ct)
    {
        isZooming = true;
        SyncGameplayLensToOutput(); // 인트로 끝 컷 전환 프레임에 줌이 튀지 않도록 (락다운 진입과 같은 이유)

        cmBrain.DefaultBlend.Time = 0f;
        SetZoomDamping(0f);
        SetZoomOrtho(from);
        cmZoom.gameObject.SetActive(true);

        // 렌더 프레임마다 갱신 (FixedUpdate 주기 계단 현상 방지)
        float timer = 0f;
        while (timer < zoomDuration)
        {
            bool canceled = await UniTask
                .Yield(PlayerLoopTiming.Update, ct)
                .SuppressCancellationThrow();
            // 취소 = 새 줌이 cmZoom을 이어받았거나 파괴됨 → 정리하지 않는다
            if (canceled) return;

            timer += Time.deltaTime;
            float smoothT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / zoomDuration));
            SetZoomOrtho(Mathf.Lerp(from, to, smoothT));
            cinemachineFollow.FollowOffset.y = Mathf.Lerp(0f, 1f, smoothT);
        }
        SetZoomOrtho(to);
        cinemachineFollow.FollowOffset.y = 1f;

        // 최종 크기가 게임플레이 카메라와 다르면 컷 전에 부드럽게 맞춘다 (안 맞추면 전환 순간 크기가 튐)
        float gameplayOrtho = GameplayOutputOrtho();
        if (!Mathf.Approximately(to, gameplayOrtho))
        {
            if (await AnimateZoomOrtho(to, gameplayOrtho, introSettleDuration, ct)) return;
        }

        RestoreZoomDamping();
        isZooming = false;
        await CutToGameplayAsync(ct);
    }

    /// <summary>
    /// cmZoom → cmGamePlay 전환.
    /// 브레인 기본 블렌드(Custom 0→0 커브)를 타면 1초간 멈췄다가 한 번에 튀므로,
    /// 게임플레이 카메라를 줌 카메라의 현재 위치로 맞춘 뒤 컷 전환한다.
    /// 이후 게임플레이 카메라의 댐핑으로 타겟까지 부드럽게 따라간다.
    /// 반환값: 취소 여부
    /// </summary>
    private async UniTask<bool> CutToGameplayAsync(CancellationToken ct)
    {
        var zoomState = cmZoom.State;
        cmGamePlay.ForceCameraPosition(zoomState.GetFinalPosition(), zoomState.GetFinalOrientation());

        cmBrain.DefaultBlend.Time = 0f;
        cmZoom.gameObject.SetActive(false);

        // 브레인이 컷을 처리한 뒤(LateUpdate 이후)에 블렌드 시간 복구
        bool canceled = await UniTask
            .Yield(PlayerLoopTiming.PostLateUpdate, ct)
            .SuppressCancellationThrow();
        if (canceled) return true;

        cmBrain.DefaultBlend.Time = defaultBlendTime;
        return false;
    }

    /// <summary>
    /// 다음 프레임에 댐핑 없이 타겟 위치로 즉시 이동시킨다.
    /// 플레이어 순간이동(컷씬 스킵·텔레포트) 직후 호출 → 빈 배경이 보이며 끌려가는 현상 방지.
    /// </summary>
    public void SnapToTarget()
    {
        if (cmGamePlay != null) cmGamePlay.PreviousStateIsValid = false;
        if (cmZoom != null) cmZoom.PreviousStateIsValid = false;
    }

    /// <summary>씬의 CameraFollow를 찾아 SnapToTarget 호출 (외부 스크립트용)</summary>
    public static void SnapMainToTarget()
    {
        var cf = FindFirstObjectByType<CameraFollow>();
        if (cf != null) cf.SnapToTarget();
    }

    /// <summary>
    /// 대시용 게임플레이 카메라 댐핑 배율. 인스펙터 댐핑(x·y)에 곱한다. 1 = 인스펙터 값으로 복구.
    /// cmZoom(인트로·락다운)은 CameraFollow가 직접 관리하므로 건드리지 않는다
    /// (락다운 중 대시가 cmZoom 댐핑을 바꾸면 복귀 끝 컷 전환에서 위치가 튐).
    /// </summary>
    public void SetCameraDumping(float scale)
    {
        _dashDampingScale = scale;
        ApplyGameplayDamping();
    }

    /// <summary>
    /// 달리기 중이면 runDampingScale, 아니면 1을 향해 runDampingBlendTime 동안 부드럽게 이동.
    /// 대시 배율과는 독립적으로 관리하고, 적용은 둘 중 낮은(더 빨리 따라오는) 값으로 한다.
    /// </summary>
    private void UpdateRunDamping()
    {
        // 실제 이동 속도 기준: 공중에서는 도약 때 유지한 달리기 속도가 있을 때만 달리기 댐핑
        // (방향키를 놓아도 속도가 유지되면 카메라도 계속 빠르게 따라가고, 공중에서 새로 켠 달리기엔 반응하지 않음)
        bool running = _playerMove != null
            ? _playerMove.IsRunSpeedActive
            : _playerState != null && _playerState.isPowerRun;
        float targetScale = running ? runDampingScale : 1f;
        if (Mathf.Approximately(_runDampingScale, targetScale)) return;

        float speed = runDampingBlendTime > 0f
            ? (1f - runDampingScale) / runDampingBlendTime
            : float.MaxValue;
        _runDampingScale = Mathf.MoveTowards(_runDampingScale, targetScale, speed * Time.deltaTime);
        ApplyGameplayDamping();
    }

    private void ApplyGameplayDamping()
    {
        if (_gameplayFollow == null) return;
        float scale = Mathf.Min(_dashDampingScale, _runDampingScale);
        _gameplayFollow.TrackerSettings.PositionDamping = new Vector3(
            _gameplayBaseDamping.x * scale, _gameplayBaseDamping.y * scale, _gameplayBaseDamping.z);
    }

    /// <summary>
    /// 순간이동형 대시(핑크)가 끝난 뒤 호출. 낮은 댐핑(scale)을 dashDampingHold 동안 유지한 뒤
    /// dashDampingRecover 동안 인스펙터 값(배율 1)으로 부드럽게 되돌린다.
    /// 대시가 한 물리 프레임에 끝나 댐핑을 바로 복구하면 낮은 댐핑 효과가 없기 때문.
    /// 다시 호출되면(연속 대시) 진행 중인 복구를 버리고 처음부터 다시 시작한다.
    /// </summary>
    public void HoldThenRestoreDamping(float scale)
    {
        _dashDampingCts?.Cancel();
        _dashDampingCts?.Dispose();
        _dashDampingCts = new CancellationTokenSource();
        HoldThenRestoreDampingAsync(scale, _dashDampingCts.Token).Forget();
    }

    private async UniTaskVoid HoldThenRestoreDampingAsync(float scale, CancellationToken ct)
    {
        SetCameraDumping(scale);

        // 유지
        float timer = 0f;
        while (timer < dashDampingHold)
        {
            if (await UniTask.Yield(PlayerLoopTiming.Update, ct).SuppressCancellationThrow()) return;
            timer += Time.deltaTime;
        }

        // 부드럽게 복구 (댐핑은 따라가는 속도만 바꾸므로 값이 변해도 위치가 튀지 않음)
        timer = 0f;
        while (timer < dashDampingRecover)
        {
            if (await UniTask.Yield(PlayerLoopTiming.Update, ct).SuppressCancellationThrow()) return;
            timer += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / dashDampingRecover));
            SetCameraDumping(Mathf.Lerp(scale, 1f, t));
        }

        SetCameraDumping(1f);
    }
#endregion

    // ────────────────────────────────────
    #region 락다운 카메라

    /// <summary>
    /// 락다운 시작
    /// roomCenter - 카메라가 바라볼 위치, targetOrtho - 락다운 시 카메라 크기, duration - 전환 시간
    /// </summary>
    public void StartLockdown(Transform roomCenter, float targetOrtho, float duration)
    {
        if (_isLockdown) return;
        _isLockdown = true;

        _lockdownCts?.Cancel();
        _lockdownCts?.Dispose();
        _lockdownCts = new CancellationTokenSource();

        LockdownEnterAsync(roomCenter, targetOrtho, duration, _lockdownCts.Token).Forget();
    }

    // 락다운 해제
    public void EndLockdown(float duration = 1f)
    {
        if (!_isLockdown) return;
        _isLockdown = false;

        _lockdownCts?.Cancel();
        _lockdownCts?.Dispose();
        _lockdownCts = new CancellationTokenSource();

        LockdownExitAsync(duration, _lockdownCts.Token).Forget();
    }

    // 락다운 중 cmZoom이 따라가는 피벗.
    // 위치 이동과 줌을 같은 곡선으로 직접 움직여서, 순간이동이나 둘의 박자 차이가 없게 한다.
    private Transform LockdownPivot
    {
        get
        {
            if (_lockdownPivot == null)
                _lockdownPivot = new GameObject("LockdownCameraPivot").transform;
            return _lockdownPivot;
        }
    }

    private async UniTaskVoid LockdownEnterAsync(
        Transform roomCenter, float targetOrtho, float duration, CancellationToken ct)
    {
        // 해제 연출 도중 재진입(레드대쉬 재생 등)이면 현재 상태에서 이어서 시작
        bool resuming = _lockdownExiting;
        _lockdownExiting = false;

        // 렌즈 원본값(Lens)이 아니라 Pixel Perfect 보정 후 실제 화면 크기 기준
        // (원본값으로 복귀하면 cmGamePlay로 컷 전환되는 순간 보정 크기로 줌이 튐)
        if (!resuming)
        {
            SyncGameplayLensToOutput(); // cmGamePlay가 라이브인 지금 맞춰 둬야 대기 중 상태도 보정 크기로 계산됨
            _savedOrthoSize = GameplayOutputOrtho();
        }

        float fromOrthoSize = resuming ? cmZoom.Lens.OrthographicSize : GameplayOutputOrtho();
        // 시작점 = 지금 화면이 보고 있는 위치 → 진입 순간 카메라가 튀지 않음
        Vector3 fromPos = resuming ? LockdownPivot.position : CurrentZoomPivotPosition();

        var pivot = LockdownPivot;
        pivot.position = fromPos;

        cmZoom.Follow = pivot;
        SetZoomDamping(0f); // 피벗이 이미 부드럽게 움직이므로 댐핑을 겹치지 않는다
        cmBrain.DefaultBlend.Time = 0f;
        SetZoomOrtho(fromOrthoSize);
        if (!cmZoom.gameObject.activeSelf)
        {
            cmZoom.PreviousStateIsValid = false;
            cmZoom.gameObject.SetActive(true);
        }

        await AnimateLockdownAsync(fromPos, () => roomCenter.position, fromOrthoSize, targetOrtho, duration, ct);
    }

    private async UniTaskVoid LockdownExitAsync(float duration, CancellationToken ct)
    {
        _lockdownExiting = true;

        Vector3 fromPos = LockdownPivot.position;
        float fromOrthoSize = cmZoom.Lens.OrthographicSize;

        // 끝점 = 게임플레이 카메라가 실제로 있을 위치 (플레이어가 움직여도 매 프레임 갱신)
        bool canceled = await AnimateLockdownAsync(
            fromPos, GameplayEquivalentPivotPosition, fromOrthoSize, _savedOrthoSize, duration, ct);

        // 취소됐다면 다른 전환(재진입)이 카메라를 이어받은 상태 → 정리하지 않는다
        if (canceled) return;

        _lockdownExiting = false;
        RestoreZoomDamping(); // 게임플레이 카메라 댐핑은 대시가 관리하므로 건드리지 않음
        isZooming = false;
        await CutToGameplayAsync(ct);
        if (cmZoom != null && !_isLockdown) cmZoom.Follow = target;
    }

    // 피벗 위치와 렌즈 크기를 같은 SmoothStep 곡선으로 함께 보간. 반환값: 취소 여부
    private async UniTask<bool> AnimateLockdownAsync(
        Vector3 fromPos, System.Func<Vector3> toPos,
        float fromOrthoSize, float toOrthoSize, float duration, CancellationToken ct)
    {
        var pivot = LockdownPivot;
        float timer = 0f;

        while (timer < duration)
        {
            bool canceled = await UniTask
                .Yield(PlayerLoopTiming.Update, ct)
                .SuppressCancellationThrow();
            if (canceled) return true;

            timer += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / duration));
            pivot.position = Vector3.Lerp(fromPos, toPos(), t);
            SetZoomOrtho(Mathf.Lerp(fromOrthoSize, toOrthoSize, t));
        }

        pivot.position = toPos();
        SetZoomOrtho(toOrthoSize);
        return ct.IsCancellationRequested;
    }

    // 현재 화면 위치를 cmZoom이 그대로 재현하려면 피벗이 있어야 할 위치
    private Vector3 CurrentZoomPivotPosition()
    {
        Vector3 cam = mainCamera.transform.position;
        Vector3 offset = cinemachineFollow != null ? cinemachineFollow.FollowOffset : Vector3.zero;
        return new Vector3(cam.x - offset.x, cam.y - offset.y, target.position.z);
    }

    // 게임플레이 카메라가 보는 위치를 cmZoom이 재현하려면 피벗이 있어야 할 위치
    private Vector3 GameplayEquivalentPivotPosition()
    {
        var gameFollow = cmGamePlay.GetComponent<CinemachineFollow>();
        Vector3 gameOffset = gameFollow != null ? gameFollow.FollowOffset : Vector3.zero;
        Vector3 zoomOffset = cinemachineFollow != null ? cinemachineFollow.FollowOffset : Vector3.zero;
        Vector3 p = target.position;
        return new Vector3(p.x + gameOffset.x - zoomOffset.x, p.y + gameOffset.y - zoomOffset.y, p.z);
    }

    /// <summary>cmZoom 위치 댐핑 x·y 지정 (z는 인스펙터 값 유지)</summary>
    private void SetZoomDamping(float value)
    {
        if (cinemachineFollow != null)
            cinemachineFollow.TrackerSettings.PositionDamping = new Vector3(value, value, _zoomBaseDamping.z);
    }

    /// <summary>cmZoom 댐핑을 인스펙터 값으로 복구</summary>
    private void RestoreZoomDamping()
    {
        if (cinemachineFollow != null)
            cinemachineFollow.TrackerSettings.PositionDamping = _zoomBaseDamping;
    }

    // 렌더 프레임마다(Update) 렌즈를 갱신해 FixedUpdate 주기로 인한 계단 현상을 없앤다.
    // 반환값: 취소 여부
    private async UniTask<bool> AnimateZoomOrtho(float from, float to, float duration, CancellationToken ct)
    {
        if (duration <= 0f)
        {
            SetZoomOrtho(to);
            return ct.IsCancellationRequested;
        }

        float timer = 0f;
        while (timer < duration)
        {
            bool canceled = await UniTask
                .Yield(PlayerLoopTiming.Update, ct)
                .SuppressCancellationThrow();
            if (canceled) return true;

            timer += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / duration));
            SetZoomOrtho(Mathf.Lerp(from, to, t));
        }
        return false;
    }

    /// <summary>
    /// cmGamePlay가 실제로 화면에 내보내는 크기.
    /// cmGamePlay의 CinemachinePixelPerfect 확장은 라이브일 때만 렌즈 크기를 픽셀 퍼펙트 값으로 보정하므로,
    /// 라이브가 아닐 때(락다운·인트로 중)에도 같은 보정값을 직접 계산한다.
    /// cmZoom은 확장이 없어 원본 크기 그대로 나가므로, cmZoom을 이 값으로 끝내야 컷 전환 순간 줌이 튀지 않는다.
    /// </summary>
    private float GameplayOutputOrtho()
    {
        float size = cmGamePlay.Lens.OrthographicSize;
        if (_pixelPerfect != null && _pixelPerfect.isActiveAndEnabled
            && cmGamePlay.TryGetComponent(out CinemachinePixelPerfect ext) && ext.enabled)
        {
            // 첫 렌더 전에는 Pixel Perfect 내부 값이 계산되지 않아 0이 나올 수 있음 → 원본 값 유지
            float corrected = _pixelPerfect.CorrectCinemachineOrthoSize(size);
            if (corrected > 0f) size = corrected;
        }
        return size;
    }

    /// <summary>
    /// cmGamePlay 렌즈 원본 값을 보정값으로 맞춘다.
    /// 브레인(Smart Update)은 컷 전환 프레임에 cmGamePlay를 다시 계산하지 않고 대기 중 상태를 그대로 내보내는데,
    /// 대기 중(라이브 아님)에는 CinemachinePixelPerfect가 보정하지 않아 원본 크기가 한 프레임 출력된다.
    /// 원본 값을 미리 보정값으로 맞춰 두면 라이브·대기 상태의 크기가 같아진다. 보정은 멱등이라 반복 적용해도 값이 변하지 않는다.
    /// cmZoom으로 넘기기 전(락다운 진입·인트로 시작)에 호출할 것.
    /// </summary>
    private void SyncGameplayLensToOutput()
    {
        var lens = cmGamePlay.Lens;
        lens.OrthographicSize = GameplayOutputOrtho();
        cmGamePlay.Lens = lens;
    }

    private void SetZoomOrtho(float size)
    {
        var lens = cmZoom.Lens;
        lens.OrthographicSize = size;
        cmZoom.Lens = lens;
    }

    #endregion

    // ────────────────────────────────────
    #region 카메라 흔들림 (지진 효과)
    /// <summary>
    /// 지정된 강도와 시간동안 카메라를 흔듭니다.
    /// </summary>
    public void ShakeCamera(float duration, float magnitude)
    {
        shakeCts?.Cancel();
        shakeCts?.Dispose();
        shakeCts = new CancellationTokenSource();
        ShakeAsync(duration, magnitude, shakeCts.Token).Forget();
    }

    private async UniTaskVoid ShakeAsync(float duration, float magnitude, CancellationToken ct)
    {
        float elapsed = 0f;
        
        var followZoom = cmZoom.GetComponent<CinemachineFollow>();
        var followGame = cmGamePlay.GetComponent<CinemachineFollow>();

        Vector3 originalOffsetZoom = followZoom != null ? followZoom.FollowOffset : Vector3.zero;
        Vector3 originalOffsetGame = followGame != null ? followGame.FollowOffset : Vector3.zero;

        while (elapsed < duration && !ct.IsCancellationRequested)
        {
            float xOffset = Random.Range(-1f, 1f) * magnitude;
            float yOffset = Random.Range(-1f, 1f) * magnitude;

            if (followZoom != null)
            {
                followZoom.FollowOffset = new Vector3(originalOffsetZoom.x + xOffset, originalOffsetZoom.y + yOffset, originalOffsetZoom.z);
            }
            if (followGame != null)
            {
                followGame.FollowOffset = new Vector3(originalOffsetGame.x + xOffset, originalOffsetGame.y + yOffset, originalOffsetGame.z);
            }

            elapsed += Time.deltaTime;
            await UniTask.Yield(PlayerLoopTiming.Update, ct);
        }

        // 오프셋 원상 복구
        if (followZoom != null) followZoom.FollowOffset = originalOffsetZoom;
        if (followGame != null) followGame.FollowOffset = originalOffsetGame;
    }
    #endregion

    private void OnDestroy()
    {
        zoom_cts?.Cancel();
        zoom_cts?.Dispose();
        _lockdownCts?.Cancel();
        _lockdownCts?.Dispose();
        if (_lockdownPivot != null) Destroy(_lockdownPivot.gameObject);
        shakeCts?.Cancel();
        shakeCts?.Dispose();
        _dashDampingCts?.Cancel();
        _dashDampingCts?.Dispose();
    }
}