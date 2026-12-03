# docs/HANDOFF.md — 인수인계 문서

> 작업이 끝날 때마다 **덮어쓴다.** 이전 기록은 git 히스토리에 남는다.
> ⏰ 마감 모드 (AI_RULES 0장): 짧은 형식, Gemini 리뷰 생략. **커밋은 현민이 직접 한다.**

---

## 🐞 12/03: 보스 사망 자세 굳음 · C1 명중 오판 (현민 요청 2026-12-03, 기준 커밋 `b1b1d65`) — 🎮 현민 확인 대기

- **자동 테스트 (Claude batchmode, 현민 지시 "보스 테스트 돌려봐", 스크래치 격리 복사본·제품명 변경으로 세이브 분리 → 원본 프로젝트 미실행, 아래 1·3·4·5·6번 수정 전부 포함):**
  - 기존 자동 순회 (`BossBatchPlayTest.RunChapter1Play`): **실패 0 (52초) · Console 에러 0**. 컴파일 에러 0
  - 이번 수정 전용 테스트 (복사본에만 둔 `BossFixCheckRunner`, 원본에 없음): **29/29 통과 · Console 에러 0 (38초) / 같은 테스트를 수정 전 코드(`b1b1d65`)로 돌리면 11개 실패**
    - C1 판정: 대시 중·피격 무적 중 겹침 → 명중 아님(HP 그대로), 평상시 → 명중 + HP 100→95 (수정 전: 무적 중에도 명중)
    - 벽 충돌: 벽 앞 2.2 에서 `Stunned` 1.50초 ×1.20, Lending t0.40 정지(`lending_2`), 등 뒤로 간 플레이어를 안 돌아봄 → Resting 걷기 애니로 풀림 (수정 전: Stunned 안 들어가고 Punishable)
    - 그로기: 같은 자세·방향 고정 → 끝나면 풀림 (수정 전: Idle 자세, 플레이어 쪽으로 돌아봄)
    - 드론 되감기: 머리 + 몸체 2 파괴 뒤 → 머리·몸체 8/8 되살아나 궤도 이동 / 전부 파괴(풀 반환) 뒤 → 풀에서 빠져 다시 등장, 3.5초 동작 (수정 전: 머리 안 돌아옴, 전부 파괴 시 사라진 채)
    - 사망: 예고 중 처치 → Animator 꺼짐, 0.9초·1.8초 모두 `lending_5` → 2초 뒤 비활성화 (수정 전: Idle 그대로)
  - 한계: 빨강 칩·대시는 키 입력 대신 코드 호출(`CaptureRewind`/`RestoreRewind`, `isDashing`)로 흉내 냄 → 실제 조작·손맛은 현민 확인 필요. 2번(애니메이터 기관총 전이)은 에디터 작업이라 미포함. 복사본·로그 삭제함

| | 원인 (코드·애니메이터로 확인, 재현은 안 함) | 처리 |
|---|---|---|
| 사망 자세 | `DeadState` 가 `SetTrigger("Dead")` 만 하는데 `Boss.controller` 엔 Dead 상태·전이가 없음 (Dead 는 기관총 전이의 불가능 조건에만 있음). 그 직전 `ForceStopAllPatterns` 가 트리거를 지워 포격·짓밟기 예고 중 사망하면 그 자세로 2초 굳은 뒤 폭발 | `ResetAnimatorToIdle()` → `Lending` 직접 재생 (boss.md 2장 lending = 사망). 상태가 없으면 경고 + 예전 트리거 |
| C1 명중 | `OnChargeImpactCheck` 가 겹치기만 하면 `LastChargeHitPlayer = true`. `PlayerState.TakeDamage` 는 대시·피격 무적·빨강 칩 기록 중 무시 → 뚫고 지나가도 "명중"이라 C1 이 Brake→P3 없이 0.6초 틈으로 끝남 | TakeDamage 앞뒤 `PlayerState.currentHP` 비교 → 실제로 줄었을 때만 명중 (PlayerState 없는 대상은 예전대로) |

- **변경 파일:** `BossController.cs`, `BossAttackPatterns.cs` / **에디터 작업:** 없음
- **리스크:** `Lending → Idle` 은 종료 시간 전이 → 클립이 2초보다 짧으면 사라지기 전에 Idle 로 일어섬 (그러면 Lending 끝 프레임 유지 방식으로 바꿀지 결정). 피해 판정은 CSH `PlayerState.currentHP` 공개 필드에 의존
- **확인할 것 (Chapter_1_Boss):**
  1. P4 포격 자세·P3 짓밟기 예고 중 보스 처치(테스트 창 사망): 주저앉는 자세 → 2초 뒤 몸통 중심 폭발. Console 에 `사망 자세를 재생하지 못함` 없음
  2. C1 강제 → 돌진을 대시로 뚫고 지나감: `[Combo C1] 끝 (Completed)` 이고 Brake → 짓밟기까지 이어짐
  3. C1 돌진에 그냥 맞음: `끝 (ChargeHitPlayer)` → 짓밟기 없이 0.6초 틈 (예전과 같음). 피격 무적 중 다시 겹친 경우도 1회 맞았으면 명중 유지
- **커밋 제안:** `[fix] 보스 사망 시 공격 자세로 굳음, C1 돌진 명중을 실제 피해로 판정` — 위 2파일 + `HANDOFF.md`
- **추가 수정 (현민 승인):** `Lending → Idle` 전이가 Exit Time 0.5(=0.25초)·전이 0.25초라 사망 뒤 금방 일어섰음 → 사망 때 Animator 를 끄고 `Lending` 클립을 `SampleAnimation` 으로 직접 진행, 0.5초 뒤 끝 프레임(주저앉음) 유지 → 2초 뒤 폭발. 다른 곳(등장·P1 착지·드론 소환)의 Lending 은 그대로. 확인: 처치 후 2초 동안 일어서지 않음, 애니가 끊기지 않고 6프레임 재생

### 추가: 벽 충돌 Stunned · 기절/그로기 자세 (현민 요청 4·5번)

| | 원인 | 처리 |
|---|---|---|
| 4 | `EnterStunned()` 을 디버그 F3 만 호출 → 벽 충돌 기절이 Attacking 안의 레거시 1초 대기(×1.0) + P2 틈 0.6초. spec: Stunned 1.5초 ×1.2 | `BossFlowDriver` 가 `ChargeHitWall` 구독 → `EnterStunned()` (1.5초 = `BossFlowConfig`, ×1.2, → Resting). 콤보(C1·C4) 중 벽도 Stunned 로 끊김. 게이지가 차면 Groggy 가 우선 |
| 5 | 그로기 중 `FacePlayer` 가 계속 돌림, 자세는 Idle (spec: lending) | Stunned·Groggy 동안 `FacePlayer` 정지 + `HoldDownPose()`: `Lending` 을 0.4 지점(주저앉은 프레임, Exit Time 0.5 앞)에서 속도 0 으로 고정. 벗어나면 `ReleaseDownPose()` → Idle |

- **변경 파일:** `BossController.cs`, `Gimmick/BossFlowDriver.cs`, `Gimmick/Pattern/ComboPattern.cs`(주석만)
- **에디터 작업:** 없음 (보스 인스펙터 `v2 기절·그로기 자세` 에서 상태 이름·멈춤 지점 조정 가능)
- **리스크:** 예전 `ChargeStun`(Idle 0) 애니는 v2 에서 안 씀. 기절이 1초 → 1.5초로 늘고 뒤의 0.6초 틈이 없어짐 (총 1.6초 → 1.5초 + 휴식)
- **확인할 것:** ① P2 를 피해 벽 충돌 → 라벨 `Stunned 1.5s ×1.2`, 주저앉아 멈춤, 돌아보지 않음 → Resting 걷기 정상 ② 그때 공격 → 로그 `× 1.20` ③ F4·게이지 그로기 → 같은 자세 4초, 끝나면 Idle·다음 패턴 애니 정상 ④ 기절 중 게이지가 차면 Groggy 로 바뀜 ⑤ C1 돌진이 지나치기 전 벽 → Stunned (짓밟기 없음) ⑥ 기절·그로기 중 빨강 칩 되감기 → 자세 굳음 없음
- **커밋 제안:** `[fix] 돌진 벽 충돌을 Stunned 상태로, 기절·그로기 자세와 방향 고정` — 위 3파일 + `HANDOFF.md`

### 추가: 빨강 칩 되감기 때 드론 상태 복원 (현민 요청 6번)

- **원인:** 스냅샷이 드론 목록만 저장 → 되감기는 기록 중 새로 소환된 드론을 지우기만 하고, 저장 때 있던 드론이 기록 중 부서지면 그대로 사라짐 (보스 HP·위치는 되돌아가는데 드론만 안 돌아옴). 풀 재사용으로 같은 오브젝트가 새로 소환됐으면 새 상태가 그대로 남음
- **처리:** `ConductorDrone`·`BodyDrone` 에 `CaptureRewind`/`RestoreRewind` — 머리·몸체별 생존·HP·위치, 머리 궤도(경로 기록·pathTime·상승/궤도 단계), 몸체 흩어짐·개체 난수. 되감기 때 풀에 들어간 드론은 풀에서 빼 다시 켜고 등록 → 저장 상태로 덮어씀. 사격은 되감은 직후 바로 쏘지 않게 첫 발 전 한 주기 대기 (머리 3초·흩어진 몸체 최소 간격, 파도 사격은 원래 순번 지연)
- **변경 파일:** `BossController.cs`, `ConductorDrone.cs`, `BodyDrone.cs` / **에디터 작업:** 없음
- **리스크:** 사격 주기 중간 시점은 저장하지 않음 (되감은 뒤 주기가 처음부터). 지렁이 드론이 아닌 `BossDrone`(현재 씬 미사용)은 예전 동작
- **확인할 것 (2P, 보스 테스트 창 P6 강제):** ① 드론이 있을 때 빨강 칩 기록 → 몸체 몇 개·머리 파괴 → 재생: 머리·몸체가 저장 때 자리·HP 로 되살아나 줄지어 따라감 ② 머리만 부서진 상태에서 기록 → 몸체 몇 개 더 파괴 → 재생: 머리는 없고 몸체는 흩어진 채로 되살아나 사격 ③ 드론 전부 파괴(풀 반환) 뒤 재생 → 다시 나타나고, 이후 P6 는 드론을 다 부수기 전까지 대체(기관총) ④ 기록 중 새로 소환된 드론은 재생 때 사라짐 (예전과 같음) ⑤ Console 에 `Coroutine couldn't be started` 없음
- **커밋 제안:** `[fix] 빨강 칩 되감기 때 부서진 드론도 저장 상태로 복원` — 위 3파일 + `HANDOFF.md`

### 추가: BUG-031 보스가 바닥에서 뜸 (현민 요청, 재현 없이 코드로 확인)

- **원인 (코드·씬 값으로 확인, 재현은 안 함):** 보스 Rigidbody2D = Dynamic·중력 0·질량 1·Constraints 회전만. 걷기(`BossLocomotion`)·돌진·브레이크·레거시 휴식이 `linearVelocity.y` 를 그대로 둠 → 플레이어와 부딪혀 생긴 Y 속도가 중력 없이 계속 남아 떠오름. 보스의 의도된 높이 변화(P1 점프·등장 컷씬·되감기)는 전부 transform 직접 이동이라 물리 Y 는 쓸 일이 없음
- **처리:** v2 전투 시작(`Start`)에서 `rb2d.constraints |= FreezePositionY` + Y 속도 0. 보스 인스펙터 `Freeze Body Y`(기본 On)로 끌 수 있음. 레거시 흐름(시네마틱 씬)은 그대로
- **변경 파일:** `BossController.cs` / **에디터 작업:** 없음 (씬의 Rigidbody2D 값은 안 바꿈 — 런타임에만 적용)
- **리스크:** 위로 밀리지 않는 대신 플레이어가 보스 위·아래에서 부딪히면 플레이어만 밀림
- **자동 테스트 (Claude batchmode, 현민 지시 "보스 테스트 돌려봐", 스크래치 격리 복사본·세이브 분리 → 원본 미실행):**
  - 기존 자동 순회: **실패 0 (55초) · Console 에러 0** (P1 착지 5회·도약 연출 5회 포함 → Y 고정에서도 점프 정상)
  - 031 전용 테스트 (복사본에만 둔 `Bug031CheckRunner`): **12/12 통과 · 에러 0** — 고정 적용(`FreezePositionY, FreezeRotation`), 위쪽 속도 6 + 충격 30 → Y -3.940 그대로, 플레이어를 몸 아래에 박아 밀어도 그대로, P1 점프 3회 최고 15.00 → 착지 -3.940, 되감기 뒤 -3.940
  - 대조군 (같은 테스트, `Freeze Body Y` 끔): 위쪽 속도·충격 → **Y -3.940 → 15.000 (천장까지 떠오름, 031 재현)**. 단 "플레이어가 몸 아래에서 밀기"는 끈 상태에서도 Y 가 안 변함 → 실제로 Y 속도를 만드는 건 다른 충돌(밟기·낙섬 착지 등)일 수 있음, 어느 행동인지는 미확인. 고정은 원인과 무관하게 막음
  - 복사본·로그 삭제함
- **확인할 것 (Chapter_1_Boss, 보스 인스펙터 Debug 로 Position Y):** ① 보스 위에 올라가기·밟기, 대시로 몸에 파고들기, 걷는 보스 몸으로 막기, 돌진 벽 충돌, 낙섬으로 보스 위 착지 → Y 가 -3.94 그대로 ② P1 점프가 예전처럼 뛰어올라 착지 ③ 등장 컷씬 낙하·빨강 칩 되감기 위치 정상
- **커밋 제안:** `[fix] 보스가 바닥에서 떠오름 (BUG-031)` — `BossController.cs`, `HANDOFF.md` (앞 수정과 같은 파일이라 한 커밋으로 묶어도 됨)

### 추가: BUG-035 착지 뒤 되감으면 충격파가 사라짐 (현민 요청, 재현 없이 코드로 확인)

- **원인 (코드로 확인):** 빨강 칩 스냅샷에 P1 충격파가 없고 `BossFlowDriver.RestoreRewind` 가 `ClearShockwaves()` 로 지움 → 착지 **뒤**(반격 틈 등)에 기록하면 재생 때 날아가던 충격파만 사라짐 (위 "035 재현 절차" 가설 A)
- **처리:** 기록 시작 때 날아가는 충격파마다 위치·방향·적중 여부·경과 시간 저장 (`BossShockwave.CaptureRewind`, `JumpSlamPattern.CaptureShockwaves`). 재생 때 저장 상태가 반격 틈·휴식·기절·그로기면 그 자리에서 다시 출발 (이미 맞혔던 충격파는 다시 안 맞힘). 저장 상태가 예고·공격 중이면 그 단위를 예고부터 다시 해서 착지 때 새로 나오므로 복원 안 함 (두 번 나옴 방지)
- **변경 파일:** `Gimmick/BossFlowDriver.cs`, `Gimmick/Pattern/JumpSlamPattern.cs`, `Gimmick/Pattern/BossShockwave.cs` / **에디터 작업:** 없음
- **리스크:** C2·C3 처럼 착지 뒤 다음 단계 점프 중(Attacking)에 기록하면 앞 착지의 충격파는 복원 안 됨 (콤보를 처음부터 다시 하며 새로 나옴)
- **자동 테스트 (Claude batchmode, 현민 지시 "보스 테스트 돌려봐", 스크래치 격리 복사본·세이브 분리 → 원본 미실행):**
  - 기존 자동 순회: **실패 0 (57초) · Console 에러 0**
  - 035 전용 테스트 (복사본에만 둔 `Bug035CheckRunner`): **12/12 통과 · 에러 0** — A 착지 뒤(반격 틈) 기록 → 1초 뒤 재생: 충격파 1개가 기록 때 자리 x 22.0 에서 다시 출발·0.3초 뒤 18.4 로 이동, 맞힌 상태 유지 / B 점프 중 기록 → 재생: 예고부터, 충격파 1 → 0, 다시 착지 때 착지 1회·충격파 최대 1 (두 번 안 나옴)
  - 대조군 (같은 테스트, 035 수정 전 3파일): **A 4개 실패** — 기록 2개 → 재생 뒤 0개 (035 재현), B 는 수정 전에도 정상
  - 한계: 수정 후 실행에선 벽 가까이 착지해 충격파가 1개뿐이었음 (2개 동시 복원은 같은 반복 코드라 문제없을 것으로 보지만 실행 확인은 1개만). 빨강 칩은 코드 호출로 흉내. 복사본·로그 삭제함
