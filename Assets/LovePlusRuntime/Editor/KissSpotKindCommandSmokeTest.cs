using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class KissSpotKindCommandSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("build/kiss-spot-kind-native-20261112/evidence.json"));
            Need((string)proof["schema"] == "loveplus-kiss-spot-kind-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Wrong original native272 evidence.");
            var runs = proof["domain"]["runs"].Select(r => r.Values<int>().ToArray()).ToArray();
            var cursor = -32768;
            foreach (var row in runs)
            {
                Need(row.Length == 6 && row[0] == cursor && row[1] >= row[0], "Original272 domain is incomplete.");
                for (var raw = row[0]; raw <= row[1]; raw++)
                    for (uint selector = 0; selector < 4; selector++)
                        Need(LovePlusKissSpotKindCommands.Resolve(raw, selector) == row[2 + selector],
                            "272 full original raw-background domain differs: " + raw + "/" + selector);
                cursor = row[1] + 1;
            }
            Need(cursor == 32768, "Original272 raw-background domain does not reach32767.");

            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            var state = new ScenarioGameState(); state.WriteNativeValue(272, 99);
            var stateBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var controlBefore = JsonConvert.SerializeObject(control.OrdinaryReaction);
            var background = new Background();
            var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
            var withoutBackground = LovePlusNativeCommands.CreateDefault(null);
            foreach (var row in proof["cases"])
            {
                background.Raw = (int)row["background"]; background.Reads = 0;
                var vm = new ScenarioRuntime(state, (bool)row["background_owner"] ? commands : withoutBackground)
                    { RejectGenericPortableCommands = true, ScriptBackground = 999 };
                vm.LoverScriptProcess = !(bool)row["process"] ? null :
                    new LovePlusLoverScriptProcessState((byte)row["replay"], !(bool)row["manager"] ? null :
                        (bool)row["child"] ? (LovePlusLoverScriptProcessState.IInteractionOwner)control : new ManagerWithoutChild());
                Need(Execute(vm, Call(272, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Default strict native272 differs from original opcode: " + row);
                if (!(bool)row["process"] || !(bool)row["manager"] || !(bool)row["child"])
                    Need(background.Reads == 0, "272 read background before its actual shared-child gate.");
            }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == stateBefore &&
                JsonConvert.SerializeObject(control.OrdinaryReaction) == controlBefore,
                "272 changed save/RNG/shared interaction state.");

            var process = new LovePlusLoverScriptProcessState(0, control);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = process };
            foreach (var input in new[] { new[] { 10739, 0, 2 }, new[] { 10760, 1, 3 }, new[] { 10168, 2, 4 } })
            {
                Execute(runtime, Call(55, (uint)input[0]));
                Need(Execute(runtime, Call(272, (uint)input[1])) == input[2],
                    "Native55's actual background writer did not feed272 independently of the Process override.");
            }
            foreach (var site in proof["script"]["sites"])
            {
                var args = site["arguments"].Select(a => (uint)a["value"]).ToArray();
                Need(args.Length == 1, "Unexpected formal272 call shape.");
                var row = runs.First(r => r[2 + args[0]] == args[0] + 2);
                background.Raw = row[0];
                process.SetBackground(123, 999); runtime.ScriptBackground = 999;
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, -1, 10169);
                Need(Execute(runtime, Call(272, args)) == row[2 + args[0]],
                    "Formal script272 arguments did not reach current global background: " + site);
            }
            // Zero arguments are initialized to selector0 by the original
            // dispatcher, even after previous calls with another last argument.
            background.Raw = runs.First(r => r[2] == 2)[0];
            foreach (var row in proof["consecutive"])
                Need(Execute(runtime, Call(272, row["arguments"].Values<uint>().ToArray())) ==
                    LovePlusKissSpotKindCommands.Resolve(background.Raw,
                        row["arguments"].Any() ? row["arguments"].Values<uint>().Last() : 0),
                    "Zero-argument272 inherited a previous selector.");

            var date = new LovePlusLoverDateScriptState();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2012, 4, 15, 12, 0, 0), 12, 0);
            using (var stage = new LovePlusLoverDateStageContext(date, entry))
            {
                stage.BindProcess(commands, process);
                runtime.LoverScriptProcess = null; runtime.LoverDateStageContext = stage;
                Need(Execute(runtime, Call(272, 0)) == 2, "272 lost the actual Date stage Process fallback.");
                runtime.LoverDateStageContext = null;
            }

            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14),
                new DateTime(2012, 4, 9), 0);
            using (var scheduled = new LovePlusLoverScheduledSkinshipSession(state, progression, progression.PlayerActive,
                new DateTime(2012, 4, 15, 12, 0, 0), calendar, () => 999, () => 0, _ => true))
            {
                scheduled.Bind(commands, runtime);
                Need(Execute(runtime, Call(272, 0)) == 2, "The real scheduled manager's shared child was not used.");
                scheduled.Dispose();
                Need(Execute(runtime, Call(272, 0)) == 0, "Retired scheduled VM retained the old child.");
            }
            using (var renewalOnly = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 151, _ => { }))
            {
                runtime.LoverSkinshipHost = renewalOnly;
                background.Reads = 0;
                Need(Execute(runtime, Call(272, 0)) == 0 && background.Reads == 0,
                    "272 mistook the separate Renewal host for the shared child.");
                runtime.LoverSkinshipHost = null;
            }
            var unsupported = LovePlusNativeCommands.CreateDefault(null, background: new UnidentifiedBackground());
            var unknown = new ScenarioRuntime(state, unsupported) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            try { Execute(unknown, Call(272, 0)); throw new InvalidOperationException("272 guessed an unknown raw background."); }
            catch (InvalidOperationException error) when (error.InnerException is NotSupportedException) { checks++; }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == stateBefore, "272 changed state across scene adapters.");
            Debug.Log("LOVEPLUS_KISS_SPOT_KIND_PASS checks=" + checks + " raw_domain=262144; full opcode ABI; formal_sites=18; live global background; Date/Scheduled owners; no UI; device=0");
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
        private sealed class Background : IScenarioBackgroundSink, IScenarioOriginalBackgroundIdentitySource,
            IScenarioBackgroundIdentitySource, IScenarioBackgroundSituationSource
        {
            public int Raw, Reads;
            public int CurrentRawBackground { get { Reads++; return Raw; } }
            public int CurrentBackgroundOverride => 10169;
            public int CurrentScriptBackground => LovePlusNativeResolvedBackground.Normalize(Raw);
            public int CurrentSituationBackground => Raw;
            public void SetBackground(uint selector, uint optionMask0, uint optionMask1) => Raw = unchecked((int)selector);
        }
        private sealed class UnidentifiedBackground : IScenarioBackgroundSink
        { public void SetBackground(uint selector, uint optionMask0, uint optionMask1) { } }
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
