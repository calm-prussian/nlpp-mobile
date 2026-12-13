using System;
using System.Linq;
using Newtonsoft.Json;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FriendQuestOutingQuestSmokeTest
    {
        private const uint Notice = 0x04000831;

        public static void Run()
        {
            VerifyNoticeAndDeadline();
            VerifyPointsAndRewards();
            VerifyLegacyDates();
        }

        private static void VerifyNoticeAndDeadline()
        {
            var records = new ScenarioGameState();
            var u8 = new ScenarioGameState();
            var today = new DateTime(2026, 11, 7, 19, 0, 0);
            var vm = Bind(new LovePlusQuestCommands.Inputs
            {
                QuestState = records, PlayerState = new ScenarioGameState(), U8State = u8,
                OrdinaryFriend = false, Retrospect = false, GlobalGirl = 1,
                ProgressDay = () => 45, Clock = () => today,
                SchoolHoliday = date => date == new DateTime(2026, 11, 16)
            });
            u8.WriteU8Flag(Notice, 1);
            Require(Execute(vm, Call(576, 155)) == 1 && !LovePlusFriendQuestState.IsActive(records, 155) &&
                u8.ReadU8Flag(Notice) == 0, "576 accepted a quest without the original notice state 2.");
            LovePlusFriendQuestState.StageArrangementDay(records, 155, 41);
            u8.WriteU8Flag(Notice, 2);
            Require(Execute(vm, Call(576, 155)) == 1 && LovePlusFriendQuestState.IsActive(records, 155) &&
                u8.ReadU8Flag(Notice) == 3 && records.ReadU8Flag(Notice) == 0 &&
                LovePlusFriendQuestState.TryGetNativeDeadlineDifference(records, 155, 41, out var due) && due == 10,
                "576 lost the staged day, holiday extension, or separately bound notice byte.");

            Require(Execute(vm, Call(599, 12, 65535, uint.MaxValue)) == 3 &&
                Execute(vm, Call(615, 179)) == 65535 && Execute(vm, Call(599, uint.MaxValue)) == 1 &&
                Execute(vm, Call(615, 0)) == 0, "599/615 did not share record zero's unsigned16 counter.");
            var replay = Bind(new LovePlusQuestCommands.Inputs { QuestState = records, ProcessPresent = false, Replay = 1 });
            Execute(vm, Call(599, 155));
            Require(Execute(replay, Call(599, 155)) == 1 && Execute(replay, Call(615, 155)) == 1 &&
                Execute(replay, Call(615)) == 0, "615 must query without a Process and with each replay mode.");

            Require(Execute(vm, Call(598, 155, 155)) == 2 && !LovePlusFriendQuestState.IsCancelled(records, 155),
                "598 did not enforce exact arity.");
            Execute(vm, Call(598, 155));
            Require(LovePlusFriendQuestState.IsCancelled(records, 155) && LovePlusFriendQuestState.IsActive(records, 155) &&
                u8.ReadU8Flag(Notice) == 0 && records.ReadNativeValue(0xa5f2e000 + 155) == 20261107 &&
                records.ReadNativeValue(0xa5f2f100 + 155) == 45,
                "598 failed to preserve the active bit or capture its own native date fields.");
            Execute(vm, Call(578, 155));
            Require(!LovePlusFriendQuestState.IsActive(records, 155) && LovePlusFriendQuestState.IsCancelled(records, 155) &&
                Execute(vm, Call(615, 155)) == 1, "578 cleared a separate cancel flag or count.");
            u8.WriteU8Flag(Notice, 2);
            Execute(vm, Call(576, 155));
            Execute(vm, Call(577, 155));
            Require(LovePlusFriendQuestState.IsFinished(records, 155) && u8.ReadU8Flag(Notice) == 4 &&
                LovePlusFriendQuestState.TryGetCompletionDate(records, 155, out var finish) && finish == today.Date &&
                records.ReadNativeValue(0xa5f2f000 + 155) == 45,
                "577 did not record the captured date and its separate success notice.");

            var friendVm = Bind(new LovePlusQuestCommands.Inputs
            {
                QuestState = records, Clock = () => today, ProgressDay = () => 45, ProgressDayOffset = 1,
                OrdinaryFriend = true, GlobalGirl = -1
            });
            Execute(friendVm, Call(576, 1));
            Require(!LovePlusFriendQuestNativeTable.TryGet(1, out _, out _) &&
                LovePlusFriendQuestState.TryGetNativeDeadlineDifference(records, 1, 44, out var nonRouteDue) && nonRouteDue == 30,
                "576 used only the 971 route subset of the native QDAT deadline rows.");
        }

        private static void VerifyPointsAndRewards()
        {
            var player = new ScenarioGameState();
            var u8 = new ScenarioGameState();
            var itemsState = new ScenarioGameState();
            var records = new ScenarioGameState();
            var playerPoints = new LovePlusPlayerEventCounterState(player);
            var sharedPoints = new LovePlusPlayerEventCounterState(u8);
            var items = new LovePlusLoverSpecialItemState(itemsState);
            playerPoints.InitializeNewPlayer();
            sharedPoints.InitializeNewSharedFlags();
            items.InitializeNewSave();
            var inputs = new LovePlusQuestCommands.Inputs
            {
                QuestState = records, PlayerState = player, U8State = u8, SpecialItemState = itemsState,
                OrdinaryFriend = true, Retrospect = false, GlobalGirl = -1
            };
            var vm = Bind(inputs);
            Require(Execute(vm, Call(749, 1234, 24)) == 2 && sharedPoints.ReadWord(0x04000837) == 0,
                "749 counted ordinary Friend points into shared allowance or used a non-final argument.");
            Execute(vm, Call(577, 120));
            Require(items.Count == 0, "577 gave a ToDo reward below its first threshold.");

            inputs.OrdinaryFriend = false;
            LovePlusQuestCommands.Bind(vm, inputs);
            Execute(vm, Call(749, 1));
            Execute(vm, Call(577, 120));
            Require(!LovePlusFriendQuestState.IsFinished(records, 120) && items.Count == 1 &&
                items.TryOwns(68, out var owned) && owned && items.TryIsNew(68, out var isNew) && isNew &&
                items.Notification && LovePlusQuestCommands.PendingRewardMask(itemsState) == 1 &&
                sharedPoints.ReadWord(0x04000837) == 1 && playerPoints.ReadWord(0x04000837) == 0,
                "Inactive 577 did not run the original automatic acquisition, or 749 wrote the wrong U8 owner.");

            inputs.OrdinaryFriend = true;
            inputs.Retrospect = true;
            LovePlusQuestCommands.Bind(vm, inputs);
            Execute(vm, Call(749, 475));
            Execute(vm, Call(577, 120));
            Execute(vm, Call(577, 120));
            Require(playerPoints.TryRead(out var pointTotal) && pointTotal == 500 && items.Count == 6 &&
                sharedPoints.ReadWord(0x04000837) == 476 && sharedPoints.ReadWord(0x04000839) == 475 &&
                LovePlusQuestCommands.PendingRewardMask(itemsState) == 63,
                "Retrospect did not maintain both words or the final reward check was not idempotent.");
            var loaded = RoundTrip(itemsState);
            Require(LovePlusQuestCommands.PendingRewardMask(loaded) == 63, "Reward notice was lost in the normal save codec.");
            LovePlusQuestCommands.SetPendingRewardMask(loaded, 0);
            Require(new LovePlusLoverSpecialItemState(loaded).Notification &&
                new LovePlusLoverSpecialItemState(loaded).TryIsNew(73, out var stillNew) && stillNew,
                "Acknowledging ToDo notices modified the independent original SpecialItem fields.");
        }

        private static void VerifyLegacyDates()
        {
            const uint oldKey = 0xa5f28000;
            var state = new ScenarioGameState();
            foreach (var quest in new[] { 120, 121, 122 })
            {
                LovePlusFriendQuestState.Activate(state, quest);
                LovePlusFriendQuestState.Complete(state, quest);
            }
            // Mimic before-separation storage, where the conflicting key held
            // either a valid date, a seen signature, or an unverifiable value.
            var restoredInput = new ScenarioGameState();
            foreach (var pair in state.SnapshotNativeValues())
                if (pair.Key < 0xa5f2a000 || pair.Key >= 0xa5f2a000 + 179) restoredInput.WriteNativeValue(pair.Key, pair.Value);
            restoredInput.WriteNativeValue(oldKey + 120, 20261115);
            restoredInput.WriteNativeValue(oldKey + 121, 2);
            restoredInput.WriteNativeValue(oldKey + 122, 20260230);
            state = RoundTrip(restoredInput);
            var entries = LovePlusTodoCatalog.History(state, 0).ToDictionary(item => item.Definition.QuestId);
            Require(entries[120].IsNew && entries[120].CompletionDate == new DateTime(2026, 11, 15) &&
                !entries[121].IsNew && entries[121].CompletionDate == null && entries[122].CompletionDate == null,
                "Legacy date/seen migration invented a lost or invalid date, or lost a recoverable seen signature.");
            LovePlusTodoCatalog.MarkSeen(state, entries[120]);
            state = RoundTrip(state);
            var seen = LovePlusTodoCatalog.History(state, 1).Single(item => item.Definition.QuestId == 120);
            Require(!seen.IsNew && seen.CompletionDate == new DateTime(2026, 11, 15) &&
                LovePlusLoverQuestPredicates.MinimumFinishedAge(state, 120, new DateTime(2026, 11, 17)) == 2,
                "Opening ToDo details changed the date used by original selector 248.");
        }

        private static ScenarioRuntime Bind(LovePlusQuestCommands.Inputs inputs)
        {
            var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            LovePlusQuestCommands.Bind(vm, inputs);
            return vm;
        }

        private static ScenarioGameState RoundTrip(ScenarioGameState state)
        {
            var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0);
            var serialized = JsonConvert.SerializeObject(document);
            return LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(serialized)).ScenarioState;
        }

        private static void Require(bool result, string message)
        {
            if (!result) throw new InvalidOperationException(message);
        }
    }
}
