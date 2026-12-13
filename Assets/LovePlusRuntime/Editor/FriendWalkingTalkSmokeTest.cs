using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendWalkingTalkSmokeTest
    {
        private static readonly ulong[] Wrappers = { 0x1403a70000010000UL, 0x0b03a70000010000UL, 0x0103a70000010000UL };
        private static readonly ulong[] Preselectors = { 0x1403ac0000010000UL, 0x0b03ac0000010000UL, 0x0103ac0000010000UL };

        public static void RunFromCommandLine() =>
            Debug.Log("LOVEPLUS_FRIEND_WALKING_OK checks=" + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string repository)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(repository,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var catalogPath = Path.Combine(repository, "build", "LovePlusContent", "v1");
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(catalogPath,
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            Need(scan.Status == LovePlusContentScanStatus.Available, "Original script packages are unavailable.");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var checks = 0;
            for (var girl = 0; girl < Wrappers.Length; girl++)
            {
                var fallback = LovePlusLoverCallingTalkResolver.Fallback("walking", girl);
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, fallback);
                Need(route.ScenarioObject.index == 48 && route.Entry.script.EndsWith("025", StringComparison.Ordinal),
                    "Walking fallback does not resolve to original 025/object48.");

                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                var session = NewSession(progression, state, database);
                var calls = new List<ulong>();
                var observed = new List<(long, uint)>();
                FriendModeHeadlessReplaySmokeTest.RunRoute(Wrappers[girl], state, progression, scan, catalog, 0, 0,
                    observeRuntime: runtime =>
                    {
                        runtime.BindScriptInputs(new DateTime(2014, 6, 10, 8, 0, 0), session.StoryMode.Profile);
                        session.BindFriendTalk(runtime);
                        runtime.NativeCommandExecuted += (context, result) =>
                        {
                            var native = context.Operation.function_id;
                            if (native == 315 || native == 316) observed.Add((native, result.ReturnValue));
                        };
                        runtime.ScriptCallStarted += (operation, target) =>
                        {
                            if (target.index == 48) calls.Add(((ulong)operation.target_route_high << 32) | operation.target_route_low);
                        };
                    });
                Need(observed.SequenceEqual(new[] { (315L, 1u), (316L, 0u) }) &&
                    calls.Count == 1 && calls[0] == fallback, "Original 935 must execute exactly one 025 fallback.");

                var preselector = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, Preselectors[girl]);
                var nativeCalls = preselector.ScenarioObject.blocks.SelectMany(block => block.operations)
                    .Where(op => op.op == "call_native" && (op.function_id == 315 || op.function_id == 316)).ToArray();
                var preselectorRuntime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
                preselectorRuntime.BindScriptInputs(new DateTime(2014, 6, 10, 8, 0, 0), session.StoryMode.Profile);
                session.BindFriendTalk(preselectorRuntime);
                Need(nativeCalls.Length == 1 && nativeCalls[0].function_id == 315 &&
                    (uint)nativeCalls[0].arguments.Single().value.value == (uint)girl &&
                    Execute(preselectorRuntime, nativeCalls[0]) == 1,
                    "Original 940 preselects the heroine once without invoking 316.");
                checks += 3;
            }

            return checks + VerifyComponents(database);
        }

        public static int VerifyComponents(LovePlusFriendConditionDatabase database)
        {
            var candidateProgress = new LovePlusProgressionState(day: 20);
            var candidateState = new ScenarioGameState();
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            candidateState.WriteBitFlag(0x94000002u, 1);
            candidateProgress.Relationship(0).SetNativeCandidateScores(100, 0);
            candidateProgress.Relationship(0).AddFeeling(255);
            candidateState.WriteBitFlag(0x9400058eu, 1);
            candidateState.WriteBitFlag(0x94000595u, 1);
            candidateState.WriteBitFlag(0x940005b9u, 1);
            var candidate = resolver.CreateWalkingTalkSearch(candidateProgress, candidateState, 1, 0, 0,
                new[] { 3, 3, 3, 3 })(0);
            Need(candidate == 0x14001c0000040000UL, "The original 028 candidate must beat the 025 fallback.");
            return 1 + VerifyBoundaries(database) + VerifySeparateCaches(database);
        }

        private static LovePlusStoryModeSession NewSession(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusFriendConditionDatabase database)
        {
            var session = new LovePlusStoryModeSession(progression, state, new LovePlusStoryModeState(),
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(1);
            session.CommitCandidate(0, 0);
            return session;
        }

        private static int VerifyBoundaries(LovePlusFriendConditionDatabase database)
        {
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            var session = NewSession(progression, state, database);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            runtime.BindScriptInputs(new DateTime(2014, 6, 10, 8, 0, 0), session.StoryMode.Profile);
            session.BindFriendTalk(runtime);
            var before = state.CaptureRandomState();
            Need(Execute(runtime, LoverDateScriptSmokeTest.Call(315, 99, uint.MaxValue)) == 2 &&
                Execute(runtime, LoverDateScriptSmokeTest.Call(316, 91)) == 1 &&
                state.CaptureRandomState().SequenceEqual(before),
                "Invalid 315 must consume no RNG and retain full arity.");

            progression.Relationship(0).AddFeeling(255);
            var operations = new[]
            {
                LoverDateScriptSmokeTest.Call(657, 19),
                LoverDateScriptSmokeTest.Call(341, 0, 0),
                LoverDateScriptSmokeTest.Call(657, 20),
                LoverDateScriptSmokeTest.Call(341, 0, 0)
            };
            var results = new List<uint>();
            runtime.NativeCommandExecuted += (command, result) =>
            {
                if (command.Operation.function_id == 341) results.Add(result.ReturnValue);
            };
            Need(runtime.Start(Script(operations)) == ScenarioRuntimeStatus.Completed &&
                results.SequenceEqual(new[] { 1u, 0u }) && state.CaptureRandomState().SequenceEqual(before),
                "341 must use Process+2a0 before consulting the flags, preserving shared RNG on forced draws.");
            state.WriteBitFlag(0x04000014u, 1);
            LovePlusRelationshipParameterCommands.Bind(runtime, new LovePlusRelationshipParameterCommands.Inputs
            {
                RelationshipPresent = false
            });
            Need(Execute(runtime, LoverDateScriptSmokeTest.Call(341, 0, 65)) == 0 &&
                state.CaptureRandomState().SequenceEqual(before),
                "The original missing Relationship exits before RNG and selector flag even with a bit set.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(runtime.Start(Script(new[] { LoverDateScriptSmokeTest.Call(316) })) ==
                ScenarioRuntimeStatus.Faulted, "A replaced process must not use the walking cache.");
            return 4;
        }

        private static int VerifySeparateCaches(LovePlusFriendConditionDatabase database)
        {
            const ulong shortTalk = 0x1400170028040000UL;
            var walking = LovePlusLoverCallingTalkResolver.Fallback("walking", 0);
            var catalog = new ScenarioScriptCatalog().Add(Child(shortTalk)).Add(Child(walking));
            var state = new ScenarioGameState();
            var session = NewSession(new LovePlusProgressionState(), state, database);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands, scriptResolver: catalog);
            runtime.BindScriptInputs(new DateTime(2014, 6, 10, 8, 0, 0), session.StoryMode.Profile);
            session.BindFriendTalk(runtime);
            runtime.ExecutionStarted += (_, _, _) => runtime.CommandTalkScriptToken = shortTalk;
            var observed = new List<(long, uint, ulong)>();
            runtime.NativeCommandExecuted += (command, result) => observed.Add(
                (command.Operation.function_id, result.ReturnValue, result.ScriptCallToken));
            var operations = new[]
            {
                LoverDateScriptSmokeTest.Call(315, uint.MaxValue, 0),
                LoverDateScriptSmokeTest.Call(315),
                LoverDateScriptSmokeTest.Call(305, 99),
                LoverDateScriptSmokeTest.Call(306, 11),
                LoverDateScriptSmokeTest.Call(316, 22, 33)
            };
            Need(runtime.Start(Script(operations)) == ScenarioRuntimeStatus.Completed &&
                observed.SequenceEqual(new[] { (315L, 2u, 0UL), (315L, 0u, 0UL),
                    (305L, 0u, 0UL), (306L, 1u, shortTalk), (316L, 2u, walking) }),
                "Walking selection keeps its own token, survives zero-arity query and preserves caller arity.");

            var replay = new ScenarioRuntime(new ScenarioGameState(), commands, scriptResolver: catalog)
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(1),
                CommandTalkSearch = () => throw new InvalidOperationException("Replay must never run live selection.")
            };
            replay.ExecutionStarted += (_, _, _) => replay.CommandTalkScriptToken = shortTalk;
            Need(Execute(replay, LoverDateScriptSmokeTest.Call(304, 99, 11)) == 2 &&
                replay.CommandTalkScriptToken == shortTalk,
                "Replay1 without an archive publication keeps the previous command-talk token.");
            return 2;
        }

        private static ScenarioObjectIr Child(ulong token)
        {
            var child = Script(Array.Empty<ScenarioOperation>());
            child.route = new ScenarioDispatchRoute
            {
                dispatch_route_high = (uint)(token >> 32),
                dispatch_route_low = (uint)token
            };
            return child;
        }

        private static uint Execute(ScenarioRuntime runtime, ScenarioOperation operation) =>
            LoverDateScriptSmokeTest.Execute(runtime, operation);

        private static ScenarioObjectIr Script(ScenarioOperation[] operations)
        {
            for (var i = 0; i < operations.Length; i++)
                operations[i].source_offsets = new[] { i * 2, i * 2 + 1 };
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "main", operations = operations,
                        state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = zero }
                    }
                }
            };
        }

        private static void Need(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException(detail);
        }
    }
}
