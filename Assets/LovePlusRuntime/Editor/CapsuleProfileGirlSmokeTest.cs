using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleProfileGirlSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var native = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/capsule_profile_girl_native.json")));
            Need((string)native["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256 &&
                (int)native["profile_component"]["constructor"]["girl"] == -1, "original Profile constructor identity");
            Need(new LovePlusProgressionState().ProfileGirl == uint.MaxValue, "actual new Profile known no-girl");
            VerifyNullableJson();
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-profile-girl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                foreach (var girl in new uint?[] { null, uint.MaxValue, 0, 1, 2 })
                    VerifyBanks(root, directory, girl);
            }
            finally { Directory.Delete(directory, true); }
            //Actual ordinary completion/coda producer, refusal, interruption,
            //and Ending exclusion; the metadata/bank fixtures above are explicit.
            LoverDateOwnerHostSmokeTest.RunFromCommandLine();
            //This existing suite also plays the nine original declaration
            //scripts. Preserve its historical default report separately.
            CapsuleAssociationSmokeTest.RunFromCommandLine();
            RetrospectSessionSmokeTest.RunFromCommandLine();
            CapsulePlaybackSessionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CAPSULE_PROFILE_GIRL_OK: " + checks + " nullable Profile/normal-Retrospect/association checks");
        }

        private static void VerifyNullableJson()
        {
            var progression = new LovePlusProgressionState();
            progression.FriendMode.Complete(2);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch);
            document.progression.profile_girl = 0;
            document.progression.profile_confession_date = new DateTime(2020, 5, 7, 22, 31, 12).ToString("O");
            var token = JObject.FromObject(document);
            ((JObject)token["progression"]).Remove("profile_girl");
            var missing = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(token.ToString())).Progression;
            Need(missing.ProfileGirl == null && missing.ProfileConfessionDate.HasValue && missing.FriendMode.LoverGirlId == 2 && missing.LoverMode.GirlId == 1,
                "date/Friend ending/current Lover cannot recover missing Profile+34");
            foreach (var value in new uint?[] { null, 0, 1, 2, uint.MaxValue, 0x80000000 })
            {
                token["progression"]["profile_girl"] = value.HasValue ? new JValue(value.Value) : JValue.CreateNull();
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(token.ToString())).Progression;
                var again = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(restored, new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch)))).Progression;
                Need(restored.ProfileGirl == value && again.ProfileGirl == value, "nullable field preserves zero/no-girl/raw32/unknown through clone/JSON");
            }
        }

        private static void VerifyBanks(string root, string directory, uint? sourceGirl)
        {
            foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
            var store = new LovePlusJsonSaveStore(directory);
            var now = new DateTime(2027, 5, 17, 12, 0, 0);
            var persistent = CapsuleAssociationSmokeTest.BuildNormalSource(root, store, "save01", 0);
            //Independent metadata payload fixture. The actual writer is
            //exercised by LoverDateOwnerHostSmokeTest, never inferred here.
            var doc = persistent.Save(); doc.progression.profile_girl = sourceGirl;
            doc.progression.profile_confession_date = new DateTime(2020, 5, 7, 22, 31, 12).ToString("O");
            store.Save("save01", doc); Need(persistent.TryLoad(), "read independent normal metadata fixture");
            Need(persistent.Progression.ProfileGirl == sourceGirl && store.LoadCapsuleAssociatedSlot(0).ProfileGirl == sourceGirl, "Capsule normal Profile field, not Lover0");
            var originalDate = persistent.Progression.ProfileConfessionDate;
            persistent.BeginRetrospect(now);
            Need(persistent.Progression.ProfileGirl == sourceGirl && persistent.Progression.ProfileConfessionDate == originalDate &&
                persistent.Progression.Retrospect.inactive.profile_girl == sourceGirl, "first Retrospect copies normal nullable girl/date, preserves independent normal owner");
            var active = persistent.Save(); active.progression.profile_girl = 2;
            active.progression.profile_confession_date = new DateTime(2021, 6, 8, 23, 41, 12).ToString("O");
            store.Save("save01", active); Need(persistent.TryLoad(), "read active alternate metadata");
            var before = Files(directory);
            Need(persistent.Progression.ProfileGirl == 2 && store.LoadCapsuleAssociatedSlot(0).ProfileGirl == sourceGirl, "Capsule loads normal Profile even while active Retrospect2 differs");
            Need(Files(directory) == before, "association read did not rewrite a slot or its backup");
            persistent.SelectSavedPlayMode(false, now);
            Need(persistent.Progression.ProfileGirl == sourceGirl && persistent.Progression.ProfileConfessionDate == originalDate, "switch restores normal Profile metadata");
            persistent.SelectSavedPlayMode(true, now);
            Need(persistent.Progression.ProfileGirl == 2 && persistent.Progression.ProfileConfessionDate == new DateTime(2021, 6, 8, 23, 41, 12), "already initialized Retrospect retains its independent metadata");
            persistent.SelectSavedPlayMode(true, now.AddDays(1));
            Need(persistent.Progression.ProfileGirl == 2, "reselect does not recopy normal metadata");
            persistent.Save(); Need(persistent.TryLoad(), "final selected mode readback");
            Need(persistent.Progression.ProfileGirl == 2 && store.LoadCapsuleAssociatedSlot(0).ProfileGirl == sourceGirl, "final normal/shared association after full selected-mode save");
        }

        private static string Files(string path) => string.Join("\n", Directory.GetFiles(path).OrderBy(p => p).Select(p => Path.GetFileName(p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Expect<T>(Action action) where T : Exception
        { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
