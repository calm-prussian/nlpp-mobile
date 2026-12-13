using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverInvitationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            VerifyCalendarDisplayDefault();
            VerifyOutgoingStartup();
            var count = 0;
            foreach (var girl in new[] {0,1,2})
            foreach (var character in new[] {0,1,2,3})
            foreach (var meeting in new[] {false,true})
            foreach (var feeling in new[] {0,240})
            foreach (var actionPoints in new[] {7,30})
            foreach (var cancel in new[] {false,true})
            foreach (var legacyMap in new[] {false,true})
            {
                if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, character) ||
                    !meeting && (feeling == 0 || actionPoints == 7)) continue;
                var live = new ScenarioGameState();
                const int retainedIndex = 5;
                const uint retainedRecord = 0x080000;
                var missingIndex = LovePlusFriendSpotHistoryTable.SpotIndices[205];
                if (legacyMap) live.WriteNativeValue(0xa5f60100u + retainedIndex, retainedRecord);
                else LovePlusSharedMapState.InitializeNewPlayer(live);
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusLoverDateParentReturn(live).InitializeNewSave();
                var abilities = new LovePlusPlayerAbilityState(live);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(character);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(feeling);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                progression.PlayerActive.Add(actionPoints - progression.PlayerActive.Current);
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var appointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var active = progression.PlayerActive.Current;
                var callback = progression.FriendMode.MailCallbacks.Value10;
                // No calendar event on the fixture date; holiday uses the original resolver.
                var transaction = new LovePlusLoverInvitationTransaction(live, progression,
                    new DateTime(2012, 4, 9, 18, 0, 0), (date, query) => false, date => false, outgoingMeeting: meeting);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, transaction.Token);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Invitation fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                var selections = new List<uint>();
                //Explicit acceptance RTC, independent of the Process captured clock.
                runtime.RealTimeClock = () => transaction.Now;
                transaction.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                transaction.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                    progression.Calendar.OriginalDate, mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selections.Add(id);
                    if (cancel && (!legacyMap || id != 122 || selections.Contains(124))) transaction.CancelSelection();
                    else if (id == 122) transaction.SelectDate(new DateTime(2012,4,15));
                    else if (id == 124) transaction.SelectSpot(meeting ? transaction.MeetingPlaces.First().Spot : 205);
                    else if (id == 126) transaction.SelectTime(12,0);
                    return ScenarioCommandResult.Completed();
                });
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    status = runtime.Resume(runtime.PendingTicket, cancel ? 2u : 1u);
                Require(status == ScenarioRuntimeStatus.Completed, $"Invitation failed (girl={girl}, character={character}, meeting={meeting}, feeling={feeling}, Active={actionPoints}, cancel={cancel}, legacy={legacyMap}): {runtime.Error}");
                if (legacyMap)
                {
                    Require(!LovePlusFriendSpotHistory.TryReadRecord(transaction.State, missingIndex, out _),
                        "Invitation preview wrote missing records to its live script state.");
                    if (cancel && !meeting)
                        Require(selections.Contains(124), "Legacy cancellation did not reach the map.");
                }
                Require(!selections.Contains(123), "Retail showCalender123 unexpectedly opened a selection page.");
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Uncommitted invitation changed VM.");
                Require(JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) == appointments,
                    "Uncommitted invitation changed appointment owner.");
                Require(progression.LoverMode.Feeling == feeling && progression.PlayerActive.Current == active &&
                    progression.FriendMode.MailCallbacks.Value10 == callback, "Uncommitted invitation changed its relationship/Active/callback owners.");
                transaction.Commit(runtime);
                if (legacyMap)
                {
                    var hasRecord = LovePlusFriendSpotHistory.TryReadRecord(live, missingIndex, out var mapRecord);
                    Require(hasRecord == transaction.Appointments.DraftCommitted &&
                        (!hasRecord || mapRecord == LovePlusFriendSpotHistoryTable.InitialRecords[missingIndex]) &&
                        LovePlusFriendSpotHistory.ReadRecord(live, retainedIndex) == retainedRecord,
                        "Legacy map recovery published at the wrong boundary or replaced existing records.");
                }
                if (!cancel && feeling != 0 && actionPoints >= 8)
                {
                    if (meeting)
                    {
                        var meetingRecord = progression.LoverMode.Appointments.Record(2);
                        Require(meetingRecord.IsActive, "Outgoing meeting did not create slot2.");
                        Require(progression.PlayerActive.Current == active - LovePlusLoverMeetingMap.Entries.First(
                            row => row.Spot == meetingRecord.Spot).Cost, "Original meeting127 cost differs.");
                    }
                    else
                    {
                        Require(selections.Contains(122) && selections.Contains(124) && selections.Contains(126), "Original invitation missed selectors.");
                        var record = progression.LoverMode.Appointments.Record(0);
                        Require(record.IsActive && record.Spot == 205 && record.Date == new DateTime(2012,4,15,12,0,0), "Original119 failed.");
                        Require(progression.PlayerActive.Current == active - 10, "Original127 cost differs.");
                    }
                }
                else Require(!progression.LoverMode.Appointments.HasDate && progression.PlayerActive.Current == active,
                    "Cancelled/rejected invitation created appointment/cost.");
                Require(progression.FriendMode.MailCallbacks.Value10 == Math.Min(255, callback + (meeting ? 5 : 3)), "Original outgoing callback differs.");
                if (meeting && feeling == 0)
                    Require(progression.LoverMode.Feeling == 8 && !progression.LoverMode.Appointments.Record(2).IsActive,
                        "Rejected low-Feeling meeting did not commit its original startup delta or created an appointment.");
                Require(presentation.DialogueCount > 0, "Original invitation did not speak.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_INVITATION_OK: " + count + " original type1/type2 successful/cancel/rejected calls, nine legal personalities, atomic owners.");
        }
        private static void VerifyCalendarDisplayDefault()
        {
            var proof = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tools/data/calendar_display_dispatch_native.json"));
            var count = 0;
            foreach (var row in proof["rows"].Where(row => (bool)row["process"] &&
                (int)row["mode"] == 2 && (int)row["hidden"] == 0 && (int)row["replay"] == 0))
            {
                var state = new ScenarioGameState();
                state.WriteGlobal(60, 2); state.WriteNativeValue(17, 99);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var values = row["arguments"].Select(value => (uint)value).ToArray();
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
                var status = vm.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main",
                        operations = new[] { new ScenarioOperation
                        {
                            op = "call_native", function_id = 123, argument_count = values.Length, source_offsets = new[] { 0, 1 },
                            arguments = values.Select((value, index) => new ScenarioArgument
                            { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                        } },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = result },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                });
                Require(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"] &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Retail123 changed state, returned the wrong arity or waited: " + vm.Error);
                count++;
            }
            Debug.Log("LOVEPLUS_CALENDAR_DISPLAY_DEFAULT_OK: " + count + " original arity cases, no state writes or UI wait.");
        }
        private static void VerifyOutgoingStartup()
        {
            var proof = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tools/data/outgoing_meeting_startup_native.json"));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                if ((int)row["mode"] != 2) continue;
                var girl = (int)row["girl"];
                var live = new ScenarioGameState();
                var snapshot = live.CaptureSnapshot();
                snapshot.random_state_words = new uint[4];
                snapshot.random_state_words[0] = 7;
                for (var word = 1; word < 4; word++)
                    snapshot.random_state_words[word] = unchecked(snapshot.random_state_words[word - 1] * 1812433253u + 1);
                live.RestoreSnapshot(snapshot);
                new LovePlusLoverDateParentReturn(live).InitializeNewSave();
                var abilities = new LovePlusPlayerAbilityState(live);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
                var progression = new LovePlusProgressionState();
                progression.Relationship((uint)girl).SetCharacterType((int)row["character"]);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                progression.PlayerActive.Add((int)row["active"] - progression.PlayerActive.Current);
                var callback = progression.FriendMode.MailCallbacks.Value10;
                var call = new LovePlusLoverInvitationTransaction(live, progression, new DateTime(2026,11,4,12,13,0),
                    (date, query) => false, date => false, outgoingMeeting: true);
                Require(call.Token == Convert.ToUInt64((string)row["token"], 16) &&
                    call.MeetingAccepted == ((int)row["accepted"] != 0) && call.Appointments.DraftKind == 2 &&
                    call.Appointments.Draft.Date == new DateTime(2026,11,4), "Outgoing startup differs from original ARM.");
                Require(progression.LoverMode.Feeling == (int)row["feeling"] &&
                    progression.FriendMode.MailCallbacks.Value10 == callback, "Startup published staged relationship changes.");
                count++;
            }
            Debug.Log("LOVEPLUS_OUTGOING_MEETING_STARTUP_OK: " + count + " original normal-mode inputs; low Feeling and Active gates.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public int DialogueCount;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