- **확인할 것 (위 035 재현 절차 그대로):** A 착지 직후 충격파가 날아가는 동안 기록 → 재생: 로그 `되감기 → Punishable … 충격파 2개`, 충격파가 기록 때 자리에서 다시 날아감 / B 예고·점프 중 기록 → 재생: 예고부터 다시, 착지 때 충격파 2개 (한 번만) / 충격파에 맞은 뒤 기록 → 재생 때 그 충격파에 다시 맞지 않음
- **커밋 제안:** `[fix] 빨강 칩 되감기 때 P1 충격파 복원 (BUG-035)` — 위 3파일 + `HANDOFF.md`

### 추가: 기관총 애니 전이 수리 (에디터 작업, 코드 변경 없음)

- **원인:** `Boss.controller` 의 `Idle → Idle 0` 전이 조건 = `MachinegunAnticipation` + `Dead` + `AttackType == 1` + `AttackType == 2` → 동시에 만족 불가, 한 번도 안 탐. `shooting.anim`(0.083초 루프)은 어느 상태에도 연결 안 됨. `Idle 0` 은 돌진 스턴(`ChargeStun`) 목적지라 기관총에 재사용하지 않는다
- **에디터 작업 (현민):**
  1. `Assets/Sprites/Animation_Sprites/Enemys/New_Boss/Boss.controller` 더블클릭 → Animator 창
  2. `Idle` → `Idle 0` 화살표 선택 → Delete (스턴용 `Jumping 0 → Idle 0` 은 그대로)
  3. 빈 곳 우클릭 → Create State → Empty → 이름 `Shooting`, Motion = `shooting`
  4. `Idle` 우클릭 → Make Transition → `Shooting`: Has Exit Time **끔**, Transition Duration **0**, Conditions = `MachinegunAnticipation` **하나만** (AttackType 조건 넣지 않음 — P6 드론 대체 기관총은 AttackType 6 으로 들어옴)
  5. `Shooting` 우클릭 → Make Transition → `Idle`: Has Exit Time **켬**, Exit Time **7.2** (= 0.6초, 연사 0.5초+여유. 3연발 마지막 발 0.6초), Transition Duration **0**, Conditions 없음
  6. 저장 (Ctrl+S)
- **확인할 것:** ① P5 3연발·P6 대체 연사 때 사격 자세 → 끝나면 Idle ② P2 돌진 벽 충돌 스턴 애니는 그대로 ③ 사격 중 그로기(F4)·2P 전환(F1)·빨강 칩 되감기 → 바로 Idle (코드가 Idle 재생)
- **커밋 제안:** `[asset] 보스 기관총 사격 애니 연결` — `Boss.controller`

---

## 🐞 12/02 2차: 보스 스프라이트 굳음(033·037) · 되감은 돌진 위치(036) · 사망 폭발 위치(032) (현민 요청 2026-12-02, 기준 커밋 `ee92b4e`) — 🎮 현민 확인 대기

| | 원인 (코드·애니메이터로 확인, 재현은 안 함) | 처리 |
|---|---|---|
| 033·037 | `Boss.controller` 는 공격 전이가 전부 Idle 에서만 시작하고, `포격`·짓밟기 예고(`New State`)·`Walk` 는 해당 트리거로만 빠져나옴. `ForceStopAllPatterns` 는 트리거만 지워서 끊긴 자세로 굳음 | 빨강 칩 되감기·페이즈 전환 때 `BossController.ResetAnimatorToIdle()` (트리거 전부 리셋 + `Idle` 재생) |
| 036 | 기록 시작 때 보스 **현재 위치**를 저장 (P1 점프만 보정) → 돌진 도중 기록하면 그 자리에서 돌진을 다시 함 | 예고·공격 중 기록이면 **단위를 고른 시점 위치** 저장 (P1·콤보 포함) |
| 032 | 사망 이펙트를 피벗(발밑)에 생성. 스케일 3 이라 몸통 중심은 약 3.3 위 | 박스 콜라이더 오프셋 = 몸통 중심에서 생성 |

- **변경 파일:** `BossController.cs`, `Gimmick/BossFlowDriver.cs` / **에디터 작업:** 없음
- **추가 (현민 요청):** 그로기 진입 때도 `ResetAnimatorToIdle()` (`BossFlowDriver.OnStateChanged`). 벽 충돌 기절(Stunned)은 `ChargeStun` 애니가 있어 제외
- **리스크:** 되감은 뒤 짓밟기 예고 자세 등은 패턴이 다시 시작될 때 처음부터 재생됨
- **자동 테스트 (Claude batchmode, 현민 지시 "보스 테스트해봐", 스크래치 격리 복사본·제품명 변경으로 세이브 분리 → 원본 프로젝트 미실행):** 이번 수정 전용 테스트(복사본에만 둔 `BossFixCheck`, 원본에 없음) — **수정 후 9/9 통과 · Console 에러 0 (56초) / 같은 테스트를 수정 전 코드로 돌리면 9/9 실패**
  - **재실행 (2026-12-02, 현민 지시 "보스 테스트도 다시 돌려봐", 받은 `PlayerMove.cs` + 보스 수정 작업 트리):** 보스 수정 확인 9/9 ✓ (59초) · 기존 자동 순회 실패 0 (46초) — 둘 다 Console 에러 0. 복사본·로그 삭제함
  - 037: 포격·짓밟기 예고 중 되감기 → 재생 직후 Idle (수정 전: 포격 그대로, 이후 짓밟기 예고 영영 안 나옴)
  - 그로기: 포격 중 진입 → Idle, 끝난 뒤 짓밟기 예고 정상 (수정 전: 그로기 내내·이후에도 포격)
  - 036: 돌진 시작 x 13.47 · 기록 때 11.27 → 재생 13.47 (수정 전: 기록 때 위치에서 다시)
  - 033: 포격 중 2P 전환 → Idle, 2P 짓밟기 예고 0.4초 만에 정상 (수정 전: 포격으로 굳어 2P 패턴 애니 안 나옴)
  - 032: 폭발 = 몸통 중심 (피벗보다 3.34 위) (수정 전: 피벗)
  - 한계: 빨강 칩은 키 입력 대신 `CaptureRewind`/`RestoreRewind` 코드 호출로 흉내 냄 → 실제 칩 조작·손맛은 현민 확인 필요
- **확인할 것 (Chapter_1_Boss):**
  1. P4 곡사 포격 자세 중 빨강 칩 기록 → 재생: 보스가 Idle 로 돌아가 예고부터 다시, 이후 다른 패턴 애니 정상. P3 짓밟기 예고 중·P2 휴식 걷기 중에도 1회씩
  2. 포격·짓밟기 예고 중 F1(2P 전환): 전환 뒤 2P 패턴 애니가 정상 재생
  3. 돌진 도중 빨강 칩 기록 → 재생: 보스가 돌진을 시작했던 자리에서 예고부터. P1 점프 중 기록도 바닥에서 다시 (천장 갇힘 없음)
  4. 보스 처치 2초 뒤 폭발이 몸통 중심에서 터짐
  5. 포격 자세·짓밟기 예고·휴식 걷기 중 F4(그로기): 바로 Idle 자세, 그로기 끝난 뒤 다음 패턴 애니 정상. 돌진 벽 충돌 기절은 기존처럼 스턴 애니
- **035 재현 절차 (현민, 코드 변경 없음):** 가설 = 빨강 칩 스냅샷에 충격파가 없고 되감을 때 `ClearShockwaves` 로 지움 → 착지 **뒤**에 기록하면 재생 때 충격파만 사라짐
  - 준비: Chapter_1_Boss, 빨강 칩, 보스 테스트 창에서 P1 강제, 보스는 방 가운데(벽 붙은 착지는 원래 그쪽 충격파 없음), Console 필터 `[JumpSlam]`·`빨강 칩 되감기`
  - A (착지 뒤 기록): 착지 직후 충격파가 날아가는 동안(반격 틈 1.2초 안) 기록 시작 → 재생. 로그 `되감기 → Punishable`(또는 Resting), 충격파 없음, `[JumpSlam] 착지` 다시 안 나옴 → 가설 맞음
  - B (착지 전 기록, 대조군): 예고·점프 중 기록 시작 → 재생. 로그 `되감기 → Telegraph`, 바닥에서 예고부터 다시, 착지 때 `충격파 2` 로그와 충격파 2개 → 정상. **여기서도 안 나오면 다른 버그** → Console 원문 전달
  - C (선택): C3(P1×3)·C2 의 2번째 착지 직후 기록 → A 와 같은지, 남은 착지는 충격파가 나오는지
  - 판정: A만 재현 → 되감기 설계 문제. 충격파 위치·방향 저장 후 다시 생성할지, 의도된 사항으로 둘지 현민 결정 / B도 재현 → 버그, 로그로 추적
- **031 재현 절차 (현민, 코드 변경 없음):** 시작 위치는 정상 (Transform y -3.94·스케일 3 → 콜라이더 아래 끝 약 -3.994, P1 Ground Y -4.0). 유력 가설 = 보스 Rigidbody2D 가 Dynamic·중력 0·Y 고정 없음(Constraints 회전만)이고 걷기·돌진·브레이크가 Y 속도를 그대로 둠 → 충돌로 생긴 Y 속도·밀린 높이가 돌아오지 않음. 다른 가설 = 스프라이트 아래 여백·바닥 타일 높이
  - 준비: Chapter_1_Boss, 보스 인스펙터 Debug 모드(Position Y·Velocity 확인), Scene 뷰 Gizmos 로 보스·바닥 콜라이더 표시
  - A (시작 상태): 등장 컷씬 직후 일시정지 → 콜라이더 아래 끝·바닥 콜라이더 위 끝·스프라이트 발 비교. 콜라이더와 바닥 사이 틈 → 바닥 타일 높이 / 콜라이더는 붙고 발만 뜸 → 스프라이트 여백(피벗) / 둘 다 정상 → B
  - B (플레이 중 높이 변화, 유력): 하나씩 하며 Y 가 -3.94 에서 바뀌는지·Velocity Y 가 0 아닌 채 남는지 확인 ① 보스 위에 올라가기·밟기 ② 일반·핑크·초록 대시로 몸에 파고들기 ③ 휴식 중 걷는 보스 몸으로 막기 ④ P2 돌진 벽 충돌·기절 뒤 ⑤ 낙섬으로 보스 위 착지 → 바뀐 채 남으면 가설 맞음, 행동과 Y 변화(전→후) 전달
  - C (보조): P1 착지 직후·빨강 칩 되감은 직후·2P 전환 직후 Y 기록 (P1 은 도약한 높이로 착지 → 밀린 높이가 이어짐)
  - 판정: B 재현 → 보스 Rigidbody2D Freeze Position Y 또는 걷기·돌진에서 Y 속도 0 (P1 점프는 위치 직접 이동이라 영향 없을 것으로 봄) / A 재현 → 씬·스프라이트 작업 (바닥 타일 위치·스프라이트 피벗)
- **039 재현 절차 (현민, 코드 변경 없음, 담당 미지정):** 보스 사망 → `BossDeathSceneTransition` 2.5초 대기 + 1.5초 암전 → `Boss_LastCinematic`. 이 씬엔 **새 Player 프리팹**이 따로 있어 보스전 플레이어 상태(낙섬)가 넘어갈 경로가 없어 보임 → 컷씬에서 가라앉으면 처치 방법과 무관한 씬 배치 문제일 가능성. 대화 뒤 `AutoDialogueTrigger` 가 `TeleportPosition`(y -19.5)으로 transform 을 바로 덮어씀 → 점이 바닥 안이면 박힘. `12f82a7`(12/02 09:20, Ssalbab25)에서 이 씬 위치값 변경(`TeleportPosition` 추가, 한 점 y -19.2 → -19.8), 제보가 그 전인지 후인지 모름. 다른 가능성 = 보스 씬 사망 연출 중 낙섬 착지(위치 이동 → 강한 히트스톱 FreezeAll)와 사망이 겹침
  - 준비: 보스전부터 진행(보스 테스트 창으로 HP 낮춤), Console 필터 `AutoDialogueTrigger`·`BossDeathSceneTransition`, 플레이어 Position Y 표시
  - A (어느 씬인지 가르기, 먼저): 낙섬으로 처치 → ① 처치~암전 약 4초 동안 보스 씬에서 발이 타일에 묻히는지(묻히면 일시정지, Y·바닥 높이 기록) ② `Boss_LastCinematic` 처음 등장 때 ③ `순간이동 시켰습니다` 로그 뒤 → 가라앉으면 일시정지, Player Y 와 아래 바닥 콜라이더 위 끝 비교
  - B (대조군): 같은 절차를 일반 공격 처치로 → 같은 장면에서 똑같이 가라앉으면 처치 방법 무관, 컷씬 씬 배치 문제
  - C (빠른 확인): `Boss_LastCinematic` 단독 플레이 → 대화 넘기며 처음 위치·순간이동 뒤 위치 확인. 여기서도 가라앉으면 보스전과 무관으로 확정
  - 판정: A-③·C 에서 가라앉음(B 도 같음) → `TeleportPosition`·플레이어 시작 위치가 바닥 안, 컷씬 씬 담당(`12f82a7` 작성자)이 점을 바닥 위로 / A-①에서 낙섬일 때만 → CSH 담당(`BlueDash`), Console 원문·Y 값 주면 추적 / 재현 안 됨 → `12f82a7` 에서 이미 고쳐졌을 수 있음, 제보자에게 버전 확인
- **남은 버그 (이번에 안 함):** 015·034·008(·007) CSH `PlayerMove._airVelYGuard` 가 히트스톱 해제 뒤 점프 속도를 0 으로 자름 → CSH 담당 / 035·031·039 재현 필요
- **커밋 제안:** `[fix] 보스 되감기·전환 시 애니 굳음, 되감은 돌진 위치, 사망 폭발 위치 (BUG-032·033·036·037)` — 위 2파일 + `HANDOFF.md`

---

## 🐞 12/02 2차: 히트스톱 뒤 점프값 0 (015·034·008, ·007 가능) (현민 요청 2026-12-02, 기준 커밋 `ee92b4e`, 위 보스 수정 미커밋 상태에서 이어서) — 🎮 현민 확인 대기

- **⚠ CSH 파일 수정 (현민 승인 2026-12-02):** `CSH/0.Scripts/Player/PlayerMove.cs` 1곳 → **CSH 담당에게 알릴 것**
- **원인 (코드로 확인, 재현은 안 함):** 히트스톱 중 `TimeScaleReceiver` 가 플레이어 리지드바디를 FreezeAll 로 묶는데, 그동안에도 `PlayerMove.FixedUpdate` 가 `_airVelYGuard` 에 0 근처를 기록 → 풀리며 복원된 점프 속도를 공중 가드(모서리 튐 방지)가 잘라 점프가 끊김. 히트스톱 경로: 공중 공격(PlayerCombat), 보스 착지·짓밟기·피격, 낙섬 등
- **처리:** 히트스톱 중(`CustomTimeManager.IsHitstopActive`)엔 가드를 NaN 으로 비움 → 풀린 직후 복원 속도 그대로. 히트스톱이 없을 땐 기존과 같음
- **자동 테스트 (Claude batchmode, 현민 지시 "점프 버그 테스트해봐", 스크래치 격리 복사본 → 원본 미실행, 테스트 스크립트는 복사본에만):** Chapter_1_Boss 전투 시작 뒤 보스를 끄고, `HandleJump` 와 같은 값으로 점프(키 입력 불가) → 상승 중 히트스톱 → 최고 높이 비교. **수정 후 7/7 통과 · Console 에러 0 / 수정 전 코드는 히트스톱 5건 전부 실패**
  - 기준(히트스톱 없음) 최고 높이 2.72
  - 공격 0.08초(점프 0.05·0.15초 뒤), 강한 0.12초, 보스 0.05초, 보스 착지 0.08초(점프 0.2초 뒤): 수정 후 모두 2.72(100%), 풀린 뒤 vy 4.9~6.8 / 수정 전 0.45~1.45(17~53%), 풀린 뒤 vy -0.12 (점프가 끊기고 떨어짐)
  - 한계: 키 입력·실제 공격 판정이 아니라 코드로 점프·히트스톱을 넣음. 모서리 튐 방지(4번)는 자동으로 확인 못 함 → 현민 확인 필요
- **통합 재실행 (현민 지시 "버그 테스트도 돌려봐", 보스 수정 + 점프 수정이 함께 들어간 작업 트리):** 보스 수정 확인 9/9 ✓ (57초) · 점프 확인 7/7 ✓ (18초) · 기존 자동 순회(`BossBatchPlayTest.RunChapter1Play`) 실패 0 (56초: P1 착지 8·피격·그로기·2P 전환·C1~C4·Brake·사망 후 잔여 0) — 세 실행 모두 Console 에러 0
- **⚠ 갱신 (2026-12-02, 현민이 풀 받으려고 위 수정 폐기):** 받은 `PlayerMove.cs` 에 같은 처리가 이미 들어 있음 — `FixedUpdate` 앞부분(255~262줄)에서 히트스톱 중이면 가드를 NaN 으로 비우고 바로 return (이동·벽 미끄러짐도 건너뜀). Claude 수정은 다시 넣지 않음 → **이 건의 커밋 제안 없음**
  - **재테스트 (현민 지시 "점프 버그 테스트해봐", 받은 코드 기준, 스크래치 격리 복사본):** 7/7 ✓ · Console 에러 0 (20초). 기준·히트스톱 5건 모두 최고 높이 2.72 (100%), 풀린 뒤 vy 4.9~6.6. 복사본·로그 삭제함
