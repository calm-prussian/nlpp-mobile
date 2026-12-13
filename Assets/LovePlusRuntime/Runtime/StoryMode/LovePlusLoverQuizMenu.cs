using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original t/k/a129 object21 selector3: records1..6 map to 0,4,3,2,1,8.</summary>
    public static class LovePlusLoverQuizMenu
    {
        public static bool IsRelationshipSubjectMenu(IReadOnlyList<SceneChoiceCandidate> choices)
        {
            if (choices == null || choices.Count != 6) return false;
            foreach (var bank in new[] { "t129", "k129", "a129" })
            {
                var prefix = "lp2:script:" + bank + ":object:0021:record:";
                var matches = true;
                for (var index = 0; index < 6; index++)
                    matches &= string.Equals(choices[index]?.RecordId, prefix + (index + 1).ToString("D3"),
                        StringComparison.Ordinal);
                if (matches) return true;
            }
            return false;
        }
    }
}
