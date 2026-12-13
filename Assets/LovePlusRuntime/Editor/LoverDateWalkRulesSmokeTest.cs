using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateWalkRulesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_walking_native.json")));
            Require((string)doc["schema"] == "loveplus-lover-date-walking-native-v1", "Wrong walking fixture.");
            var maps = 0;
            foreach (var run in doc["runs"])
                for (var map = (int)run[0]; map <= (int)run[1]; map++)
                {
                    Require(LovePlusLoverDateWalkRules.WalkingBackground(unchecked((uint)map), (int)doc["domain_month"]) ==
                        (uint)run[2], "Walking map differs: " + map);
                    maps++;
                }
            foreach (var row in doc["months"])
                Require(LovePlusLoverDateWalkRules.WalkingBackground(401, (int)row["raw_month"]) == (uint)row["result"],
                    "Walking month sign/season differs: " + row);
            // This adapter checks the precise native ABI and missing-owner default;
            // the stage integration's binding is exercised by the meeting smoke.
            foreach (var row in doc["walking_dispatch"])
            {
                var commands = new NativeCommandRegistry();
                commands.Register(61, c => ScenarioCommandResult.Completed(!(bool)row["date_present"] || c.Arguments.Count == 0
                    ? 467u : LovePlusLoverDateWalkRules.WalkingBackground(c.RequireLastArgument(), (int)row["month"])));
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Require(Execute(runtime, Call(61, row["vm_push_arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "Walking ABI differs: " + row);
            }
            foreach (var row in doc["plan_dispatch"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.action_plan = doc["raw_plan"].ToObject<byte[]>();
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["date_present"]) date.Configure(commands, (int)row["replay"] == 1);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Require(Execute(runtime, Call(152, row["vm_push_arguments"].ToObject<uint[]>())) == (uint)row["result"] &&
                    date.CaptureSnapshot().action_plan.SequenceEqual(row["plan_after"].ToObject<byte[]>()),
                    "Action plan sign, selector, replay or owner mutation differs: " + row);
            }
            VerifySnapshot();
            RunBackgroundFlagFromCommandLine();
            RunUmbrellaFromCommandLine();
            Require(doc["raw_plan"].ToObject<byte[]>().SequenceEqual(doc["reset_plan"].ToObject<byte[]>()),
                "Original reset unexpectedly cleared action plans.");
            Debug.Log("LOVEPLUS_LOVER_DATE_WALK_RULES_OK maps=" + maps + " months=" + doc["months"].Count() +
                " walking_dispatch=" + doc["walking_dispatch"].Count() + " plan_dispatch=" + doc["plan_dispatch"].Count() +
                "; original ARM; action plan signed bytes and unknown legacy snapshots.");
        }

        public static void RunBackgroundFlagFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_background_flag_native.json")));
            Require((string)doc["schema"] == "loveplus-lover-date-background-flag-native-v1", "Wrong background flag fixture.");
            var count = 0;
            foreach (var run in doc["runs"])
                for (var background = (int)run[0]; background <= (int)run[1]; background++)
                {
                    Require(LovePlusLoverDateWalkRules.BackgroundFlag858(unchecked((uint)background)) == (uint)run[2],
                        "Native858 background differs: " + background);
                    count++;
                }
            var commands = LovePlusNativeCommands.CreateDefault(null);
            foreach (var row in doc["dispatch"])
            {
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Require(Execute(runtime, Call(858, row["vm_push_arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "Native858 argument/owner/replay boundary differs: " + row);
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_BACKGROUND_FLAG_OK domain=" + count + " dispatch=" + doc["dispatch"].Count());
        }

        public static void RunUmbrellaFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_umbrella_native.json")));
            Require((string)doc["schema"] == "loveplus-lover-date-umbrella-native-v1", "Wrong umbrella fixture.");
            Require(new LovePlusLoverDateScriptState().UmbrellaDialogue == (int)doc["reset_byte_50a"],
                "Date constructor did not reset umbrella dialogue byte.");
            foreach (var row in doc["cases"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.pending_4ed = (byte)row["pending_4ed"];
                snapshot.pending_4ee = (byte)row["pending_4ee"];
                snapshot.umbrella_dialogue_50a = (byte)row["byte_50a"];
                snapshot.context_umbrella = 128;
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["date_present"]) date.Configure(commands, (int)row["replay"] == 1);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var native = (int)row["native"];
                var result = Execute(runtime, Call(native, row["vm_push_arguments"].ToObject<uint[]>()));
                //1006 is void: the native fixture preserves a seeded VM result
                //word, while portable Completed() reports no numeric result.
                if (native != 1006) Require(result == (uint)row["result_word"], "Umbrella getter differs: " + row);
                var after = date.CaptureSnapshot();
                Require(after.umbrella_dialogue_50a == (byte)row["byte_50a_after"] &&
                    after.pending_4ed == (byte)row["pending_after"][0] &&
                    after.pending_4ee == (byte)row["pending_after"][1] && after.context_umbrella == 128,
                    "Umbrella query/acknowledgement modified unrelated state: " + row);
                var restored = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                    JsonConvert.SerializeObject(after)));
                after.umbrella_dialogue_50a ^= 255;
                Require(restored.UmbrellaDialogue == date.UmbrellaDialogue && restored.UmbrellaFlags == date.UmbrellaFlags,
                    "Umbrella snapshot lost signed byte or aliases source.");
            }
            var modeCount = 0;
            foreach (var row in doc["stage_modes"])
                Require(LovePlusLoverDateStageContext.PrepareUmbrella((uint)row["stage"], (uint)row["initial"]) ==
                    (uint)row["after"], "Date stage umbrella transition differs: " + row);
            foreach (var row in doc["mode_cases"])
            {
                // A portable ScenarioRuntime is a present ScriptProcess. Missing
                // original ScriptProcess cases remain native-only evidence.
                if (!(bool)row["script_present"]) continue;
                var game = new ScenarioGameState();
                var process = new LovePlusLoverScriptProcessState();
                //Fixture seeds raw original process memory, including invalid sentinels.
                //Do not initialize through601's validated setter: invalid input must
                //preserve that raw word, not silently substitute constructor mode1.
                typeof(LovePlusLoverScriptProcessState).GetProperty(nameof(process.UmbrellaMode))
                    .SetValue(process, (uint)row["initial_mode"]);
                var commands = LovePlusNativeCommands.CreateDefault(null); process.Configure(commands);
                var runtime = new ScenarioRuntime(game, commands);
                Execute(runtime, Call(601, row["vm_push_arguments"].ToObject<uint[]>()));
                Require(process.UmbrellaMode == (uint)row["mode_after"],
                    "601 mode write/preservation differs: " + row);
                modeCount++;
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_UMBRELLA_OK cases=" + doc["cases"].Count() + " mode601=" + modeCount +
                " stageModes=" + doc["stage_modes"].Count() +
                "; void commands checked by writes, not by interpreting the portable return as an ARM result.");
        }

        private static void VerifySnapshot()
        {
            var date = new LovePlusLoverDateScriptState();
            Require(date.CaptureSnapshot().action_plan == null && date.GetActionPlan(uint.MaxValue) == 0,
                "Unknown plan was fabricated or out-of-range query dereferenced it.");
            var rejected = false;
            try { date.GetActionPlan(3); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Missing producer silently became a zero action plan.");
            for (var bit = 0; bit < 18; bit++)
            {
                date.SetActionPlan(1u << bit);
                for (uint index = 0; index < 18; index++)
                    Require(date.GetActionPlan(index) == (index == bit ? 1 : 0), "Effect bit plan production differs.");
            }
            date.SetActionPlan(uint.MaxValue);
            var snapshot = date.CaptureSnapshot();
            snapshot.action_plan[0] = 128;
            Require(date.GetActionPlan(0) == 1, "Snapshot aliases live plan.");
            var restored = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                JsonConvert.SerializeObject(snapshot)));
            snapshot.action_plan[0] = 0;
            Require(restored.GetActionPlan(0) == -128, "Restore aliases or normalizes signed plan values.");
            var legacy = restored.CaptureSnapshot(); legacy.action_plan = null;
            Require(LovePlusLoverDateScriptState.Restore(legacy).CaptureSnapshot().action_plan == null,
                "Legacy snapshot invented plan values.");
            legacy.action_plan = new byte[17];
            rejected = false;
            try { LovePlusLoverDateScriptState.Restore(legacy); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed plan was accepted.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
