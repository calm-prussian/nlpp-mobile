using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRelationshipFoodFromCommandLine()
        {
            VerifyRelationshipAbilityBody();
            VerifyRelationshipDiaryApply();
            foreach (var girl in Enumerable.Range(0, 3)) VerifyRelationshipFoodArchive(girl);
            VerifyFoodResultBinding();
            FoodInputDispatchSmokeTest.RunFromCommandLine();
            FoodFaceWaitSmokeTest.RunFromCommandLine();
            RunHomeContextFromCommandLine(); //Existing full regression chain exits last.
        }

        private static int AbilityAxis(uint id, int girl) => id == 376 ? new[] { 1, 0, 3 }[girl] : new[] { 2, 3, 1 }[girl];
        private static void RemoveAbilities(ScenarioGameState state)
        {
            var image = state.CaptureSnapshot();
            var keys = Enumerable.Range(0, 4).Select(i => LovePlusNativeStateKeys.PlayerAbility((uint)i)).ToArray();
            image.native_values = image.native_values.Where(v => !keys.Contains(v.id)).ToArray();
            state.RestoreSnapshot(image);
        }

        private static void VerifyRelationshipAbilityBody()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_relationship_ability_native.json")); var count = 0;
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            foreach (var row in proof["thresholds"].Concat(proof["widths"]))
            {
                var id = (uint)row["native"]; var girl = unchecked((int)(uint)row["girl"]); var character = unchecked((int)(uint)row["character"]);
                var feeling = row["feeling"] == null ? 255 : (int)row["feeling"];
                var raw = row["ability_word"] == null ? 255u : (uint)row["ability_word"];
                var reads = 0;
                Need(LovePlusLoverRelationshipAbilityQueries.Evaluate(id, girl, character, feeling, axis =>
                {
                    reads++; Need(axis == AbilityAxis(id, girl), "Wrong original ability axis."); return raw;
                }) == (uint)row["result"], "376/377 threshold, full identity/type or signed ability differs from original ARM.");
                Need(reads == (girl >= 0 && girl < 3 && LovePlusGirlFeelingRules.Level(character, feeling) >= 3 ? 1 : 0),
                    "Relationship gate eagerly read an unused ability.");
                if (girl >= 0 && girl < 3 && character >= 0 && character < 4 && feeling >= 0 && feeling <= 255)
                {
                    var image = progression.LoverMode.CaptureSnapshot(); image.girl_id = girl;
                    image.shared.character_type = character; image.feeling = feeling;
                    var lover = LovePlusLoverModeState.FromSnapshot(image);
                    var state = new ScenarioGameState(); var axis = AbilityAxis(id, girl);
                    if (reads != 0) state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), raw);
                    var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    Need(LovePlusLoverRelationshipAbilityQueries.Read(id, state, lover) == (uint)row["result"] &&
                        before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Relationship read changed partial abilities/RNG or saturated the raw word.");
                }
                count++;
            }
            Debug.Log("LOVEPLUS_RELATIONSHIP_ABILITY_NATIVE_OK rows=" + count + " signed16/fullword/lazy-selected-axis/no-RNG");
        }

        private static void VerifyRelationshipDiaryApply()
        {
            var count = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var target in Enumerable.Range(0, 3))
            foreach (var id in new uint[] { 376, 377 })
            {
                //Bounded producer/capture/apply component, not a natural seasonal unlock.
                var recorded = new LovePlusProgressionState(); var state = new ScenarioGameState();
                recorded.LoverMode.CompleteConfession(girl, recorded.Relationship((uint)girl), recorded.Calendar.OriginalDate);
                recorded.OpeningProfile.SetRoomStyle((uint)girl);
                var abilities = new LovePlusPlayerAbilityState(state); abilities.InitializeOriginalDefaults();
                abilities.Add(AbilityAxis(id, girl), 160); recorded.LoverMode.ApplyDateFeelingLevel(3);
                var current = new LovePlusProgressionState(); var currentState = new ScenarioGameState();
                current.LoverMode.CompleteConfession(target, current.Relationship((uint)target), current.Calendar.OriginalDate);
                current.LoverMode.ApplyDateFeelingLevel(0); new LovePlusPlayerAbilityState(currentState).InitializeOriginalDefaults();
                var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 2);
                var clock = LovePlusLoverArchiveSummaryState.EncodeClock(new DateTime(2026, 11, 1, 12, 34, 56));
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(clock, clock, 10, 0, 0x02000000,
                    LovePlusLoverDiaryContextSnapshot.Capture(profile, recorded, state));
                var before = Fingerprint(currentState, current); var source = Fingerprint(state, recorded);
                using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, currentState, current, profile))
                {
                    Need(context.Progression.LoverMode.GirlId == girl &&
                        LovePlusLoverRelationshipAbilityQueries.Read(id, context.State, context.Progression.LoverMode) == 1,
                        "Query used current identity/feeling/abilities instead of the actual applied summary.");
                }
                Need(before == Fingerprint(currentState, current) && source == Fingerprint(state, recorded),
                    "DiaryApply query changed source/current profile, wallet, relationship or RNG."); count++;
            }
            Debug.Log("LOVEPLUS_RELATIONSHIP_ABILITY_DIARY_APPLY_OK cases=" + count + " producer/capture/applied-owner/current-isolation");
        }

        private static void VerifyRelationshipFoodArchive(int girl)
        {
            var count = 0;
            foreach (var id in new uint[] { 376, 377, 544, 552, 557 })
            foreach (var prefetch in new byte[] { 0, 1 })
            foreach (var high in new[] { false, true })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0xffffffff }, new uint[] { 7, 19, 23 } })
            {
                var raw = id < 400 ? (high ? 1u : 0u) : (uint)args.Length;
                var saved = raw == 0 ? 1u : 0u;
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                if (prefetch == 0) writer.RecordQuery(id, saved);
                else for (var i = 0; i < 9; i++) archive.AppendWord((ushort)(i + 1));
                var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                {
                    var state = fixture.Session.State; var lover = fixture.Session.Progression.LoverMode;
                    lover.ApplyDateFeelingLevel(high ? 3u : 2u); RemoveAbilities(state);
                    if (id < 400 && high) state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)AbilityAxis(id, girl)), 168);
                    var commands = Commands(); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    var before = Fingerprint(state, fixture.Session.Progression);
                    Need(vm.Start(Object(RootToken, new[] { Call((int)id, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? saved : raw), "Real relationship/Food dispatcher did not precede the archive callback.");
                    Need(before == Fingerprint(state, fixture.Session.Progression), "Query changed private history, input owner or RNG.");
                    fixture.Session.Complete(vm);
                    var late = new ScenarioRuntime(state, commands) { LoverScriptProcess = fixture.Session.Process };
                    Need(late.Start(Object(RootToken, new[] { Call((int)id, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Retired query accepted a late/foreign VM.");
                }
                Need(original == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Query changed source archive words/cursors."); count++;
            }
            foreach (var id in new uint[] { 376, 377, 533 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0); writer.RecordQuery(376, 0xabcd1234);
                using (var fixture = Fixture.Create(girl, archive, root, 0))
                {
                    fixture.Session.Progression.LoverMode.ApplyDateFeelingLevel(3); RemoveAbilities(fixture.Session.State);
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                    var status = vm.Start(Object(RootToken, new[] { Call((int)id, 0) }, Result(0)));
                    Need(status == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is NotSupportedException && before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                        "Missing ability/unbound native=" + id + " status=" + status + " error=" + vm.Error +
                        " stateUnchanged=" + (before == Fingerprint(fixture.Session.State, fixture.Session.Progression)));
                    ushort first = 0;
                    Need(fixture.Reader.ReadWord(ref first) && first == 0x1234, "Failed body consumed archived words before reporting unknown input.");
                }
            }
            Debug.Log("LOVEPLUS_RELATIONSHIP_FOOD_REPLAY_OK girl=" + girl + " cases=" + count + " body-before-archive/prefetch/strict533/missing/cursor/retired/source");
        }

        private static void VerifyFoodResultBinding()
        {
            ulong clock = 0;
            using (var input = new LovePlusFoodInputSession(() => clock))
            {
                var commands = Commands(); input.Configure(commands); var state = new ScenarioGameState();
                Func<uint, uint[], uint> run = (id, args) =>
                {
                    var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    Need(vm.Start(Object(RootToken, new[] { Call((int)id, 0, args) }, Result(0))) == ScenarioRuntimeStatus.Completed,
                        "Shared Food query binding failed synchronously."); return vm.ReturnValue;
                };
                foreach (var id in new uint[] { 544, 552, 557 }) Need(run(id, new uint[] { 7, 19 }) == 2, "Absent task did not return argc.");
                input.Execute(533, Array.Empty<uint>());
                Need(run(544, Array.Empty<uint>()) == 0 && run(552, Array.Empty<uint>()) == 0 && run(557, Array.Empty<uint>()) == 1,
                    "533 initialized the wrong result fields.");
                input.Execute(550, new uint[] { 2000 }); input.AdvanceTouch(true, true, 0, 0);
                Need(run(552, Array.Empty<uint>()) == 0, "Food press fabricated accepted-drop success.");
                input.AdvanceTouch(false, false, 0, 0);
                Need(run(552, Array.Empty<uint>()) == 1 && run(544, Array.Empty<uint>()) == 0, "Real drag callback did not publish552 or fabricated544.");
                input.Execute(556, Array.Empty<uint>());
                Need(run(552, Array.Empty<uint>()) == 0 && run(557, Array.Empty<uint>()) == 1, "556 cleared HandTool or retained MeResult.");
                input.Execute(535, Array.Empty<uint>());
                Need(run(557, new uint[] { 7 }) == 1 && input.CaptureValues().Count == 0, "535 retained task values.");
                input.Dispose();
                var late = new ScenarioRuntime(state, commands);
                Need(late.Start(Object(RootToken, new[] { Call(557, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    late.Error is ObjectDisposedException, "Disposed Food owner accepted a late query.");
            }
            Debug.Log("LOVEPLUS_FOOD_RESULT_BINDING_OK shared-live/actual-drag/absent-argc/533-556-535/disposed/no-face-success");
        }
    }
}
