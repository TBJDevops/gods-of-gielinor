namespace Pantheon.Sim.Core
{
    /// <summary>Integer per-mille math (1000 = 100%). Uses 64-bit intermediates so large values don't overflow.</summary>
    public static class Pm
    {
        public const int One = 1000;

        /// <summary>value × pm / 1000, rounded toward zero.</summary>
        public static int Of(int value, int pm) => (int)((long)value * pm / One);

        /// <summary>value × (1000 + bonusPm) / 1000.</summary>
        public static int Boost(int value, int bonusPm) => (int)((long)value * (One + bonusPm) / One);

        /// <summary>a × b / c with a 64-bit intermediate.</summary>
        public static int MulDiv(int a, int b, int c) => (int)((long)a * b / c);
    }
}
