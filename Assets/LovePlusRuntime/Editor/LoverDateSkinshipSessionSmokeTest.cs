using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateSkinshipSessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var scan = LovePlusExternalContentScanner.Scan(string.IsNullOrWhiteSpace(content)
                ? Path.Combine(root, "build/LovePlusContent/v1") : content);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverFashionHistory(state).InitializeNewSave();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, 255);
            var initial = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            initial.progression.profile_confession_date = new DateTime(2012, 4, 9).ToString("O");
            var restored = LovePlusSaveCodec.Restore(initial);
            progression = restored.Progression;
            state = restored.ScenarioState;
            var scheduled = new DateTime(2012, 4, 15, 12, 0, 0);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(scheduled); appointments.SelectSpot(201); appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, scheduled);
            var inputObject = new GameObject("Date interaction touch");
            try
            {
                VerifyDateTouch(state, progression, entry, database, scan, catalog, inputObject);
            }
            finally { UnityEngine.Object.DestroyImmediate(inputObject); }
            Debug.Log("LOVEPLUS_LOVER_DATE_SKINSHIP_SESSION_OK: DateSession stage14 + actual t912 entry + explicit pointer + ordinary Touch wait");
        }

        private static void VerifyDateTouch(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusLoverDateEntryContext entry, LovePlusFriendConditionDatabase database, LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, GameObject inputObject)
        {
            using (var session = new LovePlusLoverDateSession(state, progression,
                new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14), entry, database,
                new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                    { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() }), _ => false,
                (selector, clock) => false))
            using (var freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => { }, generation => { }))
            {
                //The fixture supplies a real stage14 and skill24, whose native
                //mode4 floor permits this route. No result/evaluation is set.
                session.Date.SetPart(14);
                session.Date.SetSelectedSkills(new[] { 24, 28, 28 });
                session.Date.SetResolvedBackground(483);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1403900000010000UL);
                var sink = new LovePlusScenarioPlayerPresentationSink();
                var pointer = inputObject.AddComponent<UnityScenarioTouchSink>();
                pointer.ConfigureProcessInput(() => false, () => true, () => false, null, () => 0);
                pointer.ConfigureHitResolver(_ => 5);
                var pressed = false;
                var commands = LovePlusNativeCommands.CreateDefault(sink, touch: pointer, sceneDataCatalog: loaded.Presentations);
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts);
                LovePlusRenewalTouchOwner touch = null;
                LovePlusLoverDateSkinshipSession interaction = null;
                interaction = new LovePlusLoverDateSkinshipSession(session, () => 0,
                    girl => girl == 0 && loaded.Presentations != null,
                    request =>
                    {
                        if (request.Stage != LovePlusRenewalSkinshipStage.Touch) throw new InvalidOperationException("Unexpected auto-completed stage.");
                        interaction.Host.EnterProgress(request.Id);
                        var context = interaction.Host.CaptureOrdinaryContext();
                        touch = new LovePlusRenewalTouchOwner(0, progression.LoverMode.CharacterType.Value,
                            interaction.Host.RelationshipStage, false, new LovePlusRenewalVoiceCatalog(1), context.ConditionFlags);
                        touch.AcceptedInput += () => interaction.Host.RecordAcceptedInput(request.Id);
                    });
                interaction.Bind(commands, runtime);
                session.BindStage(commands, runtime, _ => throw new InvalidOperationException("Unexpected preparation"),
                    _ => { }, _ => { }, freeTime, interaction.Process);
                if (!ReferenceEquals(session.CurrentStage.Process, interaction.Process) || runtime.LoverSkinshipHost != interaction.Host)
                    throw new InvalidOperationException("Date stage replaced the interaction owners.");
                var nativeTrace = new List<string>();
                runtime.NativeCommandExecuted += (context, result) => nativeTrace.Add(
                    context.Operation.function_id + "=" + result.ReturnValue);
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 1000; step++)
                {
                    var ticket = runtime.PendingTicket;
                    if (RenewalOrdinarySessionsSmokeTest.IsTouchResultPoll(ticket)) break;
                    if (ticket.Kind == ScenarioTicketKind.Touch)
                    {
                        pointer.FeedEditorPointerBegan(new Vector2(25, 40));
                        if (!pointer.IsComplete(ticket) || pointer.GetLastTouchStatus(runtime) != 1)
                            throw new InvalidOperationException("The actual ScriptProcess touch did not accept the controlled pointer.");
                        pressed = true;
                    }
                    status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                }
                if (status != ScenarioRuntimeStatus.Suspended ||
                    !RenewalOrdinarySessionsSmokeTest.IsTouchResultPoll(runtime.PendingTicket) ||
                    interaction.Host.ResultTicket != null ||
                    touch == null || interaction.Host.NativeResult != 0 || interaction.Host.Tutorial)
                    throw new InvalidOperationException("Original t912 entry failed to reach ordinary Touch at " +
                        runtime.CurrentBlockLabel + ": " + runtime.Error + " Commands: " + string.Join(", ", nativeTrace));
                if (!pressed || touch.IsComplete || session.CompletedStages != 0)
                    throw new InvalidOperationException("Input or stage completion was fabricated.");
                var rejected = false;
                try { session.CompleteStage(runtime); } catch (InvalidOperationException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("A suspended ordinary interaction committed its date stage.");
            }
        }
    }
}
