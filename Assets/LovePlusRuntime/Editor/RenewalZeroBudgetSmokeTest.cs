using System;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalZeroBudgetSmokeTest
    {
        public static void RunFromCommandLine() =>
            Debug.Log("LOVEPLUS_RENEWAL_ZERO_BUDGET_OK: " + Verify());

        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/renewal_zero_budget_native.json"));
            var checks = 0;
            var voices = new LovePlusRenewalVoiceCatalog(1);
            var context = new LovePlusRenewalOrdinaryContext(0, false, false,
                new DateTime(2012, 7, 15, 12, 0, 0), 0, 255, 0);
            foreach (var row in proof["rows"])
            {
                var kiss = new LovePlusRenewalOrdinaryKissSession(2, (int)row["budget"], 0, 0, 0, context, voices);
                // Compare original phase edges independently of entry camera timing.
                typeof(LovePlusRenewalTutorialKissSession).GetProperty("NativeState").SetValue(kiss, 1);
                foreach (var expected in row["trace"])
                {
                    kiss.Step(kiss.NativeState == 3 && (bool)row["timer_ready"] ? 2 : 0, null, true, true, (bool)row["voice_playing"]);
                    Require(kiss.NativeState == (int)expected["state"] && kiss.Result == (uint)expected["result"] &&
                        kiss.Completed == (bool)expected["complete"] && kiss.AttemptCount == (int)expected["attempts"],
                        "Zero-budget original56b3c0 edge differs: " + row);
                    checks++;
                }
            }
            for (var girl = 0; girl < 3; girl++)
            {
                var state = new ScenarioGameState();
                var progress = new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(girl, progress.Relationship((uint)girl), progress.Calendar.OriginalDate);
                LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 487, _ => throw new InvalidOperationException());
                LovePlusRenewalOrdinaryKissSession kiss = null;
                string id = null;
                var inputEvents = 0;
                var voiceEvents = 0;
                var published = 0;
                var attemptsRecorded = -1;
                host.ConfigureRenewalPresentation(request =>
                {
                    id = request.Id;
                    host.EnterProgress(id);
                    kiss = new LovePlusRenewalOrdinaryKissSession(girl, host.Hearts, 0, 0, 0, context, voices);
                    kiss.AcceptedInput += () => { inputEvents++; host.RecordAcceptedInput(id); };
                    kiss.SessionStarted += () => host.RecordKissStarted(id);
                    kiss.VoiceRequested += _ => voiceEvents++;
                    kiss.Finished += _ =>
                    {
                        attemptsRecorded = kiss.AttemptCount;
                        host.RecordKissAttempts(id, kiss.AttemptCount);
                        host.RecordKissChainResult(id, kiss.ChainCount, kiss.HighestMode, kiss.AttemptCount);
                    };
                });
                var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { LoverSkinshipHost = host };
                Require(Execute(vm, Call(1138)) == 1 && kiss != null && host.Hearts == 0,
                    "Actual direct1138 must retain its original zero heart budget.");
                ExpectRejected(() => host.CompleteProgress(id, 2));
                ExpectRejected(() => host.CompleteKissProgress(id, kiss));
                host.ReadResult(LovePlusRenewalSkinshipStage.Kiss);
                host.ResultReady += (ticket, result) =>
                { Require(ticket == host.ResultTicket && result == 2, "Native result wait lost its completed lifecycle."); published++; };
                // Actual owner entry, camera time, original voice requests and
                // terminal voice timing; never inject an input or set a result.
                for (var step = 0; step < 400 && !kiss.Completed; step++)
                    kiss.Step(.05, null, true, true, false);
                Require(kiss.Completed && kiss.Result == 2 && kiss.AttemptCount == 0 && inputEvents == 0 &&
                    voiceEvents >= 2 && attemptsRecorded == 0, "No-input lifecycle fabricated an attempt or skipped original voices.");
                host.CompleteKissProgress(id, kiss);
                host.CompleteKissProgress(id, kiss);
                Require(RenewalPresentationLifecycleSmokeTest.ReadNativeKissResult(vm) == 2 && published == 1,
                    "Completed zero-budget owner did not resume actual1139 exactly once.");
                checks += 6;
            }
            return checks;
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        private static void ExpectRejected(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Unfinished or unverified success was accepted.");
        }
    }
}
