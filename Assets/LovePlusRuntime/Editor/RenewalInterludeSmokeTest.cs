using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalInterludeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/renewal_interlude_native.json"));
            foreach (var row in proof["rows"])
            {
                var actual = LovePlusRenewalInterludeRules.Select((int)row["command"], (int)row["context"],
                    (int)row["total"], (int)row["level"], (int)row["hearts"], (int)row["mode"],
                    (int)row["chain"], (bool)row["shortSession"], (int)row["event"]);
                var expected = row["voice"].ToObject<int[]>();
                Require(expected.Length == 0 ? !actual.HasValue : actual.HasValue &&
                    expected.SequenceEqual(new[] { actual.Value.Category, 0, actual.Value.Context, actual.Value.Reaction }),
                    "Original interlude voice differs: " + row);
            }
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 100, _ => { });
            host.ConfigureRenewalPresentation(_ => { });
            foreach (var hard in new[] { false, true })
            {
                var id = host.RequestProgress(); host.EnterProgress(id);
                host.CaptureTouchResult(new LovePlusRenewalTouchState { Score = -10, SavedScore = 40, HardFailure = hard, Level = 1 });
                host.CompleteProgress(id, 1);
                Require(host.TotalResult == (hard ? 1 : 0), "Touch result must distinguish hard failure.");
                host.FinishTouchPresentation(); Require(host.TouchScore == 40, "Post touch failed to restore saved score.");
            }
            var romantic = host.RequestStage(LovePlusRenewalSkinshipStage.Romantic); host.EnterProgress(romantic);
            host.CaptureRomanticResult(4, 200); host.CompleteProgress(romantic, 1);
            Require(host.TotalResult == 2, "Romantic failure lost total result.");
            host.SetTotalWithoutKiss(); Require(host.TotalResult == 3 && host.Hearts == 4, "No-kiss exit must retain earned hearts.");
            host.CaptureRomanticResult(7, 500); host.PrepareKissPresentation(); Require(host.Hearts == 5, "Ordinary kiss heart limit differs.");
            host.SetTutorial(true); host.PrepareKissPresentation(); Require(host.Hearts == 1, "Tutorial kiss must use one heart.");
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), registry) { RejectGenericPortableCommands = true };
            foreach (var row in proof["removed_commands"])
            {
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1165, row["arguments"].ToObject<uint[]>()));
                Require(vm.ReturnValue == (uint)row["result"], "Original1165 removed-command result differs.");
            }
            LoverSkinshipHostSmokeTest.RunAll();
            LoverDiaryContextSmokeTest.RunFromCommandLine();
            OrdinaryInterruptSmokeTest.RunFromCommandLine();
            ScenarioTouchSmokeTest.RunFromCommandLine();
            RenewalOrdinarySessionsSmokeTest.RunFromCommandLine();
            LoverDateRelationshipSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_RENEWAL_INTERLUDE_OK voices=" + proof["rows"].Count());
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
