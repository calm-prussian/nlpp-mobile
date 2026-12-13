using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleAssociationSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var reference = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/capsule_association_native.json")));
            Need((string)reference["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" && reference["consumer"].Count() == 6, "original association input identity");
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-association-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                var clock = new DateTime(2030, 5, 17, 12, 23, 45, 678);
                for (var slot = 0; slot < 3; slot++)
                {
                    var empty = store.LoadCapsuleAssociatedSlot(slot);
                    Need(!empty.HasSave && empty.Slot == slot && empty.Profile == null && empty.ProfileGirl == uint.MaxValue && empty.BirthYear == 2000 &&
                        empty.BirthMonth == 1 && empty.BirthDay == 1 && empty.ProfileDate == new DateTime(1900, 1, 1), "known empty selected slot uses initialized constructor date, not uninitialized raw0 or >=3/2011");
                    VerifyTextAndSeed(empty, slot, text, clock);
                }
                Need(Directory.GetFiles(directory).Length == 0, "known empty reads did not create files");
                for (var girl = 0; girl < 3; girl++)
                {
                    var slot = girl; var name = $"save{slot + 1:00}";
                    var persistent = BuildNormalSource(root, store, name, girl);
                    var state = persistent.ScenarioState;
                    state.WriteNativeValue(0x4c510181, 777); state.WriteU8Flag(0x02000019, 3);
                    state.WriteBitFlag(0x04000011, 1); state.WriteNativeValue(0xa5f50000, 0x450101);
                    state.WriteNativeValue(0xcafe1049, 0);
                    persistent.Save();
                    var before = Fingerprint(directory);
                    var normal = store.LoadCapsuleAssociatedSlot(slot);
                    Need(normal.HasSave && normal.Profile.FamilyName == "普通" && normal.Profile.GivenName == "玩家" && normal.Profile.BirthMonth == 5 && normal.Profile.BirthDay == 17, "actual normal profile read");
                    Need(normal.ProfileGirl == uint.MaxValue && normal.BirthYear == null, "constructed Profile+34 stays no-girl when fixture directly migrates Lover without accepted ordinary coda");
                    VerifyTextAndSeed(normal, girl, text, clock);
                    Need(Fingerprint(directory) == before, "normal association did not rewrite any file");
                    //Enter the real portable Retrospect lifecycle, then save a
                    //different selected Profile/Player in the explicit fixture.
                    persistent.BeginRetrospect(new DateTime(2027, 5, 17, 12, 0, 0));
                    persistent.ScenarioState.WriteNativeValue(0x4c510181, 888);
                    var document = persistent.Save();
                    document.story_mode.profile.family_name = "回想"; document.story_mode.profile.given_name = "另人";
                    document.story_mode.profile.birth_month = 12; document.story_mode.profile.birth_day = 24;
                    store.Save(name, document);
                    var originalDocument = LovePlusSaveCodec.Serialize(store.Load(name)); before = Fingerprint(directory);
                    Need(LovePlusSaveCodec.Restore(store.Load(name)).StoryMode.Profile.FamilyName == "回想", "fixture is actually saved with the alternate Profile selected");
                    var associated = store.LoadCapsuleAssociatedSlot(slot);
                    Need(associated.ProfileDate == persistent.Progression.ProfileNativeDate,
                        "Capsule association lost the normal Profile+38 date source.");
                    Need(associated.Profile.FamilyName == "普通" && associated.Profile.GivenName == "玩家" && associated.BirthMonth == 5 && associated.BirthDay == 17, "Capsule reads normal Profile sections2/3 rather than last-selected18");
                    var projection = associated.CreateRelationship(girl, LovePlusCapsuleHistory.CreateNativeDefaultAppearance(girl));
                    Need(projection.State.ReadNativeValue(0x4c510181) == 777 && projection.State.ReadU8Flag(0x02000019) == 3 && projection.State.ReadBitFlag(0x04000011) == 1 &&
                        projection.State.ReadNativeValue(0xa5f50000) == 0x450101 && projection.State.ReadNativeValue(0xcafe1049) == 0, "normal Player plus shared U8/bit/TIME/known-zero values");
                    Need(projection.Lover.GirlId == girl && projection.Lover.NativeMode == 2 && projection.Lover.Friendship == 99, "shared original Lover retained then privately projected, not alternate Friend bank");
                    VerifyTextAndSeed(associated, girl, text, clock);
                    Need(Fingerprint(directory) == before && LovePlusSaveCodec.Serialize(store.Load(name)) == originalDocument, "Retrospect association did not change saved selected mode or payload");
                    projection.State.WriteNativeValue(0x4c510181, 999);
                    Need(associated.CreateRelationship(girl, LovePlusCapsuleHistory.CreateNativeDefaultAppearance(girl)).State.ReadNativeValue(0x4c510181) == 777, "repeated private launches cannot alias associated Player");
                    //Corrupt primary may use a valid backup, without repairing
                    //or otherwise writing either source in a read-only launch.
                    File.WriteAllText(Path.Combine(directory, name + ".json"), "corrupt"); before = Fingerprint(directory);
                    Need(store.LoadCapsuleAssociatedSlot(slot).HasSave && Fingerprint(directory) == before, "valid backup association is read only");
                    File.WriteAllText(Path.Combine(directory, name + ".bak"), "corrupt backup"); before = Fingerprint(directory);
                    Expect<FileNotFoundException>(() => store.LoadCapsuleAssociatedSlot(slot));
                    Need(Fingerprint(directory) == before, "two corrupt files are never a known empty slot");
                    File.Delete(Path.Combine(directory, name + ".json")); File.Delete(Path.Combine(directory, name + ".bak"));
                    File.WriteAllText(Path.Combine(directory, name + ".tmp"), "pending");
                    Expect<FormatException>(() => store.LoadCapsuleAssociatedSlot(slot)); File.Delete(Path.Combine(directory, name + ".tmp"));
                    Directory.CreateDirectory(Path.Combine(directory, name + ".json"));
                    Expect<FormatException>(() => store.LoadCapsuleAssociatedSlot(slot)); Directory.Delete(Path.Combine(directory, name + ".json"));
                }
                Expect<ArgumentOutOfRangeException>(() => store.LoadCapsuleAssociatedSlot(-1));
                Expect<ArgumentOutOfRangeException>(() => store.LoadCapsuleAssociatedSlot(3));
            }
            finally { Directory.Delete(directory, true); }
            CapsulePrivateRelationshipSmokeTest.RunFromCommandLine();
            LoverConfessionHostSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CAPSULE_ASSOCIATION_OK: " + checks + " actual slot / normal-shared bank / text / seed / read-only checks");
        }

        internal static LovePlusPersistentSession BuildNormalSource(string root, LovePlusJsonSaveStore store, string name, int girl, DateTime? fixtureClock = null)
        {
            var now = fixtureClock ?? new DateTime(2027, 5, 17, 12, 0, 0);
            var persistent = new LovePlusPersistentSession(store, name, localNowProvider: () => now);
            persistent.StoryMode.SetProfile(new LovePlusPlayerProfile("普通", "玩家", "ふつう", "ぷれいやー", 5, 17));
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            var transition = LovePlusLoverTransitionSource.FromFriend(persistent.Progression.Relationship((uint)girl));
            transition.byte_50 = LovePlusLoverHerNameSession.ReadName(persistent.ScenarioState, persistent.Progression.LoverMode, girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id), transition);
            persistent.StoryMode.CompleteFriendMode();
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            host.InitializeLoverHome(observedTime: now);
            return persistent;
        }

        private static void VerifyTextAndSeed(LovePlusCapsuleAssociatedSave associated, int girl, LovePlusFriendMailTextCatalog text, DateTime clock)
        {
            var projection = associated.CreateRelationship(girl, LovePlusCapsuleHistory.CreateNativeDefaultAppearance(girl));
            var runtime = new ScenarioRuntime(projection.State, new NativeCommandRegistry());
            associated.BindScriptInputs(runtime, clock);
            Need(runtime.ScriptInputClock == clock && runtime.ScriptClockHour == 12, "clock is captured at launch");
            if (!associated.HasSave)
            {
                var seed = runtime.UniqueRandomSeed();
                Need(seed.Clock == clock && seed.BirthMonth == 1 && seed.BirthDay == 1, "known-empty raw birthday0 seed");
            }
            else Expect<NotSupportedException>(() => runtime.UniqueRandomSeed());
            var bank = new LovePlusScriptTextBank();
            using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
            {
                associated.InitializeText(projection, scope, text, clock);
                Need(bank.TryRead(0, out var family) && family == (associated.HasSave ? associated.Profile.FamilyName : text.Resolve(0x718a, 2)), "actual normal/constructor family text");
                Need(bank.TryRead(1, out var given) && given == (associated.HasSave ? associated.Profile.GivenName : text.Resolve(0x718a, 3)), "actual normal/constructor given text");
                for (var axis = 0; axis < 3; axis++)
                {
                    var name = LovePlusLoverHerNameSession.ReadName(projection.State, projection.Lover, axis);
                    Need(bank.TryRead(6 + axis, out var label) && label == text.Resolve((ushort)(0x202 + axis), name), "effective per-girl names initialized");
                    if (axis == girl) Need(bank.TryRead(9, out label) && label == text.Resolve((ushort)(0x202 + axis), name), "actual selected name slot9");
                }
                Need(bank.TryRead(16, out var day) && day == text.Resolve(0x104, 0) && bank.TryRead(12, out var otherDay) && otherDay == day, "raw weekday0 for both clock slot groups");
                Need(!bank.TryRead(5, out _), "unobserved proposal slot remains unavailable");
            }
            bank.Dispose();
        }
        private static string Fingerprint(string root)
        {
            using (var sha = SHA256.Create())
                return string.Join("\n", Directory.GetFiles(root).OrderBy(path => path, StringComparer.Ordinal)
                    .Select(path => Path.GetFileName(path) + ":" + Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)))));
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException("Capsule association: " + message); }
        private static void Expect<T>(Action action) where T : Exception { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
