using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        public LovePlusPersistentSession CreateDateTravelDebugCopy(LovePlusJsonSaveStore temporaryStore,
            LovePlusDateTravelDebugCase entry, int girl, DateTime clock, LovePlusScheduleContent content,
            bool allowWithoutActiveLover = false,
            int? travelPreviousTripsOverride = null,
            int? hairFamilyOverride = null,
            int? hairStyleOverride = null)
        {
            if (!allowWithoutActiveLover &&
                (!CanSave || HasScheduledEventCheckpoint || !Progression.LoverMode.IsActive || Progression.IsRetrospectActive))
                throw new InvalidOperationException("请先结束当前活动，在恋人房间开始测试。");
            if (entry == null || girl < 0 || girl > 2)
                throw new InvalidOperationException("请先结束当前活动，在恋人房间开始测试。");
            if (entry.RequiredGirl >= 0 && girl != entry.RequiredGirl)
                throw new InvalidOperationException("该便当分支不适用于当前选择的女主。");
            // Fresh, explicitly labelled fixture owners avoid inheriting unrelated
            // quest/cooldown/appointment state from the player's current slot.
            var profile = StoryMode?.Profile ?? new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 5, 19);
            var copy = new LovePlusPersistentSession(temporaryStore, slot, () => clock);
            copy.StartNewGame(profile, clock);
            copy.Progression.OpeningProfile.SetRoomStyle((uint)Math.Max(0, Progression.OpeningProfile.RoomStyle));
            copy.StoryMode.BeginOpening(); copy.StoryMode.CompleteOpening();
            copy.Progression.FriendMode.Complete(girl);
            var confession = entry.Monthly ? clock.AddMonths(-1) : entry.Special == "交往周年" ? clock.AddYears(-1) :
                entry.HomeEvent ? new DateTime(2025, 1, 1) : clock.AddDays(-7);
            copy.Progression.LoverMode.CompleteConfession(girl, copy.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(confession.Year, confession.Month, confession.Day, LovePlusOriginalCalendarDateSeed.Id));
            copy.Progression.LoverMode.SetCallingName(0);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(copy.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(copy.ScenarioState, girl);
            copy.StoryMode.CompleteFriendMode();
            copy.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(copy.ScenarioState); copy.ScenarioState.WriteBitFlag(0x0400000bu, 1);
            new LovePlusStoryModeSession(copy.Progression, copy.ScenarioState, copy.StoryMode,
                content).InitializeLoverHome(observedTime: clock);
            copy.Progression.LoverMode.ApplyClockFeeling(255);
            if (hairFamilyOverride.HasValue || hairStyleOverride.HasValue)
            {
                var lover = copy.Progression.LoverMode;
                lover.Appearance.EnsureInitializedForFashion((uint)girl, (uint)(lover.CharacterType ?? 0));
                var fam = Math.Max(0, Math.Min(2, hairFamilyOverride ?? lover.Appearance.hair_210));
                var sty = hairStyleOverride ?? lover.Appearance.hair_212;
                if (LovePlusLoverDateHair.Selector(girl, fam, sty) < 0)
                    sty = 0;
                lover.Appearance.hair_210 = checked((sbyte)fam);
                lover.Appearance.hair_211 = checked((sbyte)fam);
                lover.Appearance.hair_212 = checked((sbyte)sty);
            }
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(copy.ScenarioState).Set(axis, 252);
            var inventory = copy.Progression.LoverMode.Inventory;
            var stock = new LovePlusLoverSharedStock(copy.ScenarioState, inventory);
            for (var item = 0; item < 513; item++) inventory.RecordPurchase(item, clock.Year, clock.Month, clock.Day);
            for (var category = 0; category < 3; category++)
                for (var item = 0; item < LovePlusLoverSharedStock.Capacity(category); item++)
                    if (category != 0 || item != 18 && item != 19) stock.Acquire(category, item, clock);
            if (entry.Special == "白色情人节")
            {
                // Explicit QA prerequisite: the preceding Valentine's receipt.
                // The actual fixed-calendar resolver still selects the event.
                var gifts = new LovePlusLoverReceivedGiftState(copy.ScenarioState);
                var item = 39 + girl * 3;
                gifts.Receive(inventory, item, new LovePlusLoverDateStageRules.Clock { year = 2026, month = 2, day = 14 });
                gifts.SetStatus(item, 21);
                copy.ScenarioState.WriteBitFlag(0x01000012u + (uint)girl * 0x01000000u, 1);
            }
            if (entry.ObentoMain >= 6)
            {
                copy.Progression.LoverMode.AddFriendshipDelta(10000);
                // Original SelectMain picks its first eligible zero without RNG.
                // All other histories are explicit QA prerequisites, not results.
                for (uint i = 0; i < 13; i++) copy.ScenarioState.WriteU8Flag(0x040001f4 + i,
                    i == entry.ObentoMain - 6 ? 0u : 3u);
            }
            var appointment = copy.Progression.LoverMode.Appointments;
            if (entry.TravelKind != 0)
            {
                copy.ScenarioState.WriteU8Flag(0x04000885, (uint)entry.TravelKind);
                if (travelPreviousTripsOverride.HasValue && travelPreviousTripsOverride.Value > 0)
                    copy.ScenarioState.WriteU8Flag(0x04000885u + (uint)entry.TravelKind, (uint)travelPreviousTripsOverride.Value);
                appointment.BeginDraft(3); appointment.SelectDate(clock.Date.AddHours(8)); appointment.CommitDraft(false);
            }
            else if (!entry.HomeEvent)
            {
                appointment.BeginDraft(entry.Calling ? 2 : entry.DateType == 3 ? 1 : 0);
                appointment.SelectDate(entry.Calling ? clock.Date : clock);
                appointment.SelectSpot((ushort)entry.Spot);
                appointment.CommitDraft(entry.DateType == 1 || entry.DateType == 2);
            }
            var document = LovePlusSaveCodec.Capture(copy.Progression, copy.ScenarioState, 1,
                storyMode: copy.StoryMode, guide: Guide);
            document.progression.profile_confession_date = confession.ToString("O");
            temporaryStore.Save(slot, document);
            if (!copy.TryLoad()) throw new InvalidOperationException("测试副本无法重新读取。");
            return copy;
        }
    }
}
