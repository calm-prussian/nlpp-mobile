using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverBackgroundFlagsSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_BACKGROUND_FLAGS_OK: " + Verify(Directory.GetCurrentDirectory()));
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_background_flags_native.json")));
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            appointments.SelectDate(new DateTime(2012, 4, 15, 16, 0, 0));
            appointments.SelectSpot(201);
            appointments.CommitDraft(false);
            var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2012, 4, 15)));
            var process = new LovePlusLoverScriptProcessState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            runtime.LoverDateStageContext = stage;
            stage.BindProcess(commands, process);
            if (Execute(runtime, Call(1087)) != 0 || Execute(runtime, Call(1088)) != 0)
                throw new InvalidOperationException("Fresh ScriptProcess background flags are nonzero.");
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var args = row["arguments"].ToObject<uint[]>();
                if (Execute(runtime, Call(55, args)) != args.Length ||
                    Execute(runtime, Call(1087)) != (uint)row["period"] ||
                    Execute(runtime, Call(1088)) != (uint)row["season"])
                    throw new InvalidOperationException("Background masks differ from ARM dispatcher: " + row);
                // Next stage binds the same process; prior backdrop flags survive.
                var next = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(next);
                var nextRuntime = new ScenarioRuntime(new ScenarioGameState(), next);
                if (Execute(nextRuntime, Call(1087)) != (uint)row["period"] ||
                    Execute(nextRuntime, Call(1088)) != (uint)row["season"])
                    throw new InvalidOperationException("Rebinding discarded background flags.");
                count++;
            }
            var background = new RecordingBackground();
            var direct = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, background: background))
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(launchResourceSelector: 0)
            };
            if (Execute(direct, Call(55, 8, 9, 0x2, 0x10, 0xabcd01d4)) != 5 ||
                background.Value != (483u, 0x10u, 0x2u) ||
                Execute(direct, Call(55)) != 0 || background.Calls != 1 ||
                Execute(direct, Call(1087)) != 0x10 || Execute(direct, Call(1088)) != 0x2)
                throw new InvalidOperationException("Background tail arguments, s16 conversion or zero-argument preservation differ.");
            if (Execute(direct, Call(55, 0x1122ffff)) != 1 || background.Value.Selector != uint.MaxValue)
                throw new InvalidOperationException("Background clear selector lost its signed sentinel.");
            var missing = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, background: background));
            LovePlusReviewedStateQueryCommands.Bind(missing, new LovePlusReviewedStateQueryCommands.Inputs { ProcessPresent = false });
            if (Execute(missing, Call(55, 7, 8)) != 2 || background.Calls != 2)
                throw new InvalidOperationException("A missing Process changed the scene.");
            stage.Dispose();
            return count + 3;
        }

        private sealed class RecordingBackground : IScenarioBackgroundSink
        {
            public int Calls { get; private set; }
            public (uint Selector, uint Period, uint Season) Value { get; private set; }

            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                Calls++;
                Value = (selector, optionMask0, optionMask1);
            }
        }
    }
}
