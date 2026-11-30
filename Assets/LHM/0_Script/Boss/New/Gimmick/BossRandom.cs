using System;
using UnMachine.Core;

namespace UnMachine.Boss
{
    /// <summary>
    /// 보스 패턴 전용 난수. UnityEngine.Random 은 다른 오브젝트도 같이 써서 되감을 수 없으므로,
    /// 보스 패턴·드론·포탄은 이것을 쓴다. 빨강 칩 되감기 때 BossController/BossFlowDriver 가 상태를 저장·복원한다.
    /// </summary>
    /// <remarks>
    /// 드론·포탄처럼 따로 움직이는 개체는 생성될 때 <see cref="CreateChild"/> 로 개체별 난수를 받는다.
    /// 생성 순서는 패턴 흐름을 따르므로, 보스 난수를 되감으면 다시 생성된 개체도 같은 난수열을 받는다.
    /// (개체끼리 호출 순서가 섞여도 서로 영향이 없다)
    /// </remarks>
    public static class BossRandom
    {
        private static readonly RewindableRandom _pattern = new RewindableRandom(Environment.TickCount);

        /// <summary>패턴 선택(레거시)·발사 위치·탄종·착탄 위치 등 보스 패턴 안의 랜덤.</summary>
        public static RewindableRandom Pattern => _pattern;

        /// <summary>현재 상태 (빨강 칩 기록 시작).</summary>
        public static ulong CaptureState()
        {
            return _pattern.State;
        }

        /// <summary>저장한 상태로 되돌린다 (빨강 칩 재생 시작).</summary>
        public static void RestoreState(ulong state)
        {
            _pattern.State = state;
        }

        /// <summary>개체별 난수. 보스 난수열에서 시드를 하나 꺼내 만든다.</summary>
        public static RewindableRandom CreateChild()
        {
            return new RewindableRandom(_pattern.NextSeed());
        }
    }
}
