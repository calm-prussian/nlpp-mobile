#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    public static partial class RetrospectSessionSmokeTest
    {
        [MenuItem("LovePlus/Tests/Retrospect independent owner lifecycle")]
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_RETROSPECT_SESSION_SMOKE_PASS");
        }

        [MenuItem("LovePlus/Tests/Original 3DS Save Import & Tolerance")]
        public static void RunOriginal3dsImportFromCommandLine()
        {
            VerifyOriginal3dsImport();
            VerifyOriginal3dsToleranceAndRegressions();
            typeof(FriendModeParitySmokeTest)
                .GetMethod("VerifyOriginal3dsFriendModeImport", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null);
            typeof(LoverModeParitySmokeTest)
                .GetMethod("VerifyB7Original3dsLoverSectionsImport", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null);
            Debug.Log("LOVEPLUS_3DS_SAVE_IMPORT_SMOKE_PASS");
        }

        public static void RunAll(string root)
        {
            VerifyCounter(root);
            VerifyFlags(root);
            VerifyRoundtrip(root);
            VerifyConfessionIsolationAndRewards(root);
            VerifyOriginal3dsImport();
            VerifyOriginal3dsToleranceAndRegressions();
            VerifyFileSelectModes();
            VerifyRetrospectScheduleAndPost2189Calendar(root);
        }

        private static LovePlusFriendConditionDatabase LoadConditionDatabase(string root)
        {
            var staged = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
            return File.Exists(staged)
                ? LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(staged))
                : LovePlusFriendConditionDatabase.LoadFromResources();
        }

        private static void VerifyCounter(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/player_event_counter_native.json")));
            foreach (var row in fixture["rows"])
            {
                var state = new ScenarioGameState();
                var counter = new LovePlusPlayerEventCounterState(state);
                counter.InitializeNewPlayer(); counter.InitializeNewSharedFlags();
                state.WriteNativeValue(LovePlusPlayerEventCounterState.ValueKey, (uint)row["current"]);
                foreach (var id in new uint[] { 0x04000837, 0x04000839 })
                { state.WriteU8Flag(id, (uint)row["word"]); state.WriteU8Flag(id + 1, (uint)row["word"] >> 8); }
                counter.AddOriginal((int)row["delta"], (int)row["mode"] < 2, (int)row["mode"] == 1);
                CheckCounter(state, counter, row["after"]);
                counter.ApplyPendingRetrospectPoints();
                CheckCounter(state, counter, row["returned"]);
            }
            var absent = new ScenarioGameState();
            Need(!new LovePlusPlayerEventCounterState(absent).TryRead(out _), "Missing old counter became known zero.");
            LovePlusFriendQuestState.AddQuestPoints(absent, 4);
            Need(!new LovePlusPlayerEventCounterState(absent).TryRead(out _), "Legacy unknown initial counter became known after addition.");
        }

        private static void CheckCounter(ScenarioGameState state, LovePlusPlayerEventCounterState counter, JToken row)
        {
            Need(counter.TryRead(out var value) && value == (int)row[0] &&
                state.ReadNativeValue(LovePlusPlayerEventCounterState.PreviousKey) == (uint)row[1] &&
                counter.ReadWord(0x04000837) == (ushort)row[2] && counter.ReadWord(0x04000839) == (ushort)row[3],
                "Original Player+a4 arithmetic or shared words differ: " + row);
        }

        private static void VerifyFlags(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/retrospect_reset_native.json")));
            var state = new ScenarioGameState();
            var writes = fixture["rows"][0]["flag_writes"];
            foreach (var row in writes) state.WriteBitFlag((uint)row[0], 1);
            state.WriteBitFlag(0x04000642, 1);
            foreach (var id in fixture["time_ids"])
                LovePlusFriendTimeFlags.SetDeadline(state, (uint)id, 55, 23, 1);
            LovePlusFriendTimeFlags.SetDeadline(state, 0x0400000e, 99, 23, 0);
            LovePlusRetrospectReset.ApplySharedFlags(state);
            foreach (var row in writes) Need(state.ReadBitFlag((uint)row[0]) == (uint)row[1], "Native Retrospect flag reset differs.");
            foreach (var id in fixture["time_ids"])
                Need(!LovePlusFriendTimeFlags.IsEnabled(state, (uint)id, 1, 0, 1), "Native Retrospect time record was retained.");
            Need(state.ReadBitFlag(0x04000642) == 1 && LovePlusFriendTimeFlags.IsEnabled(state, 0x0400000e, 1, 0, 0),
                "Unrelated shared flags were reset.");
        }

        private static void VerifyRoundtrip(string root)
        {
            var now = new DateTime(2026, 10, 25, 12, 0, 0);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-retrospect-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(path);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var database = LoadConditionDatabase(root);
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host.InitializeLoverHome(observedTime: now);
                var state = persistent.ScenarioState;
                new LovePlusPlayerAbilityState(state).Set(0, 77);
                LovePlusFriendQuestState.AddQuestPoints(state, 17);
                new LovePlusLoverScriptDateHistory(state).Record(now.AddDays(-9));
                state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterE0Key, 213);
                state.WriteNativeValue(0x4c510002u, 31);
                persistent.Progression.LoverMode.Wallet.balance = 789;
                persistent.Progression.PlayerActive.Add(-7);
                persistent.Progression.FriendMode.MailCallbacks.Add10(12);
                for (uint i = 0; i < 4; i++) state.WriteNativeValue(0x4c510197 + i, 41 + i);
                state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 3);
                state.ObserveSharedBandWrite(2);
                var normalActive = JsonConvert.SerializeObject(persistent.Progression.PlayerActive.CaptureSnapshot());
                var normalDay = JsonConvert.SerializeObject(persistent.StoryMode.LoverCurrentDay.CaptureSnapshot());
                var normalMail = persistent.Progression.FriendMode.Communications.Receive(0, 0, 0, 1, 0, 1);
                Need(persistent.Progression.FriendMode.Communications.SetProtected(normalMail.Id, true), "Normal mail fixture protection failed.");
                var normalMailJson = JsonConvert.SerializeObject(persistent.Progression.FriendMode.Communications.Mail);
                var normal = persistent.Save();
                var normalCalendar = JsonConvert.SerializeObject(normal.progression.calendar);
                //Fixture restores the actual preserved Profile+34 from an accepted confession.
                normal.progression.profile_girl = 0;
                store.Save(persistent.SlotName, normal);
                Need(persistent.TryLoad() && persistent.Progression.ProfileGirl == 0, "Normal Profile+34 was not loaded.");
                state = persistent.ScenarioState;
                persistent.BeginRetrospect(now);
                Need(persistent.Progression.IsRetrospectActive && persistent.Progression.LoverMode.NativeMode == 3,
                    "Retrospect did not bind independent replay owners.");
                Need(persistent.Progression.Calendar.Day == 1 && persistent.Progression.Calendar.OriginalDate.Day == 25,
                    "Original Clock day1/shared current date were confused.");
                Need(new LovePlusPlayerAbilityState(state).Get(0) == 0 && persistent.Progression.LoverMode.Wallet.balance == 50 &&
                    persistent.Progression.PlayerActive.Current == 30, "New replay Player constructor/reset differs.");
                Need(state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterE0Key) == 0 && state.ReadNativeValue(0x4c510002u) == 0,
                    "Replay reused normal Clock or Player history.");
                Need(state.ReadNativeValue(0x4c510197) == 0 && state.ReadNativeValue(0x4c510198) == uint.MaxValue && state.ReadNativeValue(0x4c510199) == 0 && state.ReadNativeValue(0x4c51019a) == 0, "Retrospect reused normal NameCodeRecord custom fields.");
                Need(state.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 3 && state.SharedBandSettings.TryRead(out var sharedBand) && sharedBand == 2, "Retrospect reset shared Band owners.");
                state.WriteNativeValue(0x4c510197, 1);
                Need(new LovePlusLoverScriptDateHistory(state).TryRead(0, out var date) && date == null, "Replay Player date FIFO was not reset.");
                Need(new LovePlusPlayerEventCounterState(state).TryRead(out var points) && points == 0,
                    "Replay task counter was not reset independently.");
                LovePlusFriendQuestState.AddQuestPoints(state, 9);
                Need(new LovePlusPlayerEventCounterState(state).ReadWord(0x04000839) == 9,
                    "Native749 failed to record replay task points for return.");
                var mail = persistent.Progression.FriendMode.Communications;
                Need(mail.Capacity == 40 && mail.ProtectionLimit == 0 && mail.Mail.Count == 0, "Alternate Mail bank differs.");
                for (var i = 0; i < 41; i++) mail.Receive(i % 3, i % 40, 0, 1, 0, 1);
                Need(mail.Mail.Count == 40 && mail.Mail.Min(value => value.NativeSequence) == 2 &&
                    !mail.SetProtected(mail.Mail[0].Id, true), "Alternate Mail recycling/protection differs.");
                new LovePlusPlayerAbilityState(state).Set(0, 23);
                persistent.Progression.LoverMode.Wallet.balance = 99;
                state.WriteNativeValue(0x4c510002u, 12);
                persistent.Progression.FriendMode.MailCallbacks.Add10(7);
                state.WriteBitFlag(0x04000642, 1);
                persistent.Save(); Need(persistent.TryLoad(), "Retrospect save did not reload.");
                state = persistent.ScenarioState;
                Need(persistent.Progression.IsRetrospectActive && persistent.Progression.FriendMode.Communications.Mail.Count == 40 &&
                    new LovePlusPlayerAbilityState(state).Get(0) == 23, "Active replay owners did not survive save.");
                var countBefore = state.ReadNativeValue(0x52540002u);
                Expect<InvalidOperationException>(() => persistent.BeginRetrospect(now));
                Expect<InvalidOperationException>(() => persistent.CompleteRetrospectAfterEnding());
                Need(state.ReadNativeValue(0x52540002u) == countBefore, "Rejected entry incremented the replay count.");
                //Component host boundary: original301 rejection followed by VM END.
                //This does not claim a100-day natural scenario playthrough.
                persistent.Progression.FriendMode.RequestEnding(uint.MaxValue);
                persistent.Progression.FriendMode.Complete(-1);
                persistent.StoryMode.CompleteFriendMode();
                persistent.CompleteRetrospectAfterEnding();
                Need(new LovePlusPlayerEventCounterState(state).TryRead(out points) && points == 26 &&
                    new LovePlusPlayerEventCounterState(state).ReadWord(0x04000839) == 0,
                    "Normal Player lost or duplicated replay task-point transfer.");
                Need(!persistent.Progression.IsRetrospectActive && persistent.Progression.LoverMode.IsActive,
                    "Completed replay did not resume Lover mode.");
                Need(new LovePlusPlayerAbilityState(state).Get(0) == 77 && persistent.Progression.LoverMode.Wallet.balance == 789 &&
                    JsonConvert.SerializeObject(persistent.Progression.PlayerActive.CaptureSnapshot()) == normalActive,
                    "Replay overwrote normal Player state.");
                Need(state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterE0Key) == 213 && state.ReadNativeValue(0x4c510002u) == 31,
                    "Replay overwrote normal Clock/history.");
                for (uint i = 0; i < 4; i++) Need(state.ReadNativeValue(0x4c510197 + i) == 41 + i, "Retrospect lost normal NameCodeRecord custom field.");
                Need(JsonConvert.SerializeObject(persistent.Progression.FriendMode.Communications.Mail) == normalMailJson &&
                    persistent.Progression.FriendMode.Communications.Capacity == 120 && persistent.Progression.FriendMode.MailCallbacks.Value10 == 12, "Replay replaced normal Mail.");
                Need(JsonConvert.SerializeObject(persistent.StoryMode.LoverCurrentDay.CaptureSnapshot()) == normalDay &&
                    JsonConvert.SerializeObject(persistent.Save().progression.calendar) == normalCalendar,
                    "Replay replaced normal Action/Clock date.");
                Need(state.ReadBitFlag(0x04000642) == 1 && new LovePlusLoverScriptDateHistory(state).TryRead(0, out date) && date == now.AddDays(-9),
                    "Shared change or normal Player FIFO was lost.");
                Need(persistent.TryLoad(), "Returned normal save failed reload.");
                persistent.BeginRetrospect(now);
                Need(persistent.Progression.LoverMode.Wallet.balance == 99 && new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0) == 0 &&
                    persistent.ScenarioState.ReadNativeValue(0x4c510002u) == 12 && persistent.Progression.FriendMode.MailCallbacks.Value10 == 7,
                    "Second attempt reconstructed retained replay Player state.");
                Need(persistent.Progression.FriendMode.Communications.Mail.Count == 0 && persistent.ScenarioState.ReadNativeValue(0x52540002u) == 2,
                    "Second attempt failed alternate reset/count boundary.");
                var invalid = persistent.Save(); invalid.progression.friend_mode.retrospect_mail_bank = false;
                Expect<FormatException>(() => LovePlusSaveCodec.Restore(invalid));
                var targetType = (persistent.Progression.LoverMode.CharacterType.Value + 1) % 4;
                persistent.Progression.Relationship(0).SetCharacterType(targetType);
                persistent.Progression.FriendMode.RequestEnding(0);
                persistent.Progression.FriendMode.Complete(0);
                persistent.StoryMode.CompleteFriendMode();
                persistent.BeginEvent("retrospect-unfinished-vm");
                Expect<InvalidOperationException>(() => persistent.CompleteRetrospectAfterEnding());
                persistent.CompleteEvent();
                persistent.CompleteRetrospectAfterEnding();
                Need(new LovePlusPlayerEventCounterState(persistent.ScenarioState).TryRead(out points) && points == 26,
                    "Repeated replay completion transferred the same task points twice.");
                Need(persistent.Progression.LoverMode.CharacterType == targetType && persistent.Progression.LoverMode.GirlId == 0,
                    "Same-girl native301 did not copy the replay personality at END.");
                var baseline = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                Directory.Delete(path, true); File.WriteAllText(path, "blocked store directory");
                persistent.BeginRetrospect(now);
                Need(persistent.Progression.IsRetrospectActive && baseline != JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(
                    persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode)),
                    "Entering a replay must publish its owners in memory even when storage is blocked.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); else if (File.Exists(path)) File.Delete(path); }
        }

        private static void VerifyConfessionIsolationAndRewards(string root)
        {
            var now = new DateTime(2026, 11, 2, 12, 0, 0);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-retrospect-coda-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(path);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var database = LoadConditionDatabase(root);
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database))
                { CurrentNativeTime = () => now };
                host.InitializeLoverHome(observedTime: now);
                // Preserve normal Lover cooking skill (99) and initial Manaka personality before Retrospect.
                var initialPersonality = persistent.Progression.LoverMode.CharacterType.Value;
                persistent.ScenarioState.WriteU8Flag(0x04000137u, 99);
                var normalDoc = persistent.Save();
                normalDoc.progression.profile_girl = 0;
                store.Save(persistent.SlotName, normalDoc);
                Need(persistent.TryLoad(), "Normal Lover fixture reload.");

                persistent.BeginRetrospect(now);
                host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database))
                { CurrentNativeTime = () => now };
                // Mutate Manaka's Friend personality in Retrospect, then trigger Rinko (girl 1) coda + Retrospect declaration ending on day 70.
                persistent.Progression.Relationship(0).SetCharacterType((initialPersonality + 1) % 4);
                persistent.ScenarioState.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 70u);
                persistent.ScenarioState.WriteBitFlag(0x8b000036u, 1); // Rinko ordinary coda flag
                persistent.StoryMode.BeginDayBoundaryEvent(new LovePlusEventState(1, 0, 0x0b00020000040000ul, 1));
                host.CompleteScheduledEvent();
                Need(persistent.ScenarioState.ReadU8Flag(0x04000137u) == 99 && persistent.Progression.ProfileGirl == 0,
                    "Retrospect ordinary event overwrote shared Lover cooking skills or copied Profile+34.");
                // Clear ordinary coda flag so we test t143/k143 different-girl ending (253254 marker + native301(1)).
                persistent.ScenarioState.WriteBitFlag(0x8b000036u, 0);
                persistent.ScenarioState.WriteBitFlag(0x8b0031b4u, 1); // k143 declaration marker
                persistent.ScenarioState.WriteBitFlag(0x3000032u, 1); // 3c4b48 cleanup target
                persistent.ScenarioState.WriteU8Flag(0x300000au, 7); // 3c4b48 U8 cleanup target
                persistent.Progression.FriendMode.RequestEnding(1);
                persistent.Progression.FriendMode.Complete(1);
                persistent.StoryMode.CompleteFriendMode();
                persistent.CompleteRetrospectAfterEnding();

                Need(persistent.Progression.LoverMode.GirlId == 0 &&
                    persistent.Progression.LoverMode.CharacterType == initialPersonality,
                    "Different-girl Retrospect ending overwrote normal Lover personality.");
                Need(persistent.ScenarioState.ReadU8Flag(0x04000137u) == 99,
                    "Retrospect return corrupted normal Lover cooking skill.");
                Need(new LovePlusLoverSpecialItemState(persistent.ScenarioState).TryOwns(142u, out var owns142) && owns142,
                    "Day <= 70 Retrospect declaration did not grant special item 142.");
                Need(persistent.ScenarioState.ReadBitFlag(0x040003a5u) == 0,
                    "Different-girl Retrospect ending without personality change set 0x040003a5.");
                Need(persistent.ScenarioState.ReadBitFlag(0x3000032u) == 0 &&
                    persistent.ScenarioState.ReadU8Flag(0x300000au) == 0,
                    "3c4b48 completion cleanup did not clear Friend outing/quest flags.");

                // Second attempt: day 100 same-girl Retrospect declaration WITH personality change -> item 143 + 0x040003a5 = 1.
                persistent.BeginRetrospect(now);
                var changedType = (initialPersonality + 2) % 4;
                persistent.Progression.Relationship(0).SetCharacterType(changedType);
                persistent.ScenarioState.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 100u);
                persistent.ScenarioState.WriteBitFlag(0x9400316au, 1); // t143 declaration marker
                persistent.Progression.FriendMode.RequestEnding(0);
                persistent.Progression.FriendMode.Complete(0);
                persistent.StoryMode.CompleteFriendMode();
                persistent.CompleteRetrospectAfterEnding();
                Need(persistent.Progression.LoverMode.CharacterType == changedType &&
                    persistent.ScenarioState.ReadBitFlag(0x040003a5u) == 1 &&
                    new LovePlusLoverSpecialItemState(persistent.ScenarioState).TryOwns(143u, out var owns143) && owns143,
                    "Same-girl day 100 Retrospect declaration did not sync personality, set 0x040003a5, and grant item 143.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }

        private static void VerifyOriginal3dsImport()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-3ds-retro-" + Guid.NewGuid().ToString("N"));
            try
            {
                var archiveDir = Path.Combine(root, "3ds");
                var saveRoot = Path.Combine(root, "unity");
                Directory.CreateDirectory(archiveDir);
                Directory.CreateDirectory(saveRoot);
                WriteSynthetic3dsArchive(archiveDir);

                var assembly = typeof(LovePlusJsonSaveStore).Assembly;
                var archiveType = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
                var importerType = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true);
                var archive = archiveType.GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { archiveDir, null });
                var convert = importerType.GetMethod("Convert", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var store = new LovePlusJsonSaveStore(saveRoot);

                // Slot 0: mode 3 (unfinished Retrospect, day 15, ability0=42, wallet=321, 1 incoming + 1 outgoing Retrospect mail, count=3).
                var doc0 = (LovePlusSaveDocument)convert.Invoke(null, new object[] { archive, 0, store });
                Need(store.TryImportEmptySlot("save01", doc0), "Import mode 3 slot into save01.");
                var session = new LovePlusPersistentSession(store, "save01", localNowProvider: () => new DateTime(2026, 11, 5, 10, 0, 0));
                Need(session.TryLoad() && !session.Progression.IsRetrospectActive &&
                    session.Progression.LoverMode.IsActive && session.Progression.LoverMode.NativeMode == 2 &&
                    new LovePlusPlayerAbilityState(session.ScenarioState).Get(0) == 88 &&
                    session.Progression.LoverMode.Wallet.balance == 654,
                    "Imported mode 3 normal Lover bank did not heal to mode2 or lost normal ability/wallet.");
                Need(new LovePlusRetrospectProgress(session.ScenarioState).TryRead(out var active, out var count) &&
                    active == 1 && count == 3,
                    "Imported mode 3 did not preserve header +0x51/+0x52 Retrospect progress.");

                // Switch to Retrospect in FileSelect without resetting or incrementing count!
                session.SelectSavedPlayMode(true, new DateTime(2026, 11, 5, 10, 0, 0));
                Need(session.Progression.IsRetrospectActive && session.Progression.Calendar.Day == 15 &&
                    new LovePlusPlayerAbilityState(session.ScenarioState).Get(0) == 42 &&
                    session.Progression.LoverMode.Wallet.balance == 321 &&
                    new LovePlusRetrospectProgress(session.ScenarioState).TryRead(out active, out count) &&
                    active == 1 && count == 3,
                    "Switching imported mode 3 to Retrospect did not restore section 18 state without reset.");
                var retroComms = session.Progression.FriendMode.Communications;
                Need(retroComms.IsRetrospectBank && retroComms.Capacity == 40 && retroComms.Mail.Count == 2 &&
                    retroComms.PendingMail.Count == 1,
                    "Imported section 15 alternate Retrospect mailbox or pending queue was lost.");
                var incoming = retroComms.Mail.Single(m => m.Direction == LovePlusFriendMailDirection.Incoming);
                Need(incoming.IsReplied && incoming.NativeSequence == 7,
                    "Imported Retrospect mail reply chain did not resolve.");
                var tryMeta = importerType.GetMethod("TryReadOriginalMailMetadata",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var metaArgs = new object[] { session.ScenarioState, incoming, null };
                Need((bool)tryMeta.Invoke(null, metaArgs), "Imported Retrospect mail metadata lookup failed.");

                // Slot 1: mode 2 with historical completed Retrospect count=2 and retained section 18 wallet=555.
                var doc1 = (LovePlusSaveDocument)convert.Invoke(null, new object[] { archive, 1, store });
                Need(store.TryImportEmptySlot("save02", doc1), "Import mode 2 with Retrospect history into save02.");
                var session2 = new LovePlusPersistentSession(store, "save02", localNowProvider: () => new DateTime(2026, 11, 5, 10, 0, 0));
                Need(session2.TryLoad() && session2.Progression.LoverMode.NativeMode == 2 &&
                    new LovePlusRetrospectProgress(session2.ScenarioState).TryRead(out active, out count) &&
                    active == 0 && count == 2,
                    "Imported mode 2 did not preserve historical Retrospect entry count.");
                session2.SelectSavedPlayMode(true, new DateTime(2026, 11, 5, 10, 0, 0));
                Need(session2.Progression.IsRetrospectActive && session2.Progression.LoverMode.Wallet.balance == 555 &&
                    new LovePlusRetrospectProgress(session2.ScenarioState).TryRead(out active, out count) &&
                    active == 1 && count == 3,
                    "Starting new Retrospect on imported mode 2 did not reuse retained section 18 wallet or increment count to 3.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void VerifyOriginal3dsToleranceAndRegressions()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-3ds-tolerance-" + Guid.NewGuid().ToString("N"));
            try
            {
                var rawDir = Path.Combine(root, "raw");
                var saveRoot = Path.Combine(root, "saves");
                Directory.CreateDirectory(rawDir);
                Directory.CreateDirectory(saveRoot);
                WriteSynthetic3dsArchive(rawDir);

                // 1) Reproduce savedata4 = 0x100 copy of savedata0, slot 0 mailherName>=5 at +0x0e with nameKind=1 at +0x0f,
                //    NPC mail with +0x14=0xFF, 1 malformed mail row (id=9999), and slot 1 mode=2 with retrospectActive=1.
                File.Copy(Path.Combine(rawDir, "savedata0"), Path.Combine(rawDir, "savedata4"), overwrite: true);

                var slot0Sec12Path = Path.Combine(rawDir, "savedata18");
                var slot0Sec12 = File.ReadAllBytes(slot0Sec12Path);
                slot0Sec12[4] = 2; // normal Lover Mode
                File.WriteAllBytes(slot0Sec12Path, slot0Sec12);
                var slot0Sec0Path = Path.Combine(rawDir, "savedata6");
                var slot0Sec0 = File.ReadAllBytes(slot0Sec0Path);
                slot0Sec0[0x51] = 0;
                File.WriteAllBytes(slot0Sec0Path, slot0Sec0);

                var slot0MailPath = Path.Combine(rawDir, "savedata21");
                var slot0Mail = File.ReadAllBytes(slot0MailPath);
                // Inbox slot 0 (+0x0c): heroine calling name +0x0e = 28 (>=5), player calling kind +0x0f = 1, code +0x10 = 662.
                slot0Mail[0x0c] = 6; slot0Mail[0x0c + 1] = 8; slot0Mail[0x0c + 2] = 16; slot0Mail[0x0c + 3] = 15;
                slot0Mail[0x0c + 4] = 125;
                slot0Mail[0x0c + 8] = 1;
                slot0Mail[0x0c + 0x0e] = 28;
                slot0Mail[0x0c + 0x0f] = 1;
                slot0Mail[0x0c + 0x10] = 0x96; slot0Mail[0x0c + 0x11] = 0x02; // 662
                slot0Mail[0x0c + 0x14] = 0;
                slot0Mail[0x0c + 0x15] = 0x49;
                // Inbox slot 1 (+0x0c + 0x47): NPC/system mail with +0x14 = 0xFF.
                var npcOff = 0x0c + 0x47;
                slot0Mail[npcOff] = 6; slot0Mail[npcOff + 1] = 7; slot0Mail[npcOff + 2] = 12; slot0Mail[npcOff + 3] = 0;
                slot0Mail[npcOff + 4] = 126;
                slot0Mail[npcOff + 8] = 2;
                slot0Mail[npcOff + 0x14] = 0xff;
                slot0Mail[npcOff + 0x15] = 0x08;
                // Inbox slot 2 (+0x0c + 0x8e): malformed mail ID 9999 -> must be skipped with warning, not abort!
                var badOff = 0x0c + 0x8e;
                slot0Mail[badOff + 4] = 127;
                slot0Mail[badOff + 8] = 0x0f; slot0Mail[badOff + 9] = 0x27; // 9999
                slot0Mail[badOff + 0x14] = 0;
                slot0Mail[badOff + 0x15] = 0x08;
                // Zero out mail send clock (+0x06..+0x0b) to ensure uninitialized send clock does not throw.
                for (var b = 6; b < 12; b++) slot0Mail[b] = 0;
                File.WriteAllBytes(slot0MailPath, slot0Mail);

                // Slot 1: mode == 2 && retrospectActive == 1 (switched from unfinished Retrospect back to normal Lover Mode),
                // with uninitialized 3DS SDK MAX_DATETIME sentinel (2189-12-31 23:59:59.999) in Section 18 retroPlan + 4.
                var slot1Sec0Path = Path.Combine(rawDir, "savedata31");
                var slot1Sec0 = File.ReadAllBytes(slot1Sec0Path);
                slot1Sec0[0x51] = 1; // retrospectActive = 1 while Section 12 mode = 2!
                slot1Sec0[0x52] = 4; slot1Sec0[0x53] = 0; // retrospectCount = 4
                File.WriteAllBytes(slot1Sec0Path, slot1Sec0);
                var slot1Sec18Path = Path.Combine(rawDir, "savedata49");
                var slot1Sec18 = File.ReadAllBytes(slot1Sec18Path);
                slot1Sec18[0x5d7 + 4] = 0x8d; slot1Sec18[0x5d7 + 5] = 0x08; slot1Sec18[0x5d7 + 6] = 0; slot1Sec18[0x5d7 + 7] = 0; // 2189
                slot1Sec18[0x5d7 + 8] = 12; slot1Sec18[0x5d7 + 9] = 31;
                slot1Sec18[0x5d7 + 11] = 23; slot1Sec18[0x5d7 + 12] = 59; slot1Sec18[0x5d7 + 13] = 59;
                slot1Sec18[0x5d7 + 14] = 0xe7; slot1Sec18[0x5d7 + 15] = 0x03; // 999 ms
                File.WriteAllBytes(slot1Sec18Path, slot1Sec18);

                // Delete unoccupied Slot 2 files (savedata56..80) and pack into a ZIP with Windows '\' paths + __MACOSX junk.
                for (var s = 56; s <= 80; s++) File.Delete(Path.Combine(rawDir, "savedata" + s));
                var zipPath = Path.Combine(root, "windows-style.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    var macJunk = zip.CreateEntry("__MACOSX/export/._savedata0");
                    using (var js = macJunk.Open()) js.Write(new byte[] { 0, 5, 22, 7 }, 0, 4);
                    foreach (var file in Directory.GetFiles(rawDir))
                    {
                        var entry = zip.CreateEntry("export\\" + Path.GetFileName(file));
                        using var es = entry.Open();
                        var data = File.ReadAllBytes(file);
                        es.Write(data, 0, data.Length);
                    }
                }

                var assembly = typeof(LovePlusJsonSaveStore).Assembly;
                var archiveType = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
                var importerType = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true);
                var readMethod = archiveType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic);
                var importMethod = importerType.GetMethod("Import", BindingFlags.Static | BindingFlags.NonPublic);
                var tryMeta = importerType.GetMethod("TryReadOriginalMailMetadata", BindingFlags.Static | BindingFlags.NonPublic);

                var zipArchive = readMethod.Invoke(null, new object[] { zipPath, null });
                var store = new LovePlusJsonSaveStore(saveRoot);

                // Import Slot 0 (mail offsets + NPC 0xFF + skipped bad mail + savedata4 0x100).
                var res0 = importMethod.Invoke(null, new object[] { zipArchive, 0, store, "save01" });
                var resType = res0.GetType();
                var published0 = (bool)resType.GetField("Published", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(res0);
                var warnings0 = (List<string>)resType.GetField("Warnings", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(res0);
                Need(published0, "Tolerant Slot 0 import did not publish.");
                Need(warnings0.Any(w => w.Contains("跳过 1 封异常邮件")),
                    "Expected skipped malformed mail warning, got: " + string.Join("; ", warnings0));
                var loaded0 = new LovePlusPersistentSession(store, "save01");
                Need(loaded0.TryLoad() && loaded0.Progression.LoverMode.IsActive, "Tolerant Slot 0 failed cold-load.");
                var mails0 = loaded0.Progression.FriendMode.Communications.Mail;
                Need(mails0.Count == 2, $"Expected 2 valid mails after skipping 1 bad mail, got {mails0.Count}.");
                var m125 = mails0.Single(m => m.NativeSequence == 125);
                Need(m125.NativePlayerNameType == 1 && m125.NativePlayerNameCode == 662,
                    $"Mail row[0x0f]/row[0x10] player calling name kind/code mismatch: {m125.NativePlayerNameType}/{m125.NativePlayerNameCode}.");
                var m126 = mails0.Single(m => m.NativeSequence == 126);
                var metaArgs = new object[] { loaded0.ScenarioState, m126, null };
                Need((bool)tryMeta.Invoke(null, metaArgs), "TryReadOriginalMailMetadata failed on NPC 0xFF mail.");

                // Import Slot 1 (mode == 2 && retrospectActive == 1).
                var res1 = importMethod.Invoke(null, new object[] { zipArchive, 1, store, "save02" });
                Need((bool)resType.GetField("Published", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(res1),
                    "Slot 1 (mode==2 && retrospectActive==1) failed to import.");
                var loaded1 = new LovePlusPersistentSession(store, "save02", localNowProvider: () => new DateTime(2026, 11, 5, 10, 0, 0));
                Need(loaded1.TryLoad() && loaded1.Progression.LoverMode.NativeMode == 2 &&
                    new LovePlusRetrospectProgress(loaded1.ScenarioState).TryRead(out var act1, out var cnt1) &&
                    act1 == 1 && cnt1 == 4,
                    "Imported mode==2 && retrospectActive==1 lost Lover mode or Retrospect active/count.");
                loaded1.SelectSavedPlayMode(true, new DateTime(2026, 11, 5, 10, 0, 0));
                Need(loaded1.Progression.IsRetrospectActive && loaded1.Progression.Calendar.Day == 15 &&
                    loaded1.Progression.Calendar.OriginalDate.Year == 2026 &&
                    loaded1.Progression.LoverMode.Wallet.balance == 555 &&
                    new LovePlusRetrospectProgress(loaded1.ScenarioState).TryRead(out act1, out cnt1) &&
                    act1 == 1 && cnt1 == 4,
                    "Resuming unfinished Retrospect from mode==2 && retrospectActive==1 reset, incremented count, or used 2189 MAX_DATETIME sentinel.");

                // 2) Corrupt Section 18 on a mode == 3 save + attach mismatched SD ExtData -> must still import main Lover save with warnings!
                var corruptDir = Path.Combine(root, "corrupt-sec18");
                Directory.CreateDirectory(corruptDir);
                WriteSynthetic3dsArchive(corruptDir);
                var badSec18 = new byte[0xa00];
                badSec18[0] = 99; // invalid Section 18 version
                File.WriteAllBytes(Path.Combine(corruptDir, "savedata24"), badSec18);
                var unpairedSd = new byte[0x100];
                unpairedSd[0] = (byte)'N'; unpairedSd[1] = (byte)'L'; unpairedSd[2] = (byte)'P'; unpairedSd[3] = (byte)'P';
                unpairedSd[4] = 0x12; unpairedSd[5] = 0x34;
                File.WriteAllBytes(Path.Combine(corruptDir, "NLPP00000"), unpairedSd);

                var corruptArchive = readMethod.Invoke(null, new object[] { corruptDir, null });
                var resCorrupt = importMethod.Invoke(null, new object[] { corruptArchive, 0, store, "save03" });
                var warningsCorrupt = (List<string>)resType.GetField("Warnings", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(resCorrupt);
                Need((bool)resType.GetField("Published", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(resCorrupt) &&
                    !(bool)resType.GetField("HasSd", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(resCorrupt),
                    "Corrupt Section 18 + mismatched SD failed to degrade to main Lover save.");
                Need(warningsCorrupt.Any(w => w.Contains("不配对")) && warningsCorrupt.Any(w => w.Contains("回想分支")),
                    "Expected unpaired SD and skipped Retrospect warnings, got: " + string.Join("; ", warningsCorrupt));
                var loadedCorrupt = new LovePlusPersistentSession(store, "save03");
                Need(loadedCorrupt.TryLoad() && loadedCorrupt.Progression.LoverMode.IsActive &&
                    loadedCorrupt.Progression.LoverMode.NativeMode == 2,
                    "Degraded mode 3 with corrupt Section 18 did not heal to playable Lover Mode.");

                // Verify UI gate allows importing when ExtensionStatus == MismatchedIdentifier (skips SD instead of blocking).
                var uiHost = new GameObject("ImportUiGateSmoke", typeof(RectTransform), typeof(Canvas));
                try
                {
                    var ui = uiHost.AddComponent<LovePlusDataManagementUi>();
                    var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 12);
                    ui.Initialize(font, _ => null, _ => { }, () => { }, store, i => "save" + (i + 1).ToString("00"));
                    ui.ShowImport();
                    typeof(LovePlusDataManagementUi).GetMethod("UseImportArchive", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(ui, new[] { corruptArchive });
                    var buttons = uiHost.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                    buttons.Single(b => b.name == "Original Slot 0").onClick.Invoke();
                    buttons = uiHost.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                    buttons.Single(b => b.name == "Destination Slot 5").onClick.Invoke();
                    buttons = uiHost.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                    Need(buttons.Single(b => b.name == "Import Save").IsInteractable(),
                        "Import Save button remained disabled on MismatchedIdentifier archive instead of allowing main-save import.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(uiHost);
                }

                // 3) Optional read-only real user save ZIP verification (when LOVEPLUS_USER_SAVE_ZIP is set).
                var userZip = Environment.GetEnvironmentVariable("LOVEPLUS_USER_SAVE_ZIP");
                if (!string.IsNullOrWhiteSpace(userZip) && File.Exists(userZip))
                {
                    var userSaveRoot = Path.Combine(root, "user-zip-saves");
                    Directory.CreateDirectory(userSaveRoot);
                    var userStore = new LovePlusJsonSaveStore(userSaveRoot);
                    var userArchive = readMethod.Invoke(null, new object[] { userZip, null });
                    var isOccupied = archiveType.GetMethod("IsOccupied", BindingFlags.Instance | BindingFlags.NonPublic);
                    var importedSlots = 0;
                    for (var s = 0; s < 3; s++)
                    {
                        if (!(bool)isOccupied.Invoke(userArchive, new object[] { s })) continue;
                        var dest = "save0" + (s + 1);
                        var uRes = importMethod.Invoke(null, new object[] { userArchive, s, userStore, dest });
                        Need((bool)resType.GetField("Published", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(uRes),
                            $"User save slot {s} failed to publish.");
                        var uWarnings = (List<string>)resType.GetField("Warnings", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(uRes);
                        var uSession = new LovePlusPersistentSession(userStore, dest);
                        Need(uSession.TryLoad(), $"User save slot {s} failed cold-load.");
                        importedSlots++;
                        Debug.Log($"LOVEPLUS_USER_SAVE_SLOT_{s}_OK: mode={uSession.Progression.LoverMode.NativeMode}, " +
                            $"lover={uSession.Progression.LoverMode.IsActive}, " +
                            $"mails={uSession.Progression.FriendMode.Communications.Mail.Count}, " +
                            $"warnings={uWarnings.Count}");
                    }
                    Need(importedSlots > 0, "No occupied slots found in LOVEPLUS_USER_SAVE_ZIP.");
                }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void WriteSynthetic3dsArchive(string dir)
        {
            int[] commonSizes = { 0x100, 0x51, 0x1c, 0x5e00, 0x1c, 0x200 };
            int[] sectionSizes =
            {
                0x73, 0xaa, 0xc6, 0x3c0, 0x1fc, 0x1fc, 0x14d, 0x1400, 0x1e4c, 0x2864,
                0x304, 0x2000, 0x5e4, 0x43, 0xd2d, 0x3f07, 0x41, 0x400, 0xa00, 0x800,
                0x70, 0x548, 0x29b, 0x152, 0x6b
            };
            void WriteU16(byte[] b, int o, ushort v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
            void WriteU32(byte[] b, int o, uint v)
            { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
            void WriteClock(byte[] b, int o, int y, byte m, byte d, byte h, byte min)
            { WriteU32(b, o, (uint)y); b[o + 4] = m; b[o + 5] = d; b[o + 7] = h; b[o + 8] = min; }
            void WriteAscii(byte[] b, int o, string s)
            { var raw = System.Text.Encoding.UTF8.GetBytes(s); Array.Copy(raw, 0, b, o, raw.Length); }

            for (var i = 0; i < commonSizes.Length; i++)
            {
                var b = new byte[commonSizes[i]];
                if (i == 0) WriteAscii(b, 0, "LP2H69");
                if (i == 3 || i == 4) WriteU32(b, 0, 1);
                File.WriteAllBytes(Path.Combine(dir, "savedata" + i), b);
            }
            for (var slot = 0; slot < 3; slot++)
            {
                var secs = sectionSizes.Select(sz => new byte[sz]).ToArray();
                WriteU32(secs[0], 0, 4);
                WriteU32(secs[1], 0, 1);
                WriteU32(secs[2], 0, 1);
                WriteU32(secs[6], 0, 2);
                WriteU32(secs[8], 0, 10);
                WriteU32(secs[9], 0, 5);
                WriteU32(secs[12], 0, 2);
                WriteU32(secs[18], 0, 0);
                if (slot < 2)
                {
                    secs[0][4] = 1; // occupied
                    WriteClock(secs[0], 0x0c, 2026, 4, 10, 9, 0);
                    WriteClock(secs[0], 0x18, 2026, 10, 20, 18, 0);
                    WriteClock(secs[0], 0x30, 2026, 10, 20, 18, 0);
                    secs[0][0x4c] = 2;
                    secs[0][0x51] = (byte)(slot == 0 ? 1 : 0);
                    WriteU16(secs[0], 0x52, (ushort)(slot == 0 ? 3 : 2));
                    WriteClock(secs[1], 0x1a, 2026, 10, 20, 18, 30);

                    void FillProfile(byte[] prof, int girl)
                    {
                        WriteU32(prof, 0, 1);
                        WriteAscii(prof, 4, "Taro"); WriteAscii(prof, 0x14, "Yamada");
                        WriteAscii(prof, 0x24, "たろう"); WriteAscii(prof, 0x44, "やまだ");
                        WriteAscii(prof, 0x64, "Taro");
                        prof[0x84] = 5; prof[0x85] = 15;
                        WriteU32(prof, 0x92, 1);
                        WriteU32(prof, 0x96, (uint)girl);
                        WriteClock(prof, 0x9a, 2026, 7, 1, 16, 0);
                    }
                    FillProfile(secs[2], 0);
                    WriteU32(secs[3], 0, 3);
                    WriteU16(secs[3], 0x0c, 88); // normal ability 0
                    WriteU32(secs[3], 0x2b0, 654); WriteU32(secs[3], 0x2b8, 1000);
                    WriteU32(secs[3], 0x33c, 30); WriteU32(secs[3], 0x340, 30);
                    for (var e = 0; e < 8; e++) secs[3][0x370 + e] = 0xff;
                    WriteU32(secs[6], 8, 50); // normal progress day

                    secs[12][4] = (byte)(slot == 0 ? 3 : 2);
                    for (var g = 0; g < 3; g++) secs[12][8 + g * 0xaf + 0x0c] = (byte)g;
                    secs[12][0x215 + 0x0c] = 0;
                    secs[12][0x215 + 0x1a] = 1;
                    secs[12][0x215 + 0x2e] = 128;

                    // Section 15 mail clocks (valid year/month/day) + Retrospect mail in slot 0.
                    WriteU16(secs[15], 0, 2026); secs[15][2] = 10; secs[15][3] = 20;
                    WriteU16(secs[15], 6, 2026); secs[15][8] = 10; secs[15][9] = 20;
                    WriteU16(secs[15], 0x2f30, 2026); secs[15][0x2f32] = 10; secs[15][0x2f33] = 20;
                    if (slot == 0)
                    {
                        // 1 incoming Retrospect mail at +0x2f36 (seq 7, id 1, girl 0, flags 0x0c = occupied+replyable).
                        secs[15][0x2f36] = 10; secs[15][0x2f37] = 18; secs[15][0x2f38] = 8; secs[15][0x2f39] = 15;
                        WriteU32(secs[15], 0x2f36 + 4, 7);
                        WriteU16(secs[15], 0x2f36 + 8, 1);
                        secs[15][0x2f36 + 0x14] = 0;
                        secs[15][0x2f36 + 0x15] = 0x0e; // occupied + replyable + protected bit (must strip protected)
                        // 1 outgoing reply at +0x3a4e (seq 3, parent 7, id 1, girl 0).
                        secs[15][0x3a4e] = 10; secs[15][0x3a4f] = 18; secs[15][0x3a50] = 9; secs[15][0x3a51] = 0;
                        WriteU32(secs[15], 0x3a4e + 4, 3);
                        WriteU16(secs[15], 0x3a4e + 8, 1);
                        WriteU32(secs[15], 0x3a4e + 0x0a, 7);
                        secs[15][0x3a4e + 0x14] = 0;
                        secs[15][0x3a4e + 0x15] = 0x08;
                        // 1 pending Retrospect mail at +0x3e8e.
                        WriteU16(secs[15], 0x3e8e + 8, 2);
                        secs[15][0x3e8e + 0x14] = 1;
                        WriteU16(secs[15], 0x3e8e + 0x19, 120);
                        WriteU32(secs[15], 0x3efa, 7);
                        WriteU32(secs[15], 0x3efe, 3);
                        secs[15][0x3f03] = 1;
                    }

                    // Section 18 composite: Player (+0x004), Stats (+0x3c4), Profile (+0x511), Plans (+0x5d7, +0x7d3).
                    var s18 = secs[18];
                    WriteU32(s18, 0x004, 3);
                    WriteU16(s18, 0x004 + 0x0c, 42); // Retrospect ability 0
                    WriteU32(s18, 0x004 + 0x2b0, (uint)(slot == 0 ? 321 : 555));
                    WriteU32(s18, 0x004 + 0x2b8, 900);
                    WriteU32(s18, 0x004 + 0x33c, 25); WriteU32(s18, 0x004 + 0x340, 30);
                    for (var e = 0; e < 8; e++) s18[0x004 + 0x370 + e] = 0xff;
                    WriteU32(s18, 0x3c4, 2);
                    WriteU32(s18, 0x3c4 + 8, 15); // Retrospect progress day 15
                    var prof18 = new byte[0xc6];
                    FillProfile(prof18, 0);
                    Array.Copy(prof18, 0, s18, 0x511, 0xc6);
                    WriteU32(s18, 0x5d7, 1);
                    WriteClock(s18, 0x5d7 + 4, 2026, 10, 20, 8, 0);
                    WriteU32(s18, 0x7d3, 1);
                }
                for (var s = 0; s < secs.Length; s++)
                    File.WriteAllBytes(Path.Combine(dir, "savedata" + (commonSizes.Length + slot * 25 + s)), secs[s]);
            }
        }

        private static void VerifyRetrospectScheduleAndPost2189Calendar(string root)
        {
            var database = LoadConditionDatabase(root);
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var content = LovePlusStoryModeDemoContent.Create();
            var now = new DateTime(2026, 12, 25, 12, 0, 0);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-retrospect-2190-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Reproduce an already-imported Retrospect save anchored at 2189-12-26 advancing
                // into Day 7 (2190-01-01, Wednesday) after >=364 days since Lover confession and
                // meeting Nene on Day 6 (score = 8 > 0).
                var store = new LovePlusJsonSaveStore(path);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(2);
                persistent.Progression.LoverMode.CompleteConfession(2, persistent.Progression.Relationship(2),
                    new LovePlusOriginalCalendarDate(2012, 2, 14, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, content, resolver) { CurrentNativeTime = () => now };
                host.InitializeLoverHome(observedTime: now);
                persistent.BeginRetrospect(now);
                var doc = persistent.Save();
                doc.progression.profile_confession_date = "2012-02-14T13:11:15.5720000";
                doc.progression.profile_girl = 2;
                doc.progression.calendar.day = 6;
                doc.progression.calendar.day_part = 0;
                doc.progression.calendar.original_year = 2190;
                doc.progression.calendar.original_month = 1;
                doc.progression.calendar.original_day = 1;
                doc.progression.calendar.original_date_seed = "original-device-local-calendar-v1:21891226";
                doc.progression.calendar.friend_day_kind_plus_one = 4;
                store.Save(persistent.SlotName, doc);
                Need(persistent.TryLoad() && persistent.Progression.IsRetrospectActive, "Reload 2190-01-01 Retrospect fixture.");
                persistent.Progression.Relationship(2).SetNativeCandidateScores(8, 8);
                persistent.ScenarioState.WriteBitFlag(0x81000002u, 1); // Nene introduced

                var schedule = new LovePlusScheduleCandidateBuilder(content, resolver).Build(
                    persistent.Progression, persistent.ScenarioState, dayKind: 3, generationRevision: 1);
                for (var s = 0; s < schedule.Slots.Count; s++)
                {
                    foreach (var candidate in schedule.Slots[s].Candidates)
                    {
                        Need(candidate.Source != LovePlusScheduleCandidateSource.MemorialDayFriend &&
                            candidate.Source != LovePlusScheduleCandidateSource.SpecialDayFriend &&
                            candidate.Action.Category != 0x1b && candidate.Action.Category != 0x1c,
                            $"Spurious Lover memorial/cultural-festival candidate leaked into Retrospect slot {s}: " +
                            $"source={candidate.Source}, cat=0x{candidate.Action.Category:x2}, token=0x{candidate.EventState.Token:x16}");
                    }
                }
                Need(schedule.Slots[2].Candidates.Any(c => c.Source == LovePlusScheduleCandidateSource.Normal),
                    "Retrospect Day 7 Evening slot lost its normal actions.");

                // Verify post-2189 calendar queries (TryIsDay, SchoolCalendarClass, ScheduleDayKind,
                // TryMatches, TryEvaluateUpcoming, TryEvaluateDaysSince, TryEvaluateUpcomingWeeks, ForcedSunny).
                var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, new DateTime(2012, 2, 14, 13, 11, 15), 2);
                foreach (var probe in new[]
                {
                    new DateTime(2189, 12, 31, 12, 0, 0),
                    new DateTime(2190, 1, 1, 9, 0, 0),
                    new DateTime(2190, 2, 14, 15, 0, 0),
                    new DateTime(2190, 4, 5, 18, 0, 0)
                })
                {
                    foreach (var q in new[] { 10, 74, 75, 93, 111, 115, 121, 127, 148, 198, 224, 239 })
                        Need(calendar.TryIsDay(probe, q, out _), $"TryIsDay unavailable on {probe:yyyy-MM-dd} for query {q}.");
                    _ = calendar.IsSchoolHoliday(probe);
                    _ = calendar.SchoolCalendarClass(probe);
                    _ = calendar.ScheduleDayKind(probe);
                    Need(calendar.ForcedSunny(probe).HasValue, $"ForcedSunny returned unavailable on {probe:yyyy-MM-dd}.");
                    foreach (var arg in new uint[] { 1, 2, 10, 40, 57, 61 })
                    {
                        Need(calendar.TryMatches(probe, arg, out _), $"TryMatches unavailable on {probe:yyyy-MM-dd} for arg {arg}.");
                        Need(calendar.TryEvaluateUpcoming(probe, arg, 7, 3, out _), $"TryEvaluateUpcoming unavailable on {probe:yyyy-MM-dd} for arg {arg}.");
                        Need(calendar.TryEvaluateDaysSince(probe, arg, 7, 3, out _), $"TryEvaluateDaysSince unavailable on {probe:yyyy-MM-dd} for arg {arg}.");
                        Need(calendar.TryEvaluateUpcomingWeeks(probe, arg, 2, 3, out _), $"TryEvaluateUpcomingWeeks unavailable on {probe:yyyy-MM-dd} for arg {arg}.");
                    }
                }
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }

        private static void Expect<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
