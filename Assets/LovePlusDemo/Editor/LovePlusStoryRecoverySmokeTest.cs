using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using Prompt = LovePlus.Scenario.LovePlusStoryRecoveryPrompt;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStoryRecoverySmokeTest
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-story-recovery-" + Guid.NewGuid().ToString("N"));
            try
            {
                CheckSaves(directory);
                CheckSaveDialog();
                var content = Environment.GetEnvironmentVariable("LOVEPLUS_STORY_RECOVERY_CONTENT");
                if (!string.IsNullOrEmpty(content)) CheckScenarios(content);
                Debug.Log("LOVEPLUS_STORY_RECOVERY_OK lifecycle, routes and rollback");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void CheckSaves(string directory)
        {
            var store = new LovePlusJsonSaveStore(directory);
            var main = Path.Combine(directory, "save01.json");
            var backup = Path.Combine(directory, "save01.bak");
            var originalSession = New(store, "save01");
            originalSession.Progression.FriendMode.Complete(0);
            originalSession.Progression.LoverMode.CompleteConfession(0, originalSession.Progression.Relationship(0),
                originalSession.Progression.Calendar.OriginalDate);
            var opening = originalSession.Save(Now);
            Need(opening.story_session_recovery == null, "Legacy fixture should omit the recovery state.");
            var entry = Load(store, "save01");
            Need(entry.ReviewStorySession(Now, friend: false).Prompt == Prompt.None, "Legacy save showed a warning.");
            entry.ContinueStorySession(entry.ReviewStorySession(Now, friend: false));
            Need(entry.Revision == opening.revision && !File.Exists(backup), "Entry changed the save revision or backup.");
            Need(store.ResolveTitlePreviewSlot("save02") == "save01", "Entry changed the title's saved slot.");
            var continued = store.Load("save01");
            Need(continued.story_session_recovery.Unfinished && continued.saved_at_utc == opening.saved_at_utc,
                "Entry did not mark the slot, or rewrote its gameplay save date.");

            var prompts = new[] { Prompt.FirstReminder, Prompt.RepeatReminder, Prompt.Apology, Prompt.RepeatReminder,
                Prompt.RepeatReminder, Prompt.RepeatReminder, Prompt.RepeatReminder, Prompt.RepeatReminder,
                Prompt.RepeatReminder, Prompt.RepeatApology, Prompt.RepeatReminder, Prompt.RepeatReminder,
                Prompt.RepeatReminder, Prompt.RepeatReminder, Prompt.Apology, Prompt.Apology };
            for (var i = 0; i < prompts.Length; i++)
            {
                var session = Load(store, "save01");
                var review = session.ReviewStorySession(Now.AddHours(1), friend: false);
                Need(review.Prompt == prompts[i], "Wrong relationship reminder at count " + i);
                Need(review.SceneGirl == 0 && review.SceneToken >> 32 == 0x14039d00u,
                    "Recovery route did not use the loaded relationship.");
                Need(store.Load("save01").story_session_recovery.InterruptionCount == i, "Review prematurely changed the count.");
                session.ContinueStorySession(review);
                Need(store.Load("save01").story_session_recovery.InterruptionCount == (i == 15 ? 5 : i + 1),
                    "Continue did not publish the new count.");
            }

            var active = Load(store, "save01");
            var gameplaySave = active.Save(Now.AddHours(2));
            Need(gameplaySave.story_session_recovery.Unfinished &&
                gameplaySave.story_session_recovery.LastGameplaySaveUtc == Now.AddHours(2), "In-place save ended the session.");
            var titleSave = active.SaveTitleState();
            Need(titleSave.story_session_recovery.LastGameplaySaveUtc == Now.AddHours(2), "Title save refreshed the gameplay timestamp.");
            var temporary = Path.Combine(directory, "save01.tmp");
            Directory.CreateDirectory(temporary);
            var beforeFailure = File.ReadAllText(main);
            try
            {
                try
                {
                    active.SaveAndEndStorySession(() => active.Save(Now.AddHours(3)));
                    throw new InvalidOperationException("Blocked save unexpectedly succeeded.");
                }
                catch (IOException) { }
            }
            finally { Directory.Delete(temporary); }
            Need(File.ReadAllText(main) == beforeFailure &&
                active.ReviewStorySession(Now.AddHours(3), friend: false).Prompt == Prompt.RepeatReminder,
                "Failed save ended the session on disk or in memory.");

            var ended = active.SaveAndEndStorySession(() => active.Save(Now.AddHours(3)));
            Need(!ended.story_session_recovery.Unfinished && ended.story_session_recovery.InterruptionCount == 5,
                "Save-and-return failed to preserve history while ending the session.");
            var clean = Load(store, "save01");
            var reopened = clean.ReviewStorySession(Now.AddHours(4), friend: false);
            Need(reopened.Prompt == Prompt.None, "Clean re-entry showed a reminder.");
            clean.ContinueStorySession(reopened);
            Need(store.Load("save01").story_session_recovery.InterruptionCount == 5, "Clean entry incremented the count.");

            var second = New(store, "save02");
            second.Progression.OpeningProfile.SetCharacter(2);
            second.StartNewStorySession(Now);
            second.Save(Now);
            var quietFirst = Load(store, "save02");
            var stale = Load(store, "save02");
            var staleReview = stale.ReviewStorySession(Now, friend: true);
            var first = quietFirst.ReviewStorySession(Now, friend: true);
            Need(first.Prompt == Prompt.FirstReminder, "New game did not start with its slot armed.");
            Need(first.SceneToken == 0x01039d03e8040002ul, "Friend scene did not use the saved girl.");
            quietFirst.ContinueStorySession(first);
            try
            {
                stale.ContinueStorySession(staleReview);
                throw new InvalidOperationException("A stale review unexpectedly overwrote the slot.");
            }
            catch (IOException) { }
            var friend = Load(store, "save02");
            Need(friend.ReviewStorySession(Now.AddDays(30).AddTicks(-1), friend: true).Prompt == Prompt.Apology,
                "Friend reminder or last instant within window failed.");
            var expired = friend.ReviewStorySession(Now.AddDays(30), friend: true);
            Need(expired.Prompt == Prompt.None, "Exact thirty-day boundary still prompted.");
            friend.ContinueStorySession(expired);
            Need(store.Load("save02").story_session_recovery.InterruptionCount == 0 &&
                store.Load("save01").story_session_recovery.InterruptionCount == 5, "Expiration touched another slot.");

            // A later count alone does not establish the earlier apology.
            using var reader = new JsonTextReader(new StringReader(File.ReadAllText(main)))
                { DateParseHandling = DateParseHandling.None };
            var staged = JObject.Load(reader);
            staged["story_session_recovery"]["interruptionCount"] = 9;
            staged["story_session_recovery"]["history"] = 0;
            var fixture = LovePlusSaveCodec.Deserialize(staged.ToString());
            Need(fixture.story_session_recovery.InterruptionCount == 9 && fixture.story_session_recovery.History == 0,
                "The missing-history fixture was not decoded.");
            store.Save("save01", fixture, updateTitleSelection: false);
            var missingHistory = Load(store, "save01");
            var skippedPrompt = missingHistory.ReviewStorySession(Now.AddHours(5), friend: false);
            Need(skippedPrompt.Prompt == Prompt.None, "Later apology ignored missing prerequisites.");
            missingHistory.ContinueStorySession(skippedPrompt);
            Need(store.Load("save01").story_session_recovery.InterruptionCount == 10, "A quiet interruption was not counted.");
        }

        private static LovePlusPersistentSession New(LovePlusJsonSaveStore store, string name) =>
            new(store, name, () => Now.DateTime);

        private static LovePlusPersistentSession Load(LovePlusJsonSaveStore store, string name)
        {
            var session = New(store, name);
            Need(session.TryLoad(), "Fixture save was not readable.");
            return session;
        }

        private static void CheckSaveDialog()
        {
            var root = new GameObject("Story Recovery Smoke", typeof(RectTransform), typeof(Canvas));
            try
            {
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Need(font != null, "Recovery test font is unavailable.");
                var writes = 0;
                var cleanWrites = 0;
                var returns = 0;
                var room = root.AddComponent<LovePlusMyroomSaveDialog>();
                room.Initialize(root.transform, font, () => { writes++; return true; }, () => returns++, null);
                typeof(LovePlusMyroomSaveDialog).GetMethod("UseSaveAndReturn", instance).Invoke(room,
                    new object[] { (Func<bool>)(() => { cleanWrites++; return true; }) });
                var window = root.transform.Find("Myroom Save Dialog/Myroom Save Window").GetComponent<LovePlusInformationDialog>();
                room.Show();
                window.ConfirmButton.onClick.Invoke();
                window.CancelButton.onClick.Invoke();
                Need(writes == 1 && cleanWrites == 0 && returns == 0, "In-place room save selected the clean-exit writer.");
                room.Show();
                window.ConfirmButton.onClick.Invoke();
                window.ConfirmButton.onClick.Invoke();
                Need(writes == 1 && cleanWrites == 1 && returns == 1, "Save-and-return did not finish through its own writer.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void CheckScenarios(string content)
        {
            var scan = LovePlusExternalContentScanner.ScanFast(content);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var banks = new ulong[] { 0x14039d0000000000, 0x0b039d0000000000, 0x01039d0000000000 };
            var paths = 0;
            foreach (var bank in banks)
            {
                for (var route = 1ul; route <= 3; route++)
                    for (var selector = 2ul; selector <= 5; selector++)
                    {
                        var groups = selector == 5 ? new uint[] { 7, 8 } :
                            selector == 4 ? new uint[] { 6 } : Array.Empty<uint>();
                        CheckPath(bank | route << 16 | selector, groups);
                    }
                CheckPath(bank | 0x3e8040002, Array.Empty<uint>());
                CheckPath(bank | 0x3e8040003, new uint[] { 5 });
                CheckPath(bank | 0x10004, new uint[] { 6, 6, 6 }, response: 0xff);
            }
            Debug.Log($"LOVEPLUS_STORY_RECOVERY_SCENARIOS_OK paths={paths}");

            void CheckPath(ulong token, IReadOnlyList<uint> expectedGroups, uint response = 1)
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                var presentation = new LovePlusScenarioPlayerPresentationSink();
                var lines = 0;
                presentation.DialoguePresented += _ => lines++;
                var commands = LovePlusNativeCommands.CreateDefault(presentation);
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureStoryRecoveryResponses",
                    BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { commands });
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                var result = runtime.Start(loaded.ScenarioObject, (ushort)token);
                var choice = 0;
                var linesBeforeAnswer = 0;
                for (var step = 0; result == ScenarioRuntimeStatus.Suspended && step < 240; step++)
                {
                    var ticket = runtime.PendingTicket;
                    if (ticket.Label == "reset-penalty:response")
                    {
                        Need(ticket.Kind == ScenarioTicketKind.Platform && choice < expectedGroups.Count &&
                            ticket.Payload == expectedGroups[choice++], $"Unexpected input for 0x{token:x16}: {ticket}");
                        Need(lines > linesBeforeAnswer, "Response appeared before the character's prompt.");
                        linesBeforeAnswer = lines;
                        result = runtime.Resume(ticket, response);
                    }
                    else result = runtime.Resume(ticket);
                }
                Need(result == ScenarioRuntimeStatus.Completed && choice == expectedGroups.Count && lines > linesBeforeAnswer,
                    $"Recovery 0x{token:x16} failed after {lines} lines and {choice} responses: {runtime.Error}");
                paths++;
            }
        }

        private static void Need(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }
    }
}
