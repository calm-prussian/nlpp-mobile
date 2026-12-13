using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScheduledSkinshipSessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/kiss_completion_native.json"));
            var clock = new DateTime(2026, 10, 27, 18, 30, 45, 123);
            foreach (var row in fixture["rows"])
            {
                var state = new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                var archive = new LovePlusLoverDateArchiveHistory(state);
                if ((bool)row["history"]) archive.InitializeNewSave();
                state.WriteNativeValue(LovePlusLoverStatisticsState.ContactDaysKey, 10);
                state.WriteNativeValue(LovePlusLegacyKissPlayerState.FirstKey + 1, 10);
                state.WriteNativeValue(0xa5f6710e, 7); state.WriteNativeValue(0xa5f6710f, 8);
                var active = LovePlusPlayerActiveState.Restore(new LovePlusPlayerActiveSnapshot
                    { base_maximum = 30, daily_bonus = 3 });
                LovePlusRenewalKissCompletion.Record(state, (bool)row["player"] ? active : null,
                    (int)row["background"], (byte)row["kind"], clock, (int)row["replay"] != 0);
                var expected = row["expected"];
                Require(active.DailyBonus == (int)expected["daily_bonus"] && active.DailyFlags == (uint)expected["daily_flags"], "Active daily bonus differs from original ARM.");
                Require(LovePlusCallingNameKissCounters.TryRead(state, out var area, out var kind) &&
                    area == (ushort)expected["calling_name"][0] && kind == (ushort)expected["calling_name"][1], "Calling-name counters differ.");
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.ContactDaysKey) == (uint)expected["contact_days"] &&
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ContactOccurredKey) == (uint)expected["contact_occurred"], "Contact scalar projection differs.");
                Require(LovePlusLegacyKissPlayerState.TryRead(state, 0, out var days) && days == (uint)expected["contact_days"] &&
                    LovePlusLegacyKissPlayerState.TryRead(state, 1, out var occurred) && occurred == (uint)expected["contact_occurred"], "Legacy player scalar projection differs.");
                var index = (int)row["index"];
                if (index >= 0) Require(state.ReadNativeValue(LovePlusLoverStatisticsState.ContactKey + (uint)index) ==
                    (uint)expected["spot_count"], "Contact spot mapping differs.");
                Require(archive.IsAvailable == (bool)row["history"], "Missing history was fabricated.");
                if (archive.IsAvailable) Require(archive.CountRecent(1, clock, 1) == ((int)row["replay"] == 0 ? 1 : 0), "Replay/archive owner guard differs.");
            }

            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var game = new ScenarioGameState();
            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14), new DateTime(2012, 4, 9), 0);
            using (var session = new LovePlusLoverScheduledSkinshipSession(game, progression, progression.PlayerActive, clock, calendar, () => 483, () => 4, null))
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(game, commands);
                session.Bind(commands, runtime);
                Require(runtime.LoverDateStageContext == null && ReferenceEquals(runtime.LoverScriptProcess, session.Process) &&
                    runtime.ScriptClockHour == 18 && session.Control.ReadKissBootMode() == 1, "Scheduled scene fabricated DatePlay or lost clock.");
                var context = session.Host.CaptureOrdinaryContext();
                Require(context.PersonEyeLevel == 0 && context.SpecialSpot && context.ConditionFlags == 4, "Scheduled environment did not use its actual scene inputs.");
                progression.LoverMode.SetLegacyRelationship40(1);
                session.Control.OrdinaryReaction.TemporaryRelationshipChange = 1;
                Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1090, 0)) == 1,
                    "1090 lost the original parameter count.");
                Require(progression.LoverMode.SharedByte40 == 0 && session.Control.OrdinaryReaction.TemporaryRelationshipChange == 0 &&
                    session.Control.OrdinaryReaction.PreviousRelationshipChange == 1, "Non-Date relationship cleanup differs.");
                VerifyInteractionLock(runtime, session.Process);
                VerifyOptionalInteractionChildren(commands, runtime, session.Control);
                VerifyLegacyInterruptRestoration(runtime, session);
                foreach (var kind in new uint[] { 0, 3, 20, 23 })
                {
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(279, kind));
                    Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(280)) == kind, "Scheduled event kind was hardcoded.");
                }
                foreach (var row in JObject.Parse(File.ReadAllText("tools/data/legacy_approach_native.json"))["rows"])
                {
                    if ((int)row["depth"] != 3 || row["record_girl"].Type == JTokenType.Null ||
                        (int)row["record_girl"] != 0 || (int)row["replay"] != 0) continue;
                    session.Control.OrdinaryReaction.ApproachType = 90;
                    var result = LoverDateScriptSmokeTest.Execute(runtime,
                        LoverDateScriptSmokeTest.Call(266, row["arguments"].ToObject<uint[]>()));
                    Require(result == (uint)row["result"] && session.Control.OrdinaryReaction.ApproachType ==
                        (byte)row["approach"], "Scheduled approach command differs from original ARM.");
                }
                VerifyScheduledFeelingWriter(progression, runtime);
                var rejected = false;
                try { session.Bind(commands, new ScenarioRuntime(new ScenarioGameState(), commands)); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Another transaction stole the scheduled interaction.");
                VerifySeasonalSpotChoices(session, commands, runtime);
                Require(runtime.LoverScriptProcess == null, "Disposed scheduled scene retained its process binding.");
            }
            SkinshipModePointCommandSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SCHEDULED_SKINSHIP_SESSION_OK: 112 ARM completion cases, original non-Date boot/context/cleanup, transaction isolation and disposal");
        }

        private static void VerifyLegacyInterruptRestoration(ScenarioRuntime runtime, LovePlusLoverScheduledSkinshipSession scene)
        {
            scene.Process.SetSituation(0);
            scene.Process.SetInterrupt(new uint[] { 0 });
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 483, 483);
            var calls = new[]
            {
                LoverDateScriptSmokeTest.Call(523, 1), LoverDateScriptSmokeTest.Call(254),
                LoverDateScriptSmokeTest.Call(242), LoverDateScriptSmokeTest.Call(254),
                LoverDateScriptSmokeTest.Call(523, 1), LoverDateScriptSmokeTest.Call(239, 7)
            };
            var seen = 0;
            var initialized = 0;
            scene.Host.InterruptChanged += CountEnable;
            runtime.NativeCommandExecuted += OnCommand;
            try
            {
                Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(calls)) == ScenarioRuntimeStatus.Completed &&
                    seen == calls.Length, "Legacy ordinary input sequence failed: " + runtime.Error);
            }
            finally
            {
                runtime.NativeCommandExecuted -= OnCommand;
                scene.Host.InterruptChanged -= CountEnable;
            }

            void CountEnable(bool enabled) { if (enabled) initialized++; }
            void OnCommand(NativeCommandContext context, ScenarioCommandResult result)
            {
                var reaction = scene.Control.OrdinaryReaction;
                var expectedArmed = seen is 0 or 1 or 4;
                var expectedCount = seen == 0 ? 1 : seen < 4 ? 2 : 3;
                var expectedValue = context.Operation.function_id == 254 ? 0u : 1u;
                Require(scene.Process.Interrupt == (expectedArmed ? 1 : 0) && initialized == expectedCount &&
                    result.ReturnValue == expectedValue, $"Ordinary interrupt step {seen}: return={result.ReturnValue}, " +
                    $"flag={scene.Process.Interrupt}, initializations={initialized}.");
                if (seen == 0)
                {
                    reaction.Level14 = 7;
                    reaction.ReserveBoost50 = false;
                }
                if (seen == 1)
                    Require(reaction.Level14 == 0 && reaction.ReserveBoost50 && scene.Host.InterruptEnabled,
                        "254 did not restore ordinary input and SpotMood without D6.");
                seen++;
            }
        }
        private static void VerifyInteractionLock(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process)
        {
            var operations = new[]
            {
                LoverDateScriptSmokeTest.Call(1164, 0), LoverDateScriptSmokeTest.Call(1164, 1),
                LoverDateScriptSmokeTest.Call(55, 55), LoverDateScriptSmokeTest.Call(1164, 0, 0),
                LoverDateScriptSmokeTest.Call(1164, 0), LoverDateScriptSmokeTest.Call(55, 55)
            };
            var step = 0;
            process.ConsumeInterrupt();
            runtime.NativeCommandExecuted += OnCommand;
            try
            {
                var root = new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main", operations = operations,
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                        },
                        terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } }
                    } }
                };
                Require(runtime.Start(root) == ScenarioRuntimeStatus.Completed && step == operations.Length,
                    "Actual VM did not complete the interaction lock sequence: " + runtime.Error);
            }
            finally { runtime.NativeCommandExecuted -= OnCommand; }

            void OnCommand(NativeCommandContext context, ScenarioCommandResult result)
            {
                if (context.Operation.function_id == 1164)
                    Require(result.ReturnValue == (uint)context.Arguments.Count, "1164 lost its parameter count.");
                Require(process.InterruptConsumed == (step > 0 && step < 5), "Interaction consumed latch did not follow the original root/background rules.");
                Require(process.RepeatInterrupt == (step >= 1 && step <= 3), "Interaction lock changed on a background or wrong-arity call.");
                if (step++ == 0) process.ConsumeInterrupt();
            }
        }
        private static void VerifyOptionalInteractionChildren(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverSkinshipControlOwner control)
        {
            uint Run(int id, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
            Require(Run(228) == 0 && Run(228, 0) == 1, "228 did not distinguish missing arguments and an absent resource child.");
            var calls = 0;
            Require(Run(1163, 0, 2) == 0, "1163 attempted to present without the actual input child.");
            control.BindStarEffect((context, variant, sound) =>
            {
                Require(ReferenceEquals(context.Runtime, runtime) && variant == 2 && !sound,
                    "The actual 912 star request lost its child, signed variant or muted flag.");
                calls++;
                return 1;
            });
            Require(Run(1163, 0, 2) == 1 && calls == 1, "The current star child did not receive one request.");

            using var resources = new LovePlusLegacySkinshipResources(new LegacySkinshipSessionSmokeTest.ResourceHost());
            resources.Bind(runtime, commands, _ => 0);
            Require(Run(228, 0) == 0, "228 treated an allocated but unready data child as absent.");
            resources.CommitCharacter(0, 0);
            Require(Run(228, 0) == 1, "228 did not observe the real three-group resource load.");
        }
        private static void VerifyScheduledFeelingWriter(LovePlusProgressionState progression, ScenarioRuntime runtime)
        {
            uint Run(params uint[] arguments) => LoverDateScriptSmokeTest.Execute(runtime,
                LoverDateScriptSmokeTest.Call(89, arguments));
            var lover = progression.LoverMode;
            var friend = progression.Relationship(1);
            var friendFeeling = friend.Feeling;
            lover.ApplyClockFeeling(160);
            Require(Run(100) == 1 && lover.Feeling == 160 && Run(3, 100, 0) == 3 &&
                lover.Feeling == 255 && lover.PreviousFeeling == 160, "Scheduled native89 lost arity or the selected Lover record.");
            Require(Run(0x10064, 1) == 2 && friend.Feeling == Math.Min(255, friendFeeling + 100) && lover.Feeling == 255,
                "Scheduled native89 sent another girl's signed delta to the Lover record.");
            lover.ApplyClockFeeling(0);
            Require(Run(0xffff, 0) == 2 && lover.Feeling == 0 && lover.PreviousFeeling == 0 &&
                Run(100, 0x10000) == 2 && lover.PreviousFeeling == 0,
                "Scheduled native89 lost the original signed setter clamp or accepted an invalid selector.");
        }

        private static void VerifySeasonalSpotChoices(LovePlusLoverScheduledSkinshipSession session,
            NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            var writes = new List<(int, string)>();
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            session.Process.ConfigureSeasonalSpotChoices(commands, (slot, value) => writes.Add((slot, value)), text);
            session.GuardSceneCommands(commands, 1098, 1099, 1100, 1101);
            uint Run(uint command, params uint[] arguments) => LoverDateScriptSmokeTest.Execute(runtime,
                LoverDateScriptSmokeTest.Call((int)command, arguments));

            Require(Run(1100) == 0 && Run(1098, 4, 9) == 2 &&
                Run(1099, 0x101c9) == 1 && Run(1099, 0x1d0) == 1 && Run(1099, 0x1cf) == 1 &&
                Run(1099, 0x1ca) == 1 && Run(1100, 7, 8) == 3 &&
                writes.Count == 3 && writes[0] == (24, text.Resolve(0xb201, 0x1a)) &&
                writes[1] == (25, text.Resolve(0xb201, 0x1d)) && writes[2] == (26, text.Resolve(0xb201, 0x1e)),
                "Seasonal candidates did not preserve ordered signed IDs, arity and three text slots.");

            writes.Clear();
            Require(Run(1101, 2) == 0x1d0 && Run(1100) == 2 && writes.Count == 3 &&
                writes[0] == (43, text.Resolve(0xb201, 0x1d)) && writes[1] == (24, text.Resolve(0xb201, 0x1a)) &&
                writes[2] == (25, text.Resolve(0xb201, 0x1e)), "Seasonal choice failed to compact and label the retained entries.");
            writes.Clear();
            Require(Run(1101, 1, 2) == 0 && writes.Count == 0 && Run(1101, 0x10001) == uint.MaxValue &&
                writes.Count == 2 && Run(1100) == 2 && Run(1098) == 0 && writes.Count == 2 &&
                Run(1100) == 0 && Run(1099, 0xfffe) == 1 && Run(1101, 1) == 0xfffffffe && writes.Count == 2,
                "Seasonal invalid choice, reset or signed result differs from the original.");

            session.Dispose();
            var rejected = false;
            try { Run(1099, 0x1c9); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected && writes.Count == 2, "Retired seasonal process still published text.");
            Debug.Log("LOVEPLUS_ENOSHIMA_SPOT_CHOICES_OK");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