- **에디터 작업:** 없음 / **리스크:** 히트스톱 직후 1프레임은 모서리 튐 방지가 꺼짐 (그 순간 모서리에 걸리면 살짝 튈 수 있음)
- **확인할 것:**
  1. 보스에게 공중 일반 공격 → 점프가 그대로 이어지고 정상 낙하 (015)
  2. 보스 P1 착지·짓밟기 히트스톱 순간 점프 → 충격파를 넘음 (034). 착지 직전에 미리 점프한 경우도
  3. 점프+공격 동시 입력을 타이밍 바꿔 여러 번 → 높이 일정 (008·007), 일반 맵 적 상대로도
  4. 발판 모서리 점프·대시 뒤 급상승(가드의 원래 목적)이 다시 생기지 않음
- **커밋 제안:** ~~`[fix] 히트스톱 뒤 점프 속도 잘림 (BUG-015·034·008)` — `PlayerMove.cs`~~ → 받은 코드에 이미 반영돼 필요 없음 (HANDOFF 만)

---

## 🔍 12/02 2차: 세이브/로드 버그 확인 (현민 요청 2026-12-02, 기준 커밋 `ee92b4e`) — 코드 변경 없음, 047 이관·043 확인 대기

- **저장 방식:** `SectionSave` — **RespawnPoint 가 있는 씬만** 저장 대상(입장 때 1회 + 구역 SpawnPoint 를 오른쪽으로 지날 때). Continue 는 `sectionScene` 이 있을 때만 켜짐. 빌드 씬 중 대상은 **Chapter_1(8)·Chapter_1_Boss(1)** 뿐 (Tutorial·Basecamp·두 컷씬 없음)

| ID | 원인 (코드·씬으로 확인, 재현은 안 함) | 처리 |
|---|---|---|
| 046 튜토리얼 뒤 Continue 없음 | 새로 시작(`GoToTutorial`)이 저장을 지우고, Tutorial·Basecamp 는 저장 대상이 아님 → Chapter_1 들어가기 전까지 저장 없음 | **의도된 사항 (현민 결정 2026-12-02)** — 저장은 Chapter_1 부터 |
| 047 카메라 고정 구역에서 끄고 Continue | 고정 구역 = Chapter_1 락다운 방(1-3-L, 1-5-L). SpawnPoint 가 방 트리거 왼쪽 끝에서 약 1.1 Unit(223.3↔224.4, 459.4↔460.8) → Continue 직후 락다운 시작. `CameraFollow.Start` 인트로 줌(`startWhenZoom`)이 **같은 cmZoom** 을 쓰고, 끝날 때 크기·오프셋을 덮어쓰고 cmZoom 을 꺼서 락다운 카메라가 풀림 (락다운이 인트로 줌을 취소하지 않음). 에디터는 `ZoomRequest` 를 켜는 코드가 없어 인트로 줌이 안 돎 → **빌드에서만 재현** 예상 | **CSH 담당 이관** (`CameraFollow`·`LockdownRoom`, LHM 수정 안 함). 제안: 락다운 시작 때 인트로 줌 취소(`zoom_cts`) 또는 SpawnPoint 를 트리거에서 더 왼쪽으로(Chapter_1 씬) |
| 043 설정이 바로 적용 안 됨 | Heat UI(Slider·Selector·Dropdown)는 저장값을 **그 오브젝트가 처음 켜질 때(Awake)** 적용 → 설정 패널이 꺼진 채 시작하면 열기 전까지 미적용. 볼륨은 `UIManagerAudio.Start` 에서 따로 적용해 예외일 수 있음. Heat UI 는 `PlayerPrefs.Save()` 를 안 불러 비정상 종료 시 값 유실 가능 | **확인 필요:** 제보된 설정 항목. 방향 = 시작 때 저장 설정 1회 적용 |
| 045 클리어 뒤 Continue → 보스전 | 사망 뒤 `Boss_LastCinematic` 은 저장 대상이 아니라 저장이 Chapter_1_Boss 로 남음 | 의도된 사항 (확인) |

- **047 재현 (빌드):** Chapter_1 에서 1-3-L 락다운 방 진입(카메라 고정) → 게임 종료 → Continue → 시작 직후 카메라가 방에 고정되는지. 줌 인트로가 끝나는 순간 고정이 풀리면 위 원인 맞음. 1-5-L 도 1회
- **043 재현:** 문제 설정(해상도·전체화면·볼륨 등) 변경 → 정상 종료 → 재실행 후 설정 패널을 **열기 전에** 적용됐는지 / 연 뒤 적용되는지. 작업 관리자 강제 종료 후에도 1회

---

## 🐞 보스 재시작 무예고 공격(A) · 돌진 소리 반복(B) (현민 요청 2026-12-02, 기준 커밋 `59858ae`) — 🎮 현민 확인 대기

| | 원인 (코드로 확인, 재현은 안 함) | 처리 |
|---|---|---|
| A | 재시작은 컷씬 없이 씬이 열리자마자 전투 시작 + `GameClock` dt 에 상한이 없어 로딩으로 길어진 첫 프레임이 예고(0.4~0.6초)를 한 번에 넘길 수 있음 | dt 상한 = `Time.maximumDeltaTime`(프로젝트 값 0.33초) + 재시작 후 `Restart Battle Delay Seconds`(기본 1초 〔임시값〕) 대기 뒤 전투 시작 (대기 중 보스 무적) |
| B | 돌진이 그로기·전환·사망으로 끊기면 `ForceStopAllPatterns` 가 소리를 끄지 않음. 부스터·돌진이 같은 AudioSource(Loop Off)라 부스터 소리는 반대로 반복 안 됨 | 강제 중단 시 돌진 소리 정지 + 부스터 재생 때마다 loop 켬 |

- **변경 파일:** `BossController.cs`, `BossAttackPatterns.cs`, `Gimmick/GameClockDriver.cs`
- **에디터 작업:** 없음 (대기 시간은 보스 인스펙터에서 조정, 0 = 바로 시작)
- **리스크:** dt 상한은 World·Player·UI 채널과 히트스톱 타이머에 모두 적용 → 프레임이 0.33초 넘게 멈출 때만 그만큼 덜 흐름
- **확인할 것 (Chapter_1_Boss):**
  1. 사망 → 재시작: 약 1초 뒤 전투 시작, 첫 공격 전 예고가 보임. 그동안 보스를 때려도 피해 없음. 처음 입장은 컷씬 그대로
  2. 돌진 중 F4(그로기)·F1(2P 전환): 돌진 소리가 바로 멈춤. 벽 충돌·정상 종료도 기존처럼 멈춤
  3. 2P 휴식 걷기·P1 도약: 부스터 소리가 이어지고, 끝나면 멈춤
- **남은 버그 (이번에 안 함):** 036(CSH)
- **커밋 제안:** `[fix] 보스 재시작 무예고 공격, 중단된 돌진 소리 반복` — 위 3파일 (+ `HANDOFF.md`)

## 🐞 되감은 드론 재소환 시 상태 깨짐(E) (현민 요청 2026-12-02, 기준 커밋 `59858ae`, 위 A·B 미커밋 상태에서 이어서) — 🎮 현민 확인 대기

- **원인 (코드·프리팹으로 확인, 재현은 안 함):** 머리(`D2_0`)가 빈 `Drone` 루트의 자식인데 소환 코드는 루트에서만 찾아 `Initialize` 를 못 부름 → 첫 소환만 머리의 `Start()` 로 동작, 풀에서 재사용하면 멈춘 채 나옴. 부서진 몸체도 꺼진 채, 지난 이동 경로도 남음
- **처리:** 자식에서 머리를 찾아 켜고 보스 위치에서 초기화 + 몸체를 다시 켜고(8개 체력 가득) 경로를 비움. ※ 첫 소환도 이제 보스 위치에서 출발해 소환 기준점까지 간 뒤 ∞ 이동 (기존 코드 주석의 의도)
- **변경 파일:** `BossAttackPatterns.cs` (DroneSpawn), `ConductorDrone.cs` / **에디터 작업:** 없음
- **확인할 것 (Chapter_1_Boss 2P):** ① 첫 P6: 보스에서 출발, 몸체 8개가 따라감 ② 머리 파괴 → 남은 몸체가 흩어져 사격 (D 확인) ③ 빨강 칩 기록 중 소환 → 몸체 일부 파괴 → 재생을 되풀이 (풀 4개 → 5번째 소환부터 재사용): 재사용 드론도 정상 이동, Console 에 `Coroutine couldn't be started` 없음
- **D 정정 (코드 변경 없음):** "머리를 부수면 몸체도 소멸"은 오진. 머리와 몸체는 형제라 몸체는 꺼지지 않고 흩어지는 코드가 실행됨
- **커밋 제안:** 아래 P6 항목과 함께

## 🐞 드론을 다 부숴도 P6 재선택 안 됨 · 흩어진 몸체 벽 걸림 (현민 요청 2026-12-02, 기준 커밋 `59858ae`, 위 A·B·E 미커밋 상태에서 이어서) — 🎮 현민 확인 대기

- **원인 (코드로 확인, 재현은 안 함):** ① 등록은 루트, 해제는 머리·몸체로 해서 활성 드론 수가 1로 남음 ② 흩어진 몸체의 목표가 벽 밖이면 도달 못 해 이동이 끝나지 않고 사격도 안 함
- **처리:** ① 머리와 몸체가 **모두** 부서지면 루트를 등록 해제하고 풀로 반환 (현민 결정) ② 목표까지 예상 이동 시간 + 0.5초가 지나면 멈추고 사격
- **변경 파일:** `BossController.cs`, `BossAttackPatterns.cs`, `ConductorDrone.cs`, `BodyDrone.cs` / **에디터 작업:** 없음
- **리스크:** 이제 P6 가 전투 중 여러 번 나옴 (난이도). 몸체가 하나라도 남으면 P6 는 선택되지 않음
- **확인할 것 (Chapter_1_Boss 2P):** ① 머리만 파괴 → P6 강제 시 기관총으로 대체 ② 남은 몸체까지 모두 파괴 → P6 강제 시 드론 재소환 (몸체 먼저·머리 마지막 순서도) ③ 벽 옆에 서서 머리 파괴 → 벽에 붙은 몸체도 잠시 뒤 사격 ④ 드론이 있을 때·흩어진 때 보스 처치 → 남은 드론 0
- **커밋 제안:** `[fix] 보스 드론: 재소환 초기화, 전부 파괴 시 P6 허용, 흩어진 몸체 벽 걸림` — `BossController.cs`·`BossAttackPatterns.cs` (A·B 와 같은 파일), `ConductorDrone.cs`, `BodyDrone.cs` (+ `HANDOFF.md`)

---

## 🐞 칩 슬로우가 보스 공격에 안 걸림(C) · 무적 보스로 게이지 충전(034) (현민 요청 2026-12-02, 기준 커밋 `59858ae`, 위 작업 미커밋 상태에서 이어서) — 🎮 현민 확인 대기

- **원칙 (현민 결정):** CSH 코드가 기준. **CSH·공용 파일 수정 없음**, LHM 쪽만 맞춤
- **C:** 보스 공격 대기·돌진·탄·포탄·드론이 일반 적과 같은 `CustomTimeManager.EnemyTimeScale` 로 흐름 (`Gimmick/BossTime.cs` 새). 애니 속도도 같은 배율 (짓밟기 판정이 애니 이벤트). 레거시 타임아웃도 같은 시계
- **034:** 등장·전환·사망 중 보스 레이어를 `Ignore Raycast` 로 바꿔 CSH 타격 판정(enemy 레이어)에서 제외 → 게이지·히트스톱 없음. P1 화면 밖은 원래 콜라이더 꺼짐. 0.2초 피격 무적 중 충전은 CSH 판정 그대로
- **036:** CSH 게이지 설계(단계별 환급·예약 재대시)라 LHM 에서 바꾸지 않음 → 담당자 판단
- **변경 파일:** `Gimmick/BossTime.cs`(새), `BossController.cs`, `BossAttackPatterns.cs`, `BossProjectile.cs`, `EnergyBullet.cs`, `HowitzerCannonball.cs`, `ConductorDrone.cs`, `BodyDrone.cs`, `Gimmick/LegacyPatternBridge.cs`, `Gimmick/BossFlowDriver.cs`(툴팁)
- **에디터 작업:** 없음
- **리스크:** 히트스톱 동안 보스 공격·탄도 멈칫함 (일반 적과 같음, 예전엔 안 멈춤) / 칩을 안 쓰면 배율 1 이라 공격 속도는 예전과 같음 / 예고 띠 깜빡임·먼지·마커 깜빡임은 원래 속도 / `BossDrone`(미사용)·등장 컷씬·사망 연출은 그대로
- **확인할 것 (Chapter_1_Boss):**
  1. 칩 없이: 패턴별 속도·거리·짓밟기 판정 타이밍이 예전과 같음
  2. 빨강 칩 기록 중(적 0.25배): 돌진·짓밟기(애니와 판정)·기관총 탄·곡사·바운스 파편·드론이 모두 느려지고 강제 종료 경고 없음. 끝나면 원래 속도. 파랑 칩 슬로우도 1회
  3. 전환 중 공격·대시(일반·핑크·초록): 게이지 안 참. 전환이 끝나면 정상 타격·게이지. 등장·재시작 1초 대기 뒤, 처치 뒤도 확인
- **함께 수정 (현민 요청):** 돌진 중 빨강 칩을 시작하면 돌진 속도가 저장돼 되감은 뒤 예고 동안 미끄러짐 → 되감을 때 속도 0 (`BossController.RestoreRewind`). 확인: 돌진 중 빨강 칩 → 재생 시작 때 보스가 제자리에서 예고, 휴식 걷기 중에 써도 걷기가 이어짐
- **커밋 제안:** `[fix] 보스 공격에 적 시간 배율 적용, 무적 보스 게이지 충전 차단` — 위 파일 + `BossTime.cs.meta`(Unity 생성) (+ `HANDOFF.md`)

---

## 🐞 낮은 우선순위 3건 (현민 요청 2026-12-02, 기준 커밋 `59858ae`, 위 작업 미커밋 상태에서 이어서) — 🎮 현민 확인 대기

- **그로기 애니:** 벽 충돌로 게이지가 차면 그로기 뒤에 `ChargeStun` 이 켜짐 → 트리거를 먼저 켜고 벽 충돌 알림을 맨 끝에, 강제 중단 시 트리거도 리셋
- **탄 중복 반환:** 총알·포탄·마커·파편·드론은 이미 꺼진 것을 풀에 다시 넣지 않음
- **곡사 착탄:** x 는 방 범위(`JumpSlamConfig` Room Min/Max X) 안에서만, 플레이어가 점프·낙하 중이면 발밑 바닥 높이. 천장·벽에 붙어 있으면 그 높이 그대로
- **제외:** 회복 아이템 게이지 초과(`playerState.cs`)는 CSH → 수정 없음
- **변경 파일:** `BossController.cs`, `BossAttackPatterns.cs`, `Gimmick/BossFlowDriver.cs` / **에디터 작업:** 없음
- **리스크:** 벽 근처에 서 있으면 포탄이 방 안쪽에 더 촘촘히 떨어짐 (예전엔 일부가 벽 밖)
- **확인할 것 (Chapter_1_Boss):** ① 그로기 게이지 75 이상에서 벽 돌진 → 그로기 동안 스턴 애니로 덮이지 않음 ② 벽 옆·점프 중 P4 → 마커가 방 안 바닥에 ③ 오래 싸워도 탄이 사라지거나 순간이동하지 않음
- **함께 수정 (현민 요청):** P4 중 그로기 등으로 패턴이 끊기면 경고 마커가 남음 → 그 곡사의 마커·포탄을 바로 회수 (C4 로 분리된 낙하는 그대로 진행). 확인: P4 경고 중 F4 → 마커·떠 있는 포탄 사라짐, C4 돌진 중 F4 → 낙하는 계속되고 끝나면 마커 사라짐
- **커밋 제안:** `[fix] 보스 그로기 애니 덮임, 탄 중복 반환, 곡사 착탄 위치` — 위 3파일 (+ `HANDOFF.md`)

---

## 🐞 11/30 플레이테스트 보스 버그 8건 (현민 요청 2026-11-30, 기준 커밋 `dff3fa7`) — ✅ 자동 테스트 통과, 🎮 현민 손 확인 대기

