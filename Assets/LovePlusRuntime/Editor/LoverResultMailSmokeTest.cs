using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverResultMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_result_mail_native.json")));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            var cases = 0;
            foreach (var row in proof["rows"])
            {
                //ARM's all120-protected adversarial fixture is not reachable
                //through the actual100-protection UI cap. Test its failure
                //result in Python; do not fabricate that portable save state.
                if ((bool)row["full"]) continue;
                var progression = Create((int)row["girl"],(int)row["character"],(int)row["feeling"]);
                progression.LoverMode.AddFriendshipDelta((int)row["friendship"]);
                var game = Seed((uint)row["seed"]);
                var now = new DateTime(2012,4,(int)row["day"],(int)row["hour"],(int)row["minute"],0);
                var result = new LovePlusLoverResultMailDelivery(game,progression,catalog).AttemptRequest(
                    new LovePlusLoverDateMailRequests.Request { girl=(byte)row["girl"],kind=(byte)row["kind"] },
                    now, now.DayOfWeek == DayOfWeek.Sunday, false);
                Require(result.SelectedId==(int)row["selected"], "Selected original result mail differs: " + row);
                Require((result.Received!=null)==((int)row["received"]!=0), "Second qualification/storage differs");
                Require(game.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()), "Result mail RNG differs");
                Require(progression.LoverMode.Feeling==(int)row["after_feeling"], "Result mail raw Feeling delta differs");
                if (result.Received!=null)
                {
                    Require(result.Received.NativeBodyStyle==(int)row["style"] && !result.Received.IsRead,
                        "Fixed body style/read state differs");
                    Require(new LovePlusLoverMailDateEffects(game).TryReadDateReplyEnabled(result.Received,out var enabled) && enabled,
                        "280190 reply bit4 not recorded");
                    var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(progression,game,1))));
                    var mail=restored.Progression.FriendMode.Communications.Mail.Single();
                    Require(new LovePlusLoverMailDateEffects(restored.ScenarioState).TryReadDateReplyEnabled(mail,out enabled) && enabled,
                        "Result mail identity/reply bit lost on reload");
                }
                cases++;
            }
            VerifyClock(catalog);
            VerifyMissedDateRequests(catalog);
            VerifyNaturalMailForLowFeeling(catalog);
            VerifyRealtimeContactMail(catalog);
            VerifyRealtimeTravelMail(catalog);
            VerifyRealtimeSuspendedAccumulationRoundTrip(catalog);
            VerifyRealtimeQuestNotices(catalog);
            VerifyRealtimeQuestNoticeDeadline(catalog);
            VerifyRealtimeQuestNoticeRearm(catalog);
            VerifyRealtimeRelationshipAndPeriodicNotices(catalog);
            VerifyRealtimeScriptAndCalendarNotices(catalog);
            VerifyRealtimeMissedBandHolidayNotices(catalog);
            VerifyPhotoMailStagingAndDelivery(catalog);
            VerifyMailAuditP1Fixes(catalog);
            Debug.Log("LoverResultMailSmokeTest passed: " + cases + " ARM selection/receipt cases, poll/reload/day-reset gates.");
        }

        public static void RunPhotoMailParityFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var conditionPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes");
            var sendInfoPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes");
            var catalog = File.Exists(conditionPath) && File.Exists(sendInfoPath)
                ? LovePlusFriendMailNativeCatalog.Parse(File.ReadAllBytes(conditionPath), File.ReadAllBytes(sendInfoPath))
                : LovePlusFriendMailNativeCatalog.LoadFromResources();
            VerifyPhotoMailStagingAndDelivery(catalog);
            Debug.Log("LOVEPLUS_PHOTO_MAIL_PARITY_PASS: all 8 Lover Photo Mail rules, replies 495/500, and capture plans verified.");
        }

        public static void RunRealtimeCatchupHolidayMailFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var conditionPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes");
            var sendInfoPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes");
            var externalRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (!File.Exists(conditionPath) && !string.IsNullOrEmpty(externalRoot) &&
                LovePlus.Content.LovePlusResources.HasContentIndex(externalRoot))
            {
                var mount = LovePlus.Content.LovePlusResources.Mount(externalRoot);
                while (mount.MoveNext()) { }
            }
            var catalog = File.Exists(conditionPath) && File.Exists(sendInfoPath)
                ? LovePlusFriendMailNativeCatalog.Parse(File.ReadAllBytes(conditionPath), File.ReadAllBytes(sendInfoPath))
                : LovePlusFriendMailNativeCatalog.LoadFromResources();
            VerifyClock(catalog);
            VerifyMissedDateRequests(catalog);
            VerifyNaturalMailForLowFeeling(catalog);
            VerifyRealtimeContactMail(catalog);
            VerifyRealtimeTravelMail(catalog);
            VerifyRealtimeSuspendedAccumulationRoundTrip(catalog);
            VerifyRealtimeQuestNotices(catalog);
            VerifyRealtimeQuestNoticeDeadline(catalog);
            VerifyRealtimeQuestNoticeRearm(catalog);
            VerifyRealtimeScriptAndCalendarNotices(catalog);
            VerifyRealtimeMissedBandHolidayNotices(catalog);
            VerifyPhotoMailStagingAndDelivery(catalog);
            VerifyMailAuditP1Fixes(catalog);
            Debug.Log("LOVEPLUS_REALTIME_CATCHUP_HOLIDAY_MAIL_PASS: all RTM mail & 27e04c holiday catch-up checks passed.");
        }

        public static void RunMailAuditP1FixesFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var conditionPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes");
            var sendInfoPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes");
            var externalRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (!File.Exists(conditionPath) && !string.IsNullOrEmpty(externalRoot) &&
                LovePlus.Content.LovePlusResources.HasContentIndex(externalRoot))
            {
                var mount = LovePlus.Content.LovePlusResources.Mount(externalRoot);
                while (mount.MoveNext()) { }
            }
            var catalog = File.Exists(conditionPath) && File.Exists(sendInfoPath)
                ? LovePlusFriendMailNativeCatalog.Parse(File.ReadAllBytes(conditionPath), File.ReadAllBytes(sendInfoPath))
                : LovePlusFriendMailNativeCatalog.LoadFromResources();
            VerifyMailAuditP1Fixes(catalog);
            Debug.Log("LOVEPLUS_MAIL_AUDIT_P1_PASS: midnight rollover, 0x5c5 White Day Eve, UnlockedSlot/ClearDateReplyState, Photo Mail attachment lifecycle, and 3DS Retrospect/staged mail import verified.");
        }

        private static void VerifyPhotoMailStagingAndDelivery(LovePlusFriendMailNativeCatalog catalog)
        {
            // 0. Exhaustive FUN_00422f58 try-on outfit table & FUN_0027f564 capture plan verification.
            Require(LovePlusPhotoMailRules.EligibleTryOnClothingBits.Count == 22, "Expected 22 casual try-on bits (0..14, 31..37)");
            Require(!LovePlusPhotoMailRules.IsPhotoMailId(0x584), "0x584 is text-only in code.bin FUN_00284228/002861c4");
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var bit in LovePlusPhotoMailRules.EligibleTryOnClothingBits)
                {
                    Require(LovePlusPhotoMailRules.TryResolveTryOnOutfit(girl, bit, out var clothSel, out var variant) &&
                        clothSel > 0, $"Failed to resolve try-on outfit for girl={girl} bit={bit}");
                    if (bit >= 32)
                        Require(variant == (girl == 2 ? 101 + (bit - 32) % 2 : 1 + (bit - 32) % 2),
                            $"Variant mismatch for girl={girl} bit={bit}: got {variant}");
                }

                var sampleAppearance = LovePlusLoverAppearanceState.CreateNew();
                sampleAppearance.EnsureInitializedForFashion((uint)girl, 0u);
                uint seq = 1u;
                uint Rng(uint bound) => bound <= 1u ? 0u : (seq = seq * 1664525u + 1013904223u) % bound;
                foreach (var id in new[] { 0x58B, 0x58C, 0x58D, 0x58E, 0x58F, 0x590, 0x597, 0x5A5 })
                {
                    var extra = id == 0x597 ? (byte)32 : id == 0x590 ? (byte)3 : (byte)0;
                    var plan = LovePlusPhotoMailRules.BuildCapturePlan(id, girl, extra, sampleAppearance, Rng);
                    Require(plan.SpotSelector > 0 && plan.MotionSelector > 0 && plan.CameraSelector > 0,
                        $"Invalid capture plan for girl={girl} mail=0x{id:X}");
                    if (id == 0x58B) Require(plan.ClockHour == 9 && plan.SpotSelector != 166, "0x58B morning spot/hour rule violated");
                    if (id == 0x58C) Require(plan.ClockHour == 12 && plan.SpotSelector != 166, "0x58C midday spot/hour rule violated");
                    if (id == 0x58D) Require(plan.ClockHour == 17 && plan.SpotSelector != 165, "0x58D afternoon spot/hour rule violated");
                    if (id == 0x5A5) Require(plan.OverrideCloth0 == new short[] { 85, 170, 250 }[girl] && plan.ClearBottomSlot1 && plan.RemoveCoat,
                        "0x5A5 Yukata override mismatch");
                }
            }

            // 1. 0x5A5 (1445): 4th Sunday of August (2026-08-23), staged in morning, delivered only during 15:00..17:59 when festival flag is set.
            {
                var (game, prog) = CreateRealtimeQuestMailFixture();
                prog.LoverMode.AddFriendshipDelta(255);
                var cal = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 1), 0);
                var receiver = new LovePlusLoverResultMailDelivery(game, prog, catalog);
                var augSunMorning = new DateTime(2026, 8, 23, 9, 10, 0);
                Require(!receiver.Poll(augSunMorning, true, false, cal, stagePhotoMail: true).Any(m => m.NativeMailId == 0x5A5),
                    "0x5A5 must not deliver at 09:10 before 15:00..17:59");
                Require(LovePlusPhotoMailRules.TryReadStaged(game, out var stagedId, out _) && stagedId == 0x5A5,
                    "0x5A5 must stage as highest-priority Photo Mail on 4th Sunday of August");
                var augSunAfternoon = new DateTime(2026, 8, 23, 15, 30, 0);
                Require(!receiver.Poll(augSunAfternoon, true, false, cal, stagePhotoMail: true).Any(m => m.NativeMailId == 0x5A5),
                    "0x5A5 requires one of the summer festival story flags (0x94001f04 / 0x8b001f22 / 0x81001f0a)");
                game.WriteBitFlag(0x94001f04u, 1);
                var yukata = receiver.Poll(augSunAfternoon.AddMinutes(6), true, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == 0x5A5);
                Require(yukata != null && yukata.NativeHasAttachment && !LovePlusPhotoMailRules.TryReadStaged(game, out _, out _),
                    "0x5A5 must deliver at 15:36 with NativeHasAttachment=true and clear staged slot");
            }

            // 2. 0x58E (1422, flags_20c & 0x80 != 0) & 0x597 (1431, flags_20c & 0x80 == 0 + Reply 500 clothing unlock + all-22-unlocked fallthrough).
            {
                var (shopGame, shopProg) = CreateRealtimeQuestMailFixture();
                shopProg.LoverMode.AddFriendshipDelta(255); // rank 3 (< 750): must NOT stage 0x58E
                shopProg.LoverMode.Appearance.EnsureInitializedForFashion(0u, 3u);
                shopProg.LoverMode.Appearance.flags_20c |= 0x80u;
                shopGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 1u);
                shopGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1u, 53u); // 53 % 30 == 23
                var cal = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 1), 0);
                var tueMorning = new DateTime(2026, 10, 13, 9, 0, 0);
                Require(!LovePlusPhotoMailRules.TryEvaluateStagingCascade(shopGame, shopProg, tueMorning, cal, out _, out _),
                    "Rank 3 (< 750 friendship) must not stage 0x58E");
                shopProg.LoverMode.AddFriendshipDelta(600); // 855 >= 750 -> rank 4
                var shopReceiver = new LovePlusLoverResultMailDelivery(shopGame, shopProg, catalog);
                shopReceiver.Poll(tueMorning, false, false, cal, stagePhotoMail: true);
                Require(LovePlusPhotoMailRules.TryReadStaged(shopGame, out var stagedShop, out _) && stagedShop == 0x58E,
                    "relDays%30==23 with rank>=4 and flags_20c&0x80 must stage 0x58E");
                var shopMail = shopReceiver.Poll(new DateTime(2026, 10, 13, 15, 15, 0), false, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == 0x58E);
                Require(shopMail != null && shopMail.NativeHasAttachment, "0x58E must deliver in weekday band 4 with attachment");

                var (tryGame, tryProg) = CreateRealtimeQuestMailFixture();
                tryProg.LoverMode.AddFriendshipDelta(800); // rank 4 (>= 750)
                tryProg.LoverMode.Appearance.EnsureInitializedForFashion(0u, 3u);
                tryProg.LoverMode.Appearance.flags_20c &= ~0x80u;
                tryGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 1u);
                tryGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1u, 23u);
                var tryReceiver = new LovePlusLoverResultMailDelivery(tryGame, tryProg, catalog);
                tryReceiver.Poll(tueMorning, false, false, cal, stagePhotoMail: true);
                Require(LovePlusPhotoMailRules.TryReadStaged(tryGame, out var stagedTry, out var stagedBit) &&
                    stagedTry == 0x597 && LovePlusPhotoMailRules.EligibleTryOnClothingBits.Contains(stagedBit),
                    "relDays%30==23 with flags_20c&0x80==0 must stage 0x597 and a valid locked casual bit");
                var tryAfternoon = new DateTime(2026, 10, 13, 15, 20, 0);
                var tryMail = tryReceiver.Poll(tryAfternoon, false, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == 0x597);
                Require(tryMail != null && tryMail.NativeHasAttachment && tryMail.NativeDownloadedGroup == stagedBit,
                    "0x597 must deliver with NativeHasAttachment=true and NativeDownloadedGroup=clothBit");

                // Reply 500 unlocks clothing_unlock_2bc[clothBit] and enqueues 0x598!
                tryProg.CommitPlayerActive(LovePlusPlayerActiveState.CreateNew());
                var reply500 = new LovePlusLoverMailReplyTransaction(LovePlusSaveCodec.Capture(tryProg, tryGame, 1), catalog: catalog);
                reply500.Send(tryMail.Id, 500, -1, tryAfternoon.AddMinutes(2), false, false);
                var unlockedMask = reply500.Progression.LoverMode.Appearance.clothing_unlock_2bc[stagedBit >> 5];
                Require((unlockedMask & (1u << (stagedBit & 31))) != 0u &&
                    reply500.Progression.FriendMode.Communications.PendingMail.Count == 1,
                    "Replying 500 to 0x597 must unlock clothing_unlock_2bc[clothBit] and queue 0x598");

                // When all 22 casual bits are unlocked, 0x597 falls through to 0x58F (rank >= 5, friendship >= 1200)!
                var (allUnlGame, allUnlProg) = CreateRealtimeQuestMailFixture();
                allUnlProg.LoverMode.AddFriendshipDelta(1500); // rank 5 (>= 1200)
                allUnlProg.LoverMode.Appearance.EnsureInitializedForFashion(0u, 3u);
                foreach (var bit in LovePlusPhotoMailRules.EligibleTryOnClothingBits)
                    allUnlProg.LoverMode.Appearance.clothing_unlock_2bc[bit >> 5] |= 1u << (bit & 31);
                allUnlGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 1u);
                allUnlGame.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1u, 23u);
                Require(LovePlusPhotoMailRules.TryEvaluateStagingCascade(allUnlGame, allUnlProg, tueMorning, cal, out var fallthroughId, out _) &&
                    fallthroughId == 0x58F,
                    "When all 22 casual outfits are unlocked, 0x597 must fall through to lower-priority Photo Mail");
                var selfReceiver = new LovePlusLoverResultMailDelivery(allUnlGame, allUnlProg, catalog);
                var selfEvening = new DateTime(2026, 10, 13, 18, 15, 0); // band 5 (18:00..20:59)
                var selfMail = selfReceiver.Poll(selfEvening, false, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == 0x58F);
                Require(selfMail != null && selfMail.NativeHasAttachment,
                    "0x58F milestone selfie must deliver in evening band 5 with NativeHasAttachment=true");
            }

            // 3. 0x590 (1424, Hairstyle Preview + Reply 495 sets appearance.hair_213).
            {
                var (hairGame, hairProg) = CreateRealtimeQuestMailFixture();
                hairProg.LoverMode.AddFriendshipDelta(255);
                hairProg.LoverMode.Appearance.EnsureInitializedForFashion(0u, 3u);
                var initialHairChoice = hairProg.LoverMode.Appearance.hair_212;
                var appts = hairProg.LoverMode.Appointments;
                appts.BeginDraft(1);
                appts.SelectDate(new DateTime(2026, 10, 18, 12, 0, 0));
                appts.SelectSpot(201);
                appts.CommitDraft(false);
                new LovePlusLoverMailNotificationState(hairGame).ObserveReceived(0x4c4, 0, true);
                var cal = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 1), 0);
                var hairReceiver = new LovePlusLoverResultMailDelivery(hairGame, hairProg, catalog);
                var hairNow = new DateTime(2026, 10, 14, 12, 15, 0);
                var hairMail = hairReceiver.Poll(hairNow, false, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == 0x590);
                Require(hairMail != null && hairMail.NativeHasAttachment && hairMail.NativeDownloadedGroup.HasValue &&
                    hairMail.NativeDownloadedGroup.Value != initialHairChoice,
                    "0x590 must stage & deliver distinct preview hair choice when slot 1 is active and 0x4c4 was received");

                hairProg.CommitPlayerActive(LovePlusPlayerActiveState.CreateNew());
                var reply495 = new LovePlusLoverMailReplyTransaction(LovePlusSaveCodec.Capture(hairProg, hairGame, 1), catalog: catalog);
                reply495.Send(hairMail.Id, 495, -1, hairNow.AddMinutes(3), false, false);
                Require(reply495.Progression.LoverMode.Appearance.hair_213 == unchecked((sbyte)hairMail.NativeDownloadedGroup.Value),
                    "Replying 495 to 0x590 must assign appearance.hair_213 to the previewed hair choice");
            }

            // 4. 0x58B / 0x58C / 0x58D Sunday outing & date-busy suppression.
            {
                var (sunGame, sunProg) = CreateRealtimeQuestMailFixture();
                var history = new LovePlusLoverMailNotificationState(sunGame);
                history.ObserveReceived(0x58F, 0, true); // Isolate Sunday outing branch
                var cal = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 1), 0);
                var sunDate = new DateTime(2026, 10, 18, 8, 30, 0); // Sunday
                var sunReceiver = new LovePlusLoverResultMailDelivery(sunGame, sunProg, catalog);

                // Busy with date today suppresses Sunday outing staging.
                sunGame.WriteBitFlag(0x0400063cu, 1);
                Require(!LovePlusPhotoMailRules.TryEvaluateStagingCascade(sunGame, sunProg, sunDate, cal, out _, out _),
                    "Date-completed flag 0x0400063c must suppress Sunday outing Photo Mail");
                sunGame.WriteBitFlag(0x0400063cu, 0);

                sunReceiver.EnsureRealtimePhotoMailStagedForDay(sunDate, cal);
                Require(LovePlusPhotoMailRules.TryReadStaged(sunGame, out var outingId, out _) &&
                    outingId is 0x58B or 0x58C or 0x58D,
                    "Free Sunday must stage one of 0x58B / 0x58C / 0x58D");
                var targetHour = outingId == 0x58B ? 9 : outingId == 0x58C ? 12 : 15;
                var outingMail = sunReceiver.Poll(new DateTime(2026, 10, 18, targetHour, 10, 0), true, false, cal, stagePhotoMail: true)
                    .SingleOrDefault(m => m.NativeMailId == outingId);
                Require(outingMail != null && outingMail.NativeHasAttachment,
                    $"Staged Sunday outing 0x{outingId:X} must deliver in its target band ({targetHour}:10) with attachment");
            }
        }

        private static void VerifyRealtimeMissedBandHolidayNotices(LovePlusFriendMailNativeCatalog catalog)
        {
            // 1. Christmas 12/25 0:00 (0x5b8, style 12): player closes app on 12/24 night and reopens on 12/25 AM 09:36.
            var (xmasGame, xmasProg) = CreateRealtimeQuestMailFixture();
            var xmasCalendar = new LovePlusLoverCalendar(null, new DateTime(2025, 2, 14), 0);
            var xmasReceiver = new LovePlusLoverResultMailDelivery(xmasGame, xmasProg, catalog);
            xmasReceiver.Poll(new DateTime(2026, 12, 24, 21, 30, 0), false, false, xmasCalendar);
            var xmasMorning = xmasReceiver.Poll(new DateTime(2026, 12, 25, 9, 36, 0), false, false, xmasCalendar);
            var xmasCard = xmasMorning.SingleOrDefault(mail => mail.NativeMailId == 0x5b8);
            Require(xmasCard != null && xmasCard.NativeBodyStyle == 12 && xmasCard.NativeRealtimeReceipt == true &&
                xmasCard.HasNativeTimestamp && xmasCard.NativeMonth == 12 && xmasCard.NativeDay == 25 &&
                xmasCard.NativeHour == 0 && xmasCard.NativeMinute == 0,
                "Overnight 12/24->12/25 09:36 resume must replay band 0 and deliver 0x5b8 stamped 12/25 0:00 with style 12");
            Require(!xmasReceiver.Poll(new DateTime(2026, 12, 25, 9, 41, 0), false, false, xmasCalendar)
                .Any(mail => mail.NativeMailId == 0x5b8),
                "0x5b8 Christmas card must not duplicate after catch-up receipt");

            // 2. Multi-day gap (>= 2 days: 12/22 10:00 -> 12/25 09:36): 27e04c clamps to yesterday+today and still delivers 0x5b8 at 12/25 0:00.
            var (gapGame, gapProg) = CreateRealtimeQuestMailFixture();
            var gapReceiver = new LovePlusLoverResultMailDelivery(gapGame, gapProg, catalog);
            gapReceiver.Poll(new DateTime(2026, 12, 22, 10, 0, 0), false, false, xmasCalendar);
            var gapCard = gapReceiver.Poll(new DateTime(2026, 12, 25, 9, 36, 0), false, false, xmasCalendar)
                .SingleOrDefault(mail => mail.NativeMailId == 0x5b8);
            Require(gapCard != null && gapCard.NativeMonth == 12 && gapCard.NativeDay == 25 &&
                gapCard.NativeHour == 0 && gapCard.NativeMinute == 0,
                "Multi-day gap ending on 12/25 morning must still replay 12/25 0:00 and deliver 0x5b8");

            // 3. Player birthday 0:00 (0x59c, style 7): last session 4/15 22:00 -> reopen 4/16 10:00.
            var (bdayGame, bdayProg) = CreateRealtimeQuestMailFixture();
            var bdayProfile = new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 4, 16);
            var bdayCalendar = new LovePlusLoverCalendar(bdayProfile, new DateTime(2025, 2, 14), 0);
            var bdayReceiver = new LovePlusLoverResultMailDelivery(bdayGame, bdayProg, catalog);
            bdayReceiver.Poll(new DateTime(2026, 4, 15, 22, 0, 0), false, false, bdayCalendar);
            var bdayMail = bdayReceiver.Poll(new DateTime(2026, 4, 16, 10, 0, 0), false, false, bdayCalendar)
                .SingleOrDefault(mail => mail.NativeMailId == 0x59c);
            Require(bdayMail != null && bdayMail.NativeBodyStyle == 7 && bdayMail.NativeMonth == 4 &&
                bdayMail.NativeDay == 16 && bdayMail.NativeHour == 0 && bdayMail.NativeMinute == 0,
                "Overnight birthday resume must replay band 0 and deliver 0x59c stamped 4/16 0:00 with style 7");

            // 4. Fresh save epoch (2000-01-01): 27e04c skips catch-up when previous.Year <= 2000.
            var (freshGame, freshProg) = CreateRealtimeQuestMailFixture();
            var freshReceiver = new LovePlusLoverResultMailDelivery(freshGame, freshProg, catalog);
            Require(!freshReceiver.Poll(new DateTime(2026, 12, 25, 9, 36, 0), false, false, xmasCalendar)
                .Any(mail => mail.NativeMailId == 0x5b8),
                "Unobserved 2000-01-01 epoch must not fabricate historical catch-up bands");
        }

        private static void VerifyRealtimeQuestNotices(LovePlusFriendMailNativeCatalog catalog)
        {
            var afternoonQuests = new[] { 1, 2, 3, 4, 5 };
            var eveningQuests = new[] { 13, 14, 15, 17 };
            var eveningMail = new[] { 0x448, 0x449, 0x441, 0x442 };
            var cases = new[]
            {
                (month: 4, finished: false, variant: 5u, notice: 0x42c, seasonNotice: 0x432),
                (month: 4, finished: true, variant: 0u, notice: 0x42c, seasonNotice: 0x432),
                (month: 4, finished: true, variant: 1u, notice: 0x42c, seasonNotice: 0x432),
                (month: 7, finished: true, variant: 2u, notice: 0x42d, seasonNotice: 0x433),
                (month: 10, finished: true, variant: 3u, notice: 0x42e, seasonNotice: 0x434),
                (month: 1, finished: true, variant: 4u, notice: 0x42f, seasonNotice: 0x435),
                (month: 4, finished: true, variant: 5u, notice: 0x430, seasonNotice: 0x432)
            };
            foreach (var item in cases)
            {
                var (game, progression) = CreateRealtimeQuestMailFixture();
                var now = new DateTime(2026, item.month, 12, 15, 0, 0);
                if (item.finished)
                {
                    LovePlusFriendQuestState.Activate(game, 1);
                    LovePlusFriendQuestState.Complete(game, 1, now.AddDays(-1));
                }
                game.WriteU8Flag(0x0400021d, item.variant);
                // Start in reverse order to ensure selection follows record ID rather than insertion.
                foreach (var id in eveningQuests.Concat(afternoonQuests).Reverse())
                    LovePlusFriendQuestState.StartFromScenario(game, id, dueDate: now.Date.AddDays(14));
                var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
                var afternoon = receiver.Poll(now, false, false)
                    .Where(mail => mail.NativeMailId >= 0x42c && mail.NativeMailId <= 0x435).ToArray();
                Require(afternoon.Select(mail => mail.NativeMailId).SequenceEqual(new[] { item.notice, item.seasonNotice }) &&
                    afternoon.All(mail => mail.NativeBodyStyle == 13 && mail.GirlSelector == 0 && !mail.IsRead),
                    "Active quest records used a wrong variant, season, sender, style or order");
                var evening = receiver.Poll(now.AddHours(3), false, false)
                    .Where(mail => eveningMail.Contains(mail.NativeMailId));
                Require(evening.Select(mail => mail.NativeMailId).SequenceEqual(eveningMail),
                    "Evening quest notices did not follow the original active record order");
            }
        }

        private static void VerifyRealtimeQuestNoticeDeadline(LovePlusFriendMailNativeCatalog catalog)
        {
            var (game, progression) = CreateRealtimeQuestMailFixture();
            var now = new DateTime(2026, 11, 30, 15, 0, 0);
            LovePlusFriendQuestState.StartFromScenario(game, 1, dueDate: now.Date.AddDays(24));
            LovePlusFriendQuestState.Activate(game, 2); // Legacy active record with no calendar date.
            LovePlusFriendQuestState.StartFromScenario(game, 13, dueDate: now.Date);
            LovePlusFriendQuestState.Complete(game, 13, now.Date);
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            Require(!receiver.Poll(now, false, false).Any(IsNotice) &&
                !receiver.Poll(now.AddHours(3), false, false).Any(mail => mail.NativeMailId == 0x448),
                "Future, unknown or inactive quest record released a notice");

            var threshold = now.AddDays(1);
            Require(!receiver.Poll(threshold, false, true).Any(IsNotice) &&
                !receiver.Poll(threshold.AddMinutes(5), false, false).Any(IsNotice),
                "Regular quest notice bypassed the calendar or retried without a band change");
            var mail = receiver.Poll(now.AddDays(2), false, false).Single(IsNotice);
            progression.FriendMode.Communications.Delete(mail.Id);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, game, 1))));
            var restoredReceiver = new LovePlusLoverResultMailDelivery(restored.ScenarioState, restored.Progression, catalog);
            Require(!restoredReceiver.Poll(now.AddDays(3), false, false).Any(IsNotice),
                "Deleting a notice or reloading should not clear its receipt history");

            var (edgeGame, edgeProgression) = CreateRealtimeQuestMailFixture();
            LovePlusFriendQuestState.StartFromScenario(edgeGame, 1, dueDate: threshold.Date.AddDays(23));
            var edgeReceiver = new LovePlusLoverResultMailDelivery(edgeGame, edgeProgression, catalog);
            edgeReceiver.Poll(threshold.AddMinutes(-1), false, false);
            edgeProgression.CommitPlayerActive(LovePlusPlayerActiveState.CreateNew());
            var compose = new LovePlusLoverMailComposeTransaction(LovePlusSaveCodec.Capture(edgeProgression, edgeGame, 1));
            var outgoing = LovePlusLoverMailComposeTransaction.Options(0, compose.Progression, compose.State).First();
            compose.Send(0, outgoing, -1, threshold, false, false);
            var afterSend = new LovePlusLoverResultMailDelivery(compose.State, compose.Progression, catalog);
            Require(afterSend.Poll(threshold, false, false).Any(IsNotice),
                "23 days before the deadline must be inclusive even if sending observed the band first");

            bool IsNotice(LovePlusFriendMail entry) => entry.NativeMailId is 0x42c or 0x432 or 0x434;
        }

        private static void VerifyRealtimeQuestNoticeRearm(LovePlusFriendMailNativeCatalog catalog)
        {
            var (game, progression) = CreateRealtimeQuestMailFixture();
            var now = new DateTime(2026, 11, 30, 18, 0, 0);
            const int mailId = 0x443;
            const uint storyFlag = 0x90000368;
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            game.WriteBitFlag(storyFlag, 1);
            Require(!receiver.Poll(now, false, false).Any(IsNotice), "The story bit alone must not send quest 18 mail");
            LovePlusFriendQuestState.Activate(game, 18);
            Require(!receiver.Poll(now.AddMinutes(5), false, true).Any(IsNotice) &&
                receiver.Poll(now.AddMinutes(10), false, false).Count(IsNotice) == 1 &&
                !receiver.Poll(now.AddMinutes(15), false, false).Any(IsNotice),
                "Quest 18 should retry on a later pulse and deliver once while its bit is set");
            game.WriteBitFlag(storyFlag, 0);
            var history = new LovePlusLoverMailNotificationState(game);
            Require(!receiver.Poll(now.AddMinutes(20), false, true).Any(IsNotice) && receiver.LastPollChangedDelivery &&
                history.TryReadReceived(mailId, 0, out var received) && !received &&
                progression.FriendMode.Communications.Mail.Count(IsNotice) == 1,
                "Quest 18 must clear history even on a busy pulse and keep the stored letter");
            game.WriteBitFlag(storyFlag, 1);
            Require(receiver.Poll(now.AddMinutes(25), false, false).Count(IsNotice) == 1 &&
                progression.FriendMode.Communications.Mail.Count(IsNotice) == 2,
                "Re-armed quest 18 must send a new letter without deleting the previous one");

            bool IsNotice(LovePlusFriendMail mail) => mail.NativeMailId == mailId;
        }

        private static (ScenarioGameState state, LovePlusProgressionState progression) CreateRealtimeQuestMailFixture()
        {
            var game = Seed(123);
            LovePlusLoverDateMailRequests.InitializeNewSave(game);
            LovePlusLoverResultMailDelivery.InitializeNewSave(game);
            game.WriteNativeValue(0x4c510180, 1);
            game.WriteNativeValue(0x4c510181, 0);
            game.WriteNativeValue(0x4c510186, 0);
            game.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyKnownKey, 1);
            game.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, 0);
            return (game, Create(0, 3, 240));
        }

        private static void VerifyRealtimeRelationshipAndPeriodicNotices(LovePlusFriendMailNativeCatalog catalog)
        {
            var (game, progression) = CreateRealtimeQuestMailFixture();
            var now = new DateTime(2026, 11, 30, 18, 0, 0);
            var history = new LovePlusLoverMailNotificationState(game);
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            receiver.Poll(now.AddMinutes(-1), false, false);
            game.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 1);
            game.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1, 5);
            progression.LoverMode.AddFriendshipDelta(255);
            progression.LoverMode.Appearance.clothing_260 = 1;
            history.ObserveReceived(0x1f4, 0, true);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(1);
            appointments.SelectDate(now.Date.AddDays(10).AddHours(12));
            appointments.SelectSpot(201);
            appointments.CommitDraft(false);

            var first = receiver.Poll(now, false, false);
            Require(first.Count(mail => mail.NativeMailId is 0x4bf or 0x4c0) == 1 &&
                first.Any(mail => mail.NativeMailId == 0x1ef) && first.Any(mail => mail.NativeMailId == 0x1f5) &&
                history.TryReadReceived(0x1f4, 0, out var beforeChange) && !beforeChange,
                "Extra date bucket, relationship cycle or change-of-clothes history differs");
            var second = receiver.Poll(now.AddDays(1), false, false);
            Require(second.Any(mail => mail.NativeMailId == 0x1f8) &&
                !second.Any(mail => mail.NativeMailId == 0x1f5), "The periodic follow-up or the clothing history did not persist");
        }

        private static void VerifyRealtimeScriptAndCalendarNotices(LovePlusFriendMailNativeCatalog catalog)
        {
            var (game, progression) = CreateRealtimeQuestMailFixture();
            var now = new DateTime(2026, 11, 30, 15, 0, 0);
            var calendar = new LovePlusLoverCalendar(null, new DateTime(2025, 12, 1), 0);
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            var first = receiver.Poll(now, false, true, calendar);
            Require(first.Any(mail => mail.NativeMailId == 0x59a),
                "The native anniversary preview is exempt from the normal busy-calendar block");
            receiver.Poll(now.AddHours(3), false, false, calendar);
            game.WriteBitFlag(0x04000120, 1);
            Require(!receiver.Poll(now.AddHours(3).AddMinutes(5), false, true, calendar)
                .Any(mail => mail.NativeMailId == 0x5e7) && game.ReadBitFlag(0x04000120) != 0,
                "A blocked story notice must retain its pending bit");
            Require(receiver.Poll(now.AddHours(3).AddMinutes(10), false, false, calendar)
                .Any(mail => mail.NativeMailId == 0x5e7) && game.ReadBitFlag(0x04000120) == 0,
                "The story notice must be retried during the same band and clear its bit on receipt");
        }

        private static void VerifyRealtimeContactMail(LovePlusFriendMailNativeCatalog catalog)
        {
            var progression = Create(0, 3, 0);
            var game = Seed(123);
            LovePlusLoverDateMailRequests.InitializeNewSave(game);
            LovePlusLoverResultMailDelivery.InitializeNewSave(game);
            game.WriteBitFlag(0x8b0031c3, 1); // Rin's native 288b28 gate.
            var now = new DateTime(2026, 11, 30, 18, 5, 0);
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            var first = receiver.Poll(now, false, false);
            Require(first.Any(mail => mail.NativeMailId == 0x707 && mail.GirlSelector == 1) &&
                game.ReadNativeValue(0x4c4d0e06) == (uint)now.DayOfWeek,
                "707 must store the other girl's original contact weekday");
            var contact = first.Single(mail => catalog.Condition(mail.NativeMailId).TriggerCategory == 102);
            Require(contact.GirlSelector == 1 && contact.NativeRealtimeReceipt == true &&
                LovePlusLoverMailReplyTransaction.CanReplyTo(catalog.Condition(contact.NativeMailId), 1, 0, 584),
                "Original contact mail lost its actual sender or available reply");
            Require(!receiver.Poll(now.AddHours(3), false, false).Any(IsContact) &&
                !receiver.Poll(now.AddDays(7), false, false).Any(IsContact) &&
                receiver.Poll(now.AddDays(14), false, false).Any(IsContact),
                "Contact selection should skip this week and the immediately previous week");

            bool IsContact(LovePlusFriendMail mail) => catalog.Condition(mail.NativeMailId).TriggerCategory == 102;
        }

        private static void VerifyRealtimeTravelMail(LovePlusFriendMailNativeCatalog catalog)
        {
            foreach (var kind in new[] { 1, 2, 3 })
            {
                var progression = Create(0, 3, 240);
                var game = Seed(123);
                LovePlusLoverDateMailRequests.InitializeNewSave(game);
                LovePlusLoverResultMailDelivery.InitializeNewSave(game);
                // Explicit saved NameCodeRecord for notices sent by the actual Lover.
                game.WriteNativeValue(0x4c510180, 1);
                game.WriteNativeValue(0x4c510181, 0);
                game.WriteNativeValue(0x4c510186, 0);
                game.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyKnownKey, 1);
                game.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, 0);
                var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
                var now = new DateTime(2026, 11, 30, 18, 5, 0);
                receiver.Poll(now.AddMinutes(-5), false, false); // Observe today's clock before today's booking.
                var appointments = progression.LoverMode.Appointments;
                appointments.BeginDraft(3);
                appointments.SelectDate(now.Date.AddDays(2).AddHours(8));
                appointments.CommitDraft(false);
                game.WriteU8Flag(0x04000885, (uint)kind);
                game.WriteBitFlag(0x0400069b, 1);
                var booking = new[] { 0x406, 0x4a0, 0x635 }[kind - 1];
                var twoDays = new[] { 0x410, 0x4aa, 0x63f }[kind - 1];
                var sevenDays = new[] { 0x40a, 0x4a4, 0x639 }[kind - 1];
                var delivered = receiver.Poll(now, false, false);
                var flags = new LovePlusLoverMailNotificationState(game);
                Require(delivered.Any(mail => mail.NativeMailId == booking) && delivered.Any(mail => mail.NativeMailId == twoDays) &&
                    flags.TryReadReceived(sevenDays, 0, out var skippedEarly) && skippedEarly,
                    "The booking and nearest reminder must follow the original appointment and suppress earlier windows");

                appointments.Clear(3);
                game.WriteU8Flag(0x04000885u + (uint)kind, 1);
                game.WriteU8Flag(0x0400088e, 8);
                var returned = new[] { 0x417, 0x4b1, 0x646 }[kind - 1];
                var evening = now.Date.AddHours(21).AddMinutes(5);
                Require(receiver.Poll(evening, false, false).Any(mail => mail.NativeMailId == returned),
                    "Return day chose the wrong destination's night notice");
                Require(!receiver.Poll(evening.AddMinutes(5), false, false).Any(mail => mail.NativeMailId == returned),
                    "Return notice repeated after it was received");
                receiver.Poll(evening.AddDays(8), false, false);
                Require(game.ReadU8Flag(0x04000885) == 0 && game.ReadBitFlag(0x0400069b) == 0 &&
                    game.ReadU8Flag(0x0400088e) == 0, "Travel follow-up cleanup retained an expired trip");

                if (kind == 1)
                {
                    var missed = evening.AddDays(10);
                    appointments.BeginDraft(3);
                    appointments.SelectDate(missed.AddDays(-1));
                    appointments.CommitDraft(false);
                    game.WriteU8Flag(0x04000885, 1);
                    progression.LoverMode.ApplyClockFeeling(240);
                    var missedNotice = receiver.Poll(missed, false, false).Single(mail => mail.NativeMailId == 0x41f);
                    Require(appointments.Record(3).Status == 4 && progression.LoverMode.Feeling == 48 &&
                        missedNotice.GirlSelector == 0 && flags.TryReadPrivateFlag(62, out var pending) && !pending,
                        "Expired travel should set the missed status and penalty once and consume the native notice");
                }
            }
        }

        public static void RunTravelSuspendedAccumulationFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            VerifyRealtimeSuspendedAccumulationRoundTrip(catalog);
            VerifyIsolatedTravelPublishIgnoresSharedProcessRandom(root);
            VerifyTravelDay2SkipsExpiredEarlyEvent(root);
            Debug.Log("LoverResultMailSmokeTest.RunTravelSuspendedAccumulationFromCommandLine passed.");
        }

        private static void VerifyTravelDay2SkipsExpiredEarlyEvent(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var profile = LovePlusPlayerProfile.CreateDefault();
            var departure = new DateTime(2026, 5, 2, 8, 1, 0);
            var day2Morning = new DateTime(2026, 5, 3, 8, 20, 0);
            var day2Early = new DateTime(2026, 5, 3, 6, 15, 0);

            for (var girl = 0; girl < 3; girl++)
            {
                for (var kind = 1; kind <= 3; kind++)
                {
                    var progression = Create(girl, 0, 200);
                    progression.LoverMode.AddFriendshipDelta(120);
                    var state = Seed(42u);
                    state.WriteU8Flag(0x0400083b, (uint)kind);
                    state.WriteU8Flag(0x0400083c, 2);
                    var query = LovePlusLoverTravelEventResolver.QueryName(girl, kind, 2);

                    var morningContext = new LovePlusLoverTravelConditionContext(
                        state, progression, profile, day2Morning, departure, true);
                    var morningQueue = new LovePlusLoverTravelQueue();
                    morningQueue.AppendQualifiedDay(2, false, 8u * 3600u + 20u * 60u,
                        database.EvaluateTravelCaptured(query, morningContext.Evaluate));
                    Require(morningQueue.FirstToken != 0 && morningQueue.Entries.Count >= 5,
                        "Day 2 travel queue at 08:20 collapsed after 06:00-06:29 expired: girl=" + girl + " kind=" + kind + " count=" + morningQueue.Entries.Count);
                    Require(morningQueue.Entries[0].Day == 2 && morningQueue.Entries[0].BeginSeconds >= 6u * 3600u + 30u * 60u,
                        "Day 2 travel queue at 08:20 kept an expired early event: girl=" + girl + " kind=" + kind);
                    Require(!LovePlusLoverTravelReturn.CanReturn(state.ReadU8Flag(0x0400083c), morningQueue.FirstToken),
                        "Day 2 travel at 08:20 triggered early return: girl=" + girl + " kind=" + kind);

                    var earlyContext = new LovePlusLoverTravelConditionContext(
                        state, progression, profile, day2Early, departure, true);
                    var earlyQueue = new LovePlusLoverTravelQueue();
                    earlyQueue.AppendQualifiedDay(2, false, 6u * 3600u + 15u * 60u,
                        database.EvaluateTravelCaptured(query, earlyContext.Evaluate));
                    Require(earlyQueue.Entries.Count >= 5 &&
                        earlyQueue.Entries[0].BeginSeconds == 6u * 3600u &&
                        earlyQueue.Entries[0].EndSeconds > 0 &&
                        earlyQueue.Entries[0].EndSeconds < 6u * 3600u + 30u * 60u &&
                        earlyQueue.Entries[1].BeginSeconds >= 6u * 3600u + 30u * 60u,
                        "Day 2 travel queue at 06:15 failed to retain lower-priority follow-up events: girl=" + girl + " kind=" + kind + " count=" + earlyQueue.Entries.Count);
                }
            }
        }

        private static void VerifyIsolatedTravelPublishIgnoresSharedProcessRandom(string root)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "loveplus-travel-rng-" + Guid.NewGuid().ToString("N"));
            var previousRandom = LovePlusNativePresentationRandom.BoundProcessRandom;
            try
            {
                var store = new LovePlusJsonSaveStore(tempDir);
                var sharedRandom = new ScenarioRandomStream(12345u);
                LovePlusNativePresentationRandom.BindProcessRandom(sharedRandom);
                var session = new LovePlusPersistentSession(store, processRandom: sharedRandom);
                var clock = new DateTime(2026, 5, 16, 8, 5, 0);
                session.Progression.Relationship(0).SetCharacterType(0);
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
                session.Progression.LoverMode.ApplyClockFeeling(200);
                var appt = session.Progression.LoverMode.Appointments;
                appt.BeginDraft(3);
                appt.SelectDate(new DateTime(2026, 5, 16, 8, 0, 0));
                appt.CommitDraft(false);
                session.ScenarioState.WriteU8Flag(0x04000885, 1);
                var doc = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, 1, storyMode: session.StoryMode);
                doc.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
                doc.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
                doc.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>();
                doc.story_mode.lover_diary_separated = true;
                store.Save(session.SlotName, doc);
                Require(session.TryLoad(), "Isolated travel publish fixture failed to load");

                var database = LovePlusFriendConditionDatabase.Parse(
                    File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                var baseline = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, session.Revision, storyMode: session.StoryMode);
                using var travel = new LovePlusLoverTravelSession(session.ScenarioState, session.Progression, session.StoryMode, clock, database);
                // Presentation blink/gaze/motion draws from the shared process RNG during travel.
                LovePlusNativePresentationRandom.Next(2000);
                LovePlusNativePresentationRandom.NextFloat();
                session.BeginEvent("lover-travel");
                session.PublishLoverTravelBoundary(travel, baseline);
                Require(session.ScenarioState.ReadU8Flag(0x0400083b) == 1,
                    "Travel boundary did not publish after shared process RNG advanced");

                // Real persisted ScenarioState mutations must still be rejected.
                var secondBaseline = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, session.Revision, storyMode: session.StoryMode);
                session.ScenarioState.WriteBitFlag(0x0400069bu, 1);
                session.BeginEvent("lover-travel");
                var rejected = false;
                try { session.PublishLoverTravelBoundary(travel, secondBaseline); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Persisted ScenarioState mutation during isolated travel was not rejected");
            }
            finally
            {
                LovePlusNativePresentationRandom.BindProcessRandom(previousRandom);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static void VerifyRealtimeSuspendedAccumulationRoundTrip(LovePlusFriendMailNativeCatalog catalog)
        {
            const long CountdownUnit = 1000000000L;
            // Reproduce jumping across days onto an active travel day (5/16) and
            // ticking minutes while 731308 blocks 283e14, then saving/restoring.
            var (game, progression) = CreateRealtimeQuestMailFixture();
            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            var previous = new DateTime(2026, 4, 27, 15, 5, 43, 125);
            receiver.Poll(previous, false, false);
            receiver.Poll(previous.AddMilliseconds(715), false, false);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(3);
            appointments.SelectDate(new DateTime(2026, 5, 16, 8, 0, 0));
            appointments.CommitDraft(false);
            game.WriteU8Flag(0x04000885, 1);
            var pending = progression.FriendMode.Communications.PendingMail;

            var travelMorning = new DateTime(2026, 5, 16, 8, 5, 0);
            Require(receiver.Poll(travelMorning, false, false).Count == 0 &&
                pending.ElapsedUnits >= CountdownUnit,
                "Active travel day should accumulate elapsed mail units without delivering");

            var savedJson = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, game, 1));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(savedJson));
            Require(restored.Progression.FriendMode.Communications.PendingMail.ElapsedUnits == pending.ElapsedUnits,
                "Travel-day accumulated pending-mail units did not survive save/restore");

            var restoredReceiver = new LovePlusLoverResultMailDelivery(restored.ScenarioState, restored.Progression, catalog);
            var beforeTick = restored.Progression.FriendMode.Communications.PendingMail.ElapsedUnits;
            Require(restoredReceiver.Poll(travelMorning.AddMinutes(1), false, false).Count == 0 &&
                restored.Progression.FriendMode.Communications.PendingMail.ElapsedUnits == beforeTick + 60000000000L,
                "Travel-day minute tick did not preserve accumulated elapsed units");
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 2))));

            // Travel-return suspension (0400088e == 8, bands 1..5) must survive
            // save/restore and still consume queued replies once band 6 resumes.
            var (returnGame, returnProg) = CreateRealtimeQuestMailFixture();
            var returnReceiver = new LovePlusLoverResultMailDelivery(returnGame, returnProg, catalog);
            var returnMorning = new DateTime(2026, 5, 17, 10, 0, 0);
            returnReceiver.Poll(returnMorning, false, false);
            returnGame.WriteU8Flag(0x0400088e, 8);
            var box = returnProg.FriendMode.Communications;
            var outgoing = box.SendNative(0, 1, returnProg.Calendar.Day, returnProg.Calendar.DayPart);
            box.PendingMail.EnqueueRealTime(292, 0, 0, returnGame, outgoing.NativeSequence);
            Require(returnReceiver.Poll(returnMorning.AddMinutes(5), false, false).Count == 0 &&
                box.PendingMail.Count == 1 &&
                box.PendingMail.ElapsedUnits >= 300000000000L,
                "Suspended return daytime delivered early or dropped elapsed units");
            var restoredReturn = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(returnProg, returnGame, 1))));
            var resumedReceiver = new LovePlusLoverResultMailDelivery(restoredReturn.ScenarioState, restoredReturn.Progression, catalog);
            var evening = new DateTime(2026, 5, 17, 21, 5, 0);
            Require(resumedReceiver.Poll(evening, false, false).Any(mail => mail.NativeMailId == 292) &&
                restoredReturn.Progression.FriendMode.Communications.PendingMail.Count == 0 &&
                restoredReturn.Progression.FriendMode.Communications.PendingMail.ElapsedUnits < CountdownUnit,
                "Queued reply did not deliver cleanly after travel-return suspension ended");

            // Repeated huge forward jumps on a travel day must saturate cleanly without long overflow.
            var (extremeGame, extremeProg) = CreateRealtimeQuestMailFixture();
            var extremeReceiver = new LovePlusLoverResultMailDelivery(extremeGame, extremeProg, catalog);
            var farTravelDay = new DateTime(2189, 12, 31, 8, 0, 0);
            extremeProg.LoverMode.Appointments.BeginDraft(3);
            extremeProg.LoverMode.Appointments.SelectDate(farTravelDay);
            extremeProg.LoverMode.Appointments.CommitDraft(false);
            extremeReceiver.Poll(new DateTime(2000, 1, 2, 8, 0, 0), false, false);
            extremeReceiver.Poll(farTravelDay.AddMinutes(5), false, false);
            extremeReceiver.Poll(new DateTime(2000, 1, 2, 8, 0, 0), false, false);
            extremeReceiver.Poll(farTravelDay.AddMinutes(10), false, false);
            Require(extremeProg.FriendMode.Communications.PendingMail.ElapsedUnits >= CountdownUnit,
                "Repeated large elapsed jumps overflowed pending-mail accumulator");
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(extremeProg, extremeGame, 1))));

            foreach (var badElapsed in new[] { -1L, long.MaxValue })
            {
                var badDoc = LovePlusSaveCodec.Capture(extremeProg, extremeGame, 1);
                badDoc.progression.friend_mode.pending_mail_elapsed_units = badElapsed;
                var rejected = false;
                try { LovePlusSaveCodec.Restore(badDoc); }
                catch (FormatException) { rejected = true; }
                Require(rejected, "Invalid pending_mail_elapsed_units was accepted: " + badElapsed);
            }
        }

        private static void VerifyNaturalMailForLowFeeling(LovePlusFriendMailNativeCatalog catalog)
        {
            var progression = Create(0, 3, 0);
            progression.LoverMode.AddFriendshipDelta(44);
            var game = Seed(10513446);
            LovePlusLoverDateMailRequests.InitializeNewSave(game);
            LovePlusLoverResultMailDelivery.InitializeNewSave(game);
            var initial = game.CaptureSnapshot();
            initial.native_values = initial.native_values.Where(value => value.id < 0x4c4d0e00 || value.id >= 0x4c4d0e1b).ToArray();
            game.RestoreSnapshot(initial);

            var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
            var now = new DateTime(2026, 11, 30, 15, 40, 0);
            Require(receiver.Poll(now, false, true).Count == 0, "Busy calendar accepted an ordinary notice");
            var notice = receiver.Poll(now.AddMinutes(5), false, false).Single();
            Require(notice.NativeMailId == 0x563 && !notice.IsRead && notice.NativeRealtimeReceipt == true &&
                progression.LoverMode.Feeling == 0 &&
                LovePlusLoverDateMailRequests.FromGameState(game).Count == 0 &&
                !LovePlusSkipMailEventSources.HasPersistedOwner(game),
                "Original low-Feeling notice must arrive without a reply, request or Skip event owner");

            var box = progression.FriendMode.Communications;
            box.Delete(notice.Id);
            var outgoing = box.SendNative(0, 1, progression.Calendar.Day, progression.Calendar.DayPart);
            box.PendingMail.EnqueueRealTime(292, 0, 0, game, outgoing.NativeSequence);
            var reply = receiver.Poll(now.AddHours(7), false, false).Single();
            Require(reply.NativeMailId == 292 && reply.ParentSequence == outgoing.NativeSequence &&
                box.PendingMail.Count == 0 && new LovePlusLoverMailNotificationState(game).TryReadReceived(0x563, 0, out var seen) && seen,
                "A due reply must keep its parent and the deleted notice must stay in receipt history");
        }

        private static void VerifyMissedDateRequests(LovePlusFriendMailNativeCatalog catalog)
        {
            foreach (var withCallingAppointment in new[] { false, true })
            {
                var progression = Create(0, 3, 240);
                var game = Seed(999);
                LovePlusLoverDateMailRequests.InitializeNewSave(game);
                LovePlusLoverResultMailDelivery.InitializeNewSave(game);
                var now = new DateTime(2012, 4, 8, 12, 30, 0);
                var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
                receiver.Poll(now, true, false);
                var appointments = progression.LoverMode.Appointments;
                appointments.BeginDraft(0);
                appointments.SelectDate(now.AddMinutes(-30));
                appointments.SelectSpot(201);
                appointments.CommitDraft(false);
                if (withCallingAppointment)
                {
                    appointments.BeginDraft(2);
                    appointments.SelectDate(now.Date.AddHours(16));
                    appointments.SelectSpot(202);
                    appointments.CommitDraft(false);
                }
                var flags = new LovePlusLoverMailNotificationState(game);
                flags.ObservePrivateFlag(58, true);
                flags.ObservePrivateFlag(59, true);
                Require(LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(progression, game,
                    LovePlusLoverDayState.CreateFresh(now), now, (_, __) => 30), "Missed appointment mail was not requested.");
                var delivered = receiver.Poll(now, true, false).Single();
                var kind = withCallingAppointment ? 16 : 15;
                Require(catalog.Condition(delivered.NativeMailId).TriggerCategory == kind &&
                    flags.TryReadReceived(delivered.NativeMailId, out var received) && received &&
                    flags.TryReadPrivateFlag(kind + 43, out var pending) && !pending &&
                    flags.TryReadPrivateFlag(withCallingAppointment ? 58 : 59, out var sibling) && sibling,
                    "Missed appointment receipt or original request flags differ.");
                Require(receiver.Poll(now, true, false).Count == 0 &&
                    LovePlusLoverDateMailRequests.FromGameState(game).Count == 0,
                    "Consumed missed appointment request was delivered twice.");
            }
        }

        private static void VerifyClock(LovePlusFriendMailNativeCatalog catalog)
        {
            var progression=Create(0,3,240);
            var game=Seed(999);
            var legacy = new LovePlusLoverResultMailDelivery(game,progression,catalog);
            Require(!legacy.IsAvailable, "Legacy delivery clock was invented");
            LovePlusLoverDateMailRequests.InitializeNewSave(game);
            LovePlusLoverResultMailDelivery.InitializeNewSave(game);
            var now=new DateTime(2012,4,8,12,0,0);
            var receiver=new LovePlusLoverResultMailDelivery(game,progression,catalog);
            receiver.Poll(now,true,false); //Original fresh empty owner observes the day before producing requests.
            var bank=LovePlusLoverDateMailRequests.FromGameState(game);bank.Submit(5,0);bank.StoreInGameState(game);
            var delivered=receiver.Poll(now,true,false);
            Require(delivered.Count==1 && LovePlusLoverDateMailRequests.FromGameState(game).Count==0,
                "Changed request count did not dispatch immediately");
            var before=JsonConvert.SerializeObject(game.CaptureSnapshot());
            Require(receiver.Poll(now,true,false).Count==0 && JsonConvert.SerializeObject(game.CaptureSnapshot())==before,
                "Same clock duplicated mail or changed RNG");
            bank=LovePlusLoverDateMailRequests.FromGameState(game);bank.Submit(9,0);bank.StoreInGameState(game);
            receiver.Poll(now.AddDays(1),false,false);
            Require(LovePlusLoverDateMailRequests.FromGameState(game).Count==0 &&
                LovePlusLoverDateMailRequests.FromGameState(game).Category==0,"Day transition retained old result request");
            var retryProgression=Create(0,3,240);var retryState=Seed(88675123);
            LovePlusLoverDateMailRequests.InitializeNewSave(retryState);
            LovePlusLoverResultMailDelivery.InitializeNewSave(retryState);
            var retry=new LovePlusLoverResultMailDelivery(retryState,retryProgression,catalog);
            retry.Poll(now,true,false);
            var retryBank=LovePlusLoverDateMailRequests.FromGameState(retryState);
            retryBank.Submit(5,0);retryBank.StoreInGameState(retryState);
            Require(retry.Poll(now,true,false).Count==0 && retry.LastPollChangedDelivery &&
                LovePlusLoverDateMailRequests.FromGameState(retryState).Count==1,"No-candidate attempt consumed its request");
            var retryRng=retryState.CaptureRandomState();
            retry.Poll(now.AddSeconds(299),true,false);
            Require(!retry.LastPollChangedDelivery && retryState.CaptureRandomState().SequenceEqual(retryRng),
                "Idle polling repeated the probability before five minutes");
            retry.Poll(now.AddMinutes(5),true,false);
            Require(retry.LastPollChangedDelivery && !retryState.CaptureRandomState().SequenceEqual(retryRng),
                "Five-minute retry did not execute original qualification");
            //A calendar-rejected selected candidate is still consumed by281cac.
            var blocked=Create(0,3,240);var blockedState=Seed(999);
            var result=new LovePlusLoverResultMailDelivery(blockedState,blocked,catalog).AttemptRequest(
                new LovePlusLoverDateMailRequests.Request{girl=0,kind=5},now,true,true);
            Require(result.SelectedId==362 && result.Received==null && blocked.LoverMode.Feeling==240,
                "Calendar rejection changed live relationship or forgot selected ID");
        }

        public static void VerifyMailAuditP1Fixes(LovePlusFriendMailNativeCatalog catalog)
        {
            // 1. [Mail-P1-1] 23:59 -> 00:00 midnight rollover before missed-appointment settlement:
            // Polling 00:00 first retires yesterday's request day without wiping the newly settled
            // missed-appointment request, and the follow-up Poll(00:00) processes it cleanly.
            {
                var progression = Create(0, 3, 240);
                var game = Seed(999);
                LovePlusLoverDateMailRequests.InitializeNewSave(game);
                LovePlusLoverResultMailDelivery.InitializeNewSave(game);
                var receiver = new LovePlusLoverResultMailDelivery(game, progression, catalog);
                var lateNight = new DateTime(2026, 4, 11, 23, 59, 0);
                receiver.Poll(lateNight, false, false);

                var appointments = progression.LoverMode.Appointments;
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2026, 4, 11, 23, 30, 0));
                appointments.SelectSpot(201);
                appointments.CommitDraft(false);

                var midnight = new DateTime(2026, 4, 12, 0, 0, 0);
                // Step 1: RefreshLoverHomeClockDeliveries(deliverMail: true) rolls over mail clock to 00:00 first.
                receiver.Poll(midnight, true, false);
                // Step 2: SettleLoverHomeExpiredAppointment submits kind = 15 into today's clean bank.
                Require(LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(
                    progression, game, LovePlusLoverDayState.CreateFresh(midnight), midnight, (_, __) => 30),
                    "Midnight missed appointment was not settled.");
                Require(LovePlusLoverDateMailRequests.FromGameState(game).Count == 1,
                    "Midnight missed-appointment request was lost.");
                // Step 3: Follow-up DeliverLoverResultMail(midnight) sees countChanged and delivers immediately.
                var midnightDelivered = receiver.Poll(midnight, true, false);
                Require(midnightDelivered.Count == 1 &&
                    catalog.Condition(midnightDelivered[0].NativeMailId).TriggerCategory == 15 &&
                    LovePlusLoverDateMailRequests.FromGameState(game).Count == 0,
                    "Midnight missed-appointment mail was wiped out or not delivered on follow-up poll.");
                var snapshotAfter = JsonConvert.SerializeObject(game.CaptureSnapshot());
                Require(receiver.Poll(midnight, true, false).Count == 0 &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == snapshotAfter,
                    "Idempotent follow-up Poll(midnight) mutated state or drew extra RNG.");
            }

            // 2. [Mail-P1-2] White Day Eve 0x5c5 delivers on March 13 (Tomorrow(13)), not March 14;
            //    [Mail-P2-1] UnlockedSlot returns true when realtimeSchedule == null (FUN_00287e6c);
            //    [Mail-P2-2] kind == 15 submitted via private flag 0x3a clears DateReplyState (FUN_0027fe90).
            {
                var (game14, prog14) = CreateRealtimeQuestMailFixture();
                game14.WriteBitFlag(0x01000012u, 1);
                var cal14 = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 10), 0);
                var rx14 = new LovePlusLoverResultMailDelivery(game14, prog14, catalog);
                var march14 = new DateTime(2026, 3, 14, 21, 0, 0);
                var onMarch14 = rx14.Poll(march14, false, false, cal14, schedule: null);
                Require(!onMarch14.Any(m => m.NativeMailId == 0x5c5),
                    "0x5c5 ('明天你记得吗？') must NOT deliver on White Day March 14 itself.");

                var (game13, prog13) = CreateRealtimeQuestMailFixture();
                game13.WriteBitFlag(0x01000012u, 1);
                var cal13 = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 10), 0);
                var rx13 = new LovePlusLoverResultMailDelivery(game13, prog13, catalog);
                var march13 = new DateTime(2026, 3, 13, 21, 0, 0);
                var onMarch13 = rx13.Poll(march13, false, false, cal13, schedule: null);
                Require(onMarch13.Any(m => m.NativeMailId == 0x5c5),
                    "0x5c5 ('明天你记得吗？') did not deliver on March 13 night (White Day Eve).");

                // [Mail-P2-1]: 0x5b6 on Christmas Eve morning (query 40 = Dec 24, band 2 = 09:00) checks Today(40) && UnlockedSlot(3).
                // With schedule: null, FUN_00287e6c returns 0 (unlocked), so 0x5b6 must deliver!
                var (gameDec24, progDec24) = CreateRealtimeQuestMailFixture();
                var calDec24 = new LovePlusLoverCalendar(null, new DateTime(2025, 4, 10), 0);
                var rxDec24 = new LovePlusLoverResultMailDelivery(gameDec24, progDec24, catalog);
                var dec24 = new DateTime(2026, 12, 24, 9, 0, 0);
                var onDec24 = rxDec24.Poll(dec24, false, false, calDec24, schedule: null);
                Require(onDec24.Any(m => m.NativeMailId == 0x5b6),
                    "FUN_00287e6c: UnlockedSlot must treat null realtimeSchedule as unlocked (0x5b6 on Dec 24).");

                // [Mail-P2-2]: Private flag 0x3a submitting kind == 15 in RTM must call ClearDateReplyState.
                var (gameP22, progP22) = CreateRealtimeQuestMailFixture();
                var rxP22 = new LovePlusLoverResultMailDelivery(gameP22, progP22, catalog);
                var morning = new DateTime(2026, 5, 10, 9, 0, 0);
                rxP22.Poll(morning, true, false);
                // Seed an incoming date invitation mail (0x478 = 1144, within FUN_00278610's 0x478..0x49f range) with DateReplyEnabled = true.
                var invMail = progP22.FriendMode.Communications.ReceiveNative(0, 0x478, 1, 0);
                var dateEffects = new LovePlusLoverMailDateEffects(gameP22);
                dateEffects.ObserveDateReplyEnabled(invMail, true);
                Require(dateEffects.TryReadDateReplyEnabled(invMail, out var beforeClear) && beforeClear,
                    "Fixture failed to seed DateReplyEnabled before kind == 15 submission.");
                new LovePlusLoverMailNotificationState(gameP22).ObservePrivateFlag(0x3a, true);
                rxP22.Poll(morning.AddHours(4), true, false); // Band change triggers ProduceRealtimeBandNotices -> submitRequest(15, Girl).
                Require(dateEffects.TryReadDateReplyEnabled(invMail, out var afterClear) && !afterClear,
                    "FUN_0027fe90: RTM kind == 15 submission did not ClearDateReplyState on existing date mail.");
            }

            // 3. [Mail-P1-3] Photo Mail attachment state round-trip (pending -> captured photoId -> cleared on album delete).
            {
                var progRoundTrip = Create(0, 3, 240);
                var stateRoundTrip = Seed(42);
                var box = progRoundTrip.FriendMode.Communications;
                var m1 = box.ReceiveNative(0, 0x58B, 1, 0);
                m1.StageNativeAttachmentCapture();
                Require(m1.NativeHasAttachment && m1.NativeAttachmentPendingCapture && !m1.NativeAttachmentCaptured,
                    "StageNativeAttachmentCapture state mismatch.");
                var photoGuid1 = Guid.NewGuid().ToString("N");
                m1.ObserveCapturedAttachment(photoGuid1);
                Require(m1.NativeHasAttachment && !m1.NativeAttachmentPendingCapture &&
                    m1.NativeAttachmentCaptured && m1.NativeAttachmentPhotoId == photoGuid1,
                    "ObserveCapturedAttachment state mismatch.");

                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progRoundTrip, stateRoundTrip, 1))));
                var r1 = restored.Progression.FriendMode.Communications.Mail.Single();
                Require(r1.NativeAttachmentCaptured && r1.NativeAttachmentPhotoId == photoGuid1 && !r1.NativeAttachmentPendingCapture,
                    "Photo Mail captured attachment fields did not survive JSON save round-trip.");

                r1.ClearMissingCapturedAttachment();
                Require(!r1.NativeHasAttachment && r1.NativeAttachmentCaptured && r1.NativeAttachmentPhotoId == null,
                    "ClearMissingCapturedAttachment must clear NativeHasAttachment while retaining NativeAttachmentCaptured.");
            }

            // 4. [Mail-P1-4] 3DS Section 15 ImportRetrospectMail isolation + staged Photo Mail (0x2f2f) + 0x3f04..0x3f05.
            {
                var sec15 = new byte[0x3f07];
                void W16(int o, ushort v) { sec15[o] = (byte)v; sec15[o + 1] = (byte)(v >> 8); }
                void W32(int o, uint v)
                {
                    sec15[o] = (byte)v; sec15[o + 1] = (byte)(v >> 8);
                    sec15[o + 2] = (byte)(v >> 16); sec15[o + 3] = (byte)(v >> 24);
                }
                // Clocks at +0x00, +0x06, +0x2f30
                W16(0, 2026); sec15[2] = 8; sec15[3] = 23; sec15[4] = 10; sec15[5] = 0;
                W16(6, 2026); sec15[8] = 8; sec15[9] = 23; sec15[10] = 10; sec15[11] = 0;
                W16(0x2f30, 2026); sec15[0x2f32] = 5; sec15[0x2f33] = 10;

                // Normal Lover Mode contacts: all 3 girls unlocked (0x3f) + all 446/448 received.
                W32(0x2e34, 0x3fu);
                for (var g = 0; g < 3; g++) W32(0x2d0c + (g * 6 + 5) * 4, 0x14u);

                // Staged Photo Mail in physical slot 7 (0x2f2f = 7): 0x597 with extra try-on bit 33.
                sec15[0x2f2f] = 7;
                var stagedOff = 0x0c + 7 * 0x47;
                W16(stagedOff + 8, 0x597);
                sec15[stagedOff + 0x14] = 0;
                sec15[stagedOff + 0x15] = 0x20; // staged (bit 3 == 0, bit 5 == 1)
                sec15[stagedOff + 0x17] = 33;

                // Town questionnaire group/choice at 0x3f04..0x3f05 (+0x426f/+0x4270).
                sec15[0x3f04] = 4;
                sec15[0x3f05] = 6;

                // Retrospect Mode own contacts: ONLY girl 1 qualified+menu (bits 1 & 4 -> 0x12) + bit 15 (0x8000 sent in slot),
                // and ONLY girl 1 received 446 (bit 2 -> 0x04) in 0x3e36 + (1 * 6 + 5) * 4!
                W32(0x3e7e, 0x8012u);
                W32(0x3e36 + (1 * 6 + 5) * 4, 0x04u);

                var importerType = typeof(LovePlusJsonSaveStore).Assembly.GetType(
                    "LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", throwOnError: true);
                var importMail = importerType.GetMethod(
                    "ImportMail", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var importRetroMail = importerType.GetMethod(
                    "ImportRetrospectMail", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Require(importMail != null && importRetroMail != null, "Could not reflect ImportMail/ImportRetrospectMail.");

                var normalSnap = new LovePlusFriendModeSnapshot();
                var normalState = new ScenarioGameState();
                var warnings = new System.Collections.Generic.List<string>();

                // ReadOnlySpan<byte> cannot be boxed directly via MethodInfo.Invoke; call through a typed delegate.
                InvokeImportMail(importMail, sec15, normalSnap, normalState, new DateTime(2026, 8, 23, 10, 0, 0), 0, warnings);

                Require(normalSnap.contact_mail_flags == 0x3fu && normalSnap.contact_mail_receipt_history == 0x3fu,
                    "Normal Lover contact flags/history mismatch.");
                Require(LovePlusPhotoMailRules.TryReadStaged(normalState, out var stagedId, out var stagedExtra) &&
                    stagedId == 0x597 && stagedExtra == 33,
                    "ImportMail did not restore staged Photo Mail from bytes[0x2f2f].");
                Require(normalState.ReadNativeValue(0x4c4d0e1bu) == 4u && normalState.ReadNativeValue(0x4c4d0e1cu) == 6u,
                    "ImportMail did not restore town questionnaire group/choice (0x4c4d0e1b/0x4c4d0e1c) from bytes[0x3f04..0x3f05].");
                Require(normalState.ReadNativeValue(0xa5f40003u) == 1u,
                    "ImportMail did not record RetrospectSentInOwnerSlotKey (0xa5f40003) from bytes[0x3e7e] bit 15.");

                var retroSnap = new LovePlusFriendModeSnapshot();
                var retroState = new ScenarioGameState();
                InvokeImportRetrospectMail(importRetroMail, sec15, retroSnap, normalSnap, 0, warnings, retroState);
                Require(retroSnap.contact_mail_flags == 0x12u && retroSnap.contact_mail_receipt_history == (1u << 1),
                    $"ImportRetrospectMail leaked Lover contacts instead of reading 0x3e36/0x3e7e: flags=0x{retroSnap.contact_mail_flags:X}, receipts=0x{retroSnap.contact_mail_receipt_history:X}");
                Require(retroState.ReadNativeValue(0xa5f40003u) == 1u,
                    "ImportRetrospectMail did not write RetrospectSentInOwnerSlotKey (0xa5f40003) to retroState.");
            }
        }

        private delegate void ImportMailDelegate(
            ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target, ScenarioGameState state,
            DateTime? observedFallback, int fallbackGirl, System.Collections.Generic.List<string> warnings);

        private delegate void ImportRetrospectMailDelegate(
            ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target, LovePlusFriendModeSnapshot sharedNormalMail,
            int fallbackGirl, System.Collections.Generic.List<string> warnings, ScenarioGameState retroState);

        private static void InvokeImportMail(
            System.Reflection.MethodInfo method, byte[] bytes, LovePlusFriendModeSnapshot target,
            ScenarioGameState state, DateTime? observed, int girl, System.Collections.Generic.List<string> warnings)
        {
            var fn = (ImportMailDelegate)Delegate.CreateDelegate(typeof(ImportMailDelegate), method);
            fn(bytes, target, state, observed, girl, warnings);
        }

        private static void InvokeImportRetrospectMail(
            System.Reflection.MethodInfo method, byte[] bytes, LovePlusFriendModeSnapshot target,
            LovePlusFriendModeSnapshot sharedNormalMail, int girl, System.Collections.Generic.List<string> warnings,
            ScenarioGameState retroState)
        {
            var fn = (ImportRetrospectMailDelegate)Delegate.CreateDelegate(typeof(ImportRetrospectMailDelegate), method);
            fn(bytes, target, sharedNormalMail, girl, warnings, retroState);
        }

        private static LovePlusProgressionState Create(int girl,int character,int feeling)
        {
            var p=new LovePlusProgressionState();p.Relationship((uint)girl).SetCharacterType(character);
            p.LoverMode.CompleteConfession(girl,p.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012,4,8,LovePlusOriginalCalendarDateSeed.Id));
            p.LoverMode.ApplyClockFeeling(feeling);return p;
        }
        private static ScenarioGameState Seed(uint seed)
        {
            var state=new ScenarioGameState();var snapshot=state.CaptureSnapshot();
            snapshot.random_state_words=new uint[]{123456789,362436069,521288629,seed};
            state.RestoreSnapshot(snapshot);return state;
        }
        private static void Require(bool value,string message)
        { if(!value)throw new InvalidOperationException(message); }
    }
}
