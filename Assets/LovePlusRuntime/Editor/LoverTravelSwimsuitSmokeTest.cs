using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelSwimsuitSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_TRAVEL_SWIMSUIT_OK: " + Verify(Path.GetFullPath(".")));

        public static int Verify(string root)
        {
            //Existing full original swimsuit comparisons include special travel
            //modes and the null temporary/casual-owner path used below.
            LoverSwimsuitSmokeTest.RunAll(root);
            LoverTravelSessionSmokeTest.Verify(root);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var clock = new DateTime(2012, 4, 15, 8, 0, 0);
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var kind = 1; kind <= 3; kind++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                for (uint axis = 0; axis < 4; axis++)
                    state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis), 25);
                var profile = LovePlusPlayerProfile.CreateDefault();
                LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
                LovePlusLoverHerNameSession.InitializeNewPlayer(state);
                state.WriteU8Flag(0x04000885, (uint)kind);
                var appointment = progression.LoverMode.Appointments;
                appointment.BeginDraft(3);
                appointment.SelectDate(clock.AddMinutes(30));
                appointment.CommitDraft(false);
                var source = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch,
                    new LovePlusStoryModeState(profile));
                source.progression.profile_confession_date = clock.AddDays(-6).ToString("O");
                source.story_mode.opening_completed = true;
                source.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
                source.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
                source.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
                source.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>();
                source.story_mode.lover_diary_separated = true;
                var live = LovePlusSaveCodec.Restore(source);
                var beforeLive = LovePlusSaveCodec.Serialize(source);
                using var session = new LovePlusLoverTravelSession(live.ScenarioState, live.Progression, live.StoryMode, clock, database);
                session.OpenHome(clock);
                session.Process.SetBackground(5066, 5066);
                var archive = JsonConvert.SerializeObject(session.Archive);
                var originalClothes = session.HomeOutfit.Visible.Cloth.ToArray();
                var originalVariants = session.HomeOutfit.Visible.Variants.ToArray();
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var presented = 0;
                var locked = true;
                session.ConfigureCommands(registry, clock, presentOutfit: outfit =>
                {
                    Require(ReferenceEquals(outfit, session.HomeOutfit), "Travel presented a different Fashion owner.");
                    presented++;
                }, fashionLocked: _ => locked);
                var runtime = new ScenarioRuntime(session.State, registry)
                    { RejectGenericPortableCommands = true, LoverScriptProcess = session.Process };
                runtime.BindScriptClock(clock);
                Require(Execute(runtime, Call(43, 4, (uint)girl)) == 2 && presented == 0 &&
                    originalClothes.SequenceEqual(session.HomeOutfit.Visible.Cloth), "Travel43 ignored Fashion lock.");
                locked = false;
                Require(Execute(runtime, Call(43, 999, 0x104, (uint)girl)) == 3 && session.HomeOutfit.Context == 4,
                    "Actual43 did not select travel swimsuit context4.");
                Require(session.HomeOutfit.Coordinate.Temporary == null && session.HomeOutfit.Casual != null,
                    "Travel swimsuit invented a Date temporary wardrobe.");
                var swimsuit = session.HomeOutfit.Visible.Cloth.ToArray();
                Execute(runtime, Call(43, 4, (uint)girl));
                Require(swimsuit.SequenceEqual(session.HomeOutfit.Visible.Cloth), "Same live Fashion lost its swim cache.");
                Execute(runtime, Call(43, (uint)(27 + (kind - 1) * 2), (uint)girl));
                Require(presented == 3 && originalClothes.SequenceEqual(session.HomeOutfit.Visible.Cloth) &&
                    originalVariants.SequenceEqual(session.HomeOutfit.Visible.Variants), "Travel clothes did not return from swimsuit.");
                for (uint context = 0; context <= 2; context++)
                {
                    Require(Execute(runtime, Call(43, context, (uint)girl)) == 2 && session.HomeOutfit.Context == context,
                        "Actual43 did not select the requested travel ordinary context.");
                    Require(session.HomeOutfit.Coordinate.Temporary == null && session.HomeOutfit.Casual != null,
                        "Ordinary change lost the live travel wardrobe owners.");
                }
                Execute(runtime, Call(43, (uint)(27 + (kind - 1) * 2), (uint)girl));
                Require(presented == 7 && originalClothes.SequenceEqual(session.HomeOutfit.Visible.Cloth) &&
                    originalVariants.SequenceEqual(session.HomeOutfit.Visible.Variants), "Travel clothes did not return from ordinary contexts.");
                var casualClothes = session.HomeOutfit.Casual.Cloth.ToArray();
                var casualVariants = session.HomeOutfit.Casual.Variants.ToArray();
                for (var repeat = 0; repeat < 2; repeat++)
                {
                    Require(Execute(runtime, Call(43, 26, (uint)girl)) == 2 && session.HomeOutfit.Context == 26,
                        "Actual43 did not select travel special context26.");
                    Require(session.HomeOutfit.Coordinate.Temporary == null &&
                        casualClothes.SequenceEqual(session.HomeOutfit.Casual.Cloth) &&
                        casualVariants.SequenceEqual(session.HomeOutfit.Casual.Variants),
                        "Special travel appearance replaced private casual clothing.");
                    Require(session.HomeOutfit.Visible.Items.Contains(729) && session.HomeOutfit.Visible.Items[2] == -1,
                        "Special travel appearance lost original item insertion/clear ordering.");
                }
                Execute(runtime, Call(43, (uint)(27 + (kind - 1) * 2), (uint)girl));
                Require(presented == 10 && originalClothes.SequenceEqual(session.HomeOutfit.Visible.Cloth) &&
                    originalVariants.SequenceEqual(session.HomeOutfit.Visible.Variants),
                    "Travel clothes did not return after repeated special context26.");
                Require(archive == JsonConvert.SerializeObject(session.Archive), "Clothing change fabricated an archive event.");
                Require(beforeLive == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression,
                    live.ScenarioState, 1, DateTimeOffset.UnixEpoch, live.StoryMode)), "Travel clothing escaped its transaction.");
                var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(session.Progression, session.State, 2, DateTimeOffset.UnixEpoch, session.Story))));
                using var resumed = LovePlusLoverTravelSession.Resume(saved.ScenarioState, saved.Progression, saved.StoryMode, clock, database);
                resumed.OpenHome(clock);
                var resumedCommands = LovePlusNativeCommands.CreateDefault(null);
                resumed.ConfigureCommands(resumedCommands, clock);
                var resumedRuntime = new ScenarioRuntime(resumed.State, resumedCommands)
                    { RejectGenericPortableCommands = true, LoverScriptProcess = resumed.Process };
                resumedRuntime.BindScriptClock(clock);
                Execute(resumedRuntime, Call(43, 4, (uint)girl));
                Require(resumed.HomeOutfit.Context == 4 && resumed.State.ReadU8Flag(0x0400083b) == kind,
                    "Reload did not create an independent valid travel swim owner.");
                if (girl == 0 && kind == 1) VerifyScriptRecorder(resumed, clock);
                checks++;
            }
            return checks;
        }

        private static void VerifyScriptRecorder(LovePlusLoverTravelSession session, DateTime clock)
        {
            const int girl = 0;
            session.Process.SetBackground(5066, 5066);

            void PlayCoordinate(uint coordinate)
            {
                var due = session.Queue.Entries[0];
                var dueClock = clock.Date.AddSeconds(due.DueSeconds);
                if (dueClock > clock) clock = dueClock;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                session.ConfigureCommands(commands, clock, fashionLocked: _ => coordinate != 4);
                var runtime = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                session.BindScript(runtime, due.Token, clock);
                Require(Execute(runtime, Call(43, coordinate, girl)) == 2, "Travel coordinate did not complete.");
                session.CompleteScript(clock);
            }

            PlayCoordinate(4);
            var archived = session.Archive.Record(girl, session.ArchiveIndex);
            Require(LovePlusVisibleFashion.IsRecordedSwimsuit(girl, archived.primary),
                "The actual script did not publish its qualified swimsuit.");
            var imported = archived.primary.Copy();
            imported.Color[0] ^= 1;
            var nextDay = session.Departure.AddDays(1).AddHours(2);
            session.Archive.RecordCompletedScript(girl, session.ArchiveIndex, nextDay, session.Archive.CurrentToken,
                LovePlusLoverTravelTables.LogIndex(girl, session.Kind), imported, new byte[] { 0, 4, 2 });
            PlayCoordinate(0);
            Require(imported.ToNativeDescriptor().SequenceEqual(
                    session.Archive.Record(girl, session.ArchiveIndex).primary.ToNativeDescriptor()),
                "A script without a swimsuit replayed the previous segment's pending descriptor.");
            VerifyReadOnlyReplay(session, girl, nextDay, imported);
        }

        private static void VerifyReadOnlyReplay(LovePlusLoverTravelSession source, uint girl, DateTime clock,
            LovePlusCoordinateAppearance swimsuit)
        {
            var sourceArchive = source.Story.LoverTravel;
            var item = sourceArchive.ReplayEventsOnDate((int)girl, clock).Single();
            var before = JsonConvert.SerializeObject(sourceArchive.CaptureSnapshot());
            var dayOutfit = sourceArchive.Record((int)girl, item.Slot).outfits[1].ToNativeDescriptor();
            using var replay = LovePlusLoverTravelSession.CreateReplay(source.State, source.Progression, source.Story,
                item.Slot, item.Event);
            Require(replay.IsReplay && replay.Process.Replay == 1 && replay.ReplayClock == clock &&
                !replay.CanBeginReturn && replay.HomeOutfit.Visible.ToNativeDescriptor().SequenceEqual(dayOutfit),
                "Travel replay did not open directly on the saved second-day outfit and clock.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var locked = true;
            LovePlusCoordinateAppearance published = null;
            replay.ConfigureCommands(commands, clock, presentOutfit: prepared => published = prepared.Visible,
                fashionLocked: _ => locked, restoreLockedReplayOutfit: appearance => published = appearance);
            var vm = new ScenarioRuntime(replay.State, commands) { RejectGenericPortableCommands = true };
            replay.BindScript(vm, replay.ReplayToken, clock);
            Require(Execute(vm, Call(43, 4, girl)) == 2 && published.ToNativeDescriptor().SequenceEqual(swimsuit.ToNativeDescriptor()),
                "Replay43 did not copy the actual archived swimsuit through the Fashion lock.");
            locked = false;
            Require(Execute(vm, Call(43, 27, girl)) == 2 && published.ToNativeDescriptor().SequenceEqual(dayOutfit),
                "Replay43 used the requested context instead of the archived event date for the day outfit.");

            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, payload: 3);
            commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
            Require(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(65000))) == ScenarioRuntimeStatus.Suspended &&
                !replay.TryReadReplayChoice(ticket, out _) && !replay.TryReadReplayChoice(ticket, out _) &&
                replay.TryReadReplayChoice(ticket, out var answer) && answer == 2,
                "Trip replay did not consume and reject invalid choice bytes before accepting a real option.");
            Require(JsonConvert.SerializeObject(sourceArchive.CaptureSnapshot()) == before,
                "Replay wrote back into the source travel archive.");
            Debug.Log("LOVEPLUS_TRAVEL_ARCHIVE_REPLAY_OK archive import, locked swimsuit, day outfit, original input, no publication.");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