| ID | 원인 | 처리 |
|---|---|---|
| 032·031 | 빨강 칩이 P1 점프 **공중 높이(y 15)** 를 저장 → 기록 중 착지 → 되감으면 공중에 복원, 다시 시작한 P1 이 그 높이를 바닥으로 삼음 (중력 0). 031(스프라이트 사라짐)은 화면 밖에 있는 것으로 추정 (애니 클립에 빈 스프라이트 없음) | P1 점프 중이면 **도약한 바닥 위치**를 저장 (콤보 안의 P1 포함) |
| 033 | 컷씬은 Player 배율만 0 → 점프는 속도를 직접 넣어 그대로 나감 | 컷씬 동안 PlayerMove·Dash·Combat 컴포넌트 끔 (끝·건너뛰기·취소 시 복귀) |
| 035 | 사망 2초 뒤 보스 비활성화 → `V5BossBar` 가 0 이던 알파를 1 로 되돌린 뒤 페이드 | 알파가 다시 올라가지 않게 1줄 (**SYS 파일 수정, 현민 승인**) |
| 037 | `PlayerState` 가 0.85초 뒤 부활, 보스 HP 유지 | 사망 → 0.75초 페이드 → 보스 씬 재시작, HP·스태미나·게이지 회복 (현민 결정). 칩은 SectionSave 가 복원. 끄기: `BossController.Restart On Player Death` |
| 038 | 돌진 외 공격 중 매 프레임 플레이어를 봄, 기관총은 등 뒤로도 조준 | 공격 시작 때 방향 고정 (돌진 제외, 콤보는 단계마다) + 등 뒤면 앞쪽으로 사격 (현민 결정, 제보자 의도는 미확인). 곡사·드론 조준은 그대로 |
| **034** | CSH `PlayerCombat.ExecuteAttackBox`·`PlayerDash.OnDashHitEnemy`·`GreenDash` 가 **피해가 거부돼도** `AddDashGauge` 호출 | LHM 쪽에서 처리 (2026-12-02, 위 항목). CSH 수정 없음 |
| **036** | 초록 칩이 맞은 단계마다 비용 20 전액 환급 → 3단 = -20 +60, 안 죽는 보스에게 무한. 핑크 `StopDash` 의 `dashBuffered` 재대시는 게이지를 쓰지 않음. 에디터는 `dashCost = 1` 이라 빌드에서 확인할 것 | **CSH 설계 — LHM 수정 없음 (2026-12-02 현민: CSH 기준).** 제안: 콤보당 1회만 환급 |

- **변경 파일:** `BossController.cs`, `BossAttackPatterns.cs`, `Gimmick/BossFlowDriver.cs`, `Gimmick/BossIntroCutscene.cs`, `Gimmick/LegacyPatternBridge.cs`, `Gimmick/Pattern/JumpSlamPattern.cs`, `Gimmick/BossBattleRestart.cs`(새), `Assets/SYS/UI_v5/Runtime/V5BossBar.cs`
- **에디터 작업:** 없음. 테스트 씬 빌더 변경 없음 (추가 컴포넌트 없음). ※ 037 은 Build Settings 에 있는 `Chapter_1_Boss` 에서만 동작 (테스트 씬은 경고 후 기존 부활)
- **정적 점검:** 런타임 코드 임시 프로젝트 컴파일 오류 0 (현재 csproj 는 없는 파일 5개를 참조해 그대로는 빌드 안 됨 → Unity 에서 다시 생성).
- **자동 테스트 (Claude batchmode, 현민 지시 "테스트 해봐", 스크래치 격리 복사본·세이브 분리 → 원본 프로젝트 미실행):** 기존 자동 순회 실패 0 (43초) / 버그 전용 테스트 **수정 후 실패 0, 같은 테스트를 수정 전 코드로 돌리면 실패 15** (032 는 고정·낙하 단계와 C2 에서 y 15 에 갇힘 재현, 038 총알 469/469 뒤로, 035 알파 0.99 재등장). 031: 수정 전에도 스프라이트는 켜져 있음 → 화면 밖이라 안 보인 것이라는 추정과 일치 (제보 영상으로 확인은 못 함). 키·마우스 입력은 흉내 내지 못함 → 033 은 컴포넌트 꺼짐만, 프로모션은 코드 호출로 확인.
- **기획서 차이:** boss.md P5 "3발 연사(플레이어 조준)" → 앞쪽은 그대로 조준, 등 뒤일 때만 앞쪽으로 쏨 (038 현민 결정, boss.md 갱신 여부 판단 필요)
- **확인할 것 (Chapter_1_Boss):**
  1. 보스 테스트 창에서 P1 강제 → 도약·화면 밖·낙하 각각에서 프로모션 → 재생 후 보스가 바닥에서 예고부터, 이후 P1 착지 y 정상. 2P 콤보 안의 P1 도 1회
  2. 등장 컷씬 중 Space·좌우·좌클릭·우클릭 → 반응 없음, 끝나면 정상 조작. 공중에서 시작·Esc 건너뛰기도
  3. 일부러 사망 → 검은 화면 → 컷씬부터, 보스 HP 100%·1P, 플레이어 HP 가득·칩 유지. 처치 → 폭발 때 체력바 재등장 없음. 짓밟기·기관총 시작 뒤 등 뒤로 → 돌아보지 않고 맞지 않음
- **커밋 제안:** `[fix] 11/30 보스 버그: 프로모션 천장 구속, 인트로 점프, 체력바 깜빡임, 사망 재시작, 공격 방향 고정` — 위 8파일 + `BossBattleRestart.cs.meta`(Unity 생성) + `HANDOFF.md`

---

## 🛠 `열린 씬 보스에 v2 연결` = T36 + T67 + T54 방 값 한 번에 (현민 요청 2026-11-27, 기준 커밋 `90f8db9`) — 🎮 현민 확인 대기
- **변경 파일:** `Editor/BossSceneSetupTool.cs` (v2 연결에 그로기 바 생성·씬 전용 JumpSlamConfig 생성/방 측정 추가, `CreateGroggyBarCore` 분리, 검사 보고에 Jump Slam 방 값), `Editor/BossTestSceneBuilder.cs` (`ResolveOrCreateConfig` 가 기본 경로 에셋 우선)
- **🐞 현민 테스트 (13:55, Chapter_1_Boss) 자동 순회 7단계 전부 타임아웃 → 원인: 씬에 `GameClockDriver` 없음** (Test_Boss 에만 있음). v2 흐름은 `GameClock.World` dt 로 돌아서 dt = 0 → 루프 시작 후 첫 Telegraph 에서 정지, Groggy 진입 후 안 끝남 (Editor.log: 패턴 로그 0, `[Boss] 피해 … (Telegraph)` 만 반복). **수정:** v2 연결이 씬에 없으면 루트 `GameClock`(+GameClockDriver) 추가, 연결 상태 검사에 `GameClockDriver` ✓/✗ 추가. (CustomTimeManager·HitstopManager 는 씬에 있음)
- 측정된 방 값 (`JumpSlamConfig_Chapter_1_Boss.asset`, 13:51): x -10.87 ~ 27.86, 바닥 -4.00, 천장 10.00 ✓ (예상과 일치, 바닥은 타일 윗면)
- **정적 점검:** `dotnet build Assembly-CSharp-Editor.csproj` 오류 0. 리스크: 방 측정은 **에디터(Play 아님)에서 Physics2D 광선** → 실패하면 `!` 보고 후 공용 Config 연결 (수동 입력)
- **확인할 것:** 아래 체크리스트 "T36·T67·T54(방 값)" 대로 실행 → 보고의 방 값이 x -10.87 ~ 27.86, 바닥 -3.95, 천장 10 근처인지 / 그로기 바 생겼는지 / Play 에서 P1 그림자가 방 안에서만 움직이는지
- **커밋 제안:** `[chore] Boss Setup v2 연결에 그로기 바·씬 전용 JumpSlamConfig 자동 생성` — 위 2파일 + `HANDOFF.md`. 실행 후 생긴 `JumpSlamConfig_Chapter_1_Boss.asset`(+`.meta`)·`Boss Groggy.mat`(+`.meta`)·씬도 함께
- 작업 트리: `Assets/LHM/Test_Boss 1~6.unity`(+`.meta`) 삭제 상태 (현민 정리로 보임)

---

## 🛠 테스트 씬 보스 체력바 = 실제 씬과 같은 SYS 체력바 (현민 요청 2026-11-27, 기준 커밋 `3e0a15b`) — 🎮 현민 확인 대기
- **이유:** 테스트 씬 빌더가 체력바를 아예 만들지 않아 `Scenes_Main/Chapter_1_Boss` 와 달랐음. (실제 씬은 SYS 체력바, `BossController.healthBar` 는 비어 있고 LHM `BossHealthBar` 미사용)
- **이제 `UnMachine/Test Scene/Boss Arena` 가 만드는 것** (Chapter_1_Boss 값 그대로):
  - `Canvas` (Screen Space Overlay, Scale With Screen Size 1920×1080, Match 0, PPU 36) → `Boss Health Bar` (앵커 0.084·0.056, 위치 49.85·-50, 피벗 0.5·0)
  - → `Bored` (검은 테두리 Image 1600×70) + `Boss HP` (1600×60, Image 머티리얼 `SYS/Materials/Boss Health.mat`)
  - `Boss HP`: `UnifiedHealthBarVisual` (rootCanvas·sourceMaterial·barSize 1600×60) + `BossHealthBarBridge` (damageHandler = 보스 프리팹 `DamageHandler`, 고스트 On, 글로우·내부 글로우·시머·흔들림 Off, 딜타임 글로우 On, 딜타임 흔들림 30·14 / 0.8초)
  - 보스에 `DamageHandler` 가 없거나 머티리얼이 없으면 만들지 않고 경고. 완료 로그에 `체력바 SYS/없음` 표시.
- **추가 (같은 날): 그로기 바도 `Bored` 테두리까지 복제** — `Editor/BossSceneSetupTool.cs` (`CreateSysGroggyBar` 에 Root·테두리 복제, `FindHealthBarFrame` 추가). 테스트 씬도 이제 `Bored` 가 있으므로 같은 모양.
- **변경 파일:** `Editor/BossTestSceneBuilder.cs` (`CreateBossHealthBar`·`CreateUiRect`·`PlaceLeftAnchored` 추가, `Build` 에서 호출)
- **확인할 것:** 컴파일 → 테스트 씬 다시 생성 → Play → 보스 타격 시 체력바 감소·고스트 HP. 이후 `그로기 바 UI 만들기` 가 테스트 씬에서도 1순위(`Boss HP` 복제) 경로로 동작.
- **커밋 제안:** `[fix] 보스 테스트 씬에 SYS 보스 체력바 생성 (Chapter_1_Boss 와 동일)` — `BossTestSceneBuilder.cs`, `BossSceneSetupTool.cs`, `HANDOFF.md` (새 파일 없음 → `.meta` 없음)
- **작업 트리의 다른 변경 (현민 판단):** `.vscode/settings.json` — `files.exclude` 삭제 (현민 요청, VS Code 탐색기에 씬·프리팹·에셋 전부 보이게) / `ProjectSettings/EditorBuildSettings.asset` — 작업 전부터 수정돼 있던 Unity 자동 변경

---

## 🎬 연출 보강: 걷기·점프·미사일·돌진 예고 (2026-11-30, 현민 요청) — ✅ 자동 테스트 통과, 🎮 눈 확인 대기
> **현민 에디터 자동 플레이 (06:24): 실패 0 (55초)** — 점프 도약 연출(애니+부스터) 8회, 착지 Lending 8회, 휴식 걷기 3회(Walk 애니 O), 돌진 예고 띠 4회 + 기존 항목 전부 ✓, Console 에러 0.
> 에셋이 없는 효과는 코드 생성 임시 파티클 (`Gimmick/BossFx.cs` 공용: 터지는 먼지·꼬리·흰 사각 스프라이트·화면 흔들림). 수치는 전부 인스펙터.

| 영역 | 추가된 것 | 조정 위치 |
|---|---|---|
| **걷기** (v2 휴식) | ⚠ 기존엔 v2 이동이 애니 없이 미끄러짐 → 움직이는 동안 `Walk` 트리거, 멈추면 `StopWalk`. 1P: 발걸음(0.45초)마다 발밑 먼지 + 흔들림 0.06. 2P: 부스터 불꽃·소리 | `BossFlowConfig` "휴식 걷기 연출" |
| **점프 P1** | 도약: `Jumping 0` 애니 직접 재생 + 부스터 불꽃·소리 + 발밑 흙먼지 + 흔들림 0.25 → 화면 밖에서 부스터 끔 → 착지: `Lending` 애니 | `JumpSlamConfig` "도약 연출" |
| **미사일 (곡사)** | 발사마다 흔들림 0.12, 포탄 상승·낙하 동안 회색 연기 꼬리(포탄이 터져도 연기는 흩어지며 사라짐), 착탄 3종(일반·공중·바운스) 흔들림 0.22 | `BossAttackPatterns` "곡사 발사 연출", 포탄 프리팹 `HowitzerCannonball` "연출" |
| **돌진 P2** | **예고 띠**: P2·C1 예고 + 돌진 준비 0.3초 동안 보스→플레이어 쪽으로 판정 높이(`chargeHitBox`) × 벽까지(최대 15) 빨간 반투명 띠, 깜빡임, 달리기 시작하면 사라짐 (C4 처럼 예고 없는 돌진도 준비 0.3초 동안). 달리는 동안 발밑 먼지 꼬리, 벽 충돌 시 벽 쪽 먼지 폭발 + 흔들림 0.45 | `BossAttackPatterns` "돌진 예고·연출" |

