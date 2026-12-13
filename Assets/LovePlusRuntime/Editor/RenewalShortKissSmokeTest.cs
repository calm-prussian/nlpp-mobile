using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Demo;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalShortKissSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/renewal_short_kiss_native.json"));
            foreach (var row in proof["commands"])
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState();
                var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 100, _ => { });
                host.CaptureRomanticResult(4, 77.5f);
                Set(host.ShortKiss, "Enabled", (bool)row["initial"]);
                Set(host.ShortKiss, "SceneKind", (byte)3);
                Set(host.ShortKiss, "CameraGirl", 2);
                Set(host.ShortKiss, "Background", 99);
                Set(host.ShortKiss, "SavedHearts", 2);
                Set(host.ShortKiss, "SavedGauge", 23.25f);
                var resetModel = 0;
                host.ShortKissModelResetRequested += () => resetModel++;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["present"])
                    host.BindShortKissCommand(commands, () => (byte)row["kind"], () => (int)row["background"]);
                using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
                var vm = new ScenarioRuntime(state, commands)
                {
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(0, control),
                    RejectGenericPortableCommands = true
                };
                var arguments = row["arguments"].ToObject<uint[]>();
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1161, arguments));
                var expected = row["expected"];
                // The fixture's return column covers the helper. The opcode preserves argc before calling it.
                var vmReturn = arguments.Length is < 1 or > 2 ? (uint)arguments.Length : (uint)row["result"];
                Require(vm.ReturnValue == vmReturn && host.ShortKiss.Enabled == (bool)expected["enabled"] &&
                    host.ShortKiss.SceneKind == (byte)expected["kind"] && host.ShortKiss.CameraGirl == (int)expected["camera"] &&
                    host.ShortKiss.Background == (int)expected["background"] && host.Hearts == (int)expected["hearts"] &&
                    host.ShortKiss.SavedHearts == (int)expected["savedHearts"] && host.RomanticGauge == (float)expected["gauge"] &&
                    host.ShortKiss.SavedGauge == (float)expected["savedGauge"] && resetModel * 2 == expected["model_calls"].Count(),
                    "1161 differs from original dispatcher: " + row);
                Require(!host.ProgressRequested && host.NativeResult == 0 && state.SnapshotNativeValues().Count == 0,
                    "Configuring short mode must not invent a stage/input/result or compatibility counters.");
            }
            var catalog = new LovePlusRenewalVoiceCatalog(1);
            var context = new LovePlusRenewalOrdinaryContext(0, false, false, DateTime.Today, 0, 0, 0);
            var shortVoices = new LovePlusRenewalVoiceCatalog(1);
            var expectedVoices = new LovePlusRenewalVoiceCatalog(1);
            expectedVoices.ResetSpecial();
            var shortCue = new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0, context, shortVoices, true);
            uint shortMotion = 0;
            shortCue.MotionRequested += motion => shortMotion = motion;
            shortCue.Step(0, null, true, true, false);
            Require(shortCue.Cue == 3 && shortMotion == 0x20a && shortVoices.RandomState == expectedVoices.RandomState,
                "56fabc short mode uses cue 3 without drawing from the ordinary cue RNG.");
            foreach (var row in proof["lifecycle"])
            {
                var shortMode = (bool)row["short"];
                var session = new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0, context, new LovePlusRenewalVoiceCatalog(1), shortMode, (byte)row["kind"]);
                var expected = row["expected"];
                Set(session, "NativeState", (int)row["state"]);
                var modelCalls = new JArray();
                session.SessionStarted += () =>
                {
                    if (shortMode) modelCalls.Add(new JArray(0x1fccb4, 1f, 1000f));
                    modelCalls.Add(new JArray(0x1fd250, 1)); modelCalls.Add(new JArray(0x1fcb14, 0));
                };
                session.PresentationEndRequested += () =>
                { modelCalls.Add(new JArray(0x1fd250, 0)); modelCalls.Add(new JArray(0x1fcb14, 1)); };
                session.ShortPresentationHoldRequested += () =>
                {
                    modelCalls.Add(new JArray(0x1fcb14, 0)); modelCalls.Add(new JArray(0x1fd250, 15));
                    modelCalls.Add(new JArray(0x1fc2e8, 6)); modelCalls.Add(new JArray(0x1fe804, 502, 1000));
                };
                ulong selectedVoice = 0;
                session.VoiceRequested += token => selectedVoice = token;
                var friendship = 0;
                session.FriendshipChanged += value => friendship += value;
                session.Step(0, null, true, true, false);
                Require(modelCalls.ToString(Newtonsoft.Json.Formatting.None) == expected["model"].ToString(Newtonsoft.Json.Formatting.None),
                    "Model lifecycle calls differ from original56b3c0: " + row);
                if ((int)row["state"] == 0)
                    Require(friendship == expected["friendship"].Sum(value => (int)value) && session.NativeState == (int)expected["state"], "Short entry reward/state differs.");
                if ((int)row["state"] == 29)
                {
                    Require(session.NativeState == (int)expected["state"], "Short final voice must still wait.");
                    var request = expected["voices"].Single().ToObject<int[]>();
                    var expectedVoice = new LovePlusRenewalVoiceCatalog(1).Select(0, request[0], request[1], request[2], request[3]);
                    Require(selectedVoice == expectedVoice, "Final voice tuple differs from original56b3c0.");
                    session.Step(3, null, true, true, true);
                    Require(!session.Completed && session.NativeState == 3, "Final voice was skipped.");
                    session.Step(0, null, true, true, false);
                    session.Step(0, null, true, true, false);
                    Require(session.Completed, "Short final lifecycle failed to complete.");
                }
            }
            // A real input remains required, even though native short mode does
            // not apply ordinary cue matching after that input is accepted.
            foreach (var validInput in new[] { false, true })
            {
                var session = new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0, context, catalog, true);
                Set(session, "NativeState", 1);
                Set(session, "Cue", 4);
                var input = new LovePlusRenewalKissInput();
                if (validInput)
                {
                    input.Step(true, false, 1, 0.01);
                }
                session.Step(0, input, true, true, false);
                Require(session.AttemptCount == (validInput ? 1 : 0), "Short mode fabricated or discarded physical input.");
                Require(!validInput || session.GoodCount == 3 && session.BadCount == 0 && session.Score == 1 && session.Feedback == 0,
                    "Short accepted judgement differs from56bc20.");
            }
            VerifyHostCompletion(context, catalog);
            VerifyModel(proof["model"]);
            VerifyHoldTiming(context, catalog);
            SkinshipModePointCommandSmokeTest.Verify();
            Debug.Log("LOVEPLUS_RENEWAL_SHORT_KISS_OK commands=" + proof["commands"].Count() + " lifecycle=" + proof["lifecycle"].Count());
        }

        private static void VerifyModel(JToken proof)
        {
            var ungated = proof["channels"].Where(row => (int)row["mask"] == 0).ToDictionary(row => (int)row["face"]);
            foreach (var row in proof["channels"])
            {
                var gaze = new LovePlusNativeGazeState();
                var source = ungated[(int)row["face"]];
                gaze.SetFaceChannelMask((uint)row["mask"]);
                gaze.SetFaceResources("brow" + source["brow"], "mouth" + source["mouth"], 500);
                gaze.SetFace((uint)row["face"]);
                Require(gaze.Blink.Pair == (int)row["pair"] &&
                    gaze.Brow.Selected == ((int)row["brow"] == 7 ? null : "brow" + row["brow"]) &&
                    gaze.Mouth.Selected == ((int)row["mouth"] == 25 ? null : "mouth" + row["mouth"]),
                    "Composite face channel gate differs: " + row);
                Require(gaze.Mouth.ReturnResource == "mouth" + source["mouth"],
                    "Masked composite face lost the descriptor used by the mouth return timer.");
                gaze.Blink.SetPair(6);
                Require(gaze.Blink.Pair == (int)row["direct_pair"] && gaze.Blink.Period == (float)row["direct_period"],
                    "Direct eyelid pair failed to bypass composite mask.");
            }
            foreach (var row in proof["idle_gates"])
            {
                var gaze = new LovePlusNativeGazeState();
                gaze.ConfigureIdle((int)row["gate"] == 0, () => 0);
                gaze.SetIdleAllowed((int)row["gate"] != 0);
                Require(gaze.IdleEnabled == ((int)row["before_motion"][0] != 0), "Gate changed active idle prematurely.");
                gaze.ConfigureIdle(true, () => 0);
                Require(gaze.IdleEnabled == ((int)row["after_motion"][0] != 0), "New motion did not latch the idle gate.");
            }
            var root = new GameObject("ShortKissModelContract");
            try
            {
                using (var model = new LovePlusExternalModelCommandSession(root.transform, root.AddComponent<LovePlusCharacterAvatarController>()))
                {
                    var gaze = (LovePlusNativeGazeState)typeof(LovePlusExternalModelCommandSession).GetField("gazeState", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
                    model.BeginRenewalKissPresentation(true);
                    Require(gaze.FaceChannelMask == 1 && !gaze.IdleAllowed && gaze.FaceColor.Locked && gaze.FaceColor.Target == 1 && gaze.FaceColor.Duration == 1000,
                        "Short model begin did not apply original gates/cheek lock.");
                    model.EndRenewalKissPresentation();
                    Require(gaze.FaceChannelMask == 0 && gaze.IdleAllowed && gaze.FaceColor.Locked, "End cleared explicit cheek lock.");
                    model.HoldRenewalShortKissPresentation();
                    Require(gaze.FaceChannelMask == 15 && !gaze.IdleAllowed && gaze.Blink.Pair == 6, "Kind3 hold did not apply original model state.");
                    model.EndRenewalKissPresentation();
                    model.UnlockFaceColor();
                    Require(!gaze.FaceColor.Locked, "1162 did not unlock short cheek state.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyHoldTiming(LovePlusRenewalOrdinaryContext context, LovePlusRenewalVoiceCatalog catalog)
        {
            var session = new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0, context, catalog, true, 3);
            var calls = new List<string>();
            session.PresentationEndRequested += () => calls.Add("end");
            session.ShortPresentationHoldRequested += () => calls.Add("hold");
            Set(session, "NativeState", 29);
            session.Step(0, null, true, true, false);
            session.Step(3, null, true, true, false);
            Require(string.Join(",", calls) == "hold", "Kind3 hold missing on voice transition to state2.");
            session.Step(0, null, true, true, false);
            session.Step(0, null, true, true, false);
            Require(string.Join(",", calls) == "hold,end,hold", "Kind3 final-tick hold ordering or completed guard differs.");
        }

        private static void VerifyHostCompletion(LovePlusRenewalOrdinaryContext context, LovePlusRenewalVoiceCatalog catalog)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 100, _ => { });
            host.ConfigureRenewalPresentation(_ => { });
            host.CaptureRomanticResult(4, 77.5f);
            host.SetShortKiss(true, 3, 2, 10047);
            var id = host.RequestStage(LovePlusRenewalSkinshipStage.Kiss);
            host.EnterProgress(id);
            var session = new LovePlusRenewalOrdinaryKissSession(0, host.Hearts, 0, 0, host.RomanticGauge, context, catalog, true);
            Set(session, "NativeState", 2);
            Set(session, "Result", 2u);
            session.Step(0, null, true, true, false);
            host.RecordKissChainResult(id, 0, 0, 0);
            Require(host.Hearts == 4 && host.RomanticGauge == 77.5f && host.ShortKiss.Enabled,
                "Completed short kiss must restore, not clear, saved controller hearts/gauge.");
            host.CompleteKissProgress(id, session);
            host.SetShortKiss(false, 0, -1, 0);
            Require(host.Hearts == 4 && host.RomanticGauge == 77.5f && !host.ShortKiss.Enabled, "Disable lost the original backup.");
        }
        private static void Set(object target, string name, object value) => (target is LovePlusRenewalTutorialKissSession ? typeof(LovePlusRenewalTutorialKissSession) : target.GetType()).GetProperty(name).SetValue(target, value);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
