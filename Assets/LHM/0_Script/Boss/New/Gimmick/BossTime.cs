using System.Collections;
using UnityEngine;

namespace UnMachine.Boss
{
    /// <summary>
    /// 보스 공격(레거시 코루틴·탄·드론)이 따르는 시간. 일반 적과 같은 적 배율(CustomTimeManager.EnemyTimeScale)을 쓴다
    /// → 빨강·파랑 칩 슬로우와 히트스톱이 보스 공격에도 걸린다.
    /// </summary>
    /// <remarks>
    /// GameClock World 를 쓰지 않는 이유: GameClockDriver 가 없는 씬(시네마틱의 레거시 보스)에서는 dt 가 0 이라 멈춘다.
    /// </remarks>
    public static class BossTime
    {
        /// <summary>적 배율 (히트스톱 포함). CustomTimeManager 가 없으면 1.</summary>
        public static float Scale
        {
            get
            {
                // ★ [현민(LHM) 작업 · 외부 스크립트] Scripts/CustomTimeManager(공용) 적 배율 읽기 — 원본 수정 없음
                CustomTimeManager manager = CustomTimeManager.Instance;
                return manager != null ? manager.EnemyTimeScale : 1f;
            }
        }

        /// <summary>이번 프레임 dt × 적 배율.</summary>
        public static float DeltaTime => Time.deltaTime * Scale; // guard-allow: 레거시 패턴 시계 (일시정지 포함)

        /// <summary>WaitForSeconds 대체: 적 배율이 적용된 시간으로 기다린다. 0 이하면 한 프레임만.</summary>
        public static IEnumerator Wait(float seconds)
        {
            float elapsed = 0f;
            do
            {
                yield return null;
                elapsed += DeltaTime;
            }
            while (elapsed < seconds);
        }
    }
}
