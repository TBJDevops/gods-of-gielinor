using UnityEngine;
using SimBoard = Pantheon.Sim.Core.Board<object>;

namespace Pantheon.Client.Board
{
    /// <summary>
    /// Hex positions, matching the sim's odd-r offset coordinates (odd rows shift half a hex right).
    /// Board coordinates: 7 columns x 10 rows, team 0 owns rows 0-3 (near the camera), team 1 rows 6-9, with no-man's-land between.
    /// A player's own coordinates (row 0 = front) map onto the board like team 0: board row = 3 - row.
    /// Team 1's view is the same board turned 180°, which maps the hex grid onto itself exactly.
    /// </summary>
    public static class HexLayout
    {
        public const int Cols = SimBoard.Cols, Rows = SimBoard.Rows, RowsPerTeam = SimBoard.RowsPerTeam;
        /// <summary>Corner radius of a cell in the grid. What is drawn is <see cref="Tile"/>, smaller, which leaves gaps.</summary>
        public const float Size = 0.92f;
        public const float Tile = Size * 0.80f;
        public static readonly float StepX = Mathf.Sqrt(3f) * Size;
        public const float StepZ = 1.5f * Size;

        public static Vector3 BoardToWorld(int col, int row) =>
            new Vector3((col + 0.5f * (row & 1) - 3.25f) * StepX, 0, (row - (Rows - 1) / 2f) * StepZ);

        /// <summary>Where the bench stands, in front of the player's back row.</summary>
        public const float BenchZ = -(Rows - 1) / 2f * StepZ - 1.95f;

        public static Vector3 LocalToWorld(int col, int row) => BoardToWorld(col, RowsPerTeam - 1 - row);

        /// <summary>The player's own cell nearest to a world point, if the point is on their half.</summary>
        public static bool WorldToLocal(Vector3 p, out int col, out int row)
        {
            col = row = -1;
            float best = Size * Size;
            for (int r = 0; r < RowsPerTeam; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var d = LocalToWorld(c, r) - p;
                    d.y = 0;
                    if (d.sqrMagnitude < best) { best = d.sqrMagnitude; col = c; row = r; }
                }
            return col >= 0;
        }

        public static Vector3 BenchToWorld(int slot, int benchSize) =>
            new Vector3((slot - (benchSize - 1) / 2f) * BenchStep, 0, BenchZ);

        public const float BenchStep = 1.42f;

        /// <summary>The bench slot a carried unit would land in, or -1. Generous: everything from the back row down to the shop counts.</summary>
        public static int BenchSlot(Vector3 p, int benchSize)
        {
            float x = (p.x - BenchToWorld(0, benchSize).x) / BenchStep, z = p.z - BenchZ;
            return x < -1.2f || x > benchSize + 0.2f || z > 1.1f || z < -2.6f ? -1 : Mathf.Clamp(Mathf.RoundToInt(x), 0, benchSize - 1);
        }

        public static bool WorldToBench(Vector3 p, int benchSize)
        {
            var first = BenchToWorld(0, benchSize);
            var last = BenchToWorld(benchSize - 1, benchSize);
            return p.x > first.x - 0.8f && p.x < last.x + 0.8f && Mathf.Abs(p.z - first.z) < 0.9f;
        }
    }
}
