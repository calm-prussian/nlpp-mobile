using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// End-to-end verification of Segment 23 per-slot minigame persistence, 3DS Section 23 import,
    /// Friendship (+0x5c) Lover Room unlocks (0x91/0x93 + NEW badges), Minigame Titles 60..67,
    /// and L+ Tool Menu active minigame invitations (items 25, 26, 27).
    /// </summary>
    public static class MiniGameParitySmokeTest
    {
        private static void Need(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("MINIGAME_PARITY_SMOKE_FAILED: " + message);
        }

        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            CheckFriendshipUnlocksAndNewBadges();
            CheckSegment23RecordsTitlesAndLplusMenu();
            CheckSection23BinaryImport();
            CheckDateMiniGameControllerCommands();
            return "MINIGAME_PARITY_SMOKE_OK";
        }

        private static void CheckFriendshipUnlocksAndNewBadges()
        {
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            var special = new LovePlusLoverSpecialItemState(state);
            special.InitializeNewSave();

            var uninit = LovePlusLoverMiniGameMenu.Read(new ScenarioGameState(), out var uninitComplete);
            Need(uninit.SequenceEqual(new[] { 0 }) && !uninitComplete, "Uninitialized save should report incomplete special-item bank.");

            // Initially only Kind 0 (PazzleDama) is unlocked once special-item bank is initialized.
            var initial = LovePlusLoverMiniGameMenu.Read(state, out var complete);
            Need(initial.SequenceEqual(new[] { 0 }) && complete, "Initial Lover Room menu should only list PazzleDama.");

            // Reaching Friendship = 100 grants 145 (0x91) and sets TwinBee+ NEW badge 0x04000693.
            special.SyncOfflineAchievements(relationshipDays: 10, girlId: 0, friendship: 100);
            Need(special.TryOwns(145, out var has145) && has145, "Friendship 100 must grant SpecialItem 145 (0x91).");
            Need(state.ReadBitFlag(0x04000693u) == 1u, "First grant of 145 must set TwinBee+ NEW badge 0x04000693.");
            var withTwin = LovePlusLoverMiniGameMenu.Read(state, out _);
            Need(withTwin.SequenceEqual(new[] { 0, 1 }), "TwinBee+ should appear after Friendship >= 100.");

            // Clearing NEW badge and re-syncing must NOT re-light the NEW badge.
            state.WriteBitFlag(0x04000693u, 0u);
            special.SyncOfflineAchievements(relationshipDays: 11, girlId: 0, friendship: 250);
            Need(state.ReadBitFlag(0x04000693u) == 0u, "Re-syncing after clearing NEW badge must not re-set 0x04000693.");

            // Reaching Friendship = 750 grants 147 (0x93) and sets Kung-Fu NEW badge 0x04000694; order is [0, 2, 1].
            special.SyncOfflineAchievements(relationshipDays: 20, girlId: 0, friendship: 750);
            Need(special.TryOwns(147, out var has147) && has147, "Friendship 750 must grant SpecialItem 147 (0x93).");
            Need(state.ReadBitFlag(0x04000694u) == 1u, "First grant of 147 must set Kung-Fu NEW badge 0x04000694.");
            var allThree = LovePlusLoverMiniGameMenu.Read(state, out complete);
            Need(allThree.SequenceEqual(new[] { 0, 2, 1 }) && complete, "Full Lover Room button order must match native [0, 2, 1].");
        }

        private static void CheckSegment23RecordsTitlesAndLplusMenu()
        {
            var slotA = new ScenarioGameState();
            var slotB = new ScenarioGameState();
            var statsA = new LovePlusLoverStatisticsState(slotA);
            statsA.InitializeNewSave();
            new LovePlusLoverStatisticsState(slotB).InitializeNewSave();
            var specialA = new LovePlusLoverSpecialItemState(slotA);
            specialA.InitializeNewSave();

            var recA = new LovePlusLoverMiniGameRecords(slotA);
            var recB = new LovePlusLoverMiniGameRecords(slotB);

            // Default Konami Top-5 & AAA Top-9
            var defPazzle = recA.ReadPazzleTop5();
            Need(defPazzle[0].Initials == "KON" && defPazzle[0].Score == 2865 && defPazzle[4].Initials == "MIK",
                "Default PazzleDama Top-5 must match KON/ONA/NAM/AMI/MIK.");
            var defTwin = recA.ReadTwinTop9();
            Need(defTwin[0].Initials == "AAA" && defTwin[0].Score == 10000 && defTwin[8].Score == 2000,
                "Default TwinBee+ Top-9 must match AAA 10000..2000.");

            // Cancelled session must NOT increment play count or clear count.
            recA.RecordPazzleSession(solo: true, hard: true, cancelled: true, cleared: true,
                finalStage: 5, score: 70000, maxChain: 9, chara: 0, shioriDefeated: false, pastelDefeated: false, "RIC");
            Need(statsA.TryRead(220, 2, out var pazzleCount) && pazzleCount == 0, "Cancelled session incremented PazzleDama play count.");
            Need(specialA.TryOwns(60, out var c60) && !c60, "Cancelled session granted solo clear title 60.");

            // Partner VS PazzleDama win increments play count & high-score titles (61/62), NOT solo clear title (60).
            recA.RecordPazzleSession(solo: false, hard: false, cancelled: false, cleared: true,
                finalStage: 1, score: 66000, maxChain: 6, chara: 0, shioriDefeated: false, pastelDefeated: false, "RIC");
            Need(statsA.TryRead(220, 2, out pazzleCount) && pazzleCount == 1, "Partner VS did not increment PazzleDama play count.");
            Need(recA.PazzleVsPlayCount == 1u && recA.PazzleVsWinCount == 1u && recA.PazzleVsLoseCount == 0u,
                "Partner VS win did not increment Segment 23 VS play/win counters.");
            Need(specialA.TryOwns(60, out c60) && !c60, "Partner VS erroneously granted solo-only title 60.");
            Need(specialA.TryOwns(61, out var c61) && c61 && specialA.TryOwns(62, out var c62) && c62,
                "66,000 score did not grant titles 61 and 62.");

            // Solo PazzleDama Hard clear + Shiori/Pastel unlock + Top-1 ranking initials edit (isolated from Slot B!)
            int pRank = recA.RecordPazzleSession(solo: true, hard: true, cancelled: false, cleared: true,
                finalStage: 7, score: 88000, maxChain: 10, chara: 9, shioriDefeated: true, pastelDefeated: true, "LP1");
            Need(pRank == 1 && specialA.TryOwns(60, out c60) && c60, "Solo clear did not rank #1 or grant title 60.");
            Need((recA.PazzleUnlockFlags & (LovePlusLoverMiniGameRecords.PazzleFlagHardCleared |
                LovePlusLoverMiniGameRecords.PazzleFlagShioriUnlocked | LovePlusLoverMiniGameRecords.PazzleFlagPastelUnlocked)) == 0x1Cu,
                "Hard clear / Shiori / Pastel unlock flags not persisted.");
            recA.UpdateTopRankInitials(0, 1, "NEN");
            Need(recA.ReadPazzleTop5()[0].Initials == "NEN" && recB.ReadPazzleTop5()[0].Initials == "KON",
                "Ranking boards leaked across save slots.");

            // TwinBee+ 620,000 all-stage clear -> grants 63, 64, 65
            int tRank = recA.RecordTwinBeeSession(cancelled: false, cleared: true, teamScore: 620000, initials: "TWN");
            Need(tRank == 1 && statsA.TryRead(220, 0, out var twinCount) && twinCount == 1, "TwinBee count/rank mismatch.");
            Need(specialA.TryOwns(63, out var c63) && c63 && specialA.TryOwns(64, out var c64) && c64 &&
                 specialA.TryOwns(65, out var c65) && c65, "TwinBee clear + 620k did not grant 63, 64, 65.");

            // Kung-Fu Stage 12 Syaorin clear -> grants 66 and 67
            int kRank = recA.RecordKungFuSession(cancelled: false, cleared: true, syaorinDefeated: true, score: 245000, initials: "KNG");
            Need(kRank == 1 && statsA.TryRead(220, 1, out var kungCount) && kungCount == 1, "Kung-Fu count/rank mismatch.");
            Need(specialA.TryOwns(66, out var c66) && c66 && specialA.TryOwns(67, out var c67) && c67,
                "Kung-Fu Syaorin clear did not grant 66 and 67.");
            var drained = recA.DrainPendingTitleNotices();
            Need(drained.SequenceEqual(new[] { 60, 61, 62, 63, 64, 65, 66, 67 }) && recA.DrainPendingTitleNotices().Length == 0,
                "Pending minigame title notices must drain 60..67 exactly once.");

            // Visiting Status page enables pending items 60, 63, 66 -> unlocks L+ Tool Menu items 25, 26, 27!
            specialA.EnablePendingNewItems(girlId: 0);
            var shared = LovePlusLplusSharedState.NativeConstructor();
            shared.UpdateEnabledFeatures(id => specialA.TryEnabled(id, out var en) && en);
            var now = new DateTime(2026, 12, 22, 12, 0, 0);
            using var tools = new LovePlusLplusTimeTools(shared, () => now, () => 1);
            foreach (var rawItem in new[] { 25, 26, 27 })
            {
                using var menu = new LovePlusLplusToolMenu(shared, tools, () => now);
                menu.Select(2); // PageKind.Games ("和女朋友一起玩")
                Need(menu.Items().Contains(rawItem) && LovePlusLplusToolMenu.SupportsSelection(rawItem),
                    "L+ Tool Menu did not expose unlocked minigame " + rawItem);
                menu.Select(rawItem);
                Need(menu.IsClosed && menu.PendingRequestItem == rawItem, "L+ Tool Menu did not queue request " + rawItem);
            }
        }

        private static void CheckSection23BinaryImport()
        {
            var sec23 = new byte[0x152];
            void PutU32(int off, uint v)
            {
                sec23[off] = (byte)v; sec23[off + 1] = (byte)(v >> 8);
                sec23[off + 2] = (byte)(v >> 16); sec23[off + 3] = (byte)(v >> 24);
            }
            void PutInitials(int off, string s)
            {
                sec23[off] = (byte)s[0]; sec23[off + 1] = (byte)s[1]; sec23[off + 2] = (byte)s[2]; sec23[off + 3] = 0;
            }

            PutU32(0x000, 1u); // version 1
            PutU32(0x008, 3u); // Pazzle clears
            PutU32(0x00c, 11u); // max chain
            PutU32(0x010, 0x1Cu); // Hard + Shiori + Pastel unlocked
            PutU32(0x018, 7u); // VS play count
            PutU32(0x01c, 5u); // VS win count
            PutU32(0x020, 2u); // VS lose count
            PutInitials(0x024, "RIN"); PutU32(0x028, 7u); PutU32(0x02c, 71200u); PutU32(0x030, 1u);
            PutInitials(0x034, "RIN"); PutU32(0x038, 7u); PutU32(0x03c, 71200u); PutU32(0x040, 1u);

            PutU32(0x088, 2u); // TwinBee clears
            PutU32(0x094, 510000u);
            PutInitials(0x098, "MAN"); PutU32(0x09c, 510000u);

            PutU32(0x0ec, 1u); // KungFu clears
            PutU32(0x0f0, 1u); // Syaorin bit
            PutU32(0x0f8, 233000u);
            PutInitials(0x0fc, "NEN"); PutU32(0x100, 233000u);

            var state = new ScenarioGameState();
            var rec = new LovePlusLoverMiniGameRecords(state);
            rec.RestoreImportedSection23(sec23);
            Need(rec.PazzleClearCount == 3u && rec.PazzleMaxChain == 11u && rec.PazzleUnlockFlags == 0x1Cu &&
                 rec.PazzleVsPlayCount == 7u && rec.PazzleVsWinCount == 5u && rec.PazzleVsLoseCount == 2u &&
                 rec.PazzleHighScore == 71200 && rec.ReadPazzleTop5()[0].Initials == "RIN",
                "Section 23 PazzleDama binary import mismatch.");
            Need(rec.TwinClearCount == 2u && rec.TwinHighScore == 510000 && rec.ReadTwinTop9()[0].Initials == "MAN",
                "Section 23 TwinBee binary import mismatch.");
            Need(rec.KungClearCount == 1u && rec.KungSyaorinDefeated && rec.KungHighScore == 233000 &&
                 rec.ReadKungTop9()[0].Initials == "NEN",
                "Section 23 Kung-Fu binary import mismatch.");
        }

        private static void CheckDateMiniGameControllerCommands()
        {
            var registry = new NativeCommandRegistry();
            var controller = new LovePlusMiniGameControllerState();
            LovePlusMiniGameControllerState.Configure(registry, controller);

            Need(registry.IsRegistered(602) && registry.IsRegistered(608) && registry.IsRegistered(1045),
                "Date minigame native commands 602, 608, and 1045 must all be registered.");
            bool has608 = registry.TryGetHandler(608, out var handle608);
            bool has1045 = registry.TryGetHandler(1045, out var handle1045);
            Need(has608 && has1045, "Could not resolve registered handlers for 608 / 1045.");

            // Before native 602, native 608 returns 1u (no active failed session).
            Need(handle608(null).ReturnValue == 1u && !controller.Created,
                "Inactive native 608 must default to 1u.");

            // Selecting Kind 2 (Kung-Fu) defaults FailedEarly=true until a qualifying stage is recorded.
            controller.Select(2u);
            Need(controller.Created && controller.ReadType() == 2u && handle608(null).ReturnValue == 0u,
                "Selecting a date minigame must initialize outcome to early-exit failure (0u).");

            // Reaching Stage 3 (stgZero=2, failedEarly=false) makes native 608 return 1u (date praise branch).
            controller.RecordOutcome(2, failedEarly: false);
            Need(controller.OutcomeValue == 2 && !controller.FailedEarly && handle608(null).ReturnValue == 1u,
                "Qualifying outcome must make native 608 return 1u.");

            // Losing on Stage 1 (stgZero=0, failedEarly=true) makes native 608 return 0u (consolation branch).
            controller.RecordOutcome(0, failedEarly: true);
            Need(controller.FailedEarly && handle608(null).ReturnValue == 0u,
                "Early loss outcome must make native 608 return 0u.");

            // Retiring via native 1045 resets controller cleanly.
            handle1045(null);
            Need(!controller.Created && controller.ReadType() == 0u && handle608(null).ReturnValue == 1u,
                "native 1045 must retire controller and restore native 608 to 1u.");
        }
    }
}