- **추가 수정 (2026-11-30, 현민 요청):**
  - 돌진 예고 띠 높이 = **보스 몸 전체**(몸체 콜라이더 바닥~머리). 콜라이더가 꺼져 있으면 판정 박스. ※ 실제 돌진 피해 판정은 그대로 `chargeHitBox` — 띠가 판정보다 클 수 있음.
  - P1 충격파 업그레이드 (프리팹 없을 때): 주황 사각형 → **휘어진 파동 스프라이트**(코드 생성 64×32, 앞 흰-노랑 → 주황 → 붉은 갈색, 위로 갈수록 뒤로 휨) + 등장 확대(0.08초)·높이 일렁임·밝기 깜빡임 + 지나간 자리 **흙먼지·불똥 꼬리** + 벽에 닿으면 **흩어지는 폭발**. 판정(폭 1·높이 1)은 그대로. `JumpSlamConfig` "충격파 모양": 보이는 길이 ×2.5·높이 ×1.4·색조·꼬리 On/Off.
  - **돌진 이펙트 교체 (현민: 기존 빔 `10_Beam_4_0`·`BOO` 프리팹이 별로):** `BossAttackPatterns.useCodeChargeFx`(기본 On) → 프리팹 대신 `Gimmick/ChargeFx.cs` 코드 연출: ① 점화 = 등 뒤 불똥 폭발 + 흔들림 0.15 ② **잔상** = 0.04초마다 보스 실루엣(주황 → 붉은색, 0.25초 페이드) ③ **속도선** = 몸 높이 전체에서 뒤로 흐르는 길쭉한 흰 선 ④ **앞 공기 파동** = 몸 앞 파동 스프라이트(몸 높이, 깜빡임). 발밑 먼지·벽 충돌·Brake 는 그대로. 끄면 예전 프리팹. 씬의 프리팹 참조는 그대로 둠. 자동 테스트 항목 "돌진 코드 연출" 추가.
  - 🐞 **돌진 판정이 예고 띠보다 작게 나감 (현민 발견):** Chapter_1_Boss 의 `chargeHitBox`(와 `stompHitBox`)가 **보스 루트 자체**라 판정 = "발밑 중심 3×3"(절반 땅속, 몸 위쪽 없음)이었음 → `chargeHitUsesBody`(기본 On): 돌진 판정 = **보스 몸체 콜라이더 전체 = 예고 띠와 같은 범위**. 벽 충돌 먼지 위치도 같은 박스 기준. Scene 뷰 Gizmo(빨강)로 마지막 돌진 판정 표시.   - 🐞 **짓밟기(P3) 판정도 같은 원인으로 발밑 3×3 → 수정 (현민 요청):** `stompHitUsesBody`(기본 On): 바라보는 쪽으로 **몸 가운데 ~ 몸 앞면 + 3 Unit**(spec 6장 P3 "전방 3 Unit", `stompForwardRange`), 세로는 몸 전체(점프 회피 공격 아님 — 정답은 거리·일섬). 짓밟기 충격 이펙트는 내려찍는 앞쪽 바닥에. Scene 뷰 Gizmo(노랑)로 마지막 짓밟기 판정 표시.
  - **짓밟기 예고 범위 + 연출 (현민 요청):** 예고 동안 판정 범위를 주황 반투명 박스로 표시(보스가 돌면 따라감, 내려찍기 직전으로 갈수록 빨리 깜빡임, 내려찍는 순간 사라짐). v2 예고(P3)에서 Driver 가, 예고 없는 짓밟기(C1 두 번째 단계)는 다리 드는 동안 `Stomp()` 가 켬. 내려찍는 순간: 히트스톱 0.05(spec 6장 P3) + 발 앞 흙먼지 폭발 + 튀는 돌 파편 + 바닥 따라 넓어지며 사라지는 충격 섬광 (기존 흔들림 유지). `BossAttackPatterns` "짓밟기 예고·연출". 자동 테스트 항목 2개 추가.
  - **공중 폭발탄(AirBurst) 외형 구분 (현민 요청):** 곡사 탄종 중 땅에 닿기 전 터지는 탄 = **청록 몸체 + 포탄 모양 청록 테두리(깜빡임) + 청록 연기 꼬리**. 일반·바운스는 프리팹 색(빨강)·회색 연기 그대로. `HowitzerCannonball.SetAmmoType` 에서 적용, 풀 반환 시 원래 색. 포탄 프리팹 `HowitzerCannonball` "탄종 외형" 에서 색·테두리 크기·깜빡임 조정.
    - **경고 마커도 청록 (현민 요청):** 공중 폭발탄이 떨어질 자리의 마커만 `howitzerAirBurstMarkerColor`(청록). 마커는 풀·드론과 공유 → `BossController.GetWarningMarkerFromPool` 이 꺼낼 때마다 원래 재질·색으로 되돌림.
      - 🐞 1차 구현에서 **마커가 안 보임 (현민 발견)** → 원인: 빨간 그림에 청록을 곱하면 거의 검정 + 메시 재질 색 속성(MaterialPropertyBlock) 덮어쓰기·비우기. 수정: **메시는 건드리지 않고**, 스프라이트만 단색 실루엣 재질(피격 흰색과 같은 방식)로 밝은 청록. 메시(바닥 표시)는 원래 색 그대로.
      - **청록 링 추가 (현민 요청):** 공중 폭발탄 마커 둘레에 커졌다 작아지며 깜빡이는 청록 고리 (마커 자식 별도 오브젝트, 마커 그림 크기 × 1.4). 마커 원본은 건드리지 않음, 풀에서 꺼낼 때 숨김. `BossFx.RingSprite`(코드 생성 고리), `Gimmick/BossFxPulse.cs`(새, 박동 연출).
  - **🎬 보스 등장 컷씬 (현민 요청 — 기존 "위에서 2초 낙하" 대체):** `Gimmick/BossIntroCutscene.cs`(새), `BossController._useIntroCutscene`(기본 On, 끄면 예전 낙하). 약 5초, **Esc/Enter 건너뛰기**:
    ① 위아래 시네마틱 바 + 플레이어 정지(`CustomTimeManager` Player 배율 0 요청 → 끝·취소 시 해제, CSH 수정 없음) ② 착지 지점 그림자가 커지며 붉게 깜빡 + 점점 강해지는 땅울림 ③ 가속 낙하(Jumping 애니·부스터·주황 잔상) ④ 착지: 히트스톱 0.12·흔들림 0.8·화면 흰 섬광·바닥 따라 퍼지는 충격 고리·흙먼지 70·파편 24·Lending 애니 ⑤ 포효: 몸 붉게 2번 번쩍 + 긴 흔들림 + 화면 아래 이름 타이틀(「판타스틱 베이비」/ CHAPTER 1 · BOSS) ⑥ 바 빠짐 → BGM → BattleStarted.
    - 카메라는 움직이지 않음(CameraFollow 줌은 플레이어 추적용) — 흔들림만. 등장 중 무적(Appearing) 그대로. 타이틀 글꼴은 `Intro Title Font`(비우면 OS 한글 글꼴, 예: SYS/Font/GalmuriMono 지정 가능). UI·이펙트는 코드 생성 후 파괴.
- 부스터: `BossController.SetBoosterFx(bool)` 새로 (이펙트·소리만). 레거시 `SetBoosterActive` 는 그대로 동작, 컨트롤러에 없는 트리거(`BoosterJump`·`StopBooster`)는 건너뜀 (경고 방지). `PlayAnimatorState`·`SetAnimatorTriggerIfExists` 공개.
- 레거시 돌진의 최대 거리 15 하드코딩 → `chargeMaxDistance`(기본 15, 동작 같음).
- 자동 테스트에 확인 항목 4개 추가: 점프 도약 연출(애니+부스터), 착지 Lending 애니, 휴식 걷기(Walk 애니), 돌진 예고 띠.
- 변경 파일: `Gimmick/BossFx.cs`(새), `Gimmick/BossWalkFx.cs`(새), `Gimmick/BossFlowConfig.cs`, `Gimmick/BossFlowDriver.cs`, `Gimmick/Pattern/JumpSlamPattern.cs`, `Gimmick/Pattern/JumpSlamConfig.cs`, `BossController.cs`, `BossAttackPatterns.cs`, `HowitzerCannonball.cs`, `Editor/BossBatchPlayTest.cs`
- **확인 필요 (현민):** 컴파일 → 통합 창 ② 자동 플레이(새 항목 4개 ✓) → ③ 수동으로 눈 확인: 걷기 애니가 자연스러운지(Walk 상태 전이가 컨트롤러에 있는지), 점프·착지 애니, 부스터 불꽃 위치, 연기 꼬리, 돌진 예고 띠 높이·길이, 흔들림 세기들.
- 커밋 제안: `[feat] 보스 연출 보강: 걷기 애니·발걸음, 점프 애니·부스터, 미사일 연기·흔들림, 돌진 예고 띠·먼지`

---

## 🧪 보스 테스트 통합 창: `UnMachine/보스 테스트 (통합)` (2026-11-30, 현민 요청)
> 흩어져 있던 테스트 도구를 한 창으로. (기존 개별 메뉴 `Boss Setup/…`·`Boss Test/…`·`Test Scene/…` 도 그대로 동작)

| 탭 | 언제 | 할 수 있는 것 |
|---|---|---|
| **① 준비** | Edit 모드 | Chapter_1_Boss 열기 · 테스트 씬 만들기 · **연결 상태 검사**(결과를 창에 표시, ✗ 개수) · v2 연결 · 그로기 바만 만들기 |
| **② 자동 테스트** | Edit 모드 | **이 씬 / Chapter_1_Boss 자동 플레이** (P1 → 피격 → 그로기 → 2P → C1 → C1 Brake → C2~C4 → 사망, 약 45초) · 마지막 보고서 표시(✓/✗) · 보고서 복사 · batchmode 명령 |
| **③ 수동 테스트** | Play 중 (Play 누르면 자동 전환) | 상태(흐름·페이즈·패턴·점프 단계·HP·그로기·남은 탄) · 조작(강제 단위 P1~C4, 2P 전환, HP 50%, 사망, 그로기 +25/진입, 기절) · 자동 판정 체크리스트 · 순회 · 보고서 복사 |

- 변경: `Editor/BossTestPanel.cs`(탭 3개로 확장, 메뉴 이름 변경), `Editor/BossSceneSetupTool.cs`·`Editor/BossBatchPlayTest.cs`(창에서 부를 `internal` 입구 + 마지막 보고서 저장). 씬 열기·Play 진입·팝업은 GUI 처리 뒤(`delayCall`) 실행.
- 확인: 현민 Unity 시작 시 컴파일 에러 0 (batchmode 재검증은 Unity 가 켜져 있어 못 함). **창 동작은 현민 확인 필요.**
- **현민 에디터 실행 결과 (2026-11-30 06:08, 통합 창 ② → Chapter_1_Boss 자동 플레이): ✅ 실패 0 (53초)** — P1 착지 연출·피격(T35)·그로기·2P 전환·C1 두 경로·C2~C4·콤보 신호·사망 후 잔여 0·Console 에러 0.
  - 그 전 시도의 문제와 수정: ① Test_Boss(참조 누락 씬)에서 v2 꺼짐 → P1 무한 대기 ⇒ 시작 전 연결 검사 + 실행 중 v2 꺼짐 즉시 실패 보고서 ② 테스트 중 스크립트 수정 → Play 중단 ⇒ "✗ 중단 — 이유" 보고서 ③ T35 가 실제 시간 0.5초로 판정 → 에디터 저fps(약 15fps)에서 오판 ⇒ 게임 시간 0.4초 + 12프레임 뒤 판정.
- 커밋 제안: `[chore] 보스 테스트 통합 창 (준비·자동·수동 탭)` — 위 3파일

---

## ★ [현민(LHM) 작업 · 외부 스크립트] 표시 목록 (2026-11-30, 현민 요청)
> 다른 팀원(CSH·SYS·LJS)·공용(Scripts)·외부 에셋(Hovl) 스크립트를 쓰거나, 공용 파일을 바꾼 곳. 코드에는 같은 태그 주석이 있다 → `grep -rn "현민(LHM) 작업 · 외부 스크립트" Assets/LHM`.
> 다른 팀원의 .cs 수정은 **SYS `V5BossBar.cs` 1줄뿐** (BUG-035, 현민 승인). 나머지는 호출·참조·런타임 값 변경만.

| 대상 (소유) | 현민 코드 위치 | 하는 일 |
|---|---|---|
| `CameraFollow` (CSH) | `Gimmick/Pattern/JumpSlamPattern.cs`, `BossAttackPatterns.cs`(레거시), `Editor/BossTestSceneBuilder.cs` | `ShakeCamera` 호출 / 테스트 씬에 붙이기 |
| `HitstopManager` (CSH) | `Gimmick/GameClockDriver.cs`, `Editor/BossTestSceneBuilder.cs` | `TriggerHitstop` 위임 / 테스트 씬 배치 |
| `PlayerState` (CSH) | `Editor/BossBatchPlayTest.cs` | **자동 테스트 중에만** currentHP 최대 유지·위치 이동 (런타임 값) |
| `PlayerMove`·`PlayerDash`·`PlayerCombat` (CSH) | `Gimmick/BossIntroCutscene.cs` | 컷씬 동안 컴포넌트 끄기, `CancelAllDashes` 호출 |
| `PlayerState` (CSH) | `BossController.cs`, `Gimmick/BossBattleRestart.cs` | 사망 여부 읽기, 재시작 시 HP·스태미나·게이지 회복 |
| `V5BossBar` (SYS) | `V5BossBar.cs` **1줄 수정** | 사망 뒤 알파가 다시 올라가지 않게 |
| `CustomTimeManager` (Scripts 공용) | `Gimmick/GameClockDriver.cs`, `Editor/BossTestSceneBuilder.cs` | 적 배율 읽기 / 테스트 씬 배치 |
| `AudioManager` (LJS) | `Editor/BossTestSceneBuilder.cs` | 테스트 씬 배치 |
| `UnifiedHealthBarVisual`·`BossHealthBarBridge` (SYS) | `Gimmick/BossGroggyBar.cs`, `Editor/BossSceneSetupTool.cs`, `Editor/BossBatchCheck.cs`, `Editor/BossTestSceneBuilder.cs` | 그로기 바로 재사용(SetFill) / 씬의 체력바·테두리 **복제**(원본 그대로) / 검사 |
| `HS_ScreenEffect` (Hovl 에셋) | `BossController.cs` 2곳 | 전환 이펙트 설정값 |
| **공용 씬** `Scenes_Main/Chapter_1_Boss.unity` | `Editor/BossBatchApply.cs` (2026-11-30 실행·저장) | 보스에 v2 컴포넌트 4개, `GameClock`, `Canvas/Boss Health Bar/Groggy Bar` 추가 (+466/−0) |
| **공용 애니메이터** `Sprites/.../New_Boss/Boss.controller` | `Editor/BossBatchApply.cs` (2026-11-30 실행·저장) | Int `State` 파라미터 1개 추가 (상태·전이 그대로) |
| 새 머티리얼 `LHM/1_Material/Boss Groggy.mat` | `Editor/BossSceneSetupTool.cs` | SYS `Boss Health.mat` **복사본** (원본 그대로) |
| (부작용) `Hovl Studio/.../Screen microcircuit.prefab` | Play 할 때 Hovl 에셋이 스스로 바꿈 | 커밋 전 `git checkout` 으로 되돌릴 것 |

- 커밋 메시지에도 공용 파일을 건드린 커밋(씬·애니메이터)은 `[asset] (현민) …` 처럼 표시 권장.

---

## ★ 마감 정리 결과 (2026-11-30, 기준 커밋 `eabebdc`) — 현민 커밋 대기
> 현민 승인: Chapter_1_Boss 저장·Animator 파라미터 추가는 Claude 가 batchmode 로 실행 (AI_RULES 0장 2번·6장 예외, 채팅 승인).

### 한 일
| 항목 | 결과 |
|---|---|
| Chapter_1_Boss v2 연결 + 그로기 바 **저장** (T36 ✂️·T67 ✂️) | `BossBatchApply.ApplyChapter1` (연결 툴 실행 → 저장). 씬 diff **+466 / −0** (보스 컴포넌트 4개, `GameClock`, `Canvas/Boss Health Bar/Groggy Bar`→`Root`→`Bored`·`Fill`). URP PixelPerfectCamera 가 batchmode 창 비율로 바꾼 Main Camera Viewport Rect 는 (0,0,1,1) 로 복원 후 저장 |
| `Boss.controller` 에 Int `State` 추가 | 상태·전이 변경 없음 (+6줄). `Parameter 'State' does not exist` 경고 179회 → **0** |
| T59 증기·경고음 | 프로젝트에 에셋 없음 → `ComboSignalView` 가 칸이 비면 **코드 생성 임시 증기**(흰 연기 30개, 보스 위 4 Unit) + **임시 비프음**(880Hz 삐-삐) 사용. 보스에 AudioSource 가 없으면 런타임에 추가 |
| 최종 회귀 (저장된 씬) | 자동 플레이 순회 **실패 0** (44초): P1 착지 연출·피격 흰색·그로기·2P 전환·C1(Brake·명중 두 경로)·C2~C4·콤보 신호(증기 임시·경고음 임시)·사망 후 잔여 0·Console 에러 0 |

### 남은 것 (선택, 동작엔 영향 없음)
- ~~Animator 경고 `AttackStart`·`stopHowitzer`~~ → **해결 (2026-11-30)**: 에셋은 그대로 두고 `BossAttackPatterns` 가 Animator 에 **있는 파라미터만** Set/ResetTrigger 하도록 (`SetTriggerIfExists`). 자동 순회에서 Animator 경고 0, 실패 0.
- 눈·귀로 볼 것: 착지 정지감·흔들림·흙먼지, 피격 흰 실루엣, Brake 미끄러짐, 임시 증기 위치(`Placeholder Steam Offset`)·비프음.
- 진짜 증기 파티클·경고음 에셋이 생기면 `ComboSignalView` 의 `Steam`·`Warning Clip` 에.

### 커밋 제안 (현민)
0. 먼저 되돌리기: `git checkout -- "Assets/Hovl Studio/Fullscreen effects/Prefabs/Screen microcircuit.prefab"` (테스트 Play 부작용)
1. `[feat] 보스 연출 보강: P1 착지(T51✂️)·피격 흰색+히트스톱(T35)·C1 Brake·콤보 신호 임시 증기/경고음(T59)` —
   `BossAttackPatterns.cs`, `BossController.cs`, `Gimmick/BossFlowDriver.cs`, `Gimmick/ComboSignalView.cs`, `Gimmick/Pattern/JumpSlamConfig.cs`, `Gimmick/Pattern/JumpSlamPattern.cs`
2. `[asset] Chapter_1_Boss 보스 v2 연결 + 그로기 바, Boss.controller State 파라미터` — `Scenes_Main/Chapter_1_Boss.unity`, `Sprites/.../New_Boss/Boss.controller`
3. `[chore] 보스 batchmode 툴: 자동 플레이 테스트·연결 검사·마감 적용` — `Editor/BossBatchPlayTest.cs`, `Editor/BossBatchCheck.cs`, `Editor/BossBatchApply.cs` (+ 각 `.meta`)
4. `[docs] 마감 정리 HANDOFF·BACKLOG` — `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`

---

