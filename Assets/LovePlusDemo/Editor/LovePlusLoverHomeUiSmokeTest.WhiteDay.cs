using System;
using System.IO;
using System.Security.Cryptography;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool rtcWhiteDay;
        private static string rtcWhiteDaySourceSave, rtcWhiteDaySourceSha256;
        private static uint rtcWhiteDaySourceGift, rtcWhiteDaySourceReceipt;
        private static int rtcWhiteDayEffectiveType;

        public static void RunWhiteDayFromCommandLine()
        {
            RunSeasonalFromCommandLine();
            rtcWhiteDay = true;
            rtcClock = new DateTime(2026, 3, 14, 8, 30, 0);
            rtcWhiteDaySourceSave = Environment.GetEnvironmentVariable("LOVEPLUS_WHITE_DAY_SOURCE_SAVE");
            Require(!string.IsNullOrEmpty(rtcWhiteDaySourceSave) && File.Exists(rtcWhiteDaySourceSave),
                "White Day requires an actual completed Valentine QA save.");
            rtcWhiteDaySourceSha256 = null; rtcWhiteDaySourceReceipt = rtcWhiteDaySourceGift = 0;
            rtcWhiteDayEffectiveType = -1;
        }

        private static void InitializeWhiteDayFixture(LovePlusPersistentSession live)
        {
            var bytes = File.ReadAllBytes(rtcWhiteDaySourceSave);
            using (var sha = SHA256.Create())
                rtcWhiteDaySourceSha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            var document = LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(bytes));
            var source = LovePlusSaveCodec.Restore(document);
            var girlFlag = (uint)rtcGirl * 0x01000000u;
            rtcWhiteDaySourceGift = 39u + (uint)rtcGirl * 3;
            var receipts = new LovePlusLoverReceivedGiftState(source.ScenarioState);
            rtcWhiteDaySourceReceipt = receipts.ReadReceipt((int)rtcWhiteDaySourceGift);
            Require(source.Progression.LoverMode.IsActive && source.Progression.LoverMode.GirlId == rtcGirl &&
                source.Progression.LoverMode.CharacterType == rtcCharacterType &&
                source.StoryMode.LoverCurrentDay.Date == new DateTime(2026, 2, 14) &&
                source.StoryMode.LoverCurrentDay.Plan.Record(0).EventProcessed != 0 &&
                source.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership((int)rtcWhiteDaySourceGift) &&
                receipts.ReadStatus((int)rtcWhiteDaySourceGift) == 21 && rtcWhiteDaySourceReceipt != 0 &&
                source.ScenarioState.ReadBitFlag(0x01000012 + girlFlag) == 1 &&
                source.ScenarioState.ReadBitFlag(0x01000013 + girlFlag) == 0,
                "White Day source did not contain the original completed Valentine result.");
            //Copy the actual complete result into this verifier's isolated slot.
            //No relation, flag, qualification, day or inventory field is edited.
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(live.SlotName, document);
            Require(live.TryLoad(), "Actual Valentine source failed independent disk load.");
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => rtcClock));
            Call("RecreateStoryModeSession");
            Call("StartOrContinueStory", true, true);
        }

        private static bool TryFinishWhiteDay(LovePlusPersistentSession live, GameObject home)
        {
            if (!rtcSent || home == null || !home.activeInHierarchy || live.HasScheduledEventCheckpoint) return false;
            Require(rtcCancelled && rtcSeasonalPlanCancelled && rtcSelectorCaptured && rtcSelectionRead &&
                (rtcCancelGift ? rtcSelectorCancelled : rtcGiftConfirmed),
                "White Day bypassed its actual plan, checkpoint retry or present selector.");
            VerifySeasonalDiaryCompleted(live);
            Call("SaveFromUi");
            Require(live.TryLoad(), "Completed White Day failed formal disk reload.");
            VerifySeasonalDiaryReloaded(live);
            var inventory = live.Progression.LoverMode.Inventory;
            var receipt = new LovePlusLoverReceivedGiftState(live.ScenarioState);
            Require(inventory.TryReadSecondaryOwned(464, out var given) && given &&
                inventory.TryReadGivenDate(464, out var givenDate) && givenDate?.Date == rtcClock.Date &&
                inventory.GetStatus(464) == 8 &&
                new LovePlusLoverGiftHistory(live.ScenarioState).TryReadFirstGift(out var first) && first == 464 &&
                live.ScenarioState.ReadBitFlag(0x01000013u + (uint)rtcGirl * 0x01000000u) == 1,
                "White Day lost its actual sent gift, date, status, history or completion.");
            Require(inventory.ReadDateAccessoryOwnership((int)rtcWhiteDaySourceGift) &&
                receipt.ReadStatus((int)rtcWhiteDaySourceGift) == 21 &&
                receipt.ReadReceipt((int)rtcWhiteDaySourceGift) == rtcWhiteDaySourceReceipt &&
                live.StoryMode.LoverCurrentDay.Date == rtcClock.Date &&
                live.StoryMode.LoverCurrentDay.Plan.Record(0).EventProcessed != 0 &&
                live.StoryMode.LoverCurrentDay.Plan.Record(0).Event.Token == rtcToken,
                "Clock/White Day changed the original Valentine receipt or lost the completed plan.");
            Call("RecreateStoryModeSession");
            Require(!Get<LovePlusStoryModeSession>("storyModeSession").TryBeginDueLoverAction(rtcClock,
                (_, __, ___, ____) => throw new Exception("Completed White Day was rerolled."), out _, out _),
                "White Day repeated after disk reload.");
            using (var sha = SHA256.Create())
                Require(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(rtcWhiteDaySourceSave))).Replace("-", "").ToLowerInvariant() ==
                    rtcWhiteDaySourceSha256, "Source Valentine QA save was modified.");
            rtcReturned = true;
            Capture("white-day-returned-with-valentine-receipt");
            Finish(); return true;
        }
    }
}
