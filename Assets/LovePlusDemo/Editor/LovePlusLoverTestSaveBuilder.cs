using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Explicit QA fixture export. Never modifies a player's source save.</summary>
    public static class LovePlusLoverTestSaveBuilder
    {
        public static void RunFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key)
            {
                var index = Array.IndexOf(args, key);
                if (index < 0 || index + 1 >= args.Length)
                    throw new ArgumentException("Missing " + key);
                return Path.GetFullPath(args[index + 1]);
            }
            var input = Arg("-loverTestProfileInput");
            var output = Arg("-loverTestSaveOutput");
            if (input == output || File.Exists(output) || File.Exists(output + ".fixture.json"))
                throw new IOException("QA export requires a new output; never overwrite a player's save.");
            var originalJson = File.ReadAllText(input);
            var original = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(originalJson));
            var profile = original.StoryMode.Profile;
            var handleIndex = Array.IndexOf(args, "-loverTestHandle");
            var handle = handleIndex >= 0 && handleIndex + 1 < args.Length ? args[handleIndex + 1] : "爱花测试";
            int? FixtureByte(string key)
            {
                var index = Array.IndexOf(args, key);
                if (index < 0) return null;
                if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out var value) || value < 0 || value > 255)
                    throw new ArgumentException(key + " requires an explicit value in 0..255.");
                return value;
            }
            var preparedAbility = FixtureByte("-loverTestAbility");
            var preparedFeeling = FixtureByte("-loverTestFeeling");
            var collections = Array.IndexOf(args, "-loverTestCollections") >= 0;
            var cameraItems = collections ? new[] { 0, 14, 20, 24, 31, 41, 43 } : Array.Empty<int>();
            var giftItems = collections ? new[] { 1, 130, 289 } : Array.Empty<int>();
            var labelled = new LovePlusPlayerProfile(profile.FamilyName, profile.GivenName,
                profile.FamilyNameReading, profile.GivenNameReading, handle,
                profile.BirthMonth, profile.BirthDay, profile.BloodType, profile.Birthplace,
                profile.FamilyNameReadingCode, profile.GivenNameReadingCode);
            var now = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
            var temporary = Path.Combine(Path.GetTempPath(), "loveplus-lover-fixture-" + Guid.NewGuid().ToString("N"));
            try
            {
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(temporary),
                    "fixture", () => now);
                session.StartNewGame(labelled, now);
                session.Progression.OpeningProfile.SetRoomStyle(1);
                session.StoryMode.BeginOpening();
                session.StoryMode.CompleteOpening();
                session.Progression.FriendMode.Complete(0);
                session.Progression.LoverMode.CompleteConfession(0,
                    session.Progression.Relationship(0), session.Progression.Calendar.OriginalDate);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(session.ScenarioState);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(session.ScenarioState, 0);
                // Optional, labelled initial conditions for manual QA. Ordinary
                // invitation requires an ability grade above0 (raw value>=42).
                // Do not grant appointments, skip acceptance or seed kiss results.
                if (preparedAbility.HasValue)
                    for (var axis = 0; axis < 4; axis++)
                        new LovePlusPlayerAbilityState(session.ScenarioState).Set(axis, preparedAbility.Value);
                if (preparedFeeling.HasValue)
                    session.Progression.LoverMode.ApplyClockFeeling(preparedFeeling.Value);
                if (collections)
                {
                    var inventory = session.Progression.LoverMode.Inventory;
                    var stock = new LovePlusLoverSharedStock(session.ScenarioState, inventory);
                    foreach (var item in cameraItems) stock.Acquire(0, item, now);
                    stock.Acquire(1, 0, now); stock.Acquire(2, 0, now);
                    foreach (var item in giftItems) inventory.RecordPurchase(item, now.Year, now.Month, now.Day);
                }
                session.ScenarioState.WriteSavedAppearance(0,
                    session.Progression.LoverMode.Appearance.ToSavedAppearance());
                session.StoryMode.CompleteFriendMode();
                // Explicit QA skip: the exported fixture starts at Home, after the
                // mandatory first relationship tutorial; this is not a played clear.
                session.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(session.ScenarioState);
                var scheduler = new LovePlusStoryModeSession(session.Progression, session.ScenarioState,
                    session.StoryMode, LovePlusStoryModeDemoContent.Create());
                scheduler.InitializeLoverHome(observedTime: now);
                var document = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState,
                    1, DateTimeOffset.Now, session.StoryMode);
                document.progression.profile_confession_date = now.ToString("O");
                var json = LovePlusSaveCodec.Serialize(document);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
                if (collections)
                {
                    var stock = new LovePlusLoverSharedStock(restored.ScenarioState, restored.Progression.LoverMode.Inventory);
                    foreach (var item in cameraItems) if (!stock.IsOwned(0, item)) throw new InvalidOperationException("QA camera item lost: " + item);
                    foreach (var item in giftItems) if (!restored.Progression.LoverMode.Inventory.owned[item]) throw new InvalidOperationException("QA gift lost: " + item);
                }
                if (preparedAbility.HasValue)
                    for (var axis = 0; axis < 4; axis++)
                        if (new LovePlusPlayerAbilityState(restored.ScenarioState).Get(axis) != preparedAbility.Value)
                            throw new InvalidOperationException("Prepared QA ability did not survive serialization.");
                if (preparedFeeling.HasValue && restored.Progression.LoverMode.Feeling != preparedFeeling.Value)
                    throw new InvalidOperationException("Prepared QA feeling did not survive serialization.");
                if (!restored.Progression.LoverMode.IsActive || restored.Progression.LoverMode.GirlId != 0 ||
                    restored.StoryMode.Phase != LovePlusStoryModePhase.LoverHome ||
                    restored.StoryMode.LoverCurrentDay?.HasClockOwner != true ||
                    restored.StoryMode.Profile.HandleName != handle)
                    throw new InvalidOperationException("Export did not restore at the Manaka Lover Home boundary.");
                var store = new LovePlusJsonSaveStore(temporary);
                store.Save("roundtrip", document);
                var disk = new LovePlusPersistentSession(store, "roundtrip", () => now);
                if (!disk.TryLoad() || !disk.Progression.LoverMode.IsActive)
                    throw new InvalidOperationException("QA save failed persistent session reload.");
                if (File.ReadAllText(input) != originalJson)
                    throw new InvalidOperationException("Source save changed during export.");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                using (var writer = new StreamWriter(new FileStream(output, FileMode.CreateNew))) writer.Write(json);
                File.WriteAllText(output + ".fixture.json", JsonConvert.SerializeObject(new
                {
                    purpose = "Independent manual QA save, not an emulator conversion or natural clear",
                    heroine = "高岭爱花", girlId = 0, handle, clock = now,
                    boundary = "LoverHome", tutorialSkipped = true,
                    wallet = restored.Progression.LoverMode.Wallet.balance,
                    preparedAbility, preparedFeeling,
                    ordinaryInvitationAbilityGatePrepared = preparedAbility >= 42,
                    appointmentsInjected = false, extraItemsInjected = collections,
                    cameraItems, giftItems, mediaItems = collections ? new[] { 0 } : Array.Empty<int>(),
                    eventItems = collections ? new[] { 0 } : Array.Empty<int>(),
                    profileSourceOnly = input, output
                }, Formatting.Indented) + "\n");
                Debug.Log("LOVEPLUS_LOVER_TEST_SAVE_OK: girl=0, phase=LoverHome, handle=" + handle + ", output=" + output);
            }
            finally
            {
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            }
        }
    }
}
