using System;

namespace Pantheon.Sim.Core
{
    /// <summary>
    /// A board cell in "odd-r" offset coordinates: odd rows are shifted half a hex to the right.
    /// Col 0..Board.Cols-1, Row 0..Board.Rows-1. Team 0 owns rows 0-3, team 1 owns rows 6-9; rows 4-5 start empty.
    /// </summary>
    public readonly struct Hex : IEquatable<Hex>
    {
        public readonly int Col;
        public readonly int Row;

        public Hex(int col, int row) { Col = col; Row = row; }

        // Neighbour offsets in a fixed order (determinism: never change this order casually).
        private static readonly int[,] EvenRowOffsets = { { 1, 0 }, { 0, -1 }, { -1, -1 }, { -1, 0 }, { -1, 1 }, { 0, 1 } };
        private static readonly int[,] OddRowOffsets = { { 1, 0 }, { 1, -1 }, { 0, -1 }, { -1, 0 }, { 0, 1 }, { 1, 1 } };

        /// <summary>Neighbour in direction 0..5 (may be off the board).</summary>
        public Hex Neighbor(int direction)
        {
            var offs = (Row & 1) == 0 ? EvenRowOffsets : OddRowOffsets;
            return new Hex(Col + offs[direction, 0], Row + offs[direction, 1]);
        }

        public static int Distance(Hex a, Hex b)
        {
            // Convert odd-r offset to cube coordinates.
            int aq = a.Col - (a.Row - (a.Row & 1)) / 2, ar = a.Row;
            int bq = b.Col - (b.Row - (b.Row & 1)) / 2, br = b.Row;
            int dq = aq - bq, dr = ar - br;
            return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(dq + dr)) / 2;
        }

        public bool Equals(Hex other) => Col == other.Col && Row == other.Row;
        public override bool Equals(object? obj) => obj is Hex h && Equals(h);
        public override int GetHashCode() => Col * 31 + Row;
        public static bool operator ==(Hex a, Hex b) => a.Equals(b);
        public static bool operator !=(Hex a, Hex b) => !a.Equals(b);
        public override string ToString() => $"({Col},{Row})";
    }
}
