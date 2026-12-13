using System;
using System.Globalization;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool rtcGirlBirthday;
        private static object GirlBirthdayReport => new
        {
            enabled = rtcGirlBirthday, purchased = rtcGirlBirthday && rtcChristmasPurchaseCompleted,
            present = rtcChristmasPresent, price = rtcChristmasPurchasePrice, shop = rtcChristmasShopId,
            scope = "Original calendar heroine birthday and complete Home/refine/ScriptProcess; initial relationship/type/profile/date and direct original p939 purchase are explicit fixtures. No birthday token, completion flag, gift result or RNG injected."
        };

        public static void RunGirlBirthdayFromCommandLine()
        {
            RunHomeRtc(false); rtcGirlBirthday = true;
            rtcCharacterType = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_UI_CHARACTER_TYPE"), out var type) ? type : 0;
            Require(LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)rtcGirl, rtcCharacterType),
                "Invalid original heroine personality.");
            var year = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_YEAR"), out var y) ? y : 2027;
            var day = LovePlusTitleNativeDocument.Load().Date(year, rtcGirl).days.Single();
            rtcClock = new DateTime(year, day / 100, day % 100, 18, 37, 0);
            rtcChristmasPresent = -1; rtcChristmasPurchasePrice = 0; rtcChristmasShopId = -1;
            rtcChristmasPurchaseCompleted = false;
        }

        private static void VerifyGirlBirthdayEntry(LovePlusPersistentSession live)
        {
            var branch = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)rtcGirl,
                live.Progression.LoverMode.CharacterType.Value);
            var bank = new[] { 0x14UL, 0x0bUL, 0x01UL }[rtcGirl];
            var expected = bank << 56 | 971UL << 40 | 0x118UL << 24 | (ulong)(branch + 1) << 16 | 1;
            Require(rtcToken == expected && rtcChristmasPurchaseCompleted,
                "Heroine birthday did not use its real calendar/personality root and purchased gift.");
        }

        private static void VerifyAnnualPersonalityEntry(LovePlusPersistentSession live)
        {
            var branch = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)rtcGirl,
                live.Progression.LoverMode.CharacterType.Value);
            var bank = new[] { 0x14UL, 0x0bUL, 0x01UL }[rtcGirl];
            Require(rtcToken == (bank << 56 | 37UL << 40 | 0x140UL << 24 | (ulong)(branch + 1) << 16 | 1),
                "Annual Home did not select the original legal personality branch.");
        }

        private static bool TryFinishGirlBirthday(LovePlusPersistentSession live, GameObject home)
        {
            if (!rtcSelected || home == null || !home.activeInHierarchy || live.HasScheduledEventCheckpoint) return false;
            Require(rtcCancelled && rtcSelectionRead && (rtcCancelGift ? rtcSelectorCancelled && !rtcSent : rtcGiftConfirmed && rtcSent),
                "Heroine birthday omitted rollback/retry or original selection/sending.");
            VerifyHomeEventArchiveCompleted(live);
            var before = HomeArchiveRewardsFingerprint(live);
            Call("SaveFromUi");
            Require(live.TryLoad(), "Heroine birthday completion did not reload.");
            Require(before == HomeArchiveRewardsFingerprint(live), "Birthday reward or given history changed during reload.");
            Require(live.ScenarioState.ReadBitFlag(0x01000016u + (uint)rtcGirl * 0x01000000u) == 1,
                "Original heroine birthday completion flag was not saved.");
            var inventory = live.Progression.LoverMode.Inventory;
            if (!rtcCancelGift)
                Require(inventory.TryReadSecondaryOwned(rtcChristmasPresent, out var given) && given &&
                    inventory.TryReadGivenDate(rtcChristmasPresent, out var date) && date?.Date == rtcClock.Date,
                    "Heroine birthday did not retain its actual given present and date.");
            else
                Require(inventory.owned[rtcChristmasPresent] && inventory.GetStatus((uint)rtcChristmasPresent) == 1,
                    "Cancelling birthday selection consumed the purchased present.");
            VerifyHomeEventArchiveReloaded(live);
            //Repeat the real full RTC predicate graph against a private copy.
            VerifyChristmasNotRepeated(live);
            rtcReturned = true; Capture("girl-birthday-returned-and-reloaded"); Finish(); return true;
        }
    }
}
