using System;
using System.Collections.Generic;
using System.Linq;

namespace RemnantSaveGuardian;

public static class PuzzleTools
{
    // One end-to-end row of torches. A shot changes the target and the adjacent torches.
    // Each choice for the first torch forces the rest of the sequence.
    public static int[]? Shots(IReadOnlyList<bool> row, bool white)
    {
        if (row.Count == 0) return [];
        int[]? best = null;
        foreach (var first in new[] { false, true })
        {
            var current = row.ToArray();
            var shot = new List<int>();
            for (var i = 0; i < row.Count; i++)
            {
                if (i == 0 ? !first : current[i-1] == white) continue;
                shot.Add(i+1);
                for (var k = Math.Max(0, i-1); k <= Math.Min(i+1, row.Count-1); k++) current[k] = !current[k];
            }
            if (current[^1] == white && (best == null || best.Length > shot.Count)) best = shot.ToArray();
        }
        return best;
    }

    public static string SafeCode(IReadOnlyList<int> digits)
    {
        if (digits.Count != 4) throw new ArgumentException("需要四个位置。");
        const string options = "1358";
        var found = string.Concat(digits.Where(n => n != 0));
        if (found.Any(c => !options.Contains(c)) || found.Distinct().Count() != found.Length)
            return "数字重复或无效，请核对黄字的位置。";
        var unused = options.Except(found).ToArray();
        return string.Concat(digits.Select(v => v == 0 ? unused.Length == 1 ? unused[0] : '＿' : (char)('0'+v)));
    }
}
