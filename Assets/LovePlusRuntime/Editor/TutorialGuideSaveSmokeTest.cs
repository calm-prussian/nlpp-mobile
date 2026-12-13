#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Section22 storage and ownership boundaries. The schedule and
    /// Retrospect fixtures exercise host transitions, not a natural playthrough.</summary>
    public static class TutorialGuideSaveSmokeTest
    {
        private static readonly DateTime Clock = new DateTime(2026, 11, 5, 12, 0, 0);
        private static int checks;

        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_TUTORIAL_GUIDE_SAVE_OK: " +
            Verify(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static int Verify(string projectRoot)
        {
            checks = 0;
            var root = Path.Combine(Path.GetTempPath(), "loveplus-guide-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                VerifySlots(Path.Combine(root, "slots"));
                VerifyOpaqueBanks(Path.Combine(root, "banks"));
                VerifyInvalidAndMissingPayloads(Path.Combine(root, "invalid"));
                VerifyRetrospect(Path.Combine(root, "retrospect"), projectRoot);
                VerifyCheckpoint(Path.Combine(root, "checkpoint"));
                VerifyFailedSave(Path.Combine(root, "failed"));
                return checks;
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static LovePlusPersistentSession NewSession(LovePlusJsonSaveStore store, string slot = "save01") =>
            new LovePlusPersistentSession(store, slot, localNowProvider: () => Clock);

        private static void VerifySlots(string path)
        {
            var store = new LovePlusJsonSaveStore(path);
            var first = NewSession(store);
            var second = NewSession(store, "save02");
            Need(first.Guide != null && first.Guide.Capture().banks.All(value => value == 0),
                "A real new slot did not construct the eight empty Guide banks.");
            Need(!ReferenceEquals(first.Guide, second.Guide), "Two new slots share one Guide owner.");
            first.Guide.MarkTutorialSeen(3);
            first.Guide.MarkTutorialSeen(306);
            Need(!second.Guide.HasSeenTutorial(3) && !second.Guide.HasSeenTutorial(306),
                "First-slot tutorial writes leaked to the second slot.");
            first.Save();
            second.Guide.MarkTutorialSeen(127);
            second.Save();

            var prior = first.Guide;
            first.Guide.MarkTutorialSeen(126); // Unsaved RAM, deliberately discarded by a real load.
            Need(first.TryLoad() && !ReferenceEquals(prior, first.Guide) && first.Guide.HasSeenTutorial(3) &&
                first.Guide.HasSeenTutorial(306) && !first.Guide.HasSeenTutorial(126),
                "Actual TryLoad reused unsaved Guide RAM instead of the selected slot payload.");
            var loadedSecond = NewSession(store, "save02");
            Need(loadedSecond.TryLoad() && loadedSecond.Guide.HasSeenTutorial(127) &&
                !loadedSecond.Guide.HasSeenTutorial(3) && !loadedSecond.Guide.HasSeenTutorial(306),
                "Actual second-slot load selected another slot's Guide.");
            first.StartNewGame(deleteExistingSave: false);
            Need(first.Guide != null && first.Guide.Capture().banks.All(value => value == 0) &&
                prior.HasSeenTutorial(3), "Starting a new game did not replace only its own RAM owner.");
            Need(first.TryLoad() && first.Guide.HasSeenTutorial(3),
                "Non-destructive new-game preparation overwrote the previous disk Guide.");
            first.DeleteSave();
            Need(!first.TryLoad() && first.Guide.Capture().banks.All(value => value == 0),
                "Deleting a slot retained its previous tutorial owner.");
            Need(loadedSecond.TryLoad() && loadedSecond.Guide.HasSeenTutorial(127),
                "Deleting one slot removed another slot's Guide.");
        }

        private static void VerifyOpaqueBanks(string path)
        {
            var store = new LovePlusJsonSaveStore(path);
            var session = NewSession(store);
            var document = session.Save();
            var bytes = Enumerable.Range(0, LovePlusGuideState.BankBytes)
                .Select(index => unchecked((byte)(index * 73 + 19))).ToArray();
            const int seen = 13;
            var mask = (byte)(1 << (seen & 7));
            bytes[seen >> 3] |= mask;
            bytes[0x27 + (seen >> 3)] &= unchecked((byte)~mask);
            const int appointmentHelp = 71;
            const byte helpMask = 0x80;
            bytes[0xdc] &= unchecked((byte)~helpMask);
            bytes[0xec] &= unchecked((byte)~helpMask);
            var expected = (byte[])bytes.Clone();
            document.guide = new LovePlusGuideSnapshot { version = 1, banks = bytes };
            store.Save("save01", document);
            Need(session.TryLoad() && session.Guide.HasSeenTutorial(seen), "Stored Guide did not restore its seen bank.");
            bytes[80] ^= 0xff;
            Need(session.Guide.Capture().banks.SequenceEqual(expected), "Loaded Guide aliases its serialized input buffer.");
            session.Guide.MarkTutorialSeen(seen);
            Need(session.Guide.Capture().banks.SequenceEqual(expected),
                "Already-seen tutorial reconstructed its cleared second-bank bit or changed opaque banks.");
            var captured = session.Guide.Capture();
            captured.banks[200] ^= 0xff;
            Need(session.Guide.Capture().banks.SequenceEqual(expected), "Guide Capture exposes mutable owner storage.");
            session.Guide.MarkTutorialSeen(-1);
            session.Guide.MarkTutorialSeen(LovePlusGuideState.TutorialCount);
            Need(!session.Guide.HasSeenTutorial(-1) && !session.Guide.HasSeenTutorial(LovePlusGuideState.TutorialCount) &&
                session.Guide.Capture().banks.SequenceEqual(expected), "Invalid tutorial indexes modified original Guide bytes.");

            Need(!session.Guide.HasSeenHelp(appointmentHelp), "Unseen appointment Help was already marked.");
            session.MarkAppointmentChangeHelpSeen();
            expected[0xdc] |= helpMask;
            expected[0xec] |= helpMask;
            Need(session.HasSeenAppointmentChangeHelp && session.Guide.Capture().banks.SequenceEqual(expected),
                "Appointment Help did not write exactly its separate seen/new bits.");

            var roots = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(session.Progression,
                session.ScenarioState, 0, storyMode: session.StoryMode).progression) +
                JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
            session.Save();
            var loaded = NewSession(store);
            Need(loaded.TryLoad() && loaded.HasSeenAppointmentChangeHelp && loaded.Guide.Capture().banks.SequenceEqual(expected),
                "Save/TryLoad did not preserve every byte of all eight Guide banks.");
            Need(roots == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(loaded.Progression,
                loaded.ScenarioState, 0, storyMode: loaded.StoryMode).progression) +
                JsonConvert.SerializeObject(loaded.ScenarioState.CaptureSnapshot()),
                "Guide storage changed Progression or Scenario roots.");
            NoGuide(JObject.FromObject(document.progression), "Progression");
            NoGuide(JObject.FromObject(document.scenario_state), "ScenarioState");
        }

        private static void VerifyInvalidAndMissingPayloads(string path)
        {
            var store = new LovePlusJsonSaveStore(path);
            var session = NewSession(store);
            session.Guide.MarkTutorialSeen(7);
            var valid = session.Save();
            foreach (var bad in new[]
            {
                new LovePlusGuideSnapshot { version = 0, banks = new byte[LovePlusGuideState.BankBytes] },
                new LovePlusGuideSnapshot { version = 2, banks = new byte[LovePlusGuideState.BankBytes] },
                new LovePlusGuideSnapshot { version = 1, banks = null },
                new LovePlusGuideSnapshot { version = 1, banks = new byte[LovePlusGuideState.BankBytes - 1] },
                new LovePlusGuideSnapshot { version = 1, banks = new byte[LovePlusGuideState.BankBytes + 1] }
            })
            {
                var invalid = Clone(valid);
                invalid.guide = bad;
                Expect<FormatException>(() => LovePlusSaveCodec.Serialize(invalid));
                Expect<FormatException>(() => LovePlusSaveCodec.Restore(invalid));
                Expect<FormatException>(() => LovePlusSaveCodec.Deserialize(JsonConvert.SerializeObject(invalid)));
            }
            var missing = JObject.FromObject(valid);
            missing.Remove("guide");
            var unknown = LovePlusSaveCodec.Deserialize(missing.ToString());
            Need(LovePlusSaveCodec.Restore(unknown).Guide == null, "Missing Guide was repaired into known unseen bytes.");
            store.Save("missing", unknown);
            var missingSession = NewSession(store, "missing");
            Need(missingSession.TryLoad() && missingSession.Guide == null,
                "Real load retained the constructor's empty Guide over an unknown saved owner.");
            Need(!missingSession.HasSeenAppointmentChangeHelp, "Old slot incorrectly skipped its first appointment Help.");
            missingSession.MarkAppointmentChangeHelpSeen();
            var acknowledged = missingSession.Save();
            Need(acknowledged.guide == null && acknowledged.legacy_appointment_help_seen,
                "Acknowledging appointment Help invented a Guide for the old slot.");
            var reloaded = NewSession(store, "missing");
            Need(reloaded.TryLoad() && reloaded.Guide == null && reloaded.HasSeenAppointmentChangeHelp,
                "Acknowledged appointment Help was lost when the old slot was reloaded.");
            var explicitNull = Clone(valid);
            explicitNull.guide = null;
            Need(LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(explicitNull))).Guide == null,
                "Explicit null Guide became an empty bank on codec roundtrip.");
        }

        private static void VerifyRetrospect(string path, string projectRoot)
        {
            var store = new LovePlusJsonSaveStore(path);
            var session = CreateLoverHome(store, projectRoot);
            var guide = session.Guide;
            guide.MarkTutorialSeen(20);
            var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(session.Progression,
                session.ScenarioState, 0, storyMode: session.StoryMode).progression);
            guide.MarkTutorialSeen(21);
            Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(session.Progression,
                session.ScenarioState, 0, storyMode: session.StoryMode).progression),
                "Marking a tutorial changed Player/Profile/Progression data.");
            session.Save();
            session.BeginRetrospect(Clock);
            Need(session.Progression.IsRetrospectActive && ReferenceEquals(guide, session.Guide) && guide.HasSeenTutorial(20),
                "Entering Retrospect replaced the shared per-slot Guide.");
            NoGuide(JObject.FromObject(session.Progression.Retrospect), "Retrospect inactive bank");
            guide.MarkTutorialSeen(22);
            session.SelectSavedPlayMode(false, Clock.AddDays(1));
            Need(!session.Progression.IsRetrospectActive && ReferenceEquals(guide, session.Guide) && guide.HasSeenTutorial(22),
                "Switching to the normal bank lost a tutorial seen in Retrospect.");
            guide.MarkTutorialSeen(23);
            session.SelectSavedPlayMode(true, Clock.AddDays(2));
            Need(session.Progression.IsRetrospectActive && ReferenceEquals(guide, session.Guide) && guide.HasSeenTutorial(23),
                "Resuming Retrospect restored an inactive bank's stale Guide.");
            guide.MarkTutorialSeen(24);
            // Existing lifecycle component boundary: rejected native301 then END;
            // no claim that this fixture played the entire Friend route.
            session.Progression.FriendMode.RequestEnding(uint.MaxValue);
            session.Progression.FriendMode.Complete(-1);
            session.StoryMode.CompleteFriendMode();
            session.CompleteRetrospectAfterEnding();
            Need(!session.Progression.IsRetrospectActive && ReferenceEquals(guide, session.Guide) && guide.HasSeenTutorial(24),
                "Retrospect completion rolled Guide back with the normal Player.");
            var expected = guide.Capture().banks;
            session.Save();
            var loaded = NewSession(store);
            Need(loaded.TryLoad() && loaded.Guide.Capture().banks.SequenceEqual(expected),
                "Retrospect's direct durable publication omitted the current Guide.");
            var information = LovePlusSaveCodec.RestoreFileSelectInformation(store.Load("save01"));
            Need(information.Guide != null && information.Guide.Capture().banks.SequenceEqual(expected),
                "FileSelect normal-bank information dropped the Guide owner.");
        }

        private static void VerifyCheckpoint(string path)
        {
            var store = new LovePlusJsonSaveStore(path);
            var session = CreateExecutingOrdinaryEvent(store);
            session.Guide.MarkTutorialSeen(40);
            session.ScenarioState.WriteGlobal(43, 11);
            session.BeginScheduledEventCheckpoint();
            var guide = session.Guide;
            session.BeginEvent("guide-checkpoint-prefix");
            guide.MarkTutorialSeen(41);
            session.ScenarioState.WriteGlobal(43, 99);
            session.AbortEvent();
            var document = session.Save();
            Need(document.scheduled_event_checkpoint != null && LovePlusGuideState.Restore(document.guide).HasSeenTutorial(41),
                "Checkpoint save did not write the current Guide outside the old game boundary.");
            var stale = LovePlusGuideState.CreateNew();
            stale.MarkTutorialSeen(42);
            document.scheduled_event_checkpoint.guide = stale.Capture();
            var restored = LovePlusSaveCodec.Restore(document);
            Need(restored.ScenarioState.ReadGlobal(43) == 11 && restored.Guide.HasSeenTutorial(41) &&
                !restored.Guide.HasSeenTutorial(42), "Codec selected checkpoint Guide instead of the outer section22.");
            var noOuter = Clone(document);
            noOuter.guide = null;
            Need(LovePlusSaveCodec.Restore(noOuter).Guide == null,
                "Missing outer Guide was fabricated from the checkpoint's stale payload.");
            store.Save("autosave", document);
            Need(session.TryLoad() && session.HasScheduledEventCheckpoint && !ReferenceEquals(guide, session.Guide) &&
                session.Guide.HasSeenTutorial(41), "Actual interrupted-save load did not restore outer Guide and checkpoint roots.");
            guide = session.Guide;
            guide.MarkTutorialSeen(43);
            session.ScenarioState.WriteGlobal(43, 100);
            Need(session.RollbackScheduledEventCheckpoint() && ReferenceEquals(guide, session.Guide) &&
                session.Guide.HasSeenTutorial(43) && session.ScenarioState.ReadGlobal(43) == 11,
                "Checkpoint rollback reverted Guide RAM together with private script roots.");
            Need(!session.RollbackScheduledEventCheckpoint() && ReferenceEquals(guide, session.Guide),
                "Repeated rollback replaced or reconstructed the Guide.");
        }

        private static void VerifyFailedSave(string path)
        {
            var store = new LovePlusJsonSaveStore(path);
            var session = NewSession(store);
            session.Guide.MarkTutorialSeen(50);
            session.Save();
            var primary = Path.Combine(path, "save01.json");
            var previous = File.ReadAllBytes(primary);
            var revision = session.Revision;
            var guide = session.Guide;
            guide.MarkTutorialSeen(51);
            var blocker = Path.Combine(path, "save01.tmp");
            Directory.CreateDirectory(blocker);
            Expect<IOException>(() => session.Save());
            Need(ReferenceEquals(guide, session.Guide) && guide.HasSeenTutorial(51) && session.Revision == revision &&
                File.ReadAllBytes(primary).SequenceEqual(previous), "Failed save cleared seen RAM or published a partial slot.");
            Directory.Delete(blocker);
            session.Save();
            var loaded = NewSession(store);
            Need(loaded.TryLoad() && loaded.Guide.HasSeenTutorial(50) && loaded.Guide.HasSeenTutorial(51),
                "Saving again after a real storage failure lost the immediate tutorial write.");
        }

        private static LovePlusPersistentSession CreateLoverHome(LovePlusJsonSaveStore store, string root)
        {
            var session = NewSession(store);
            session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
            session.Progression.FriendMode.Complete(0);
            session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(Clock.Year, Clock.Month, Clock.Day, LovePlusOriginalCalendarDateSeed.Id));
            session.StoryMode.CompleteFriendMode();
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var host = new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            host.InitializeLoverHome(observedTime: Clock);
            return session;
        }

        private static LovePlusPersistentSession CreateExecutingOrdinaryEvent(LovePlusJsonSaveStore store)
        {
            // Reuse the established Friend checkpoint fixture's legal scheduler
            // inputs. No selected token or Guide result is supplied to the VM.
            var session = new LovePlusPersistentSession(store, localNowProvider: () => Clock);
            session.StartNewGame(new LovePlusPlayerProfile("测试", "主人公", "てすと", "しゅじんこう", 7, 22),
                new DateTime(2012, 4, 9));
            var state = session.ScenarioState;
            var random = state.CaptureSnapshot();
            random.random_state = 1; random.random_state_words = Array.Empty<uint>();
            state.RestoreSnapshot(random);
            state.WriteBitFlag(0x94000005u, 1);
            new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
            var host = new LovePlusStoryModeSession(session.Progression, state, session.StoryMode,
                LovePlusStoryModeDemoContent.Create());
            host.BeginOpening(); host.CompleteOpeningAndBuildSchedule(1);
            for (var slot = 0; slot < 4; slot++)
                host.CommitCandidate(slot, session.StoryMode.CurrentDaySchedule.Slots[slot].Candidates
                    .Select((candidate, index) => new { candidate, index })
                    .OrderBy(value => value.candidate.Action.Category == 0x03 ? 0 : 1)
                    .First(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                        !value.candidate.EventState.IsEvent).index);
            host.ConfirmSchedule();
            Need(host.ExecuteNextSlot().IsStoryEvent && session.StoryMode.LastNormalResult.NeedsSettlement,
                "Guide checkpoint test requires a real selected ordinary Friend script boundary.");
            return session;
        }

        private static LovePlusSaveDocument Clone(LovePlusSaveDocument document) =>
            JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(document));

        private static void NoGuide(JContainer root, string label) => Need(!root.DescendantsAndSelf()
            .OfType<JProperty>().Any(property => string.Equals(property.Name, "guide", StringComparison.OrdinalIgnoreCase)),
            label + " captured the independently owned slot Guide.");

        private static void Expect<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { checks++; return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }
    }
}
#endif
