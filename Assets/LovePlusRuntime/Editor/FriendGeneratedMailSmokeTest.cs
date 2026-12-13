using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendGeneratedMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var report = new System.Text.StringBuilder();
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            for (var girl = 0; girl < 3; girl++)
            {
                var p = new LovePlusProgressionState(day: 21);
                var state = new ScenarioGameState(289314 + girl);
                p.Relationship((uint)girl).SetCharacterType(3);
                p.Relationship((uint)girl).AddFeeling(100);
                var box = p.FriendMode.Communications;
                var expectedStyleState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var stage = LovePlusFriendMailNativeCatalog.RelationshipStage(3, p.Relationship((uint)girl).Feeling);
                if (stage >= 2) expectedStyleState.NextRandom(stage == 4 ? 4u : 3u);
                var fixedMail = LovePlusGeneratedMailReceiver.TryReceive(p, state, girl, 1144, 1);
                Require(fixedMail != null && JsonUtility.ToJson(state.CaptureSnapshot()) ==
                    JsonUtility.ToJson(expectedStyleState.CaptureSnapshot()), "Fixed-mail style RNG omitted");
                box.Delete(fixedMail.Id);
                // Real receive API with the exact same generator input as ARM
                // parity fixtures, followed by original style postprocessing.
                var mail = LovePlusGeneratedMailReceiver.TryReceive(p, state, girl, 1819, 1, 123);
                Require(mail != null && mail.HasGeneratedBody && mail.ParentSequence == 123, "Generated mail not stored");
                var body = mail.RebuildGeneratedBody();
                Require(!string.IsNullOrEmpty(body) && !body.Contains("["), "Unresolved generated body");
                var beforeRead = JsonUtility.ToJson(state.CaptureSnapshot());
                Require(body == mail.RebuildGeneratedBody() && beforeRead == JsonUtility.ToJson(state.CaptureSnapshot()), "Read rerolled RNG");
                var snapshot = LovePlusSaveCodec.Capture(p, state, 1, DateTimeOffset.UnixEpoch);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(snapshot)));
                var restoredMail = restored.Progression.FriendMode.Communications.Mail.Single();
                Require(restoredMail.RebuildGeneratedBody() == body && restoredMail.NativeBodyStyle == mail.NativeBodyStyle,
                    "Saved fragment/word/style record did not roundtrip");
                Require(snapshot.progression.friend_mode.generated_mail_history.SequenceEqual(
                    LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 2, DateTimeOffset.UnixEpoch)
                        .progression.friend_mode.generated_mail_history), "Shared history did not roundtrip");
                var firstNext = LovePlusGeneratedMailReceiver.TryReceive(p, state, girl, 1819, 4);
                var resumedNext = LovePlusGeneratedMailReceiver.TryReceive(restored.Progression, restored.ScenarioState, girl, 1819, 4);
                Require((firstNext?.RebuildGeneratedBody()) == (resumedNext?.RebuildGeneratedBody()) &&
                    JsonUtility.ToJson(state.CaptureSnapshot()) == JsonUtility.ToJson(restored.ScenarioState.CaptureSnapshot()),
                    "Resume changed next generated receipt or RNG");

                // 1820 can be requested but no fragment matches this Friend
                // band. A failed receiver must still consume the pending item,
                // without allocating a slot/sequence or applying Feeling.
                var count = box.Mail.Count;
                var sequence = box.IncomingSequence;
                var feeling = p.Relationship((uint)girl).Feeling;
                box.PendingMail.Enqueue(1820, girl, state, 456);
                var deliveries = box.PendingMail.AdvanceOwner(p, updates: 0, slotChanged: true,
                    catalog: catalog, state: state, ownerSlot: 1);
                Require(deliveries.Count == 0 && box.PendingMail.Count == 0 && box.Mail.Count == count &&
                    box.IncomingSequence == sequence && p.Relationship((uint)girl).Feeling == feeling,
                    "Empty generated mail allocated a slot or applied effects");

                box.PendingMail.Enqueue(1819, girl, state, 789);
                deliveries = box.PendingMail.AdvanceOwner(p, updates: 0, slotChanged: true,
                    catalog: catalog, state: state, ownerSlot: 1);
                Require(deliveries.Count == 1 && deliveries[0].HasGeneratedBody && deliveries[0].ParentSequence == 789,
                    "Positive delayed generated mail was lost");
                var settled = p.Relationship((uint)girl).Feeling;
                box.PendingMail.AdvanceOwner(p, updates: 0, slotChanged: true, catalog: catalog, state: state, ownerSlot: 1);
                Require(p.Relationship((uint)girl).Feeling == settled && box.IncomingSequence == sequence + 1,
                    "Delivered request settled more than once");

                // v9 has no saved selection record. Do not fabricate body or
                // retrospectively alter old relationship values on migration.
                snapshot.progression.friend_mode.schema = 9;
                snapshot.progression.friend_mode.mail[0].generated_selections = null;
                var migrated = LovePlusSaveCodec.Restore(snapshot);
                var legacy = migrated.Progression.FriendMode.Communications.Mail.Single();
                Require(!legacy.HasGeneratedBody && !string.IsNullOrWhiteSpace(legacy.RebuildGeneratedBody()), "Legacy blank mail is silent");
                report.AppendLine($"girl={girl}: generate/read/save/resume/cancel/settle/migrate PASS");
            }
            VerifyRomDirectBytesCatalogLoad();
            report.AppendLine("rom-direct generated_mail.bytes load PASS");
            FriendMailCallbackOwnerSmokeTest.RunFromCommandLine();
            FriendModeHomeLifecycleSmokeTest.RunAll();
            var output = Path.Combine(Application.dataPath, "../build/friend-mail-generated-20260929/unity-report.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, report.ToString());
            Debug.Log("LOVEPLUS_FRIEND_GENERATED_MAIL_OK\n" + report);
        }

        public static void RunRomDirectLoadFromCommandLine()
        {
            VerifyRomDirectBytesCatalogLoad();
            Debug.Log("LOVEPLUS_GENERATED_MAIL_ROM_DIRECT_OK");
        }

        private static void VerifyRomDirectBytesCatalogLoad()
        {
            var sourcePath = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../unity-assets/content/LovePlusDemo/Runtime/Mail/generated_mail.bytes"));
            Require(File.Exists(sourcePath), "Missing staged generated_mail.bytes fixture: " + sourcePath);
            var tempRoot = Path.Combine(Path.GetTempPath(), "lp-rom-genmail-" + Guid.NewGuid().ToString("N"));
            try
            {
                var romDir = Path.Combine(tempRoot, "rom");
                var mailDir = Path.Combine(romDir, "mail");
                Directory.CreateDirectory(mailDir);
                var payloadPath = Path.Combine(mailDir, "generated_mail.bytes");
                File.Copy(sourcePath, payloadPath, overwrite: true);
                var index = new LovePlus.Content.LovePlusRomIndex
                {
                    schema = LovePlus.Content.LovePlusRomIndex.Schema,
                    packs = Array.Empty<LovePlus.Content.LovePlusRomPack>(),
                    entries = new[]
                    {
                        new LovePlus.Content.LovePlusRomEntry
                        {
                            resource = "LovePlusDemo/Runtime/Mail/generated_mail",
                            path = "rom/mail/generated_mail.bytes",
                            kind = "bytes",
                            format = "bytes",
                        }
                    }
                };
                File.WriteAllText(Path.Combine(romDir, "rom-index.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(index), System.Text.Encoding.UTF8);

                var mount = LovePlus.Content.LovePlusResources.Mount(tempRoot);
                while (mount.MoveNext()) { }
                Require(LovePlus.Content.LovePlusResources.IsRomDirect("LovePlusDemo/Runtime/Mail/generated_mail"),
                    "ROM-direct generated_mail entry was not mounted.");
                LovePlusGeneratedMail.ResetCacheForTests();
                var loaded = LovePlusGeneratedMail.LoadFromResources();
                Require(loaded != null, "LoadFromResources returned null in ROM-direct bytes mode.");
                var state = new ScenarioGameState(289314);
                var history = new byte[64];
                var generated = loaded.Generate(0, 0ul, 0ul, new[] { 3, 0, 0, 1, 0, 0, 0, 0, 0 }, history, state.NextRandom);
                Require(generated != null && !string.IsNullOrEmpty(generated.Text),
                    "Generated mail failed under ROM-direct bytes store.");
            }
            finally
            {
                LovePlus.Content.LovePlusResources.UnmountForTests();
                LovePlusGeneratedMail.ResetCacheForTests();
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
