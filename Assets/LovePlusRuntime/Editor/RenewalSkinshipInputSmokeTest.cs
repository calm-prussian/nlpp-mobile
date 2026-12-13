using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalSkinshipInputSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_RENEWAL_SKINSHIP_INPUT_OK");
        }

        public static void RunAll()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_kiss_input_native.json")));
            var input = new LovePlusRenewalKissInput();
            var matched = 0;
            for (var cue = 0; cue < 5; cue++)
            for (byte region = 0; region < 25; region++)
            for (var gesture = 1; gesture < 8; gesture++)
            {
                input.Restore(new LovePlusRenewalKissInputSnapshot { Region = region, Gesture = gesture });
                var expected = proof["accepted"].FirstOrDefault(row =>
                    (int)row[0] == cue && (int)row[1] == region && (int)row[2] == gesture);
                Require(input.ClassifyAttempt(cue) == (expected == null ? -1 : (int)expected[3]),
                    $"Original input mismatch: cue={cue} region={region} gesture={gesture}");
                matched++;
            }
            Require(matched == (int)proof["input_cases"], "Incomplete original input matrix.");
            foreach (var row in proof["judgements"])
            {
                var shortKiss = (int)row[0] != 0;
                var result = LovePlusRenewalKissJudgement.Evaluate((int)row[4], (int)row[3],
                    (int)row[1] != 0, (int)row[2] != 0, shortKiss);
                Require(result.Feedback == (int)row[5] &&
                    (result.TutorialResult < 0 ? 99 : result.TutorialResult) == (int)row[6] &&
                    result.ScoreDelta == (int)row[7] &&
                    (result.ReplaceGoodWithThree ? 3 : result.GoodIncrement) == (int)row[8] &&
                    result.BadIncrement == (int)row[9], "Original ordinary feedback mismatch: " + row);
            }
            TestCollisionGeometry();
            TestInputTiming(input);
            TestResultHost();
            LoverSkinshipHostSmokeTest.RunAll();
        }

        private static void TestCollisionGeometry()
        {
            var ray = new Ray(new Vector3(0, 0, -5), Vector3.forward);
            Require(Mathf.Abs(LovePlusRenewalCollisionResolver.Intersect(ray,
                Vector3.zero, Vector3.zero, 1) - 4) < 0.00001f, "Sphere selects the near positive hit.");
            Require(Mathf.Abs(LovePlusRenewalCollisionResolver.Intersect(ray,
                Vector3.down, Vector3.up, 1) - 4) < 0.00001f, "Capsule cylinder hit.");
            Require(Mathf.Abs(LovePlusRenewalCollisionResolver.Intersect(
                new Ray(new Vector3(0, 3, 0), Vector3.down), Vector3.down, Vector3.up, 1) - 1) < 0.00001f,
                "Parallel capsule ray selects the end cap.");
            Require(float.IsPositiveInfinity(LovePlusRenewalCollisionResolver.Intersect(
                new Ray(new Vector3(5, 0, -5), Vector3.forward), Vector3.down, Vector3.up, 1)), "Capsule miss.");
            var head = LovePlusRenewalCollisionCatalog.ForGirl(0)[0];
            Require(head.OriginalBoneId == 33 && head.BoneSlot == 64 && head.Region == 1 && Mathf.Abs(head.Radius - 0.09f) < 0.00001f,
                "MCB fixed point and original bone33 to active slot64 mapping.");
            Require(LovePlusRenewalCollisionCatalog.IsEnabled(16, LovePlusRenewalSkinshipStage.Touch) &&
                !LovePlusRenewalCollisionCatalog.IsEnabled(16, LovePlusRenewalSkinshipStage.Kiss) &&
                LovePlusRenewalCollisionCatalog.IsEnabled(3, LovePlusRenewalSkinshipStage.Kiss),
                "Original region masks must constrain each interaction stage.");
            var space = new GameObject("Renewal collision test space");
            try
            {
                space.transform.localScale = Vector3.one * 1.55f;
                foreach (var slot in LovePlusRenewalCollisionCatalog.ForGirl(0).Select(shape => shape.BoneSlot).Distinct())
                {
                    var bone = new GameObject("bone_" + slot);
                    bone.transform.SetParent(space.transform, false);
                }
                var nodes = new JArray(LovePlusRenewalCollisionCatalog.ForGirl(0)
                    .GroupBy(shape => shape.OriginalBoneId).Select(group => new JObject
                    {
                        ["name"] = "bone_" + group.First().BoneSlot,
                        ["extras"] = new JObject { ["globalBoneId"] = group.Key }
                    }));
                space.AddComponent<LovePlus.Models.LovePlusModelIdentity>()
                    .InitializeDocument(new JObject { ["nodes"] = nodes });
                var resolver = new LovePlusRenewalCollisionResolver(space.transform, space.transform, 0);
                var hit = resolver.Resolve(new Ray(new Vector3(0, 0.19835f, -5), Vector3.forward), LovePlusRenewalSkinshipStage.Kiss);
                Require(hit != 0, "Animated skeleton resolver must hit the original head geometry.");
                foreach (Transform bone in space.transform) bone.localPosition = Vector3.right * 5;
                Require(resolver.Resolve(new Ray(new Vector3(0, 0.19835f, -5), Vector3.forward),
                    LovePlusRenewalSkinshipStage.Kiss) == 0, "Hit volumes must follow updated bone transforms.");
            }
            finally { UnityEngine.Object.DestroyImmediate(space); }
        }

        private static void TestInputTiming(LovePlusRenewalKissInput input)
        {
            input.Reset();
            input.Step(false, false, 0, 100);
            Require(input.Gesture == 0 && input.ClassifyAttempt(3) == -1, "Idle is not an attempt.");
            input.Step(true, false, 3, 0);
            Require(input.Gesture == 1, "Initial mouth hold.");
            input.Step(false, true, 3, 0.49);
            Require(input.ClassifyAttempt(3) == 3, "Short release classifies as kind3.");
            input.Reset();
            input.Step(true, false, 3, 0);
            input.Step(true, false, 4, 0.5);
            Require(input.Gesture == 2, "Native timer4 has a frame transition at 0.5 seconds.");
            input.Step(true, false, 3, 0);
            Require(input.Gesture == 3, "Regions3/4 share the hold.");
            var restored = new LovePlusRenewalKissInput();
            restored.Restore(input.Capture());
            input.Step(true, false, 4, 1.5);
            restored.Step(true, false, 4, 1.5);
            Require(input.Gesture == 4 && input.ClassifyAttempt(4) == 4 && restored.Gesture == 4,
                "Long hold and restored input must enter the same single attempt frame.");
            input.Step(true, false, 4, 0.01);
            Require(input.Gesture == 5 && input.ClassifyAttempt(4) == -1, "Held pointer cannot repeat a long-kiss attempt.");
            input.Step(false, true, 4, 0.01);
            Require(input.Gesture == 7 && input.ClassifyAttempt(4) == -1, "Release after long hold is not another kiss.");
            input.Step(false, false, 0, 0);
            input.Step(true, false, 3, 0);
            input.Step(true, false, 0, 0.1);
            Require(input.ClassifyAttempt(3) == -1 && input.HoldElapsedSeconds == 0, "A miss resets hold timers.");
            Throws<ArgumentOutOfRangeException>(() => input.Step(true, false, 3, -1));
            Throws<ArgumentOutOfRangeException>(() => input.Step(true, false, 25, 0));
        }

        private static void TestResultHost()
        {
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            LovePlusRenewalSkinshipRequest request = default;
            var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 56, _ => { });
            host.ConfigureRenewalPresentation(value => request = value);
            runtime.LoverSkinshipHost = host;
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1138, new JArray());
            Require(request.Stage == LovePlusRenewalSkinshipStage.Kiss, "Native1138 routes the actual kiss stage.");
            host.EnterProgress(request.Id);
            Throws<InvalidOperationException>(() => host.CompleteProgress(request.Id, 2));
            Require(runtime.Start(Call(1139)) == ScenarioRuntimeStatus.Suspended,
                "Native1139 must wait for the presenter, not return an invented zero/success.");
            var ticket = runtime.PendingTicket;
            Require(ticket.Kind == ScenarioTicketKind.Timer && host.ResultTicket == null, "1139 must only yield a VM update.");
            host.RecordAcceptedInput(request.Id);
            host.CompleteProgress(request.Id, 2);
            Require(runtime.Resume(ticket, host.NativeResult) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 0 &&
                RenewalPresentationLifecycleSmokeTest.ReadNativeKissResult(runtime) == 2,
                "1139 did not retain the byte observed at each query.");
            host.CompleteProgress(request.Id, 2);
            Throws<InvalidOperationException>(() => host.CompleteProgress(request.Id, 1));
            host.Close(request.Id);
            Throws<InvalidOperationException>(() => host.RecordAcceptedInput(request.Id));
            Require(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out var total) && total == 0,
                "Kiss-stage entry must not increment the touch-stage start statistic.");
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1136, new JArray());
            host.EnterProgress(request.Id);
            host.CompleteProgress(request.Id, 1); // A timeout/failure needs no fabricated input.
            Require(RenewalPresentationLifecycleSmokeTest.ReadNativeStageResult(runtime, 1137) == 1,
                "Romantic failure preserves the native result code.");
        }

        private static ScenarioObjectIr Call(uint command) => new ScenarioObjectIr
        {
            index = 0,
            entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry", code_offset = 0 } },
            blocks = new[] { new ScenarioBasicBlock
            {
                label = "entry", offset = 0,
                operations = new[] { new ScenarioOperation { op = "call_native", function_id = command,
                    argument_count = 0, source_offsets = new[] { 4 }, arguments = Array.Empty<ScenarioArgument>() } },
                state_out = new ScenarioBlockState
                {
                    accumulator = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) }
                },
                terminator = new ScenarioTerminator { op = "end_stream" }
            } }
        };

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Renewal skinship: " + message);
        }
    }
}
