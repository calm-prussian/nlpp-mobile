using System;
using System.Reflection;
using LovePlus.Models;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class KissStateCommandSmokeTest
    {
        private const uint ChainTotal = 0xa5f67104;
        private const uint ForeverTotal = 0xa5f67105;

        public static void RunFromCommandLine()
        {
            foreach (var configure in new[] { false, true })
            {
                VerifyAbsentOwners(configure);
                VerifySharedControl(configure);
                VerifyCounters(configure);
            }
            VerifyCheekUnlock();
            Debug.Log("LOVEPLUS_KISS_STATE_COMMAND_OK");
            LegacyKissFinishSmokeTest.RunFromCommandLine();
            KissDontCountSmokeTest.RunFromCommandLine();
            RenewalShortKissSmokeTest.RunFromCommandLine();
            LegacySkinshipSessionSmokeTest.RunFromCommandLine();
            LoverDateSkinshipSessionSmokeTest.RunFromCommandLine();
            ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
        }

        private static void VerifyAbsentOwners(bool configure)
        {
            foreach (var process in new[]
            {
                null, new LovePlusLoverScriptProcessState(0),
                new LovePlusLoverScriptProcessState(0, new ManagerWithoutChild())
            })
            {
                var state = new ScenarioGameState();
                var runtime = Runtime(state, process, configure);
                var hasManager = process?.HasInteractionOwner == true;
                foreach (var id in new[] { 255, 261, 265, 267, 268, 269, 270, 279, 1161 })
                {
                    Check(runtime, id, hasManager ? 0u : 2u, 1, 2);
                    Check(runtime, id, 0);
                }
                foreach (var id in new[] { 239, 241, 243, 244, 245, 247, 248, 249, 250, 252, 254, 259, 260, 1041 })
                    Check(runtime, id, hasManager ? 0u : 2u, 1, 2);
                Check(runtime, 242, hasManager ? 1u : 2u, 1, 2);
                Check(runtime, 263, hasManager ? 1u : 0u, 0);
                Check(runtime, 263, 0);
                Check(runtime, 266, 1, 7);
                Check(runtime, 266, hasManager ? 0u : 2u, 7, 0);
                Check(runtime, 280, 0, 6);
                Check(runtime, 1161, 3, 1, 2, 3);
                if (!hasManager) Check(runtime, 275, 1, 99);
                else
                {
                    try { Execute(runtime, Call(275, 99)); }
                    catch (InvalidOperationException) when (runtime.Error is NotSupportedException) { }
                    Require(runtime.Error is NotSupportedException, "275 should identify the missing control child.");
                }
                Require(state.SnapshotNativeValues().Count == 0, "Missing interaction wrote a persistent value.");
            }
        }

        private static void VerifySharedControl(bool configure)
        {
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            var process = new LovePlusLoverScriptProcessState(2, control);
            var runtime = Runtime(state, process, configure);
            Check(runtime, 241, 1);
            Check(runtime, 244, 1, 1);
            Check(runtime, 245, 1);
            Check(runtime, 244, 1);
            Check(runtime, 245, 0);
            Set(control.OrdinaryReaction, "KissPhase", (byte)16);
            Check(runtime, 250, 16);
            Check(runtime, 255, 1);
            Check(runtime, 255, 1, 100);
            Check(runtime, 255, 1, uint.MaxValue - 9);
            Require(control.LegacyPoints.Reserve == 91 && state.SnapshotNativeValues().Count == 0, "255 did not apply signed reserve on the actual owner.");
            Set(control.OrdinaryReaction, "KissRefrain", (byte)3);
            Set(control.OrdinaryReaction, "KissFinishType", (byte)4);
            Check(runtime, 261, 3, 9);
            Check(runtime, 265, 4);
            Check(runtime, 275, 1);
            Check(runtime, 266, 0, 8, 0x101);
            Check(runtime, 266, 1, 98, 0x109, 1);
            Check(runtime, 275, 9);
            Check(runtime, 279, 1, 98, 0x106);
            Check(runtime, 280, 6, 99);
            Check(runtime, 279, 1);
            Check(runtime, 280, 0);
            Check(runtime, 270, 1, 99);
            var history = new LovePlusLoverScriptDateHistory(state);
            Require(history.TryReadClock(0, out var epoch) && epoch.year == 2000 && epoch.weekday == 6,
                "270 did not use the original absent-clock fallback.");
            for (var day = 11; day <= 16; day++)
            {
                runtime.BindScriptClock(new DateTime(2026, 9, day, 19, 20, 21, 152), 3);
                Check(runtime, 270, 1, 1);
            }
            for (var index = 0; index < 5; index++)
                Require(history.TryReadClock(index, out var clock) && clock.day == 16 - index && clock.weekday == 3 &&
                    clock.hour == 19 && clock.minute == 20 && clock.second == 21 && clock.millisecond == 152,
                    "270 lost a captured clock field or did not keep five records.");
        }

        private static void VerifyCounters(bool configure)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            foreach (var before in new[] { 0, 65529, 65530, 65534, 65535 })
            {
                var state = new ScenarioGameState();
                LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
                var runtime = Runtime(state, new LovePlusLoverScriptProcessState(2, control), configure);
                Set(control.OrdinaryReaction, "RefrainCount", (ushort)before);
                Set(control.OrdinaryReaction, "ForeverCount", (ushort)before);
                state.WriteNativeValue(ChainTotal, (uint)before);
                state.WriteNativeValue(ForeverTotal, (uint)before);
                Check(runtime, 268, 1, 2);
                Require(LovePlusLegacyKissPlayerState.TryRead(state, 4, out var marker) && marker == 0,
                    "268 changed the separate 267 daily marker.");
                Check(runtime, 267, 1, 99, 2);
                var expectedPlayer = Math.Min(65530, (before + 1) & 0xffff);
                var expectedScene = Math.Min(65535, before + 1);
                Require(LovePlusRenewalKissStatistics.TryReadChainTotals(state, out var chain, out var forever) &&
                    chain == expectedPlayer && forever == expectedPlayer, "267/268 violated u16 player wrapping or cap.");
                Require((ushort)Property("RefrainCount").GetValue(control.OrdinaryReaction) == expectedScene &&
                    (ushort)Property("ForeverCount").GetValue(control.OrdinaryReaction) == expectedScene,
                    "267/268 failed to saturate the shared scene counters.");
                Require(LovePlusLegacyKissPlayerState.TryRead(state, 4, out marker) && marker == 1,
                    "267 did not set the actual daily marker.");
            }

            var unknown = new ScenarioGameState();
            using var unknownControl = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            var unknownRuntime = Runtime(unknown, new LovePlusLoverScriptProcessState(0, unknownControl), configure);
            Check(unknownRuntime, 267, 1);
            Check(unknownRuntime, 268, 1);
            Require(!LovePlusRenewalKissStatistics.TryReadChainTotals(unknown, out _, out _) &&
                unknown.ReadNativeValue(0xa5f67106) == 1 && unknown.ReadNativeValue(0xa5f67107) == 1,
                "An old save's unknown totals were replaced by observed increments.");
        }

        private static void VerifyCheekUnlock()
        {
            var root = new GameObject("KissStateCommandSmokeTest");
            try
            {
                var state = new ScenarioGameState();
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                var face = new LovePlusNativeFaceColorState();
                sink.FaceColorUnlockRequested += face.UnlockStrength;
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(sink));
                foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 1, 2, 3 } })
                {
                    face.LockStrength(1, 500);
                    face.Tick(200);
                    var current = face.Current;
                    Check(runtime, 1162, (uint)args.Length, args);
                    Require(!face.Locked && face.Elapsed == 200 && face.Duration == 500 && face.Current == current &&
                        face.Target == 1 && state.SnapshotNativeValues().Count == 0,
                        "1162 changed the running transition or wrote a save key.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static ScenarioRuntime Runtime(ScenarioGameState state, LovePlusLoverScriptProcessState process, bool configure)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            if (configure) process?.Configure(commands);
            return new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
        }

        private static PropertyInfo Property(string name) =>
            typeof(LovePlusLegacyReactionState).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic);

        private static void Set(LovePlusLegacyReactionState state, string name, object value) => Property(name).SetValue(state, value);
        private static void Check(ScenarioRuntime runtime, int id, uint result, params uint[] args) =>
            Require(Execute(runtime, Call(id, args)) == result, "Native " + id + " returned a different value.");
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class ManagerWithoutChild : LovePlusLoverScriptProcessState.IInteractionOwner
        {
            public void SetSituation(uint situation) => throw new NotSupportedException();
            public void InitializeInterrupt() => throw new NotSupportedException();
            public void EnableInterrupt(bool? secondArgument) => throw new NotSupportedException();
            public void DisableInterrupt(bool specialExit) => throw new NotSupportedException();
            public uint ChangeSkinshipSituation(sbyte situation) => throw new NotSupportedException();
            public uint ReadKissBootMode() => throw new NotSupportedException();
            public int ReadModePoint(byte mode) => throw new NotSupportedException();
        }
    }
}
