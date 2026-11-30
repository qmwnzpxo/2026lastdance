using System;

namespace UnMachine.Core
{
    /// <summary>
    /// 상태를 저장·복원할 수 있는 IRandom (xorshift64*). 빨강 칩 되감기에서 보스 패턴의 랜덤을
    /// 기록 시작 시점으로 되돌려, 재생 때 같은 값이 다시 나오게 한다. 메인 스레드 전용.
    /// </summary>
    public sealed class RewindableRandom : IRandom
    {
        private ulong _state;

        /// <summary>시드로 생성한다. 같은 시드 = 같은 난수열.</summary>
        public RewindableRandom(int seed)
        {
            // SplitMix64 로 시드를 섞는다 (작은 시드끼리 비슷한 난수열이 나오지 않게)
            ulong z = (ulong)(uint)seed + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            _state = z != 0 ? z : 1UL;
        }

        /// <summary>내부 상태. 저장해 뒀다가 다시 넣으면 그 뒤 난수열이 똑같이 반복된다. 0 은 1 로 바뀐다.</summary>
        public ulong State
        {
            get => _state;
            set => _state = value != 0 ? value : 1UL;
        }

        public int Next(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive), $"max({maxExclusive})는 min({minInclusive})보다 커야 한다.");
            }

            ulong span = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)((NextULong() >> 1) % span));
        }

        public float Range(float minInclusive, float maxInclusive)
        {
            if (maxInclusive < minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxInclusive), $"max({maxInclusive})는 min({minInclusive}) 이상이어야 한다.");
            }

            return minInclusive + Value01 * (maxInclusive - minInclusive);
        }

        /// <summary>[0, 1) 범위의 실수.</summary>
        public float Value01 => (NextULong() >> 40) * (1f / (1 << 24));

        /// <summary>UnityEngine.Random.Range(int, int) 와 같은 규칙: max ≤ min 이면 min.</summary>
        public int RangeLikeUnity(int minInclusive, int maxExclusive)
        {
            return maxExclusive <= minInclusive ? minInclusive : Next(minInclusive, maxExclusive);
        }

        /// <summary>UnityEngine.Random.Range(float, float) 와 같은 규칙: min·max 순서가 뒤집혀도 된다.</summary>
        public float RangeLikeUnity(float a, float b)
        {
            return a <= b ? Range(a, b) : Range(b, a);
        }

        /// <summary>하위 난수 시드 (개체별 난수를 이 난수열에서 이어받을 때).</summary>
        public int NextSeed()
        {
            return (int)(NextULong() >> 32);
        }

        private ulong NextULong()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 2685821657736338717UL;
        }
    }
}
