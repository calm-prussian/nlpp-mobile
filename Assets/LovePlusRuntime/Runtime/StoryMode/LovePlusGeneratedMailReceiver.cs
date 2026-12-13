using System;

namespace LovePlus.Scenario
{
    /// <summary>27bab0: generate before allocating, then let 280190 apply effects.</summary>
    public static class LovePlusGeneratedMailReceiver
    {
        public static bool IsGenerated(int id) => id >= 0x71b && id <= 0x728;

        public static int[] Context(LovePlusProgressionState progression, int girl, int ownerSlot)
        {
            var relation = progression.Relationship((uint)girl);
            var date = progression.Calendar.OriginalDate;
            var month = date.Month;
            var season = month >= 3 && month <= 5 ? 0 : month >= 6 && month <= 8 ? 1 : month >= 9 && month <= 11 ? 2 : 3;
            var band = ownerSlot < 4 ? ownerSlot + 2 : 6;
            var dayKind = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
            var holiday = dayKind == 0;
            var school = false;
            var after = false;
            if (band >= 2 && band <= 4)
            {
                if (holiday) after = true;
                else if (dayKind == 6) { school = band < 4; after = band > 2; }
                else { school = true; after = band == 4; }
            }
            return new[] { LovePlusFriendMailNativeCatalog.RelationshipStage(relation.CharacterType, relation.Feeling),
                relation.CharacterType, season, band, 0, 0, holiday ? 1 : 0, school ? 1 : 0, after ? 1 : 0, 0 };
        }

        public static LovePlusFriendMail TryReceive(LovePlusProgressionState progression,
            ScenarioGameState state, int girl, int id, int ownerSlot, uint parentSequence = 0,
            DateTime? observedClock = null)
        {
            var communications = progression.FriendMode.Communications;
            var style = (int)LovePlusFriendMailNativeCatalog.LoadFromResources().Condition(id).Raw[15];
            var relation = progression.Relationship((uint)girl);
            var stage = LovePlusFriendMailNativeCatalog.RelationshipStage(relation.CharacterType, relation.Feeling);
            if (style == 2 && stage >= 2 && state == null)
                throw new InvalidOperationException("Incoming mail style requires the saved scenario RNG.");
            LovePlusGeneratedMail.Result generated = null;
            if (IsGenerated(id))
            {
                if (state == null) throw new InvalidOperationException("Generated mail requires the saved scenario RNG.");
                if (!progression.FriendMode.IsActive) return null;
                // 27bab0's switch supplies required and forbidden MDC tags.
                var bit = id >= 1826 ? id - 1814 : id == 1824 ? 11 : id >= 1820 && id <= 1822 ? id - 1812 : -1;
                var include = bit < 0 ? 0ul : 128ul | (1ul << bit);
                var exclude = bit < 0 ? 128ul : 0ul;
                generated = LovePlusGeneratedMail.LoadFromResources().Generate(girl, include, exclude,
                    Context(progression, girl, ownerSlot), communications.GeneratedMailHistory, state.NextRandom);
                // The original generator may consume RNG/history even if the
                // mailbox is full. Only allocation/effects depend on success.
                if (string.IsNullOrEmpty(generated.Text)) return null;
            }
            var result = communications.TryReceiveNative(girl, id,
                progression.Calendar.Day, progression.Calendar.DayPart, parentSequence);
            if (result != null)
            {
                result.ObserveLoverAtReceipt(false);
                if (observedClock.HasValue) result.ObserveNativeTimestamp(observedClock.Value);
                if (generated != null) result.SetGeneratedSelections(generated.Selections);
                // 27bf34..27bf90: body style can consume one additional draw
                // AFTER allocation. Omitting it shifts every later event RNG.
                if (style == 2)
                {
                    if (stage == 4) { var draw = (int)state.NextRandom(4); style = draw == 3 ? 1 : draw + 14; }
                    else style = stage == 2 || stage == 3 ? (int)state.NextRandom(3) + 17 : 0;
                }
                result.NativeBodyStyle = style;
            }
            return result;
        }
    }
}
