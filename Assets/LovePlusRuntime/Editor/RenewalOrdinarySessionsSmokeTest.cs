using System;
using System.IO;
using System.Reflection;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalOrdinarySessionsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_RENEWAL_ORDINARY_SESSIONS_OK");
        }
        public static void RunAll()
        {
            OriginalRouteWaitsForRealTouch();
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/renewal_ordinary_native.json")));
            var catalog = new LovePlusRenewalVoiceCatalog(1);
            foreach (var row in proof["rounds"])
            {
                var context = new LovePlusRenewalOrdinaryContext(0, (bool)row["special"], false,
                    new DateTime(2026, 10, 25, 12, 0, 0), (int)row["ability"], (int)row["feeling"], 0);
                var session = new LovePlusRenewalOrdinaryKissSession(0, 5, 0, (int)row["touch"], (float)row["gauge"], context, catalog);
                Property(session, "NativeState", 19); Property(session, "Score", (int)row["score"]);
                Property(session, "Rounds", (int)row["rounds"]); Property(session, "BonusMode", (bool)row["bonus"]);
                Property(session, "HighestMode", (int)row["highest"]);
                var friendship = 0;
                session.FriendshipChanged += value => friendship += value;
                session.Step(0, null, true, true, false);
                var expected = row["expected"];
                Require(session.NativeState == (int)expected["state"] && session.Score == (int)expected["score"] &&
                    session.Budget == (int)expected["budget"] && session.Rounds == (int)expected["rounds"] &&
                    session.ChainCount == (int)expected["chain"] && session.HighestMode == (int)expected["highest"] &&
                    session.BonusMode == (bool)expected["bonus"], "Ordinary round differs from original56b3c0: " + row);
                var rewards = expected["friendship"];
                Require(friendship == (rewards.HasValues ? (int)rewards[0] : 0), "Chain friendship changed.");
            }
            for (var selector = 0; selector <= ushort.MaxValue; selector++)
            {
                var found = false;
                foreach (var id in proof["backgrounds"]["values"]) if ((int)id == selector) { found = true; break; }
                Require(LovePlusRenewalAccidentBackground.Contains(selector) == found, "Accident background changed.");
            }
            for (var hearts = 0; hearts <= 5; hearts++)
            {
                var session = new LovePlusRenewalOrdinaryRomanticSession(0, hearts, 0, catalog);
                typeof(LovePlusRenewalTutorialRomanticSession).GetProperty("NativeState").SetValue(session, 2);
                var total = 0; var calls = 0;
                session.FeelingChanged += delta => { total += delta; calls++; };
                session.Step(0, false, 0, 0, true, false);
                session.Step(0, false, 0, 0, true, false);
                Require(calls == 1 && total == (short)(int)(LovePlusRenewalParameters.At(0x2d0) * hearts), "Ordinary feeling must publish exactly once.");
            }
            var ordinary = new LovePlusRenewalOrdinaryKissSession(0, 4, 0, 0, 0,
                new LovePlusRenewalOrdinaryContext(0, false, false, DateTime.Today, 0, 0, 0), catalog);
            Property(ordinary, "NativeState", 16);
            var camera = 0;
            ordinary.CameraRequested += (mode, seconds) => { Require(mode == 0 && seconds == 3, "Ordinary camera timing."); camera++; };
            ordinary.Step(0, null, true, true, false);
            Require(camera == 1 && ordinary.NativeState == 17, "Ordinary must use camera entry.");
            ordinary.Step(2.99, null, true, true, false);
            Require(!ordinary.AcceptingInput, "Camera wait accepted input too early.");
            ordinary.Step(0.01, null, true, true, false);
            Require(ordinary.AcceptingInput && ordinary.RemainingHearts == 4, "Ordinary lost its heart budget.");
        }
        private static void OriginalRouteWaitsForRealTouch()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var externalRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            var contentPath = !string.IsNullOrWhiteSpace(externalRoot) && Directory.Exists(externalRoot)
                ? externalRoot
                : Directory.Exists(Path.Combine(root, "resource"))
                    ? Path.Combine(root, "resource")
                    : Path.Combine(root, "Builds/LovePlusContent/v1");
            var scan = LovePlusExternalContentScanner.Scan(contentPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            for (var girl = 0; girl < 3; girl++)
            {
                var token = 0x1403900001010000UL + ((ulong)girl << 16);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                var state = new ScenarioGameState();
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 0, _ => throw new InvalidOperationException());
                var date = new LovePlusLoverDateScriptState();
                date.SetPart(14); date.SetSelectedSkills(new[] { 24, 28, 28 });
                var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, date, host.SetInterruptEnabled);
                Require(control.ReadKissBootMode() == 6 && control.ReadModePoint(4) == 127, "Original Lover phase/Date skill did not feed the entry gates.");
                date.SetSelectedSkills(new[] { 28, 28, 28 });
                Require(control.ReadModePoint(4) == 0, "Fresh legacy owner invented mode points.");
                var sink = new LovePlusScenarioPlayerPresentationSink();
                var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
                new LovePlusLoverScriptProcessState(0, control).Configure(commands);
                foreach (var native in new[] { 862, 863, 864, 865 })
                    commands.Register((uint)native, _ => throw new InvalidOperationException("Obsolete nsksp branch was entered."), replace: true);
                LovePlusRenewalTouchOwner touch = null;
                host.ConfigureRenewalPresentation(request =>
                {
                    Require(!host.Tutorial && request.Stage == LovePlusRenewalSkinshipStage.Touch, "Ordinary entry used tutorial.");
                    host.EnterProgress(request.Id);
                    touch = new LovePlusRenewalTouchOwner(girl, progression.LoverMode.CharacterType.Value,
                        host.RelationshipStage, false, new LovePlusRenewalVoiceCatalog(1));
                    touch.AcceptedInput += () => host.RecordAcceptedInput(request.Id);
                });
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts) { LoverSkinshipHost = host };
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var steps = 0; status == ScenarioRuntimeStatus.Suspended && !IsTouchResultPoll(runtime.PendingTicket) && steps < 100; steps++)
                    status = runtime.Resume(runtime.PendingTicket, 0);
                Require(status == ScenarioRuntimeStatus.Suspended && IsTouchResultPoll(runtime.PendingTicket) &&
                    host.ResultTicket == null && touch != null && host.NativeResult == 0,
                    "Original 912 did not yield while polling its real ordinary Touch owner: " + runtime.Error);
                Require(runtime.Resume(runtime.PendingTicket, 0) == ScenarioRuntimeStatus.Suspended &&
                    IsTouchResultPoll(runtime.PendingTicket), "Original 912 did not poll the pending Touch result again.");
                Require(!touch.IsComplete, "Entering ordinary Touch fabricated a completed result.");
            }
        }

        internal static bool IsTouchResultPoll(ScenarioAsyncTicket ticket) =>
            ticket?.Kind == ScenarioTicketKind.Timer && ticket.Label == "renewalTouchSkinshipResult";

        private static void Property(object target, string name, object value) =>
            typeof(LovePlusRenewalTutorialKissSession).GetProperty(name).SetValue(target, value);
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
