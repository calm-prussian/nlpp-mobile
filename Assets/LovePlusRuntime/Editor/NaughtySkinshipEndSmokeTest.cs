#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class NaughtySkinshipEndSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifySlotRetirement();
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(Path.Combine("build", "LovePlusContent", "v1"),
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var scripts = new[] { "t912", "k912", "a912" };
            var sites = 0;
            for (var girl = 0; girl < scripts.Length; girl++)
            {
                var entry = catalog.RequireEntry("script/" + scripts[girl]);
                var scenario = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry, 0, 0);
                var state = new ScenarioGameState();
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var clock = new DateTime(2012, 4, 15, 12, 0, 0);
                var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14), clock, girl);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };

                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                Check(Execute(runtime, Call(864, 7, 9, 11)) == 3, "Missing interaction manager must preserve argc.");
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: new ManagerWithoutChild());
                Check(Execute(runtime, Call(864, 7, 9, 11)) == 0, "A manager without its shared child must return zero.");
                runtime.LoverScriptProcess = null;

                using var scheduled = new LovePlusLoverScheduledSkinshipSession(state, progression, progression.PlayerActive,
                    clock, calendar, () => 483, () => 0, _ => true);
                scheduled.Bind(commands, runtime);
                var child = scheduled.Control.OrdinaryReaction;
                child.Mode = 2;
                child.LastTouchPosition = -18;
                child.SkinshipSituation = -11;
                child.SkinshipPhase = 6;
                child.FirstControllerState = 91;
                child.SecondControllerState = 92;
                const uint staleNativeKey = 0xA5000000u + 864u * 65537u;
                state.WriteNativeValue(staleNativeKey, 7);
                foreach (var obj in scenario.Document.objects)
                {
                    var calls = obj.blocks.SelectMany(block => block.operations)
                        .Where(operation => operation.op == "call_native" && operation.function_id == 864).ToArray();
                    Check(calls.Length == (obj.index is 4 or 5 or 6 ? 5 : 0), scripts[girl] + " changed its expected 864 caller objects.");
                    foreach (var call in calls)
                    {
                        Check(call.argument_count == 0, "Formal 864 received an unexpected argument.");
                        var releases = new List<int>();
                        child.NaughtyTasks.BindFirst(new ReleaseAction(() => releases.Add(3)));
                        child.NaughtyTasks.BindSecond(new ReleaseAction(() => releases.Add(4)));
                        Check(Execute(runtime, call) == 1 && releases.SequenceEqual(new[] { 3, 4 }),
                            "Formal 864 did not release D3 then D4 from the real scheduled owner.");
                        Check(Execute(runtime, call) == 1 && releases.Count == 2 && child.Mode == 2 &&
                            child.LastTouchPosition == -18 && child.SkinshipSituation == -11 && child.SkinshipPhase == 6 &&
                            child.FirstControllerState == 91 && child.SecondControllerState == 92 &&
                            state.ReadNativeValue(staleNativeKey) == 7, "864 changed independent interaction state or rewrote a generic key.");
                        sites++;
                    }
                }
                scheduled.Dispose();
                Check(Execute(runtime, Call(864, 8, 9, 10)) == 3, "Retired scheduled manager was retained by 864.");
            }
            Check(sites == 45, "The three formal 912 scripts must expose all 45 calls.");
            Debug.Log("LOVEPLUS_NSKSP_END_OK formal_sites=" + sites + " owner_and_release_edges=pass");
        }

        private static void VerifySlotRetirement()
        {
            var slots = new LovePlusNaughtySkinshipTaskSlots();
            var calls = new List<int>();
            void MustBeOccupied(Action bind)
            {
                try { bind(); }
                catch (InvalidOperationException) { return; }
                throw new InvalidOperationException("A slot was cleared before its own release callback.");
            }

            var originalFailure = new InvalidOperationException("D3 release failed");
            var laterOwner = new ReleaseAction(() => calls.Add(7));
            slots.BindFirst(new ReleaseAction(() =>
            {
                MustBeOccupied(() => slots.BindFirst(laterOwner));
                MustBeOccupied(() => slots.BindSecond(laterOwner));
                slots.Retire();
                calls.Add(3);
                throw originalFailure;
            }));
            slots.BindSecond(new ReleaseAction(() =>
            {
                MustBeOccupied(() => slots.BindSecond(laterOwner));
                slots.BindFirst(laterOwner);
                calls.Add(4);
            }));
            var failed = false;
            try { slots.Retire(); }
            catch (InvalidOperationException error) when (ReferenceEquals(error, originalFailure)) { failed = true; }
            Check(failed && calls.SequenceEqual(new[] { 3, 4 }), "An exception in the first slot skipped or repeated a release.");
            slots.Retire();
            slots.Retire();
            Check(calls.SequenceEqual(new[] { 3, 4, 7 }), "Retirement damaged the next task bound to a cleared slot.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class ReleaseAction : IDisposable
        {
            private readonly Action release;
            public ReleaseAction(Action release) => this.release = release;
            public void Dispose() => release();
        }

        private sealed class ManagerWithoutChild : LovePlusLoverScriptProcessState.IInteractionOwner
        {
            public void SetSituation(uint value) { }
            public void InitializeInterrupt() { }
            public void EnableInterrupt(bool? value) { }
            public void DisableInterrupt(bool value) { }
            public uint ChangeSkinshipSituation(sbyte value) => 0;
            public uint ReadKissBootMode() => 0;
            public int ReadModePoint(byte value) => 0;
        }
    }
}
#endif