## C1 Brake 정지 연출 (T57 보강, 2026-11-29 현민 "다음" 승인) — 🎮 눈으로 확인 대기
- 근거: boss.md 8장 C1 "플레이어를 지나치고 0.3초 뒤 `Brake` 로 정지", 2장 `Brake.anim`(C1 정지) / 기준 커밋 `eabebdc`
- **변경 (`BossAttackPatterns.cs`, C1 첫 단계에서만):** 뚝 멈추던 Brake → `BrakeSlide`: ① `Boss.controller` 의 **Brake 상태를 `Animator.Play` 로 직접 재생** (전이 파라미터가 없어서, 에셋 수정 없음. 상태 없으면 건너뜀) ② 흙먼지 프리팹(선택, `chargeBrakeDustPrefab`) ③ 돌진 속도 → 0 감속 0.25초(`chargeBrakeSlideTime` 〔임시값〕). 미끄러지는 동안 돌진 판정·벽 감지 유지.
- **확인 (Claude batchmode, Chapter_1_Boss):** 자동 순회에 `C1Brake` 단계 추가(플레이어를 9 Unit 띄워 돌진 통과). 이번 실행에선 C1 단계에서 이미 지나침 → **Brake 로그 1회 + `Completed`**, 다른 실행에선 **`ChargeHitPlayer`** → C1 두 경로 모두 확인. 전체 실패 0 (59초), Console 에러 0.
- **발견:** `Boss.controller` 파라미터에 `State`(Int) 가 없고 소문자 `state`(Trigger) 만 있음 → 그동안 반복된 `Parameter 'State' does not exist` 경고의 원인. T36(Animator 에디터 작업)에서 Int `State` 추가하면 사라짐.
- **눈으로 볼 것 (현민):** Brake 애니가 자연스러운지, 미끄러지는 거리(0.25초 감속) — 너무 길거나 짧으면 `Charge Brake Slide Time`.
- **커밋 제안:** `[feat] C1 Brake 정지 연출 (Brake 애니 + 감속 미끄러짐)` — `BossAttackPatterns.cs`, `Editor/BossBatchPlayTest.cs`, `8_MD/HANDOFF.md`

---

## T35 피격 흰색 번쩍임 + 히트스톱 (🗑 → 되살림, 2026-11-29 현민 "다음" 승인) — 🎮 눈으로 확인 대기
- 근거: boss.md 5장 Hit "흰색 번쩍임 + 0.05초 히트스톱", 4장 피격 무적/점멸 0.2초/3회 (v1 유지) / 기준 커밋 `eabebdc`
- **변경 (`BossController.cs`, v2 흐름에서만 — 레거시는 그대로):**
  - `TakeDamage` 에서 피해가 들어가면 `GameClock.HitStop(0.05)` (World 정지 + HitstopManager 위임. 플레이어 공격 히트스톱과 겹치면 긴 쪽 유지 → 이중 정지 없음)
  - 피격 점멸(0.2초 3회)의 **"꺼짐" → "흰 실루엣"** (기존은 스프라이트를 꺼서 흰색을 덮어도 안 보임). 흰색 = 인스펙터 `Hit White Material`, 비우면 `GUI/Text Shader` 로 런타임 생성. 원래 머티리얼은 저장했다가 복원, 전환 시 `CancelHitInvincibility` 에서도 복원. 예고 틴트(색)는 건드리지 않음.
- **확인 (Claude batchmode, Chapter_1_Boss):** 자동 순회에 피격 단계 추가 → `피해 로그 O · 히트스톱 O · 흰색 번쩍임 O · 0.5초 뒤 흰색/숨김 남음 0`, 실패 0, Console 에러 0. (IDE 의 CS1503·CS0436 은 VSCode 전용 — Unity 컴파일 에러 0)
- **눈으로 볼 것 (현민):** 흰 실루엣이 잘 보이는지(URP 2D 에서 GUI/Text Shader 렌더), 연타 시 히트스톱 0.05 가 너무 무거운지 (`Hit Stop Seconds` 로 조정, 0 = 끔). 2P 붉은 틴트 중엔 실루엣이 옅은 빨강.
- **커밋 제안:** `[feat] T35 보스 피격 흰색 번쩍임 + 히트스톱 0.05` — `BossController.cs`, `Editor/BossBatchPlayTest.cs`(피격 단계), `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`

---

## T51 ✂️ P1 착지 연출 (🗑 → 되살림, 2026-11-29 현민 "다음" 승인) — 🎮 눈으로 확인 대기
- 근거: boss.md 6장 P1 연출 "착지 프레임 히트스톱 0.08초, 화면 흔들림 강, 흙먼지·파편 파티클" / 기준 커밋 `eabebdc`
- **변경:** `JumpSlamPattern.Land` 끝에 `PlayLandingFeedback` — 판정·충격파 생성 **뒤에** ① `GameClock.HitStop(0.08)` (GameClockDriver 가 HitstopManager 에도 위임) ② CSH `CameraFollow.ShakeCamera(0.5, 0.6)` 〔임시값, 레거시 짓밟기 0.4/0.3 의 '강'〕 ③ 흙먼지: Config 프리팹 → 레거시 `stompEffectPrefab` → 둘 다 없으면 **코드 생성 임시 파티클**(흙빛 사각 파편 24개, 위쪽 부채꼴, 중력, 1개 재사용).
  - `JumpSlamConfig` 필드 추가: 히트스톱·흔들림 시간/세기·흙먼지 프리팹/수명·임시 흙먼지 색/수 (기존 에셋엔 기본값 자동). `BossAttackPatterns.StompEffectPrefab` 읽기 전용 1줄, Driver 가 패턴 생성 시 넘김.
- **확인 (Claude batchmode, Chapter_1_Boss):** 착지 로그 `연출 히트스톱 0.08 · 흔들림 O · 흙먼지 임시 파티클`, 자동 순회 실패 0 (48초), Console 에러 0. Chapter_1_Boss 보스의 `stompEffectPrefab` 은 비어 있음 → 임시 파티클 사용 중.
- **눈으로 볼 것 (현민):** 착지 순간 정지감이 너무 길거나 짧은지, 흔들림 세기, 흙먼지 모양·색 (`JumpSlamConfig_Chapter_1_Boss` 에서 조정). 마음에 드는 먼지 프리팹이 생기면 `Landing Dust Prefab` 에.
- **커밋 제안:** `[feat] T51 ✂️ P1 착지 연출: 히트스톱 0.08·화면 흔들림·흙먼지` — `Gimmick/Pattern/JumpSlamPattern.cs`, `Gimmick/Pattern/JumpSlamConfig.cs`, `BossAttackPatterns.cs`, `Gimmick/BossFlowDriver.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`

---

## 🛠 자동 플레이 테스트 (2026-11-29, 기준 커밋 `eabebdc`)
- **에디터 메뉴:** `UnMachine/Boss Test/자동 플레이 테스트 (Chapter_1_Boss)` — 저장 여부 묻고 보스 씬 열기 → (연결 안 됐으면 메모리에서만 연결) → Play → P1 → 그로기 → 2P → C1~C4 → 사망 자동 → Play 종료 → 씬을 디스크 상태로 다시 열기 → 결과 팝업 + 보고서 클립보드. `… (열린 씬)` = 이미 v2 연결된 지금 씬에서.
  - 플레이어는 가만히, 체력은 매 프레임 최대로 (피격 판정은 그대로). 판정 = 테스트 패널과 같은 로그·상태 기준.
- **batchmode (Unity 꺼져 있을 때):** `Unity.exe -batchmode -projectPath . -executeMethod UnMachine.EditorTools.BossBatchPlayTest.RunChapter1Play -logFile x.log` / 연결만 검사: `…BossBatchCheck.RunChapter1Setup`
- **결과 (Claude 가 batchmode 로 직접 실행, 현민 지시):** 연결 검사 39/39 ✓, Play 자동 순회 실패 0 (44·46초, 2회). 착지 몸체 적중 1(피해 8), 그로기·전환·틴트·C1~C4·콤보 신호·사망 후 잔여 0·Console 에러 0.
- ⚠ Play 할 때마다 `Hovl Studio/.../Screen microcircuit.prefab` 파티클 크기가 화면 비율에 맞춰 바뀜 (전환 이펙트, 기존 현상) → `git checkout -- "Assets/Hovl Studio/Fullscreen effects/Prefabs/Screen microcircuit.prefab"` 로 되돌리기.
- **변경 파일:** `Editor/BossBatchCheck.cs`, `Editor/BossBatchPlayTest.cs` (새, + `.meta`)
- **커밋 제안:** `[chore] 보스 자동 플레이 테스트 (에디터 메뉴 + batchmode)`

---

## 🛠 보스 씬 연결 툴: `UnMachine/Boss Setup` (현민 요청 2026-11-27, 기준 커밋 `bc3c69d`)
- **쓰는 법:** 실제 보스 씬을 열고 보스 선택 → `열린 씬 보스에 v2 연결` → Console 보고 확인 → Ctrl+S. `연결 상태 검사` = 읽기 전용 점검.
- **하는 일:** 보스에 `BossFlowDriver`·`BossTelegraphView`·`ComboSignalView`·`BossGroggyDriver` 추가(없을 때만), Config 4종(BossFlow·PatternTable·Groggy·JumpSlam — 없으면 `3_ScriptableObject` 에 생성) 연결, `BossController` Flow Driver·Use Flow V2 On. **이미 값이 있는 칸은 덮어쓰지 않음.** Undo 한 묶음, 씬 Dirty 표시만.
- **`그로기 바 UI 만들기` (T67):**
  - **1순위 (Chapter_1_Boss 등 SYS 체력바 씬, 현민 지정):** 보스 `DamageHandler` 에 연결된 `BossHealthBarBridge` 의 비주얼(`Boss HP`, `UnifiedHealthBarVisual`)을 복제 → 체력바 바로 아래 `Groggy Bar`(+BossGroggyBar) → `Root`(켜고 끔) → `Bored`(테두리 복제, 같은 두께) + `Fill`(복제본, 브릿지 제거). 테두리 = 같은 부모의 `Bored`, 없으면 체력바를 감싸는 형제 Image (없으면 테두리 없이). 같은 폭, 높이 = 체력바 × 0.35(최소 8), 테두리끼리 간격 8. 머티리얼은 `Boss Health.mat` → **`Assets/LHM/1_Material/Boss Groggy.mat`** 복사(채움 색 `_ColorFill` 주황, 원본 그대로).
  - 2순위: 레거시 `BossController.healthBar` 아래 Image 바 → 3순위: Canvas 위쪽 가운데 (Canvas 없으면 `BossUICanvas` 생성). 이미 BossGroggyBar 가 있으면 만들지 않음.
  - `BossGroggyBar.cs` 수정: `_visual`(UnifiedHealthBarVisual) 칸 추가 — 지정 시 Image 대신 `SetFill(게이지)`, 표시될 때 고스트 HP 끔.
- **안 하는 일:** 씬 열기·저장, 프리팹 원본 수정, 증기·경고음(T59)·JumpSlamConfig 방 값(T54).
- **변경 파일:** `Editor/BossSceneSetupTool.cs` (새), `Editor/BossTestSceneBuilder.cs` (`ResolveOrCreateConfig` private → internal 1줄)
- **규칙 변경 제안 (현민 판단):** AI_RULES 0장 2번 예외에 "현민이 요청한 **열린 씬 연결 툴**(Undo 가능, 저장은 현민, 기존 값 덮어쓰기 없음)" 추가. 이번 툴은 채팅에서 현민이 허락한 1회 예외로 작성.
- **커밋 제안:** `[chore] 보스 씬 v2 연결 툴 (UnMachine/Boss Setup)` — 위 2파일 + `BossSceneSetupTool.cs.meta`

---

## 🛠 테스트 도구: `UnMachine/Boss Test Panel` (현민 요청, 기준 커밋 `70953f2`)
- **쓰는 법:** 메뉴 `UnMachine/Boss Test Panel` 로 창 열기 → (테스트 씬에서) Play → 보스 자동 탐색.
  - **조작:** 강제 단위 P1~C4·해제 / 2P 전환(HP 49%) / HP 50% 경계 / 사망 / 그로기 +25 / 그로기 진입 / 기절
  - **상태:** 흐름·남은 시간·페이즈·배율 / 현재 패턴 / P1 점프 단계·피해 거부 / HP·그로기 / 씬에 남은 탄(포탄·총알/파편·에너지탄·마커·충격파·드론)
  - **체크리스트 (자동 판정):** P1 착지·충격파 적중·화면 밖 피해 0 / 그로기 / 2P 전환+틴트 / 전환 직후 남은 탄 0 / C1~C4 끝(이유 표시) / 콤보 신호 먼저 / 사망 후 남은 것 0 / Console 에러 0
  - **자동 순회:** P1 → 그로기 → 2P 전환 → C1 → C2 → C3 → C4 → 사망 (각 단계 완료 로그를 기다림, 최대 30초). 플레이어는 피하기만.
  - **보고서 복사:** 결과를 클립보드로 → 채팅에 붙여 주면 판단·수정.
- **변경 파일:** `Editor/BossTestPanel.cs` (새), 디버그 진입점(`#if UNITY_EDITOR`, 빌드 제외): `BossController.cs`(HP 비율·즉시 사망·마커 수·피해 거부 여부), `Gimmick/BossFlowDriver.cs`(강제 단위·기절·페이즈·패턴 이름·점프 단계·충격파 수), `Gimmick/BossGroggyDriver.cs`(+N), `Gimmick/Pattern/JumpSlamPattern.cs`(충격파 수, 런타임 읽기 전용)
- **한계:** 판정은 GameLog 문구 기준 (문구를 바꾸면 패널도 수정). 회피·점프 같은 손맛과 색·이펙트는 눈으로. C1 예외(명중·벽)는 자동 순회에서 일부러 맞거나 벽에 붙어야 나옴.
- **커밋 제안:** `[chore] 보스 테스트 패널 (자동 체크리스트·자동 순회·보고서)` — 위 파일 + `BossTestPanel.cs.meta`, `8_MD/HANDOFF.md`

### 현민 씬 테스트 결과 — 2차 (2026-11-27 12:25, 테스트 씬) ✅ 13/13 통과
- 착지 몸체 피해 수정 확인 (`몸체 적중 1 (피해 8)`), 충격파 적중 1회, 그로기 진입 1회 (자동 순회 그로기 단계), 나머지 1차와 동일하게 통과. Console 에러 0.
- 상태: **T46·T55·T56·T57·T58·T34·T23 씬 통과 → 현민 커밋 대기.** (T38·T39·T60·T61·T63 은 이전 커밋분)
- 남은 수동 확인(선택): C1 정상 경로 `Completed`(돌진 회피 → 0.3초 뒤 Brake → 짓밟기), C1 `WallStun`(벽에 바짝 붙어 점프), 눈으로 볼 것(아래).

### 현민 씬 테스트 결과 — 1차 (2026-11-27 12:14, 테스트 씬)
- ✓ 11 / ✗ 0 / 미확인 2. 컴파일 OK, Console 에러 0.
- ✓ T46 P1 착지 6회, 화면 밖 피해 0 / ✓ T33·T34 전환 + 붉은 틴트 / ✓ T23 전환 직후·사망 후 남은 탄·드론·충격파 0
- ✓ T56 C2·C3 Completed / ✓ T57 C1 (ChargeHitPlayer 경로), C4 Completed / ✓ T58 콤보 신호 4/4 먼저
- 미확인: T46 충격파 적중(서서 맞아보기), T61 그로기(→ 자동 순회에 그로기 단계 추가함). C1 정상 경로(돌진 회피 → Brake → 짓밟기 = `Completed`)와 WallStun 경로도 아직 기록 없음.
- 🐞 수정 (같은 날): **착지 몸체 피해가 항상 0** — 보스가 중력 0 이라 배치 높이(테스트 씬 y 3)에 떠 있어 몸체 판정 아래 끝이 바닥보다 3 높았음. `JumpSlamPattern.Land` 에서 판정 박스를 `Ground Y` 까지 늘림 (보스 위치는 그대로). Driver Gizmo(노랑)로 마지막 착지 박스 표시. → 그림자 위에 서 있으면 8 다시 확인.
- 충격파 맞는 법: 그림자가 **빨갛게 고정되면** 옆으로 3~4 Unit 벗어나 **바닥에 선 채로** 기다림 (몸 옆에서 출발해 바깥으로 이동). 그림자를 안 벗어나면 착지 판정(8)만 받고 충격파는 바깥으로 지나감.
- 눈으로 볼 것(패널이 판정 못 함): 예고 색·깜빡임, 그림자 색 변화, C1 Brake 정지 위치, C4 곡사 자세가 남는지.

---

## ★ 남은 에디터 작업 체크리스트 (현민) — 축소 계획 코드 작업 완료 후
> 순서대로 하면 됨. 테스트 씬(`UnMachine/Test Scene/Boss Arena`)은 1~3번 대부분이 자동이고, **실제 보스 씬**은 아래를 손으로.

