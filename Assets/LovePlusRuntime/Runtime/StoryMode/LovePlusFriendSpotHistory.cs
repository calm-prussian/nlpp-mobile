using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original shared location owner +3e0: 112 three-byte records.
    /// 36530c marks bit 1 at Estimate; 3648b0 reads bits; 3655ac/364830
    /// preserve all three bytes. This is NOT native75's visit counter.
    /// </summary>
    public static class LovePlusFriendSpotHistory
    {
        // Portable persistence namespace, not an original bit flag ID.
        private const uint RecordBase = 0xa5f60100u;

        // 365390 and 364948; separate from Estimate's bit-only CompleteAction.
        public static void ApplyVisitExperience(ScenarioGameState state, int spot, int grade, bool extra)
        {
            LovePlusSharedMapState.Apply(state, staged => ApplyVisitExperienceCore(staged, spot, grade, extra));
        }

        private static void ApplyVisitExperienceCore(ScenarioGameState state, int spot, int grade, bool extra)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var index = IndexForSpot(spot);
            if (index < 0) return;
            if (grade < 0 || grade >= 6) throw new ArgumentOutOfRangeException(nameof(grade));
            var record = ReadRecord(state, index);
            var previous = (int)((record >> 8) & 255u);
            var levels = LovePlusFriendSpotExperienceTable.Levels;
            var delta = LovePlusFriendSpotExperienceTable.Deltas[grade + (extra ? 6 : 0)];
            var minimum = Array.IndexOf(levels, 1);
            var next = Math.Min(255, Math.Max(previous >= minimum ? minimum : 0, previous + delta));
            var flags = (record & 255u) | 2u;
            if (levels[next] > levels[previous]) flags |= 4u;
            // Clear the third byte before dependency evaluation, as in ARM.
            state.WriteNativeValue(RecordBase + (uint)index, flags | (uint)(next << 8));
            if (levels[next] > levels[previous])
            {
                var links = LovePlusFriendSpotExperienceTable.Dependencies;
                for (var i = 0; i < links.Length; i += 3)
                {
                    if (links[i + 1] != spot || ReadLevel(state, spot) < links[i + 2]) continue;
                    var target = IndexForSpot(links[i]);
                    if (target < 0) continue;
                    var targetRecord = ReadRecord(state, target);
                    if ((targetRecord & 1u) == 0)
                        state.WriteNativeValue(RecordBase + (uint)target, targetRecord | 0x19u);
                }
            }
            // Re-read: a dependency row is allowed to affect this record too.
            record = ReadRecord(state, index);
            if (levels[next] != 0) record |= 1u << 5;
            if (levels[next] > 1) record |= 1u << 6;
            if (levels[next] < levels[previous]) record &= ~4u;
            state.WriteNativeValue(RecordBase + (uint)index, record);
        }

        //Native324: real SharedMap bit2 consumption precedes replay result replacement.
        //Grade is Process+e1, not a persistent NativeKey324 or the selected old event.
        public static uint ReadAndClearLevelChange(ScenarioGameState state, int spot, byte? grade)
            => ReadAndClearLevelChangeWithGrade(state, spot, () => grade);

        internal static uint ReadAndClearLevelChangeWithGrade(ScenarioGameState state, int spot, Func<byte?> readGrade)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var index = IndexForSpot(spot);
            if (index >= 0)
            {
                var record = ReadRecord(state, index);
                if ((record & 4u) != 0)
                {
                    //Only this flag changes; experience and the third byte survive.
                    state.WriteNativeValue(RecordBase + (uint)index, record & ~4u);
                    var level = ReadLevel(state, spot);
                    return level >= 1 && level <= 3 ? (uint)(level + 1) : 0u;
                }
            }
            //Known invalid spots need no map record, but still read the grade.
            var grade = readGrade?.Invoke();
            if (!grade.HasValue)
                throw new NotSupportedException("ScriptProcess action grade is unavailable in this save/context.");
            return grade.Value <= 1 ? 1u : 0u;
        }

        public static int ReadLevel(ScenarioGameState state, int spot)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var index = IndexForSpot(spot);
            if (index < 0) return -1;
            var record = ReadRecord(state, index);
            return (record & 1u) == 0 ? -1 :
                LovePlusFriendSpotExperienceTable.Levels[(record >> 8) & 255u];
        }

        private static int IndexForSpot(int spot)
        {
            var indices = LovePlusFriendSpotHistoryTable.SpotIndices;
            return spot < 0 || spot >= indices.Length ? -1 : indices[spot];
        }

        public static uint ReadRecord(ScenarioGameState state, int index)
        {
            if (!TryReadRecord(state, index, out var value))
                throw new NotSupportedException("Shared map visit/experience record is unavailable in this save: " + index);
            return value;
        }

        public static bool TryReadRecord(ScenarioGameState state, int index, out uint value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (index < 0 || index >= LovePlusFriendSpotHistoryTable.InitialRecords.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            if (!state.TryReadNativeValue(RecordBase + (uint)index, out value)) return false;
            if (value > 0xffffffu) throw new FormatException("Invalid shared map visit/experience record.");
            return true;
        }

        internal static void WriteNativeRecord(ScenarioGameState state, int index, uint value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (index < 0 || index >= LovePlusFriendSpotHistoryTable.InitialRecords.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            state.WriteNativeValue(RecordBase + (uint)index, value & 0xffffffu);
        }

        public static bool ReadFlag(ScenarioGameState state, uint spot, uint bit)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var indices = LovePlusFriendSpotHistoryTable.SpotIndices;
            if (spot >= indices.Length || indices[spot] < 0) return false;
            // ARM register LSL uses the low byte; do not use C#'s mod-32
            // shift semantics, which would incorrectly wrap bits 32..255.
            var shift = bit & 0xffu;
            return shift < 8 && (ReadRecord(state, indices[spot]) & (1u << (int)shift)) != 0;
        }

        // Original3648f8(spot,3,0), consumed by cached TownMap descriptors.
        public static bool ClearNewMarker(ScenarioGameState state, int spot)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var index = IndexForSpot(spot);
            if (index < 0) return false;
            var record = ReadRecord(state, index);
            if ((record & 8u) == 0) return false;
            state.WriteNativeValue(RecordBase + (uint)index, record & ~8u);
            return true;
        }

        public static void CompleteAction(ScenarioGameState state, LovePlusScheduleAction action) =>
            CompleteAction(state, PrepareActionVisit(state, action));

        internal static int PrepareActionVisit(ScenarioGameState state, LovePlusScheduleAction action,
            bool allowMissingVisitHistory = false)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (action.Category != LovePlusCategory02ActionResolver.Category) return -1;
            var variants = LovePlusFriendSpotHistoryTable.OutingVariants;
            var selected = Array.IndexOf(variants, action.Variant);
            if (selected < 0) return -1;
            var index = LovePlusFriendSpotHistoryTable.OutingIndices[selected];
            if (index < 0 || index >= LovePlusFriendSpotHistoryTable.InitialRecords.Length) return -1;
            if (allowMissingVisitHistory)
                return TryReadRecord(state, index, out _) ? index : -1;
            ReadRecord(state, index);
            return index;
        }

        internal static void CompleteAction(ScenarioGameState state, int index)
        {
            if (index < 0) return;
            var previous = ReadRecord(state, index);
            var visited = previous | 2u;
            if (visited != previous)
                state.WriteNativeValue(RecordBase + (uint)index, visited);
        }
    }
}
