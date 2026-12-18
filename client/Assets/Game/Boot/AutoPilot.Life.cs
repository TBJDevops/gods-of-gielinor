using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Pantheon.Client
{
    public sealed partial class AutoPilot
    {
        /// <summary>-autoplay-life: every board (or those of -autoplay-board) for a while, with where its birds, bats and butterflies go
        /// on the screen (life_BOARD.txt: seconds, flyer, x, y, in front) and a picture at the start and in the middle.</summary>
        private IEnumerator LifeLook()
        {
            var boards = Arg("-autoplay-board")?.Split(',') ?? _client.Data.Boards.Boards.Select(b => b.Id).ToArray();
            var ev = new List<string> { Spawn(0, 0, "varrock_guard", 1, 3, 3), Spawn(1, 1, "goblin", 1, 3, 4) };
            foreach (var board in boards)
            {
                Stage(board, "1-1", false, ev);
                yield return new WaitForSeconds(2f);
                var cam = Camera.main;
                var text = new StringBuilder();
                int inside = 0, all = 0;
                var clash = new Dictionary<string, int>();
                for (int step = 0; step <= 60; step++)
                {
                    if (step == 0) yield return Shot("life_" + board + "_a");
                    if (step == 30) yield return Shot("life_" + board + "_b");
                    int i = 0;
                    foreach (var p in Osrs.BoardLife.FlyersOnScreen(cam))
                    {
                        bool seen = p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1;
                        all++; if (seen) inside++;
                        text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1} {2:0.000} {3:0.000} {4}", step * 0.2f, i++, p.x, p.y, p.z > 0 ? 1 : 0));
                    }
                    foreach (var c in Osrs.BoardLife.Clashes()) clash[c] = clash.TryGetValue(c, out var n) ? n + 1 : 1;
                    yield return new WaitForSeconds(0.2f);
                }
                File.WriteAllText(Path.Combine(_outDir, "life_" + board + ".txt"), text.ToString());
                foreach (var c in clash.OrderByDescending(c => c.Value)) Log($"clash {board}: {c.Key} ({c.Value} of 61)");
                Log($"life {board}: {all / 61} flyers, {(all == 0 ? 100 : inside * 100 / all)}% of the time on screen");
            }
        }
    }
}
