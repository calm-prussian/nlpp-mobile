using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private LovePlusLoverTravelOvernight overnight;

        public LovePlusLoverTravelOvernight OpenOvernight(IReadOnlyList<LovePlusLoverTravelOvernight.VoiceRow> voices)
        {
            if (!HomeOpened || HasActiveScript || IsDisposed) throw new InvalidOperationException("Travel home is no longer active.");
            var lover = Progression.LoverMode;
            return overnight ??= new LovePlusLoverTravelOvernight(State, lover.GirlId, Kind, voices, lover.CharacterType.Value);
        }

        public int OvernightHairSlot
        {
            get
            {
                var girl = (uint)Progression.LoverMode.GirlId;
                var day = IsReplay ? (ReplayClock.Date - Departure.Date).Days : State.ReadU8Flag(0x0400083c) > 1 ? 1 : 0;
                var outfit = Archive.Record((int)girl, ArchiveIndex).outfits[day];
                var family = LovePlusLoverDatePreferences.HairLength(girl, unchecked((short)outfit.Hair));
                return family is < 0 or > 2 ? LovePlusLoverClothingSelection.DefaultHair(girl) : family;
            }
        }

        public uint OvernightDay(DateTime clock)
        {
            var elapsed = (clock.Date - Story.LoverCurrentDay.CalendarObservedAt.Value.Date).Days;
            return (uint)Math.Min(3, State.ReadU8Flag(0x0400083c) + Math.Max(0, elapsed));
        }

        public bool OvernightEventIsDue(DateTime clock)
        {
            var queue = events.Refill(Progression.LoverMode.GirlId, Kind, OvernightDay(clock), clock,
                new LovePlusLoverTravelConditionContext(State, Progression, profile, clock, Departure, true));
            return queue.FirstToken != 0 && queue.RemainingSeconds(clock) == 0;
        }

        public void RecordOvernightScript(ulong token, DateTime clock)
        {
            if (!HomeOpened || HasActiveScript || IsDisposed) throw new InvalidOperationException("Travel overnight is no longer active.");
            var girl = Progression.LoverMode.GirlId;
            var table = LovePlusLoverTravelTables.LogIndex(girl, Kind);
            // 5aa6ac accepts the overnight story tokens. The reusable 942 reaction voice is outside this archive.
            if (Array.IndexOf(table, token) < 0) return;
            Archive.RecordCompletedScript(girl, ArchiveIndex, clock, token, table, null, Array.Empty<byte>());
            Story.CommitLoverTravel(Archive);
        }
    }
}
