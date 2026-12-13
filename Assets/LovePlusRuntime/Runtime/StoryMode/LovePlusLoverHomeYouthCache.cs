using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    //Retain one selected Youth while its original refine/STAT result stays eligible.
    //Clock repaint must not act as another entry into native4da900's random picker.
    public sealed class LovePlusLoverHomeYouthCache
    {
        private LovePlusEventState selected;
        private DateTime date;
        private int girl = -1;

        public LovePlusLoverHomeYouthCache Copy() => new LovePlusLoverHomeYouthCache { selected=selected, date=date, girl=girl };

        public LovePlusEventState Refresh(DateTime now, int heroine,
            IReadOnlyList<LovePlusLoverSleepEventResolver.Candidate> candidates,
            Func<int,int> randomIndex, bool newHomeEntry)
        {
            if (newHomeEntry || date != now.Date || girl != heroine) selected = null;
            date = now.Date; girl = heroine;
            if (selected != null && candidates.Any(candidate => candidate.Result.Token == selected.Token))
            {
                //4da900 reuses the selected token, but70c9cc/3b47b4 still
                //observes and copies a new Event clock on every eligible refresh.
                selected = selected.WithNativeClock(LovePlusCapsuleHistory.EncodeClock(now));
                return selected;
            }
            var choice = LovePlusLoverSleepEventResolver.Pick(candidates, null, randomIndex);
            selected = choice == null ? null : new LovePlusEventState(2,0x2c,choice.Result.Token,heroine,
                nativeClock: LovePlusCapsuleHistory.EncodeClock(now));
            return selected;
        }
    }
}
