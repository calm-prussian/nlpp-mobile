using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        private static void SettleOfflineScheduledActions(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusLoverDayState day, LovePlusLoverDiaryArchive archive,
            LovePlusPlayerProfile profile,
            Func<LovePlusProgressionState, ScenarioGameState, LovePlusLoverDayState, int, DateTime, IReadOnlyList<ulong>, LovePlusLoverScheduleEvent> resolve)
        {
            if (archive == null || day.Plan == null) throw new NotSupportedException("Saved offline Diary/plan owners are unavailable.");
            var diary = archive.RequireCurrent(day.Date);
            var recent = new List<ulong>();
            //4ce32c's first pass resets group9/10 descriptors before testing
            //the independent Diary outcome. It unlinks an old event without
            //erasing its saved category/grade or renumbering the event list.
            for (var slot = 0; slot < 4; slot++)
            {
                var descriptor = day.Plan.Record(slot).Event;
                if (descriptor == null) continue;
                var group = LovePlusLoverDiaryDay.DiaryGroup(descriptor.Subtype);
                if (group != 9 && group != 10) continue;
                var outcome = diary.Slot(slot);
                diary.ClearSlot(slot);
                diary.RecordOutcome(slot, outcome.category, outcome.grade);
                day.Plan.SetNativeEventDescriptor(slot, null);
            }
            for (var slot = 0; slot < 4; slot++)
            {
                if (!diary.NeedsSettlement(slot)) continue;
                var row = day.Plan.Record(slot);
                if (row.Category == 0) continue;
                if (!LovePlusLoverActionResolver.Supports(row.Action))
                    throw new NotSupportedException("Offline special action needs its original owner: " + row.Category);
                // 4ce32c calls54a880 even when the event marker was set; its
                // independent Diary category is the settlement predicate.
                var grade = LovePlusLoverActionResolver.ResolveGrade(state, row.Grade);
                day.Plan.SetNativeSlotState(slot, checked((byte)grade), row.ActionLocked, row.ExternalLocked, 1);
                diary.RecordOutcome(slot, row.Category, checked((byte)grade));
                // 4ce32c writes the outcome and settles effects but excludes
                // these Date categories from the ordinary script picker.
                if (row.Category == 24 || row.Category == 25)
                {
                    LovePlusLoverActionResolver.ApplyAbilities(row.Action, grade, state);
                    continue;
                }
                var time = LovePlusLoverScheduleDirectory.SlotTime(day.Date, slot).AddHours(1);
                var descriptor = row.Event;
                if (descriptor == null || descriptor.Token == 0)
                {
                    if (resolve == null) throw new NotSupportedException("Offline action picker is unavailable.");
                    descriptor = resolve(progression, state, day, slot, time, recent.AsReadOnly()) ??
                        throw new InvalidOperationException("Offline main picker returned no descriptor.");
                }
                if (descriptor.Type != 3) throw new InvalidOperationException("Invalid offline event type.");
                day.Plan.SetNativeEventDescriptor(slot, descriptor);
                var group = LovePlusLoverDiaryDay.DiaryGroup(descriptor.Subtype);
                if (descriptor.Token != 0 && group != 0 && group != 9 && group != 10)
                {
                    diary.RecordEvent(time, descriptor.Subtype, descriptor.Token,
                        LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state), day.Plan.CaptureSnapshot());
                    recent.Add(descriptor.Token);
                    state.WriteBitFlag(0x04000695, 1);
                }
                LovePlusLoverActionResolver.ApplyAbilities(row.Action, grade, state);
            }
        }
    }
}
