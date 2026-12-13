using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendStateCommandHostSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static void RunAllFromCommandLine() => RunGroups(true);
        public static void RunApprovedScopeFromCommandLine() => RunGroups(false);
        private static void RunGroups(bool includeUnrelatedCapsuleQueries)
        {
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_STATE_HOST_REPORT") ??
                (includeUnrelatedCapsuleQueries ? "build/friend-state-command-completion-20261117/host.json" :
                    "build/friend-state-command-completion-20261117/host-approved.json");
            var completed = new JArray();
            try
            {
                Debug.Log(RunChecks()); completed.Add("friend-state-host");
                FriendStateCommandNativeSmokeTest.Run(); completed.Add("friend-state-original-vm");
                LovePlusPlayerRhythmCommandSmokeTest.Run(); completed.Add("player-rhythm");
                FriendModePortableCommandSmokeTest.RunAll(); completed.Add("legacy-friend-portable");
                Need(FriendEndingQuerySmokeTest.Verify() > 0, "Existing ending queries failed."); completed.Add("ending-queries");
                LoverDateClockQueriesSmokeTest.RunFromCommandLine(); completed.Add("date-clock");
                RetrospectSessionSmokeTest.RunAll(Directory.GetCurrentDirectory()); completed.Add("retrospect-session");
                EventGalleryPlaybackContextSmokeTest.RunFromCommandLine(); completed.Add("event-gallery-private-vm");
                CapsuleAssociationSmokeTest.RunFromCommandLine(); completed.Add("capsule-association");
                if (includeUnrelatedCapsuleQueries) CapsulePlaybackSessionSmokeTest.RunFromCommandLine();
                else CapsulePlaybackSessionSmokeTest.RunApprovedFriendStateFromCommandLine();
                completed.Add(includeUnrelatedCapsuleQueries ? "capsule-private-vm-full" : "capsule-private-vm-approved13");
                WriteReport(true, null);
                Debug.Log("LOVEPLUS_FRIEND_STATE_COMPLETION_OK groups=" + completed.Count);
            }
            catch (Exception error) { WriteReport(false, error.ToString()); throw; }
            void WriteReport(bool passed, string error)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
                File.WriteAllText(output, new JObject { ["passed"] = passed, ["completed"] = completed,
                    ["host_checks"] = checks, ["error"] = error,
                    ["scope"] = includeUnrelatedCapsuleQueries ? "extended" : "approved13",
                    ["natural_routes"] = false, ["pixels"] = false, ["device"] = false }.ToString());
            }
        }
        public static string RunChecks()
        {
            checks = 0;
            ChoiceSource(); HistoryAndReplay(); PlayerRegistry(); NarrowPublication(); SaveAndProfile(); ExistingFirstPerson();
            return "LOVEPLUS_FRIEND_STATE_HOST_PASS checks=" + checks +
                " actual-default-VM/PlayerType-not-Name/History-rank/replay/narrow-commit-cancel-conflict/save/Profile-migration/832-original102; natural=0 device=0";
        }
        private static ScenarioRuntime Vm(LovePlusProgressionState progression, ScenarioGameState state, byte replay = 0,
            LovePlusRelationshipParameterCommands.Inputs parameters = null)
        {
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
            var inputs = LovePlusFriendStateProcessOwners.ForProgression(progression, state, replay);
            if (parameters != null)
            {
                LovePlusRelationshipParameterCommands.Bind(runtime, parameters);
                inputs.Friends = parameters.Friends; inputs.History = parameters.PlayerState;
                inputs.ReadPlayerType = () => parameters.PlayerAxes.PersonalityKind;
                inputs.RecordWrite = parameters.FriendStateWrites.RecordWrite;
                inputs.Validate = parameters.FriendStateWrites.ValidateOwner;
            }
            LovePlusFriendStateCommands.Bind(runtime, inputs);
            return runtime;
        }
        private static void ChoiceSource()
        {
            var progression = new LovePlusProgressionState(); var state = Flags(); var vm = Vm(progression, state);
            Need(Call(vm, 296, 0, 1) == 2 && progression.Relationship(0).Tokimeki == 10, "Actual default PlayerType3 choice differs.");
            progression.OpeningProfile.SetFirstPersonStyle(1); state.WriteNativeValue(0x4c510197, 1);
            Call(vm, 296, 0, 1);
            Need(progression.Relationship(0).Tokimeki == 20, "NameCodeRecord incorrectly selected the affection table.");
            var player = progression.FriendMode.MailCallbacks;
            player.Add10(192); player.Add1C(192); player.TryAdvancePersonality();
            Need(player.PersonalityKind == 0, "Actual PlayerType producer failed.");
            Call(vm, 296, 0, 1);
            Need(progression.Relationship(0).Tokimeki == 25, "PlayerType0 did not select table0.");
            Call(vm, 300, 0, 0);
            var personality = progression.Relationship(0).NativePersonality;
            Need(personality.kind == 0 && personality.pending == 0 && personality.change == 1 &&
                personality.previous_first == 192 && personality.previous_second == 192,
                "300 lost pending/change or the second original axis reset.");
        }
        private static ScenarioGameState Flags()
        {
            var state = new ScenarioGameState();
            foreach (var flag in new uint[] { 0x94000017, 0x8b000017, 0x81000017 }) state.WriteBitFlag(flag, 1);
            return state;
        }
        private static void HistoryAndReplay()
        {
            var progression = new LovePlusProgressionState(); var state = Flags(); var vm = Vm(progression, state);
            for (var i = 0; i < 3; i++) Need(Call(vm, 302, 2) == 1, "302 lost argc.");
            Need(state.CaptureSnapshot().encounter_log.Take(3).All(g => g == 2), "302 did not publish duplicate newest-first history.");
            foreach (var flag in new uint[] { 0x94000002, 0x8b000002, 0x81000002 }) state.WriteBitFlag(flag, 1);
            var axes = new LovePlusPlayerAbilityState(state);
            for (var i = 0; i < 4; i++) axes.Set(i, (i + 1) * 10);
            Need(LovePlusFriendCommandTalkResolver.RankGirls(state, axes).SequenceEqual(new[] { 1, 0, 2 }), "Real history consumer did not suppress only score.");
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (byte replay in new byte[] { 1, 2 })
            { vm = Vm(progression, state, replay); Need(Call(vm, 302, 1) == 1, "Replay302 lost argc."); Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Replay302 mutated history."); }
            vm = Vm(progression, state);
            LovePlusFriendStateCommands.Retire(vm);
            Need(vm.Start(Program(302, new uint[] { 0 })) == ScenarioRuntimeStatus.Faulted, "Retired writer accepted a late call.");
        }
        private static void PlayerRegistry()
        {
            var progression = new LovePlusProgressionState(); var state = Flags();
            var commands = LovePlusScenarioPlayerCommands.Create(null, null);
            var vm = new ScenarioRuntime(state, commands);
            LovePlusFriendStateCommands.Bind(vm, LovePlusFriendStateProcessOwners.ForProgression(progression, state));
            Need(Call(vm, 302, 1) == 1 && state.CaptureSnapshot().encounter_log[0] == 1,
                "The scenario-player factory replaced302 with a no-op.");
            using var text = new LovePlusLoverScriptTextCommands(vm, null, null, true, true, 0, null, null);
            vm.ScriptTextCommands = text;
            Need(Call(vm, 102, 1) == 1 && state.ReadNativeValue(0x4c510197) == 1,
                "The scenario-player factory replaced a bound102 with a no-op.");
        }
        private static void NarrowPublication()
        {
            var source = new LovePlusProgressionState(); var state = Flags();
            var cancelled = new LovePlusRelationshipParameterTransaction(source);
            var cancelVm = Vm(source, state, 0, cancelled.CreateInputs(state, 0, 0));
            Call(cancelVm, 295, 10, 0); Call(cancelVm, 297, 2, 0); Call(cancelVm, 300, 0, 0);
            Need(source.Relationship(0).Tokimeki == 0 && source.Relationship(0).CharacterType == 3, "Cancelled work escaped private records.");
            var work = new LovePlusRelationshipParameterTransaction(source);
            var vm = Vm(source, state, 0, work.CreateInputs(state, 0, 0));
            Call(vm, 295, 10, 0); Call(vm, 297, 2, 0); Call(vm, 298, 0); Call(vm, 300, 0, 0);
            //An unapproved private field must not acquire publication rights.
            work.Friends(1).AddEvaluation(200);
            work.ValidateCommit(); work.Commit();
            Need(source.Relationship(0).Tokimeki == 12 && source.Relationship(0).EncounterCount == 1 &&
                source.Relationship(0).CharacterTypePoints[2] == 1 && source.Relationship(0).CharacterType == 0 &&
                source.Relationship(0).NativePersonality.pending == 0 && source.Relationship(1).EncounterCount == 0 && source.Relationship(1).Evaluation == 0,
                "Narrow publication lost command fields or copied unrelated private records.");
            var conflict = new LovePlusRelationshipParameterTransaction(source);
            vm = Vm(source, state, 0, conflict.CreateInputs(state, 0, 0)); Call(vm, 295, 2, 0);
            source.Relationship(0).SetTokimeki(99);
            try { conflict.ValidateCommit(); throw new Exception("Conflicting source was accepted."); }
            catch (InvalidOperationException) { checks++; }
            var invalid = new LovePlusRelationshipParameterTransaction(source);
            vm = Vm(source, state, 0, invalid.CreateInputs(state, 0, 0)); Call(vm, 300, 2, 0);
            invalid.Friends(0).NativePersonality.first_upper = 254;
            try { invalid.ValidateCommit(); throw new Exception("300 authorized an unrelated scalar bound."); }
            catch (InvalidOperationException) { checks++; }
            Need(source.Relationship(0).NativePersonality.first_upper == 255,
                "Rejected personality metadata partially published.");
        }
        private static void SaveAndProfile()
        {
            var source = new LovePlusProgressionState();
            Need(source.ProfileNativeDate == new DateTime(1900, 1, 1), "New Profile did not inherit initialized original null date.");
            var state = Flags(); var vm = Vm(source, state); Call(vm, 295, 9, 0); Call(vm, 300, 0, 0); Call(vm, 302, 2);
            var save = LovePlusSaveCodec.Capture(source, state, 0, DateTimeOffset.UnixEpoch);
            var disk = JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(save));
            var loaded = LovePlusSaveCodec.Restore(disk);
            Need(loaded.Progression.ProfileNativeDate == source.ProfileNativeDate && loaded.Progression.Relationship(0).Tokimeki == 9 &&
                loaded.Progression.Relationship(0).NativePersonality.pending == 0 && loaded.ScenarioState.CaptureSnapshot().encounter_log[0] == 2,
                "Actual save codec lost Friend state, Profile date or history.");
            Need(loaded.Progression.Relationship(0).PreviousTokimeki == null, "Native transient previous was invented on disk load.");
            disk.progression.profile_native_date = null; disk.progression.profile_confession_date = null;
            Need(LovePlusSaveCodec.Restore(disk).Progression.ProfileNativeDate == null, "Legacy unknown date was guessed.");
            disk.progression.profile_confession_date = new DateTime(2015, 6, 2).ToString("O");
            Need(LovePlusSaveCodec.Restore(disk).Progression.ProfileNativeDate == new DateTime(2015, 6, 2), "Known old confession source was not migrated.");
        }
        private static void ExistingFirstPerson()
        {
            var type = typeof(LoverScriptTextInitializationSmokeTest);
            type.GetField("Text", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null,
                LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes")));
            type.GetMethod("Commands", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            checks++;
        }
        private static uint Call(ScenarioRuntime vm, int native, params uint[] arguments)
        {
            Need(vm.Start(Program(native, arguments)) == ScenarioRuntimeStatus.Completed, "VM failed native=" + native + ": " + vm.Error);
            return vm.ReturnValue;
        }
        private static ScenarioObjectIr Program(int native, uint[] arguments)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 10 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                { op = "call_native", function_id = native, argument_count = arguments.Length, source_offsets = new[] { 10 },
                    arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index,
                        value = new ScenarioExpression { kind = "constant", value = new JValue(value) } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static void Need(bool value, string why) { checks++; if (!value) throw new InvalidOperationException(why); }
    }
}
