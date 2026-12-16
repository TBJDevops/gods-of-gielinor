using System;

namespace Pantheon.Sim.Core
{
    /// <summary>
    /// PCG32 random number generator (pcg32_random_r, XSH-RR). Deterministic on every platform.
    /// The only source of randomness allowed in the sim: always pass it in, never create one from the clock.
    /// </summary>
    public sealed class Pcg32
    {
        private const ulong Multiplier = 6364136223846793005UL;
        private ulong _state;
        private readonly ulong _inc;

        public Pcg32(ulong seed, ulong stream = 54)
        {
            _inc = (stream << 1) | 1UL;
            _state = 0;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * Multiplier + _inc);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>Uniform integer in [0, maxExclusive). Unbiased (rejection sampling).</summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
            uint bound = (uint)maxExclusive;
            uint threshold = unchecked((uint)-(int)bound) % bound;
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % bound);
            }
        }

        /// <summary>True with probability pm/1000.</summary>
        public bool ChancePm(int pm)
        {
            if (pm <= 0) return false;
            if (pm >= 1000) return true;
            return NextInt(1000) < pm;
        }
    }
}