### T36·T67·T54(방 값) — 🛠 메뉴 하나로 자동 (2026-11-27 갱신)
- [ ] `Scenes_Main/Chapter_1_Boss` 열기 → Hierarchy 에서 보스 선택 → 메뉴 **`UnMachine/Boss Setup/열린 씬 보스에 v2 연결`** → Console 보고 확인 → **Ctrl+S**
  - 한 번에 하는 일: Driver·TelegraphView·ComboSignalView·GroggyDriver 추가 + Config 연결 + `Use Flow V2` On (T36) / **그로기 바 UI 생성** (T67, `Boss HP`+`Bored` 복제, 이미 있으면 건너뜀) / **씬 전용 `JumpSlamConfig_Chapter_1_Boss.asset` 생성 + 방 값 자동 측정** (T54)
  - 방 측정: 보스 몸 가운데에서 아래·위로, 바닥 + 0.5 높이에서 좌우로 광선 (보스 자신·트리거·player/enemy/enemyBullet/UI 무시). 씬 파일 기준 예상값 **x -10.87 ~ 27.86, 바닥 -3.95, 천장 10** → 보고 값이 다르면 알려줄 것
  - 측정 실패 시 공용 `JumpSlamConfig` 를 연결하고 `!` 로 보고 → 위 예상값을 수동 입력
  - 공용 `JumpSlamConfig.asset`(테스트 씬용)은 수정하지 않음. 테스트 씬 빌더·Boss Setup 은 이제 **기본 경로 에셋을 우선** 사용 (복사본이 있어도 헷갈리지 않음)
  - Driver `Jump Slam` 칸이 비었거나 공용 에셋이면 씬 전용으로 바꾸고, 직접 다른 에셋을 넣어 뒀으면 그대로 둠
  - Ctrl+Z 한 번이면 씬 변경 전부 되돌림 (만든 에셋 `JumpSlamConfig_Chapter_1_Boss`·`Boss Groggy.mat` 은 남음)
- [ ] `UnMachine/Boss Setup/연결 상태 검사` → ✓/✗ + Jump Slam 방 값 확인 → Console 보고를 채팅에 붙여 주면 판단
- [ ] 그로기 바 위치·높이(`Groggy Bar`)·색(`Boss Groggy.mat` `_ColorFill`) 조정 (선택). 다시 만들려면 `Groggy Bar` 지우고 `그로기 바 UI 만들기`
- [ ] (선택) 보스 Animator 에 Int 파라미터 `State` 추가 → `Parameter 'State' does not exist` 경고 사라짐
- 참고: 레거시 돌진 벽 충돌은 **태그 `Wall`** 로 판정 (`BossAttackPatterns.cs:1031·1099`). `WallObject/left·right` = `Wall` ✓ → 돌진 벽 충돌(그로기 +25)은 투명벽 x -10.87 / 27.86 에서 남

### T54 ✂️ P1 점프 내려찍기 — 남은 수동 (선택)
- [ ] (선택) 보스 Animator 에 Trigger `JumpSlamLaunch`(도약 jumping 3~5)·`JumpSlamLand`(착지 lending) + 상태·전이 → 없으면 애니 없이 이동만
- [ ] (선택) 그림자 프리팹: SpriteRenderer + `BossShadowMarker`, **피벗 아래 끝** → Config `Shadow Prefab`
- [ ] (선택) 충격파 프리팹: SpriteRenderer + `BossShockwave`, 피벗 가운데, 오른쪽을 보는 그림 → Config `Shockwave Prefab` (크기는 프리팹 그대로, 판정은 Config 폭·높이)
- [ ] `Player Layer` 가 플레이어 레이어인지 확인 (비우면 "player")

### T59 콤보 신호
- [ ] 보스 자식에 증기 ParticleSystem (Play On Awake 끔) → `ComboSignalView` `Steam`
- [ ] 경고음 클립 → `Warning Clip` (소리가 BGM 에 묻히면 별도 AudioSource 를 만들어 `Audio Source` 에)

### T24 ✂️ 최종 플레이 (실제 보스 씬)
- [ ] 1P: P1~P5 가 섞여 나오고, 예고 색이 패턴마다 맞음 (P1 하늘·P2/P3 빨강 깜빡·P4/P5 노랑)
- [ ] 그로기: 때리거나 돌진 벽 충돌로 바가 차고 → 100 에서 Groggy 4초 (피해 ×1.5) → 0
- [ ] HP 50% → 전환(무적·탄 회수·붉은 틴트) → 2P: 콤보마다 증기·경고음 → 색, P6 드론
- [ ] 사망 → 씬에 충격파·포탄·파편·에너지탄·드론·경고 마커 0개, Console 에러 0
- [ ] 문제가 있으면 Console 로그와 함께 알려주면 수정 (또는 "로그 체크")

---

## T23 회수 누락 보강 (파편·에너지탄) — 🎮 현민 확인 대기
- 근거: boss.md 8장 전환 1 "진행 중 패턴·발사체 정리", BACKLOG T23 원안 / 기준 커밋 `70953f2` (착수 시 기록, T55~T34 미커밋 상태)

### 원인
- 곡사 파편: `HowitzerCannonball` 이 풀 대신 매번 `Instantiate`, 아무도 추적 안 함 → 전환·사망 때 안 사라짐. AirBurst 사거리 코루틴은 포탄 위에서 돌아 포탄이 풀로 돌아가는 순간 멈춤 (파편이 수명 5초까지 날아감).
- 드론 에너지탄: `ConductorDrone` 이 매번 `Instantiate`, 추적 없음 → 전환·사망 후에도 남음.

### 변경 파일
| 파일 | 내용 |
|---|---|
| `HowitzerCannonball.cs` | 파편을 `SpawnPellet` → 보스 파편 풀에서 꺼냄 (보스 없으면 예전처럼 Instantiate). AirBurst 사거리 = 파편 `SetLifetime` |
| `BossProjectile.cs` | `SetLifetime(초)` 추가 |
| `BossController.cs` | 파편 Get 에 대체 프리팹 인자(보스 프리팹 없을 때 포탄 것), 활성 파편 목록 추적·반환 시 제거. `SpawnEnergyBullet` (꺼진 것 재사용·추적). `ClearAllActiveProjectiles` 에서 파편 반환 + 에너지탄 끄기 |
| `ConductorDrone.cs` | 에너지탄 생성을 `SpawnEnergyBullet` 로 |

- 사망(`DeadState`)·v2 전환(`EnterFlowPhaseTransition`)·레거시 전환 모두 `ClearAllActiveProjectiles` 를 거치므로 한 곳 수정으로 모두 적용.
- 리스크: 보스(`BossController`)와 `BossAttackPatterns` 의 파편 프리팹이 서로 다르면 이제 **보스 쪽 프리팹**이 쓰임 (지금까지는 BossAttackPatterns 쪽). 같은 프리팹인지 확인.

### 확인할 것
1. 곡사(P4)에서 AirBurst·BounceBlast 파편이 날아가는 중에 F1 → 파편 전부 즉시 사라짐, 에러 없음. AirBurst 파편이 사거리만큼만 날고 사라짐.
2. 2P 드론 에너지탄 비행 중 보스 사망(HP 0) → 에너지탄 사라짐. 에너지탄이 계속 정상 발사(재사용)되고 Hierarchy 에 꺼진 에너지탄이 끝없이 늘지 않음.
3. 곡사 여러 번 후 Hierarchy 의 파편 개수가 계속 늘지 않음 (풀 재사용).

### 커밋 제안
- `[fix] T23 회수 누락: 곡사 파편 풀 사용·추적, 드론 에너지탄 추적 → 전환·사망 시 회수` —
  `HowitzerCannonball.cs`, `BossProjectile.cs`, `BossController.cs`, `ConductorDrone.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`.
  BossController 는 T57 과 같은 파일 → 함께 또는 뒤에.

---

## T34 ✂️ 2P 붉은 틴트 유지 — 🎮 현민 확인 대기
- 근거: boss.md 8장 전환 3·9장 "눈은 예고 전용" / 기준 커밋 `70953f2` (착수 시 기록, T55~T58 미커밋 상태)

### 변경 파일
| 파일 | 내용 |
|---|---|
| `Gimmick/BossTelegraphView.cs` | 페이즈 틴트 추가 (새 파일 대신 — 스프라이트 색을 바꾸는 곳을 하나로 유지). PhaseTransition 진입 시 On, `BossController.PhaseChanged` 로 2P 이상 On / 1P Off. 예고 중엔 예고 색만, 그 외엔 붉은 틴트(1, 0.55, 0.55) 〔임시값〕 |

- BACKLOG 원안 파일(`BossPhaseTransitionView.cs`)은 만들지 않음: 두 컴포넌트가 같은 스프라이트 색을 덮어쓰게 되기 때문.
- 역재생·증기·흔들림은 축소안대로 없음, 기존 `SpawnPhaseTransitionEffect` 화면 이펙트는 그대로.
- 2P 예고 깜빡임의 "꺼진" 순간은 붉은색 (원래 색 아님).

### 확인할 것
1. 1P: 평소 원래 색, 예고 때만 예고 색 (예전과 같음).
2. F1 → 전환 시작 순간 붉어지고 Console `2P 붉은 틴트 On`, 전환이 끝난 뒤 2P 내내 유지.
3. 2P 예고: 예고 색(빨강·노랑·하늘)이 붉은색과 섞이지 않고 보이고, 예고가 끝나면 다시 붉은 틴트. 사망까지 유지.

### 커밋 제안
- `[feat] T34 ✂️ 2P 붉은 틴트 유지 (BossTelegraphView 페이즈 틴트)` —
  `Gimmick/BossTelegraphView.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`. TelegraphView 는 T58 과 같은 파일 → 함께 또는 뒤에.

---

## T58 콤보 시작 신호 (증기 + 경고음) — 🎮 현민 확인 대기
- 근거: boss.md 9장 표 "증기 분출 + 경고음 = 2페이즈 콤보 시작 (첫 패턴의 눈 색 예고보다 먼저)" / 기준 커밋 `70953f2` (착수 시 기록, T55~T57 미커밋 상태)

### 변경 파일
| 파일 | 내용 |
|---|---|
| `Gimmick/ComboSignalView.cs` (새) | 콤보 Telegraph 진입 순간 증기 파티클 Play + 경고음 PlayOneShot 1회. 단독 패턴은 무시. 비어 있으면 로그만 |
| `Gimmick/BossFlowConfig.cs` | `콤보 신호 선행 시간` 0.3초 〔임시값〕 |
| `Gimmick/BossFlowDriver.cs` | 콤보 예고 = 콤보 예고 값 + 0.3초. `IsCurrentCombo`·`CurrentSignalLead` 공개 |
| `Gimmick/BossTelegraphView.cs` | 콤보면 예고 앞 0.3초는 색 없음 → 그 뒤 첫 패턴 색 (깜빡임도 남은 구간 기준) |
| `Editor/BossTestSceneBuilder.cs` | `ComboSignalView` 자동 추가·Driver 연결 |

- 콤보 예고가 0.3초 길어짐 (색 구간은 그대로). 기존 씬 값 수정 불필요 (코드에서 더함).
- 경고음은 보스 오브젝트의 AudioSource(BGM 과 같은 소스)에서 PlayOneShot — 소리가 묻히면 T59 에서 별도 AudioSource 지정.

### 에디터 작업 (현민) — T59 와 묶어서
1. 보스 자식에 증기 파티클(Play On Awake 끔) 배치 → `ComboSignalView` 의 `Steam` 에 지정, `Warning Clip` 에 경고음 지정. 기존 씬이면 보스에 `ComboSignalView` 추가하고 `Driver` 지정 (테스트 씬은 재생성 시 자동).

### 확인할 것
1. `Force Unit` = C1~C4: 예고 시작 순간 Console `[ComboSignal] C… 시작 신호` + 증기·경고음 → 0.3초 동안 보스 원래 색 → 그다음 눈 색(C1 빨강 깜빡, C2·C3 하늘색, C4 노랑).
2. `Force Unit` = P1~P6: 신호 로그·증기·소리 없음, 예고 시작부터 바로 색 (예전과 같음).
3. 2P 자연 선택에서 콤보마다 신호 1회씩 (중복 재생 없음).

### 커밋 제안
- `[feat] T58 콤보 시작 신호: 증기·경고음을 눈 색 예고보다 먼저 (ComboSignalView)` —
  `Gimmick/ComboSignalView.cs`(+ `.meta`), `Gimmick/BossFlowConfig.cs`, `Gimmick/BossFlowDriver.cs`, `Gimmick/BossTelegraphView.cs`,
  `Editor/BossTestSceneBuilder.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`. Driver 는 T55~T57 과 같은 파일 → 함께 또는 뒤에.

---

## T57 C1·C4 (돌진 계열 콤보) — 🎮 현민 확인 대기
- 근거: boss.md 8장 C1·C4·C1 예외 / 기준 커밋 `70953f2` (T55·T56 미커밋 상태에서 이어서 착수)

### 변경 파일
| 파일 | 내용 |
|---|---|
| `BossAttackPatterns.cs` (레거시) | `ExecutePattern(..., chargeBrakeAfterPass, howitzerDetachFall)` 옵션 2개 (기본 false → 기존 BT·단독 패턴 동작 그대로). `Charge()`: 지나친 시점 기록, Brake 옵션이면 `chargeBrakeDelay`(0.3, 인스펙터) 뒤 정지·스턴 없음, 결과 `LastChargeHitPlayer`·`LastChargeHitWallBeforePass`. `Howitzer()`: 경고·낙하를 `HowitzerFallSequence` 로 분리 — 분리 옵션이면 발사 직후 자세 종료 트리거 → 낙하는 BossController 에서 계속, 패턴은 바로 끝 |
| `BossController.cs` | `StartDetachedHowitzerFall(IEnumerator)`, `ClearAllActiveProjectiles` 첫 줄에서 멈춤 (전환·사망) |
| `Gimmick/IComboStepOutcomeSource.cs` (새) | 단계 결과 보고 인터페이스 |
| `Gimmick/LegacyPatternBridge.cs` | 옵션 전달 + `WithComboOptions`, 돌진 결과 → `HitPlayer`(우선)/`HitWall`/`Completed` |
| `Gimmick/Pattern/ComboPattern.cs` | 단계 목록을 직접 받음, 단계 결과로 C1 분기. 명중·벽 → P2 틈(0.6)으로 끝 |
| `Gimmick/BossFlowDriver.cs` | C1 첫 단계 = 돌진+Brake, C4 첫 단계 = 곡사 발사만 |

- C1 "벽 → Stunned": 축소안은 v2 Stunned 를 쓰지 않으므로 **레거시 돌진 자체 스턴(1초) + P2 틈 0.6** 으로 끝 (단독 P2 벽 충돌과 같음).
- 리스크: C4 에서 곡사 낙하가 돌진과 동시에 진행 → 그로기 등으로 돌진이 끊겨도 낙하는 계속(의도). 곡사 자세 종료 트리거 직후 돌진이 Animator 트리거를 리셋하므로, 곡사 자세가 남으면 알려줄 것. Brake 전용 애니는 없음(그냥 정지).

### 확인할 것
1. `Force Unit` = C1: 돌진이 플레이어를 지나쳐 0.3초 뒤 멈추고(벽까지 안 감, 스턴 없음) 바로 짓밟기 → 틈 0.9. 돌진에 맞으면 짓밟기 없이 `끝 (ChargeHitPlayer)` → 틈 0.6. 벽에 바짝 붙어서(약 2 Unit 이내) 점프로 피하면 보스가 플레이어 x 를 지나기 전에 벽 → 스턴 후 `끝 (WallStun)`.
2. `Force Unit` = C4: 포탄 3발 발사 직후 경고 마커가 뜨는 동안 이미 돌진, 포탄은 계속 낙하·폭발. 경고 마커가 남지 않음.
3. C4 낙하 중 F1(전환) → 포탄·마커 회수, 에러 없음. 단독 P2·P4 는 예전과 같음.

### 커밋 제안
- `[feat] T57 C1 돌진 Brake·예외 + C4 발사 직후 돌진 (레거시 Charge·Howitzer 옵션)` —
  `BossAttackPatterns.cs`, `BossController.cs`, `Gimmick/IComboStepOutcomeSource.cs`(+ `.meta`), `Gimmick/LegacyPatternBridge.cs`,
  `Gimmick/Pattern/ComboPattern.cs`, `Gimmick/BossFlowDriver.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md`.
  T55·T56 과 같은 파일(ComboPattern·Driver)이라 그 커밋과 함께 또는 뒤에.

---

## T55 콤보 계획·실행기 + T56 콤보 실행 — 🎮 현민 확인 대기
- 근거: boss.md 8장 콤보 표·C1 예외, 17장 #9·#10 / 기준 커밋 `70953f2` (T55 착수 시 기록)

### 변경 파일
| 파일 | 내용 |
|---|---|
| `Core/ComboPlan.cs`, `ComboRunner.cs`, `ComboStepOutcome.cs`, `ComboEndReason.cs` (새) | 구성 C1 P2→P3 / C2 P1→P5 / C3 P1×3 / C4 P4→P2. 단계 진행, C1 예외(첫 돌진 명중 → 종료·P2 틈 / 벽 → Stunned 요청) |
| `Gimmick/Pattern/ComboPattern.cs` (새) | 콤보 = 패턴 하나. 예고 1회 → 단계 패턴을 틈 없이 연속 실행 → 마지막에만 콤보 틈 |
| `Gimmick/BossFlowDriver.cs` | C1~C4 를 ComboPattern 으로 등록 (단계 누락 시 그 콤보만 제외 + 경고). "콤보 미구현" 경고 삭제. 콤보 틈 기본값: C1 0.9 · C2 0.6 · C3 1.8 · C4 0.6 |

