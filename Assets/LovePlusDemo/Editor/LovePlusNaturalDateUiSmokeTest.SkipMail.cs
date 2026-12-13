using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static bool skipMailRoute, skipMailSeeded, skipMailReplyVerified, skipMailNoticeObserved,
            skipMailNoticeReturned, skipMailDiskVerified, skipMailColdVerified;
        private static int skipMailStep, skipMailNoticeAdvances, skipMailNoticeChoices, skipMailScrollAdjustments;
        private static string skipMailIncomingId, skipMailRtmRecords, skipMailDraftAfterReply;
        private static uint skipMailIncomingSequence, skipMailOutgoingSequence;
        private static int skipMailSlot, skipMailActive, skipMailQueueCount;
        private static double skipMailNextInput;
        private static ScenarioRuntime skipMailNoticeRuntime;
        private static readonly List<object> skipMailUiEvents = new List<object>();
        private static readonly HashSet<long> skipMailNoticeTickets = new HashSet<long>();
        private static object SkipMailReport => new
        {
            enabled = skipMailRoute, explicitlySeededRtmIncoming = skipMailSeeded,
            nativeIncomingId = 556, nativeReplyId = 189, emoji = 10,
            skipMailStep, skipMailIncomingId, skipMailIncomingSequence, skipMailOutgoingSequence,
            skipMailReplyVerified, skipMailDiskVerified, skipMailNoticeObserved, skipMailNoticeReturned,
            skipMailNoticeAdvances, skipMailNoticeChoices, skipMailScrollAdjustments, skipMailColdVerified,
            rtmPhysicalRecords = skipMailRtmRecords, draftAfterReply = skipMailDraftAfterReply,
            uiEvents = skipMailUiEvents,
            scope = "Explicit previously received RTM556 mail and reply-enabled input, saved before official Skip entry. " +
                "Shared visible letter/reply/emoji/confirmation controls invoke Bootstrap SendLoverNativeReply; no transaction or result injection. " +
                "Actual p079 object0 dialogue returns without advancing the slot; ordinary full Skip DatePlay cancellation/re-entry/return/RTM/cold reload follows. " +
                "This does not establish natural RTM invitation receipt."
        };

        private static void ReadSkipMailInput()
        {
            skipMailRoute = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_SKIP_MAIL") == "1";
            if (skipMailRoute) skipDateRoute = true;
            skipMailSeeded = skipMailReplyVerified = skipMailNoticeObserved = skipMailNoticeReturned =
                skipMailDiskVerified = skipMailColdVerified = false;
            skipMailStep = skipMailNoticeAdvances = skipMailNoticeChoices = skipMailScrollAdjustments = 0;
            skipMailIncomingId = skipMailRtmRecords = skipMailDraftAfterReply = null;
            skipMailIncomingSequence = skipMailOutgoingSequence = 0;
            skipMailNextInput = 0; skipMailUiEvents.Clear(); skipMailNoticeTickets.Clear();
            skipMailNoticeRuntime = null;
        }

        private static void ValidateSkipMailInput()
        {
            if (!skipMailRoute) return;
            Require(fixtureAppointment == new DateTime(2012, 4, 8, 9, 0, 0) && fixtureSpot == 11 &&
                fixtureDateType == 0 && continuationSave == null && !deferredDateRoute && !IsExtraPhone && !telephoneOnly,
                "Skip mail GUI proof requires DATE=2012-04-08T09:00, SPOT=11 and the ordinary fresh Sunday Skip route.");
            //This proof answers the already received morning invitation at09:00;
            //it does not use the phone fixture's ten-minute early-entry clock.
            fixtureExecution = fixtureAppointment;
        }

        private static bool DriveSkipMailBoundary(LovePlusPersistentSession persistent, GameObject home)
        {
            if (!skipMailRoute || (phase != 24 && phase != 25)) return false;
            if (phase == 24)
            {
                if (home?.activeInHierarchy != true) return true;
                Require(!skipMailSeeded && Get<LovePlusSkipSession>("skipSession") == null,
                    "Meeting-mail input must be installed once on the RTM owner before Skip entry.");
                skipMailRtmRecords = PhysicalRecords(persistent);
                var box = persistent.Progression.FriendMode.Communications;
                var incoming = box.TryReceiveNative(fixtureGirl, 556, persistent.Progression.Calendar.Day,
                    persistent.Progression.Calendar.DayPart);
                Require(incoming != null, "RTM invitation fixture could not allocate its actual incoming record.");
                //These are explicit saved receipt observations, not a call to the
                //RTM meeting-mail producer and not evidence of natural receipt.
                typeof(LovePlusFriendMail).GetProperty("NativeRealtimeReceipt").SetValue(incoming, (bool?)true);
                typeof(LovePlusFriendMail).GetProperty("NativeBodyStyle").SetValue(incoming, 1);
                Require(LovePlusLoverPlayerNameSession.TryReadCurrent(persistent.ScenarioState, out var kind, out var code),
                    "The explicit receipt needs its actual current calling-name owner.");
                incoming.ObserveNativePlayerName(kind, code);
                new LovePlusLoverMailDateEffects(persistent.ScenarioState).ObserveDateReplyEnabled(incoming, true);
                skipMailIncomingId = incoming.Id; skipMailIncomingSequence = incoming.NativeSequence;
                persistent.Save(); skipMailSeeded = true;
                File.WriteAllText(Path.Combine(output, "skip-mail-explicit-rtm-input.json"),
                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        persistent.Revision, storyMode: persistent.StoryMode)));
                Call("ShowLoverSkip");
                var entered = Get<LovePlusSkipSession>("skipSession");
                Require(entered != null && entered.Plan.Weekday == 0 && entered.Plan.CurrentSlot == 0 &&
                    entered.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == skipMailIncomingId),
                    "Official Skip entry lost the saved Sunday invitation input.");
                skipMailSlot = entered.Plan.CurrentSlot;
                skipMailActive = entered.Progression.PlayerActive.Current;
                skipMailQueueCount = entered.Progression.FriendMode.Communications.PendingMail.Count;
                skipMailUiEvents.Add(new { action = "saved-explicit-rtm556-entered-skip", slot = skipMailSlot });
                phase = 25; return true;
            }
            if (EditorApplication.timeSinceStartup < skipMailNextInput) return true;
            skipMailNextInput = EditorApplication.timeSinceStartup + .12;
            var skip = Get<LovePlusSkipSession>("skipSession");
            Require(skip != null && skip.Plan.CurrentSlot == skipMailSlot && PhysicalRecords(persistent) == skipMailRtmRecords,
                "Mail UI advanced the Skip slot or altered the RTM physical appointments.");
            if (skipMailStep == 0)
            {
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn01")) skipMailStep = 1;
                return true;
            }
            var ui = Get<LovePlusFriendMailUi>("loverNativeMailUi");
            if (skipMailStep < 12) Require(ui != null, "Shared native mail UI was not constructed.");
            if (skipMailStep == 1)
            {
                if (ClickMailControl(ui, "Pts_MailBtn00")) skipMailStep = 2;
                return true;
            }
            if (skipMailStep == 2)
            {
                if (!EnsureSkipMailLetter(ui)) return true;
                Require(persistent.Progression.FriendMode.Communications.Mail.Single(mail => mail.Id == skipMailIncomingId).IsRead,
                    "Opening the visible original letter did not record its read state.");
                Capture("skip-mail-letter");
                var reply = ui.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name == "Reply Button");
                Require(reply != null, "The enabled RTM invitation has no visible reply button in Skip.");
                if (ClickVisibleChoice(reply)) skipMailStep = 3;
                return true;
            }
            if (skipMailStep == 3)
            {
                Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Reply, "Reply button did not open the shared reply page.");
                var accept = ui.GetComponentsInChildren<LovePlusOptionMenuItem>()
                    .Where(button => button.IsActive() && button.IsInteractable() && button.name == "Pts_Mail_Btn02")
                    .OrderByDescending(button => ((RectTransform)button.transform).anchoredPosition.y).FirstOrDefault();
                Require(accept != null, "Original189 reply option is absent.");
                if (ClickVisibleChoice(accept)) skipMailStep = 4;
                return true;
            }
            if (skipMailStep == 4)
            {
                Require(ui.SelectedPhrase == 0, "Visible meeting reply did not select original189.");
                if (ClickMailControl(ui, "Emoji Button")) skipMailStep = 5;
                return true;
            }
            if (skipMailStep == 5 || skipMailStep == 6)
            {
                //The actual emoji UI uses preview then confirmation on the
                //second tap; neither tap invokes gameplay/send services.
                if (ClickMailControl(ui, "Emoji 10")) skipMailStep++;
                return true;
            }
            if (skipMailStep == 7)
            {
                Capture("skip-mail-reply-emoji");
                if (ClickMailControl(ui, "发送")) skipMailStep = 8;
                return true;
            }
            if (skipMailStep == 8)
            {
                Require(ui.HasConfirmation, "Actual reply send did not request visible confirmation.");
                if (ClickMailControl(ui, "Information Confirm")) skipMailStep = 9;
                return true;
            }
            if (skipMailStep == 9)
            {
                VerifySkipMailReply(persistent, skip);
                if (!EnsureSkipMailLetter(ui)) return true;
                Require(!ui.GetComponentsInChildren<Button>().Any(button => button.name == "Reply Button"),
                    "Answered invitation regained its reply button.");
                Capture("skip-mail-replied");
                skipMailStep = 10; return true;
            }
            if (skipMailStep == 10)
            {
                if (ui.CurrentPage != LovePlusFriendMailUi.Page.Menu)
                { ClickMailControl(ui, "返回"); return true; }
                //The visible write-mail menu invokes ShowContacts and therefore
                //the real Bootstrap bit15 gate, not a test-created notice.
                if (ClickMailControl(ui, "Pts_MailBtn01")) skipMailStep = 12;
                return true;
            }
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var notice = Get<bool>("skipMailLimitNotice");
            if (notice)
            {
                Require(runtime != null && runtime.Status != ScenarioRuntimeStatus.Faulted,
                    "The actual p079 notice VM failed.");
                if (!skipMailNoticeObserved)
                {
                    Require(runtime.CurrentScenarioObject?.route?.Key == 0x10004f0000000000ul,
                        "The bit15 compose gate did not start actual p079 object0.");
                    skipMailNoticeObserved = true;
                    skipMailNoticeRuntime = runtime;
                    skipMailUiEvents.Add(new { action = "actual-p079-started", token = runtime.CurrentScenarioObject.route.Key });
                }
                Require(ReferenceEquals(runtime, skipMailNoticeRuntime), "The p079 notice replaced its owning VM while waiting.");
                if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (skipMailNoticeTickets.Add(runtime.PendingTicket.Id)) Capture("skip-mail-p079-dialogue-" + skipMailNoticeTickets.Count);
                    skipMailNoticeAdvances++; Call("OnScenarioAdvance");
                }
                else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var choice = Buttons().FirstOrDefault(button => button.name == "Scenario Choice 1");
                    if (choice != null && ClickVisibleChoice(choice)) skipMailNoticeChoices++;
                }
                return true;
            }
            if (!skipMailNoticeObserved) return true;
            Require(skipMailNoticeAdvances > 0 && skip.IsAtHomeBoundary &&
                Get<GameObject>("skipRoot")?.activeInHierarchy == true &&
                JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()) == skipMailDraftAfterReply &&
                skip.Progression.PlayerActive.Current == skipMailActive,
                "p079 returned through an action completion or changed the accepted draft/AP owner.");
            skipMailNoticeReturned = true;
            skipMailUiEvents.Add(new { action = "p079-returned-without-slot-advance", slot = skip.Plan.CurrentSlot });
            Capture("skip-mail-p079-return");
            phoneAppointmentCompleted = true;
            phase = 1; //Existing ordinary Skip DatePlay: visible cancel/re-entry/full return/RTM/cold load.
            return true;
        }

        private static void VerifySkipMailReply(LovePlusPersistentSession persistent, LovePlusSkipSession skip)
        {
            if (skipMailReplyVerified) return;
            var box = persistent.Progression.FriendMode.Communications;
            var outgoing = box.Mail.SingleOrDefault(mail => mail.Direction == LovePlusFriendMailDirection.Outgoing &&
                mail.NativeMailId == 189 && mail.ParentSequence == skipMailIncomingSequence);
            Require(outgoing != null, "The visible reply confirmation did not complete Bootstrap SendLoverNativeReply.");
            var incoming = box.Mail.Single(mail => mail.Id == skipMailIncomingId);
            Require(incoming.IsReplied && new LovePlusLoverMailDateEffects(persistent.ScenarioState)
                .TryReadDateReplyEnabled(incoming, out var enabled) && !enabled,
                "Successful Bootstrap reply did not retire the observed receipt bit.");
            var draft = skip.Appointments.Draft;
            Require(skip.Appointments.DraftKind == 2 && draft.Status == 1 && draft.Date == fixtureAppointment && draft.Spot == 11 &&
                skip.IsDateSlotLocked(skipMailSlot) && skip.Plan.CurrentSlot == skipMailSlot &&
                box.PendingMail.Count == skipMailQueueCount && !box.PendingMail.Capture().Any(entry => entry.native_mail_id >= 567 && entry.native_mail_id <= 570) &&
                skip.Progression.PlayerActive.Current == skipMailActive && PhysicalRecords(persistent) == skipMailRtmRecords &&
                PhysicalRecords(Get<LovePlusPersistentSession>("skipReturnSession")) == skipMailRtmRecords,
                "Meeting reply created an RTM confirmation/record, advanced Skip or charged Active.");
            Require(new LovePlusLoverMailNotificationState(persistent.ScenarioState).TryReadPrivateFlag(15, out var sent) && sent,
                "Successful Skip reply did not establish the real same-slot send flag.");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            Require(LovePlusSaveCodec.Restore(store.Load(persistent.SlotName)).Progression.FriendMode.Communications.Mail
                .All(mail => mail.NativeSequence != outgoing.NativeSequence || mail.Direction != LovePlusFriendMailDirection.Outgoing),
                "Skip reply wrote to disk before a save.");
            Call("SaveFromUi");
            VerifySavedSkipMail(LovePlusSaveCodec.Restore(store.Load(persistent.SlotName)));
            skipMailDiskVerified = true; skipMailReplyVerified = true;
            skipMailOutgoingSequence = outgoing.NativeSequence;
            skipMailDraftAfterReply = JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot());
            skipMailUiEvents.Add(new { action = "bootstrap-replied-then-manually-saved", id = outgoing.NativeMailId,
                outgoing.NativeSequence, outgoing.ParentSequence, slot = skip.Plan.CurrentSlot,
                draftKind = skip.Appointments.DraftKind, flags = draft.Flags, date = draft.Date, spot = draft.Spot });
        }

        private static void VerifySkipMailColdLoad(LovePlusPersistentSession persistent)
        {
            if (!skipMailRoute) return;
            Require(skipMailReplyVerified && skipMailNoticeReturned && cancelled &&
                persistent.ScenarioState.ReadNativeValue(0x534b4950) == 0 && PhysicalRecords(persistent) == skipMailRtmRecords,
                "Full Skip Date return lost the mail proof or altered RTM physical appointments.");
            var cold = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")),
                persistent.SlotName, () => fixtureExecution);
            Require(cold.TryLoad(), "Post-Date cold session did not read the saved slot.");
            VerifySavedSkipMail(LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(cold.Progression,
                cold.ScenarioState, cold.Revision, storyMode: cold.StoryMode)));
            skipMailColdVerified = true;
        }

        private static void VerifySavedSkipMail(LovePlusLoadedSave loaded)
        {
            var box = loaded.Progression.FriendMode.Communications;
            var received = box.Mail.SingleOrDefault(mail => mail.Id == skipMailIncomingId);
            Require(received != null && received.IsReplied && box.Mail.Any(mail =>
                mail.Direction == LovePlusFriendMailDirection.Outgoing && mail.NativeMailId == 189 &&
                mail.ParentSequence == skipMailIncomingSequence) &&
                new LovePlusLoverMailDateEffects(loaded.ScenarioState).TryReadDateReplyEnabled(received, out var enabled) && !enabled,
                "Cold saved mail lost the real incoming/outgoing/reply-bit relationship.");
        }

        private static bool EnsureSkipMailLetter(LovePlusFriendMailUi ui)
        {
            if (ui.CurrentPage == LovePlusFriendMailUi.Page.Letter)
            {
                if ((string)typeof(LovePlusFriendMailUi).GetField("selectedMailId", Private).GetValue(ui) == skipMailIncomingId) return true;
                ClickMailControl(ui, "返回"); return false;
            }
            Require(ui.CurrentPage == LovePlusFriendMailUi.Page.Inbox, "Shared mail did not return to its original inbox.");
            var button = MailControl(ui, "Mail " + skipMailIncomingId);
            Require(button != null, "Saved556 invitation is absent from the visible shared inbox.");
            if (!ClickVisibleChoice(button))
            {
                var scroll = button.GetComponentInParent<ScrollRect>();
                if (scroll != null && scroll.content.rect.height > scroll.viewport.rect.height)
                {
                    var y = Mathf.Abs(((RectTransform)button.transform.parent).anchoredPosition.y);
                    scroll.verticalNormalizedPosition = 1 - Mathf.Clamp01((y - 23) / (scroll.content.rect.height - scroll.viewport.rect.height));
                    skipMailScrollAdjustments++;
                }
            }
            return false;
        }

        private static Button MailControl(LovePlusFriendMailUi ui, string name) => ui.GetComponentsInChildren<Button>()
            .FirstOrDefault(button => button.IsActive() && button.IsInteractable() &&
                button.GetComponentsInParent<Transform>().Any(parent => parent.name == name));
        private static bool ClickMailControl(LovePlusFriendMailUi ui, string name)
        { var button = MailControl(ui, name); return button != null && ClickVisibleChoice(button); }
        private static string PhysicalRecords(LovePlusPersistentSession persistent) =>
            JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appointments.CaptureSnapshot().records);
    }
}
