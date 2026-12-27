using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PasswordServiceSmokeTest
    {
        private static int checks;
        private static readonly DateTime Clock = new DateTime(2026, 11, 18, 12, 0, 0);

        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.Combine(Path.GetTempPath(), "loveplus-password-" + Guid.NewGuid().ToString("N"));
            try
            {
                VerifySubmission(Path.Combine(root, "submission"));
                VerifyDelivery(Path.Combine(root, "delivery"));
                VerifyRecovery(Path.Combine(root, "recovery"));
                VerifyLegacyOwners(Path.Combine(root, "legacy"));
                VerifyIndependentRewards(Path.Combine(root, "independent"));
                Debug.Log("LOVEPLUS_PASSWORD_SERVICE_PASS checks=" + checks);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void VerifySubmission(string root)
        {
            var store = new LovePlusJsonSaveStore(root);
            var service = new LovePlusPasswordService(store);
            Need(store.LoadPasswordClaims().All(value => value == 0), "Old portable save starts with no password claims.");
            Need(!Directory.Exists(root), "A read must not create a common record.");
            Need(service.Redeem("AsciiWeek").Status == LovePlusPasswordStatus.Success, "Screenshot password must redeem.");
            Need(service.Redeem("ＡｓｃｉｉＷｅｅｋ").Status == LovePlusPasswordStatus.Duplicate, "Fullwidth Latin maps to the same claim.");
            Need(service.Redeem("asciiweek").Status == LovePlusPasswordStatus.Invalid, "Passwords retain case.");
            Need(service.Redeem("聞").Status == LovePlusPasswordStatus.Invalid, "Native placeholder cannot be entered.");
            Need(service.Redeem("AsciiWeek ").Status == LovePlusPasswordStatus.Invalid, "No trimming changes the original password.");
            Need(service.Redeem("u58R653223").ClaimIndex == 27, "FEC codes use ordinary claim27.");
            Need(service.Redeem(LovePlusPasswordData.SpecialPasswords[1]).Status == LovePlusPasswordStatus.Duplicate,
                "Different FEC codes share the original one-time claim.");
            var lvOrdinary = service.Redeem("LV h6363z2");
            Need(lvOrdinary.Status == LovePlusPasswordStatus.Success &&
                 lvOrdinary.ClaimIndex == 24 &&
                 lvOrdinary.RewardKind == LovePlusPasswordRewardKind.LegacyLinkage &&
                 lvOrdinary.LegacyVoiceCode == -1,
                "Ordinary LV linkage password must claim index 24 (boar umbrella).");
            var lvSpecial = service.Redeem("LV0f398572");
            Need(lvSpecial.Status == LovePlusPasswordStatus.Success &&
                 lvSpecial.RewardKind == LovePlusPasswordRewardKind.LegacyLinkage &&
                 lvSpecial.LegacyVoiceCode == 50000 &&
                 store.LoadLegacyPasswordVoiceCode() == 50000,
                "EVSDB LV password must resolve and persist normalized special nickname voice override.");
            Need(service.Redeem("h6363z2").Status == LovePlusPasswordStatus.Invalid, "A bare LV suffix cannot redeem.");
            var successes = 0;
            Parallel.For(0, 8, iteration =>
            {
                if (new LovePlusPasswordService(new LovePlusJsonSaveStore(root)).Redeem("4GamerNet").Status == LovePlusPasswordStatus.Success)
                    Interlocked.Increment(ref successes);
            });
            Need(successes == 1, "Concurrent submissions commit a claim once.");
            var fresh = new LovePlusPersistentSession(store, "new-player", () => Clock);
            Need(fresh.CaptureCommonBandSettings()?.band == 0, "Redeeming before creating a first slot must permit independent Band construction.");
            var band = Path.Combine(root, "common-band-settings.json");
            var before = File.ReadAllBytes(band);
            service.Redeem(LovePlusPasswordData.Passwords[13]);
            Need(before.SequenceEqual(File.ReadAllBytes(band)), "Password claims must preserve the independent common Band file.");
        }

        private static void VerifyDelivery(string root)
        {
            var store = new LovePlusJsonSaveStore(root);
            for (var girl = 0; girl < 3; girl++)
            {
                var session = CreateLover(store, girl);
                session.Save();
            }
            var service = new LovePlusPasswordService(store);
            foreach (var index in new[] { 9, 12, 18, 20, 21, 22, 41, 52 })
                Need(service.Redeem(LovePlusPasswordData.Passwords[index]).Status == LovePlusPasswordStatus.Success,
                    "Original ordinary password failed: " + index);
            service.Redeem("u58R653223");
            for (var girl = 0; girl < 3; girl++)
            {
                var session = new LovePlusPersistentSession(store, "girl" + girl, () => Clock);
                Need(session.TryLoad(), "Existing Lover slot failed to load.");
                var lover = session.Progression.LoverMode;
                Need(lover.Inventory.owned[325] && lover.Inventory.status[325] == 1, "Common gift receipt must set ownership and status1.");
                Need(lover.Inventory.owned[474 + girl] && lover.Inventory.owned[507 + girl], "Per-girl reward table must select actual gift IDs.");
                Need(lover.Inventory.owned[girl == 0 ? 350 : girl == 1 ? 352 : 353], "FEC reward uses the actual partner.");
                Need(lover.Inventory.owned[332] == (girl == 0), "Screenshot gift is restricted to Manaka.");
                Need(lover.Inventory.owned[new[] { 106, 167, 228 }[girl]], "Indices20..22 map to girl0..2.");
                Need(lover.Wallet.balance == 150 && lover.Wallet.earned == 100, "Money password must add100 once.");
                Need(lover.Inventory.purchaseRecord[325 * 3] == unchecked((byte)(Clock.Year + 48)) &&
                    lover.Inventory.purchaseRecord[325 * 3 + 1] == Clock.Month && lover.Inventory.IsGiftNew(325),
                    "Password receipt preserves native date and NEW rules.");
                Need(session.ScenarioState.ReadBitFlag(0x04000699) == 1, "Gift acquisition publishes the real inventory notification.");
                Need(session.PendingPasswordRewardNotifications == (LovePlusPasswordReceiptKind.Gift | LovePlusPasswordReceiptKind.Money),
                    "Home receipt notices preserve both original transient flags.");
                Need(session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.Gift &&
                    session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.Money &&
                    session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.None,
                    "Home consumes gift first, then money, exactly once.");
                Need(session.ApplyPasswordRewards() == 0, "Repeated Home processing must not regrant.");
                session.Save();
                var cold = new LovePlusPersistentSession(store, "girl" + girl, () => Clock);
                Need(cold.TryLoad() && cold.Progression.LoverMode.Wallet.balance == 150 && cold.ApplyPasswordRewards() == 0,
                    "Slot receipt flags must survive disk reload.");
                Need(cold.PendingPasswordRewardNotifications == LovePlusPasswordReceiptKind.None, "Saved receipts cannot replay transient notices on cold load.");
            }
            var friend = new LovePlusPersistentSession(store, "friend", () => Clock);
            Need(friend.ApplyPasswordRewards() == 0, "Friend mode must not consume Lover rewards.");
        }

        private static LovePlusPersistentSession CreateLover(LovePlusJsonSaveStore store, int girl)
        {
            var session = new LovePlusPersistentSession(store, "girl" + girl, () => Clock);
            var friend = session.Progression.Relationship((uint)girl);
            friend.SetCharacterType(0);
            session.Progression.LoverMode.CompleteConfession(girl, friend,
                new LovePlusOriginalCalendarDate(2026, 11, 18, LovePlusOriginalCalendarDateSeed.Id));
            return session;
        }

        private static void VerifyRecovery(string root)
        {
            var store = new LovePlusJsonSaveStore(root);
            store.TryClaimPassword(9);
            store.TryClaimPassword(12);
            var path = Path.Combine(root, "common-password-claims.json");
            File.WriteAllText(path, "corrupt");
            Need((store.LoadPasswordClaims()[1] & 2) != 0, "Corrupt primary must use the valid backup.");
            Need(store.TryClaimPassword(12), "A recovered backup can safely commit its next claim.");
            File.WriteAllText(path, "corrupt");
            File.WriteAllText(path + ".bak", "corrupt");
            var rejected = false;
            try { store.TryClaimPassword(13); }
            catch (FormatException) { rejected = true; }
            Need(rejected && File.ReadAllText(path) == "corrupt", "Damaged history cannot be replaced by empty claims.");
        }

        private static void VerifyLegacyOwners(string root)
        {
            var store = new LovePlusJsonSaveStore(root);
            CreateLover(store, 0).Save();
            var document = store.Load("girl0");
            document.progression.lover_mode.inventory.secondaryOwned = null;
            store.Save("girl0", document);
            new LovePlusPasswordService(store).Redeem("AsciiWeek");
            var legacy = new LovePlusPersistentSession(store, "girl0", () => Clock);
            Need(legacy.TryLoad() && legacy.ApplyPasswordRewards() == 0,
                "A missing legacy gift-history bank keeps rewards pending and permits loading.");
            Need(!legacy.Progression.LoverMode.Inventory.owned[332] &&
                legacy.ScenarioState.ReadBitFlag(0x0400061d) == 0,
                "Unknown legacy owners must not consume common claims.");
            legacy.Save();
            document = store.Load("girl0");
            document.progression.lover_mode.wallet = null;
            store.Save("girl0", document);
            var noWallet = new LovePlusPersistentSession(store, "girl0", () => Clock);
            Need(noWallet.TryLoad() && noWallet.ApplyPasswordRewards() == 0, "An absent old wallet permits loading and keeps claims pending.");
            var claims = Path.Combine(root, "common-password-claims.json");
            Directory.CreateDirectory(claims + ".tmp");
            var failed = false;
            try { new LovePlusPasswordService(store).Redeem("4GamerNet"); }
            catch (IOException) { failed = true; }
            Need(failed && (store.LoadPasswordClaims()[1] & 16) == 0, "Failed common publication must not mark a claim.");
        }

        private static void VerifyIndependentRewards(string root)
        {
            var store = new LovePlusJsonSaveStore(root);
            CreateLover(store, 0).Save();
            var document = store.Load("girl0");
            var knownInventory = document.progression.lover_mode.inventory.Copy();
            document.progression.lover_mode.inventory = null;
            store.Save("girl0", document);
            var service = new LovePlusPasswordService(store);
            service.Redeem("AsciiWeek");
            service.Redeem(LovePlusPasswordData.Passwords[18]);
            var session = new LovePlusPersistentSession(store, "girl0", () => Clock);
            Need(session.TryLoad() && session.Progression.LoverMode.Wallet.balance == 150,
                "A missing legacy inventory must not block a known wallet's100 reward.");
            Need(session.ScenarioState.ReadBitFlag(0x04000626) == 1 && session.ScenarioState.ReadBitFlag(0x0400061d) == 0,
                "Only the completed money receipt is marked; gift remains pending.");
            Need(session.PendingPasswordRewardNotifications == LovePlusPasswordReceiptKind.Money &&
                session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.Money &&
                session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.None,
                "Independent money delivery produces its own consumable Home notice.");
            session.Save();
            document = store.Load("girl0");
            document.progression.lover_mode.inventory = knownInventory;
            store.Save("girl0", document);
            Need(session.TryLoad() && session.Progression.LoverMode.Inventory.owned[332] && session.Progression.LoverMode.Wallet.balance == 150,
                "Recovered inventory receives its pending gift while the wallet remains paid once.");
            Need(session.PendingPasswordRewardNotifications == LovePlusPasswordReceiptKind.Gift &&
                session.ConsumePasswordRewardNotification() == LovePlusPasswordReceiptKind.Gift,
                "Later gift delivery independently produces the original gift notice.");
            session.StartNewGame(deleteExistingSave: false);
            Need(session.PendingPasswordRewardNotifications == LovePlusPasswordReceiptKind.None,
                "Retiring a loaded slot clears its transient receipt notices.");
            Need(service.Redeem("ＬＶ-ｆ３９８５７２").Status == LovePlusPasswordStatus.Success &&
                store.LoadLegacyPasswordVoiceCode() == 50000 &&
                service.Redeem("ＬＶ－ｐ８７６７２９").Status == LovePlusPasswordStatus.Success &&
                store.LoadLegacyPasswordVoiceCode() == 30002,
                "Mixed full-width LV prefix with half/full-width separator must normalize and switch EVS voice code.");
        }

        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