- 상태 머신은 그대로 (콤보 동안 Attacking 이 길어짐). 단계 사이 Telegraph·Punishable·Resting 없음.
- (C1 Brake·예외, C4 발사 직후 돌진은 위 T57 에서 처리)
- 리스크: 기존 씬 Driver 의 콤보 틈 값은 예전 값(C2 1.2, C4 0)이 남아 있음 → 씬 재생성 또는 인스펙터에서 위 값으로.

### 에디터 작업 (현민)
1. 테스트 씬 다시 생성 (또는 Driver `Unit Patterns` 의 C1~C4 반격 틈을 0.9 / 0.6 / 1.8 / 0.6 으로).

### 확인할 것
1. `Force Unit` = C3: 예고 1회 → 점프 3번이 사이 틈 없이 이어지고, 마지막 착지 후에만 Punishable 1.8초. Console `[Combo C3] 단계 1/3 … 2/3 … 3/3 … 끝 (Completed)`.
2. `Force Unit` = C2: 착지하자마자 기관총 3연발(틈 없음) → Punishable 0.6. C1 = 돌진 → 바로 짓밟기, C4 = 곡사 → 돌진.
3. F1 → 2P 자연 선택에서 콤보가 섞여 나오고, 콤보 도중 F1·사망·그로기 시 다음 단계로 안 넘어감 (로그 끊김).

### 질문
- C1 예외 2가지·C3 긴 틈 1.8초는 〔임시값〕 그대로.

### 커밋 제안
- `[feat] T55·T56 콤보: ComboPlan·ComboRunner + ComboPattern 연속 실행 (C1~C4)` —
  `Core/ComboPlan.cs`, `Core/ComboRunner.cs`, `Core/ComboStepOutcome.cs`, `Core/ComboEndReason.cs`,
  `Gimmick/Pattern/ComboPattern.cs`, `Gimmick/BossFlowDriver.cs`, `8_MD/HANDOFF.md`, `8_MD/BACKLOG.md` (+ 새 `.cs` 의 `.meta`)

---

## T46 ✂️ P1 점프 내려찍기 (T45 통합) — 🎮 현민 확인 대기
- 근거: boss.md 6장 P1·4장·17장 #11, BACKLOG 축소 계획 6번 / 기준 커밋 `35b2fb2` (착수 시 기록)

### 변경 파일
| 파일 | 내용 |
|---|---|
| `Core/JumpSlamPhase.cs`, `Core/JumpSlamModel.cs` (새) | 도약 0.3 → 추적 1.2(그림자 x = 플레이어 x, 방 클램프) → 고정 0.4 → 낙하 0.2 → 착지. 남은 시간 이월 |
| `Core/ShockwaveModel.cs` (새) | 한 방향 이동, 앞 끝이 벽에 닿으면 소멸 |
| `Gimmick/Pattern/JumpSlamConfig.cs` (새) | 메뉴 `UnMachine/Config/Jump Slam (P1)`. 예고 0.5·틈 1.2·단계 시간·방 x(-20~20)·바닥 y 0·천장 30 +5·피해 8/4·속도 12·높이 1·폭 1·프리팹·Animator 트리거 이름 |
| `Gimmick/Pattern/JumpSlamPattern.cs` (새) | `IBossPattern`. 화면 밖(추적·고정) = 몸체 콜라이더 Off + `SetUntargetable`, 낙하 시작에 On. 착지: 몸체 bounds 범위 피해 8 + 좌우 충격파. 취소 시 바닥 복귀 |
| `Gimmick/Pattern/BossShockwave.cs`, `BossShadowMarker.cs`, `BossHitBox.cs` (새) | 충격파(ObjectPool, 1회 피해, Gizmo) / 그림자(추적 검정 → 고정 빨강) / 플레이어 박스 판정 |
| `Gimmick/BossFlowDriver.cs` | `_jumpSlam` 지정 시 P1 = JumpSlamPattern (목록 P1 무시). 전환·사망 때 충격파 회수. 인스펙터 `Debug Jump Slam Phase` |
| `BossController.cs` | `SetUntargetable(bool)` + TakeDamage 거부 1줄 (`IsInvulnerable`·자물쇠 변화 없음) |
| `Editor/BossTestSceneBuilder.cs` | `JumpSlamConfig` 자동 생성·Driver 연결 |

- 프리팹이 없으면 **임시 사각형**(그림자 검정 띠, 충격파 주황 1×1)으로 동작 → T54 전에도 테스트 가능.
- Animator 트리거(`JumpSlamLaunch`·`JumpSlamLand`)는 컨트롤러에 없으면 건너뜀 (로그 1줄). 웅크림 = Telegraph 0.5초(T39 하늘색 틴트), 별도 애니 없음.
- C2·C3 는 아직 임시 레거시(Stomp) — T56 에서 교체.

### 에디터 작업 (현민)
1. 테스트 씬 다시 생성(`UnMachine/Test Scene/Boss Arena`) → `JumpSlamConfig.asset` 자동 생성·연결. 기존 씬이면 Driver `Jump Slam` 칸에 `Create > UnMachine > Config > Jump Slam (P1)` 에셋 지정.
2. 실제 보스 룸에서 쓰면 Config 의 방 x·바닥 y·천장 y 를 그 룸에 맞춘다.

### 확인할 것
1. Driver `Force Unit` = P1: 하늘색 예고 → 보스가 위로 사라짐 → 바닥 그림자가 플레이어를 1.2초 따라오다 빨갛게 멈춤(0.4초) → 그 자리 착지. 벽 쪽으로 가도 그림자가 방 밖으로 안 나감.
2. 그림자 밖이면 착지 피해 0, 위면 8. 좌우 주황 충격파: 서 있으면 4, 점프로 넘으면 0. 벽에서 사라짐.
3. 화면 밖 동안 공격해도 피해·그로기 0, 체력바 자물쇠 안 뜸. 착지 후 Punishable 1.2초(라벨) 동안 ×1.2. F1(전환) 을 공중에서 누르면 보스가 바닥으로 내려오고 충격파 사라짐.

### 질문
- 도약 0.3초·낙하 0.2초·충격파 폭 1 은 〔임시값〕(기획서 없음). 웅크림 애니를 Telegraph 에 붙일지는 T54 때 결정.

### 커밋 제안
- `[feat] T46 P1 점프 내려찍기: JumpSlamModel·Pattern·충격파·그림자 + 화면 밖 피해 거부` —
  `Core/JumpSlamPhase.cs`, `Core/JumpSlamModel.cs`, `Core/ShockwaveModel.cs`, `Gimmick/Pattern/` 폴더 전체(5개 .cs),
  `Gimmick/BossFlowDriver.cs`, `BossController.cs`, `Editor/BossTestSceneBuilder.cs`, `8_MD/HANDOFF.md`, `BACKLOG.md`
  (+ 각 `.meta`, `Pattern` 폴더 `.meta`, 새로 생기는 `JumpSlamConfig.asset`). 아래 T38~T63 묶음과 같은 파일(Driver·Controller·Builder)을 건드리므로 그 묶음 먼저 또는 함께 커밋.

---

## 기본 정보 (이전 묶음)
- 작업: T38 ✂️ 선택기 연결 + T39 ✂️ 색 예고 + T60·T61·T63 ✂️ 그로기 (전부 미커밋, 한 묶음)
- 근거: boss.md 11장·9장·7장·15장, BACKLOG "★ 1주 축소 계획" 1~5번
- 기준 커밋: `35b2fb2` (T38 착수 시 기록, 이후 작업도 같은 기준)
- 상태: 🎮 현민 확인 대기 (T29~T33·T37 도 이 씬에서 함께 확인)

## 변경 파일
| 파일 | 내용 |
|---|---|
| `Assets/LHM/0_Script/Boss/New/Gimmick/PatternRegistry.cs` (새) | 단위 → `IBossPattern` 등록·조회 |
| `Assets/LHM/0_Script/Boss/New/Gimmick/BossFlowDriver.cs` | 고정 순환(`_legacyCycle`) 삭제 → 선택기. `_patternTable`(필수)·단위→레거시 목록 `_unitPatterns`·드론 상한 1·고정 시드·강제 선택 단위·디버그(구간·체류·후보·최근 2개, 머리 위 라벨 4번째 줄). 콤보 = 첫 패턴만 + 경고 로그. 선택 실패 시 P5 로 대체 |
| `Assets/LHM/0_Script/Boss/New/Gimmick/LegacyPatternBridge.cs` | 레거시 자체 반복 방지 끔 (`useRepeatGuard: false`) |
| `Assets/LHM/0_Script/Boss/New/BossAttackPatterns.cs` | `ExecutePattern(..., bool useRepeatGuard = true)` 매개변수 1개 (기존 BT 호출은 그대로) |
| `Assets/LHM/0_Script/Boss/New/Editor/BossTestSceneBuilder.cs` | Driver 에 `PatternTableConfig` 연결 (없으면 `Assets/LHM/3_ScriptableObject/PatternTableConfig.asset` 새로 생성), `BossTelegraphView` 추가·연결 |
| (T39) `Core/TelegraphSignal.cs`, `Core/TelegraphColor.cs` (새) | 단위 → 색(빨강 깜빡 2회 / 노랑 / 하양) + `IsLit(경과, 길이)`. 콤보 = 첫 패턴 색 (C1 빨강, C2·C3 하양, C4 노랑) |
| (T39) `Gimmick/BossTelegraphView.cs` (새) | Telegraph 동안 보스 SpriteRenderer 전체 곱셈 틴트, 끝나면 원래 색. World 채널 따름 |
| (T39) `Gimmick/BossFlowDriver.cs` | `FlowStateChanged` 이벤트, `CurrentUnit`, `StateRemaining` 공개 |

| (T60) `Core/GroggyGauge.cs`, `Gimmick/GroggyConfig.cs` (새) | 최대 100, 마지막 증가 3초 뒤 초당 5 감소, 가득 차면 유지. Config: 벽 +25, **피해 1당 +0.5 〔임시값〕** (메뉴 `UnMachine/Config/Groggy`) |
| (T61) `Gimmick/BossGroggyDriver.cs` (새) | 피해·벽 충돌 → 게이지, 가득 → `EnterGroggy`(4초 ×1.5), Groggy 끝나면 0. Groggy·전환·사망 중엔 안 오름. 에디터 F5 = +25, 인스펙터 값·마지막 출처 |
| (T61) `BossController.cs` | `Damaged(float 배율 전 피해)` 이벤트 +3줄 |
| (T61) `BossAttackPatterns.cs` | `ChargeHitWall` 이벤트 (레거시 돌진 벽 충돌 지점 1줄) |
| (T61) `Gimmick/BossFlowDriver.cs` | `State`·`IsRunning`·`EnterGroggy()` 공개 |
| (T63) `Gimmick/BossGroggyBar.cs` (새) | Filled 이미지 fillAmount = 게이지, 전투 시작 때 표시·사망 때 숨김 |

- (T61) 벽 충돌 시 v2 Stunned(×1.2)는 들어가지 않음 — 레거시 돌진 자체 스턴을 그대로 씀 (축소안). 벽 충돌로 게이지가 가득 차면 Groggy 가 레거시 스턴을 끊고 들어감.
- (T39) "하양"은 곱셈 틴트로 안 보여서 **옅은 하늘색(0.6, 0.85, 1)** 기본값. View 인스펙터에서 3색 조정 가능.
- (T39) 보스 자식의 이펙트 스프라이트도 함께 물듦 (Awake 시점에 있던 것만). 거슬리면 View `Renderers` 에 본체만 지정.

- 리스크: **기존 씬의 Driver 는 `_patternTable` 이 비어 있어 비활성 → 보스가 기존 흐름(BT)으로 동작**하고 Console 에 Error 1줄. 아래 에디터 작업 1번으로 해결.
- 기존 씬 Driver 의 레거시 순환 값(`_legacyCycle`)은 사라지고 새 목록 기본값이 들어간다.

## 에디터 작업 (현민)
1. 컴파일 확인 → `UnMachine/Test Scene/Boss Arena` 로 Test_Boss 씬 **다시 생성** (PatternTableConfig 자동 연결).
   - 씬을 다시 만들기 싫으면: 보스의 `BossFlowDriver` → `Pattern Table` 칸에 `PatternTableConfig` 에셋 지정 (없으면 `Create > UnMachine > Config > Pattern Table`).

2. (T63) 그로기 바 UI: 보스 체력바 Canvas 아래에 빈 오브젝트 `GroggyBar`(+ `BossGroggyBar`) → 자식 `Root`(배경 Image, 얇게) → 그 자식 `Fill`(Image, Type = Filled / Horizontal / Origin Left). `BossGroggyBar` 에 Groggy(보스의 `BossGroggyDriver`)·Boss·Root·Fill 지정. **Root 는 GroggyBar 자신이 아닌 자식**으로.
   - 테스트 씬 툴은 `BossGroggyDriver`·`GroggyConfig` 까지만 자동 연결 (UI 는 수동).

## 확인할 것
1. 가까이 서 있으면 라벨 `Near` + Stomp(P3) 위주, 3초 넘게 서 있으면 후보 줄에 `P1:6 [체류×]`. 같은 단위 3연속 없음.
2. F1 → 2P: 후보에 C1~C4·P6 등장, 콤보 선택 시 경고 로그 `콤보 C… 미구현`. 드론이 살아 있으면 `[대체 P6]` (P6 → P5).
3. Driver `Force Unit` 켜고 단위 지정 → 그 패턴만 반복. `Use Fixed Seed` 켜고 같은 위치에서 재시작 → 같은 순서.
4. (T39) 라벨이 Telegraph 일 때만 색: P2·P3 빨강 2번 깜빡, P4·P5·P6 노랑, P1(임시 Stomp) 하늘색. Attacking 되면 원래 색. Force Unit 으로 단위별 확인.
5. (T61) 보스를 때리면 `BossGroggyDriver` 값 상승(피해 × 0.5), 3초 가만히 → 초당 5 감소. F5 4번 → 100 → 라벨 Groggy 4초·피해 로그 ×1.5 → 값 0. P2 벽 충돌 → +25(마지막 출처 "벽 충돌"). Groggy 중 때려도 값 안 오름. (T63) 바가 값대로 움직임.

## 질문
- (T37 이어짐) 반복 방지로 후보가 없으면 반복 허용 / P6→P5 대체 시 확률 합산 / 페이즈 전환 때 기록 유지 — 기본값대로 진행 중.

## 커밋 제안
- `[feat] T38 선택기 연결: PatternRegistry + 레거시 영구 매핑, 레거시 반복 방지 끔` —
  `Assets/LHM/0_Script/Boss/New/Gimmick/PatternRegistry.cs`(+ `.meta`), `Gimmick/BossFlowDriver.cs`,
  `Gimmick/LegacyPatternBridge.cs`, `BossAttackPatterns.cs`, `Editor/BossTestSceneBuilder.cs`,
  `Assets/LHM/8_MD/HANDOFF.md`, `BACKLOG.md` (+ 새로 생긴 `PatternTableConfig.asset`·`Test_Boss.unity` 와 `.meta`)
- `[feat] T39 예고 색: TelegraphSignal + BossTelegraphView (스프라이트 틴트)` —
  `Core/TelegraphSignal.cs`, `Core/TelegraphColor.cs`, `Gimmick/BossTelegraphView.cs` (+ 각 `.meta`),
  `Gimmick/BossFlowDriver.cs`, `Editor/BossTestSceneBuilder.cs` (T38 과 한 커밋으로 묶어도 됨)
- `[feat] T60·T61·T63 그로기 게이지 (피해 비례·벽 충돌) + Groggy 진입 + 게이지 바` —
  `Core/GroggyGauge.cs`, `Gimmick/GroggyConfig.cs`, `Gimmick/BossGroggyDriver.cs`, `Gimmick/BossGroggyBar.cs` (+ 각 `.meta`),
  `BossController.cs`, `BossAttackPatterns.cs`, `Gimmick/BossFlowDriver.cs`, `Editor/BossTestSceneBuilder.cs`
  (+ 새로 생기는 `GroggyConfig.asset`·`.meta`)
- 문서 변경(AI_RULES·CLAUDE·BACKLOG 축소 계획)이 아직 미커밋이면 같이 또는 먼저 커밋.

## 질문 (그로기)
- 피해 1당 +0.5 면 게이지 100 = 피해 200 (HP 500 의 40%). 너무 빠르거나 느리면 `GroggyConfig` 에서 조정.

## 다음 할 일
- 축소 계획 코드 작업 끝. 남은 것은 현민 에디터 묶음: T36 ✂️ → T67 ✂️ → T54 ✂️ → T59 → T24 ✂️ (최종 플레이). 그 사이 🎮 씬 확인 결과를 알려주면 수정.
